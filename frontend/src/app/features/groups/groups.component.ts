import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule, ReactiveFormsModule, FormBuilder, Validators } from '@angular/forms';
import { ContactsService, GroupsService } from '../../core/api.services';
import { ApiError } from '../../core/auth.service';
import { ContactGroup, ContactLookup } from '../../core/models';
import { ConfirmService, ToastService } from '../../core/ui.service';
import { EmptyStateComponent, PageHeaderComponent } from '../../shared/presentational';
import { DateTimePipe, InitialsPipe } from '../../shared/status.pipe';
import { AppIconComponent } from '../../shared/app-icon.component';

@Component({
  selector: 'app-groups',
  imports: [FormsModule, ReactiveFormsModule, PageHeaderComponent, EmptyStateComponent, AppIconComponent, DateTimePipe, InitialsPipe],
  templateUrl: './groups.html',
  styleUrl: './groups.scss'
})
export class GroupsComponent {
  private readonly groupsApi = inject(GroupsService);
  private readonly contactsApi = inject(ContactsService);
  private readonly confirm = inject(ConfirmService);
  private readonly toast = inject(ToastService);
  private readonly fb = inject(FormBuilder);

  readonly groups = signal<ContactGroup[]>([]);
  readonly loading = signal(true);
  readonly saving = signal(false);
  readonly error = signal<string | null>(null);

  readonly editor = signal<{ mode: 'new' | 'edit'; group?: ContactGroup } | null>(null);
  readonly form = this.fb.nonNullable.group({
    name: ['', [Validators.required, Validators.maxLength(150)]],
    description: ['', Validators.maxLength(1000)]
  });

  /** Panel anggota: grup yang sedang dibuka + daftar kontak. */
  readonly memberGroup = signal<ContactGroup | null>(null);
  readonly members = signal<ContactLookup[]>([]);
  readonly candidates = signal<ContactLookup[]>([]);
  readonly candidateFilter = signal('');
  readonly selectedCandidates = signal<number[]>([]);
  readonly memberBusy = signal(false);

  readonly filteredCandidates = computed(() => {
    const q = this.candidateFilter().trim().toLowerCase();
    const memberIds = new Set(this.members().map(m => m.id));
    return this.candidates()
      .filter(c => !memberIds.has(c.id))
      .filter(c => !q || c.fullName.toLowerCase().includes(q) || c.phoneNumber.includes(q))
      .slice(0, 60);
  });

  readonly totalMembers = computed(() => this.groups().reduce((sum, g) => sum + g.memberCount, 0));

  constructor() {
    void this.load();
  }

  async load(): Promise<void> {
    this.loading.set(true);
    this.error.set(null);

    try {
      this.groups.set(await this.groupsApi.list());
    } catch (err) {
      this.error.set(err instanceof ApiError ? err.message : 'Gagal memuat grup kontak.');
    } finally {
      this.loading.set(false);
    }
  }

  openNew(): void {
    this.form.reset({ name: '', description: '' });
    this.editor.set({ mode: 'new' });
  }

  openEdit(group: ContactGroup): void {
    this.form.setValue({ name: group.name, description: group.description ?? '' });
    this.editor.set({ mode: 'edit', group });
  }

  closeEditor(): void {
    this.editor.set(null);
  }

  async save(): Promise<void> {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    const target = this.editor();
    if (!target) return;

    const { name, description } = this.form.getRawValue();
    const payload = { name: name.trim(), description: description.trim() || null };

    this.saving.set(true);
    try {
      if (target.mode === 'new') {
        await this.groupsApi.create(payload);
        this.toast.success(`Grup ${payload.name} dibuat.`);
      } else if (target.group) {
        await this.groupsApi.update(target.group.id, payload);
        this.toast.success('Grup diperbarui.');
      }
      this.closeEditor();
      await this.load();
    } catch (err) {
      this.toast.error(err instanceof ApiError ? err.message : 'Gagal menyimpan grup.');
    } finally {
      this.saving.set(false);
    }
  }

  async remove(group: ContactGroup): Promise<void> {
    const yes = await this.confirm.ask({
      title: 'Hapus grup',
      message: `Grup "${group.name}" akan dihapus. Kontak di dalamnya tetap ada, hanya keanggotaannya hilang.`,
      confirmLabel: 'Hapus grup',
      danger: true
    });
    if (!yes) return;

    try {
      await this.groupsApi.remove(group.id);
      this.toast.success('Grup dihapus.');
      if (this.memberGroup()?.id === group.id) {
        this.closeMembers();
      }
      await this.load();
    } catch (err) {
      this.toast.error(err instanceof ApiError ? err.message : 'Gagal menghapus grup.');
    }
  }

  async openMembers(group: ContactGroup): Promise<void> {
    this.memberGroup.set(group);
    this.members.set([]);
    this.selectedCandidates.set([]);
    this.candidateFilter.set('');
    this.memberBusy.set(true);

    try {
      const [members, eligible] = await Promise.all([
        this.groupsApi.members(group.id),
        this.contactsApi.eligible()
      ]);
      this.members.set(members);
      this.candidates.set(eligible);
    } catch (err) {
      this.toast.error(err instanceof ApiError ? err.message : 'Gagal memuat anggota grup.');
    } finally {
      this.memberBusy.set(false);
    }
  }

  closeMembers(): void {
    this.memberGroup.set(null);
  }

  toggleCandidate(id: number): void {
    this.selectedCandidates.update(list => (list.includes(id) ? list.filter(x => x !== id) : [...list, id]));
  }

  async addSelected(): Promise<void> {
    const group = this.memberGroup();
    const ids = this.selectedCandidates();
    if (!group || ids.length === 0) return;

    this.memberBusy.set(true);
    try {
      const res = await this.groupsApi.addMembers(group.id, ids);
      this.toast.success(`${res.added} kontak ditambahkan ke ${group.name}.`);
      this.selectedCandidates.set([]);
      this.members.set(await this.groupsApi.members(group.id));
      await this.load();
    } catch (err) {
      this.toast.error(err instanceof ApiError ? err.message : 'Gagal menambahkan anggota.');
    } finally {
      this.memberBusy.set(false);
    }
  }

  async removeMember(member: ContactLookup): Promise<void> {
    const group = this.memberGroup();
    if (!group) return;

    const yes = await this.confirm.ask({
      title: 'Keluarkan dari grup',
      message: `Keluarkan ${member.fullName} dari grup ${group.name}?`,
      confirmLabel: 'Keluarkan'
    });
    if (!yes) return;

    try {
      await this.groupsApi.removeMembers(group.id, [member.id]);
      this.members.update(list => list.filter(m => m.id !== member.id));
      await this.load();
      this.toast.info(`${member.fullName} keluar dari grup.`);
    } catch (err) {
      this.toast.error(err instanceof ApiError ? err.message : 'Gagal mengeluarkan anggota.');
    }
  }
}
