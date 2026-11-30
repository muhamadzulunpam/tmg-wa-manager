import { Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { ContactsService } from '../../core/api.services';
import { ApiError } from '../../core/auth.service';
import { Contact } from '../../core/models';
import { ConfirmService, ToastService } from '../../core/ui.service';
import { EmptyStateComponent, PageHeaderComponent, PaginationComponent } from '../../shared/presentational';
import { AppIconComponent } from '../../shared/app-icon.component';
import { DateTimePipe, InitialsPipe, StatusLabelPipe } from '../../shared/status.pipe';

/**
 * Modul Opt-Out: daftar hitam pengiriman. Kontak di sini tidak akan pernah
 * ditambahkan sebagai penerima campaign, walau masih ada di grup.
 */
@Component({
  selector: 'app-opt-outs',
  imports: [RouterLink, PageHeaderComponent, PaginationComponent, EmptyStateComponent, AppIconComponent, DateTimePipe, InitialsPipe, StatusLabelPipe],
  templateUrl: './opt-outs.html',
  styleUrl: './opt-outs.scss'
})
export class OptOutsComponent {
  private readonly contacts = inject(ContactsService);
  private readonly confirm = inject(ConfirmService);
  private readonly toast = inject(ToastService);

  readonly items = signal<Contact[]>([]);
  readonly total = signal(0);
  readonly page = signal(1);
  readonly pageSize = 20;
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);

  constructor() {
    void this.load();
  }

  async load(): Promise<void> {
    this.loading.set(true);
    this.error.set(null);

    try {
      const res = await this.contacts.optedOut(this.page(), this.pageSize);
      this.items.set(res.items);
      this.total.set(res.totalCount);
    } catch (err) {
      this.error.set(err instanceof ApiError ? err.message : 'Gagal memuat daftar opt-out.');
    } finally {
      this.loading.set(false);
    }
  }

  async goToPage(p: number): Promise<void> {
    this.page.set(p);
    await this.load();
  }

  async optIn(contact: Contact): Promise<void> {
    const yes = await this.confirm.ask({
      title: 'Cabut opt-out',
      message: `${contact.fullName} akan boleh menerima pesan lagi. Perubahan ini tercatat di riwayat consent kontak.`,
      confirmLabel: 'Cabut opt-out'
    });
    if (!yes) return;

    try {
      await this.contacts.optIn(contact.id, { reason: 'Opt-in melalui halaman Daftar Opt-Out' });
      this.toast.success(`${contact.fullName} aktif kembali.`);
      await this.load();
    } catch (err) {
      this.toast.error(err instanceof ApiError ? err.message : 'Gagal mencabut opt-out.');
    }
  }
}
