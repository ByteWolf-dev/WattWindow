import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { ApplianceDto } from '../../models/api.models';
import { ApplianceDetailPage } from './appliance-detail-page';
import { ApplianceListPage } from './appliance-list-page';

const washer: ApplianceDto = {
  id: 7, userId: 1, smartPlugId: null, name: 'Washer', runtimeMinutes: 150, powerWatts: 2000,
  earliestStartLocal: '22:00:00', latestEndLocal: '06:00:00', baselineStartLocal: '18:00:00', isEnabled: true,
};

describe('Appliance list and detail', () => {
  let http: HttpTestingController;
  let navigate: ReturnType<typeof vi.spyOn>;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])] });
    http = TestBed.inject(HttpTestingController);
    navigate = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);
  });
  afterEach(() => http.verify());

  const settle = async <T>(fixture: ComponentFixture<T>) => {
    await new Promise((r) => setTimeout(r));
    TestBed.tick();
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  };
  const detail = () => {
    const fixture = TestBed.createComponent(ApplianceDetailPage);
    fixture.componentRef.setInput('id', '7');
    fixture.detectChanges();
    TestBed.tick();
    return fixture;
  };
  const click = (el: HTMLElement, label: string) =>
    [...el.querySelectorAll('button')].find((b) => b.textContent!.trim() === label)!.click();

  it('lists appliances with their facts and what blocks scheduling', async () => {
    const fixture = TestBed.createComponent(ApplianceListPage);
    fixture.detectChanges();
    TestBed.tick();
    expect((fixture.nativeElement as HTMLElement).textContent).toContain('Loading appliances…');
    http.expectOne('/api/appliance').flush([washer, { ...washer, id: 8, name: 'Dryer', smartPlugId: 3, isEnabled: false }]);
    http.expectOne('/api/smartplug').flush([{ id: 3, name: 'Laundry plug', isEnabled: true }]);
    const el = await settle(fixture);
    const cards = [...el.querySelectorAll('li')].map((li) => li.textContent!.replace(/\s+/g, ' ').trim());
    expect(cards[0]).toContain('Washer');
    expect(cards[0]).toContain('2 h 30 min · 2,000 W · about 5 kWh per run');
    expect(cards[0]).toContain('22:00–06:00 (past midnight)');
    expect(cards[0]).toContain('No smart plug yet');
    expect(cards[1]).toContain('Laundry plug');
    expect(cards[1]).toContain('Disabled, so it will not be scheduled.');
    expect(el.querySelector('li a')!.getAttribute('href')).toBe('/appliances/7');
  });

  it('shows the empty and failed states of the list', async () => {
    const fixture = TestBed.createComponent(ApplianceListPage);
    fixture.detectChanges();
    TestBed.tick();
    http.expectOne('/api/appliance').flush(null, { status: 500, statusText: 'Server Error' });
    http.expectOne('/api/smartplug').flush([]);
    let el = await settle(fixture);
    expect(el.querySelector('[role=alert]')!.textContent).toContain('could not be loaded');
    click(el, 'Try again');
    TestBed.tick();
    http.expectOne('/api/appliance').flush([]);
    el = await settle(fixture);
    expect(el.textContent).toContain('No appliances yet.');
  });

  it('deletes after confirmation', async () => {
    const fixture = detail();
    http.expectOne('/api/appliance/7').flush(washer);
    http.expectOne('/api/smartplug').flush([]);
    let el = await settle(fixture);
    expect(el.querySelector('h1')!.textContent).toBe('Washer');
    expect(el.textContent).toContain('No smart plug yet');

    click(el, 'Delete');
    el = await settle(fixture);
    expect(el.querySelector('[role=alertdialog]')!.textContent).toContain('Delete Washer?');
    expect(document.activeElement).toBe(el.querySelector('[role=alertdialog]'));
    click(el, 'Keep it');
    el = await settle(fixture);
    expect(el.querySelector('[role=alertdialog]')).toBeNull();

    click(el, 'Delete');
    el = await settle(fixture);
    click(el, 'Yes, delete');
    const req = http.expectOne('/api/appliance/7');
    expect(req.request.method).toBe('DELETE');
    req.flush(null, { status: 204, statusText: 'No Content' });
    await settle(fixture);
    expect(navigate).toHaveBeenCalledWith('/appliances');
  });

  it('offers to disable an appliance that has run history', async () => {
    const fixture = detail();
    http.expectOne('/api/appliance/7').flush(washer);
    http.expectOne('/api/smartplug').flush([]);
    let el = await settle(fixture);
    click(el, 'Delete');
    el = await settle(fixture);
    click(el, 'Yes, delete');
    http.expectOne('/api/appliance/7').flush('Appliance has scheduled run history. Disable it instead.', { status: 409, statusText: 'Conflict' });
    el = await settle(fixture);
    expect(el.querySelector('[role=alertdialog] .error')!.textContent).toContain('Disable it instead.');
    expect([...el.querySelectorAll('[role=alertdialog] button')].map((b) => b.textContent!.trim())).toEqual(['Disable instead', 'Keep it']);

    click(el, 'Disable instead');
    const req = http.expectOne('/api/appliance/7');
    expect(req.request.method).toBe('PUT');
    expect(req.request.body).toEqual({
      smartPlugId: null, name: 'Washer', runtimeMinutes: 150, powerWatts: 2000, earliestStartLocal: '22:00:00',
      latestEndLocal: '06:00:00', baselineStartLocal: '18:00:00', isEnabled: false,
    });
    req.flush({ ...washer, isEnabled: false });
    el = await settle(fixture);
    expect(el.querySelector('[role=alertdialog]')).toBeNull();
    expect(el.textContent).toContain('Disabled, so it will not be scheduled.');
    expect(navigate).not.toHaveBeenCalled();
  });
});
