import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import * as XLSX from 'xlsx';
import { ContactsService, GroupsService } from '../../core/api.services';
import { ApiError } from '../../core/auth.service';
import { ContactGroup, ImportRow, ImportSummary } from '../../core/models';
import { ToastService } from '../../core/ui.service';
import { PageHeaderComponent } from '../../shared/presentational';
import { AppIconComponent } from '../../shared/app-icon.component';
import { StatusClassPipe, StatusLabelPipe } from '../../shared/status.pipe';

type FieldKey = 'name' | 'phone' | 'email' | 'group';

const HEADER_HINTS: Record<FieldKey, string[]> = {
  name: ['name', 'nama', 'full name', 'nama lengkap', 'contact name', 'kontak'],
  phone: ['phone', 'hp', 'no hp', 'nomor', 'nomor hp', 'phone number', 'whatsapp', 'wa', 'no'],
  email: ['email', 'e-mail', 'surel'],
  group: ['group', 'grup', 'category', 'kategori', 'segment', 'segmen']
};

const FIELD_LABEL: Record<FieldKey, string> = {
  name: 'Nama',
  phone: 'Nomor HP',
  email: 'Email',
  group: 'Grup'
};

@Component({
  selector: 'app-import',
  imports: [FormsModule, RouterLink, PageHeaderComponent, AppIconComponent, StatusLabelPipe, StatusClassPipe],
  templateUrl: './import.html',
  styleUrl: './import.scss'
})
export class ImportComponent {
  private readonly contacts = inject(ContactsService);
  private readonly groupsApi = inject(GroupsService);
  private readonly toast = inject(ToastService);

  readonly fileName = signal('');
  readonly columns = signal<string[]>([]);
  readonly rows = signal<(string | null)[][]>([]);
  readonly mapping = signal<Record<FieldKey, number>>({ name: -1, phone: -1, email: -1, group: -1 });

  readonly groups = signal<ContactGroup[]>([]);
  readonly defaultGroupId = signal<number | ''>('');
  readonly consentStatus = signal('Unknown');

  readonly previewing = signal(false);
  readonly committing = signal(false);
  readonly summary = signal<ImportSummary | null>(null);
  readonly error = signal<string | null>(null);

  readonly fieldKeys: FieldKey[] = ['name', 'phone', 'email', 'group'];
  readonly consentOptions = ['Unknown', 'Granted', 'Declined'];

  readonly parsedRows = computed<ImportRow[]>(() => {
    const map = this.mapping();
    return this.rows().map((row, index) => ({
      rowNumber: index + 1,
      name: this.cell(row, map.name),
      phoneNumber: this.cell(row, map.phone),
      email: this.cell(row, map.email),
      group: this.cell(row, map.group)
    }));
  });

  readonly detectedLabels = computed(() => FIELD_LABEL);

  readonly previewTableRows = computed(() => this.parsedRows().slice(0, 15));

  constructor() {
    void this.groupsApi.list().then(g => this.groups.set(g)).catch(() => this.groups.set([]));
  }

  async onFilePicked(event: Event): Promise<void> {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    if (!file) return;

    this.error.set(null);
    this.summary.set(null);
    this.fileName.set(file.name);

    try {
      const buffer = await file.arrayBuffer();
      const wb = XLSX.read(buffer, { type: 'array' });
      const sheetName = wb.SheetNames[0];

      if (!sheetName) {
        this.error.set('File tidak memiliki sheet apa pun.');
        return;
      }

      const matrix = XLSX.utils.sheet_to_json<(string | number | null)[]>(wb.Sheets[sheetName], {
        header: 1,
        defval: null,
        blankrows: false
      });

      const [headerLine, ...body] = matrix;
      const headers = (headerLine ?? []).map((h, i) =>
        h === null || h === undefined || String(h).trim() === '' ? `Kolom ${i + 1}` : String(h).trim()
      );

      this.columns.set(headers);
      this.rows.set(body.map(r => headers.map((_, i) => this.toStringOrNull(r?.[i]))));
      this.mapping.set(this.autoMap(headers));

      if (this.rows().length === 0) {
        this.error.set('Sheet hanya berisi baris header, tidak ada data kontak.');
      }
    } catch {
      this.error.set('File tidak dapat dibaca. Pastikan format .xlsx, .xls, atau .csv.');
      this.fileName.set('');
    } finally {
      input.value = '';
    }
  }

  private autoMap(headers: string[]): Record<FieldKey, number> {
    const normalized = headers.map(h => h.toLowerCase().replace(/[.::]/g, ' ').replace(/\s+/g, ' ').trim());
    const result: Record<FieldKey, number> = { name: -1, phone: -1, email: -1, group: -1 };

    for (const key of this.fieldKeys) {
      const hints = HEADER_HINTS[key];
      const exact = normalized.findIndex(h => hints.includes(h));
      result[key] = exact >= 0 ? exact : normalized.findIndex(h => hints.some(guess => h.includes(guess)));
    }

    // Tanpa header yang bisa dibaca, pakai urutan standar import TMG.
    if (result.name < 0 && result.phone < 0) {
      result.name = 0;
      result.phone = 1;
      result.email = headers.length > 2 ? 2 : -1;
      result.group = headers.length > 3 ? 3 : -1;
    }

    return result;
  }

  changeMapping(key: FieldKey, event: Event): void {
    const value = Number((event.target as HTMLSelectElement).value);
    this.mapping.update(map => ({ ...map, [key]: value }));
    this.summary.set(null);
  }

  onDefaultGroupChange(event: Event): void {
    const value = (event.target as HTMLSelectElement).value;
    this.defaultGroupId.set(value === '' ? '' : Number(value));
  }

  async runPreview(): Promise<void> {
    const rows = this.parsedRows();
    if (rows.length === 0) {
      this.toast.warning('Belum ada baris data untuk dipratinjau.');
      return;
    }

    this.previewing.set(true);
    this.error.set(null);

    try {
      this.summary.set(await this.contacts.import(rows, this.consentStatus(), true, this.numeric(this.defaultGroupId())));
    } catch (err) {
      this.error.set(err instanceof ApiError ? err.message : 'Pratinjau gagal.');
    } finally {
      this.previewing.set(false);
    }
  }

  async commit(): Promise<void> {
    const rows = this.parsedRows();
    this.committing.set(true);
    this.error.set(null);

    try {
      const res = await this.contacts.import(rows, this.consentStatus(), false, this.numeric(this.defaultGroupId()));
      this.summary.set(res);
      this.toast.success(`${res.importedRows} kontak baru disimpan.`);
      if (res.duplicateRows > 0) {
        this.toast.warning(`${res.duplicateRows} baris dilewati karena nomor sudah ada.`);
      }
    } catch (err) {
      this.error.set(err instanceof ApiError ? err.message : 'Import gagal.');
    } finally {
      this.committing.set(false);
    }
  }

  downloadTemplate(): void {
    const ws = XLSX.utils.aoa_to_sheet([
      ['Nama', 'Nomor HP', 'Email', 'Grup'],
      ['Budi Santoso', '081234567890', 'budi@contoh.id', 'Customers'],
      ['Siti Aminah', '+62 812-3456-7890', '', 'Event Participants']
    ]);
    ws['!cols'] = [{ wch: 24 }, { wch: 20 }, { wch: 26 }, { wch: 22 }];

    const wb = XLSX.utils.book_new();
    XLSX.utils.book_append_sheet(wb, ws, 'Kontak');
    const out = XLSX.write(wb, { bookType: 'xlsx', type: 'array' });
    this.saveBlob(new Blob([out], { type: 'application/octet-stream' }), 'template-kontak-tmg.xlsx');
  }

  reset(): void {
    this.fileName.set('');
    this.columns.set([]);
    this.rows.set([]);
    this.summary.set(null);
    this.error.set(null);
  }

  columnOptions(): { index: number; label: string }[] {
    return this.columns().map((label, index) => ({ index, label }));
  }

  private saveBlob(blob: Blob, name: string): void {
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = name;
    a.click();
    URL.revokeObjectURL(url);
  }

  private numeric(value: number | ''): number | null {
    return value === '' ? null : value;
  }

  private cell(row: (string | null)[], index: number): string | null {
    return index < 0 ? null : row[index] ?? null;
  }

  private toStringOrNull(value: unknown): string | null {
    if (value === null || value === undefined) return null;
    const text = String(value).trim();
    return text === '' ? null : text;
  }
}
