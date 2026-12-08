import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { environment } from '../../../environments/environment';
import {
  ApplianceDto, CreateSmartPlugDto, IsoDateTime, ScheduledRunDto, ScheduledRunStatus, SmartPlugDto, UpdateSmartPlugDto,
} from '../../models/api.models';
import { formatDay, formatTime, utc } from '../../shared/prices';

import { SMART_PLUG_URL } from '../appliances/appliances';

export { SMART_PLUG_URL };
export const RUN_URL = `${environment.apiUrl}/scheduledrun`;

/** What GET /api/smartplug/{id}/state returns. */
export interface PlugState {
  id: number;
  isOn: boolean | null;
  lastStateUpdateUtc: IsoDateTime | null;
}

@Injectable({ providedIn: 'root' })
export class SmartPlugApi {
  private readonly http = inject(HttpClient);

  create(body: CreateSmartPlugDto): Promise<SmartPlugDto> {
    return firstValueFrom(this.http.post<SmartPlugDto>(SMART_PLUG_URL, body));
  }

  update(id: number, body: UpdateSmartPlugDto): Promise<SmartPlugDto> {
    return firstValueFrom(this.http.put<SmartPlugDto>(`${SMART_PLUG_URL}/${id}`, body));
  }

  remove(id: number): Promise<void> {
    return firstValueFrom(this.http.delete<void>(`${SMART_PLUG_URL}/${id}`));
  }

  /** The backend only publishes the command (202); the plug reports its new state afterwards. */
  switch(id: number, on: boolean): Promise<unknown> {
    return firstValueFrom(this.http.post(`${SMART_PLUG_URL}/${id}/${on ? 'on' : 'off'}`, null));
  }

  state(id: number): Promise<PlugState> {
    return firstValueFrom(this.http.get<PlugState>(`${SMART_PLUG_URL}/${id}/state`));
  }
}

/** Runs in these states lock manual switching (SmartPlugService.SwitchAsync). */
const ACTIVE: readonly ScheduledRunStatus[] = ['Pending', 'Scheduled', 'Running'];
export const isActiveRun = (r: ScheduledRunDto) => ACTIVE.includes(r.status);

export const stateLabel = (isOn: boolean | null) => (isOn === null ? 'Unknown' : isOn ? 'On' : 'Off');

export function ago(iso: IsoDateTime, now = Date.now()): string {
  const s = Math.max(0, (now - utc(iso).getTime()) / 1000);
  if (s < 60) return 'just now';
  if (s < 3600) return `${Math.floor(s / 60)} min ago`;
  if (s < 86400) return `${Math.floor(s / 3600)} h ago`;
  return `${Math.floor(s / 86400)} d ago`;
}

export const formatReport = (iso: IsoDateTime | null, now = Date.now()) =>
  iso ? `Last report ${formatTime(iso)}, ${formatDay(iso)} (${ago(iso, now)})` : 'No state reported yet';

/**
 * Everything the backend would refuse for this plug, in words. Same rules as SmartPlugService:
 * switching is locked by active runs, switching on by a disabled plug, deleting by state, appliances and run history.
 */
export function restrictions(plug: SmartPlugDto, runs: ScheduledRunDto[], appliances: ApplianceDto[]) {
  const mine = runs.filter((r) => r.smartPlugId === plug.id);
  const active = mine.filter(isActiveRun);
  const name = (id: number) => appliances.find((a) => a.id === id)?.name ?? `Appliance #${id}`;
  const users = appliances.filter((a) => a.smartPlugId === plug.id).map((a) => a.name);

  const switching = active.map(
    (r) => `${name(r.applianceId)}: run ${r.status.toLowerCase()} ${formatTime(r.startUtc)}–${formatTime(r.endUtc)}, ${formatDay(r.startUtc)}`,
  );
  const deleting: string[] = [];
  if (plug.isOn !== false) deleting.push(plug.isOn ? 'it is on: switch it off first' : 'it has not reported OFF yet: switch it off first');
  if (users.length) deleting.push(`it is assigned to ${users.join(', ')}`);
  if (mine.length) deleting.push('it has scheduled run history');

  return {
    /** Active runs that lock manual switching. */
    switching,
    canSwitchOn: plug.isSimulated && plug.isEnabled && !active.length,
    canSwitchOff: plug.isSimulated && !active.length,
    deleting,
  };
}
