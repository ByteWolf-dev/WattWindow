import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { ApplianceDto, ScheduledRunDto, SmartPlugDto } from '../../models/api.models';
import { PlugCard, STATE_POLL } from './plug-card';
import { SmartPlugsPage } from './smart-plugs-page';
import { ago, formatReport, restrictions } from './smart-plugs';

const plug = (over: Partial<SmartPlugDto> = {}): SmartPlugDto => ({
  id: 4, userId: 1, name: 'Kitchen plug', commandTopic: 'wattwindow/plugs/4/set', stateTopic: 'wattwindow/plugs/4/state',
  isSimulated: true, isEnabled: true, isOn: false, lastStateUpdateUtc: '2026-12-08T10:00:00Z', ...over,
});
const washer = { id: 7, name: 'Washer', smartPlugId: 4 } as ApplianceDto;
const run = (status: ScheduledRunDto['status']) =>
  ({ id: 1, applianceId: 7, smartPlugId: 4, status, startUtc: '2026-12-08T21:00:00Z', endUtc: '2026-12-08T23:30:00Z' }) as ScheduledRunDto;

describe('smart plug rules', () => {
  it('formats when the plug last reported', () => {
    const now = Date.parse('2026-12-08T10:03:30Z');
    expect(ago('2026-12-08T10:03:00', now)).toBe('just now');
    expect(ago('2026-12-08T10:00:00Z', now)).toBe('3 min ago');
    expect(ago('2026-12-08T07:00:00Z', now)).toBe('3 h ago');
    expect(ago('2026-12-05T10:00:00Z', now)).toBe('3 d ago');
    expect(formatReport('2026-12-08T10:00:00Z', now)).toBe('Last report 11:00, Tue 8 Dec (3 min ago)');
    expect(formatReport(null)).toBe('No state reported yet');
  });

  it('mirrors what the backend refuses', () => {
    expect(restrictions(plug(), [], [])).toEqual({ switching: [], canSwitchOn: true, canSwitchOff: true, deleting: [] });

    const busy = restrictions(plug({ isOn: true }), [run('Scheduled'), run('Completed')], [washer]);
    expect(busy.switching).toEqual(['Washer: run scheduled 22:00–00:30, Tue 8 Dec']);
    expect([busy.canSwitchOn, busy.canSwitchOff]).toEqual([false, false]);
    expect(busy.deleting).toEqual(['it is on: switch it off first', 'it is assigned to Washer', 'it has scheduled run history']);

    const finished = restrictions(plug(), [run('Completed'), run('Failed')], []);
    expect(finished.switching).toEqual([]);
    expect(finished.deleting).toEqual(['it has scheduled run history']);

    const off = restrictions(plug({ isEnabled: false, isOn: null }), [], []);
    expect([off.canSwitchOn, off.canSwitchOff]).toEqual([false, true]);
    expect(off.deleting).toEqual(['it has not reported OFF yet: switch it off first']);
    expect(restrictions(plug({ isSimulated: false }), [], []).canSwitchOff).toBe(false);
  });
});

describe('smart plug pages', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])] });
    http = TestBed.inject(HttpTestingController);
    STATE_POLL.intervalMs = 0;
  });
  afterEach(() => http.verify());

  const settle = async <T>(fixture: ComponentFixture<T>) => {
    for (let i = 0; i < 3; i++) {
      await new Promise((r) => setTimeout(r));
      TestBed.tick();
    }
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  };
  const button = (el: HTMLElement, label: string) => [...el.querySelectorAll('button')].find((b) => b.textContent!.trim() === label)!;
  const flat = (el: Element | null) => el!.textContent!.replace(/\s+/g, ' ').trim();
  // Angular drops whitespace between elements, so read element by element.
  const parts = (el: Element | null) => [...el!.children].map(flat).filter(Boolean).join(' ');
  const card = (p: SmartPlugDto, runs: ScheduledRunDto[] = [], appliances: ApplianceDto[] = []) => {
    const fixture = TestBed.createComponent(PlugCard);
    fixture.componentRef.setInput('plug', p);
    fixture.componentRef.setInput('runs', runs);
    fixture.componentRef.setInput('appliances', appliances);
    const changed = vi.fn();
    fixture.componentInstance.changed.subscribe(changed);
    fixture.detectChanges();
    return { fixture, el: fixture.nativeElement as HTMLElement, changed };
  };

  it('shows state, enabled flag and the restrictions of an active schedule', () => {
    const { el } = card(plug({ isOn: true }), [run('Running')], [washer]);
    expect(parts(el.querySelector('.head'))).toBe('Kitchen plug Enabled Simulated');
    expect(el.querySelector('.state')!.getAttribute('data-state')).toBe('on');
    expect(parts(el.querySelector('.state'))).toMatch(/^On Last report 11:00, Tue 8 Dec/);
    expect([button(el, 'Turn on').disabled, button(el, 'Turn off').disabled, button(el, 'Delete').disabled]).toEqual([true, true, true]);
    expect([...el.querySelectorAll('.limits li')].map(flat)).toEqual([
      'Manual switching locked by an active schedule. Washer: run running 22:00–00:30, Tue 8 Dec',
      'Cannot be deleted: it is on: switch it off first; it is assigned to Washer; it has scheduled run history.',
    ]);
  });

  it('switches the plug and waits for the reported state', async () => {
    const { fixture, el, changed } = card(plug({ isOn: null, lastStateUpdateUtc: null }));
    expect(parts(el.querySelector('.state'))).toBe('Unknown No state reported yet');
    button(el, 'Turn on').click();
    const cmd = http.expectOne('/api/smartplug/4/on');
    expect(cmd.request.method).toBe('POST');
    cmd.flush({ message: 'Command published. Awaiting device state.' }, { status: 202, statusText: 'Accepted' });
    await settle(fixture);
    expect(el.textContent).toContain('Sent ON. Waiting for the plug to report…');
    http.expectOne('/api/smartplug/4/state').flush({ id: 4, isOn: null, lastStateUpdateUtc: null });
    await settle(fixture);
    http.expectOne('/api/smartplug/4/state').flush({ id: 4, isOn: true, lastStateUpdateUtc: new Date().toISOString() });
    await settle(fixture);
    expect(parts(el.querySelector('.state'))).toMatch(/^On Last report .* \(just now\)$/);
    expect(el.textContent).not.toContain('Waiting');
    expect(changed).toHaveBeenCalledTimes(1);
  });

  it('only offers the switch that changes the state', () => {
    const on = card(plug({ isOn: true })).el;
    expect([button(on, 'Turn on').disabled, button(on, 'Turn off').disabled]).toEqual([true, false]);
    const off = card(plug({ isOn: false })).el;
    expect([button(off, 'Turn on').disabled, button(off, 'Turn off').disabled]).toEqual([false, true]);
  });

  it('shows why the backend refused a switch', async () => {
    const { fixture, el, changed } = card(plug({ isOn: true }));
    button(el, 'Turn off').click();
    http.expectOne('/api/smartplug/4/off').flush('Manual switching is unavailable while the plug has an active scheduled run.', { status: 409, statusText: 'Conflict' });
    await settle(fixture);
    expect(flat(el.querySelector('[role=alert]'))).toBe('Manual switching is unavailable while the plug has an active scheduled run.');
    expect(changed).toHaveBeenCalled();
  });

  it('edits name and enabled flag, and deletes an unused plug after confirmation', async () => {
    const { fixture, el, changed } = card(plug());
    button(el, 'Edit').click();
    fixture.detectChanges();
    const name = el.querySelector<HTMLInputElement>('[formControlName=name]')!;
    expect(name.value).toBe('Kitchen plug');
    name.value = ' Hall plug ';
    name.dispatchEvent(new Event('input'));
    el.querySelector<HTMLInputElement>('[formControlName=isEnabled]')!.click();
    el.querySelector('form')!.dispatchEvent(new Event('submit'));
    const put = http.expectOne('/api/smartplug/4');
    expect([put.request.method, put.request.body]).toEqual(['PUT', { name: 'Hall plug', isEnabled: false }]);
    put.flush(plug({ name: 'Hall plug', isEnabled: false }));
    await settle(fixture);
    expect(el.querySelector('form')).toBeNull();
    expect(changed).toHaveBeenCalledTimes(1);

    button(el, 'Delete').click();
    fixture.detectChanges();
    expect(flat(el.querySelector('[role=alertdialog]'))).toContain('Delete Kitchen plug? This cannot be undone.');
    button(el, 'Yes, delete').click();
    const del = http.expectOne('/api/smartplug/4');
    expect(del.request.method).toBe('DELETE');
    del.flush(null, { status: 204, statusText: 'No Content' });
    await settle(fixture);
    expect(changed).toHaveBeenCalledTimes(2);
  });

  const page = () => {
    const fixture = TestBed.createComponent(SmartPlugsPage);
    fixture.detectChanges();
    TestBed.tick();
    return fixture;
  };

  it('lists plugs and adds a simulated plug', async () => {
    const fixture = page();
    http.expectOne('/api/smartplug').flush([plug()]);
    http.expectOne('/api/appliance').flush([]);
    http.expectOne('/api/scheduledrun').flush([]);
    let el = await settle(fixture);
    expect(el.querySelectorAll('app-plug-card').length).toBe(1);

    button(el, 'Add plug').click();
    fixture.detectChanges();
    el.querySelector('form')!.dispatchEvent(new Event('submit'));
    fixture.detectChanges();
    expect([...el.querySelectorAll('form .error')].map(flat)).toEqual([
      'Give it a name (at most 100 characters).',
      'The device number is a whole number from 1 upwards.',
    ]);
    const fill = (name: string, v: string) => {
      const i = el.querySelector<HTMLInputElement>(`form [formControlName=${name}]`)!;
      i.value = v;
      i.dispatchEvent(new Event('input'));
    };
    fill('name', 'Garage plug');
    fill('deviceNumber', '12');
    el.querySelector('form')!.dispatchEvent(new Event('submit'));
    const post = http.expectOne('/api/smartplug');
    expect(post.request.body).toEqual({ name: 'Garage plug', deviceNumber: 12 });
    post.flush('Smart plug device number is already registered.', { status: 409, statusText: 'Conflict' });
    el = await settle(fixture);
    expect(flat(el.querySelector('form [role=alert]'))).toBe('Smart plug device number is already registered.');

    fill('deviceNumber', '13');
    el.querySelector('form')!.dispatchEvent(new Event('submit'));
    http.expectOne('/api/smartplug').flush(plug({ id: 5, name: 'Garage plug', isOn: null, lastStateUpdateUtc: null }), { status: 201, statusText: 'Created' });
    el = await settle(fixture);
    expect(el.querySelector('form')).toBeNull();
    expect(flat(el.querySelector('[role=status]'))).toContain('Garage plug was added.');
    http.expectOne('/api/smartplug').flush([plug(), plug({ id: 5, name: 'Garage plug', isOn: null })]);
    el = await settle(fixture);
    expect(el.querySelectorAll('app-plug-card').length).toBe(2);
  });

  it('explains when plugs are not offered and when the list is empty', async () => {
    let fixture = page();
    http.expectOne('/api/smartplug').flush(null, { status: 404, statusText: 'Not Found' });
    http.expectOne('/api/appliance').flush([]);
    http.expectOne('/api/scheduledrun').flush([]);
    let el = await settle(fixture);
    expect(el.textContent).toContain('Smart plugs are not available here.');
    expect([...el.querySelectorAll('button')].map((b) => b.textContent!.trim())).not.toContain('Add plug');
    fixture.destroy();

    fixture = page();
    http.expectOne('/api/smartplug').flush([]);
    http.expectOne('/api/appliance').flush(null, { status: 500, statusText: 'Server Error' });
    http.expectOne('/api/scheduledrun').flush([]);
    el = await settle(fixture);
    expect(el.textContent).toContain('No smart plugs yet.');
    expect(el.textContent).toContain('restrictions may be incomplete');
  });
});
