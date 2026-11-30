import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule, ReactiveFormsModule, FormBuilder, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { CampaignsService, TemplatesService } from '../../core/api.services';
import { ApiError } from '../../core/auth.service';
import { Campaign, CampaignStatus, MessageTemplate } from '../../core/models';
import { ConfirmService, ToastService } from '../../core/ui.service';
import { EmptyStateComponent, PageHeaderComponent } from '../../shared/presentational';
import { AppIconComponent } from '../../shared/app-icon.component';
import { DateTimePipe, StatusClassPipe, StatusLabelPipe } from '../../shared/status.pipe';

const STATUS_FILTERS: { value: string; label: string }[] = [
  { value: '', label: 'Semua status' },
  { value: 'Draft', label: 'Draft' },
  { value: 'Ready', label: 'Siap dijalankan' },
  { value: 'InProgress', label: 'Berjalan' },
  { value: 'Completed', label: 'Selesai' },
  { value: 'Cancelled', label: 'Dibatalkan' }
];

const MONTH_FILTERS: { value: string; label: string }[] = [
  { value: '', label: 'Semua bulan' },
  { value: '1', label: 'Januari' },
  { value: '2', label: 'Februari' },
  { value: '3', label: 'Maret' },
  { value: '4', label: 'April' },
  { value: '5', label: 'Mei' },
  { value: '6', label: 'Juni' },
  { value: '7', label: 'Juli' },
  { value: '8', label: 'Agustus' },
  { value: '9', label: 'September' },
  { value: '10', label: 'Oktober' },
  { value: '11', label: 'November' },
  { value: '12', label: 'Desember' }
];

@Component({
  selector: 'app-campaigns',
  imports: [
    FormsModule,
    ReactiveFormsModule,
    RouterLink,
    PageHeaderComponent,
    EmptyStateComponent,
    AppIconComponent,
    DateTimePipe,
    StatusLabelPipe,
    StatusClassPipe
  ],
  templateUrl: './campaigns.html',
  styleUrl: './campaigns.scss'
})
export class CampaignsComponent {
  private readonly campaignsApi = inject(CampaignsService);
  private readonly templatesApi = inject(TemplatesService);
  private readonly confirm = inject(ConfirmService);
  private readonly toast = inject(ToastService);
  private readonly router = inject(Router);
  private readonly fb = inject(FormBuilder);

  readonly items = signal<Campaign[]>([]);
  readonly templates = signal<MessageTemplate[]>([]);
  readonly loading = signal(true);
  readonly saving = signal(false);
  readonly error = signal<string | null>(null);

  readonly statusFilter = signal('');
  readonly search = signal('');
  readonly monthFilter = signal('');
  readonly yearFilter = signal('');
  readonly campaignFilter = signal('');
  readonly statusOptions = STATUS_FILTERS;
  readonly monthOptions = MONTH_FILTERS;

  /** Opsi Tahun & Campaign diambil dari daftar penuh agar tidak menyusut saat filter aktif. */
  readonly yearOptions = signal<{ value: string; label: string }[]>([{ value: '', label: 'Semua tahun' }]);
  readonly campaignOptions = signal<{ id: number; name: string }[]>([]);

  readonly hasActiveFilter = computed(
    () =>
      !!this.statusFilter() ||
      !!this.monthFilter() ||
      !!this.yearFilter() ||
      !!this.campaignFilter() ||
      !!this.search().trim()
  );

  readonly editor = signal<Campaign | 'new' | null>(null);
  readonly editorIsNew = computed(() => this.editor() === 'new');
  readonly form = this.fb.nonNullable.group({
    campaignName: ['', [Validators.required, Validators.maxLength(150)]],
    description: ['', Validators.maxLength(1000)],
    messageTemplateId: [0, Validators.required],
    scheduledAt: ['']
  });

  constructor() {
    void this.load();
    void this.loadFilterOptions();
    void this.templatesApi.list().then(t => this.templates.set(t)).catch(() => this.templates.set([]));
  }

  async load(): Promise<void> {
    this.loading.set(true);
    this.error.set(null);

    try {
      this.items.set(
        await this.campaignsApi.list({
          status: this.statusFilter() || undefined,
          search: this.search().trim() || undefined,
          month: this.monthFilter() ? Number(this.monthFilter()) : undefined,
          year: this.yearFilter() ? Number(this.yearFilter()) : undefined,
          campaignId: this.campaignFilter() ? Number(this.campaignFilter()) : undefined
        })
      );
    } catch (err) {
      this.error.set(err instanceof ApiError ? err.message : 'Gagal memuat campaign.');
    } finally {
      this.loading.set(false);
    }
  }

  /** Mengisi ulang dropdown Tahun & Campaign berdasarkan seluruh campaign (tanpa filter). */
  async loadFilterOptions(): Promise<void> {
    try {
      const all = await this.campaignsApi.list();
      this.campaignOptions.set(all.map(c => ({ id: c.id, name: c.campaignName })));

      // Same offset as the backend filter: CreatedAt disimpan UTC, ditampilkan WIB (UTC+7).
      const years = new Set(all.map(c => new Date(new Date(c.createdAt).getTime() + 7 * 3600_000).getUTCFullYear()));
      years.add(new Date().getFullYear());
      const sorted = [...years].sort((a, b) => b - a);
      this.yearOptions.set([
        { value: '', label: 'Semua tahun' },
        ...sorted.map(y => ({ value: String(y), label: String(y) }))
      ]);
    } catch {
      // Opsi filter bukan data kritis; daftar tetap memakai nilai terakhir yang berhasil dimuat.
    }
  }

  setFilter(kind: 'search' | 'status' | 'month' | 'year' | 'campaign', event: Event): void {
    const value = (event.target as HTMLInputElement | HTMLSelectElement).value ?? '';

    if (kind === 'search') this.search.set(value);
    else if (kind === 'status') this.statusFilter.set(value);
    else if (kind === 'month') this.monthFilter.set(value);
    else if (kind === 'year') this.yearFilter.set(value);
    else this.campaignFilter.set(value);

    void this.load();
  }

  resetFilters(): void {
    this.search.set('');
    this.statusFilter.set('');
    this.monthFilter.set('');
    this.yearFilter.set('');
    this.campaignFilter.set('');
    void this.load();
  }

  openNew(): void {
    const first = this.templates()[0];
    this.form.reset({
      campaignName: '',
      description: '',
      messageTemplateId: first?.id ?? 0,
      scheduledAt: ''
    });
    this.editor.set('new');
  }

  openEdit(campaign: Campaign): void {
    this.form.setValue({
      campaignName: campaign.campaignName,
      description: campaign.description ?? '',
      messageTemplateId: campaign.messageTemplateId,
      scheduledAt: campaign.scheduledAt ? campaign.scheduledAt.slice(0, 16) : ''
    });
    this.editor.set(campaign);
  }

  closeEditor(): void {
    this.editor.set(null);
  }

  async save(): Promise<void> {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      this.toast.warning('Isi nama campaign dan pilih template terlebih dahulu.');
      return;
    }

    const target = this.editor();
    if (!target) return;

    const raw = this.form.getRawValue();
    const payload = {
      campaignName: raw.campaignName.trim(),
      description: raw.description.trim() || null,
      messageTemplateId: Number(raw.messageTemplateId),
      scheduledAt: raw.scheduledAt ? new Date(raw.scheduledAt).toISOString() : null
    };

    this.saving.set(true);
    try {
      const saved =
        target === 'new'
          ? await this.campaignsApi.create(payload)
          : await this.campaignsApi.update(target.id, payload);

      this.toast.success(target === 'new' ? 'Campaign dibuat sebagai Draft.' : 'Campaign diperbarui.');
      this.closeEditor();
      await this.loadFilterOptions();

      if (target === 'new') {
        await this.router.navigate(['/campaigns', saved.id]);
      } else {
        await this.load();
      }
    } catch (err) {
      this.toast.error(err instanceof ApiError ? err.message : 'Gagal menyimpan campaign.');
    } finally {
      this.saving.set(false);
    }
  }

  async start(campaign: Campaign): Promise<void> {
    try {
      await this.campaignsApi.start(campaign.id);
      this.toast.success(`Campaign ${campaign.campaignName} ditandai berjalan.`);
      await this.router.navigate(['/campaigns', campaign.id, 'process']);
    } catch (err) {
      this.toast.error(err instanceof ApiError ? err.message : 'Gagal memulai campaign.');
    }
  }

  async complete(campaign: Campaign): Promise<void> {
    const yes = await this.confirm.ask({
      title: 'Selesaikan campaign',
      message:
        'Campaign hanya bisa diselesaikan bila tidak ada penerima berstatus Menunggu lagi. ' +
        'Status "Terkirim" yang tercatat adalah konfirmasi manual, bukan laporan WhatsApp.',
      confirmLabel: 'Ya, selesaikan'
    });
    if (!yes) return;

    try {
      await this.campaignsApi.complete(campaign.id);
      this.toast.success('Campaign selesai.');
      await this.load();
    } catch (err) {
      this.toast.error(err instanceof ApiError ? err.message : 'Gagal menyelesaikan campaign.');
    }
  }

  async cancel(campaign: Campaign): Promise<void> {
    const yes = await this.confirm.ask({
      title: 'Batalkan campaign',
      message: `${campaign.campaignName} akan ditutup. Penerima yang belum diproses tidak bisa dicatat lagi.`,
      confirmLabel: 'Batalkan campaign',
      danger: true
    });
    if (!yes) return;

    try {
      await this.campaignsApi.cancel(campaign.id);
      this.toast.info('Campaign dibatalkan.');
      await this.load();
    } catch (err) {
      this.toast.error(err instanceof ApiError ? err.message : 'Gagal membatalkan campaign.');
    }
  }

  async remove(campaign: Campaign): Promise<void> {
    const yes = await this.confirm.ask({
      title: 'Hapus campaign',
      message:
        `Hapus ${campaign.campaignName} beserta ${campaign.progress.totalRecipients} penerima dan riwayat aktivitasnya? ` +
        'Tindakan ini tidak bisa dibatalkan.',
      confirmLabel: 'Hapus permanen',
      danger: true
    });
    if (!yes) return;

    try {
      await this.campaignsApi.remove(campaign.id);
      if (this.campaignFilter() === String(campaign.id)) {
        this.campaignFilter.set('');
      }
      this.toast.success('Campaign dihapus.');
      await this.loadFilterOptions();
      await this.load();
    } catch (err) {
      this.toast.error(err instanceof ApiError ? err.message : 'Gagal menghapus campaign.');
    }
  }

  canStart(c: Campaign): boolean {
    return c.status === 'Draft' || c.status === 'Ready';
  }

  progressColor(status: CampaignStatus): string {
    return status === 'Completed' ? 'var(--ui-success)' : status === 'Cancelled' ? 'var(--ui-danger)' : 'var(--ui-accent)';
  }
}
