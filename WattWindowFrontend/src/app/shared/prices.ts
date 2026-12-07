import { PriceSlotDto } from '../models/api.models';

/** Prices are shown on the Austrian clock, the same days the backend uses for "today" and "tomorrow". */
export const PRICE_TIME_ZONE = 'Europe/Vienna';

const time = new Intl.DateTimeFormat('en-GB', { timeZone: PRICE_TIME_ZONE, hour: '2-digit', minute: '2-digit' });
const day = new Intl.DateTimeFormat('en-GB', { timeZone: PRICE_TIME_ZONE, weekday: 'short', day: 'numeric', month: 'short' });
const cents = new Intl.NumberFormat('en-GB', { minimumFractionDigits: 2, maximumFractionDigits: 2 });

/** Backend timestamps are UTC; one without an offset is still UTC, not browser time. */
export const utc = (iso: string) => new Date(/(Z|[+-]\d\d:\d\d)$/i.test(iso) ? iso : `${iso}Z`);

/** Euro per kWh -> cent per kWh, the unit on an Austrian electricity bill. */
export const toCents = (eurPerKWh: number) => eurPerKWh * 100;
export const formatCents = (eurPerKWh: number) => `${cents.format(toCents(eurPerKWh))} ct/kWh`;
export const formatTime = (iso: string) => time.format(utc(iso));
export const formatDay = (iso: string) => day.format(utc(iso));
export const formatSlot = (slot: PriceSlotDto) => `${formatTime(slot.startUtc)}–${formatTime(slot.endUtc)}`;

export type PriceLevel = 'cheap' | 'normal' | 'expensive';

export interface PriceSummary {
  min: PriceSlotDto;
  max: PriceSlotDto;
  average: number;
  /** Slot id -> level: the few cheapest and most expensive slots of the set. */
  levels: Map<number, PriceLevel>;
  highlighted: number;
}

/** Cheapest and most expensive slots: 3 of each for a full day, fewer for short sets so they never overlap. */
export function summarize(slots: PriceSlotDto[]): PriceSummary | null {
  if (!slots.length) return null;
  const sorted = [...slots].sort((a, b) => a.priceEurPerKWh - b.priceEurPerKWh);
  const n = Math.min(3, Math.floor(slots.length / 2));
  const levels = new Map<number, PriceLevel>(slots.map((s) => [s.id, 'normal']));
  // Equal prices everywhere: nothing is cheaper or dearer than the rest.
  if (sorted[0].priceEurPerKWh !== sorted[sorted.length - 1].priceEurPerKWh) {
    sorted.slice(0, n).forEach((s) => levels.set(s.id, 'cheap'));
    sorted.slice(-n).forEach((s) => levels.set(s.id, 'expensive'));
  }
  return {
    min: sorted[0],
    max: sorted[sorted.length - 1],
    average: slots.reduce((sum, s) => sum + s.priceEurPerKWh, 0) / slots.length,
    levels,
    highlighted: n,
  };
}

/**
 * Slots on an even time axis: a missing hour becomes null, so a chart shows a gap instead of
 * silently joining the hours on either side of it.
 */
export function onTimeGrid(slots: PriceSlotDto[]): (PriceSlotDto | null)[] {
  if (!slots.length) return [];
  const ms = (iso: string) => utc(iso).getTime();
  const step = Math.min(...slots.map((s) => ms(s.endUtc) - ms(s.startUtc)));
  const byStart = new Map(slots.map((s) => [ms(s.startUtc), s]));
  const first = ms(slots[0].startUtc);
  const last = ms(slots[slots.length - 1].startUtc);
  if (!(step > 0) || (last - first) / step > 10_000) return slots; // malformed data: plot what we have
  const grid: (PriceSlotDto | null)[] = [];
  for (let t = first; t <= last; t += step) grid.push(byStart.get(t) ?? null);
  return grid;
}

/** Axis labels for a multi-day grid: the day name at the first slot of every n-th day, blank elsewhere. */
export function dayTickLabels(grid: (PriceSlotDto | null)[], startMs: number, stepMs: number, maxLabels = 8): string[] {
  const days = grid.map((_, i) => day.format(new Date(startMs + i * stepMs)));
  let starts = days.flatMap((d, i) => (i === 0 || d !== days[i - 1] ? [i] : []));
  // A partial first day (the range starts at, say, 22:00) would put two labels on top of each other.
  if (starts.length > 1 && starts[1] - starts[0] < (starts[2] ?? grid.length) - starts[1] - 1) starts = starts.slice(1);
  const every = Math.max(1, Math.ceil(starts.length / Math.max(1, maxLabels)));
  const shown = new Set(starts.filter((_, k) => k % every === 0));
  return days.map((d, i) => (shown.has(i) ? d : ''));
}
