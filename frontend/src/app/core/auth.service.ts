import { HttpClient, HttpErrorResponse, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { environment } from '../../environments/environment';
import { AuthResponse, UserProfile } from '../core/models';

const TOKEN_KEY = 'tmg.wa.token';
const USER_KEY = 'tmg.wa.user';

@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);

  get token(): string | null {
    return localStorage.getItem(TOKEN_KEY);
  }

  get user(): UserProfile | null {
    const raw = localStorage.getItem(USER_KEY);
    return raw ? (JSON.parse(raw) as UserProfile) : null;
  }

  get isLoggedIn(): boolean {
    return !!this.token;
  }

  async login(email: string, password: string): Promise<UserProfile> {
    const res = await this.request<AuthResponse>('POST', '/api/auth/login', { email, password }, false);
    localStorage.setItem(TOKEN_KEY, res.token);
    localStorage.setItem(USER_KEY, JSON.stringify(res.user));
    return res.user;
  }

  async refreshProfile(): Promise<UserProfile | null> {
    try {
      const profile = await this.request<UserProfile>('GET', '/api/auth/me');
      localStorage.setItem(USER_KEY, JSON.stringify(profile));
      return profile;
    } catch {
      return null;
    }
  }

  logout(): void {
    localStorage.removeItem(TOKEN_KEY);
    localStorage.removeItem(USER_KEY);
    this.router.navigate(['/login']);
  }

  /** Semua service memakai ini agar penanganan error dan prefix API konsisten. */
  async request<T>(method: string, path: string, body?: unknown, auth = true): Promise<T> {
    const url = `${environment.apiUrl}${path}`;
    const options: {
      headers?: Record<string, string>;
      body?: unknown;
      params?: HttpParams;
    } = {};

    if (auth && this.token) {
      options.headers = { Authorization: `Bearer ${this.token}` };
    }

    try {
      if (method === 'GET') {
        return await firstValueFrom(this.http.get<T>(url, options));
      }
      if (method === 'DELETE') {
        return (await firstValueFrom(this.http.delete<T>(url, options))) ?? (undefined as T);
      }
      options.body = body ?? {};
      if (method === 'PUT') {
        return await firstValueFrom(this.http.put<T>(url, options.body, options));
      }
      return await firstValueFrom(this.http.post<T>(url, options.body, options));
    } catch (err) {
      throw toApiError(err, this);
    }
  }
}

export class ApiError extends Error {
  constructor(
    message: string,
    readonly status: number,
    readonly fields: Record<string, string[]> = {}
  ) {
    super(message);
    this.name = 'ApiError';
  }
}

/** Mengubah HttpErrorResponse menjadi pesan Bahasa Indonesia yang bisa langsung ditampilkan. */
function toApiError(err: unknown, auth: AuthService): ApiError {
  if (err instanceof HttpErrorResponse) {
    const body = err.error as { message?: string; fields?: Record<string, string[]> } | null;

    if (err.status === 401 && auth.isLoggedIn) {
      auth.logout();
      return new ApiError('Sesi berakhir. Silakan login kembali.', 401);
    }

    if (err.status === 0) {
      return new ApiError('Tidak dapat menghubungi server. Pastikan API berjalan di ' + environment.apiUrl, 0);
    }

    return new ApiError(
      body?.message ?? `Permintaan gagal (${err.status}).`,
      err.status,
      body?.fields ?? {}
    );
  }

  return new ApiError(err instanceof Error ? err.message : 'Terjadi kesalahan tidak diketahui.', -1);
}

export function buildParams(values: Record<string, unknown>): HttpParams {
  let params = new HttpParams();
  for (const [key, value] of Object.entries(values)) {
    if (value === null || value === undefined || value === '') {
      continue;
    }
    params = params.set(key, String(value));
  }
  return params;
}
