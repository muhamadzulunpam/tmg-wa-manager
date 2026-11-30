export interface PagedResult<T> {
  items: T[];
  totalCount: number;
  page: number;
  pageSize: number;
  totalPages: number;
  hasPrevious: boolean;
  hasNext: boolean;
}

export interface UserProfile {
  id: number;
  email: string;
  displayName: string;
  role: string;
  lastLoginAt: string | null;
}

export interface AuthResponse {
  token: string;
  expiresAtUtc: string;
  user: UserProfile;
}

export interface ContactGroupOption {
  id: number;
  name: string;
}

export interface Contact {
  id: number;
  fullName: string;
  phoneNumber: string;
  email: string | null;
  company: string | null;
  category: string | null;
  notes: string | null;
  consentStatus: 'Unknown' | 'Granted' | 'Declined';
  consentSource: string;
  consentAt: string | null;
  isOptedOut: boolean;
  optedOutAt: string | null;
  optedOutSource: string | null;
  optOutReason: string | null;
  sourceChannel: string;
  isEligibleRecipient: boolean;
  groups: ContactGroupOption[];
  createdAt: string;
  updatedAt: string | null;
}

export interface ContactUpsert {
  fullName: string;
  phoneNumber: string;
  email?: string | null;
  company?: string | null;
  category?: string | null;
  notes?: string | null;
  consentStatus?: string;
  consentSource?: string;
  consentAt?: string | null;
  groupIds?: number[];
}

export interface ContactLookup {
  id: number;
  fullName: string;
  phoneNumber: string;
  company: string | null;
}

export interface ConsentHistory {
  id: number;
  contactId: number;
  fromConsentStatus: string;
  toConsentStatus: string;
  fromIsOptedOut: boolean;
  toIsOptedOut: boolean;
  source: string | null;
  reason: string | null;
  createdAt: string;
}

export interface ContactGroup {
  id: number;
  name: string;
  description: string | null;
  memberCount: number;
  createdAt: string;
  updatedAt: string | null;
}

export interface MessageTemplate {
  id: number;
  templateName: string;
  messageContent: string;
  description: string | null;
  variables: string[];
  usageCount: number;
  createdAt: string;
  updatedAt: string | null;
}

export interface TemplatePreviewItem {
  contactId: number;
  fullName: string;
  phoneNumber: string;
  renderedMessage: string;
  missingVariables: string[];
}

export interface ImportRow {
  rowNumber: number;
  name: string | null;
  phoneNumber: string | null;
  email: string | null;
  group: string | null;
}

export interface ImportRowResult {
  rowNumber: number;
  decision: 'Valid' | 'Invalid' | 'Duplicate' | 'WillImport';
  normalizedPhone: string | null;
  fullName: string | null;
  groupName: string | null;
  message: string | null;
}

export interface ImportSummary {
  totalRows: number;
  validRows: number;
  invalidRows: number;
  duplicateRows: number;
  importedRows: number;
  createdGroups: number;
  rows: ImportRowResult[];
}

export type CampaignStatus = 'Draft' | 'Ready' | 'InProgress' | 'Completed' | 'Cancelled';
export type ActivityStatus = 'Pending' | 'ChatOpened' | 'SentManually' | 'Failed' | 'Skipped';

export interface CampaignProgress {
  totalRecipients: number;
  pending: number;
  chatOpened: number;
  sentManually: number;
  failed: number;
  skipped: number;
  processed: number;
  completionPercentage: number;
}

export interface Campaign {
  id: number;
  campaignName: string;
  description: string | null;
  messageTemplateId: number;
  templateName: string;
  status: CampaignStatus;
  scheduledAt: string | null;
  startedAt: string | null;
  completedAt: string | null;
  createdAt: string;
  updatedAt: string | null;
  progress: CampaignProgress;
}

export interface CampaignRecipient {
  id: number;
  campaignId: number;
  contactId: number;
  recipientName: string;
  recipientPhone: string;
  messageSnapshot: string;
  activityStatus: ActivityStatus;
  openedAt: string | null;
  manuallyConfirmedAt: string | null;
  notes: string | null;
  company: string | null;
  contactIsOptedOut: boolean;
  canProcess: boolean;
  clickToChatUrl: string;
}

export interface CampaignDetail extends Campaign {
  templateContent: string;
  recipients: CampaignRecipient[];
}

export interface AddRecipientsResult {
  added: number;
  skippedAlreadyExist: number;
  skippedOptedOut: number;
  skippedNoConsent: number;
  skippedInvalidPhone: number;
  warnings: string[];
}

export interface SendingActivity {
  id: number;
  campaignId: number;
  campaignName: string;
  campaignRecipientId: number;
  contactId: number;
  recipientName: string;
  recipientPhone: string;
  messageSnapshot: string;
  activityStatus: ActivityStatus;
  openedAt: string | null;
  manuallyConfirmedAt: string | null;
  notes: string | null;
  performedBy: string | null;
  createdAt: string;
}

export interface DashboardSummary {
  totalContacts: number;
  activeContacts: number;
  contactsWithConsent: number;
  optedOutContacts: number;
  totalGroups: number;
  totalTemplates: number;
  totalCampaigns: number;
  completedCampaigns: number;
  inProgressCampaigns: number;
  messagesRecordedSent: number;
  pendingRecipients: number;
  failedRecipients: number;
  skippedRecipients: number;
  chatOpenedRecipients: number;
  totalRecipients: number;
  notSentRecipients: number;
  sentPercentage: number;
}

export interface Dashboard {
  summary: DashboardSummary;
  activityByCampaign: { label: string; sentManually: number; chatOpened: number; skipped: number; failed: number }[];
  statusDistribution: { status: string; count: number }[];
  monthlyTrend: { month: string; campaignsCreated: number; recipientsAdded: number; sentManually: number }[];
  recentActivities: { type: string; title: string; detail: string | null; occurredAt: string }[];
}

export interface CampaignReportRow {
  campaignId: number;
  campaignName: string;
  templateName: string;
  status: CampaignStatus;
  createdAt: string;
  startedAt: string | null;
  completedAt: string | null;
  totalRecipients: number;
  pending: number;
  chatOpened: number;
  sentManually: number;
  failed: number;
  skipped: number;
  completionPercentage: number;
}

export interface CampaignReport {
  meta: {
    generatedAtUtc: string;
    generatedBy: string;
    dateFrom: string | null;
    dateTo: string | null;
    disclaimer: string;
  };
  rows: CampaignReportRow[];
  totals: CampaignProgress;
}

export interface AuditLog {
  id: number;
  user: string;
  action: string;
  entityType: string;
  entityId: string | null;
  summary: string | null;
  createdAt: string;
}

export interface SystemInfo {
  applicationName: string;
  version: string;
  activeDeliveryChannel: string;
  cloudApiConfigured: boolean;
  channels: { key: string; label: string; isImplemented: boolean; description: string }[];
}

export interface ApiError {
  message?: string;
  detail?: string;
  fields?: Record<string, string[]>;
}
