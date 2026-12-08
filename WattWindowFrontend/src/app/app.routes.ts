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
      { path: 'dashboard', title: 'Prices · WattWindow', loadComponent: () => import('./pages/dashboard/dashboard-page').then((m) => m.DashboardPage) },
      { path: 'appliances', title: 'Appliances · WattWindow', loadComponent: () => import('./pages/appliances/appliance-list-page').then((m) => m.ApplianceListPage) },
      { path: 'appliances/new', title: 'New appliance · WattWindow', loadComponent: () => import('./pages/appliances/appliance-form-page').then((m) => m.ApplianceFormPage) },
      { path: 'appliances/:id', title: 'Appliance · WattWindow', loadComponent: () => import('./pages/appliances/appliance-detail-page').then((m) => m.ApplianceDetailPage) },
      { path: 'appliances/:id/edit', title: 'Edit appliance · WattWindow', loadComponent: () => import('./pages/appliances/appliance-form-page').then((m) => m.ApplianceFormPage) },
      { path: 'smart-plugs', title: 'Smart plugs · WattWindow', loadComponent: page, data: { heading: 'Smart plugs', subtitle: 'Plugs that switch your appliances' } },
      { path: 'runs', title: 'Scheduled runs · WattWindow', loadComponent: page, data: { heading: 'Scheduled runs', subtitle: 'Planned, running and finished runs' } },
      { path: 'savings', title: 'Savings · WattWindow', loadComponent: page, data: { heading: 'Savings', subtitle: 'Monthly savings and statistics' } },
      { path: 'achievements', title: 'Achievements · WattWindow', loadComponent: page, data: { heading: 'Achievements' } },
    ],
  },
  { path: '**', title: 'Not found · WattWindow', loadComponent: page, data: { heading: 'Page not found', subtitle: 'This page does not exist.' } },
];
