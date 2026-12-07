import { Routes } from '@angular/router';
import { authGuard, guestGuard } from './core/auth.guards';

const page = () => import('./pages/placeholder-page').then((m) => m.PlaceholderPage);

export const routes: Routes = [
  { path: 'login', title: 'Sign in · WattWindow', canActivate: [guestGuard], loadComponent: () => import('./pages/login/login-page').then((m) => m.LoginPage) },
  { path: 'register', title: 'Create account · WattWindow', canActivate: [guestGuard], loadComponent: () => import('./pages/register/register-page').then((m) => m.RegisterPage) },
  {
    path: '',
    canActivateChild: [authGuard],
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'dashboard' },
      { path: 'dashboard', title: 'Dashboard · WattWindow', loadComponent: page, data: { heading: 'Dashboard', subtitle: 'Today\'s prices and upcoming runs' } },
      { path: 'appliances', title: 'Appliances · WattWindow', loadComponent: page, data: { heading: 'Appliances', subtitle: 'What you want to run in the cheapest window' } },
      { path: 'smart-plugs', title: 'Smart plugs · WattWindow', loadComponent: page, data: { heading: 'Smart plugs', subtitle: 'Plugs that switch your appliances' } },
      { path: 'runs', title: 'Scheduled runs · WattWindow', loadComponent: page, data: { heading: 'Scheduled runs', subtitle: 'Planned, running and finished runs' } },
      { path: 'savings', title: 'Savings · WattWindow', loadComponent: page, data: { heading: 'Savings', subtitle: 'Monthly savings and statistics' } },
      { path: 'achievements', title: 'Achievements · WattWindow', loadComponent: page, data: { heading: 'Achievements' } },
    ],
  },
  { path: '**', title: 'Not found · WattWindow', loadComponent: page, data: { heading: 'Page not found', subtitle: 'This page does not exist.' } },
];
