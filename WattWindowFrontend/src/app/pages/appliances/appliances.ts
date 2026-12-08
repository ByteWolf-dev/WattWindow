import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { environment } from '../../../environments/environment';
import { ApplianceDto, CreateApplianceDto, SmartPlugDto, TimeOfDay, UpdateApplianceDto } from '../../models/api.models';

export const APPLIANCE_URL = `${environment.apiUrl}/appliance`;
export const SMART_PLUG_URL = `${environment.apiUrl}/smartplug`;

/** Create, update and delete; the pages read lists and single appliances with httpResource. */
@Injectable({ providedIn: 'root' })
export class ApplianceApi {
  private readonly http = inject(HttpClient);

  create(body: CreateApplianceDto): Promise<ApplianceDto> {
    return firstValueFrom(this.http.post<ApplianceDto>(APPLIANCE_URL, body));
  }

  update(id: number, body: UpdateApplianceDto): Promise<ApplianceDto> {
    return firstValueFrom(this.http.put<ApplianceDto>(`${APPLIANCE_URL}/${id}`, body));
  }

  remove(id: number): Promise<void> {
    return firstValueFrom(this.http.delete<void>(`${APPLIANCE_URL}/${id}`));
  }
}

const DAY_MINUTES = 24 * 60;

/** "HH:mm:ss" from the API to "HH:mm" for <input type="time"> and display. */
export const hhmm = (t: TimeOfDay): string => t.slice(0, 5);
/** "HH:mm" from <input type="time"> to the API's TimeOnly format. */
export const toApiTime = (t: string): TimeOfDay => (t.length === 5 ? `${t}:00` : t);
const minutesOfDay = (t: string): number => {
  const [h, m] = t.split(':').map(Number);
  return h * 60 + m;
};

/** Length of the operating window. An end at or before the start runs past midnight, as in the backend. */
export function windowMinutes(start: string, end: string): number {
  const d = minutesOfDay(end) - minutesOfDay(start);
  return d > 0 ? d : d + DAY_MINUTES;
}

export function formatWindow(start: string, end: string): string {
  const range = `${hhmm(start)}–${hhmm(end)}`;
  if (minutesOfDay(start) === minutesOfDay(end)) return `${range} (all day)`;
  return minutesOfDay(end) < minutesOfDay(start) ? `${range} (past midnight)` : range;
}

export function formatDuration(minutes: number): string {
  const h = Math.floor(minutes / 60);
  const m = minutes % 60;
  if (h && m) return `${h} h ${m} min`;
  return h ? `${h} h` : `${m} min`;
}

export const energyKWh = (runtimeMinutes: number, powerWatts: number): number => (runtimeMinutes / 60) * (powerWatts / 1000);
export const formatKWh = (kWh: number): string => `${kWh.toLocaleString('en-GB', { maximumFractionDigits: kWh < 10 ? 2 : 1 })} kWh`;
export const formatWatts = (w: number): string => `${w.toLocaleString('en-GB')} W`;

export function plugLabel(id: number | null, plugs: SmartPlugDto[] | undefined): string {
  if (id === null) return 'No smart plug';
  const plug = plugs?.find((p) => p.id === id);
  if (!plug) return `Smart plug #${id}`;
  return plug.isEnabled ? plug.name : `${plug.name} (disabled)`;
}

/** Why the scheduler would refuse this appliance (same checks as ScheduledRunService), or '' if it can be scheduled. */
export function scheduleBlocker(a: ApplianceDto, plugs: SmartPlugDto[] | undefined): string {
  if (!a.isEnabled) return 'Disabled, so it will not be scheduled.';
  if (a.smartPlugId === null) return 'No smart plug yet: assign one to schedule runs.';
  const plug = plugs?.find((p) => p.id === a.smartPlugId);
  if (plug && !plug.isEnabled) return 'Its smart plug is disabled.';
  return '';
}
