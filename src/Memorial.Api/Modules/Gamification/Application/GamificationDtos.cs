using Memorial.Api.Modules.Catalog.Application;

namespace Memorial.Api.Modules.Gamification.Application;

public sealed record GamificationSettingsDto(bool AchievementsEnabled, bool ShowPublic);

public sealed record GamificationTotalsDto(
    double ActiveHours,
    int CompletedWorks,
    int DistinctPurchasedWorks,
    int DistinctSupportedAuthors,
    int ReadAuthors);

public sealed record AchievementDto(
    string Code,
    string Name,
    string Description,
    string Category,
    int Milestone,
    double Progress,
    string UnitLabel,
    bool Earned,
    DateTimeOffset? EarnedAt,
    int RuleVersion);

public sealed record ReadingMapItemDto(string Label, int Count);

public sealed record GamificationMeDto(
    GamificationSettingsDto Settings,
    GamificationTotalsDto Totals,
    IReadOnlyList<AchievementDto> Achievements,
    IReadOnlyList<ReadingMapItemDto> ReadingMap);

public sealed record UpdateGamificationSettingsRequest(bool? AchievementsEnabled, bool? ShowPublic);

public sealed record PublicEarnedAchievementDto(
    string Code,
    string Name,
    string Description,
    string Category,
    DateTimeOffset EarnedAt);

public sealed record PublicAchievementsDto(
    bool Visible,
    string? UserDisplayName,
    int EarnedCount,
    IReadOnlyList<PublicEarnedAchievementDto> Achievements);

public sealed record RegisterPurchaseRequest(
    string? UserId,
    string? WorkId,
    string? ExternalReference,
    string? IdempotencyKey);

public sealed record PurchaseRecordDto(
    Guid Id,
    Guid UserId,
    Guid WorkId,
    Guid AuthorId,
    DateTimeOffset PurchasedAt,
    DateTimeOffset? RefundedAt);

public sealed record RefundPurchaseRequest;

public sealed record RefundPurchaseResponse(Guid Id, bool Refunded, DateTimeOffset? RefundedAt);

public sealed record MemorialActivityItemDto(string? Kind, string? TargetId);

public sealed record MemorialActivityRequest(IReadOnlyList<MemorialActivityItemDto>? Events);

public sealed record MemorialActivityResultDto(
    int AcceptedCount,
    int DuplicateOrInvalidCount,
    int ChronologyEventsOpened,
    int ArchiveSourcesOpened);

public sealed record MemorialCollectionItemDto(Guid WorkId, WorkSummaryDto Work);

public sealed record MemorialCollectionResponse(IReadOnlyList<MemorialCollectionItemDto> Items);
