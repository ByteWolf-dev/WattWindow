import { Component, ElementRef, inject, signal, viewChild } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { filter, skip } from 'rxjs';
import { AuthOptions } from './core/auth-options';
import { AuthService } from './core/auth.service';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, RouterLink, RouterLinkActive],
  templateUrl: './app.html',
  styleUrl: './app.css',
  host: { '(document:keydown.escape)': 'closeMenu()' },
})
export class App {
  protected readonly auth = inject(AuthService);
  protected readonly options = inject(AuthOptions);
  protected readonly links = [
    { path: '/dashboard', label: 'Dashboard' },
    { path: '/appliances', label: 'Appliances' },
    { path: '/smart-plugs', label: 'Smart plugs' },
    { path: '/runs', label: 'Runs' },
    { path: '/savings', label: 'Savings' },
    { path: '/achievements', label: 'Achievements' },
  ];
  protected readonly menuOpen = signal(false);
  private readonly main = viewChild.required<ElementRef<HTMLElement>>('main');
  private readonly toggle = viewChild.required<ElementRef<HTMLButtonElement>>('toggle');

  constructor() {
    // A route change replaces the page without a reload: move focus to it, so screen readers start
    // reading the new page and keyboard users don't have to tab through the menu again.
    inject(Router)
      .events.pipe(
        filter((e) => e instanceof NavigationEnd),
        skip(1), // the first page load keeps the browser's own focus
        takeUntilDestroyed(),
      )
      .subscribe(() => this.main().nativeElement.focus({ preventScroll: true }));
  }

  /** With <base href="/">, "#main" would load "/#main"; move focus here instead. */
  protected skipToContent(event: Event): void {
    event.preventDefault();
    this.main().nativeElement.focus();
  }

  protected closeMenu(): void {
    if (!this.menuOpen()) return;
    this.menuOpen.set(false);
    this.toggle().nativeElement.focus();
  }

  protected logout(): void {
    this.menuOpen.set(false);
    void this.auth.logout();
  }
}
