import type { WorkSummaryDto } from '../public-api/public-api.models';

export type RecommendationReasonCode =
  | 'editorial'
  | 'sharedTag'
  | 'sameGenre'
  | 'authorFollowed'
  | 'personalizedTag'
  | 'coldStart';

export interface RecommendationItemDto {
  work: WorkSummaryDto;
  reason: string;
  reasonCode: string;
  matchedTags: string[];
}

export interface RecommendationFeedDto {
  items: RecommendationItemDto[];
  isPersonalized: boolean;
  coldStartReason: string | null;
}

export interface FeedbackResponseDto {
  workId: string;
  feedback: 'notInterested' | null;
  updatedAt: string;
}

export interface NotInterestedItemDto {
  workId: string;
  createdAt: string;
  work: WorkSummaryDto | null;
}
