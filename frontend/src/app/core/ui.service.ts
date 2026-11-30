import { Injectable, signal } from '@angular/core';

export type ToastKind = 'success' | 'error' | 'info' | 'warning';

export interface Toast {
  id: number;
  kind: ToastKind;
  message: string;
}

/** notifikasi global sederhana berbasis signal, tanpa dependensi tambahan. */
@Injectable({ providedIn: 'root' })
export class ToastService {
  private nextId = 1;
  readonly toasts = signal<Toast[]>([]);

  show(kind: ToastKind, message: string, ttl = 5000): void {
    const toast: Toast = { id: this.nextId++, kind, message };
    this.toasts.update(list => [...list, toast]);
    setTimeout(() => this.dismiss(toast.id), ttl);
  }

  success(message: string): void {
    this.show('success', message);
  }

  error(message: string): void {
    this.show('error', message, 8000);
  }

  info(message: string): void {
    this.show('info', message);
  }

  warning(message: string): void {
    this.show('warning', message, 7000);
  }

  dismiss(id: number): void {
    this.toasts.update(list => list.filter(t => t.id !== id));
  }
}

export interface ConfirmOptions {
  title: string;
  message: string;
  confirmLabel?: string;
  cancelLabel?: string;
  danger?: boolean;
}

/** Dialog konfirmasi global. resolve(true) hanya bila admin menekan tombol konfirmasi. */
@Injectable({ providedIn: 'root' })
export class ConfirmService {
  private pending: ((value: boolean) => void) | null = null;
  readonly state = signal<{ options: ConfirmOptions } | null>(null);

  ask(options: ConfirmOptions): Promise<boolean> {
    this.state.set({ options });
    return new Promise<boolean>(resolve => {
      this.pending = resolve;
    });
  }

  answer(value: boolean): void {
    this.pending?.(value);
    this.pending = null;
    this.state.set(null);
  }
}
