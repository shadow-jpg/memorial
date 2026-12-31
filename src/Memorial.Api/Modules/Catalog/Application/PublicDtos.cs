using Memorial.Api.Modules.Archive.Domain;
using Memorial.Api.Modules.Catalog.Domain;

namespace Memorial.Api.Modules.Catalog.Application;

public sealed record WorkSummaryDto(
    Guid Id,
    string Slug,
    string Title,
    WorkType Type,
    Guid AuthorId,
    string AuthorName,
    string AuthorSlug,
    string Annotation,
    string? Isbn,
    int? PublicationYear,
    bool IsCompleted,
    AccessModel AccessModel,
    bool IsMemorial,
    bool HasPublicText,
    RightsStatus RightsStatus,
    DateTimeOffset? PublishedAt,
    DateTimeOffset UpdatedAt,
    string[] Tags,
    string? CoverUrl,
    string? CoverAlt,
    string? SourceUrl,
    int PartCount);

public sealed record PartSummaryDto(
    Guid Id,
    string Slug,
    string Title,
    int Order,
    bool HasPublicText);

public sealed record BreadcrumbDto(string Name, string Path);

public sealed record WorkDetailDto(
    WorkSummaryDto Work,
    IReadOnlyList<PartSummaryDto> Parts,
    string CanonicalPath,
    string? MovedFromSlug,
    bool Indexable,
    string Description,
    string CanonicalUrl,
    IReadOnlyList<BreadcrumbDto> Breadcrumb,
    IReadOnlyList<WorkSummaryDto> RelatedWorks,
    bool IsIncomplete = false);

public sealed record PublicBlockDto(
    string BlockId,
    ContentBlockType Type,
    string? Text,
    int? Level,
    Guid? MediaAssetId,
    string? ImageUrl,
    string? Alt,
    string? Caption,
    string? Source,
    string? Rights,
    int? Width,
    int? Height,
    bool IsExternal);

public sealed record PartContentDto(
    Guid WorkId,
    string WorkSlug,
    string WorkTitle,
    string AuthorName,
    Guid WorkVersionId,
    Guid WorkPartId,
    string PartSlug,
    string PartTitle,
    int Order,
    IReadOnlyList<PublicBlockDto> Blocks,
    string CanonicalPath,
    string CanonicalUrl,
    string Description,
    string? PreviousPartPath,
    string? NextPartPath,
    bool Indexable);

public sealed record HomeResponse(
    IReadOnlyList<WorkSummaryDto> FeaturedWorks,
    IReadOnlyList<WorkSummaryDto> LatestWorks,
    MemorialTeaserDto MemorialTeaser);

public sealed record MemorialTeaserDto(string Title, string Description, string Href);

public sealed record PagedResult<T>(
    IReadOnlyList<T> Items,
    int Total,
    int Page,
    int PageSize);

public sealed record CatalogQuery(
    string? Q,
    WorkType? Type,
    string? Author,
    string? Tag,
    int? Year,
    string? Collection,
    bool? Completed,
    AccessModel? Access,
    int Page,
    int PageSize);

public sealed record ChronologyEventDto(
    Guid Id,
    string DateLabel,
    int? SortYear,
    string Title,
    string Description,
    string SourceUrl,
    string SourceTitle,
    VerificationStatus VerificationStatus);

public sealed record ArchiveMediaItemDto(
    Guid Id,
    ArchiveMediaKind Kind,
    string Title,
    string Url,
    string Alt,
    string Caption,
    string? SourceUrl,
    string Rights,
    string? Transcript,
    bool TranscriptVerified,
    int? DurationSeconds,
    DateTimeOffset UpdatedAt);

public sealed record ArchiveSourceDto(string Title, string Url, string Note);

public sealed record MemorialResponse(
    string PoetName,
    string BornOn,
    string BirthPlace,
    string LifeDatesNote,
    IReadOnlyList<string> Biography,
    IReadOnlyList<ChronologyEventDto> Chronology,
    IReadOnlyList<WorkSummaryDto> Bibliography,
    IReadOnlyList<ArchiveMediaItemDto> Media,
    IReadOnlyList<ArchiveSourceDto> Sources,
    string RightsNote);

public enum WorkDetailResultStatus
{
    Found,
    NotFound,
    Gone
}

public sealed record WorkDetailResult(WorkDetailResultStatus Status, WorkDetailDto? Detail);
