using System.Text.Json.Serialization;
using Memorial.Api.Modules.Catalog.Domain;

namespace Memorial.Api.Modules.Publishing.Application;

public sealed record StudioWorkDto(
    Guid Id,
    Guid AuthorId,
    Guid? OwnerUserId,
    string Title,
    string Slug,
    WorkType Type,
    string Annotation,
    string? Isbn,
    int? PublicationYear,
    bool IsCompleted,
    AccessModel AccessModel,
    bool RestrictCopying,
    bool IsMemorial,
    WorkStatus Status,
    ModerationStatus ModerationStatus,
    string SubmissionStatus,
    bool IsSubmittedForReview,
    string? ModerationRejectionReason,
    DateTimeOffset? DeletedAt,
    bool HasPublicText,
    RightsStatus RightsStatus,
    DateTimeOffset? PublishedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset CreatedAt,
    string[] Tags,
    string? CoverUrl,
    string? CoverAlt,
    string? SourceUrl,
    int PartCount);

public sealed record StudioPartDto(
    Guid Id,
    Guid WorkId,
    string Title,
    string Slug,
    int Order,
    bool IsPreview,
    Guid? CurrentPublishedVersionId,
    int VersionCount,
    DateTimeOffset? DeletedAt);

public record StudioVersionSummaryDto(
    Guid Id,
    int VersionNumber,
    DateTimeOffset CreatedAt,
    string ChangeSummary,
    bool IsCurrentPublished,
    bool IsDraft);

public sealed record StudioVersionDto(
    Guid Id,
    int VersionNumber,
    DateTimeOffset CreatedAt,
    string ChangeSummary,
    bool IsCurrentPublished,
    bool IsDraft,
    Guid WorkPartId,
    Guid WorkId,
    IReadOnlyList<ContentBlock> Blocks) : StudioVersionSummaryDto(
        Id,
        VersionNumber,
        CreatedAt,
        ChangeSummary,
        IsCurrentPublished,
        IsDraft);

public sealed record StudioWorkDetailDto(StudioWorkDto Work, IReadOnlyList<StudioPartDto> Parts);
public sealed record StudioPartDetailDto(
    StudioPartDto Part,
    StudioVersionDto? Draft,
    StudioVersionDto? Published,
    IReadOnlyList<StudioVersionSummaryDto> Versions);
public sealed record SubmissionQueueItemDto(StudioWorkDto Work, string AuthorDisplayName);
public sealed record SubmissionPartDto(StudioPartDto Part, StudioVersionDto? Version);
public sealed record SubmissionDetailDto(StudioWorkDto Work, IReadOnlyList<SubmissionPartDto> Parts);

public sealed record DeletionImpactDto(
    int Chapters,
    int Versions,
    int Images,
    int Comments,
    int LibraryEntries);

public sealed record DeletionPreviewDto(
    string Mode,
    string TargetKind,
    Guid TargetId,
    string ObjectTitle,
    DeletionImpactDto Impact,
    bool RequiresExactTitle,
    bool RequiresReauthentication,
    string? ConfirmationToken,
    DateTimeOffset? ExpiresAt,
    string[] Warnings);

public sealed record HardDeleteResponse(bool Deleted, bool AlreadyDeleted);

public sealed class CreateStudioWorkRequest
{
    public string Title { get; set; } = string.Empty;
    public WorkType Type { get; set; }
    public string? Annotation { get; set; }
    public string[]? Tags { get; set; }
    public string? Isbn { get; set; }
    public int? PublicationYear { get; set; }
    public AccessModel AccessModel { get; set; } = AccessModel.Free;
    public bool RestrictCopying { get; set; }
    public bool IsMemorial { get; set; }
}

public sealed class UpdateStudioWorkRequest
{
    private string? _isbn;
    private int? _publicationYear;
    private string? _coverUrl;
    private Guid? _coverMediaId;

    public string? Title { get; set; }
    public string? Slug { get; set; }
    public WorkType? Type { get; set; }
    public string? Annotation { get; set; }
    public string[]? Tags { get; set; }
    public string? Isbn
    {
        get => _isbn;
        set { _isbn = value; IsbnSpecified = true; }
    }
    [JsonIgnore]
    public bool IsbnSpecified { get; private set; }
    public int? PublicationYear
    {
        get => _publicationYear;
        set { _publicationYear = value; PublicationYearSpecified = true; }
    }
    [JsonIgnore]
    public bool PublicationYearSpecified { get; private set; }
    public bool? IsCompleted { get; set; }
    public AccessModel? AccessModel { get; set; }
    public bool? RestrictCopying { get; set; }
    public string? CoverUrl
    {
        get => _coverUrl;
        set { _coverUrl = value; CoverUrlSpecified = true; }
    }
    [JsonIgnore]
    public bool CoverUrlSpecified { get; private set; }
    public string? CoverAlt { get; set; }
    public Guid? CoverMediaId
    {
        get => _coverMediaId;
        set { _coverMediaId = value; CoverMediaIdSpecified = true; }
    }
    [JsonIgnore]
    public bool CoverMediaIdSpecified { get; private set; }
}

public sealed class SubmitReviewRequest
{
    public bool RightsConfirmed { get; set; }
    public string? RightsNote { get; set; }
}

public sealed class CreatePartRequest
{
    public string Title { get; set; } = string.Empty;
    public bool IsPreview { get; set; }
}

public sealed class UpdatePartRequest
{
    public string? Title { get; set; }
    public string? Slug { get; set; }
    public bool? IsPreview { get; set; }
}

public sealed class MovePartRequest
{
    public string Direction { get; set; } = string.Empty;
}

public sealed class SaveDraftRequest
{
    public List<ContentBlock> Blocks { get; set; } = [];
    public string? ChangeSummary { get; set; }
}

public sealed class RestoreVersionRequest
{
    public Guid VersionId { get; set; }
}

public sealed class DeleteReasonRequest
{
    public string? Reason { get; set; }
}

public sealed class DeletionPreviewRequest
{
    public string Mode { get; set; } = string.Empty;
}

public sealed class HardDeleteRequest
{
    public string ConfirmationToken { get; set; } = string.Empty;
    public string ExactTitle { get; set; } = string.Empty;
    public string? Password { get; set; }
    public string? ReauthToken { get; set; }
}

public sealed class ModerationDecisionRequest
{
    public string? Note { get; set; }
    public string? Reason { get; set; }
}
