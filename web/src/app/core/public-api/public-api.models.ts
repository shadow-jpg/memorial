export type WorkType = 'poem' | 'longPoem' | 'prose' | 'collection' | 'book';
export type AccessModel = 'free' | 'paid' | 'metadataOnly';
export type RightsStatus = 'pending' | 'confirmed';
export type BlockType = 'text' | 'heading' | 'quote' | 'image' | 'footnote' | 'pageBreak';
export type ArchiveMediaKind = 'manuscript' | 'photograph' | 'illustration' | 'audio';
export type VerificationStatus = 'verifiedBySource' | 'needsConfirmation';

export interface WorkSummaryDto {
  id: string;
  slug: string;
  title: string;
  type: WorkType;
  authorId: string;
  authorName: string;
  authorSlug: string;
  annotation: string;
  isbn: string | null;
  publicationYear: number | null;
  isCompleted: boolean;
  accessModel: AccessModel;
  isMemorial: boolean;
  hasPublicText: boolean;
  rightsStatus: RightsStatus;
  publishedAt: string | null;
  updatedAt: string;
  tags: string[];
  coverUrl: string | null;
  coverAlt: string | null;
  sourceUrl: string | null;
  partCount: number;
}

export interface WorkPartSummaryDto {
  id: string;
  slug: string;
  title: string;
  order: number;
  hasPublicText: boolean;
}

export interface BreadcrumbDto {
  name: string;
  path: string;
}

export interface WorkDetailDto {
  work: WorkSummaryDto;
  parts: WorkPartSummaryDto[];
  canonicalPath: string;
  movedFromSlug: string | null;
  indexable: boolean;
  description: string;
  canonicalUrl: string;
  breadcrumb: BreadcrumbDto[];
  relatedWorks: WorkSummaryDto[];
}

export interface PublicBlockDto {
  blockId: string;
  type: BlockType;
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
  isExternal?: boolean;
}

export interface PartContentDto {
  workId: string;
  workSlug: string;
  workTitle: string;
  authorName: string;
  workVersionId: string;
  workPartId: string;
  partSlug: string;
  partTitle: string;
  order: number;
  blocks: PublicBlockDto[];
  canonicalPath: string;
  canonicalUrl: string;
  description: string;
  previousPartPath: string | null;
  nextPartPath: string | null;
  indexable: boolean;
}

export interface ArchiveMediaItemDto {
  id: string;
  kind: ArchiveMediaKind;
  title: string;
  url: string;
  alt: string;
  caption: string;
  sourceUrl: string | null;
  rights: string;
  transcript: string | null;
  transcriptVerified: boolean;
  durationSeconds: number | null;
  updatedAt: string;
}

export interface ChronologyEventDto {
  id: string;
  dateLabel: string;
  sortYear: number;
  title: string;
  description: string;
  sourceUrl: string | null;
  sourceTitle: string | null;
  verificationStatus: VerificationStatus;
}

export interface SourceDto {
  title: string;
  url: string;
  note: string;
}

export interface MemorialResponse {
  poetName: string;
  bornOn: string;
  birthPlace: string;
  lifeDatesNote: string;
  biography: string[];
  chronology: ChronologyEventDto[];
  bibliography: WorkSummaryDto[];
  media: ArchiveMediaItemDto[];
  sources: SourceDto[];
  rightsNote: string;
}

export interface MemorialTeaserDto {
  title: string;
  description: string;
  href: string;
}

export interface HomeResponse {
  featuredWorks: WorkSummaryDto[];
  latestWorks: WorkSummaryDto[];
  memorialTeaser: MemorialTeaserDto;
}

export interface CatalogQuery {
  q?: string;
  type?: WorkType;
  author?: string;
  tag?: string;
  year?: number;
  collection?: string;
  completed?: boolean;
  access?: AccessModel;
  page?: number;
  pageSize?: number;
}

export interface PagedResult<T> {
  items: T[];
  total: number;
  page: number;
  pageSize: number;
}
