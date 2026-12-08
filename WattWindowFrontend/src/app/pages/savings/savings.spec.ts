import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { SavingsDto, StatisticsDto } from '../../models/api.models';
import { SavingsPage } from './savings-page';
import {
  SAVINGS_URL, STATISTICS_URL, costText, currentMonth, isAfter, monthKey, monthTick, monthsUpTo, parseMonth, savingsText, shiftMonth,
} from './savings';

describe('savings helpers', () => {
  it('works with months on the Vienna clock', () => {
    expect(currentMonth(Date.parse('2026-12-31T23:30:00Z'))).toEqual({ year: 2027, month: 1 });
    expect(parseMonth('2026-03')).toEqual({ year: 2026, month: 3 });
    expect([parseMonth('2026-13'), parseMonth('1999-01'), parseMonth('abc'), parseMonth(undefined)]).toEqual([null, null, null, null]);
    expect(shiftMonth({ year: 2026, month: 1 }, -1)).toEqual({ year: 2025, month: 12 });
    expect(shiftMonth({ year: 2026, month: 12 }, 1)).toEqual({ year: 2027, month: 1 });
    expect(monthKey({ year: 2026, month: 3 })).toBe('2026-03');
    expect(isAfter({ year: 2027, month: 1 }, { year: 2026, month: 12 })).toBe(true);
    const months = monthsUpTo({ year: 2026, month: 2 }, 3);
    expect(months.map(monthTick)).toEqual(['Dec', 'Jan 2026', 'Feb']);
  });

  it('words negative savings and negative costs', () => {
    expect(savingsText(1.5)).toBe('€1.50 saved');
    expect(savingsText(-0.4)).toBe('€0.40 more than at the usual time');
    expect(savingsText(0.001)).toBe('about the same as at the usual time');
    expect(costText(0.3)).toBe('€0.30');
    expect(costText(-0.12)).toBe('€0.12 earned');
  });
});

describe('savings page', () => {
  let http: HttpTestingController;
  beforeEach(() => {
    window.matchMedia ??= (() => ({ matches: false, addEventListener() {}, removeEventListener() {} })) as never;
    HTMLCanvasElement.prototype.getContext = (() => null) as never;
    vi.spyOn(console, 'error').mockImplementation(() => undefined);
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
  const text = (el: Element | null) => el!.textContent!.replace(/\s+/g, ' ').trim();
  const cells = (row: Element) => [...row.children].map(text);

  const stats: StatisticsDto = {
    year: 2026, month: 11, totalRuns: 6, completedRuns: 3, failedRuns: 1, cancelledRuns: 1, pendingRuns: 0, scheduledRuns: 1, runningRuns: 0,
    estimatedEnergyKwh: 9, baselineCostEur: 1.2, estimatedCostEur: -0.1, estimatedSavingsEur: 1.3,
    appliances: [
      { applianceId: 7, applianceName: 'Washer', completedRuns: 2, estimatedEnergyKwh: 6, baselineCostEur: 1, estimatedCostEur: -0.2, estimatedSavingsEur: 1.2 },
      { applianceId: 8, applianceName: 'Dryer', completedRuns: 1, estimatedEnergyKwh: 3, baselineCostEur: 0.2, estimatedCostEur: 0.1 + 0.2, estimatedSavingsEur: -0.1 },
    ],
  };
  const month = (year: number, m: number, savings: number, runs = 1): SavingsDto => ({
    year, month: m, completedRuns: runs, totalEstimatedEnergyKwh: 0, totalBaselineCostEur: 0, totalEstimatedCostEur: 0,
    totalEstimatedSavingsEur: savings,
    runs: m === 11 && year === 2026
      ? [{ runId: 1, applianceId: 8, applianceName: 'Dryer', startUtc: '2026-11-03T01:00:00Z', runtimeMinutes: 90, powerWatts: 2000, estimatedEnergyKwh: 3, baselineCostEur: 0.2, estimatedCostEur: 0.3, estimatedSavingsEur: -0.1 }]
      : [],
  });

  async function open(query: string | undefined) {
    const fixture = TestBed.createComponent(SavingsPage);
    fixture.componentRef.setInput('month', query);
    fixture.detectChanges();
    TestBed.tick();
    return fixture;
  }
  function answerHistory(last: { year: number; month: number }) {
    const reqs = http.match((r) => r.url === SAVINGS_URL);
    expect(reqs).toHaveLength(12);
    const expected = monthsUpTo(last, 12);
    reqs.forEach((r, i) => {
      expect([Number(r.request.params.get('year')), Number(r.request.params.get('month'))]).toEqual([expected[i].year, expected[i].month]);
      r.flush(month(expected[i].year, expected[i].month, i === 11 ? 1.3 : i === 10 ? -0.25 : 0, i >= 10 ? 1 : 0));
    });
  }

  it('shows the month: estimates, baseline vs WattWindow, appliances, statuses and history', async () => {
    const fixture = await open('2026-11');
    const req = http.expectOne((r) => r.url === STATISTICS_URL);
    expect([req.request.params.get('year'), req.request.params.get('month')]).toEqual(['2026', '11']);
    req.flush(stats);
    answerHistory({ year: 2026, month: 11 });
    const el = await settle(fixture);

    expect(text(el.querySelector('app-page-header p'))).toBe('November 2026');
    expect(text(el.querySelector('.estimate'))).toContain('does not measure consumption');
    const tiles = [...el.querySelectorAll('.tile')].map((t) => [...t.querySelectorAll('h2, p, .compare > *')].map(text).filter(Boolean).join(' '));
    expect(tiles[0]).toBe('Saved (estimated) €1.30 compared with the usual start times');
    expect(tiles[1]).toBe('Cost with WattWindow vs usual time WattWindow €0.10 earned Usual time €1.20');
    expect(tiles[2]).toBe('Energy (estimated) 9 kWh in 3 completed runs');
    expect(text(el.querySelector('.note-card'))).toContain('below zero');
    expect([...el.querySelectorAll('.statuses li')].map(text)).toEqual(['3 completed', '0 running', '1 upcoming', '1 failed', '1 cancelled']);

    const rows = el.querySelectorAll('[aria-labelledby=appl-title] tbody tr');
    expect(cells(rows[0])).toEqual(['Washer', '2', '6 kWh', '€1.00', '€0.20 earned', '€1.20']);
    expect(cells(rows[1])).toEqual(['Dryer', '1', '3 kWh', '€0.20', '€0.30', '-€0.10']);
    expect(rows[1].lastElementChild!.classList).toContain('lost');

    expect(el.querySelector('app-savings-chart canvas')).not.toBeNull();
    const history = [...el.querySelectorAll('details tbody tr')];
    expect(history).toHaveLength(12);
    expect(cells(history[11])).toEqual(['November 2026', '1', '€1.30']);
    expect(cells(history[10])).toEqual(['October 2026', '1', '-€0.25']);
    expect(history[11].classList).toContain('current');
    expect(text(el.querySelector('[aria-labelledby=hist-title] p'))).toMatch(/^€1\.05 saved in total/);

    expect(cells(el.querySelector('[aria-labelledby=runs-title] tbody tr')!)).toEqual(['Tue 3 Nov, 02:00', 'Dryer', '3 kWh', '€0.20', '€0.30', '-€0.10']);
  });

  it('changes month through the URL and never into the future', async () => {
    const router = TestBed.inject(Router);
    const navigate = vi.spyOn(router, 'navigate').mockResolvedValue(true);
    const fixture = await open('nonsense');
    const now = currentMonth();
    http.expectOne((r) => r.url === STATISTICS_URL).flush({ ...stats, totalRuns: 0, completedRuns: 0, appliances: [] });
    answerHistory(now);
    const el = await settle(fixture);

    expect((el.querySelector('[aria-label="Next month"]') as HTMLButtonElement).disabled).toBe(true);
    (el.querySelector('[aria-label="Previous month"]') as HTMLButtonElement).click();
    expect(navigate).toHaveBeenLastCalledWith([], { queryParams: { month: monthKey(shiftMonth(now, -1)) }, replaceUrl: true });

    const input = el.querySelector('input[type=month]') as HTMLInputElement;
    input.value = monthKey(shiftMonth(now, 5));
    input.dispatchEvent(new Event('change'));
    expect(navigate).toHaveBeenLastCalledWith([], { queryParams: { month: monthKey(now) }, replaceUrl: true });
    expect(text(el.querySelector('[aria-labelledby=status-title]'))).toContain('No runs this month.');
  });

  it('offers a retry when loading fails', async () => {
    const fixture = await open('2026-11');
    http.expectOne((r) => r.url === STATISTICS_URL).flush('boom', { status: 500, statusText: 'Server Error' });
    http.match((r) => r.url === SAVINGS_URL).forEach((r) => r.flush(month(2026, 1, 0, 0)));
    const el = await settle(fixture);
    expect(text(el.querySelector('[role=alert] p'))).toBe('The statistics for November 2026 could not be loaded.');
  });
});
