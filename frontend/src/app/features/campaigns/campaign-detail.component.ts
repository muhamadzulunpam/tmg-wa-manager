import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import {
  ActivitiesService,
  CampaignsService,
  ContactsService,
  GroupsService
} from '../../core/api.services';
import { ApiError } from '../../core/auth.service';
import {
  AddRecipientsResult,
  CampaignDetail as CampaignDetailModel,
  CampaignRecipient,
  ContactGroup,
  ContactLookup,
  SendingActivity
} from '../../core/models';
import { ConfirmService, ToastService } from '../../core/ui.service';
import {
  EmptyStateComponent,
  PageHeaderComponent,
  StatCardComponent
} from '../../shared/presentational';
import { AppIconComponent } from '../../shared/app-icon.component';
import { DateTimePipe, InitialsPipe, StatusClassPipe, StatusLabelPipe } from '../../shared/status.pipe';

@Component({
  selector: 'app-campaign-detail',
  imports: [
    FormsModule,
    RouterLink,
    PageHeaderComponent,
    StatCardComponent,
    EmptyStateComponent,
    AppIconComponent,
    DateTimePipe,
    InitialsPipe,
    StatusLabelPipe,
    StatusClassPipe
  ],
  templateUrl: './campaign-detail.html',
  styleUrl: './campaign-detail.scss'
})
export class CampaignDetailComponent {
  private readonly campaignsApi = inject(CampaignsService);
  private readonly activitiesApi = inject(ActivitiesService);
  private readonly contactsApi = inject(ContactsService);
  private readonly groupsApi = inject(GroupsService);
  private readonly confirm = inject(ConfirmService);
  private readonly toast = inject(ToastService);
  private readonly router = inject(Router);

  readonly campaignId = signal(Number(inject(ActivatedRoute).snapshot.paramMap.get('id') ?? 0));
  readonly campaign = signal<CampaignDetailModel | null>(null);
  readonly activities = signal<SendingActivity[]>([]);
  readonly loading = signal(true);
  readonly busy = signal(false);
  readonly error = signal<string | null>(null);

  readonly recipientFilter = signal('');
  readonly showTemplate = signal(false);

  readonly addOpen = signal(false);
  readonly addTab = signal<'groups' | 'contacts'>('groups');
  readonly groups = signal<ContactGroup[]>([]);
  readonly pickedGroups = signal<number[]>([]);
  readonly candidates = signal<ContactLookup[]>([]);
  readonly candidateSearch = signal('');
  readonly pickedContacts = signal<number[]>([]);
  readonly addBusy = signal(false);
  readonly addResult = signal<AddRecipientsResult | null>(null);

  readonly filteredRecipients = computed(() => {
    const list = this.campaign()?.recipients ?? [];
    const status = this.recipientFilter();
    return status ? list.filter(r => r.activityStatus === status) : list;
  });

  readonly visibleCandidates = computed(() => {
    const q = this.candidateSearch().trim().toLowerCase();
    const added = new Set((this.campaign()?.recipients ?? []).map(r => r.contactId));
    return this.candidates()
      .filter(c => !added.has(c.id))
      .filter(c => !q || c.fullName.toLowerCase().includes(q) || c.phoneNumber.includes(q))
      .slice(0, 80);
  });

  readonly doneShare = computed(() => this.campaign()?.progress.completionPercentage ?? 0);

  constructor() {
    void this.load();
  }

  async load(): Promise<void> {
    this.loading.set(true);
    this.error.set(null);

    try {
      const [campaign, activities] = await Promise.all([
        this.campaignsApi.get(this.campaignId()),
        this.activitiesApi.campaignActivities(this.campaignId())
      ]);
      this.campaign.set(campaign);
      this.activities.set(activities);
    } catch (err) {
      this.error.set(err instanceof ApiError ? err.message : 'Gagal memuat detail campaign.');
    } finally {
      this.loading.set(false);
    }
  }

  async run(action: 'start' | 'complete' | 'cancel'): Promise<void> {
    const c = this.campaign();
    if (!c) return;

    if (action !== 'start') {
      const yes = await this.confirm.ask({
        title: action === 'complete' ? 'Selesaikan campaign' : 'Batalkan campaign',
        message:
          action === 'complete'
            ? 'Pastikan tidak ada penerima berstatus Menunggu. Catatan terkirim adalah konfirmasi manual admin.'
            : 'Campaign yang dibatalkan tidak bisa menerima pencatatan aktivitas lagi.',
        confirmLabel: action === 'complete' ? 'Selesaikan' : 'Batalkan campaign',
        danger: action === 'cancel'
      });
      if (!yes) return;
    }

    this.busy.set(true);
    try {
      if (action === 'start') {
        await this.campaignsApi.start(c.id);
        await this.router.navigate(['/campaigns', c.id, 'process']);
        return;
      }
      if (action === 'complete') {
        await this.campaignsApi.complete(c.id);
        this.toast.success('Campaign ditandai selesai.');
      } else {
        await this.campaignsApi.cancel(c.id);
        this.toast.info('Campaign dibatalkan.');
      }
      await this.load();
    } catch (err) {
      this.toast.error(err instanceof ApiError ? err.message : 'Aksi campaign gagal.');
    } finally {
      this.busy.set(false);
    }
  }

  async removeRecipient(recipient: CampaignRecipient): Promise<void> {
    const c = this.campaign();
    if (!c) return;

    const yes = await this.confirm.ask({
      title: 'Hapus penerima',
      message: `${recipient.recipientName} masih berstatus Menunggu. Hapus dari daftar penerima campaign ini?`,
      confirmLabel: 'Hapus penerima'
    });
    if (!yes) return;

    try {
      await this.campaignsApi.removeRecipient(c.id, recipient.id);
      this.toast.info('Penerima dihapus dari campaign.');
      await this.load();
    } catch (err) {
      this.toast.error(err instanceof ApiError ? err.message : 'Gagal menghapus penerima.');
    }
  }

  async openAdd(): Promise<void> {
    this.addOpen.set(true);
    this.addResult.set(null);
    this.pickedGroups.set([]);
    this.pickedContacts.set([]);
    this.addBusy.set(true);

    try {
      const [groups, eligible] = await Promise.all([this.groupsApi.list(), this.contactsApi.eligible()]);
      this.groups.set(groups);
      this.candidates.set(eligible);
    } catch (err) {
      this.toast.error(err instanceof ApiError ? err.message : 'Gagal memuat data penerima potensial.');
    } finally {
      this.addBusy.set(false);
    }
  }

  closeAdd(): void {
    this.addOpen.set(false);
  }

  togglePick(list: 'pickedGroups' | 'pickedContacts', id: number): void {
    const signalRef = list === 'pickedGroups' ? this.pickedGroups : this.pickedContacts;
    signalRef.update(items => (items.includes(id) ? items.filter(x => x !== id) : [...items, id]));
  }

  isPicked(list: 'pickedGroups' | 'pickedContacts', id: number): boolean {
    return (list === 'pickedGroups' ? this.pickedGroups() : this.pickedContacts()).includes(id);
  }

  async submitAdd(): Promise<void> {
    const c = this.campaign();
    if (!c) return;

    if (this.pickedGroups().length === 0 && this.pickedContacts().length === 0) {
      this.toast.warning('Pilih minimal satu grup atau kontak.');
      return;
    }

    this.addBusy.set(true);
    try {
      const res = await this.campaignsApi.addRecipients(c.id, {
        groupIds: this.pickedGroups(),
        contactIds: this.pickedContacts()
      });
      this.addResult.set(res);
      this.pickedGroups.set([]);
      this.pickedContacts.set([]);

      if (res.added > 0) {
        this.toast.success(`${res.added} penerima ditambahkan.`);
        await this.load();
      } else {
        this.toast.warning('Tidak ada penerima baru yang ditambahkan.');
      }
    } catch (err) {
      this.toast.error(err instanceof ApiError ? err.message : 'Gagal menambahkan penerima.');
    } finally {
      this.addBusy.set(false);
    }
  }

  onCandidateSearch(event: Event): void {
    this.candidateSearch.set((event.target as HTMLInputElement).value);
  }
}
