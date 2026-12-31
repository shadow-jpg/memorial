namespace Memorial.Api.Modules.Archive.Domain;

public sealed class MemoryBookEntry
{
    public Guid Id { get; set; }
    public Guid AuthorUserId { get; set; }
    public string AuthorDisplayName { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;
    public string Status { get; set; } = "pending";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ModeratedAt { get; set; }
    public Guid? ModeratedBy { get; set; }
    public string? ModerationReason { get; set; }
    public bool SpamSuspected { get; set; }
    public string? IdempotencyKey { get; set; }
}
