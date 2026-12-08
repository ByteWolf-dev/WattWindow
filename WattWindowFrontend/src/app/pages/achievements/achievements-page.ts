import { httpResource } from '@angular/common/http';
import { Component, DestroyRef, effect, inject, signal, untracked } from '@angular/core';
import { RouterLink } from '@angular/router';
import { AchievementDto, AchievementSummaryDto } from '../../models/api.models';
import { PageHeader } from '../../shared/page-header/page-header';
import { ACHIEVEMENT_REFRESH_MS, ACHIEVEMENT_URL, formatProgress, formatUnlocked, isPending, newlyUnlocked } from './achievements';

@Component({
  selector: 'app-achievements-page',
  imports: [PageHeader, RouterLink],
  templateUrl: './achievements-page.html',
  styleUrl: './achievements-page.css',
})
export class AchievementsPage {
  protected readonly achievements = httpResource<AchievementSummaryDto>(() => ACHIEVEMENT_URL);
  /** The last summary that loaded, so a failed refresh keeps the page. */
  protected readonly summary = signal<AchievementSummaryDto | null>(null);
  /** Announced when an achievement unlocks while the page is open. */
  protected readonly unlockedNow = signal<string[]>([]);

  protected readonly progress = formatProgress;
  protected readonly unlockedAt = formatUnlocked;
  protected readonly pending = isPending;
  protected readonly percent = (value: number) => `${Math.round(value)} %`;
  protected readonly bar = (a: AchievementDto) => Math.min(100, Math.max(0, a.progressPercentage));

  constructor() {
    effect(() => {
      if (!this.achievements.hasValue()) return;
      const next = this.achievements.value();
      const prev = untracked(this.summary);
      if (prev) {
        const names = newlyUnlocked(prev.achievements, next.achievements);
        if (names.length) this.unlockedNow.set(names);
      }
      this.summary.set(next);
    });
    const timer = setInterval(() => this.achievements.reload(), ACHIEVEMENT_REFRESH_MS);
    inject(DestroyRef).onDestroy(() => clearInterval(timer));
  }
}
