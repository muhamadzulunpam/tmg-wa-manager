import { Component, inject, signal, computed, DestroyRef, OnInit } from '@angular/core';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { filter } from 'rxjs/operators';
import { AuthService } from '../../core/auth.service';
import { ConfirmService, ToastService } from '../../core/ui.service';
import { DateTimePipe } from '../../shared/status.pipe';
import { AppIconComponent } from '../../shared/app-icon.component';

interface NavItem {
  label: string;
  path: string;
  icon: string;
}

interface NavGroup {
  title: string;
  items: NavItem[];
}

const COLLAPSE_KEY = 'tmg.sidebar.collapsed';

@Component({
  selector: 'app-shell',
  standalone: true,
  imports: [RouterOutlet, RouterLink, RouterLinkActive, DateTimePipe, AppIconComponent],
  templateUrl: './shell.html',
  styleUrl: './shell.scss'
})
export class ShellComponent implements OnInit {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);
  readonly confirm = inject(ConfirmService);
  readonly toast = inject(ToastService);

  /** Sesi drawer mobile, terpisah dari preferensi collapse desktop. */
  readonly menuOpen = signal(false);
  readonly profileOpen = signal(false);
  readonly collapsed = signal(readCollapsed());

  readonly groups: NavGroup[] = [
    { title: 'Ringkasan', items: [{ label: 'Dashboard', path: '/dashboard', icon: 'dashboard' }] },
    {
      title: 'Data Kontak',
      items: [
        { label: 'Kontak', path: '/contacts', icon: 'users' },
        { label: 'Grup Kontak', path: '/groups', icon: 'folder' },
        { label: 'Import Excel', path: '/import', icon: 'import' },
        { label: 'Template Pesan', path: '/templates', icon: 'templates' }
      ]
    },
    {
      title: 'Pengiriman',
      items: [
        { label: 'Campaign', path: '/campaigns', icon: 'rocket' },
        { label: 'Riwayat Aktivitas', path: '/history', icon: 'history' },
        { label: 'Daftar Opt-Out', path: '/opt-outs', icon: 'opt-out' }
      ]
    },
    {
      title: 'Sistem',
      items: [
        { label: 'Laporan', path: '/reports', icon: 'reports' },
        { label: 'Pengaturan', path: '/settings', icon: 'settings' }
      ]
    }
  ];

  /** Label per segmen URL, dipakai untuk breadcrumb topbar. */
  private readonly staticCrumbLabels: Record<string, string> = {
    dashboard: 'Dashboard',
    contacts: 'Kontak',
    groups: 'Grup Kontak',
    import: 'Import Excel',
    templates: 'Template Pesan',
    campaigns: 'Campaign',
    history: 'Riwayat Aktivitas',
    'opt-outs': 'Daftar Opt-Out',
    reports: 'Laporan',
    settings: 'Pengaturan'
  };

  readonly crumbs = signal<string[]>(['Dashboard']);

  get user() {
    return this.auth.user;
  }

  readonly userInitial = computed(() => (this.auth.user?.displayName || 'A').trim().charAt(0).toUpperCase());

  readonly toggleLabel = computed(() => (this.collapsed() ? 'Perlebar sidebar' : 'Persempit sidebar'));

  ngOnInit(): void {
    this.updateCrumbs(this.router.url);
    const sub = this.router.events
      .pipe(filter(e => e instanceof NavigationEnd))
      .subscribe(e => this.updateCrumbs((e as NavigationEnd).urlAfterRedirects));
    this.destroyRef.onDestroy(() => sub.unsubscribe());
  }

  /** Tutup drawer + menu profil setiap pindah halaman. */
  private updateCrumbs(url: string): void {
    const segments = url.split('/').filter(Boolean);
    const labels = segments.map(seg => this.staticCrumbLabels[seg] ?? labelForDynamicSegment(seg));
    this.crumbs.set(labels.length ? labels : ['Dashboard']);
    this.menuOpen.set(false);
  }

  toggleMenu(): void {
    this.menuOpen.update(open => !open);
  }

  /** Desktop: persempit ke ikon. Mobile: pakai drawer, jadi toggle membuka/menutup. */
  toggleCollapse(): void {
    if (typeof window !== 'undefined' && window.matchMedia('(max-width: 991.98px)').matches) {
      this.toggleMenu();
      return;
    }
    const next = !this.collapsed();
    this.collapsed.set(next);
    try {
      window.localStorage.setItem(COLLAPSE_KEY, next ? '1' : '0');
    } catch {
      /* storage diblokir: preferensi tetap berlaku selama sesi berjalan */
    }
  }

  toggleProfile(): void {
    this.profileOpen.update(open => !open);
  }

  toastIcon(kind: string): string {
    return { success: 'circle-check', error: 'circle-alert', warning: 'triangle-alert' }[kind] ?? 'info';
  }

  closeOverlays(): void {
    this.menuOpen.set(false);
    this.profileOpen.set(false);
  }

  async logout(): Promise<void> {
    this.closeOverlays();
    const yes = await this.confirm.ask({
      title: 'Keluar dari aplikasi',
      message: 'Sesi login Anda akan diakhiri. Riwayat campaign tetap tersimpan di database.',
      confirmLabel: 'Ya, keluar',
      danger: true
    });

    if (yes) {
      this.auth.logout();
      this.toast.info('Anda telah keluar.');
    }
  }
}

function readCollapsed(): boolean {
  try {
    return typeof localStorage !== 'undefined' && localStorage.getItem(COLLAPSE_KEY) === '1';
  } catch {
    return false;
  }
}

/** Segmen non-navigasi (id, sub-halaman) diberi label, bukan angka mentah. */
function labelForDynamicSegment(segment: string): string {
  if (segment === 'process') return 'Proses Pengiriman';
  return /^\d+$/.test(segment) ? 'Detail' : decodeURIComponent(segment);
}
