import { AccessModel, PublicBlockDto, WorkSummaryDto } from '../public-api/public-api.models';

export interface ReaderPartDto {
  id: string;
  slug: string;
  title: string;
  order: number;
  hasPublicText: boolean;
  accessible: boolean;
}

export interface ReaderWorkDto {
  workId: string;
  workSlug: string;
  title: string;
  authorId: string;
  authorName: string;
  accessModel: AccessModel;
  isMemorial: boolean;
  isAuthenticated: boolean;
  canReadFullText: boolean;
  parts: ReaderPartDto[];
  defaultPartId: string | null;
}

export interface ReaderPartContentDto {
  workId: string;
  workSlug: string;
  workTitle: string;
  authorName: string;
  workPartId: string;
  partSlug: string;
  partTitle: string;
  order: number;
  workVersionId: string;
  accessModel: AccessModel;
  isPreview: boolean;
  restrictCopying: boolean;
  deliveryToken: string | null;
  blocks: PublicBlockDto[];
  isPaidFullContent: boolean;
}

export interface ReadingAnchorFields {
  workVersionId: string;
  blockId: string;
  characterOffset: number;
  textPrefix: string;
  textSuffix: string;
  blockScrollRatio: number;
  viewportWidth: number;
  viewportHeight: number;
  readerSettingsHash: string;
}

export interface PositionCommandDto extends ReadingAnchorFields {
  commandId: string;
  workId: string;
  workPartId: string;
  deviceId: string;
  clientRevision: number;
  updatedAt: string;
  overallProgress: number;
}

export interface PositionDto extends ReadingAnchorFields {
  workId: string;
  workPartId: string;
  deviceId: string;
  clientRevision: number;
  updatedAt: string;
  overallProgress: number;
  serverUpdatedAt: string;
}

export interface PositionSyncResultDto {
  commandId: string;
  workId: string;
  applied: boolean;
  position: PositionDto | null;
  reason?: string | null;
}

export interface PositionSyncResponseDto {
  results: PositionSyncResultDto[];
}

export interface ActiveReadingIntervalInputDto {
  intervalId: string;
  workId: string;
  workPartId: string;
  startedAt: string;
  endedAt: string;
  activeSeconds: number;
  wasVisible: boolean;
  hadInteraction: boolean;
}

export interface ActivitySyncResponseDto {
  acceptedCount: number;
  rejectedCount: number;
  duplicateCount: number;
  acceptedSeconds: number;
  totalActiveSeconds: number;
}

export type LibraryShelf = 'reading' | 'later' | 'finished';

export interface LibraryItemDto {
  workId: string;
  shelf: LibraryShelf;
  isFavorite: boolean;
  addedAt: string;
  updatedAt: string;
  work: WorkSummaryDto | null;
  progress: number | null;
}

export interface AuthorSubscriptionDto {
  authorId: string;
  authorName: string;
  authorSlug: string;
  subscribedAt: string;
}

export interface LibraryHistoryItemDto {
  workId: string;
  workPartId: string | null;
  lastReadAt: string;
  work: WorkSummaryDto | null;
  partTitle: string | null;
}

export interface NotificationDto {
  id: string;
  type: string;
  title: string;
  body: string;
  url: string;
  workId: string | null;
  createdAt: string;
  readAt: string | null;
  isWorkAvailable: boolean;
}

export interface NotificationsResponseDto {
  unreadCount: number;
  items: NotificationDto[];
}

export interface ReadingProgressDto {
  workId: string;
  completedAt: string | null;
  completedPartsCount: number;
  totalPartsCount: number;
  overallProgress: number | null;
}

export type NewPositionCommand = Omit<
  PositionCommandDto,
  'commandId' | 'deviceId' | 'clientRevision' | 'updatedAt'
>;
