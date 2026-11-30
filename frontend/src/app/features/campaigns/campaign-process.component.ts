import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { CampaignsService } from '../../core/api.services';
import { ActivitiesService } from '../../core/api.services';
import { ApiError } from '../../core/auth.service';
import { CampaignDetail, CampaignRecipient } from '../../core/models';
import { ConfirmService, ToastService } from '../../core/ui.service';
import { EmptyStateComponent, PageHeaderComponent } from '../../shared/presentational';
import { AppIconComponent } from '../../shared/app-icon.component';
import { InitialsPipe, StatusClassPipe, StatusLabelPipe } from '../../shared/status.pipe';

/**
 * Layar proses manual: admin membuka WhatsApp lewat tautan click-to-chat, mengirim
 * sendiri, lalu mencatat hasilnya. Tidak ada permintaan API ke WhatsApp dari aplikasi ini.
 */
@Component({
  selector: 'app-campaign-process',
  imports: [
    FormsModule,
    RouterLink,
    PageHeaderComponent,
    EmptyStateComponent,
    AppIconComponent,
    InitialsPipe,
    StatusLabelPipe,
    StatusClassPipe
  ],
  templateUrl: './campaign-process.html',
  styleUrl: './campaign-process.scss'
})
export class CampaignProcessComponent {
  private readonly campaignsApi = inject(CampaignsService);
  private readonly activitiesApi = inject(ActivitiesService);
  private readonly confirm = inject(ConfirmService);
  private readonly toast = inject(ToastService);
  private readonly router = inject(Router);

  readonly campaignId = signal(Number(inject(ActivatedRoute).snapshot.paramMap.get('id') ?? 0));
  readonly campaign = signal<CampaignDetail | null>(null);
  readonly loading = signal(true);
  readonly busy = signal(false);
  readonly error = signal<string | null>(null);
  readonly notes = signal('');
  readonly index = signal(0);
  readonly lastAction = signal<string | null>(null);

  readonly queue = computed(() =>
    (this.campaign()?.recipients ?? []).filter(r => r.activityStatus === 'Pending' || r.activityStatus === 'ChatOpened')
  );

  readonly current = computed<CampaignRecipient | null>(() => {
    const list = this.queue();
    const i = this.index();
    return list.length === 0 ? null : list[Math.min(i, list.length - 1)];
  });

  readonly doneList = computed(() =>
    (this.campaign()?.recipients ?? []).filter(r => r.activityStatus !== 'Pending' && r.activityStatus !== 'ChatOpened')
  );

  readonly progress = computed(() => this.campaign()?.progress);

  constructor() {
    void this.load();
  }

  async load(): Promise<void> {
    this.loading.set(true);
    this.error.set(null);

    try {
      this.campaign.set(await this.campaignsApi.get(this.campaignId()));
    } catch (err) {
      this.error.set(err instanceof ApiError ? err.message : 'Gagal memuat campaign.');
    } finally {
      this.loading.set(false);
    }
  }

  async startCampaign(): Promise<void> {
    try {
      await this.campaignsApi.start(this.campaignId());
      this.toast.success('Campaign dimulai. Catat status setiap penerima satu per satu.');
      await this.load();
    } catch (err) {
      this.toast.error(err instanceof ApiError ? err.message : 'Gagal memulai campaign.');
    }
  }

  /** Membuka tab baru karena aksi pengguna (klik tombol), lalu mencatat "chat dibuka". */
  async openWhatsApp(): Promise<void> {
    const r = this.current();
    if (!r) return;

    if (!r.canProcess) {
      this.toast.error('Kontak ini tidak boleh diproses (opt-out atau consent belum diberikan). Gunakan Lewati.');
      return;
    }

    const tab = window.open(r.clickToChatUrl, '_blank', 'noopener');
    if (!tab) {
      this.toast.warning('Browser memblokir tab baru. Izinkan pop-up untuk domain ini, lalu coba lagi.');
      return;
    }

    try {
      const updated = await this.activitiesApi.markOpened(r.id, this.notes());
      this.apply(updated);
      this.lastAction.set(`Chat untuk ${updated.recipientName} dibuka (${updated.openedAt ? 'dicatat' : 'tanpa waktu'}).`);
    } catch (err) {
      this.toast.error(err instanceof ApiError ? err.message : 'Gagal mencatat status chat dibuka.');
    }
  }

  async confirmSent(): Promise<void> {
    const r = this.current();
    if (!r) return;

    const yes = await this.confirm.ask({
      title: 'Konfirmasi pengiriman manual',
      message:
        `Anda menyatakan pesan ke ${r.recipientName} (${r.recipientPhone}) BENAR-BENAR sudah dikirim ` +
        'di WhatsApp. Catatan ini manual, bukan laporan delivery dari WhatsApp.',
      confirmLabel: 'Ya, sudah saya kirim'
    });
    if (!yes) return;

    await this.record(() => this.activitiesApi.confirmSent(r.id, this.notes()), 'Terkirim');
  }

  async skip(): Promise<void> {
    const r = this.current();
    if (!r) return;
    await this.record(() => this.activitiesApi.markSkipped(r.id, this.notes()), 'Dilewati');
  }

  async fail(): Promise<void> {
    const r = this.current();
    if (!r) return;

    if (!this.notes().trim()) {
      this.toast.warning('Isi catatan alasan gagal terlebih dahulu.');
      return;
    }

    await this.record(() => this.activitiesApi.markFailed(r.id, this.notes()), 'Gagal');
  }

  next(): void {
    const list = this.queue();
    if (list.length > 0) {
      this.index.update(i => Math.min(i + 1, list.length - 1));
      this.notes.set('');
    }
  }

  previous(): void {
    this.index.update(i => Math.max(i - 1, 0));
    this.notes.set('');
  }

  async goReports(): Promise<void> {
    await this.router.navigate(['/reports'], { queryParams: { campaignId: this.campaignId() } });
  }

  private async record(action: () => Promise<CampaignRecipient>, label: string): Promise<void> {
    this.busy.set(true);
    try {
      const updated = await action();
      this.apply(updated);
      this.notes.set('');
      this.lastAction.set(`${updated.recipientName} → ${label}.`);
      this.toast.success(`${updated.recipientName} ditandai ${label.toLowerCase()}.`);
    } catch (err) {
      this.toast.error(err instanceof ApiError ? err.message : 'Gagal mencatat aktivitas.');
    } finally {
      this.busy.set(false);
    }
  }

  private apply(updated: CampaignRecipient): void {
    const c = this.campaign();
    if (!c) return;

    const recipients = c.recipients.map(r => (r.id === updated.id ? updated : r));
    const list = recipients.filter(r => r.activityStatus === 'Pending' || r.activityStatus === 'ChatOpened');
    this.index.update(i => Math.min(i, Math.max(list.length - 1, 0)));

    this.campaign.set({
      ...c,
      recipients,
      progress: this.recalcProgress(recipients)
    });
  }

  /** Progres dihitung ulang di sisi klien supaya bar bergerak tanpa menunggu refresh. */
  private recalcProgress(recipients: CampaignRecipient[]): CampaignDetail['progress'] {
    const count = (status: string) => recipients.filter(r => r.activityStatus === status).length;
    const total = recipients.length;
    const processed = count('SentManually') + count('Failed') + count('Skipped');

    return {
      totalRecipients: total,
      pending: count('Pending'),
      chatOpened: count('ChatOpened'),
      sentManually: count('SentManually'),
      failed: count('Failed'),
      skipped: count('Skipped'),
      processed,
      completionPercentage: total === 0 ? 0 : Math.round((processed * 100) / total * 10) / 10
    };
  }
}
