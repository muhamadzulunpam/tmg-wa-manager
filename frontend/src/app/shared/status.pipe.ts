import { Pipe, PipeTransform } from '@angular/core';

export const STATUS_LABELS: Record<string, string> = {
  Pending: 'Menunggu',
  ChatOpened: 'Chat dibuka',
  SentManually: 'Terkirim (manual)',
  Failed: 'Gagal',
  Skipped: 'Dilewati',
  Draft: 'Draft',
  Ready: 'Siap',
  InProgress: 'Berjalan',
  Completed: 'Selesai',
  Cancelled: 'Dibatalkan',
  Unknown: 'Belum ada',
  Granted: 'Sudah izin',
  Declined: 'Tolak',
  Valid: 'Valid',
  Invalid: 'Tidak valid',
  Duplicate: 'Duplikat',
  WillImport: 'Akan disimpan',
  NotDocumented: 'Tidak didokumentasikan',
  ManualInput: 'Input manual',
  ExcelImport: 'Import Excel',
  DirectReply: 'Balasan langsung',
  Form: 'Formulir',
  ManualRequest: 'Permintaan manual',
  Complaint: 'Keluhan',
  UnsubscribeLink: 'Tautan berhenti',
  PhoneCall: 'Telepon',
  InPerson: 'Tatap muka',
  AdminDecision: 'Keputusan admin',
  Login: 'Login',
  LoginFailed: 'Login gagal',
  Create: 'Buat data',
  Update: 'Ubah data',
  Delete: 'Hapus data',
  Import: 'Import data',
  Export: 'Export data',
  StartCampaign: 'Mulai campaign',
  CancelCampaign: 'Batalkan campaign',
  CompleteCampaign: 'Selesaikan campaign',
  RecordActivity: 'Catat status',
  OptOut: 'Opt-out',
  OptIn: 'Opt-in'
};

export const ENTITY_LABELS: Record<string, string> = {
  User: 'Pengguna',
  Contact: 'Kontak',
  ContactGroup: 'Grup kontak',
  MessageTemplate: 'Template pesan',
  Campaign: 'Campaign',
  CampaignRecipient: 'Penerima campaign'
};

export const STATUS_CLASSES: Record<string, string> = {
  Pending: 'status-pill status-pill--muted',
  ChatOpened: 'status-pill status-pill--info',
  SentManually: 'status-pill status-pill--ok',
  Failed: 'status-pill status-pill--danger',
  Skipped: 'status-pill status-pill--warn',
  Draft: 'status-pill status-pill--muted',
  Ready: 'status-pill status-pill--info',
  InProgress: 'status-pill status-pill--primary',
  Completed: 'status-pill status-pill--ok',
  Cancelled: 'status-pill status-pill--danger',
  Unknown: 'status-pill status-pill--warn',
  Granted: 'status-pill status-pill--ok',
  Declined: 'status-pill status-pill--danger',
  Valid: 'status-pill status-pill--ok',
  Invalid: 'status-pill status-pill--danger',
  Duplicate: 'status-pill status-pill--warn',
  WillImport: 'status-pill status-pill--primary'
};

@Pipe({ name: 'statusLabel', standalone: true })
export class StatusLabelPipe implements PipeTransform {
  transform(value: string | null | undefined): string {
    if (!value) return '-';
    return STATUS_LABELS[value] ?? value;
  }
}

@Pipe({ name: 'statusClass', standalone: true })
export class StatusClassPipe implements PipeTransform {
  transform(value: string | null | undefined): string {
    if (!value) return 'status-pill status-pill--muted';
    return STATUS_CLASSES[value] ?? 'status-pill status-pill--muted';
  }
}

/** Inisial untuk avatar: maksimal dua huruf, tanpa helper di tiap komponen. */
@Pipe({ name: 'initials', standalone: true })
export class InitialsPipe implements PipeTransform {
  transform(value: string | null | undefined): string {
    if (!value) return '?';
    const parts = value.trim().split(/\s+/).filter(Boolean).slice(0, 2);
    const text = parts.map(part => part.charAt(0)).join('');
    return text.toUpperCase() || '?';
  }
}

@Pipe({ name: 'dateTime', standalone: true })export class DateTimePipe implements PipeTransform {
  transform(value: string | Date | null | undefined): string {
    const date = this.toDate(value);
    if (!date) return '-';
    return new Intl.DateTimeFormat('id-ID', {
      day: '2-digit',
      month: 'short',
      year: 'numeric',
      hour: '2-digit',
      minute: '2-digit',
      timeZone: 'Asia/Jakarta'
    }).format(date);
  }

  /**
   * Backend menyimpan waktu dalam UTC, tetapi SQL Server mengirim datetime tanpa
   * penanda zona ("2026-11-25T04:12:00"). Tanpa penanda, JSanggap itu waktu lokal,
   * jadi jam-nya meleset 7 jam. Di sini string tanpa offset dianggap UTC.
   */
  private toDate(value: string | Date | null | undefined): Date | null {
    if (!value) return null;
    if (value instanceof Date) return Number.isNaN(value.getTime()) ? null : value;

    const hasZone = /(?:Z|[+-]\d{2}:?\d{2})$/.test(value);
    const date = new Date(hasZone ? value : `${value}Z`);
    return Number.isNaN(date.getTime()) ? null : date;
  }
}
