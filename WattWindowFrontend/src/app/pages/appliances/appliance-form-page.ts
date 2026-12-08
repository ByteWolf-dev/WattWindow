import { HttpErrorResponse, httpResource } from '@angular/common/http';
import { Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { AbstractControl, NonNullableFormBuilder, ReactiveFormsModule, ValidationErrors, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { errorMessage } from '../../core/http-errors';
import { ApplianceDto, CreateApplianceDto, SmartPlugDto } from '../../models/api.models';
import { PageHeader } from '../../shared/page-header/page-header';
import {
  APPLIANCE_URL, ApplianceApi, SMART_PLUG_URL, energyKWh, formatDuration, formatKWh, formatWatts, formatWindow, hhmm, plugLabel,
  toApiTime, windowMinutes,
} from './appliances';

const notBlank = (c: AbstractControl): ValidationErrors | null => (String(c.value ?? '').trim() ? null : { required: true });
const wholeNumber = Validators.pattern(/^\d+$/);

/** Same rule as ApplianceService.ValidateOperatingWindow: the runtime must fit between earliest start and latest end. */
const runtimeFitsWindow = (group: AbstractControl): ValidationErrors | null => {
  const { runtimeMinutes, earliestStartLocal, latestEndLocal } = group.value as Partial<FormValue>;
  if (!runtimeMinutes || !earliestStartLocal || !latestEndLocal) return null;
  return runtimeMinutes > windowMinutes(earliestStartLocal, latestEndLocal) ? { runtimeTooLong: true } : null;
};

interface FormValue {
  name: string;
  runtimeMinutes: number | null;
  powerWatts: number | null;
  earliestStartLocal: string;
  latestEndLocal: string;
  baselineStartLocal: string;
  smartPlugId: number | null;
  isEnabled: boolean;
}

/** Create (/appliances/new) and edit (/appliances/:id/edit) share this form. */
@Component({
  selector: 'app-appliance-form-page',
  imports: [PageHeader, ReactiveFormsModule, RouterLink],
  templateUrl: './appliance-form-page.html',
  styleUrl: './appliance-form-page.css',
})
export class ApplianceFormPage {
  private readonly api = inject(ApplianceApi);
  private readonly router = inject(Router);

  /** Route parameter; missing when creating. */
  readonly id = input<string>();

  protected readonly form = inject(NonNullableFormBuilder).group(
    {
      name: ['', [notBlank, Validators.maxLength(100)]],
      runtimeMinutes: [120 as number | null, [Validators.required, Validators.min(1), Validators.max(1440), wholeNumber]],
      powerWatts: [1000 as number | null, [Validators.required, Validators.min(1), Validators.max(100000), wholeNumber]],
      earliestStartLocal: ['08:00', Validators.required],
      latestEndLocal: ['20:00', Validators.required],
      baselineStartLocal: ['18:00', Validators.required],
      smartPlugId: [null as number | null],
      isEnabled: [true],
    },
    { validators: runtimeFitsWindow },
  );
  private readonly value = toSignal(this.form.valueChanges, { initialValue: this.form.getRawValue() });
  private readonly status = toSignal(this.form.statusChanges, { initialValue: this.form.status });
  private readonly attempted = signal(false);
  /** Goes away by itself once the marked fields are fixed. */
  protected readonly fixFields = computed(() => this.attempted() && this.status() === 'INVALID');

  protected readonly appliance = httpResource<ApplianceDto>(() => (this.id() ? `${APPLIANCE_URL}/${this.id()}` : undefined));
  protected readonly plugs = httpResource<SmartPlugDto[]>(() => SMART_PLUG_URL);
  protected readonly plugList = computed(() => (this.plugs.hasValue() ? this.plugs.value() : []));
  /** The saved plug stays selectable even when the plug list can't be loaded or no longer contains it. */
  protected readonly unknownPlugId = computed(() => {
    const id = this.loadedPlugId();
    return id !== null && !this.plugList().some((p) => p.id === id) ? id : null;
  });
  private readonly loadedPlugId = signal<number | null>(null);
  protected readonly loaded = signal(false);

  protected readonly busy = signal(false);
  protected readonly error = signal('');

  protected readonly usage = computed(() => {
    const { runtimeMinutes: min, powerWatts: w } = this.value();
    if (!min || !w || min < 1 || w < 1) return '';
    return `${formatDuration(min)} at ${formatWatts(w)} uses about ${formatKWh(energyKWh(min, w))} per run.`;
  });
  protected readonly windowText = computed(() => {
    const { earliestStartLocal: s, latestEndLocal: e } = this.value();
    if (!s || !e) return '';
    return `Window ${formatWindow(s, e)}: ${formatDuration(windowMinutes(s, e))} to fit the run in.`;
  });
  protected readonly tooLongText = computed(() => {
    const { runtimeMinutes: min, earliestStartLocal: s, latestEndLocal: e } = this.value();
    return min && s && e ? `The runtime (${formatDuration(min)}) is longer than this ${formatDuration(windowMinutes(s, e))} window.` : '';
  });
  protected readonly plugName = (id: number) => plugLabel(id, this.plugList());

  constructor() {
    // Fill the form once when editing; later reloads must not overwrite what the user typed.
    effect(() => {
      if (!this.appliance.hasValue() || untracked(this.loaded)) return;
      const a = this.appliance.value();
      this.form.setValue({
        name: a.name,
        runtimeMinutes: a.runtimeMinutes,
        powerWatts: a.powerWatts,
        earliestStartLocal: hhmm(a.earliestStartLocal),
        latestEndLocal: hhmm(a.latestEndLocal),
        baselineStartLocal: hhmm(a.baselineStartLocal),
        smartPlugId: a.smartPlugId,
        isEnabled: a.isEnabled,
      });
      this.loadedPlugId.set(a.smartPlugId);
      this.loaded.set(true);
    });
  }

  protected readonly notFound = (err: unknown) => err instanceof HttpErrorResponse && err.status === 404;
  protected readonly invalid = (name: keyof FormValue) => {
    const c = this.form.controls[name];
    return c.invalid && c.touched;
  };

  async submit(): Promise<void> {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      this.attempted.set(true);
      return;
    }
    this.busy.set(true);
    this.error.set('');
    const v = this.form.getRawValue();
    const body: CreateApplianceDto = {
      name: v.name.trim(),
      runtimeMinutes: v.runtimeMinutes!,
      powerWatts: v.powerWatts!,
      earliestStartLocal: toApiTime(v.earliestStartLocal),
      latestEndLocal: toApiTime(v.latestEndLocal),
      baselineStartLocal: toApiTime(v.baselineStartLocal),
      smartPlugId: v.smartPlugId,
      isEnabled: v.isEnabled,
    };
    try {
      const id = this.id();
      const saved = id ? await this.api.update(Number(id), body) : await this.api.create(body);
      await this.router.navigate(['/appliances', saved.id]);
    } catch (err) {
      if (err instanceof HttpErrorResponse && err.status === 404) {
        this.error.set('This appliance no longer exists. It may have been deleted.');
      } else {
        this.error.set(errorMessage(err, 'The appliance could not be saved.'));
        // A 409 or "plug unavailable" means the plug list is stale.
        if (err instanceof HttpErrorResponse && err.status < 500) this.plugs.reload();
      }
    } finally {
      this.busy.set(false);
    }
  }
}
