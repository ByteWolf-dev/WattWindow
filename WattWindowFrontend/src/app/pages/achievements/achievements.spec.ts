import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { AchievementDto, AchievementSummaryDto } from '../../models/api.models';
import { AchievementsPage } from './achievements-page';
import { ACHIEVEMENT_REFRESH_MS, ACHIEVEMENT_URL, formatProgress, formatUnlocked, formatValue, isPending, newlyUnlocked } from './achievements';

const ach = (over: Partial<AchievementDto>): AchievementDto => ({
  code: 'FIRST_SPARK', name: 'First Spark', description: 'Complete your first scheduled run.', unit: 'runs',
  currentValue: 0, requiredValue: 1, progressPercentage: 0, isUnlocked: false, awardedAtUtc: null, ...over,
});
const all = (unlockFirst: boolean): AchievementSummaryDto => {
  const list = [
    ach({ currentValue: 1, progressPercentage: 100, isUnlocked: unlockFirst, awardedAtUtc: unlockFirst ? '2026-12-08T13:05:00Z' : null }),
    ach({ code: 'SMART_SCHEDULER', name: 'Smart Scheduler', currentValue: 1, requiredValue: 10, progressPercentage: 10 }),
    ach({ code: 'AUTOMATION_MASTER', name: 'Automation Master', currentValue: 1, requiredValue: 100, progressPercentage: 1 }),
    ach({ code: 'FIRST_SAVINGS', name: 'First Savings', unit: 'EUR', currentValue: 0.42, requiredValue: 1, progressPercentage: 42 }),
    ach({ code: 'BUDGET_OPTIMIZER', name: 'Budget Optimizer', unit: 'EUR', currentValue: 0.42, requiredValue: 10, progressPercentage: 4.2 }),
    ach({ code: 'ENERGY_STRATEGIST', name: 'Energy Strategist', unit: 'EUR', currentValue: 0.42, requiredValue: 50, progressPercentage: 0.84 }),
    ach({ code: 'POWER_PLANNER', name: 'Power Planner', unit: 'kWh', currentValue: 12.5, requiredValue: 100, progressPercentage: 12.5 }),
  ];
  const unlocked = list.filter((a) => a.isUnlocked).length;
  return { totalAchievements: 7, unlockedAchievements: unlocked, completionPercentage: (unlocked / 7) * 100, achievements: list };
};

describe('achievement helpers', () => {
  it('formats values in their unit', () => {
    expect(formatValue(1, 'runs')).toBe('1 run');
    expect(formatValue(10, 'runs')).toBe('10 runs');
    expect(formatValue(0.42, 'EUR')).toBe('€0.42');
    expect(formatValue(12.5, 'kWh')).toBe('12.5 kWh');
    expect(formatValue(3, 'steps')).toBe('3 steps');
    expect(formatProgress(ach({ currentValue: 4, requiredValue: 10 }))).toBe('4 of 10 runs');
    expect(formatProgress(ach({ unit: 'EUR', currentValue: 0.42, requiredValue: 1 }))).toBe('€0.42 of €1.00');
    expect(formatUnlocked('2026-12-08T13:05:00Z')).toBe('8 Dec 2026, 14:05');
  });

  it('knows pending and newly unlocked achievements', () => {
    expect(isPending(ach({ currentValue: 1 }))).toBe(true);
    expect(isPending(ach({ currentValue: 1, isUnlocked: true }))).toBe(false);
    expect(isPending(ach({ currentValue: 0.5 }))).toBe(false);
    expect(newlyUnlocked(all(false).achievements, all(true).achievements)).toEqual(['First Spark']);
    expect(newlyUnlocked(all(true).achievements, all(true).achievements)).toEqual([]);
  });
});

describe('achievements page', () => {
  let http: HttpTestingController;
  beforeEach(() => {
    vi.useFakeTimers({ toFake: ['setInterval', 'clearInterval'] });
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])] });
    http = TestBed.inject(HttpTestingController);
  });
  afterEach(() => {
    http.verify();
    vi.useRealTimers();
  });

  const settle = async () => {
    for (let i = 0; i < 3; i++) {
      await new Promise((r) => setTimeout(r));
      TestBed.tick();
    }
  };
  const text = (el: Element | null) => el!.textContent!.replace(/\s+/g, ' ').trim();

  it('shows all seven with state, progress, values and unlock time, and refreshes on its own', async () => {
    const fixture = TestBed.createComponent(AchievementsPage);
    fixture.detectChanges();
    TestBed.tick();
    http.expectOne(ACHIEVEMENT_URL).flush(all(false));
    await settle();
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;

    const cards = [...el.querySelectorAll('li.achievement')];
    expect(cards).toHaveLength(7);
    expect(text(el.querySelector('#overall-title'))).toBe('0 of 7 unlocked');
    expect(text(el.querySelector('.overall-bar strong'))).toBe('0 %');
    // Goal met, not awarded yet.
    expect(text(cards[0].querySelector('.badge'))).toBe('Unlocking…');
    expect(text(cards[0].querySelector('.when'))).toContain('within a minute');
    expect(text(cards[3].querySelector('.badge'))).toBe('Locked');
    expect([...cards[3].querySelectorAll('.value span')].map(text)).toEqual(['€0.42 of €1.00', '42 %']);
    expect(cards[3].querySelector('[role=progressbar]')!.getAttribute('aria-valuenow')).toBe('42');
    expect(text(cards[6].querySelector('.value span'))).toBe('12.5 kWh of 100 kWh');
    expect(el.querySelector('.celebrate')).toBeNull();

    vi.advanceTimersByTime(ACHIEVEMENT_REFRESH_MS);
    TestBed.tick();
    http.expectOne(ACHIEVEMENT_URL).flush(all(true));
    await settle();
    fixture.detectChanges();
    expect(text(el.querySelector('.celebrate'))).toContain('Unlocked: First Spark');
    const first = el.querySelector('li.achievement')!;
    expect(first.classList).toContain('unlocked');
    expect(text(first.querySelector('.badge'))).toBe('Unlocked');
    expect(text(first.querySelector('.when'))).toBe('Unlocked 8 Dec 2026, 14:05');
    expect(text(el.querySelector('#overall-title'))).toBe('1 of 7 unlocked');
    expect(text(el.querySelector('.overall-bar strong'))).toBe('14 %');

    // A failed refresh keeps what was shown.
    vi.advanceTimersByTime(ACHIEVEMENT_REFRESH_MS);
    TestBed.tick();
    http.expectOne(ACHIEVEMENT_URL).flush('boom', { status: 500, statusText: 'Server Error' });
    await settle();
    fixture.detectChanges();
    expect(el.querySelectorAll('li.achievement')).toHaveLength(7);
    expect(text(el.querySelector('.warn'))).toContain('could not be loaded');
    fixture.destroy();
  });

  it('offers a retry when the first load fails', async () => {
    const fixture = TestBed.createComponent(AchievementsPage);
    fixture.detectChanges();
    TestBed.tick();
    http.expectOne(ACHIEVEMENT_URL).flush('boom', { status: 500, statusText: 'Server Error' });
    await settle();
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    expect(text(el.querySelector('[role=alert] p'))).toBe('Your achievements could not be loaded.');
    (el.querySelector('[role=alert] button') as HTMLButtonElement).click();
    TestBed.tick();
    http.expectOne(ACHIEVEMENT_URL).flush(all(false));
  });
});
