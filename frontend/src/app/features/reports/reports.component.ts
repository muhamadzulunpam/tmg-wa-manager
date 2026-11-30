import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import * as XLSX from 'xlsx';
import { CampaignsService, ReportsService } from '../../core/api.services';
import { ApiError } from '../../core/auth.service';
import { AuditLog, Campaign, CampaignReport } from '../../core/models';
import { ToastService } from '../../core/ui.service';
import { AnyChartConfig, ChartComponent } from '../../shared/chart.component';
import { EmptyStateComponent, PageHeaderComponent, PaginationComponent } from '../../shared/presentational';
import { AppIconComponent } from '../../shared/app-icon.component';
import { DateTimePipe, ENTITY_LABELS, STATUS_LABELS, StatusClassPipe, StatusLabelPipe } from '../../shared/status.pipe';

@Component({
  selector: 'app-reports',
  imports: [
    FormsModule,
    RouterLink,
    ChartComponent,
    PageHeaderComponent,
    PaginationComponent,
    EmptyStateComponent,
    AppIconComponent,
    DateTimePipe,
    StatusLabelPipe,
    StatusClassPipe
  ],
  templateUrl: './reports.html',
  styleUrl: './reports.scss'
})
export class ReportsComponent {
  private readonly reportsApi = inject(ReportsService);
  private readonly campaignsApi = inject(CampaignsService);
  private readonly toast = inject(ToastService);

  readonly campaigns = signal<Campaign[]>([]);
  readonly report = signal<CampaignReport | null>(null);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);

  readonly from = signal('');
  readonly to = signal('');
  readonly campaignId = signal<string>(inject(ActivatedRoute).snapshot.queryParamMap.get('campaignId') ?? '');

  readonly logs = signal<AuditLog[]>([]);
  readonly logTotal = signal(0);
  readonly logPage = signal(1);
  readonly logPageSize = 15;
  readonly logsLoading = signal(false);

  readonly totals = computed(() => this.report()?.totals);

  readonly chart = computed<AnyChartConfig | null>(() => {
    const rows = this.report()?.rows ?? [];
    if (rows.length === 0) return null;

    return {
      type: 'bar',
      data: {
        labels: rows.map(r => (r.campaignName.length > 20 ? `${r.campaignName.slice(0, 19)}…` : r.campaignName)),
        datasets: [
          { label: 'Terkirim (manual)', data: rows.map(r => r.sentManually), backgroundColor: '#168565' },
          { label: 'Chat dibuka', data: rows.map(r => r.chatOpened), backgroundColor: '#315ee8' },
          { label: 'Dilewati', data: rows.map(r => r.skipped), backgroundColor: '#e79536' },
          { label: 'Gagal', data: rows.map(r => r.failed), backgroundColor: '#e66b64' }
        ]
      },
      options: { indexAxis: 'y', scales: { x: { ticks: { precision: 0 } } } }
    };
  });

  constructor() {
    void this.campaignsApi.list().then(c => this.campaigns.set(c)).catch(() => this.campaigns.set([]));
    void this.load();
    void this.loadLogs();
  }

  async load(): Promise<void> {
    this.loading.set(true);
    this.error.set(null);

    try {
      this.report.set(
        await this.reportsApi.campaignReport({
          from: this.from() || undefined,
          to: this.to() || undefined,
          campaignId: this.campaignId() === '' ? null : Number(this.campaignId())
        })
      );
    } catch (err) {
      this.error.set(err instanceof ApiError ? err.message : 'Gagal memuat laporan.');
    } finally {
      this.loading.set(false);
    }
  }

  setFilter(key: 'from' | 'to' | 'campaignId', event: Event): void {
    const value = (event.target as HTMLInputElement).value;
    this[key].set(value);
    void this.load();
  }

  async reset(): Promise<void> {
    this.from.set('');
    this.to.set('');
    this.campaignId.set('');
    await this.load();
  }

  async loadLogs(page = this.logPage()): Promise<void> {
    this.logsLoading.set(true);
    this.logPage.set(page);

    try {
      const res = await this.reportsApi.auditLogs(page, this.logPageSize);
      this.logs.set(res.items);
      this.logTotal.set(res.totalCount);
    } catch {
      this.logs.set([]);
      this.logTotal.set(0);
    } finally {
      this.logsLoading.set(false);
    }
  }

  exportExcel(): void {
    const report = this.report();
    if (!report) return;

    if (report.rows.length === 0) {
      this.toast.warning('Tidak ada baris untuk diekspor pada filter ini.');
      return;
    }

    const header = [
      'Campaign',
      'Template',
      'Status',
      'Dibuat',
      'Total Penerima',
      'Menunggu',
      'Chat Dibuka',
      'Terkirim (Manual)',
      'Gagal',
      'Dilewati',
      'Persentase Selesai'
    ];

    const body = report.rows.map(r => [
      r.campaignName,
      r.templateName,
      STATUS_LABELS[r.status] ?? r.status,
      r.createdAt.slice(0, 10),
      r.totalRecipients,
      r.pending,
      r.chatOpened,
      r.sentManually,
      r.failed,
      r.skipped,
      r.completionPercentage
    ]);

    const totals = report.totals;
    const meta = [
      ['Laporan TMG WA Manager'],
      [`Dibuat (UTC): ${report.meta.generatedAtUtc}`],
      [`Oleh: ${report.meta.generatedBy}`],
      [`Periode: ${report.meta.dateFrom ?? 'awal'} s/d ${report.meta.dateTo ?? 'sekarang'}`],
      [],
      [
        'CATATAN:',
        totals.sentManually,
        'pesan tercatat terkirim berdasarkan konfirmasi manual admin, bukan laporan delivery resmi dari WhatsApp.'
      ],
      []
    ];

    const ws = XLSX.utils.aoa_to_sheet([...meta, header, ...body]);
    ws['!cols'] = [{ wch: 30 }, { wch: 24 }, { wch: 12 }, { wch: 12 }, ...Array(7).fill({ wch: 16 })];

    const wb = XLSX.utils.book_new();
    XLSX.utils.book_append_sheet(wb, ws, 'Laporan Campaign');
    const out = XLSX.write(wb, { bookType: 'xlsx', type: 'array' });

    const blob = new Blob([out], { type: 'application/octet-stream' });
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = `laporan-campaign-tmg-${new Date().toISOString().slice(0, 10)}.xlsx`;
    a.click();
    URL.revokeObjectURL(url);
    this.toast.success('File Excel laporan berhasil diunduh.');
  }

  print(): void {
    window.print();
  }

  entityLabel(log: AuditLog): string {
    const type = ENTITY_LABELS[log.entityType] ?? log.entityType;
    return log.entityId ? `${type} #${log.entityId}` : type;
  }

  /** Ringkasan audit menyimpan status enum di akhir teks ("… → Skipped"); labelnya dipindah ke bahasa Indonesia. */
  summaryLabel(log: AuditLog): string {
    const summary = log.summary;
    if (!summary) return '-';
    const [head, status] = summary.split(' → ');
    return status ? `${head} → ${STATUS_LABELS[status] ?? status}` : summary;
  }
}
