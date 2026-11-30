import { Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { ReportsService } from '../../core/api.services';
import { ApiError, AuthService } from '../../core/auth.service';
import { environment } from '../../../environments/environment';
import { SystemInfo, UserProfile } from '../../core/models';
import { ToastService } from '../../core/ui.service';
import { EmptyStateComponent, PageHeaderComponent } from '../../shared/presentational';
import { AppIconComponent } from '../../shared/app-icon.component';
import { DateTimePipe, InitialsPipe } from '../../shared/status.pipe';

@Component({
  selector: 'app-settings',
  imports: [RouterLink, PageHeaderComponent, EmptyStateComponent, AppIconComponent, DateTimePipe, InitialsPipe],
  templateUrl: './settings.html',
  styleUrl: './settings.scss'
})
export class SettingsComponent {
  private readonly reportsApi = inject(ReportsService);
  readonly auth = inject(AuthService);
  private readonly toast = inject(ToastService);

  readonly info = signal<SystemInfo | null>(null);
  readonly profile = signal<UserProfile | null>(this.auth.user);
  readonly loading = signal(true);
  readonly refreshing = signal(false);
  readonly error = signal<string | null>(null);

  readonly apiUrl = environment.apiUrl || 'satu origin dengan backend';

  constructor() {
    void this.load();
  }

  async load(): Promise<void> {
    this.loading.set(true);
    this.error.set(null);

    try {
      this.info.set(await this.reportsApi.systemInfo());
    } catch (err) {
      this.error.set(err instanceof ApiError ? err.message : 'Gagal memuat informasi sistem.');
    } finally {
      this.loading.set(false);
    }
  }

  async refreshProfile(): Promise<void> {
    this.refreshing.set(true);
    const fresh = await this.auth.refreshProfile();
    if (fresh) {
      this.profile.set(fresh);
      this.toast.success('Profil diperbarui dari server.');
    } else {
      this.toast.error('Profil gagal dimuat ulang.');
    }
    this.refreshing.set(false);
  }
}
