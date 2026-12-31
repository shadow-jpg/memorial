using System.Text.Json;
using System.Text.Json.Serialization;
using Memorial.Api.Modules.Moderation.Domain.Copyright;

namespace Memorial.Api.Modules.Moderation.Application.Copyright;

public static class CopyrightJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };
}

public sealed record EvidenceItemDto(
    Guid Id,
    string? FileName,
    string ContentType,
    long? SizeBytes,
    string? Sha256,
    string? ExternalUrl,
    string UploadedBySide,
    DateTimeOffset CreatedAt,
    string ScanStatus,
    bool SharedWithOtherParty);

public sealed record CounterNoticeDto(
    Guid Id,
    CounterNoticeStatus Status,
    DateTimeOffset SubmittedAt,
    DateTimeOffset? ForwardedAt,
    DateTimeOffset? EarliestReinstatementDate,
    DateTimeOffset? LatestReinstatementDate,
    string? Text);

public sealed record LegalHoldDto(
    Guid Id,
    string TargetType,
    Guid TargetId,
    string Basis,
    string Territory,
    DateTimeOffset ReviewBy,
    DateTimeOffset StartsAt,
    DateTimeOffset? LiftedAt,
    string? LiftReason);

public sealed record CaseTargetPartyDto(
    Guid Id,
    string TargetType,
    Guid WorkId,
    string WorkSlugAtFiling,
    Guid? WorkVersionId,
    Guid? WorkPartId,
    string? BlockId,
    Guid? MediaAssetId,
    string NormalizedUrl,
    string? FragmentDescription,
    string ContentSnapshotHash,
    CaseTargetAction Action,
    DateTimeOffset CapturedAt);

public sealed record CaseTargetStaffDto(
    Guid Id,
    string TargetType,
    Guid WorkId,
    string WorkSlugAtFiling,
    Guid? WorkVersionId,
    Guid? WorkPartId,
    string? BlockId,
    Guid? MediaAssetId,
    string NormalizedUrl,
    string? FragmentDescription,
    string ContentSnapshotHash,
    CaseTargetAction Action,
    Guid? LinkedMoratoriumId,
    DateTimeOffset CapturedAt);

public sealed record ClaimedWorkDto(
    string Title,
    string? Author,
    string FirstPublicationSource,
    string RightsBasis,
    string? RegistrationInfo,
    string? LicenseInfo);

public sealed record CaseMessageItemDto(
    Guid Id,
    string Side,
    string AuthorLabel,
    string Body,
    DateTimeOffset CreatedAt);

public sealed record CasePartyEventDto(Guid Id, string EventType, string Summary, DateTimeOffset CreatedAt);

public sealed record CaseStaffEventDto(
    Guid Id,
    string EventType,
    string PublicSummary,
    string? InternalDetail,
    Guid? ActorUserId,
    DateTimeOffset CreatedAt);

public sealed record CasePartyViewDto(
    string CaseNumber,
    CaseStatus CaseStatus,
    CaseResolution Resolution,
    CaseTargetAction TargetAction,
    int Version,
    string JurisdictionProfile,
    bool ClaimantEmailConfirmed,
    string ClaimantPublicName,
    bool RequiresEnhancedReview,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string ViewerRole,
    ClaimedWorkDto ClaimedWork,
    List<CaseTargetPartyDto> Targets,
    List<EvidenceItemDto> Evidence,
    List<CaseMessageItemDto> Messages,
    List<CasePartyEventDto> Events,
    List<CounterNoticeDto> CounterNotices,
    List<LegalHoldDto> LegalHolds);

public sealed record CasePartyStaffDto(Guid Id, string Role, string PublicName, Guid? UserId);
public sealed record CaseDeclarationDto(Guid Id, string Version, string Text, string Signature, DateTimeOffset AcceptedAt);
public sealed record CourtActionDto(Guid Id, string Reference, string? Notes, DateTimeOffset ReportedAt, DateTimeOffset? ResolvedAt, string? ResolvedReason);

public sealed record CaseAppealStaffDto(
    Guid Id,
    Guid CaseId,
    string CaseNumber,
    string AppealSide,
    string Text,
    string Status,
    DateTimeOffset CreatedAt,
    Guid? OriginalReviewerId,
    Guid? ReviewedByUserId,
    DateTimeOffset? ReviewedAt,
    string? ResolutionNote);

public sealed record CopyrightCaseStaffDto(
    Guid Id,
    string CaseNumber,
    CaseStatus CaseStatus,
    CaseResolution Resolution,
    CaseTargetAction TargetAction,
    int Version,
    string JurisdictionProfile,
    string ClaimantPublicName,
    bool ClaimantEmailConfirmed,
    bool RequiresEnhancedReview,
    bool AbuseFlag,
    string? AbuseFlagReason,
    Guid? LastDecisionByUserId,
    DateTimeOffset? AuthorNotifiedAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    List<CasePartyStaffDto> Parties,
    ClaimedWorkDto ClaimedWork,
    List<CaseTargetStaffDto> Targets,
    List<EvidenceItemDto> Evidence,
    List<CaseDeclarationDto> Declarations,
    List<CounterNoticeDto> CounterNotices,
    List<CourtActionDto> CourtActions,
    List<LegalHoldDto> LegalHolds,
    List<CaseAppealStaffDto> Appeals,
    List<CaseStaffEventDto> Events,
    List<CaseMessageItemDto> Messages);

public sealed record CopyrightCaseSummaryDto(
    Guid Id,
    string CaseNumber,
    CaseStatus CaseStatus,
    CaseResolution Resolution,
    CaseTargetAction TargetAction,
    string JurisdictionProfile,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    int Version,
    string ClaimantPublicName,
    bool ClaimantEmailConfirmed,
    bool RequiresEnhancedReview,
    string PriorityTier,
    int TargetCount,
    int CounterNoticeCount,
    int PendingAppealsCount,
    int ActiveLegalHoldCount);

public sealed record CopyrightCaseListDto(List<CopyrightCaseSummaryDto> Items, int Total, int Page, int PageSize);
public sealed record CopyrightCaseAcceptedDto(string CaseNumber, string Status, string Message, bool ConfirmationRequired);
public sealed record CopyrightDeclarationDto(string Version, string Text, string SharingNotice);
public sealed record ConfirmEmailRequest(string? Token);
public sealed record ConfirmEmailResponse(string CaseNumber, bool EmailConfirmed);
public sealed record MessageRequest(string? Body);
public sealed record AppealRequest(string? Text);
public sealed record AppealResponse(Guid AppealId, string Status, string Message);
public sealed record CounterNoticeResponse(Guid Id, CounterNoticeStatus Status, DateTimeOffset SubmittedAt, DateTimeOffset? ForwardedAt, DateTimeOffset? EarliestReinstatementDate, DateTimeOffset? LatestReinstatementDate, string? Text);

public sealed class CreateCopyrightCaseRequest
{
    public string? ClaimantPublicName { get; set; }
    public string? ClaimantEmail { get; set; }
    public string? ClaimantPhone { get; set; }
    public string? ClaimantAddress { get; set; }
    public string? ClaimedWorkTitle { get; set; }
    public string? ClaimedWorkAuthor { get; set; }
    public string? FirstPublicationSource { get; set; }
    public string? RightsBasis { get; set; }
    public string? RegistrationInfo { get; set; }
    public string? LicenseInfo { get; set; }
    public List<CreateCaseTargetRequest> Targets { get; set; } = [];
    public List<EvidenceReferenceRequest>? EvidenceReferences { get; set; }
    public string? DeclarationVersion { get; set; }
    public string? DeclarationSignature { get; set; }
    public bool GoodFaithConfirmed { get; set; }
    public bool AuthorityConfirmed { get; set; }
    public bool SharingSummaryConfirmed { get; set; }
    public string? JurisdictionProfile { get; set; }
    public string? Website { get; set; }
}

public sealed class CreateCaseTargetRequest
{
    public string? Url { get; set; }
    public Guid? WorkPartId { get; set; }
    public string? BlockId { get; set; }
    public Guid? MediaAssetId { get; set; }
    public string? FragmentDescription { get; set; }
}

public sealed class EvidenceReferenceRequest
{
    public string? Url { get; set; }
    public string? Description { get; set; }
    public string? Sha256 { get; set; }
}

public sealed class CreateCounterNoticeRequest
{
    public string? ObjectionText { get; set; }
    public bool IncludeDmcaCounterNotice { get; set; }
    public bool DmcaDeclarationsConfirmed { get; set; }
    public bool PenaltyOfPerjuryConfirmed { get; set; }
    public bool JurisdictionConsentConfirmed { get; set; }
    public string? Signature { get; set; }
    public string? ContactEmail { get; set; }
    public bool ShareWithClaimant { get; set; }
}

public abstract class VersionedCommandRequest
{
    public int ExpectedVersion { get; set; }
}

public sealed class WorkflowCommandRequest : VersionedCommandRequest
{
    public string? Action { get; set; }
    public string? Note { get; set; }
    public List<string>? MissingItems { get; set; }
}

public sealed class RestrictionCommandRequest : VersionedCommandRequest
{
    public string? Mode { get; set; }
    public string? ReasonText { get; set; }
    public string? ReasonCode { get; set; }
    public double? DurationHours { get; set; }
    public bool? IsIndefinite { get; set; }
    public string? Territory { get; set; }
    public string? LegalBasis { get; set; }
    public string? ReviewBy { get; set; }
    public string? CaseTargetId { get; set; }
}

public sealed class CounterNoticeReviewCommandRequest : VersionedCommandRequest
{
    public string? CounterNoticeId { get; set; }
    public string? Action { get; set; }
    public string? Note { get; set; }
}

public sealed class CourtActionCommandRequest : VersionedCommandRequest
{
    public string? Reference { get; set; }
    public string? Notes { get; set; }
}

public sealed class ClearCourtActionCommandRequest : VersionedCommandRequest
{
    public string? Reason { get; set; }
}

public sealed class ConfirmInfringementCommandRequest : VersionedCommandRequest
{
    public string? Reason { get; set; }
    public string? UserId { get; set; }
}

public sealed class ClaimantAbuseFlagCommandRequest : VersionedCommandRequest
{
    public bool Flag { get; set; }
    public string? Reason { get; set; }
}

public sealed class ResolveAppealCommandRequest : VersionedCommandRequest
{
    public string? Decision { get; set; }
    public string? Note { get; set; }
}

public sealed record RepeatAssessmentDto(
    Guid UserId,
    int ConfirmedActiveViolations,
    string SuggestedStep,
    bool RequiresHumanDecision,
    bool AutoBanApplied);
