using Memorial.Api.Modules.Catalog.Application;
using Memorial.Api.Modules.Catalog.Domain;

namespace Memorial.Api.Modules.Reading.Application;

public sealed record ReaderWorkDto(
    Guid WorkId,
    string WorkSlug,
    string Title,
    Guid AuthorId,
    string AuthorName,
    AccessModel AccessModel,
    bool IsMemorial,
    bool IsAuthenticated,
    bool CanReadFullText,
    IReadOnlyList<ReaderPartDto> Parts,
    Guid? DefaultPartId);

public sealed record ReaderPartDto(
    Guid Id,
    string Slug,
    string Title,
    int Order,
    bool HasPublicText,
    bool Accessible);

public sealed record ReaderPartContentDto(
    Guid WorkId,
    string WorkSlug,
    string WorkTitle,
    string AuthorName,
    Guid WorkPartId,
    string PartSlug,
    string PartTitle,
    int Order,
    Guid WorkVersionId,
    AccessModel AccessModel,
    bool IsPreview,
    bool RestrictCopying,
    string? DeliveryToken,
    IReadOnlyList<PublicBlockDto> Blocks,
    bool IsPaidFullContent);
