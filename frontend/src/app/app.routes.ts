import { Routes } from '@angular/router';

import { authGuard, guestGuard } from './core/guards';

/**
 * Semua halaman fitur dimuat lazy supaya bundel awal hanya berisi shell + login.
 * Halaman di dalam ShellComponent baru bisa dibuka setelah login (authGuard).
 */
export const routes: Routes = [
  {
    path: 'login',
    canActivate: [guestGuard],
    loadComponent: () => import('./features/login/login.component').then(m => m.LoginComponent),
    title: 'Masuk — TMG WA Manager'
  },
  {
    path: '',
    canActivate: [authGuard],
    loadComponent: () => import('./layouts/shell/shell.component').then(m => m.ShellComponent),
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'dashboard' },
      {
        path: 'dashboard',
        loadComponent: () => import('./features/dashboard/dashboard.component').then(m => m.DashboardComponent),
        title: 'Dashboard — TMG WA Manager'
      },
      {
        path: 'contacts',
        loadComponent: () => import('./features/contacts/contacts.component').then(m => m.ContactsComponent),
        title: 'Kontak — TMG WA Manager'
      },
      {
        path: 'opt-outs',
        loadComponent: () => import('./features/opt-outs/opt-outs.component').then(m => m.OptOutsComponent),
        title: 'Opt-Out — TMG WA Manager'
      },
      {
        path: 'import',
        loadComponent: () => import('./features/import/import.component').then(m => m.ImportComponent),
        title: 'Import Excel — TMG WA Manager'
      },
      {
        path: 'groups',
        loadComponent: () => import('./features/groups/groups.component').then(m => m.GroupsComponent),
        title: 'Grup Kontak — TMG WA Manager'
      },
      {
        path: 'templates',
        loadComponent: () => import('./features/templates/templates.component').then(m => m.TemplatesComponent),
        title: 'Template Pesan — TMG WA Manager'
      },
      {
        path: 'campaigns',
        loadComponent: () => import('./features/campaigns/campaigns.component').then(m => m.CampaignsComponent),
        title: 'Campaign — TMG WA Manager'
      },
      {
        path: 'campaigns/:id',
        loadComponent: () =>
          import('./features/campaigns/campaign-detail.component').then(m => m.CampaignDetailComponent),
        title: 'Detail Campaign — TMG WA Manager'
      },
      {
        path: 'campaigns/:id/process',
        loadComponent: () =>
          import('./features/campaigns/campaign-process.component').then(m => m.CampaignProcessComponent),
        title: 'Proses Pengiriman — TMG WA Manager'
      },
      {
        path: 'history',
        loadComponent: () => import('./features/history/history.component').then(m => m.HistoryComponent),
        title: 'Riwayat Aktivitas — TMG WA Manager'
      },
      {
        path: 'reports',
        loadComponent: () => import('./features/reports/reports.component').then(m => m.ReportsComponent),
        title: 'Laporan — TMG WA Manager'
      },
      {
        path: 'settings',
        loadComponent: () => import('./features/settings/settings.component').then(m => m.SettingsComponent),
        title: 'Pengaturan — TMG WA Manager'
      }
    ]
  },
  { path: '**', redirectTo: 'dashboard' }
];
