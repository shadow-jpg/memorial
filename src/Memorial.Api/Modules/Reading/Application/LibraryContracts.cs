using Memorial.Api.Modules.Catalog.Application;

namespace Memorial.Api.Modules.Reading.Application;

public sealed record LibraryItemDto(
    Guid WorkId,
    string Shelf,
    bool IsFavorite,
    DateTimeOffset AddedAt,
    DateTimeOffset UpdatedAt,
    WorkSummaryDto? Work,
    double? Progress);

public sealed record AuthorSubscriptionDto(
    Guid AuthorId,
    string AuthorName,
    string AuthorSlug,
    DateTimeOffset SubscribedAt);

public sealed record LibraryHistoryItemDto(
    Guid WorkId,
    Guid? WorkPartId,
    DateTimeOffset LastReadAt,
    WorkSummaryDto? Work,
    string? PartTitle);

public sealed record NotificationDto(
    Guid Id,
    string Type,
    string Title,
    string Body,
    string Url,
    Guid? WorkId,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ReadAt,
    bool IsWorkAvailable);

public sealed record NotificationsResponse(int UnreadCount, IReadOnlyList<NotificationDto> Items);

public sealed class UpdateLibraryItemRequest
{
    public string? Shelf { get; set; }
    public bool? IsFavorite { get; set; }
}

public sealed class UpdateSubscriptionRequest
{
    public bool Subscribed { get; set; }
}

public sealed class ReadNotificationsRequest
{
    public string[]? Ids { get; set; }
    public bool All { get; set; }
}
