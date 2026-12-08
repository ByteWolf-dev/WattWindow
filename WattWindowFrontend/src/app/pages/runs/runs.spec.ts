import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { ApplianceDto, PriceSlotDto, ScheduledRunDto, SwitchCommandDto } from '../../models/api.models';
import { APPLIANCE_URL, SMART_PLUG_URL } from '../appliances/appliances';
import { RunsPage } from './runs-page';
import {
  PRICE_RANGE_URL, RUN_URL, canCancel, formatEur, groupRuns, planDates, refreshDelay, viennaToUtc, windowCost,
} from './runs';

const slot = (start: string, end: string, eurPerKWh: number) => ({ id: 1, startUtc: start, endUtc: end, priceEurPerKWh: eurPerKWh }) as PriceSlotDto;
const cmd = (over: Partial<SwitchCommandDto> = {}) => ({ status: 'Pending', attemptCount: 0, lastError: null, ...over }) as SwitchCommandDto;
const run = (over: Partial<ScheduledRunDto> = {}): ScheduledRunDto =>
  ({
    id: 1, applianceId: 7, smartPlugId: 4, status: 'Scheduled', startUtc: '2026-12-08T22:00:00Z', endUtc: '2026-12-09T00:00:00Z',
    estimatedCostEur: 0.2, baselineCostEur: 0.5, estimatedSavingsEur: 0.3, baselineStartUtc: '2026-12-08T17:00:00Z',
    actualStartUtc: null, actualEndUtc: null, switchCommands: [cmd(), cmd()], ...over,
  }) as ScheduledRunDto;
const washer: ApplianceDto = {
  id: 7, userId: 1, name: 'Washer', smartPlugId: 4, runtimeMinutes: 120, powerWatts: 2000,
  earliestStartLocal: '20:00:00', latestEndLocal: '06:00:00', baselineStartLocal: '18:00:00', isEnabled: true,
};

describe('run rules', () => {
  it('offers today and the next seven days in Vienna', () => {
    // 23:30 UTC is already the next day in Vienna.
    const dates = planDates(Date.parse('2026-12-08T23:30:00Z'));
    expect(dates).toHaveLength(8);
    expect([dates[0], dates[7]]).toEqual(['2026-12-09', '2026-12-16']);
  });

  it('turns Vienna wall-clock time into UTC, also around DST', () => {
    expect(viennaToUtc('2026-12-08', '18:00:00').toISOString()).toBe('2026-12-08T17:00:00.000Z');
    expect(viennaToUtc('2026-07-08', '18:00:00').toISOString()).toBe('2026-07-08T16:00:00.000Z');
    expect(viennaToUtc('2026-03-29', '03:30:00').toISOString()).toBe('2026-03-29T01:30:00.000Z');
  });

  it('prices a window the way the backend calculator does', () => {
    const slots = [slot('2026-12-08T17:00:00Z', '2026-12-08T18:00:00Z', 0.1), slot('2026-12-08T18:00:00Z', '2026-12-08T19:00:00Z', 0.3)];
    // 2 kW for 90 min: 1 h at 0.10 + 0.5 h at 0.30.
    expect(windowCost(slots, new Date('2026-12-08T17:00:00Z'), new Date('2026-12-08T18:30:00Z'), 2000)).toBeCloseTo(0.5);
    expect(windowCost([slots[1]], new Date('2026-12-08T17:30:00Z'), new Date('2026-12-08T18:30:00Z'), 2000)).toBeNull();
    expect(windowCost(slots, new Date('2026-12-08T18:00:00Z'), new Date('2026-12-08T20:00:00Z'), 2000)).toBeNull();
  });

  it('formats euro amounts, also below a cent', () => {
    expect(formatEur(1.234)).toBe('€1.23');
    expect(formatEur(0.042)).toBe('€0.04');
    expect(formatEur(0.0002)).toBe('< €0.01');
    expect(formatEur(-0.0002)).toBe('> −€0.01');
    expect(formatEur(0)).toBe('€0.00');
  });

  it('groups runs and knows which can still be cancelled', () => {
    const g = groupRuns([
      run({ id: 1, startUtc: '2026-12-09T22:00:00Z' }), run({ id: 2, status: 'Pending' }), run({ id: 3, status: 'Running' }),
      run({ id: 4, status: 'Completed' }), run({ id: 5, status: 'Failed' }), run({ id: 6, status: 'Cancelled' }),
    ]);
    expect(Object.fromEntries(Object.entries(g).map(([k, v]) => [k, v.map((r) => r.id)]))).toEqual({
      upcoming: [2, 1], running: [3], completed: [4], problem: [5, 6],
    });

    const before = Date.parse('2026-12-08T21:00:00Z');
    expect(canCancel(run(), before)).toBe(true);
    expect(canCancel(run(), Date.parse('2026-12-08T22:00:00Z'))).toBe(false);
    expect(canCancel(run({ status: 'Running' }), before)).toBe(false);
    expect(canCancel(run({ switchCommands: [cmd({ status: 'Published', attemptCount: 1 }), cmd()] }), before)).toBe(false);

    expect(refreshDelay([run()], before)).toBe(15_000);
    expect(refreshDelay([run()], Date.parse('2026-12-08T21:59:00Z'))).toBe(3_000);
    expect(refreshDelay([run({ status: 'Running' })], before)).toBe(3_000);
  });
});

describe('runs page', () => {
  let http: HttpTestingController;
  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])] });
    http = TestBed.inject(HttpTestingController);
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
  const text = (el: Element | null) => el!.textContent!.replace(/\s+/g, ' ').trim();

  async function open(runs: ScheduledRunDto[] = [], appliance = '7') {
    const fixture = TestBed.createComponent(RunsPage);
    fixture.componentRef.setInput('appliance', appliance);
    fixture.detectChanges();
    TestBed.tick();
    http.expectOne(APPLIANCE_URL).flush([washer, { ...washer, id: 8, name: 'Dryer', smartPlugId: null }]);
    http.expectOne(SMART_PLUG_URL).flush([]);
    http.expectOne(RUN_URL).flush(runs);
    return { fixture, el: await settle(fixture) };
  }

  it('finds the cheapest window and compares it with the usual start', async () => {
    const { fixture, el } = await open();
    const options = [...el.querySelectorAll('select')[0].options].map((o) => `${o.textContent!.trim()}${o.disabled ? ' (x)' : ''}`);
    expect(options.slice(1)).toEqual(['Washer', 'Dryer (cannot be scheduled) (x)']);
    expect(el.textContent).toContain('Runs 2 h, may run 20:00–06:00 (past midnight), usually started at 18:00.');

    (el.querySelector('form') as HTMLFormElement).dispatchEvent(new Event('submit'));
    const date = planDates()[0];
    http.expectOne((r) => r.url === `${APPLIANCE_URL}/7/recommendation` && r.params.get('date') === date).flush({
      startUtc: `${date}T02:00:00Z`, endUtc: `${date}T04:00:00Z`, estimatedCostEur: 0.12, energyKWh: 4, runtimeMinutes: 120,
    });
    http.expectOne((r) => r.url === PRICE_RANGE_URL).flush([slot(`${date}T17:00:00Z`, `${date}T19:00:00Z`, 0.075)]);
    await settle(fixture);

    const result = el.querySelector('.result')!;
    expect(text(result.querySelector('.when'))).toMatch(/, 03:00–05:00$/);
    expect(text(result.querySelector('dl'))).toContain('4 kWh');
    expect(text(result.querySelector('dl'))).toContain('€0.12');
    expect([...result.querySelectorAll('dt, dd')].map(text).slice(4)).toEqual(['At the usual 18:00 start', '€0.30']);
    expect(text(result.querySelector('.save'))).toBe('You save about €0.18 (60 %).');

    button(el, 'Schedule this run').click();
    const post = http.expectOne(RUN_URL);
    expect(post.request.body).toEqual({ applianceId: 7, date });
    post.flush(run({ startUtc: `${date}T02:00:00Z`, endUtc: `${date}T04:00:00Z`, estimatedCostEur: 0.12, estimatedSavingsEur: 0.18 }));
    await settle(fixture);
    http.expectOne(RUN_URL).flush([run({ startUtc: '2099-01-01T02:00:00Z', endUtc: '2099-01-01T04:00:00Z' })]);
    await settle(fixture);
    expect(text(el.querySelector('.done'))).toMatch(/^Washer is scheduled for .*, 03:00–05:00\. Estimated cost €0\.12, €0\.18 less than at the usual time\.$/);
    expect(el.querySelector('.result')).toBeNull();
    expect(text(el.querySelector('[aria-labelledby=g-upcoming]'))).toContain('Washer');
  });

  it('explains when there is no window or the run conflicts', async () => {
    const { fixture, el } = await open();
    (el.querySelector('form') as HTMLFormElement).dispatchEvent(new Event('submit'));
    http.expectOne((r) => r.url.endsWith('/recommendation')).flush('No suitable operating window is available.', { status: 404, statusText: 'Not Found' });
    http.expectOne((r) => r.url === PRICE_RANGE_URL).flush([]);
    await settle(fixture);
    expect([...el.querySelectorAll('.problem p')].map(text)).toEqual(['No suitable operating window is available.', expect.stringMatching(/^A run needs published prices/)]);
    expect(el.querySelector('.result')).toBeNull();

    (el.querySelector('form') as HTMLFormElement).dispatchEvent(new Event('submit'));
    http.expectOne((r) => r.url.endsWith('/recommendation')).flush({ startUtc: '2026-12-08T02:00:00Z', endUtc: '2026-12-08T04:00:00Z', estimatedCostEur: 0.1, energyKWh: 4, runtimeMinutes: 120 });
    http.expectOne((r) => r.url === PRICE_RANGE_URL).flush([]);
    await settle(fixture);
    expect(text(el.querySelector('.result dl'))).toContain('no prices for that time yet');

    button(el, 'Schedule this run').click();
    http.expectOne(RUN_URL).flush('The appliance or smart plug already has a conflicting scheduled run.', { status: 409, statusText: 'Conflict' });
    await settle(fixture);
    http.expectOne(RUN_URL).flush([]);
    expect(text(el.querySelector('.problem'))).toContain('Cancel the other run below, or pick another day.');
    expect(el.querySelector('.result')).not.toBeNull(); // still there to try again
  });

  it('shows runs by status and cancels an eligible one after confirming', async () => {
    const { fixture, el } = await open([
      run({ id: 1, startUtc: '2099-01-01T02:00:00Z', endUtc: '2099-01-01T04:00:00Z' }),
      run({ id: 2, status: 'Running', actualStartUtc: '2026-12-08T09:00:00Z' }),
      run({ id: 3, status: 'Failed', switchCommands: [cmd({ status: 'Failed', attemptCount: 3, lastError: 'No acknowledgement from the plug.' })] }),
      run({ id: 4, status: 'Cancelled' }),
      run({ id: 5, status: 'Scheduled', startUtc: '2020-01-01T00:00:00Z' }),
    ]);
    expect([...el.querySelectorAll('section h2')].map(text)).toEqual(['Plan a run', 'Running now', 'Upcoming', 'Failed and cancelled']);
    expect(text(el.querySelector('[data-status=Running]'))).toContain('Switched on at 10:00');
    expect(text(el.querySelector('[data-status=Failed]'))).toContain('No acknowledgement from the plug.');
    expect(text(el.querySelector('[data-status=Failed] .cost'))).toBe('€0.20 instead of €0.50 at 18:00'); // nothing saved
    expect(text(el.querySelector('[data-status=Running] .cost'))).toBe('€0.20 instead of €0.50 at 18:00 · saves €0.30');
    const upcoming = el.querySelectorAll('[aria-labelledby=g-upcoming] li');
    expect(text(upcoming[0])).toContain('can no longer be cancelled'); // start time passed
    expect(el.querySelectorAll('button')).toSatisfy((bs: NodeListOf<HTMLButtonElement>) => [...bs].filter((b) => b.textContent!.trim() === 'Cancel run').length === 1);

    button(el, 'Cancel run').click();
    fixture.detectChanges();
    expect(el.querySelector('[role=alertdialog]')).not.toBeNull();
    button(el, 'Yes, cancel run').click();
    http.expectOne(`${RUN_URL}/1/cancel`).flush('Command execution has already started.', { status: 409, statusText: 'Conflict' });
    await settle(fixture);
    http.expectOne(RUN_URL).flush([]);
    await settle(fixture);
    expect(text(el.querySelector('app-empty-state'))).toContain('No runs yet.');
  });

  it('refreshes the run list on its own', async () => {
    vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout'] });
    try {
      const fixture = TestBed.createComponent(RunsPage);
      fixture.detectChanges();
      TestBed.tick();
      http.expectOne(APPLIANCE_URL).flush([]);
      http.expectOne(SMART_PLUG_URL).flush([]);
      http.expectOne(RUN_URL).flush([]);
      await Promise.resolve();
      TestBed.tick();
      vi.advanceTimersByTime(14_000);
      TestBed.tick();
      http.expectNone(RUN_URL);
      vi.advanceTimersByTime(1_000);
      TestBed.tick();
      http.expectOne(RUN_URL).flush([]);
      fixture.destroy();
    } finally {
      vi.useRealTimers();
    }
  });
});
