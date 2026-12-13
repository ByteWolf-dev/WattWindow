import { Routes } from '@angular/router';
import { authGuard, guestGuard } from './core/auth.guards';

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
      { path: 'smart-plugs', title: 'Smart plugs · WattWindow', loadComponent: () => import('./pages/smart-plugs/smart-plugs-page').then((m) => m.SmartPlugsPage) },
      { path: 'runs', title: 'Scheduled runs · WattWindow', loadComponent: () => import('./pages/runs/runs-page').then((m) => m.RunsPage) },
      { path: 'savings', title: 'Savings · WattWindow', loadComponent: () => import('./pages/savings/savings-page').then((m) => m.SavingsPage) },
      { path: 'achievements', title: 'Achievements · WattWindow', loadComponent: () => import('./pages/achievements/achievements-page').then((m) => m.AchievementsPage) },
    ],
  },
  { path: 'legal', title: 'Legal notice and privacy · WattWindow', loadComponent: () => import('./pages/legal-page').then((m) => m.LegalPage) },
  { path: '**', title: 'Not found · WattWindow', loadComponent: () => import('./pages/not-found-page').then((m) => m.NotFoundPage) },
];
