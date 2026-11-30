import { Injectable, inject } from '@angular/core';
import { AuthService, buildParams } from '../core/auth.service';
import {
  AddRecipientsResult,
  AuditLog,
  Campaign,
  CampaignDetail,
  CampaignRecipient,
  CampaignReport,
  Contact,
  ContactGroup,
  ContactLookup,
  ContactUpsert,
  ConsentHistory,
  Dashboard,
  ImportRow,
  ImportSummary,
  MessageTemplate,
  PagedResult,
  SendingActivity,
  SystemInfo,
  TemplatePreviewItem
} from '../core/models';

@Injectable({ providedIn: 'root' })
export class ContactsService {
  private readonly api = inject(AuthService);

  list(params: {
    search?: string;
    groupId?: number | null;
    consentStatus?: string;
    optedOut?: boolean | null;
    page?: number;
    pageSize?: number;
  }): Promise<PagedResult<Contact>> {
    return this.api.request<PagedResult<Contact>>(
      'GET',
      `/api/contacts?${buildParams(params).toString()}`
    );
  }

  optedOut(page = 1, pageSize = 20): Promise<PagedResult<Contact>> {
    return this.api.request<PagedResult<Contact>>('GET', `/api/contacts/opted-out?page=${page}&pageSize=${pageSize}`);
  }

  eligible(groupId?: number | null): Promise<ContactLookup[]> {
    return this.api.request<ContactLookup[]>('GET', `/api/contacts/eligible?${buildParams({ groupId }).toString()}`);
  }

  get(id: number): Promise<Contact> {
    return this.api.request<Contact>('GET', `/api/contacts/${id}`);
  }

  create(body: ContactUpsert): Promise<Contact> {
    return this.api.request<Contact>('POST', '/api/contacts', body);
  }

  update(id: number, body: ContactUpsert): Promise<Contact> {
    return this.api.request<Contact>('PUT', `/api/contacts/${id}`, body);
  }

  remove(id: number): Promise<void> {
    return this.api.request<void>('DELETE', `/api/contacts/${id}`);
  }

  optOut(id: number, body: { source: string; reason?: string; occurredAt?: string }): Promise<Contact> {
    return this.api.request<Contact>('POST', `/api/contacts/${id}/opt-out`, body);
  }

  optIn(id: number, body: { reason?: string; occurredAt?: string }): Promise<Contact> {
    return this.api.request<Contact>('POST', `/api/contacts/${id}/opt-in`, body);
  }

  consentHistory(id: number): Promise<ConsentHistory[]> {
    return this.api.request<ConsentHistory[]>('GET', `/api/contacts/${id}/consent-history`);
  }

  import(rows: ImportRow[], consentStatus: string, dryRun: boolean, defaultGroupId?: number | null): Promise<ImportSummary> {
    return this.api.request<ImportSummary>('POST', '/api/contacts/import', {
      rows,
      consentStatus,
      dryRun,
      defaultGroupId: defaultGroupId ?? null
    });
  }
}

@Injectable({ providedIn: 'root' })
export class GroupsService {
  private readonly api = inject(AuthService);

  list(): Promise<ContactGroup[]> {
    return this.api.request<ContactGroup[]>('GET', '/api/contact-groups');
  }

  create(body: { name: string; description?: string | null }): Promise<ContactGroup> {
    return this.api.request<ContactGroup>('POST', '/api/contact-groups', body);
  }

  update(id: number, body: { name: string; description?: string | null }): Promise<ContactGroup> {
    return this.api.request<ContactGroup>('PUT', `/api/contact-groups/${id}`, body);
  }

  remove(id: number): Promise<void> {
    return this.api.request<void>('DELETE', `/api/contact-groups/${id}`);
  }

  members(id: number): Promise<ContactLookup[]> {
    return this.api.request<ContactLookup[]>('GET', `/api/contact-groups/${id}/members`);
  }

  addMembers(id: number, contactIds: number[]): Promise<{ added: number }> {
    return this.api.request<{ added: number }>('POST', `/api/contact-groups/${id}/members`, { contactIds });
  }

  removeMembers(id: number, contactIds: number[]): Promise<{ removed: number }> {
    return this.api.request<{ removed: number }>('DELETE', `/api/contact-groups/${id}/members`, { contactIds });
  }
}

@Injectable({ providedIn: 'root' })
export class TemplatesService {
  private readonly api = inject(AuthService);

  list(): Promise<MessageTemplate[]> {
    return this.api.request<MessageTemplate[]>('GET', '/api/templates');
  }

  create(body: { templateName: string; messageContent: string; description?: string | null }): Promise<MessageTemplate> {
    return this.api.request<MessageTemplate>('POST', '/api/templates', body);
  }

  update(id: number, body: { templateName: string; messageContent: string; description?: string | null }): Promise<MessageTemplate> {
    return this.api.request<MessageTemplate>('PUT', `/api/templates/${id}`, body);
  }

  remove(id: number): Promise<void> {
    return this.api.request<void>('DELETE', `/api/templates/${id}`);
  }

  preview(messageContent: string, contactIds: number[]): Promise<TemplatePreviewItem[]> {
    return this.api.request<TemplatePreviewItem[]>('POST', '/api/templates/preview', { messageContent, contactIds });
  }
}

@Injectable({ providedIn: 'root' })
export class CampaignsService {
  private readonly api = inject(AuthService);

  list(
    params: { status?: string; search?: string; month?: number; year?: number; campaignId?: number } = {}
  ): Promise<Campaign[]> {
    return this.api.request<Campaign[]>('GET', `/api/campaigns?${buildParams(params).toString()}`);
  }

  get(id: number): Promise<CampaignDetail> {
    return this.api.request<CampaignDetail>('GET', `/api/campaigns/${id}`);
  }

  create(body: { campaignName: string; description?: string | null; messageTemplateId: number; scheduledAt?: string | null }): Promise<Campaign> {
    return this.api.request<Campaign>('POST', '/api/campaigns', body);
  }

  update(id: number, body: { campaignName: string; description?: string | null; messageTemplateId: number; scheduledAt?: string | null }): Promise<Campaign> {
    return this.api.request<Campaign>('PUT', `/api/campaigns/${id}`, body);
  }

  remove(id: number): Promise<void> {
    return this.api.request<void>('DELETE', `/api/campaigns/${id}`);
  }

  addRecipients(id: number, body: { contactIds: number[]; groupIds: number[] }): Promise<AddRecipientsResult> {
    return this.api.request<AddRecipientsResult>('POST', `/api/campaigns/${id}/recipients`, body);
  }

  removeRecipient(campaignId: number, recipientId: number): Promise<void> {
    return this.api.request<void>('DELETE', `/api/campaigns/${campaignId}/recipients/${recipientId}`);
  }

  recipients(id: number, status?: string): Promise<CampaignRecipient[]> {
    return this.api.request<CampaignRecipient[]>('GET', `/api/campaigns/${id}/recipients?${buildParams({ status }).toString()}`);
  }

  start(id: number): Promise<Campaign> {
    return this.api.request<Campaign>('POST', `/api/campaigns/${id}/start`);
  }

  complete(id: number): Promise<Campaign> {
    return this.api.request<Campaign>('POST', `/api/campaigns/${id}/complete`);
  }

  cancel(id: number): Promise<Campaign> {
    return this.api.request<Campaign>('POST', `/api/campaigns/${id}/cancel`);
  }
}

@Injectable({ providedIn: 'root' })
export class ActivitiesService {
  private readonly api = inject(AuthService);

  markOpened(id: number, notes?: string): Promise<CampaignRecipient> {
    return this.api.request<CampaignRecipient>('POST', `/api/campaign-recipients/${id}/opened`, { notes: notes ?? null });
  }

  confirmSent(id: number, notes?: string): Promise<CampaignRecipient> {
    return this.api.request<CampaignRecipient>('POST', `/api/campaign-recipients/${id}/confirm-sent`, { notes: notes ?? null });
  }

  markFailed(id: number, notes?: string): Promise<CampaignRecipient> {
    return this.api.request<CampaignRecipient>('POST', `/api/campaign-recipients/${id}/failed`, { notes: notes ?? null });
  }

  markSkipped(id: number, notes?: string): Promise<CampaignRecipient> {
    return this.api.request<CampaignRecipient>('POST', `/api/campaign-recipients/${id}/skip`, { notes: notes ?? null });
  }

  history(params: {
    campaignId?: number | null;
    search?: string;
    status?: string;
    from?: string;
    to?: string;
    page?: number;
    pageSize?: number;
  }): Promise<PagedResult<SendingActivity>> {
    return this.api.request<PagedResult<SendingActivity>>('GET', `/api/sending-activities?${buildParams(params).toString()}`);
  }

  campaignActivities(campaignId: number): Promise<SendingActivity[]> {
    return this.api.request<SendingActivity[]>('GET', `/api/campaigns/${campaignId}/activities`);
  }
}

@Injectable({ providedIn: 'root' })
export class ReportsService {
  private readonly api = inject(AuthService);

  dashboard(): Promise<Dashboard> {
    return this.api.request<Dashboard>('GET', '/api/reports/dashboard');
  }

  campaignReport(params: { from?: string; to?: string; campaignId?: number | null } = {}): Promise<CampaignReport> {
    return this.api.request<CampaignReport>('GET', `/api/reports/campaigns?${buildParams(params).toString()}`);
  }

  auditLogs(page = 1, pageSize = 25): Promise<PagedResult<AuditLog>> {
    return this.api.request<PagedResult<AuditLog>>('GET', `/api/reports/audit-logs?page=${page}&pageSize=${pageSize}`);
  }

  systemInfo(): Promise<SystemInfo> {
    return this.api.request<SystemInfo>('GET', '/api/reports/system');
  }
}
