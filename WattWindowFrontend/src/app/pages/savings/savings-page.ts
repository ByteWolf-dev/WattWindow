import { HttpClient, httpResource } from '@angular/common/http';
import { Component, computed, inject, input, resource } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { SavingsDto, StatisticsDto } from '../../models/api.models';
import { PageHeader } from '../../shared/page-header/page-header';
import { formatDay, formatTime } from '../../shared/prices';
import { formatKWh } from '../appliances/appliances';
import { formatEur } from '../runs/runs';
import { SavingsBar, SavingsChart } from './savings-chart';
import {
  Month, SAVINGS_URL, STATISTICS_URL, costText, currentMonth, isAfter, monthKey, monthLabel, monthTick, monthsUpTo, parseMonth,
  savingsText, shiftMonth,
} from './savings';

const HISTORY_MONTHS = 12;

@Component({
  selector: 'app-savings-page',
  imports: [PageHeader, RouterLink, SavingsChart],
  templateUrl: './savings-page.html',
  styleUrl: './savings-page.css',
})
export class SavingsPage {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);

  /** ?month=2026-12; the current month when missing or invalid. */
  readonly month = input<string>();

  protected readonly thisMonth = currentMonth();
  protected readonly selected = computed<Month>(() => parseMonth(this.month()) ?? this.thisMonth);
  protected readonly key = computed(() => monthKey(this.selected()));
  protected readonly title = computed(() => monthLabel(this.selected()));
  protected readonly canGoForward = computed(() => isAfter(this.thisMonth, this.selected()));

  protected readonly stats = httpResource<StatisticsDto>(() => ({
    url: STATISTICS_URL,
    params: { year: this.selected().year, month: this.selected().month },
  }));
  // shortcut: one request per month (the API has no range endpoint); fine for 12, add one to the backend for longer histories.
  protected readonly history = resource({
    params: () => this.selected(),
    loader: ({ params }) =>
      Promise.all(
        monthsUpTo(params, HISTORY_MONTHS).map((m) =>
          firstValueFrom(this.http.get<SavingsDto>(SAVINGS_URL, { params: { year: m.year, month: m.month } })),
        ),
      ),
  });

  protected readonly stat = computed(() => (this.stats.hasValue() ? this.stats.value() : undefined));
  private readonly months = computed(() => (this.history.hasValue() ? this.history.value() : undefined));
  /** The selected month's completed runs: the last month of the history. */
  protected readonly runs = computed(() => this.months()?.at(-1)?.runs ?? []);
  protected readonly bars = computed<SavingsBar[] | undefined>(() =>
    this.months()?.map((s) => ({
      label: monthTick(s),
      title: monthLabel(s),
      savingsEur: s.totalEstimatedSavingsEur,
      runs: s.completedRuns,
      selected: s.year === this.selected().year && s.month === this.selected().month,
    })),
  );
  protected readonly historyTotal = computed(() => this.months()?.reduce((sum, s) => sum + s.totalEstimatedSavingsEur, 0) ?? 0);
  protected readonly upcoming = computed(() => (this.stat() ? this.stat()!.pendingRuns + this.stat()!.scheduledRuns : 0));
  /** Bar lengths for the baseline/optimized comparison; costs below zero (negative prices) draw no bar. */
  protected readonly compare = computed(() => {
    const s = this.stat();
    if (!s) return { baseline: 0, optimized: 0 };
    const max = Math.max(s.baselineCostEur, s.estimatedCostEur, 0);
    const pct = (v: number) => (max > 0 ? Math.max(0, v / max) * 100 : 0);
    return { baseline: pct(s.baselineCostEur), optimized: pct(s.estimatedCostEur) };
  });
  protected readonly negativeCosts = computed(
    () => !!this.stat() && (this.stat()!.estimatedCostEur < 0 || this.stat()!.appliances.some((a) => a.estimatedCostEur < 0)),
  );

  protected readonly eur = formatEur;
  protected readonly cost = costText;
  protected readonly saved = savingsText;
  protected readonly kwh = formatKWh;
  protected readonly day = formatDay;
  protected readonly time = formatTime;
  protected readonly chartLabel = computed(
    () => `Estimated savings per month, ${monthLabel(monthsUpTo(this.selected(), HISTORY_MONTHS)[0])} to ${this.title()}. The table below has the numbers.`,
  );

  go(by: number): void {
    this.show(shiftMonth(this.selected(), by));
  }

  pick(value: string): void {
    const m = parseMonth(value);
    if (m) this.show(isAfter(m, this.thisMonth) ? this.thisMonth : m);
  }

  reload(): void {
    this.stats.reload();
    this.history.reload();
  }

  private show(m: Month): void {
    void this.router.navigate([], { queryParams: { month: monthKey(m) }, replaceUrl: true });
  }
}
