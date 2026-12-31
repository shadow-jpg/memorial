using Memorial.Api.Modules.Catalog.Domain;

namespace Memorial.Api.Modules.Reading.Domain;

public sealed class UserWorkAccess
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid WorkId { get; set; }
    public Work Work { get; set; } = null!;
    public DateTimeOffset GrantedAt { get; set; }
    public string Source { get; set; } = string.Empty;
}

public sealed class DeliveryTokenRecord
{
    public Guid Id { get; set; }
    public string TokenHash { get; set; } = string.Empty;
    public Guid UserId { get; set; }
    public Guid WorkId { get; set; }
    public Work Work { get; set; } = null!;
    public Guid WorkPartId { get; set; }
    public WorkPart WorkPart { get; set; } = null!;
    public Guid WorkVersionId { get; set; }
    public WorkVersion WorkVersion { get; set; } = null!;
    public string? SessionId { get; set; }
    public DateTimeOffset IssuedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
}

public sealed class UserReadingPosition
{
    public Guid UserId { get; set; }
    public Guid WorkId { get; set; }
    public Work Work { get; set; } = null!;
    public Guid WorkPartId { get; set; }
    public WorkPart WorkPart { get; set; } = null!;
    public Guid WorkVersionId { get; set; }
    public WorkVersion WorkVersion { get; set; } = null!;
    public string BlockId { get; set; } = string.Empty;
    public int CharacterOffset { get; set; }
    public string TextPrefix { get; set; } = string.Empty;
    public string TextSuffix { get; set; } = string.Empty;
    public double BlockScrollRatio { get; set; }
    public int ViewportWidth { get; set; }
    public int ViewportHeight { get; set; }
    public string ReaderSettingsHash { get; set; } = string.Empty;
    public string DeviceId { get; set; } = string.Empty;
    public long ClientRevision { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset ServerUpdatedAt { get; set; }
    public double OverallProgress { get; set; }
    public Guid LastCommandId { get; set; }
}

public sealed class ReadingPositionDeviceState
{
    public Guid UserId { get; set; }
    public Guid WorkId { get; set; }
    public Work Work { get; set; } = null!;
    public string DeviceId { get; set; } = string.Empty;
    public Guid WorkPartId { get; set; }
    public Guid WorkVersionId { get; set; }
    public string BlockId { get; set; } = string.Empty;
    public int CharacterOffset { get; set; }
    public string TextPrefix { get; set; } = string.Empty;
    public string TextSuffix { get; set; } = string.Empty;
    public double BlockScrollRatio { get; set; }
    public int ViewportWidth { get; set; }
    public int ViewportHeight { get; set; }
    public string ReaderSettingsHash { get; set; } = string.Empty;
    public long ClientRevision { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset ServerReceivedAt { get; set; }
    public double OverallProgress { get; set; }
}

public sealed class PositionSyncCommand
{
    public Guid UserId { get; set; }
    public Guid CommandId { get; set; }
    public Guid WorkId { get; set; }
    public bool Applied { get; set; }
    public DateTimeOffset ProcessedAt { get; set; }
}

public enum LibraryShelf
{
    Reading,
    Later,
    Finished
}

public sealed class LibraryEntry
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid WorkId { get; set; }
    public Work Work { get; set; } = null!;
    public LibraryShelf Shelf { get; set; }
    public bool IsFavorite { get; set; }
    public DateTimeOffset AddedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class ReadingHistoryEntry
{
    public Guid UserId { get; set; }
    public Guid WorkId { get; set; }
    public Work Work { get; set; } = null!;
    public Guid WorkPartId { get; set; }
    public WorkPart WorkPart { get; set; } = null!;
    public DateTimeOffset LastReadAt { get; set; }
}

public sealed class AuthorSubscription
{
    public Guid UserId { get; set; }
    public Guid AuthorId { get; set; }
    public Author Author { get; set; } = null!;
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class NotificationItem
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string Type { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    public Guid? WorkId { get; set; }
    public Work? Work { get; set; }
    public string DedupKey { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ReadAt { get; set; }
}

public sealed class UserBlockVisit
{
    public Guid UserId { get; set; }
    public Guid WorkPartId { get; set; }
    public WorkPart WorkPart { get; set; } = null!;
    public string BlockId { get; set; } = string.Empty;
    public DateTimeOffset FirstVisitedAt { get; set; }
}

public sealed class UserPartProgress
{
    public Guid UserId { get; set; }
    public Guid WorkPartId { get; set; }
    public WorkPart WorkPart { get; set; } = null!;
    public int TextBlockCount { get; set; }
    public int VisitedTextBlocks { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class UserWorkCompletion
{
    public Guid UserId { get; set; }
    public Guid WorkId { get; set; }
    public Work Work { get; set; } = null!;
    public DateTimeOffset CompletedAt { get; set; }
    public string WorkType { get; set; } = string.Empty;
    public Guid AuthorId { get; set; }
}

public sealed class ActiveReadingInterval
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid IntervalId { get; set; }
    public Guid WorkId { get; set; }
    public Work Work { get; set; } = null!;
    public Guid WorkPartId { get; set; }
    public WorkPart WorkPart { get; set; } = null!;
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset EndedAt { get; set; }
    public int ActiveSeconds { get; set; }
    public bool WasVisible { get; set; }
    public bool HadInteraction { get; set; }
    public DateOnly UtcDate { get; set; }
    public DateTimeOffset ReceivedAt { get; set; }
}

public sealed class UserReadingTotal
{
    public Guid UserId { get; set; }
    public long TotalActiveSeconds { get; set; }
}
