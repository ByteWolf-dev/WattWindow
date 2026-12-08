import { HttpErrorResponse, httpResource } from '@angular/common/http';
import { Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { AbstractControl, NonNullableFormBuilder, ReactiveFormsModule, ValidationErrors, Validators } from '@angular/forms';
import { errorMessage } from '../../core/http-errors';
import { ApplianceDto, ScheduledRunDto, SmartPlugDto } from '../../models/api.models';
import { EmptyState } from '../../shared/empty-state/empty-state';
import { PageHeader } from '../../shared/page-header/page-header';
import { APPLIANCE_URL } from '../appliances/appliances';
import { PlugCard } from './plug-card';
import { RUN_URL, SMART_PLUG_URL, SmartPlugApi } from './smart-plugs';

const notBlank = (c: AbstractControl): ValidationErrors | null => (String(c.value ?? '').trim() ? null : { required: true });
// Scheduled runs switch plugs on their own; this keeps states and restrictions current on an open page.
const REFRESH_MS = 15_000;

@Component({
  selector: 'app-smart-plugs-page',
  imports: [PageHeader, EmptyState, PlugCard, ReactiveFormsModule],
  templateUrl: './smart-plugs-page.html',
  styles: `
    .add { display: grid; gap: 0.75rem; max-width: 560px; margin-bottom: 1.5rem; }
    .add h2 { margin: 0; font-size: 1.15rem; }
    .pair { display: grid; grid-template-columns: minmax(0, 2fr) minmax(0, 1fr); gap: 0.75rem; }
    .add p { margin: 0; font-size: 0.9rem; }
    .hint { color: var(--muted); }
    .actions { display: flex; flex-wrap: wrap; gap: 0.5rem; }
    .list { list-style: none; margin: 0; padding: 0; }
    .note { margin: 0 0 1rem; }
    @media (max-width: 480px) { .pair { grid-template-columns: 1fr; } }
  `,
})
export class SmartPlugsPage {
  private readonly api = inject(SmartPlugApi);

  protected readonly plugs = httpResource<SmartPlugDto[]>(() => SMART_PLUG_URL);
  // Both only add restriction details: the plugs still show if either fails.
  protected readonly appliances = httpResource<ApplianceDto[]>(() => APPLIANCE_URL, { defaultValue: [] });
  protected readonly runs = httpResource<ScheduledRunDto[]>(() => RUN_URL, { defaultValue: [] });

  protected readonly list = computed(() => (this.plugs.hasValue() ? this.plugs.value() : []));
  protected readonly applianceList = computed(() => (this.appliances.hasValue() ? this.appliances.value() : []));
  protected readonly runList = computed(() => (this.runs.hasValue() ? this.runs.value() : []));
  /** The plug endpoints exist only while the backend runs in Development (simulated plugs). */
  protected readonly unavailable = computed(() => {
    const err = this.plugs.error();
    return err instanceof HttpErrorResponse && err.status === 404;
  });
  protected readonly detailsMissing = computed(() => !!this.appliances.error() || !!this.runs.error());

  protected readonly adding = signal(false);
  protected readonly busy = signal(false);
  protected readonly error = signal('');
  protected readonly added = signal('');
  protected readonly form = inject(NonNullableFormBuilder).group({
    name: ['', [notBlank, Validators.maxLength(100)]],
    deviceNumber: [null as number | null, [Validators.required, Validators.min(1), Validators.max(2147483647), Validators.pattern(/^\d+$/)]],
  });

  constructor() {
    const timer = setInterval(() => this.reload(), REFRESH_MS);
    inject(DestroyRef).onDestroy(() => clearInterval(timer));
  }

  reload(): void {
    this.plugs.reload();
    this.appliances.reload();
    this.runs.reload();
  }

  startAdd(): void {
    this.form.reset();
    this.error.set('');
    this.added.set('');
    this.adding.set(true);
  }

  async create(): Promise<void> {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    this.busy.set(true);
    this.error.set('');
    const { name, deviceNumber } = this.form.getRawValue();
    try {
      const plug = await this.api.create({ name: name.trim(), deviceNumber: deviceNumber! });
      this.added.set(`${plug.name} was added. Switch it off once so it reports a state.`);
      this.adding.set(false);
      this.plugs.reload();
    } catch (err) {
      this.error.set(errorMessage(err, 'The plug could not be added.'));
    } finally {
      this.busy.set(false);
    }
  }
}
