import { Component, DestroyRef, ElementRef, computed, effect, inject, input, signal, viewChild } from '@angular/core';
import {
  BarController, BarElement, CategoryScale, Chart, ChartConfiguration, LinearScale, LineController, LineElement, Plugin,
  PointElement, Tooltip,
} from 'chart.js';
import { PriceSlotDto } from '../../models/api.models';
import { PriceLevel, dayTickLabels, formatCents, formatDay, formatSlot, formatTime, onTimeGrid, summarize, toCents, utc } from '../prices';

Chart.register(BarController, BarElement, LineController, LineElement, PointElement, CategoryScale, LinearScale, Tooltip);

const LEVEL_NAMES: Record<PriceLevel, string> = { cheap: 'one of the cheapest', normal: '', expensive: 'one of the most expensive' };

/**
 * Hourly prices in ct/kWh. "bar": one day, cheapest and most expensive hours coloured and their values printed.
 * "line": a longer history. Colours come from the --chart-* tokens in styles.css, so dark mode gets its own steps.
 */
@Component({
  selector: 'app-price-chart',
  template: `<div class="plot"><canvas #canvas role="img" [attr.aria-label]="label()"></canvas></div>`,
  styles: `.plot { position: relative; height: 260px; }`,
})
export class PriceChart {
  readonly slots = input.required<PriceSlotDto[]>();
  readonly kind = input<'bar' | 'line'>('bar');
  /** Screen readers get this; the table under each chart has the numbers. */
  readonly label = input.required<string>();
  /** Start of the slot that is running now; its axis label reads "now". */
  readonly nowStartUtc = input<string | null>(null);

  private readonly canvas = viewChild.required<ElementRef<HTMLCanvasElement>>('canvas');
  private readonly dark = signal(false);
  private readonly config = computed<ChartConfiguration>(() =>
    (this.dark(), this.kind() === 'bar' ? this.barConfig() : this.lineConfig()) as ChartConfiguration,
  );

  constructor() {
    const scheme = matchMedia('(prefers-color-scheme: dark)');
    const onScheme = () => this.dark.set(scheme.matches);
    onScheme();
    scheme.addEventListener('change', onScheme);

    let chart: Chart | undefined;
    effect(() => {
      const config = this.config();
      chart?.destroy();
      chart = new Chart(this.canvas().nativeElement, config);
    });
    inject(DestroyRef).onDestroy(() => {
      chart?.destroy();
      scheme.removeEventListener('change', onScheme);
    });
  }

  private colors() {
    const css = getComputedStyle(this.canvas().nativeElement);
    const v = (name: string) => css.getPropertyValue(name).trim();
    return {
      normal: v('--chart-normal'), cheap: v('--chart-cheap'), expensive: v('--chart-expensive'),
      grid: v('--chart-grid'), text: v('--muted'), ink: v('--text'), surface: v('--surface'),
    };
  }

  private barConfig(): ChartConfiguration<'bar'> {
    const slots = this.slots();
    const summary = summarize(slots);
    const c = this.colors();
    const level = (s: PriceSlotDto) => summary?.levels.get(s.id) ?? 'normal';
    const now = this.nowStartUtc();

    // Selective direct labels: only the cheapest and the most expensive bar carry their value.
    const extremes: Plugin<'bar'> = {
      id: 'extremes',
      afterDatasetsDraw: (chart) => {
        if (!summary || summary.min.priceEurPerKWh === summary.max.priceEurPerKWh) return;
        const { ctx } = chart;
        ctx.save();
        ctx.fillStyle = c.ink;
        ctx.font = '600 12px system-ui, sans-serif';
        ctx.textAlign = 'center';
        for (const slot of [summary.min, summary.max]) {
          const bar = chart.getDatasetMeta(0).data[slots.indexOf(slot)];
          const negative = slot.priceEurPerKWh < 0;
          ctx.textBaseline = negative ? 'top' : 'bottom';
          ctx.fillText(toCents(slot.priceEurPerKWh).toFixed(1), bar.x, bar.y + (negative ? 4 : -4));
        }
        ctx.restore();
      },
    };

    return {
      type: 'bar',
      data: {
        labels: slots.map((s) => (s.startUtc === now ? 'now' : formatTime(s.startUtc).slice(0, 2))),
        datasets: [{
          data: slots.map((s) => toCents(s.priceEurPerKWh)),
          backgroundColor: slots.map((s) => c[level(s)]),
          borderRadius: 4,
          borderSkipped: 'start',
          maxBarThickness: 24,
          categoryPercentage: 0.92,
          barPercentage: 0.92,
        }],
      },
      plugins: [extremes],
      options: {
        responsive: true,
        maintainAspectRatio: false,
        animation: false,
        layout: { padding: { top: 20 } },
        plugins: {
          legend: { display: false },
          tooltip: {
            displayColors: false,
            callbacks: {
              title: (items) => formatSlot(slots[items[0].dataIndex]),
              label: (item) => formatCents(slots[item.dataIndex].priceEurPerKWh),
              footer: (items) => LEVEL_NAMES[level(slots[items[0].dataIndex])],
            },
          },
        },
        scales: {
          x: { grid: { display: false }, ticks: { color: c.text, maxRotation: 0, autoSkipPadding: 6 }, border: { color: c.grid } },
          y: {
            beginAtZero: true,
            grid: { color: c.grid },
            border: { display: false },
            ticks: { color: c.text, maxTicksLimit: 6 },
            title: { display: true, text: 'ct/kWh', color: c.text },
          },
        },
      },
    };
  }

  private lineConfig(): ChartConfiguration<'line'> {
    const grid = onTimeGrid(this.slots());
    const c = this.colors();
    const first = grid[0];
    const start = first ? utc(first.startUtc).getTime() : 0;
    const step = first ? utc(first.endUtc).getTime() - start : 0;
    // Roughly one day label per 90px, so they never overlap on a phone.
    const ticks = dayTickLabels(grid, start, step, Math.floor(this.canvas().nativeElement.parentElement!.clientWidth / 90) || 8);
    const at = (i: number) => grid[i];
    return {
      type: 'line',
      data: {
        labels: ticks,
        datasets: [{
          data: grid.map((s) => (s ? toCents(s.priceEurPerKWh) : null)),
          spanGaps: false,
          borderColor: c.normal,
          borderWidth: 2,
          pointRadius: 0,
          pointHoverRadius: 5,
          pointHoverBorderColor: c.surface,
          pointHoverBorderWidth: 2,
          pointHoverBackgroundColor: c.normal,
          tension: 0,
          stepped: 'before',
        }],
      },
      options: {
        responsive: true,
        maintainAspectRatio: false,
        animation: false,
        interaction: { mode: 'index', intersect: false },
        plugins: {
          legend: { display: false },
          tooltip: {
            displayColors: false,
            callbacks: {
              title: (items) => {
                const s = at(items[0].dataIndex);
                return s ? `${formatDay(s.startUtc)}, ${formatSlot(s)}` : '';
              },
              label: (item) => {
                const s = at(item.dataIndex);
                return s ? formatCents(s.priceEurPerKWh) : 'no price stored';
              },
            },
          },
        },
        scales: {
          x: {
            grid: { display: false },
            border: { color: c.grid },
            ticks: {
              color: c.text,
              maxRotation: 0,
              // Labels are pre-thinned to one per day (or every n-th day); blank ones draw nothing.
              autoSkip: false,
              callback: (_v, i) => ticks[i] || null,
            },
          },
          y: {
            grid: { color: c.grid },
            border: { display: false },
            ticks: { color: c.text, maxTicksLimit: 6 },
            title: { display: true, text: 'ct/kWh', color: c.text },
          },
        },
      },
    };
  }
}

