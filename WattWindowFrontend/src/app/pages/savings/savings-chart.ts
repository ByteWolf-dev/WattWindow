import { Component, DestroyRef, ElementRef, computed, effect, inject, input, signal, viewChild } from '@angular/core';
import { BarController, BarElement, CategoryScale, Chart, ChartConfiguration, LinearScale, Tooltip } from 'chart.js';
import { formatEur } from '../runs/runs';

Chart.register(BarController, BarElement, CategoryScale, LinearScale, Tooltip);

export interface SavingsBar {
  label: string;
  /** Full month name for the tooltip. */
  title: string;
  savingsEur: number;
  runs: number;
  selected: boolean;
}

/**
 * Estimated savings per month. Polarity is the colour's job: saved above zero, cost more below,
 * with a zero line between them. The selected month is the only bar with its value printed.
 */
@Component({
  selector: 'app-savings-chart',
  template: `<div class="plot"><canvas #canvas role="img" [attr.aria-label]="label()"></canvas></div>`,
  styles: `.plot { position: relative; height: 240px; }`,
})
export class SavingsChart {
  readonly bars = input.required<SavingsBar[]>();
  readonly label = input.required<string>();

  private readonly canvas = viewChild.required<ElementRef<HTMLCanvasElement>>('canvas');
  private readonly dark = signal(false);
  private readonly config = computed(() => (this.dark(), this.build()));

  constructor() {
    const scheme = matchMedia('(prefers-color-scheme: dark)');
    const onScheme = () => this.dark.set(scheme.matches);
    onScheme();
    scheme.addEventListener('change', onScheme);
    let chart: Chart | undefined;
    effect(() => {
      const config = this.config();
      chart?.destroy();
      chart = new Chart(this.canvas().nativeElement, config as ChartConfiguration);
    });
    inject(DestroyRef).onDestroy(() => {
      chart?.destroy();
      scheme.removeEventListener('change', onScheme);
    });
  }

  private build(): ChartConfiguration<'bar'> {
    const bars = this.bars();
    const css = getComputedStyle(this.canvas().nativeElement);
    const v = (name: string) => css.getPropertyValue(name).trim();
    const c = { saved: v('--chart-cheap'), lost: v('--chart-expensive'), grid: v('--chart-grid'), text: v('--muted'), ink: v('--text') };

    return {
      type: 'bar',
      data: {
        labels: bars.map((b) => b.label),
        datasets: [{
          data: bars.map((b) => b.savingsEur),
          backgroundColor: bars.map((b) => (b.savingsEur < 0 ? c.lost : c.saved)),
          borderRadius: 4,
          borderSkipped: 'start',
          maxBarThickness: 28,
          categoryPercentage: 0.9,
          barPercentage: 0.9,
        }],
      },
      plugins: [{
        id: 'selectedValue',
        afterDatasetsDraw: (chart) => {
          const i = bars.findIndex((b) => b.selected);
          if (i < 0 || !bars[i].runs) return;
          const bar = chart.getDatasetMeta(0).data[i];
          const below = bars[i].savingsEur < 0;
          const { ctx } = chart;
          ctx.save();
          ctx.fillStyle = c.ink;
          ctx.font = '600 12px system-ui, sans-serif';
          ctx.textAlign = 'center';
          ctx.textBaseline = below ? 'top' : 'bottom';
          ctx.fillText(formatEur(bars[i].savingsEur), bar.x, bar.y + (below ? 4 : -4));
          ctx.restore();
        },
      }],
      options: {
        responsive: true,
        maintainAspectRatio: false,
        animation: false,
        layout: { padding: { top: 20, bottom: 4 } },
        plugins: {
          legend: { display: false },
          tooltip: {
            displayColors: false,
            callbacks: {
              title: (items) => bars[items[0].dataIndex].title,
              label: (item) => {
                const b = bars[item.dataIndex];
                if (!b.runs) return 'No completed runs';
                const what = b.savingsEur < 0 ? `${formatEur(-b.savingsEur)} more than at the usual time` : `${formatEur(b.savingsEur)} saved`;
                return `${what} (estimated), ${b.runs} run${b.runs === 1 ? '' : 's'}`;
              },
            },
          },
        },
        scales: {
          x: {
            grid: { display: false },
            border: { display: false },
            ticks: { color: c.text, maxRotation: 0, autoSkipPadding: 8, font: (ctx) => ({ weight: bars[ctx.index]?.selected ? 700 : 400 }) },
          },
          y: {
            beginAtZero: true,
            grid: { color: (ctx) => (ctx.tick.value === 0 ? c.text : c.grid) },
            border: { display: false },
            ticks: { color: c.text, maxTicksLimit: 6, callback: (value) => formatEur(Number(value)) },
          },
        },
      },
    };
  }
}
