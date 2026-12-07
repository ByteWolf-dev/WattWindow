import { Component, computed, input } from '@angular/core';
import { PriceSlotDto } from '../../models/api.models';
import { PriceChart } from '../../shared/price-chart/price-chart';
import { formatCents, formatSlot, summarize } from '../../shared/prices';

/** One day of hourly prices: chart with the cheapest and most expensive hours marked, plus a table view. */
@Component({
  selector: 'app-price-day',
  imports: [PriceChart],
  template: `
    <div class="head">
      <h2>{{ heading() }}</h2>
      @if (summary(); as s) {
        <ul class="legend" aria-label="Legend">
          <li><span class="key cheap"></span>{{ s.highlighted }} cheapest hours</li>
          <li><span class="key expensive"></span>{{ s.highlighted }} most expensive hours</li>
          <li><span class="key normal"></span>Other hours</li>
        </ul>
      }
    </div>

    @if (loading() && !slots().length) {
      <p class="state muted" aria-busy="true">Loading prices…</p>
    } @else if (failed() && !slots().length) {
      <div class="state">
        <p>Prices are unavailable right now.</p>
        <button type="button" class="secondary" (click)="retry()()">Try again</button>
      </div>
    } @else if (summary(); as s) {
      <p class="muted summary">
        Cheapest {{ slot(s.min) }} at <strong>{{ cents(s.min.priceEurPerKWh) }}</strong> ·
        most expensive {{ slot(s.max) }} at <strong>{{ cents(s.max.priceEurPerKWh) }}</strong> ·
        average {{ cents(s.average) }}
      </p>
      <app-price-chart [slots]="slots()" kind="bar" [nowStartUtc]="nowStartUtc()" [label]="heading() + ': hourly prices in cent per kWh. ' + 'Cheapest ' + slot(s.min) + ', most expensive ' + slot(s.max) + '.'" />
      <details>
        <summary>Show as table</summary>
        <table>
          <thead><tr><th scope="col">Hour</th><th scope="col">Price</th><th scope="col"><span class="visually-hidden">Note</span></th></tr></thead>
          <tbody>
            @for (p of slots(); track p.id) {
              <tr>
                <td>{{ slot(p) }}</td>
                <td class="num">{{ cents(p.priceEurPerKWh) }}</td>
                <td>{{ s.levels.get(p.id) === 'cheap' ? 'cheapest' : s.levels.get(p.id) === 'expensive' ? 'most expensive' : '' }}</td>
              </tr>
            }
          </tbody>
        </table>
      </details>
    } @else {
      <p class="state muted">{{ emptyText() }}</p>
    }
  `,
  host: { class: 'card' },
  styles: `
    :host { display: block; }
    .head { display: flex; flex-wrap: wrap; gap: 0.5rem 1.5rem; align-items: baseline; justify-content: space-between; }
    h2 { margin: 0 0 0.5rem; font-size: 1.2rem; }
    .legend { display: flex; flex-wrap: wrap; gap: 0.25rem 1rem; margin: 0; padding: 0; list-style: none; font-size: 0.875rem; color: var(--muted); }
    .key { display: inline-block; width: 10px; height: 10px; border-radius: 2px; margin-right: 0.4rem; }
    .key.cheap { background: var(--chart-cheap); }
    .key.expensive { background: var(--chart-expensive); }
    .key.normal { background: var(--chart-normal); }
    .summary { margin: 0 0 0.75rem; }
    .state { padding: 2rem 0; text-align: center; }
    details { margin-top: 0.75rem; }
  `,
})
export class PriceDay {
  readonly heading = input.required<string>();
  readonly slots = input.required<PriceSlotDto[]>();
  readonly loading = input(false);
  readonly failed = input(false);
  readonly emptyText = input('No prices for this day.');
  readonly nowStartUtc = input<string | null>(null);
  readonly retry = input<() => void>(() => undefined);

  protected readonly summary = computed(() => summarize(this.slots()));
  protected readonly cents = formatCents;
  protected readonly slot = formatSlot;
}
