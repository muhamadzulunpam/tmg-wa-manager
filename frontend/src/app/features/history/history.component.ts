import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { ActivitiesService, CampaignsService } from '../../core/api.services';
import { ApiError } from '../../core/auth.service';
import { Campaign, PagedResult, SendingActivity } from '../../core/models';
import { EmptyStateComponent, PageHeaderComponent, PaginationComponent } from '../../shared/presentational';
import { AppIconComponent } from '../../shared/app-icon.component';
import { DateTimePipe, StatusClassPipe, StatusLabelPipe } from '../../shared/status.pipe';

@Component({
  selector: 'app-history',
  imports: [
    FormsModule,
    RouterLink,
    PageHeaderComponent,
    PaginationComponent,
    EmptyStateComponent,
    AppIconComponent,
    DateTimePipe,
    StatusLabelPipe,
    StatusClassPipe
  ],
  templateUrl: './history.html',
  styleUrl: './history.scss'
})
export class HistoryComponent {
  private readonly activitiesApi = inject(ActivitiesService);
  private readonly campaignsApi = inject(CampaignsService);

  readonly items = signal<SendingActivity[]>([]);
  readonly campaigns = signal<Campaign[]>([]);
  readonly total = signal(0);
  readonly page = signal(1);
  readonly pageSize = 25;
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  expanded = signal<number | null>(null);

  readonly search = signal('');
  readonly campaignId = signal<string>(inject(ActivatedRoute).snapshot.queryParamMap.get('campaignId') ?? '');
  readonly status = signal('');
  readonly from = signal('');
  readonly to = signal('');

  constructor() {
    void this.campaignsApi.list().then(c => this.campaigns.set(c)).catch(() => this.campaigns.set([]));
    void this.load();
  }

  async load(targetPage = this.page()): Promise<void> {
    this.loading.set(true);
    this.error.set(null);
    this.page.set(targetPage);

    try {
      const res: PagedResult<SendingActivity> = await this.activitiesApi.history({
        search: this.search().trim() || undefined,
        campaignId: this.campaignId() === '' ? null : Number(this.campaignId()),
        status: this.status() || undefined,
        from: this.from() || undefined,
        to: this.to() || undefined,
        page: targetPage,
        pageSize: this.pageSize
      });

      this.items.set(res.items);
      this.total.set(res.totalCount);
    } catch (err) {
      this.error.set(err instanceof ApiError ? err.message : 'Gagal memuat riwayat aktivitas.');
    } finally {
      this.loading.set(false);
    }
  }

  setFilter(key: 'search' | 'status' | 'campaignId' | 'from' | 'to', event: Event): void {
    const value = (event.target as HTMLInputElement).value;
    this[key].set(value);
    void this.load(1);
  }

  async reset(): Promise<void> {
    this.search.set('');
    this.status.set('');
    this.campaignId.set('');
    this.from.set('');
    this.to.set('');
    await this.load(1);
  }

  toggle(rowId: number): void {
    this.expanded.set(this.expanded() === rowId ? null : rowId);
  }
}
