import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { environment } from '../../../environments/environment';
import {
  IsoDate, PriceSlotDto, RecommendationResponseDto, ScheduledRunDto, ScheduledRunStatus,
} from '../../models/api.models';
import { PRICE_TIME_ZONE, formatDay, formatTime, utc } from '../../shared/prices';
import { APPLIANCE_URL } from '../appliances/appliances';
import { RUN_URL } from '../smart-plugs/smart-plugs';

export { RUN_URL };
export const PRICE_RANGE_URL = `${environment.apiUrl}/prices/range`;

@Injectable({ providedIn: 'root' })
export class RunApi {
  private readonly http = inject(HttpClient);

  recommend(applianceId: number, date: IsoDate): Promise<RecommendationResponseDto> {
    return firstValueFrom(this.http.get<RecommendationResponseDto>(`${APPLIANCE_URL}/${applianceId}/recommendation`, { params: { date } }));
  }

  prices(startUtc: Date, endUtc: Date): Promise<PriceSlotDto[]> {
    return firstValueFrom(
      this.http.get<PriceSlotDto[]>(PRICE_RANGE_URL, { params: { start: startUtc.toISOString(), end: endUtc.toISOString() } }),
    );
  }

  schedule(applianceId: number, date: IsoDate): Promise<ScheduledRunDto> {
    return firstValueFrom(this.http.post<ScheduledRunDto>(RUN_URL, { applianceId, date }));
  }

  cancel(id: number): Promise<ScheduledRunDto> {
    return firstValueFrom(this.http.post<ScheduledRunDto>(`${RUN_URL}/${id}/cancel`, null));
  }
}

const isoDay = new Intl.DateTimeFormat('en-CA', { timeZone: PRICE_TIME_ZONE });

/** Today and the next seven days on the Austrian clock: the dates the backend accepts. */
export function planDates(now = Date.now()): IsoDate[] {
  const today = isoDay.format(now);
  const [y, m, d] = today.split('-').map(Number);
  // Noon UTC never lands on another calendar day, whatever the DST change.
  return Array.from({ length: 8 }, (_, i) => new Date(Date.UTC(y, m - 1, d + i, 12)).toISOString().slice(0, 10));
}

const parts = new Intl.DateTimeFormat('en-GB', {
  timeZone: PRICE_TIME_ZONE, hourCycle: 'h23', year: 'numeric', month: '2-digit', day: '2-digit', hour: '2-digit', minute: '2-digit',
});
/** Minutes Vienna is ahead of UTC at this instant. */
function viennaOffset(ms: number): number {
  const p = Object.fromEntries(parts.formatToParts(ms).map((x) => [x.type, Number(x.value)]));
  return (Date.UTC(p['year'], p['month'] - 1, p['day'], p['hour'], p['minute']) - Math.floor(ms / 60000) * 60000) / 60000;
}

/** A wall-clock time in Vienna on that date ("2026-12-08", "18:00:00") as a UTC instant. */
export function viennaToUtc(date: IsoDate, time: string): Date {
  const [y, m, d] = date.split('-').map(Number);
  const [h, min] = time.split(':').map(Number);
  const wall = Date.UTC(y, m - 1, d, h, min);
  const guess = wall - viennaOffset(wall) * 60000;
  return new Date(wall - viennaOffset(guess) * 60000);
}

/**
 * Cost of running from start to end, the same sum as the backend's CheapestWindowCalculator:
 * kW × hours × price for every slot the run overlaps. null if the prices do not cover the whole run.
 */
export function windowCost(slots: PriceSlotDto[], start: Date, end: Date, powerWatts: number): number | null {
  const sorted = [...slots].sort((a, b) => utc(a.startUtc).getTime() - utc(b.startUtc).getTime());
  let cursor = start.getTime();
  let cost = 0;
  for (const s of sorted) {
    const from = utc(s.startUtc).getTime();
    const to = utc(s.endUtc).getTime();
    if (to <= cursor) continue;
    if (from > cursor) return null; // a gap in the prices
    const until = Math.min(to, end.getTime());
    cost += (powerWatts / 1000) * ((until - cursor) / 3_600_000) * s.priceEurPerKWh;
    cursor = until;
    if (cursor === end.getTime()) return cost;
  }
  return null;
}

const euro = new Intl.NumberFormat('en-GB', { style: 'currency', currency: 'EUR' });
/** Short runs cost fractions of a cent; say so instead of showing €0.00. Prices, and so costs, can be negative. */
export function formatEur(eur: number): string {
  if (eur !== 0 && Math.abs(eur) < 0.005) return eur > 0 ? '< €0.01' : '> −€0.01';
  return euro.format(eur);
}

export const formatRunWindow = (startUtc: string, endUtc: string) =>
  `${formatDay(startUtc)}, ${formatTime(startUtc)}–${formatTime(endUtc)}`;

export type RunGroup = 'upcoming' | 'running' | 'completed' | 'problem';
const GROUP: Record<ScheduledRunStatus, RunGroup> = {
  Pending: 'upcoming', Scheduled: 'upcoming', Running: 'running', Completed: 'completed', Failed: 'problem', Cancelled: 'problem',
};

/** Runs by group. Upcoming soonest first, everything else most recent first. */
export function groupRuns(runs: ScheduledRunDto[]): Record<RunGroup, ScheduledRunDto[]> {
  const by = (dir: 1 | -1) => (a: ScheduledRunDto, b: ScheduledRunDto) => dir * (utc(a.startUtc).getTime() - utc(b.startUtc).getTime());
  const pick = (g: RunGroup) => runs.filter((r) => GROUP[r.status] === g);
  return {
    upcoming: pick('upcoming').sort(by(1)),
    running: pick('running').sort(by(-1)),
    completed: pick('completed').sort(by(-1)),
    problem: pick('problem').sort(by(-1)),
  };
}

/** Same rules as ScheduledRunService.CancelAsync: not started, start still ahead, no switch command sent yet. */
export const canCancel = (r: ScheduledRunDto, now = Date.now()) =>
  (r.status === 'Pending' || r.status === 'Scheduled') &&
  utc(r.startUtc).getTime() > now &&
  r.switchCommands.every((c) => c.status === 'Pending' && c.attemptCount === 0);

/** Why a run failed, from its switch commands. */
export const failureReason = (r: ScheduledRunDto) => r.switchCommands.find((c) => c.lastError)?.lastError ?? '';

/** Refresh quickly while something is about to change (a run is on or starts within two minutes). */
export function refreshDelay(runs: ScheduledRunDto[], now = Date.now()): number {
  const soon = runs.some(
    (r) => r.status === 'Running' || (GROUP[r.status] === 'upcoming' && utc(r.startUtc).getTime() - now < 120_000),
  );
  return soon ? 3_000 : 15_000;
}
