export type MoratoriumTargetType = 'work' | 'part';
export type MoratoriumStatus = 'active' | 'lifted' | 'expired';

export interface MoratoriumHistoryDto {
  id: string;
  eventType: string;
  actorUserId: string | null;
  occurredAt: string;
  reasonCode: string | null;
  note: string | null;
  oldEndsAt: string | null;
  newEndsAt: string | null;
  isIndefinite: boolean;
}

export interface MoratoriumDto {
  id: string;
  targetType: MoratoriumTargetType;
  targetId: string;
  workId: string;
  workVersionId: string | null;
  reasonCode: string;
  reasonText: string;
  internalNote: string | null;
  createdBy: string;
  createdAt: string;
  startsAt: string;
  endsAt: string | null;
  isIndefinite: boolean;
  liftedBy: string | null;
  liftedAt: string | null;
  liftReason: string | null;
  status: MoratoriumStatus;
  history: MoratoriumHistoryDto[];
}

export interface AuthorMoratoriumDto {
  id: string;
  targetType: MoratoriumTargetType;
  targetId: string;
  workId: string;
  workVersionId: string | null;
  reasonCode: string;
  reasonText: string;
  createdAt: string;
  startsAt: string;
  endsAt: string | null;
  isIndefinite: boolean;
  liftedAt: string | null;
  liftReason: string | null;
  status: MoratoriumStatus;
}

export interface CreateMoratoriumRequest {
  targetType: MoratoriumTargetType;
  targetId: string;
  reasonCode: string;
  reasonText: string;
  internalNote?: string | null;
  durationHours?: number | null;
  isIndefinite?: boolean | null;
  workVersionId?: string | null;
  startsAt?: string | null;
}

export interface ExtendMoratoriumRequest {
  durationHours?: number | null;
  isIndefinite?: boolean | null;
  reasonText: string;
}

export interface ModerationAppealDto {
  id: string;
  moratoriumId: string;
  appellantUserId: string;
  text: string;
  status: 'pending' | 'accepted' | 'rejected';
  createdAt: string;
  reviewedByUserId: string | null;
  reviewedAt: string | null;
  reviewerNote: string | null;
}

export interface AppealAcceptedResponse {
  appealId: string;
  status: 'pending';
  message: string;
}

export interface UserReputationDto {
  userId: string;
  confirmedViolations: number;
  overturnedDecisions: number;
  appealsDecided: number;
  note: string;
}

export interface ModerationMetricsDto {
  generatedAt: string;
  queueSize: number;
  pendingSubmissionsCount: number;
  pendingMemoryBookCount: number;
  pendingAppealsCount: number;
  medianFirstDecisionHours: number | null;
  p95FirstDecisionHours: number | null;
  appealOverturnRate: number | null;
  sampleSizeDecisions: number;
  sampleSizeAppeals: number;
  note: string;
}

export interface PublicMemoryBookEntryDto {
  id: string;
  authorDisplayName: string;
  text: string;
  createdAt: string;
}

export interface StaffMemoryBookEntryDto {
  id: string;
  authorUserId: string;
  authorDisplayName: string;
  text: string;
  status: 'pending' | 'approved' | 'rejected';
  createdAt: string;
  moderatedAt: string | null;
  moderationReason: string | null;
  spamSuspected: boolean;
}

export interface MemoryBookSubmissionResponse {
  status: 'pending';
  message: string;
}
