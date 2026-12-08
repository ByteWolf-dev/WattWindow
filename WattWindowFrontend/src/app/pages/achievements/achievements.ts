import { environment } from '../../../environments/environment';
import { AchievementDto } from '../../models/api.models';
import { PRICE_TIME_ZONE, utc } from '../../shared/prices';
import { formatKWh } from '../appliances/appliances';
import { formatEur } from '../runs/runs';

export const ACHIEVEMENT_URL = `${environment.apiUrl}/achievement`;
/** The backend awards achievements once a minute; checking twice as often shows them soon after. */
export const ACHIEVEMENT_REFRESH_MS = 30_000;

/** A value in the achievement's unit: "4 runs", "€0.42", "12.5 kWh". */
export function formatValue(value: number, unit: string): string {
  switch (unit) {
    case 'runs':
      return `${Math.floor(value)} run${Math.floor(value) === 1 ? '' : 's'}`;
    case 'EUR':
      return formatEur(value);
    case 'kWh':
      return formatKWh(value);
    default:
      return `${value.toLocaleString('en-GB', { maximumFractionDigits: 2 })} ${unit}`;
  }
}

/** "4 of 10 runs", "€0.42 of €1.00". */
export const formatProgress = (a: AchievementDto) =>
  a.unit === 'runs' ? `${Math.floor(a.currentValue)} of ${formatValue(a.requiredValue, a.unit)}` : `${formatValue(a.currentValue, a.unit)} of ${formatValue(a.requiredValue, a.unit)}`;

const stamp = new Intl.DateTimeFormat('en-GB', {
  timeZone: PRICE_TIME_ZONE, day: 'numeric', month: 'short', year: 'numeric', hour: '2-digit', minute: '2-digit',
});
export const formatUnlocked = (iso: string) => stamp.format(utc(iso));

/** Goal met but not awarded yet: the backend checks once a minute. */
export const isPending = (a: AchievementDto) => !a.isUnlocked && a.currentValue >= a.requiredValue;

/** Names of achievements unlocked in `next` that were still locked in `prev`. */
export const newlyUnlocked = (prev: AchievementDto[], next: AchievementDto[]) =>
  next.filter((a) => a.isUnlocked && prev.some((p) => p.code === a.code && !p.isUnlocked)).map((a) => a.name);
