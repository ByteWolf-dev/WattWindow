import { environment } from '../../../environments/environment';
import { PRICE_TIME_ZONE } from '../../shared/prices';
import { formatEur } from '../runs/runs';

export const SAVINGS_HISTORY_URL = `${environment.apiUrl}/savings/history`;
export const STATISTICS_URL = `${environment.apiUrl}/statistics/monthly`;

export interface Month {
  year: number;
  month: number;
}

const ym = new Intl.DateTimeFormat('en-CA', { timeZone: PRICE_TIME_ZONE, year: 'numeric', month: '2-digit' });
const long = new Intl.DateTimeFormat('en-GB', { month: 'long', year: 'numeric', timeZone: 'UTC' });
const short = new Intl.DateTimeFormat('en-GB', { month: 'short', timeZone: 'UTC' });

/** The month it is now in Vienna, the clock the backend groups runs by. */
export function currentMonth(now = Date.now()): Month {
  const [year, month] = ym.format(now).split('-').map(Number);
  return { year, month };
}

/** "2026-12" (the ?month= query and <input type="month">) to a month, or null if it is not one. */
export function parseMonth(value: string | undefined | null): Month | null {
  const m = /^(\d{4})-(\d{2})$/.exec(value ?? '');
  if (!m) return null;
  const year = Number(m[1]);
  const month = Number(m[2]);
  return year >= 2000 && year <= 9998 && month >= 1 && month <= 12 ? { year, month } : null;
}

export const monthKey = ({ year, month }: Month) => `${year}-${String(month).padStart(2, '0')}`;

export function shiftMonth({ year, month }: Month, by: number): Month {
  const i = year * 12 + (month - 1) + by;
  return { year: Math.floor(i / 12), month: (i % 12) + 1 };
}

export const isAfter = (a: Month, b: Month) => a.year * 12 + a.month > b.year * 12 + b.month;

export const monthLabel = ({ year, month }: Month) => long.format(Date.UTC(year, month - 1, 1));
/** "Dec", with the year on January so a 12-month axis stays readable. */
export const monthTick = ({ year, month }: Month) => (month === 1 ? `Jan ${year}` : short.format(Date.UTC(year, month - 1, 1)));

/** The n months up to and including this one, oldest first. */
export const monthsUpTo = (last: Month, n: number) => Array.from({ length: n }, (_, i) => shiftMonth(last, i - n + 1));

/** Savings in words: running at the usual time could have been cheaper, which is negative savings. */
export function savingsText(eur: number): string {
  if (Math.abs(eur) < 0.005) return 'about the same as at the usual time';
  return eur > 0 ? `${formatEur(eur)} saved` : `${formatEur(-eur)} more than at the usual time`;
}

/** Negative prices mean the grid paid for the power, so a cost below zero is money earned. */
export function costText(eur: number): string {
  return eur < -0.005 ? `${formatEur(-eur)} earned` : formatEur(eur);
}
