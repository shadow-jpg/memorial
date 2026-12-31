namespace Memorial.Api.Modules.Moderation.Domain.Copyright;

public enum CaseStatus
{
    Received,
    VerificationPending,
    NeedsInformation,
    InReview,
    AwaitingParty,
    Closed
}

public enum CaseResolution
{
    None,
    Rejected,
    AccessDisabled,
    Withdrawn,
    Reinstated,
    CourtOrderedHold,
    OtherLegalAction
}

public enum CaseTargetAction
{
    None,
    TemporarilyDisabled,
    Disabled,
    Reinstated
}

public enum CounterNoticeStatus
{
    Submitted,
    NeedsInformation,
    Forwarded,
    ReinstatementScheduled,
    CourtActionReported,
    Completed,
    Rejected
}

public sealed class CopyrightCase
{
    public Guid Id { get; set; }
    public string PublicCaseNumber { get; set; } = string.Empty;
    public CaseStatus CaseStatus { get; set; }
    public CaseResolution Resolution { get; set; }
    public CaseTargetAction TargetAction { get; set; }
    public int Version { get; set; } = 1;
    public string JurisdictionProfile { get; set; } = "general";
    public Guid? ClaimantUserId { get; set; }
    public string ClaimantEmailHash { get; set; } = string.Empty;
    public string AccessTokenHash { get; set; } = string.Empty;
    public string EmailConfirmationTokenHash { get; set; } = string.Empty;
    public DateTimeOffset EmailConfirmationExpiresAt { get; set; }
    public bool EmailConfirmed { get; set; }
    public string ClaimantPublicName { get; set; } = string.Empty;
    public bool RequiresEnhancedReview { get; set; }
    public bool SpamSignal { get; set; }
    public bool AbuseFlag { get; set; }
    public string? AbuseFlagReason { get; set; }
    public Guid? LastDecisionByUserId { get; set; }
    public DateTimeOffset? AuthorNotifiedAt { get; set; }
    public string? IdempotencyKey { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class CaseParty
{
    public Guid Id { get; set; }
    public Guid CaseId { get; set; }
    public string Role { get; set; } = string.Empty;
    public string PublicName { get; set; } = string.Empty;
    public Guid? UserId { get; set; }
    public string EncryptedEmail { get; set; } = string.Empty;
    public string? EncryptedPhone { get; set; }
    public string? EncryptedAddress { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class ClaimedWork
{
    public Guid Id { get; set; }
    public Guid CaseId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Author { get; set; }
    public string FirstPublicationSource { get; set; } = string.Empty;
    public string RightsBasis { get; set; } = string.Empty;
    public string? RegistrationInfo { get; set; }
    public string? LicenseInfo { get; set; }
}

public sealed class CaseTarget
{
    public Guid Id { get; set; }
    public Guid CaseId { get; set; }
    public string TargetType { get; set; } = "work";
    public Guid TargetId { get; set; }
    public Guid WorkId { get; set; }
    public Guid? WorkPartId { get; set; }
    public string WorkSlugAtFiling { get; set; } = string.Empty;
    public Guid? WorkVersionId { get; set; }
    public string? BlockId { get; set; }
    public Guid? MediaAssetId { get; set; }
    public string NormalizedUrl { get; set; } = string.Empty;
    public string? FragmentDescription { get; set; }
    public string ContentSnapshot { get; set; } = "[]";
    public string ContentSnapshotHash { get; set; } = string.Empty;
    public string VisibilityStateAtFiling { get; set; } = "public";
    public CaseTargetAction Action { get; set; }
    public Guid? LinkedMoratoriumId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class EvidenceItem
{
    public Guid Id { get; set; }
    public Guid CaseId { get; set; }
    public string? FileName { get; set; }
    public string ContentType { get; set; } = string.Empty;
    public long? SizeBytes { get; set; }
    public string? Sha256 { get; set; }
    public string? ExternalUrl { get; set; }
    public string? StorageKey { get; set; }
    public string UploadedBySide { get; set; } = string.Empty;
    public Guid? UploadedByUserId { get; set; }
    public string ScanStatus { get; set; } = "formatChecked";
    public bool SharedWithOtherParty { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class CaseDeclaration
{
    public Guid Id { get; set; }
    public Guid CaseId { get; set; }
    public string Version { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;
    public string Signature { get; set; } = string.Empty;
    public DateTimeOffset AcceptedAt { get; set; }
}

public sealed class CounterNotice
{
    public Guid Id { get; set; }
    public Guid CaseId { get; set; }
    public Guid SubmittedByUserId { get; set; }
    public CounterNoticeStatus Status { get; set; }
    public string ObjectionText { get; set; } = string.Empty;
    public bool IsDmcaCounterNotice { get; set; }
    public bool DmcaDeclarationsConfirmed { get; set; }
    public bool PenaltyOfPerjuryConfirmed { get; set; }
    public bool JurisdictionConsentConfirmed { get; set; }
    public string? Signature { get; set; }
    public string? EncryptedContactEmail { get; set; }
    public bool ShareWithClaimant { get; set; }
    public DateTimeOffset SubmittedAt { get; set; }
    public DateTimeOffset? ForwardedAt { get; set; }
    public DateTimeOffset? EarliestReinstatementDate { get; set; }
    public DateTimeOffset? LatestReinstatementDate { get; set; }
}

public sealed class LegalHold
{
    public Guid Id { get; set; }
    public Guid CaseId { get; set; }
    public string TargetType { get; set; } = "work";
    public Guid TargetId { get; set; }
    public Guid WorkId { get; set; }
    public string Basis { get; set; } = string.Empty;
    public string Territory { get; set; } = string.Empty;
    public DateTimeOffset ReviewBy { get; set; }
    public DateTimeOffset StartsAt { get; set; }
    public Guid CreatedBy { get; set; }
    public DateTimeOffset? LiftedAt { get; set; }
    public Guid? LiftedBy { get; set; }
    public string? LiftReason { get; set; }
}

public sealed class CourtAction
{
    public Guid Id { get; set; }
    public Guid CaseId { get; set; }
    public string Reference { get; set; } = string.Empty;
    public string? Notes { get; set; }
    public DateTimeOffset ReportedAt { get; set; }
    public Guid? ReportedBy { get; set; }
    public DateTimeOffset? ResolvedAt { get; set; }
    public string? ResolvedReason { get; set; }
}

public sealed class CaseEvent
{
    public Guid Id { get; set; }
    public Guid CaseId { get; set; }
    public string EventType { get; set; } = string.Empty;
    public string PublicSummary { get; set; } = string.Empty;
    public string? InternalDetail { get; set; }
    public Guid? ActorUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class CaseMessage
{
    public Guid Id { get; set; }
    public Guid CaseId { get; set; }
    public string Side { get; set; } = string.Empty;
    public string AuthorLabel { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public Guid? AuthorUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class CaseAppeal
{
    public Guid Id { get; set; }
    public Guid CaseId { get; set; }
    public string AppealSide { get; set; } = string.Empty;
    public Guid? AppellantUserId { get; set; }
    public string Text { get; set; } = string.Empty;
    public string Status { get; set; } = "pending";
    public Guid? OriginalReviewerId { get; set; }
    public Guid? AssignedReviewerId { get; set; }
    public Guid? ReviewedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
    public string? ResolutionNote { get; set; }
}

public sealed class ConfirmedInfringementRecord
{
    public Guid Id { get; set; }
    public Guid CaseId { get; set; }
    public Guid UserId { get; set; }
    public string Reason { get; set; } = string.Empty;
    public DateTimeOffset ConfirmedAt { get; set; }
    public Guid ConfirmedBy { get; set; }
    public DateTimeOffset? ReversedAt { get; set; }
    public Guid? ReversedBy { get; set; }
}

public sealed class StaffCommandRecord
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string IdempotencyKey { get; set; } = string.Empty;
    public Guid CaseId { get; set; }
    public string CommandName { get; set; } = string.Empty;
    public string RequestHash { get; set; } = string.Empty;
    public string ResponseJson { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
}
