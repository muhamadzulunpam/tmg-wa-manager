import { Component, Input, input, output } from '@angular/core';
import { AppIconComponent } from './app-icon.component';

/** Nada warna untuk kartu statistik dan badge; nilai harus berupa token, bukan hex. */
export type Tone = 'accent' | 'success' | 'warning' | 'danger' | 'info' | 'wa' | 'muted';

const TONE_COLOR: Record<Tone, string> = {
  accent: 'var(--ui-accent)',
  success: 'var(--ui-success)',
  warning: 'var(--ui-warning)',
  danger: 'var(--ui-danger)',
  info: 'var(--ui-info)',
  wa: 'var(--ui-wa)',
  muted: 'var(--ui-muted)'
};

@Component({
  selector: 'app-empty-state',
  standalone: true,
  imports: [AppIconComponent],
  template: `
    <div class="app-empty">
      @if (loading) {
        <div class="d-flex justify-content-center mb-3">
          <span class="spinner-border spinner-border-sm" role="status" aria-hidden="true"></span>
        </div>
        <p class="mb-0 text-muted">Memuat data…</p>
      } @else {
        <div class="app-empty__icon">
          <app-icon [name]="icon" [size]="22" />
        </div>
        <h6 class="mb-1">{{ title }}</h6>
        <p class="mb-3">{{ description }}</p>
        <ng-content />
      }
    </div>
  `
})
export class EmptyStateComponent {
  @Input() icon = 'inbox';
  @Input() title = 'Belum ada data';
  @Input() description = 'Data yang ditampilkan berasal dari database. Tambahkan data untuk mulai.';
  @Input() loading = false;
}

@Component({
  selector: 'app-pagination',
  standalone: true,
  imports: [AppIconComponent],
  template: `
    @if (totalPages > 1) {
      <nav class="d-flex flex-wrap gap-2 align-items-center justify-content-between mt-3">
        <small class="text-muted">{{ rangeLabel }}</small>
        <ul class="pagination pagination-sm mb-0">
          <li class="page-item" [class.disabled]="page <= 1">
            <button class="page-link" type="button" (click)="go(page - 1)" aria-label="Halaman sebelumnya">
              <app-icon name="chevron-left" [size]="15" />
            </button>
          </li>
          @for (p of pages(); track p) {
            <li class="page-item" [class.active]="p === page">
              <button class="page-link" type="button" (click)="go(p)">{{ p }}</button>
            </li>
          }
          <li class="page-item" [class.disabled]="page >= totalPages">
            <button class="page-link" type="button" (click)="go(page + 1)" aria-label="Halaman berikutnya">
              <app-icon name="chevron-right" [size]="15" />
            </button>
          </li>
        </ul>
      </nav>
    }
  `
})
export class PaginationComponent {
  @Input({ required: true }) page = 1;
  @Input({ required: true }) total = 0;
  @Input({ required: true }) pageSize = 20;

  readonly pageChange = output<number>();

  get totalPages(): number {
    return Math.max(1, Math.ceil(this.total / (this.pageSize || 20)));
  }

  get rangeLabel(): string {
    if (!this.total) return 'Tidak ada data';
    const from = (this.page - 1) * this.pageSize + 1;
    const to = Math.min(this.total, this.page * this.pageSize);
    return `Menampilkan ${from}-${to} dari ${this.total} data`;
  }

  pages(): number[] {
    const start = Math.max(1, Math.min(this.page - 2, this.totalPages - 4));
    const end = Math.min(this.totalPages, start + 4);
    const list: number[] = [];
    for (let i = start; i <= end; i++) list.push(i);
    return list;
  }

  go(p: number): void {
    if (p < 1 || p > this.totalPages || p === this.page) return;
    this.pageChange.emit(p);
  }
}

@Component({
  selector: 'app-stat-card',
  standalone: true,
  imports: [AppIconComponent],
  template: `
    <div class="app-stat" [style.--accent]="accent()">
      <div class="app-stat__top">
        <p class="app-stat__label">{{ label }}</p>
        <span class="app-stat__icon">
          <app-icon [name]="icon" [size]="15" />
        </span>
      </div>
      <h3 class="app-stat__value">{{ value }}</h3>
      @if (hint) {
        <small class="app-stat__hint">{{ hint }}</small>
      }
    </div>
  `
})
export class StatCardComponent {
  @Input({ required: true }) label = '';
  @Input() value: string | number = 0;
  @Input() icon = 'chart-column';
  @Input() hint = '';
  @Input() tone: Tone = 'accent';

  /** Tetap menerima `color` agar pemanggil lama tidak pecah selama transisi. */
  @Input() set color(value: string) {
    this.tone = (value as Tone) in TONE_COLOR ? (value as Tone) : 'accent';
  }

  accent(): string {
    return TONE_COLOR[this.tone] ?? TONE_COLOR.accent;
  }
}

@Component({
  selector: 'app-page-header',
  standalone: true,
  imports: [AppIconComponent],
  template: `
    <header class="app-hero" [class.app-hero--overlap]="overlap()">
      <div class="app-hero__head">
        <div class="app-hero__title">
          @if (icon) {
            <span class="app-hero__icon">
              <app-icon [name]="icon" [size]="20" />
            </span>
          }
          <div class="min-w-0">
            @if (crumb) {
              <p class="app-hero__crumb">{{ crumb }}</p>
            }
            <h1 class="app-hero__heading">{{ title }}</h1>
            @if (subtitle) {
              <p class="app-hero__desc">{{ subtitle }}</p>
            }
          </div>
        </div>
        <div class="app-hero__actions">
          <ng-content />
        </div>
      </div>
    </header>
  `
})
export class PageHeaderComponent {
  @Input({ required: true }) title = '';
  @Input() subtitle = '';
  @Input() icon = '';
  /** Teks kecil di atas judul, mis. "Campaign / Detail". */
  @Input() crumb = '';
  /** Meninggalkan ruang di bawah hero agar kartu statistik bisa menumpuk. */
  readonly overlap = input(false);
}
