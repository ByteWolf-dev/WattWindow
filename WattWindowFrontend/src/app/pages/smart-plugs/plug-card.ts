import { HttpErrorResponse } from '@angular/common/http';
import { Component, computed, inject, input, linkedSignal, output, signal } from '@angular/core';
import { AbstractControl, NonNullableFormBuilder, ReactiveFormsModule, ValidationErrors, Validators } from '@angular/forms';
import { ConfirmDialog } from '../../shared/confirm-dialog';
import { errorMessage } from '../../core/http-errors';
import { ApplianceDto, ScheduledRunDto, SmartPlugDto } from '../../models/api.models';
import { PlugState, SmartPlugApi, formatReport, restrictions, stateLabel } from './smart-plugs';

const notBlank = (c: AbstractControl): ValidationErrors | null => (String(c.value ?? '').trim() ? null : { required: true });

/** How long to wait for the simulator to report a switched state. Tests shorten it. */
export const STATE_POLL = { intervalMs: 1000, tries: 10 };

/** One smart plug: state, manual switch, edit, delete and what the backend would refuse. */
@Component({
  selector: 'app-plug-card',
  imports: [ReactiveFormsModule, ConfirmDialog],
  templateUrl: './plug-card.html',
  styleUrl: './plug-card.css',
  host: { class: 'card' },
})
export class PlugCard {
  private readonly api = inject(SmartPlugApi);

  readonly plug = input.required<SmartPlugDto>();
  readonly runs = input<ScheduledRunDto[]>([]);
  readonly appliances = input<ApplianceDto[]>([]);
  /** Ask the page to reload plugs (after a change) or drop this one (after delete). */
  readonly changed = output<void>();

  /** A state fetched while waiting for a switch; reset whenever the page delivers fresh plug data. */
  private readonly live = linkedSignal<SmartPlugDto, PlugState | null>({ source: this.plug, computation: () => null });
  protected readonly isOn = computed(() => (this.live() ?? this.plug()).isOn);
  protected readonly reported = computed(() => (this.live() ?? this.plug()).lastStateUpdateUtc);
  protected readonly stateText = computed(() => stateLabel(this.isOn()));
  protected readonly reportText = computed(() => formatReport(this.reported()));
  protected readonly limits = computed(() =>
    restrictions({ ...this.plug(), isOn: this.isOn() }, this.runs(), this.appliances()),
  );

  protected readonly busy = signal(false);
  protected readonly waitingFor = signal<'ON' | 'OFF' | null>(null);
  protected readonly message = signal('');
  protected readonly error = signal('');
  protected readonly editing = signal(false);
  protected readonly confirming = signal(false);

  protected readonly form = inject(NonNullableFormBuilder).group({
    name: ['', [notBlank, Validators.maxLength(100)]],
    isEnabled: [true],
  });

  protected stateKey(): string {
    return this.stateText().toLowerCase();
  }

  async switchTo(on: boolean): Promise<void> {
    this.busy.set(true);
    this.error.set('');
    this.message.set('');
    const id = this.plug().id;
    try {
      await this.api.switch(id, on);
      this.waitingFor.set(on ? 'ON' : 'OFF');
      for (let i = 0; i < STATE_POLL.tries; i++) {
        await new Promise((r) => setTimeout(r, STATE_POLL.intervalMs));
        const state = await this.api.state(id);
        this.live.set(state);
        if (state.isOn === on) break;
      }
      if (this.isOn() !== on) this.message.set(`The plug has not reported ${on ? 'ON' : 'OFF'} yet. Check again in a moment.`);
      this.changed.emit();
    } catch (err) {
      this.error.set(errorMessage(err, 'The command could not be sent.'));
      this.changed.emit(); // a 409 usually means a run just started: refresh the restrictions
    } finally {
      this.waitingFor.set(null);
      this.busy.set(false);
    }
  }

  startEdit(): void {
    this.form.reset({ name: this.plug().name, isEnabled: this.plug().isEnabled });
    this.error.set('');
    this.message.set('');
    this.confirming.set(false);
    this.editing.set(true);
  }

  async save(): Promise<void> {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    this.busy.set(true);
    this.error.set('');
    const { name, isEnabled } = this.form.getRawValue();
    try {
      await this.api.update(this.plug().id, { name: name.trim(), isEnabled });
      this.editing.set(false);
      this.changed.emit();
    } catch (err) {
      this.error.set(errorMessage(err, 'The plug could not be saved.'));
    } finally {
      this.busy.set(false);
    }
  }

  askDelete(): void {
    this.error.set('');
    this.message.set('');
    this.editing.set(false);
    this.confirming.set(true);
  }

  async remove(): Promise<void> {
    this.busy.set(true);
    this.error.set('');
    try {
      await this.api.remove(this.plug().id);
      this.changed.emit();
    } catch (err) {
      if (err instanceof HttpErrorResponse && err.status === 404) {
        this.changed.emit(); // already gone
        return;
      }
      this.error.set(errorMessage(err, 'The plug could not be deleted.'));
      this.changed.emit();
    } finally {
      this.busy.set(false);
    }
  }
}
