export interface CopyrightDeclarationDto {
  version: string;
  text: string;
  sharingNotice: string;
}

export interface SubmitCopyrightTarget {
  url: string;
  workPartId?: string | null;
  blockId?: string | null;
  mediaAssetId?: string | null;
  fragmentDescription?: string | null;
}

export interface SubmitEvidenceReference {
  url: string;
  description?: string | null;
  sha256?: string | null;
}

export interface SubmitCopyrightCaseRequest {
  claimantPublicName: string;
  claimantEmail: string;
  claimantPhone?: string | null;
  claimantAddress?: string | null;
  claimedWorkTitle: string;
  claimedWorkAuthor?: string | null;
  firstPublicationSource: string;
  rightsBasis: string;
  registrationInfo?: string | null;
  licenseInfo?: string | null;
  targets: SubmitCopyrightTarget[];
  evidenceReferences?: SubmitEvidenceReference[] | null;
  declarationVersion: string;
  declarationSignature: string;
  goodFaithConfirmed: boolean;
  authorityConfirmed: boolean;
  sharingSummaryConfirmed: boolean;
  jurisdictionProfile?: string | null;
  website?: string | null;
}

export interface SubmitCopyrightCaseResponse {
  caseNumber: string;
  status: 'received';
  message: string;
  confirmationRequired: boolean;
}

export interface EvidenceItemDto {
  id: string;
  fileName: string | null;
  contentType: string;
  sizeBytes: number | null;
  sha256: string | null;
  externalUrl: string | null;
  uploadedBySide: string;
  createdAt: string;
  scanStatus: string;
  sharedWithOtherParty: boolean;
}

export interface CounterNoticeDto {
  id: string;
  status: string;
  submittedAt: string;
  forwardedAt: string | null;
  earliestReinstatementDate: string | null;
  latestReinstatementDate: string | null;
  text: string | null;
}

export interface LegalHoldDto {
  id: string;
  targetType: string;
  targetId: string;
  basis: string;
  territory: string;
  reviewBy: string;
  startsAt: string;
  liftedAt: string | null;
  liftReason: string | null;
}

export interface ClaimedWorkDto {
  title: string;
  author: string | null;
  firstPublicationSource: string;
  rightsBasis: string;
  registrationInfo: string | null;
  licenseInfo: string | null;
}

export interface CaseTargetDto {
  id: string;
  targetType: 'work' | 'part';
  workId: string;
  workSlugAtFiling: string;
  workVersionId: string | null;
  workPartId: string | null;
  blockId: string | null;
  mediaAssetId: string | null;
  normalizedUrl: string;
  fragmentDescription: string | null;
  contentSnapshotHash: string;
  action: string;
  capturedAt: string;
}

export interface StaffCaseTargetDto extends CaseTargetDto {
  linkedMoratoriumId: string | null;
}

export interface CaseMessageDto {
  id: string;
  side: string;
  authorLabel: string;
  body: string;
  createdAt: string;
}

export interface CaseEventDto {
  id: string;
  eventType: string;
  summary: string;
  createdAt: string;
}

export interface CasePartyViewDto {
  caseNumber: string;
  caseStatus: string;
  resolution: string;
  targetAction: string;
  version: number;
  jurisdictionProfile: string;
  claimantEmailConfirmed: boolean;
  claimantPublicName: string;
  requiresEnhancedReview: boolean;
  createdAt: string;
  updatedAt: string;
  viewerRole: 'claimant' | 'author' | 'staff';
  claimedWork: ClaimedWorkDto;
  targets: CaseTargetDto[];
  evidence: EvidenceItemDto[];
  messages: CaseMessageDto[];
  events: CaseEventDto[];
  counterNotices: CounterNoticeDto[];
  legalHolds: LegalHoldDto[];
}

export interface SubmitCounterNoticeRequest {
  objectionText: string;
  includeDmcaCounterNotice?: boolean;
  dmcaDeclarationsConfirmed?: boolean;
  penaltyOfPerjuryConfirmed?: boolean;
  jurisdictionConsentConfirmed?: boolean;
  signature?: string | null;
  contactEmail?: string | null;
  shareWithClaimant?: boolean;
}

export interface CopyrightCaseSummaryDto {
  id: string;
  caseNumber: string;
  caseStatus: string;
  resolution: string;
  targetAction: string;
  jurisdictionProfile: string;
  createdAt: string;
  updatedAt: string;
  version: number;
  claimantPublicName: string;
  claimantEmailConfirmed: boolean;
  requiresEnhancedReview: boolean;
  priorityTier: string;
  targetCount: number;
  counterNoticeCount: number;
  pendingAppealsCount: number;
  activeLegalHoldCount: number;
}

export interface CaseAppealStaffDto {
  id: string;
  caseId: string;
  caseNumber: string;
  appealSide: 'claimant' | 'author';
  text: string;
  status: 'pending' | 'accepted' | 'rejected';
  createdAt: string;
  originalReviewerId: string | null;
  reviewedByUserId: string | null;
  reviewedAt: string | null;
  resolutionNote: string | null;
}

export interface CourtActionDto {
  id: string;
  reference: string;
  notes: string | null;
  reportedAt: string;
  resolvedAt: string | null;
  resolvedReason: string | null;
}

export interface StaffCaseEventDto {
  id: string;
  eventType: string;
  publicSummary: string;
  internalDetail: string | null;
  actorUserId: string | null;
  createdAt: string;
}

export interface CopyrightCaseStaffDto {
  id: string;
  caseNumber: string;
  caseStatus: string;
  resolution: string;
  targetAction: string;
  version: number;
  jurisdictionProfile: string;
  claimantPublicName: string;
  claimantEmailConfirmed: boolean;
  requiresEnhancedReview: boolean;
  abuseFlag: boolean;
  abuseFlagReason: string | null;
  lastDecisionByUserId: string | null;
  authorNotifiedAt: string | null;
  createdAt: string;
  updatedAt: string;
  parties: Array<{ id: string; role: string; publicName: string; userId: string | null }>;
  claimedWork: ClaimedWorkDto;
  targets: StaffCaseTargetDto[];
  evidence: EvidenceItemDto[];
  declarations: Array<{
    id: string;
    version: string;
    text: string;
    signature: string;
    acceptedAt: string;
  }>;
  counterNotices: CounterNoticeDto[];
  courtActions: CourtActionDto[];
  legalHolds: LegalHoldDto[];
  appeals: CaseAppealStaffDto[];
  events: StaffCaseEventDto[];
  messages: CaseMessageDto[];
}

export interface StaffWorkflowRequest {
  expectedVersion: number;
  action: 'requestInformation' | 'beginReview' | 'reject' | 'close' | 'notifyAuthor';
  note: string;
  missingItems?: string[] | null;
}

export interface StaffRestrictionRequest {
  expectedVersion: number;
  mode: 'temporaryDisable' | 'legalHold' | 'restoreTarget' | 'clearLegalHold' | 'temporaryMoratorium';
  reasonText: string;
  reasonCode?: string | null;
  durationHours?: number | null;
  isIndefinite?: boolean | null;
  territory?: string | null;
  legalBasis?: string | null;
  reviewBy?: string | null;
  caseTargetId?: string | null;
}

export interface RepeatAssessmentDto {
  userId: string;
  confirmedActiveViolations: number;
  suggestedStep: 'none' | 'warning' | 'premoderation' | 'temporaryRestrictionReview' | 'humanTerminationReview';
  requiresHumanDecision: boolean;
  autoBanApplied: boolean;
}

export interface StaffCaseContactsDto {
  claimant: { email: string; phone: string | null; address: string | null };
  authorEmails: Array<{ userId: string; email: string | null; displayName: string }>;
}
