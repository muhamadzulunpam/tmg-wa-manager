import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule, ReactiveFormsModule, FormBuilder, Validators } from '@angular/forms';
import { ContactsService, TemplatesService } from '../../core/api.services';
import { ApiError } from '../../core/auth.service';
import { ContactLookup, MessageTemplate, TemplatePreviewItem } from '../../core/models';
import { ConfirmService, ToastService } from '../../core/ui.service';
import { EmptyStateComponent, PageHeaderComponent } from '../../shared/presentational';
import { AppIconComponent } from '../../shared/app-icon.component';
import { DateTimePipe, InitialsPipe } from '../../shared/status.pipe';

const VARIABLE_PATTERN = /\{\{\s*([a-zA-Z0-9_]+)\s*\}\}/g;
const KNOWN_VARIABLES = ['name', 'phone', 'company'];

@Component({
  selector: 'app-templates',
  imports: [
    FormsModule,
    ReactiveFormsModule,
    PageHeaderComponent,
    EmptyStateComponent,
    AppIconComponent,
    DateTimePipe,
    InitialsPipe
  ],
  templateUrl: './templates.html',
  styleUrl: './templates.scss'
})
export class TemplatesComponent {
  private readonly templatesApi = inject(TemplatesService);
  private readonly contactsApi = inject(ContactsService);
  private readonly confirm = inject(ConfirmService);
  private readonly toast = inject(ToastService);
  private readonly fb = inject(FormBuilder);

  readonly templates = signal<MessageTemplate[]>([]);
  readonly loading = signal(true);
  readonly saving = signal(false);
  readonly error = signal<string | null>(null);

  readonly editor = signal<{ mode: 'new' | 'edit'; template?: MessageTemplate } | null>(null);
  readonly form = this.fb.nonNullable.group({
    templateName: ['', [Validators.required, Validators.maxLength(150)]],
    description: ['', Validators.maxLength(1000)],
    messageContent: ['', [Validators.required, Validators.maxLength(4000)]]
  });

  readonly previewFor = signal<MessageTemplate | null>(null);
  readonly candidates = signal<ContactLookup[]>([]);
  readonly pickedContacts = signal<number[]>([]);
  readonly previewRows = signal<TemplatePreviewItem[]>([]);
  readonly previewBusy = signal(false);

  readonly draftVariables = computed(() => this.extractVariables(this.form.controls.messageContent.value ?? ''));
  readonly knownVariables = KNOWN_VARIABLES;

  constructor() {
    void this.load();
  }

  async load(): Promise<void> {
    this.loading.set(true);
    this.error.set(null);

    try {
      this.templates.set(await this.templatesApi.list());
    } catch (err) {
      this.error.set(err instanceof ApiError ? err.message : 'Gagal memuat template.');
    } finally {
      this.loading.set(false);
    }
  }

  extractVariables(content: string): string[] {
    const found = new Set<string>();
    for (const match of content.matchAll(VARIABLE_PATTERN)) {
      found.add(match[1]);
    }
    return [...found];
  }

  openNew(): void {
    this.form.reset({
      templateName: '',
      description: '',
      messageContent: 'Halo {{name}},\n\n'
    });
    this.editor.set({ mode: 'new' });
  }

  openEdit(template: MessageTemplate): void {
    this.form.setValue({
      templateName: template.templateName,
      description: template.description ?? '',
      messageContent: template.messageContent
    });
    this.editor.set({ mode: 'edit', template });
  }

  closeEditor(): void {
    this.editor.set(null);
  }

  insertVariable(name: string): void {
    const control = this.form.controls.messageContent;
    control.setValue(`${control.value}{{${name}}}`);
    control.markAsDirty();
  }

  async save(): Promise<void> {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      this.toast.warning('Lengkapi isian template yang ditandai.');
      return;
    }

    const target = this.editor();
    if (!target) return;

    const raw = this.form.getRawValue();
    const payload = {
      templateName: raw.templateName.trim(),
      description: raw.description.trim() || null,
      messageContent: raw.messageContent
    };

    this.saving.set(true);
    try {
      if (target.mode === 'new') {
        await this.templatesApi.create(payload);
        this.toast.success('Template disimpan.');
      } else if (target.template) {
        await this.templatesApi.update(target.template.id, payload);
        this.toast.success('Template diperbarui. Campaign Draft/Ready memakai versi terbaru.');
      }
      this.closeEditor();
      await this.load();
    } catch (err) {
      this.toast.error(err instanceof ApiError ? err.message : 'Gagal menyimpan template.');
    } finally {
      this.saving.set(false);
    }
  }

  async remove(template: MessageTemplate): Promise<void> {
    const yes = await this.confirm.ask({
      title: 'Hapus template',
      message:
        template.usageCount > 0
          ? `Template "${template.templateName}" dipakai ${template.usageCount} campaign. campaign berjalan tetap memakai snapshot pesannya, tapi Anda tidak bisa menghapus template ini sekarang.`
          : `Hapus template "${template.templateName}"?`,
      confirmLabel: 'Hapus',
      danger: true
    });
    if (!yes) return;

    try {
      await this.templatesApi.remove(template.id);
      this.toast.success('Template dihapus.');
      await this.load();
    } catch (err) {
      this.toast.error(err instanceof ApiError ? err.message : 'Gagal menghapus template.');
    }
  }

  async openPreview(template: MessageTemplate): Promise<void> {
    this.previewFor.set(template);
    this.previewRows.set([]);
    this.pickedContacts.set([]);

    if (this.candidates().length === 0) {
      try {
        this.candidates.set(await this.contactsApi.eligible());
      } catch {
        this.candidates.set([]);
      }
    }
  }

  closePreview(): void {
    this.previewFor.set(null);
  }

  toggleContact(id: number): void {
    this.pickedContacts.update(list => {
      if (list.includes(id)) return list.filter(x => x !== id);
      if (list.length >= 20) {
        this.toast.warning('Preview maksimal 20 kontak.');
        return list;
      }
      return [...list, id];
    });
  }

  async runPreview(): Promise<void> {
    const template = this.previewFor();
    if (!template) return;

    const ids = this.pickedContacts();
    if (ids.length === 0) {
      this.toast.warning('Pilih minimal satu kontak untuk pratinjau.');
      return;
    }

    this.previewBusy.set(true);
    try {
      this.previewRows.set(await this.templatesApi.preview(template.messageContent, ids));
    } catch (err) {
      this.toast.error(err instanceof ApiError ? err.message : 'Pratinjau gagal.');
    } finally {
      this.previewBusy.set(false);
    }
  }

  isKnown(variable: string): boolean {
    return KNOWN_VARIABLES.includes(variable);
  }

  readonly unknownVariables = computed(() => this.draftVariables().filter(v => !KNOWN_VARIABLES.includes(v)));
  readonly unknownVariableLabel = computed(() => this.unknownVariables().join(', '));
}
