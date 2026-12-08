import { HttpErrorResponse, httpResource } from '@angular/common/http';
import { Component, ElementRef, Injector, afterNextRender, computed, inject, input, signal, viewChild } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { errorMessage } from '../../core/http-errors';
import { ApplianceDto, SmartPlugDto } from '../../models/api.models';
import { PageHeader } from '../../shared/page-header/page-header';
import {
  APPLIANCE_URL, ApplianceApi, SMART_PLUG_URL, energyKWh, formatDuration, formatKWh, formatWatts, formatWindow, hhmm, plugLabel,
  scheduleBlocker,
} from './appliances';

@Component({
  selector: 'app-appliance-detail-page',
  imports: [PageHeader, RouterLink],
  template: `
    <p><a routerLink="/appliances">← All appliances</a></p>

    @if (appliance.isLoading() && !current()) {
      <p class="card muted" aria-busy="true">Loading appliance…</p>
    } @else if (appliance.error(); as err) {
      <div class="card" role="alert">
        @if (notFound(err)) {
          <p>This appliance does not exist (anymore).</p>
        } @else {
          <p class="error">The appliance could not be loaded.</p>
          <button type="button" class="secondary" (click)="appliance.reload()">Try again</button>
        }
      </div>
    } @else if (current(); as a) {
      <app-page-header [heading]="a.name" [subtitle]="a.isEnabled ? 'Enabled for scheduling' : 'Disabled'">
        @if (!blocker()) {
          <a class="button" routerLink="/runs" [queryParams]="{ appliance: a.id }">Plan a run</a>
        }
        <a class="button secondary" [routerLink]="['/appliances', a.id, 'edit']">Edit</a>
        <button type="button" class="danger" (click)="askDelete()" [disabled]="confirming()">Delete</button>
      </app-page-header>

      @if (confirming()) {
        <section #confirmBox tabindex="-1" class="card confirm" role="alertdialog" aria-labelledby="del-title" aria-describedby="del-text">
          <h2 id="del-title">Delete {{ a.name }}?</h2>
          <p id="del-text">This cannot be undone.</p>
          @if (deleteError()) {
            <p class="error" role="alert">{{ deleteError() }}</p>
          }
          <div class="actions">
            @if (hasHistory() && a.isEnabled) {
              <button type="button" (click)="disableInstead(a)" [disabled]="busy()">Disable instead</button>
            }
            @if (!hasHistory()) {
              <button type="button" class="danger" (click)="remove(a)" [disabled]="busy()">
                {{ busy() ? 'Deleting…' : 'Yes, delete' }}
              </button>
            }
            <button type="button" class="secondary" (click)="confirming.set(false)" [disabled]="busy()">Keep it</button>
          </div>
        </section>
      }

      @if (blocker()) {
        <p class="card warn">{{ blocker() }}</p>
      }

      <dl class="card facts">
        <dt>Runtime</dt><dd>{{ duration(a) }}</dd>
        <dt>Power</dt><dd>{{ watts(a) }}</dd>
        <dt>Energy per run</dt><dd>about {{ energy(a) }}</dd>
        <dt>May run</dt><dd>{{ window(a) }}</dd>
        <dt>Usually starts</dt><dd>{{ time(a.baselineStartLocal) }} <span class="muted">(savings are compared with this time)</span></dd>
        <dt>Smart plug</dt><dd>{{ plug(a) }}</dd>
      </dl>
    }
  `,
  styles: `
    p:first-child { margin-top: 0; }
    .facts { display: grid; grid-template-columns: max-content 1fr; gap: 0.5rem 1.5rem; margin: 0; }
    dt { color: var(--muted); }
    dd { margin: 0; }
    .warn { color: var(--warning); margin: 0 0 1rem; }
    .confirm { margin-bottom: 1rem; border-color: var(--danger); }
    .confirm h2 { margin: 0 0 0.25rem; font-size: 1.15rem; }
    .actions { display: flex; flex-wrap: wrap; gap: 0.5rem; margin-top: 0.75rem; }
    @media (max-width: 480px) { .facts { grid-template-columns: 1fr; gap: 0 1rem; } dd { margin-bottom: 0.5rem; } }
  `,
})
export class ApplianceDetailPage {
  private readonly api = inject(ApplianceApi);
  private readonly router = inject(Router);
  private readonly injector = inject(Injector);
  private readonly confirmBox = viewChild<ElementRef<HTMLElement>>('confirmBox');

  /** Route parameter. */
  readonly id = input.required<string>();

  protected readonly appliance = httpResource<ApplianceDto>(() => `${APPLIANCE_URL}/${this.id()}`);
  protected readonly plugs = httpResource<SmartPlugDto[]>(() => SMART_PLUG_URL);
  /** Set after "disable instead", so the page shows the new state without a reload. */
  private readonly saved = signal<ApplianceDto | null>(null);
  protected readonly current = computed(() => this.saved() ?? (this.appliance.hasValue() ? this.appliance.value() : undefined));
  private readonly plugList = computed(() => (this.plugs.hasValue() ? this.plugs.value() : undefined));
  protected readonly blocker = computed(() => (this.current() ? scheduleBlocker(this.current()!, this.plugList()) : ''));

  protected readonly confirming = signal(false);
  protected readonly busy = signal(false);
  protected readonly deleteError = signal('');
  /** The backend refuses to delete appliances with scheduled run history (409). */
  protected readonly hasHistory = signal(false);

  protected readonly notFound = (err: unknown) => err instanceof HttpErrorResponse && err.status === 404;
  protected readonly duration = (a: ApplianceDto) => formatDuration(a.runtimeMinutes);
  protected readonly watts = (a: ApplianceDto) => formatWatts(a.powerWatts);
  protected readonly energy = (a: ApplianceDto) => formatKWh(energyKWh(a.runtimeMinutes, a.powerWatts));
  protected readonly window = (a: ApplianceDto) => formatWindow(a.earliestStartLocal, a.latestEndLocal);
  protected readonly time = hhmm;
  protected readonly plug = (a: ApplianceDto) => plugLabel(a.smartPlugId, this.plugList());

  askDelete(): void {
    this.deleteError.set('');
    this.confirming.set(true);
    afterNextRender(() => this.confirmBox()?.nativeElement.focus(), { injector: this.injector });
  }

  async remove(a: ApplianceDto): Promise<void> {
    this.busy.set(true);
    this.deleteError.set('');
    try {
      await this.api.remove(a.id);
      await this.router.navigateByUrl('/appliances');
    } catch (err) {
      if (err instanceof HttpErrorResponse && err.status === 404) {
        await this.router.navigateByUrl('/appliances'); // already gone
        return;
      }
      if (err instanceof HttpErrorResponse && err.status === 409) this.hasHistory.set(true);
      this.deleteError.set(errorMessage(err, 'The appliance could not be deleted.'));
    } finally {
      this.busy.set(false);
    }
  }

  async disableInstead(a: ApplianceDto): Promise<void> {
    this.busy.set(true);
    this.deleteError.set('');
    try {
      const { id: _id, userId: _user, ...body } = a;
      this.saved.set(await this.api.update(a.id, { ...body, isEnabled: false }));
      this.confirming.set(false);
    } catch (err) {
      this.deleteError.set(errorMessage(err, 'The appliance could not be disabled.'));
    } finally {
      this.busy.set(false);
    }
  }
}
