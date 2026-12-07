import { Component, inject, signal } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { AuthService } from './core/auth.service';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, RouterLink, RouterLinkActive],
  templateUrl: './app.html',
  styleUrl: './app.css',
})
export class App {
  protected readonly auth = inject(AuthService);
  protected readonly links = [
    { path: '/dashboard', label: 'Dashboard' },
    { path: '/appliances', label: 'Appliances' },
    { path: '/smart-plugs', label: 'Smart plugs' },
    { path: '/runs', label: 'Runs' },
    { path: '/savings', label: 'Savings' },
    { path: '/achievements', label: 'Achievements' },
  ];
  protected readonly menuOpen = signal(false);

  protected logout(): void {
    this.menuOpen.set(false);
    void this.auth.logout();
  }
}
