import { httpResource } from '@angular/common/http';
import { Component, computed } from '@angular/core';
import { RouterLink } from '@angular/router';
import { ApplianceDto, SmartPlugDto } from '../../models/api.models';
import { EmptyState } from '../../shared/empty-state/empty-state';
import { PageHeader } from '../../shared/page-header/page-header';
import {
  APPLIANCE_URL, SMART_PLUG_URL, energyKWh, formatDuration, formatKWh, formatWatts, formatWindow, hhmm, plugLabel, scheduleBlocker,
} from './appliances';

@Component({
  selector: 'app-appliance-list-page',
  imports: [PageHeader, EmptyState, RouterLink],
  template: `
    <app-page-header heading="Appliances" subtitle="What you want to run in the cheapest window">
      <a class="button" routerLink="/appliances/new">Add appliance</a>
    </app-page-header>

    @if (appliances.isLoading() && !list().length) {
      <p class="card muted" aria-busy="true">Loading appliances…</p>
    } @else if (appliances.error()) {
      <div class="card" role="alert">
        <p class="error">Your appliances could not be loaded.</p>
        <button type="button" class="secondary" (click)="appliances.reload()">Try again</button>
      </div>
    } @else if (!list().length) {
      <app-empty-state message="No appliances yet.">
        <p class="muted">Add a dishwasher, washing machine or charger and WattWindow will find the cheapest hours to run it.</p>
        <a class="button" routerLink="/appliances/new">Add your first appliance</a>
      </app-empty-state>
    } @else {
      <ul class="grid list">
        @for (a of list(); track a.id) {
          <li class="card item" [class.off]="!a.isEnabled">
            <h2><a [routerLink]="['/appliances', a.id]">{{ a.name }}</a></h2>
            <p class="facts">{{ duration(a) }} · {{ watts(a) }} · about {{ energy(a) }} per run</p>
            <dl>
              <dt>May run</dt><dd>{{ window(a) }}</dd>
              <dt>Usually starts</dt><dd>{{ time(a.baselineStartLocal) }}</dd>
              <dt>Smart plug</dt><dd>{{ plug(a) }}</dd>
            </dl>
            @if (blocker(a); as why) {
              <p class="warn">{{ why }}</p>
            }
          </li>
        }
      </ul>
    }
  `,
  styles: `
    .list { list-style: none; margin: 0; padding: 0; }
    .item { display: grid; gap: 0.5rem; align-content: start; }
    .item.off { opacity: 0.75; }
    h2 { margin: 0; font-size: 1.15rem; }
    h2 a { color: inherit; text-decoration: none; }
    h2 a:hover { text-decoration: underline; }
    /* The whole card is the link's hit area. */
    .item { position: relative; }
    h2 a::after { content: ''; position: absolute; inset: 0; }
    .facts { margin: 0; color: var(--muted); }
    dl { display: grid; grid-template-columns: auto 1fr; gap: 0.15rem 0.75rem; margin: 0; font-size: 0.9rem; }
    dt { color: var(--muted); }
    dd { margin: 0; }
    .warn { margin: 0; color: var(--warning); font-size: 0.9rem; }
  `,
})
export class ApplianceListPage {
  protected readonly appliances = httpResource<ApplianceDto[]>(() => APPLIANCE_URL, { defaultValue: [] });
  // Plug names are a nice-to-have: the list still works if they can't be loaded.
  protected readonly plugs = httpResource<SmartPlugDto[]>(() => SMART_PLUG_URL);

  protected readonly list = computed(() => (this.appliances.hasValue() ? this.appliances.value() : []));
  private readonly plugList = computed(() => (this.plugs.hasValue() ? this.plugs.value() : undefined));

  protected readonly duration = (a: ApplianceDto) => formatDuration(a.runtimeMinutes);
  protected readonly watts = (a: ApplianceDto) => formatWatts(a.powerWatts);
  protected readonly energy = (a: ApplianceDto) => formatKWh(energyKWh(a.runtimeMinutes, a.powerWatts));
  protected readonly window = (a: ApplianceDto) => formatWindow(a.earliestStartLocal, a.latestEndLocal);
  protected readonly time = hhmm;
  protected readonly plug = (a: ApplianceDto) => plugLabel(a.smartPlugId, this.plugList());
  protected readonly blocker = (a: ApplianceDto) => scheduleBlocker(a, this.plugList());
}
