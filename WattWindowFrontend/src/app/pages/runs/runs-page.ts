import { NgTemplateOutlet } from '@angular/common';
import { HttpErrorResponse, httpResource } from '@angular/common/http';
import { Component, DestroyRef, OnInit, computed, effect, inject, input, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { errorMessage } from '../../core/http-errors';
import { ApplianceDto, IsoDate, RecommendationResponseDto, ScheduledRunDto, SmartPlugDto } from '../../models/api.models';
import { ConfirmDialog } from '../../shared/confirm-dialog';
import { EmptyState } from '../../shared/empty-state/empty-state';
import { PageHeader } from '../../shared/page-header/page-header';
import { formatDay, formatTime } from '../../shared/prices';
import { APPLIANCE_URL, SMART_PLUG_URL, formatDuration, formatKWh, formatWindow, hhmm, scheduleBlocker } from '../appliances/appliances';
import {
  RUN_URL, RunApi, canCancel, failureReason, formatEur, formatRunWindow, groupRuns, planDates, refreshDelay, viennaToUtc, windowCost,
} from './runs';

/** A recommendation, with what the same run would cost at the appliance's usual start time. */
interface Plan {
  appliance: ApplianceDto;
  date: IsoDate;
  rec: RecommendationResponseDto;
  /** null when prices for the usual start time are not published. */
  baseline: number | null;
}

const NO_WINDOW_HINT =
  'A run needs published prices for its whole time. Prices for tomorrow usually appear in the afternoon, later days have none yet, ' +
  "and today's window may already be over. Try another day, or give the appliance a wider time window.";

@Component({
  selector: 'app-runs-page',
  imports: [PageHeader, EmptyState, ReactiveFormsModule, RouterLink, NgTemplateOutlet, ConfirmDialog],
  templateUrl: './runs-page.html',
  styleUrl: './runs-page.css',
})
export class RunsPage implements OnInit {
  private readonly api = inject(RunApi);

  /** ?appliance=ID from the appliance page preselects it. */
  readonly appliance = input<string>();

  protected readonly appliances = httpResource<ApplianceDto[]>(() => APPLIANCE_URL);
  // Only refines the "cannot be scheduled" notes; missing outside development mode.
  protected readonly plugs = httpResource<SmartPlugDto[]>(() => SMART_PLUG_URL);
  protected readonly runs = httpResource<ScheduledRunDto[]>(() => RUN_URL);

  protected readonly applianceList = computed(() => (this.appliances.hasValue() ? this.appliances.value() : []));
  private readonly plugList = computed(() => (this.plugs.hasValue() ? this.plugs.value() : undefined));
  /** The last list that loaded, so a failed refresh does not blank the page. */
  protected readonly runList = signal<ScheduledRunDto[] | null>(null);
  protected readonly groups = computed(() => groupRuns(this.runList() ?? []));
  protected readonly now = signal(Date.now());
  protected readonly dates = computed(() => planDates(this.now()));

  protected readonly form = inject(NonNullableFormBuilder).group({
    applianceId: [null as number | null, Validators.required],
    date: [planDates()[0], Validators.required],
  });
  private readonly picked = signal<number | null>(null);
  protected readonly selected = computed(() => this.applianceList().find((a) => a.id === this.picked()));
  protected readonly selectedBlocker = computed(() => (this.selected() ? this.blocker(this.selected()!) : ''));

  protected readonly plan = signal<Plan | null>(null);
  protected readonly finding = signal(false);
  protected readonly scheduling = signal(false);
  protected readonly planError = signal('');
  protected readonly planHint = signal('');
  protected readonly scheduled = signal('');

  protected readonly confirmCancel = signal<number | null>(null);
  protected readonly cancelling = signal(false);
  protected readonly cancelError = signal<{ id: number; message: string } | null>(null);

  protected readonly blocker = (a: ApplianceDto) => scheduleBlocker(a, this.plugList());
  protected readonly name = (id: number) => this.applianceList().find((a) => a.id === id)?.name ?? `Appliance #${id}`;
  protected readonly dayLabel = (d: IsoDate) => (d === this.dates()[0] ? `Today, ${formatDay(`${d}T12:00:00Z`)}` : formatDay(`${d}T12:00:00Z`));
  protected readonly window = formatRunWindow;
  protected readonly eur = formatEur;
  protected readonly kwh = formatKWh;
  protected readonly duration = formatDuration;
  protected readonly time = formatTime;
  protected readonly hhmm = hhmm;
  protected readonly allowed = (a: ApplianceDto) => formatWindow(a.earliestStartLocal, a.latestEndLocal);
  protected readonly canCancel = (r: ScheduledRunDto) => canCancel(r, this.now());
  protected readonly failure = failureReason;

  constructor() {
    effect(() => {
      if (this.runs.hasValue()) this.runList.set(this.runs.value());
    });
    this.form.valueChanges.pipe(takeUntilDestroyed()).subscribe(() => {
      this.picked.set(this.form.controls.applianceId.value);
      this.plan.set(null);
      this.planError.set('');
      this.planHint.set('');
    });

    // Runs start, finish and fail on their own; poll faster while one is about to change.
    let timer: ReturnType<typeof setTimeout>;
    const next = () => {
      timer = setTimeout(() => {
        this.now.set(Date.now());
        this.runs.reload();
        next();
      }, refreshDelay(this.runList() ?? []));
    };
    next();
    inject(DestroyRef).onDestroy(() => clearTimeout(timer));
  }

  ngOnInit(): void {
    const id = Number(this.appliance());
    if (id) this.form.controls.applianceId.setValue(id);
  }

  async find(): Promise<void> {
    const a = this.selected();
    const date = this.form.controls.date.value;
    if (!a || this.selectedBlocker()) return;
    this.finding.set(true);
    this.planError.set('');
    this.planHint.set('');
    this.scheduled.set('');
    try {
      const [rec, baseline] = await Promise.all([this.api.recommend(a.id, date), this.baselineCost(a, date)]);
      this.plan.set({ appliance: a, date, rec, baseline });
    } catch (err) {
      this.planError.set(errorMessage(err, 'No recommendation could be found.'));
      if (this.noWindow(err)) this.planHint.set(NO_WINDOW_HINT);
    } finally {
      this.finding.set(false);
    }
  }

  async schedule(p: Plan): Promise<void> {
    this.scheduling.set(true);
    this.planError.set('');
    this.planHint.set('');
    try {
      const run = await this.api.schedule(p.appliance.id, p.date);
      const diff = run.estimatedSavingsEur;
      const vs = diff > 0 ? `, ${formatEur(diff)} less than at the usual time` : '';
      this.scheduled.set(`${p.appliance.name} is scheduled for ${formatRunWindow(run.startUtc, run.endUtc)}. Estimated cost ${formatEur(run.estimatedCostEur)}${vs}.`);
      this.plan.set(null);
      this.runs.reload();
    } catch (err) {
      const message = errorMessage(err, 'The run could not be scheduled.');
      this.planError.set(message);
      if (this.noWindow(err)) this.planHint.set(NO_WINDOW_HINT);
      else if (message.includes('conflicting')) this.planHint.set('Each appliance and plug runs one thing at a time. Cancel the other run below, or pick another day.');
      else if (message.includes('no longer in the future')) this.planHint.set('The window started while you were looking. Find the cheapest window again.');
      if (err instanceof HttpErrorResponse && err.status === 409) this.runs.reload();
    } finally {
      this.scheduling.set(false);
    }
  }

  async cancel(r: ScheduledRunDto): Promise<void> {
    this.cancelling.set(true);
    this.cancelError.set(null);
    try {
      await this.api.cancel(r.id);
      this.confirmCancel.set(null);
    } catch (err) {
      if (!(err instanceof HttpErrorResponse && err.status === 404)) {
        this.cancelError.set({ id: r.id, message: errorMessage(err, 'The run could not be cancelled.') });
      } else this.confirmCancel.set(null);
    } finally {
      this.cancelling.set(false);
      this.runs.reload();
    }
  }

  /** What the run would cost starting at the appliance's usual time, as the backend works out its baseline. */
  private async baselineCost(a: ApplianceDto, date: IsoDate): Promise<number | null> {
    const start = viennaToUtc(date, a.baselineStartLocal);
    const end = new Date(start.getTime() + a.runtimeMinutes * 60_000);
    try {
      return windowCost(await this.api.prices(start, end), start, end, a.powerWatts);
    } catch {
      return null;
    }
  }

  /** A 404 with the calculator's message; a bare 404 means the appliance is gone. */
  private noWindow(err: unknown): boolean {
    return err instanceof HttpErrorResponse && typeof err.error === 'string' && err.error.includes('No suitable operating window');
  }
}
