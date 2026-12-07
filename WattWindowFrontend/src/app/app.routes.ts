import { Routes } from '@angular/router';

const page = () => import('./pages/placeholder-page').then((m) => m.PlaceholderPage);

export const routes: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'dashboard' },
  { path: 'dashboard', title: 'Dashboard · WattWindow', loadComponent: page, data: { heading: 'Dashboard', subtitle: 'Today\'s prices and upcoming runs' } },
  { path: 'appliances', title: 'Appliances · WattWindow', loadComponent: page, data: { heading: 'Appliances', subtitle: 'What you want to run in the cheapest window' } },
  { path: 'smart-plugs', title: 'Smart plugs · WattWindow', loadComponent: page, data: { heading: 'Smart plugs', subtitle: 'Plugs that switch your appliances' } },
  { path: 'runs', title: 'Scheduled runs · WattWindow', loadComponent: page, data: { heading: 'Scheduled runs', subtitle: 'Planned, running and finished runs' } },
  { path: 'savings', title: 'Savings · WattWindow', loadComponent: page, data: { heading: 'Savings', subtitle: 'Monthly savings and statistics' } },
  { path: 'achievements', title: 'Achievements · WattWindow', loadComponent: page, data: { heading: 'Achievements' } },
  { path: 'login', title: 'Sign in · WattWindow', loadComponent: page, data: { heading: 'Sign in' } },
  { path: '**', title: 'Not found · WattWindow', loadComponent: page, data: { heading: 'Page not found', subtitle: 'This page does not exist.' } },
];
