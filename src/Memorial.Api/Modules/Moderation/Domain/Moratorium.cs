namespace Memorial.Api.Modules.Moderation.Domain;

public sealed class Moratorium
{
    public Guid Id { get; set; }
    public string TargetType { get; set; } = string.Empty;
    public Guid TargetId { get; set; }
    public Guid WorkId { get; set; }
    public Guid? WorkVersionId { get; set; }
    public string ReasonCode { get; set; } = string.Empty;
    public string ReasonText { get; set; } = string.Empty;
    public string? InternalNote { get; set; }
    public Guid CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset StartsAt { get; set; }
    public DateTimeOffset? EndsAt { get; set; }
    public DateTimeOffset? InitialEndsAt { get; set; }
    public bool IsIndefinite { get; set; }
    public Guid? LiftedBy { get; set; }
    public DateTimeOffset? LiftedAt { get; set; }
    public string? LiftReason { get; set; }
    public DateTimeOffset? ExpiredProcessedAt { get; set; }
    public string? IdempotencyKey { get; set; }
    public List<MoratoriumHistoryEntry> History { get; set; } = [];
}

public sealed class MoratoriumHistoryEntry
{
    public Guid Id { get; set; }
    public Guid MoratoriumId { get; set; }
    public Moratorium Moratorium { get; set; } = null!;
    public string EventType { get; set; } = string.Empty;
    public Guid? ActorUserId { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
    public string? ReasonCode { get; set; }
    public string? Note { get; set; }
    public DateTimeOffset? OldEndsAt { get; set; }
    public DateTimeOffset? NewEndsAt { get; set; }
    public bool IsIndefinite { get; set; }
}
