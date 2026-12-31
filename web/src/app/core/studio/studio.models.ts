export type WorkTypeStr = 'poem' | 'longPoem' | 'prose' | 'collection' | 'book';
export type AccessModelStr = 'free' | 'paid' | 'metadataOnly';
export type BlockTypeStr = 'text' | 'heading' | 'quote' | 'image' | 'footnote' | 'pageBreak';

export interface StudioBlockDto {
  blockId: string;
  type: BlockTypeStr;
  text: string | null;
  level: number | null;
  mediaAssetId: string | null;
  imageUrl: string | null;
  alt: string | null;
  caption: string | null;
  source: string | null;
  rights: string | null;
  width: number | null;
  height: number | null;
  isExternal: boolean;
}

export interface StudioWorkDto {
  id: string;
  authorId: string;
  ownerUserId: string | null;
  title: string;
  slug: string;
  type: WorkTypeStr;
  annotation: string;
  isbn: string | null;
  publicationYear: number | null;
  isCompleted: boolean;
  accessModel: AccessModelStr;
  restrictCopying: boolean;
  isMemorial: boolean;
  status: 'draft' | 'published' | 'archived';
  moderationStatus: 'pending' | 'approved' | 'rejected';
  submissionStatus: 'none' | 'pendingReview' | 'approved' | 'rejected';
  isSubmittedForReview: boolean;
  moderationRejectionReason: string | null;
  deletedAt: string | null;
  hasPublicText: boolean;
  rightsStatus: 'pending' | 'confirmed';
  publishedAt: string | null;
  updatedAt: string;
  createdAt: string;
  tags: string[];
  coverUrl: string | null;
  coverAlt: string | null;
  sourceUrl: string | null;
  partCount: number;
}

export interface StudioPartDto {
  id: string;
  workId: string;
  title: string;
  slug: string;
  order: number;
  isPreview: boolean;
  currentPublishedVersionId: string | null;
  versionCount: number;
  deletedAt: string | null;
}

export interface StudioVersionSummaryDto {
  id: string;
  versionNumber: number;
  createdAt: string;
  changeSummary: string;
  isCurrentPublished: boolean;
  isDraft: boolean;
}

export interface StudioVersionDto extends StudioVersionSummaryDto {
  workPartId: string;
  workId: string;
  blocks: StudioBlockDto[];
}

export interface DeletionImpactDto {
  chapters: number;
  versions: number;
  images: number;
  comments: number;
  libraryEntries: number;
}

export interface DeletionPreviewDto {
  mode: 'soft' | 'hard';
  targetKind: 'work' | 'part';
  targetId: string;
  objectTitle: string;
  impact: DeletionImpactDto;
  requiresExactTitle: boolean;
  requiresReauthentication: boolean;
  confirmationToken: string | null;
  expiresAt: string | null;
  warnings: string[];
}

export interface StudioWorkDetailResponse {
  work: StudioWorkDto;
  parts: StudioPartDto[];
}

export interface StudioPartDetailResponse {
  part: StudioPartDto;
  draft: StudioVersionDto | null;
  published: StudioVersionDto | null;
  versions: StudioVersionSummaryDto[];
}

export interface CreateStudioWorkRequest {
  title: string;
  type: WorkTypeStr;
  annotation?: string;
  tags?: string[];
  isbn?: string | null;
  publicationYear?: number | null;
  accessModel?: AccessModelStr;
  restrictCopying?: boolean;
  isMemorial?: boolean;
}

export interface UpdateStudioWorkRequest {
  title?: string;
  slug?: string | null;
  type?: WorkTypeStr;
  annotation?: string;
  tags?: string[];
  isbn?: string | null;
  publicationYear?: number | null;
  isCompleted?: boolean;
  accessModel?: AccessModelStr;
  restrictCopying?: boolean;
  coverUrl?: string | null;
  coverAlt?: string | null;
  coverMediaId?: string | null;
}

export interface SubmitReviewRequest {
  rightsConfirmed: boolean;
  rightsNote?: string;
}

export interface MediaAssetDto {
  id: string;
  ownerUserId: string | null;
  sourceType: 'managedS3' | 'externalHttps';
  url: string;
  contentType: string | null;
  sizeBytes: number | null;
  width: number | null;
  height: number | null;
  sha256: string | null;
  alt: string;
  caption: string;
  source: string;
  rights: string;
  status: 'pendingUpload' | 'ready' | 'rejected' | 'deleted';
  isPrivate: boolean;
  isExternal: boolean;
  createdAt: string;
}

export interface MediaUploadTicket {
  asset: MediaAssetDto;
  uploadUrl: string;
  expiresAt: string;
  headers: Record<string, string>;
}

export interface RequestMediaUpload {
  fileName: string;
  contentType: string;
  sizeBytes: number;
  alt: string;
  caption?: string;
  source?: string;
  rights: string;
  isPrivate?: boolean;
}

export interface ExternalMediaRequest {
  externalUrl: string;
  alt: string;
  caption?: string;
  source?: string;
  rights: string;
}

export interface DeletionResult {
  deleted: boolean;
  alreadyDeleted: boolean;
}

export interface SubmissionQueueItemDto {
  work: StudioWorkDto;
  authorDisplayName: string;
}

export interface ModerationSubmissionPartDto {
  part: StudioPartDto;
  version: StudioVersionDto | null;
}

export interface ModerationSubmissionDetailResponse {
  work: StudioWorkDto;
  parts: ModerationSubmissionPartDto[];
}
