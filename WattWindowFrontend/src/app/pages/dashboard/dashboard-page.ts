import { HttpErrorResponse, httpResource } from '@angular/common/http';
import { Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { environment } from '../../../environments/environment';
import { PriceSlotDto } from '../../models/api.models';
import { PageHeader } from '../../shared/page-header/page-header';
import { PriceChart } from '../../shared/price-chart/price-chart';
import { formatCents, formatDay, formatSlot, summarize } from '../../shared/prices';
import { PriceDay } from './price-day';

const DAY_MS = 24 * 60 * 60 * 1000;
// Prices change every hour; this keeps "now" and tomorrow's publication from going stale on an open tab.
const REFRESH_MS = 5 * 60 * 1000;

@Component({
  selector: 'app-dashboard-page',
  imports: [PageHeader, PriceDay, PriceChart],
  templateUrl: './dashboard-page.html',
  styleUrl: './dashboard-page.css',
})
export class DashboardPage {
  private readonly api = `${environment.apiUrl}/prices`;

  protected readonly current = httpResource<PriceSlotDto>(() => `${this.api}/current`);
  protected readonly today = httpResource<PriceSlotDto[]>(() => `${this.api}/today`, { defaultValue: [] });
  protected readonly tomorrow = httpResource<PriceSlotDto[]>(() => `${this.api}/tomorrow`, { defaultValue: [] });

  protected readonly historyDays = signal<7 | 30>(7);
  protected readonly history = httpResource<PriceSlotDto[]>(
    () => {
      const end = new Date();
      const start = new Date(end.getTime() - this.historyDays() * DAY_MS);
      return { url: `${this.api}/range`, params: { start: start.toISOString(), end: end.toISOString() } };
    },
    { defaultValue: [] },
  );

  // value() throws while a resource is in its error state; the template shows the error from error() instead.
  protected readonly todaySlots = computed(() => (this.today.hasValue() ? this.today.value() : []));
  protected readonly tomorrowSlots = computed(() => (this.tomorrow.hasValue() ? this.tomorrow.value() : []));
  protected readonly historySlots = computed(() => (this.history.hasValue() ? this.history.value() : []));

  protected readonly todaySummary = computed(() => summarize(this.todaySlots()));
  protected readonly historySummary = computed(() => summarize(this.historySlots()));
  /** Daily lowest, average and highest price: the table view of the history chart. */
  protected readonly historyDaysTable = computed(() => {
    const byDay = new Map<string, PriceSlotDto[]>();
    for (const slot of this.historySlots()) {
      const key = formatDay(slot.startUtc);
      byDay.set(key, [...(byDay.get(key) ?? []), slot]);
    }
    return [...byDay].map(([dayLabel, slots]) => ({ dayLabel, summary: summarize(slots)! }));
  });

  /** "below/above today's average" for the current price. */
  protected readonly comparedToToday = computed(() => {
    const now = this.current.hasValue() ? this.current.value() : undefined;
    const avg = this.todaySummary()?.average;
    if (!now || avg === undefined || avg === 0) return '';
    const diff = (now.priceEurPerKWh - avg) / Math.abs(avg);
    if (Math.abs(diff) < 0.05) return 'about today’s average';
    return `${Math.round(Math.abs(diff) * 100)} % ${diff < 0 ? 'below' : 'above'} today’s average`;
  });

  protected readonly cents = formatCents;
  protected readonly slot = formatSlot;
  protected readonly day = (iso: string) => formatDay(iso);
  protected readonly isCheapNow = computed(() => {
    const now = this.current.hasValue() ? this.current.value() : undefined;
    return now ? this.todaySummary()?.levels.get(now.id) : undefined;
  });

  constructor() {
    const timer = setInterval(() => {
      this.current.reload();
      this.today.reload();
      this.tomorrow.reload();
    }, REFRESH_MS);
    inject(DestroyRef).onDestroy(() => clearInterval(timer));
  }

  /** 404 from /current means no price stored for this hour, not a broken server. */
  protected noCurrentPrice(): boolean {
    const err = this.current.error();
    return err instanceof HttpErrorResponse && err.status === 404;
  }

  protected readonly reloadToday = () => this.today.reload();
  protected readonly reloadTomorrow = () => this.tomorrow.reload();

  protected tomorrowDate(): string {
    return formatDay(new Date(Date.now() + DAY_MS).toISOString());
  }
}
