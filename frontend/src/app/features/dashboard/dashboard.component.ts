import { Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { ReportsService } from '../../core/api.services';
import { ApiError } from '../../core/auth.service';
import { Dashboard } from '../../core/models';
import { ToastService } from '../../core/ui.service';
import { AnyChartConfig, ChartComponent } from '../../shared/chart.component';
import { AppIconComponent } from '../../shared/app-icon.component';
import {
  EmptyStateComponent,
  PageHeaderComponent,
  StatCardComponent
} from '../../shared/presentational';
import { DateTimePipe, ENTITY_LABELS, STATUS_LABELS } from '../../shared/status.pipe';

const MONTHS_ID = ['Jan', 'Feb', 'Mar', 'Apr', 'Mei', 'Jun', 'Jul', 'Agu', 'Sep', 'Okt', 'Nov', 'Des'];

/** Palet grafik mengikuti token design system (lihat src/styles.scss). */
const CHART = {
  accent: '#168565',
  accentSoft: 'rgba(22, 133, 101, 0.12)',
  pale: '#b9dccc',
  success: '#159568',
  warning: '#e79536',
  danger: '#e66b64',
  info: '#315ee8',
  muted: '#9aa5a1',
  neutral: '#cfdedb'
};

const ACTIVITY_ICON: Record<string, string> = {
  Campaign: 'rocket',
  Import: 'import',
  Sending: 'send'
};

@Component({
  selector: 'app-dashboard',
  imports: [
    RouterLink,
    ChartComponent,
    PageHeaderComponent,
    StatCardComponent,
    EmptyStateComponent,
    AppIconComponent,
    DateTimePipe
  ],
  templateUrl: './dashboard.html',
  styleUrl: './dashboard.scss'
})
export class DashboardComponent {
  private readonly reports = inject(ReportsService);
  private readonly toast = inject(ToastService);

  readonly data = signal<Dashboard | null>(null);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);

  readonly summary = computed(() => this.data()?.summary ?? null);

  /** Hint kartu "Sudah Terkirim" — memakai persentase terhadap seluruh penerima. */
  readonly sentHint = computed(() => {
    const s = this.summary();
    if (!s || !s.totalRecipients) return 'Belum ada penerima dicatat';
    return `${s.sentPercentage}% dari ${s.totalRecipients} penerima`;
  });

  /** Hint kartu "Tidak Terkirim" — pecahan menunggu vs gagal/dilewati. */
  readonly notSentHint = computed(() => {
    const s = this.summary();
    if (!s || !s.totalRecipients) return 'Belum ada penerima dicatat';
    if (!s.notSentRecipients) return 'Semua penerima sudah dikonfirmasi';
    const waiting = s.pendingRecipients + s.chatOpenedRecipients;
    return `${waiting} menunggu, ${s.failedRecipients + s.skippedRecipients} gagal/dilewati`;
  });

  readonly campaignBar = computed<AnyChartConfig | null>(() => {
    const rows = this.data()?.activityByCampaign ?? [];
    if (rows.length === 0) return null;

    return {
      type: 'bar',
      data: {
        labels: rows.map(r => this.truncate(r.label)),
        datasets: [
          { label: 'Terkirim (manual)', data: rows.map(r => r.sentManually), backgroundColor: CHART.success },
          { label: 'Chat dibuka', data: rows.map(r => r.chatOpened), backgroundColor: CHART.info },
          { label: 'Dilewati', data: rows.map(r => r.skipped), backgroundColor: CHART.warning },
          { label: 'Gagal', data: rows.map(r => r.failed), backgroundColor: CHART.danger }
        ]
      },
      options: { indexAxis: 'y', scales: { x: { ticks: { precision: 0 } } } }
    };
  });

  readonly statusDoughnut = computed<AnyChartConfig | null>(() => {
    const rows = this.data()?.statusDistribution ?? [];
    if (rows.every(r => r.count === 0)) return null;

    return {
      type: 'doughnut',
      data: {
        labels: rows.map(r => STATUS_ORDER[r.status] ?? r.status),
        datasets: [
          {
            data: rows.map(r => r.count),
            backgroundColor: [CHART.neutral, CHART.info, CHART.success, CHART.danger, CHART.warning],
            borderWidth: 0,
            hoverOffset: 4
          }
        ]
      },
      options: { cutout: '62%' }
    };
  });

  readonly trendLine = computed<AnyChartConfig | null>(() => {
    const rows = this.data()?.monthlyTrend ?? [];
    if (rows.length === 0) return null;

    return {
      type: 'line',
      data: {
        labels: rows.map(r => this.monthLabel(r.month)),
        datasets: [
          {
            label: 'Pesan tercatat terkirim',
            data: rows.map(r => r.sentManually),
            borderColor: CHART.accent,
            backgroundColor: CHART.accentSoft,
            fill: true,
            tension: 0.32,
            pointRadius: 3,
            pointBackgroundColor: CHART.accent
          },
          {
            label: 'Campaign dibuat',
            data: rows.map(r => r.campaignsCreated),
            borderColor: CHART.pale,
            backgroundColor: 'transparent',
            borderDash: [5, 4],
            tension: 0.32,
            pointRadius: 3,
            pointBackgroundColor: CHART.pale
          }
        ]
      },
      options: { scales: { y: { ticks: { precision: 0 }, beginAtZero: true } } }
    };
  });

  constructor() {
    void this.load();
  }

  async load(): Promise<void> {
    this.loading.set(true);
    this.error.set(null);

    try {
      this.data.set(await this.reports.dashboard());
    } catch (err) {
      this.error.set(err instanceof ApiError ? err.message : 'Gagal memuat dashboard.');
    } finally {
      this.loading.set(false);
    }
  }

  iconFor(type: string): string {
    return ACTIVITY_ICON[type] ?? '•';
  }

  activityDetail(item: Dashboard['recentActivities'][number]): string {
    if (!item.detail) return '';
    return STATUS_LABELS[item.detail] ?? ENTITY_LABELS[item.detail] ?? item.detail;
  }

  async copyDisclaimer(): Promise<void> {
    await navigator.clipboard?.writeText(DISCLAIMER);
    this.toast.info('Catatan disclaimer disalin ke clipboard.');
  }

  private monthLabel(key: string): string {
    const [year, month] = key.split('-').map(Number);
    return `${MONTHS_ID[(month ?? 1) - 1]} ${String(year ?? '').slice(2)}`;
  }

  private truncate(text: string): string {
    return text.length > 22 ? `${text.slice(0, 21)}…` : text;
  }
}

const STATUS_ORDER: Record<string, string> = {
  Pending: 'Menunggu',
  ChatOpened: 'Chat dibuka',
  SentManually: 'Terkirim (manual)',
  Failed: 'Gagal',
  Skipped: 'Dilewati'
};

const DISCLAIMER =
  'Status "Terkirim (manual)" adalah catatan konfirmasi admin, bukan konfirmasi delivery resmi dari WhatsApp.';
