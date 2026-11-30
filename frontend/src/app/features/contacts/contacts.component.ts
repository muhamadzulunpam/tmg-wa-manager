import { Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { FormsModule, ReactiveFormsModule, FormBuilder, Validators } from '@angular/forms';
import { ContactsService, GroupsService } from '../../core/api.services';
import { ApiError } from '../../core/auth.service';
import { Contact, ContactGroup, ConsentHistory } from '../../core/models';
import { ConfirmService, ToastService } from '../../core/ui.service';
import {
  EmptyStateComponent,
  PageHeaderComponent,
  PaginationComponent
} from '../../shared/presentational';
import { DateTimePipe, InitialsPipe, STATUS_LABELS, StatusClassPipe, StatusLabelPipe } from '../../shared/status.pipe';
import { AppIconComponent } from '../../shared/app-icon.component';

const CONSENT_SOURCES = ['NotDocumented', 'ManualInput', 'ExcelImport', 'DirectReply', 'Form'];
const OPT_OUT_SOURCES = ['DirectReply', 'PhoneCall', 'Email', 'InPerson', 'AdminDecision', 'Import'];

@Component({
  selector: 'app-contacts',
  imports: [
    FormsModule,
    ReactiveFormsModule,
    RouterLink,
    PageHeaderComponent,
    PaginationComponent,
    EmptyStateComponent,
    AppIconComponent,
    DateTimePipe,
    InitialsPipe,
    StatusLabelPipe,
    StatusClassPipe
  ],
  templateUrl: './contacts.html',
  styleUrl: './contacts.scss'
})
export class ContactsComponent {
  private readonly contacts = inject(ContactsService);
  private readonly groupsApi = inject(GroupsService);
  private readonly confirm = inject(ConfirmService);
  private readonly toast = inject(ToastService);
  private readonly fb = inject(FormBuilder);

  readonly items = signal<Contact[]>([]);
  readonly groups = signal<ContactGroup[]>([]);
  readonly total = signal(0);
  readonly page = signal(1);
  readonly pageSize = 20;

  readonly loading = signal(false);
  readonly saving = signal(false);
  readonly loadError = signal<string | null>(null);

  readonly search = signal('');
  readonly groupId = signal<number | ''>('');
  readonly consentStatus = signal('');
  readonly optedOut = signal('');

  readonly editing = signal<Contact | 'new' | null>(null);
  readonly editorIsNew = computed(() => this.editing() === 'new');
  readonly selectedGroups = signal<number[]>([]);

  readonly detail = signal<Contact | null>(null);
  readonly detailHistory = signal<ConsentHistory[]>([]);
  readonly detailLoading = signal(false);

  readonly optOutTarget = signal<Contact | null>(null);
  readonly optOutForm = this.fb.nonNullable.group({
    source: ['DirectReply', Validators.required],
    reason: ['']
  });

  readonly form = this.fb.nonNullable.group({
    fullName: ['', [Validators.required, Validators.maxLength(200)]],
    phoneNumber: ['', [Validators.required, Validators.maxLength(30)]],
    email: ['', [Validators.email, Validators.maxLength(200)]],
    company: ['', Validators.maxLength(200)],
    category: ['', Validators.maxLength(100)],
    notes: ['', Validators.maxLength(2000)],
    consentStatus: ['Unknown'],
    consentSource: ['ManualInput'],
    consentAt: ['']
  });

  readonly consentOptions = ['Unknown', 'Granted', 'Declined'];
  readonly consentSources = CONSENT_SOURCES;
  readonly optOutSources = OPT_OUT_SOURCES;

  readonly consentFilterOptions = [
    { value: '', label: 'Semua' },
    { value: 'Granted', label: 'Sudah izin' },
    { value: 'Unknown', label: 'Belum ada' },
    { value: 'Declined', label: 'Tolak' }
  ];

  readonly optOutFilterOptions = [
    { value: '', label: 'Semua' },
    { value: 'false', label: 'Aktif' },
    { value: 'true', label: 'Opt-out' }
  ];

  private searchTimer: ReturnType<typeof setTimeout> | null = null;

  constructor() {
    void this.load();
    void this.loadGroups();
  }

  async load(): Promise<void> {
    this.loading.set(true);
    this.loadError.set(null);

    try {
      const res = await this.contacts.list({
        search: this.search().trim() || undefined,
        groupId: this.groupId() === '' ? null : Number(this.groupId()),
        consentStatus: this.consentStatus() || undefined,
        optedOut: this.optedOut() === '' ? null : this.optedOut() === 'true',
        page: this.page(),
        pageSize: this.pageSize
      });

      this.items.set(res.items);
      this.total.set(res.totalCount);
    } catch (err) {
      this.loadError.set(err instanceof ApiError ? err.message : 'Gagal memuat daftar kontak.');
    } finally {
      this.loading.set(false);
    }
  }

  async loadGroups(): Promise<void> {
    try {
      this.groups.set(await this.groupsApi.list());
    } catch {
      this.groups.set([]);
    }
  }

  onSearchChange(value: string): void {
    this.search.set(value);
    if (this.searchTimer) {
      clearTimeout(this.searchTimer);
    }
    this.searchTimer = setTimeout(() => {
      this.page.set(1);
      void this.load();
    }, 300);
  }

  async applyFilters(): Promise<void> {
    this.page.set(1);
    await this.load();
  }

  onGroupFilterChange(event: Event): void {
    const value = (event.target as HTMLSelectElement).value;
    this.groupId.set(value === '' ? '' : Number(value));
    void this.applyFilters();
  }

  async resetFilters(): Promise<void> {
    this.search.set('');
    this.groupId.set('');
    this.consentStatus.set('');
    this.optedOut.set('');
    this.page.set(1);
    await this.load();
  }

  async goToPage(p: number): Promise<void> {
    this.page.set(p);
    await this.load();
  }

  openCreate(): void {
    this.form.reset({
      fullName: '',
      phoneNumber: '',
      email: '',
      company: '',
      category: '',
      notes: '',
      consentStatus: 'Unknown',
      consentSource: 'ManualInput',
      consentAt: ''
    });
    this.selectedGroups.set([]);
    this.editing.set('new');
  }

  openEdit(contact: Contact): void {
    this.form.setValue({
      fullName: contact.fullName,
      phoneNumber: contact.phoneNumber,
      email: contact.email ?? '',
      company: contact.company ?? '',
      category: contact.category ?? '',
      notes: contact.notes ?? '',
      consentStatus: contact.consentStatus,
      consentSource: contact.consentSource || 'NotDocumented',
      consentAt: this.toDateInput(contact.consentAt)
    });
    this.selectedGroups.set(contact.groups.map(g => g.id));
    this.editing.set(contact);
  }

  closeEditor(): void {
    this.editing.set(null);
  }

  toggleGroup(id: number): void {
    this.selectedGroups.update(list => (list.includes(id) ? list.filter(x => x !== id) : [...list, id]));
  }

  private toApiDate(value: string): string | null {
    return value ? new Date(`${value}T00:00:00`).toISOString() : null;
  }

  private toDateInput(value: string | null): string {
    return value ? value.slice(0, 10) : '';
  }

  async save(): Promise<void> {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      this.toast.warning('Periksa kembali isian yang ditandai merah.');
      return;
    }

    const target = this.editing();
    if (!target) return;

    const raw = this.form.getRawValue();
    const payload = {
      fullName: raw.fullName.trim(),
      phoneNumber: raw.phoneNumber.trim(),
      email: raw.email.trim() || null,
      company: raw.company.trim() || null,
      category: raw.category.trim() || null,
      notes: raw.notes.trim() || null,
      consentStatus: raw.consentStatus,
      consentSource: raw.consentSource,
      consentAt: this.toApiDate(raw.consentAt),
      groupIds: this.selectedGroups()
    };

    this.saving.set(true);
    try {
      if (target === 'new') {
        await this.contacts.create(payload);
        this.toast.success(`Kontak ${payload.fullName} ditambahkan.`);
      } else {
        await this.contacts.update(target.id, payload);
        this.toast.success(`Kontak ${payload.fullName} diperbarui.`);
      }
      this.closeEditor();
      await this.load();
    } catch (err) {
      this.toast.error(err instanceof ApiError ? err.message : 'Gagal menyimpan kontak.');
    } finally {
      this.saving.set(false);
    }
  }

  async remove(contact: Contact): Promise<void> {
    const yes = await this.confirm.ask({
      title: 'Hapus kontak',
      message: `Hapus ${contact.fullName} (${contact.phoneNumber}) dari database? Riwayat aktivitas campaign tetap tersimpan.`,
      confirmLabel: 'Hapus',
      danger: true
    });
    if (!yes) return;

    try {
      await this.contacts.remove(contact.id);
      this.toast.success('Kontak dihapus.');
      await this.load();
    } catch (err) {
      this.toast.error(err instanceof ApiError ? err.message : 'Gagal menghapus kontak.');
    }
  }

  async openDetail(contact: Contact): Promise<void> {
    this.detail.set(contact);
    this.detailHistory.set([]);
    this.detailLoading.set(true);

    try {
      this.detailHistory.set(await this.contacts.consentHistory(contact.id));
    } catch {
      this.detailHistory.set([]);
    } finally {
      this.detailLoading.set(false);
    }
  }

  closeDetail(): void {
    this.detail.set(null);
  }

  openOptOut(contact: Contact): void {
    this.optOutForm.reset({ source: 'DirectReply', reason: '' });
    this.optOutTarget.set(contact);
  }

  closeOptOut(): void {
    this.optOutTarget.set(null);
  }

  async confirmOptOut(): Promise<void> {
    const contact = this.optOutTarget();
    if (!contact) return;

    const { source, reason } = this.optOutForm.getRawValue();

    try {
      await this.contacts.optOut(contact.id, { source, reason: reason.trim() || undefined });
      this.toast.warning(`${contact.fullName} ditandai opt-out.`);
      this.closeOptOut();
      await this.load();
      if (this.detail()?.id === contact.id) {
        this.detail.set({ ...contact, isOptedOut: true });
      }
    } catch (err) {
      this.toast.error(err instanceof ApiError ? err.message : 'Gagal menyimpan status opt-out.');
    }
  }

  async optIn(contact: Contact): Promise<void> {
    const yes = await this.confirm.ask({
      title: 'Cabut status opt-out',
      message: `${contact.fullName} akan boleh diproses lagi. Tindakan ini tercatat di riwayat consent.`,
      confirmLabel: 'Cabut opt-out'
    });
    if (!yes) return;

    try {
      await this.contacts.optIn(contact.id, { reason: 'Opt-in manual melalui halaman Kontak' });
      this.toast.success(`${contact.fullName} aktif kembali.`);
      await this.load();
    } catch (err) {
      this.toast.error(err instanceof ApiError ? err.message : 'Gagal mencabut opt-out.');
    }
  }

  fieldError(name: 'fullName' | 'phoneNumber' | 'email'): string | null {
    const c = this.form.controls[name];
    if (c.pristine) return null;

    if (name === 'email') {
      return c.hasError('email') ? 'Format email tidak valid.' : c.hasError('maxlength') ? 'Email terlalu panjang.' : null;
    }
    if (name === 'phoneNumber') {
      return c.hasError('required') ? 'Nomor HP wajib diisi.' : null;
    }
    return c.hasError('required') ? 'Nama wajib diisi.' : c.hasError('maxlength') ? 'Nama maksimal 200 karakter.' : null;
  }

  historyNote(h: ConsentHistory): string {
    const source = h.source ? STATUS_LABELS[h.source] ?? h.source : '';
    return [source, h.reason].filter(Boolean).join(' — ');
  }

  trackContact(_: number, c: Contact): number {
    return c.id;
  }
}
