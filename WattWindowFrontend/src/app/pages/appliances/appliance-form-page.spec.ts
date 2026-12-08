import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { ApplianceDto, SmartPlugDto } from '../../models/api.models';
import { ApplianceFormPage } from './appliance-form-page';

const plugs: SmartPlugDto[] = [
  { id: 4, userId: 1, name: 'Kitchen plug', commandTopic: 'c', stateTopic: 's', isSimulated: true, isEnabled: true, isOn: false, lastStateUpdateUtc: null },
  { id: 5, userId: 1, name: 'Garage plug', commandTopic: 'c2', stateTopic: 's2', isSimulated: true, isEnabled: false, isOn: null, lastStateUpdateUtc: null },
];
const saved: ApplianceDto = {
  id: 7, userId: 1, smartPlugId: 4, name: 'Washer', runtimeMinutes: 150, powerWatts: 2000,
  earliestStartLocal: '22:00:00', latestEndLocal: '06:00:00', baselineStartLocal: '18:00:00', isEnabled: true,
};

describe('ApplianceFormPage', () => {
  let http: HttpTestingController;
  let navigate: ReturnType<typeof vi.spyOn>;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])] });
    http = TestBed.inject(HttpTestingController);
    navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
  });
  afterEach(() => http.verify());

  const render = (id?: string) => {
    const fixture = TestBed.createComponent(ApplianceFormPage);
    if (id) fixture.componentRef.setInput('id', id);
    fixture.detectChanges();
    TestBed.tick();
    return fixture;
  };
  const settle = async (fixture: ComponentFixture<ApplianceFormPage>) => {
    await new Promise((r) => setTimeout(r));
    TestBed.tick();
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  };
  const type = (el: HTMLElement, name: string, value: string) => {
    const input = el.querySelector<HTMLInputElement | HTMLSelectElement>(`[formControlName=${name}]`)!;
    input.value = value;
    input.dispatchEvent(new Event(input instanceof HTMLSelectElement ? 'change' : 'input'));
  };
  const submit = async (fixture: ComponentFixture<ApplianceFormPage>) => {
    (fixture.nativeElement as HTMLElement).querySelector('form')!.dispatchEvent(new Event('submit'));
    return settle(fixture);
  };
  const errors = (el: HTMLElement) => [...el.querySelectorAll('.error')].map((e) => e.textContent!.trim());

  it('creates an appliance with the API time format and opens it', async () => {
    const fixture = render();
    http.expectOne('/api/smartplug').flush(plugs);
    const el = await settle(fixture);
    expect([...el.querySelectorAll('option')].map((o) => o.textContent!.trim())).toEqual(['No smart plug', 'Kitchen plug', 'Garage plug (disabled)']);

    type(el, 'name', '  Washer ');
    type(el, 'runtimeMinutes', '150');
    type(el, 'powerWatts', '2000');
    type(el, 'earliestStartLocal', '22:00');
    type(el, 'latestEndLocal', '06:00');
    type(el, 'smartPlugId', el.querySelectorAll('option')[1].value);
    await settle(fixture);
    expect(el.querySelector('#usage')!.textContent).toContain('2 h 30 min at 2,000 W uses about 5 kWh per run.');
    expect(el.querySelector('#window')!.textContent).toContain('Window 22:00–06:00 (past midnight): 8 h');

    await submit(fixture);
    const req = http.expectOne('/api/appliance');
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({
      name: 'Washer', runtimeMinutes: 150, powerWatts: 2000, earliestStartLocal: '22:00:00', latestEndLocal: '06:00:00',
      baselineStartLocal: '18:00:00', smartPlugId: 4, isEnabled: true,
    });
    req.flush(saved, { status: 201, statusText: 'Created' });
    await settle(fixture);
    expect(navigate).toHaveBeenCalledWith(['/appliances', 7]);
  });

  it('checks the fields and the window before sending anything', async () => {
    const fixture = render();
    http.expectOne('/api/smartplug').flush([]);
    let el = await settle(fixture);
    expect(el.querySelector('#plug')!.textContent).toContain('no smart plugs yet');

    type(el, 'name', '   ');
    type(el, 'runtimeMinutes', '0');
    type(el, 'powerWatts', '');
    el = await submit(fixture);
    expect(errors(el)).toEqual([
      'Give it a name (at most 100 characters).',
      'Runtime: a whole number of minutes from 1 to 1440 (24 h).',
      'Power: a whole number of watts from 1 to 100,000.',
      'Please fix the marked fields.',
    ]);

    type(el, 'name', 'Oven');
    type(el, 'runtimeMinutes', '180');
    type(el, 'powerWatts', '2500');
    type(el, 'earliestStartLocal', '08:00');
    type(el, 'latestEndLocal', '10:00');
    el = await submit(fixture);
    expect(errors(el)[0]).toBe('The runtime (3 h) is longer than this 2 h window. Widen the window or shorten the runtime.');
    http.expectNone('/api/appliance');
  });

  it('shows the backend error and refreshes the plug list', async () => {
    const fixture = render();
    http.expectOne('/api/smartplug').flush(plugs);
    const el = await settle(fixture);
    type(el, 'name', 'Dryer');
    type(el, 'smartPlugId', el.querySelectorAll('option')[1].value);
    await submit(fixture);
    http.expectOne('/api/appliance').flush('The selected smart plug is unavailable.', { status: 400, statusText: 'Bad Request' });
    await settle(fixture);
    expect(el.querySelector('[role=alert]')!.textContent).toContain('The selected smart plug is unavailable.');
    http.expectOne('/api/smartplug').flush([plugs[1]]);

    await submit(fixture);
    http.expectOne('/api/appliance').flush(
      { title: 'One or more validation errors occurred.', errors: { PowerWatts: ['The field PowerWatts must be between 1 and 100000.'] } },
      { status: 400, statusText: 'Bad Request' },
    );
    await settle(fixture);
    expect(el.querySelector('[role=alert]')!.textContent).toContain('The field PowerWatts must be between 1 and 100000.');
    http.expectOne('/api/smartplug').flush([plugs[1]]);
  });

  it('edits an existing appliance and keeps its plug when plugs cannot be listed', async () => {
    const fixture = render('7');
    let el = fixture.nativeElement as HTMLElement;
    expect(el.textContent).toContain('Loading appliance…');
    http.expectOne('/api/appliance/7').flush(saved);
    http.expectOne('/api/smartplug').flush(null, { status: 404, statusText: 'Not Found' });
    el = await settle(fixture);

    expect(el.querySelector('h1')!.textContent).toBe('Edit appliance');
    expect(el.querySelector<HTMLInputElement>('[formControlName=name]')!.value).toBe('Washer');
    expect(el.querySelector<HTMLInputElement>('[formControlName=latestEndLocal]')!.value).toBe('06:00');
    const options = [...el.querySelectorAll('option')];
    expect(options.map((o) => o.textContent!.trim())).toEqual(['No smart plug', 'Smart plug #4']);
    expect(options[1].selected).toBe(true);
    expect(el.querySelector('#plug')!.textContent).toContain('could not be loaded');

    type(el, 'runtimeMinutes', '90');
    await submit(fixture);
    const req = http.expectOne('/api/appliance/7');
    expect(req.request.method).toBe('PUT');
    expect(req.request.body).toMatchObject({ runtimeMinutes: 90, smartPlugId: 4, earliestStartLocal: '22:00:00' });
    req.flush({ ...saved, runtimeMinutes: 90 });
    await settle(fixture);
    expect(navigate).toHaveBeenCalledWith(['/appliances', 7]);
  });

  it('says so when the appliance to edit does not exist', async () => {
    const fixture = render('99');
    http.expectOne('/api/appliance/99').flush(null, { status: 404, statusText: 'Not Found' });
    http.expectOne('/api/smartplug').flush(plugs);
    const el = await settle(fixture);
    expect(el.querySelector('[role=alert]')!.textContent).toContain('does not exist');
    expect(el.querySelector('form')).toBeNull();
  });
});
