namespace Memorial.Api.Modules.Moderation.Domain;

public sealed class ModerationAppeal
{
    public Guid Id { get; set; }
    public Guid MoratoriumId { get; set; }
    public Moratorium Moratorium { get; set; } = null!;
    public Guid AppellantUserId { get; set; }
    public string Text { get; set; } = string.Empty;
    public string Status { get; set; } = "pending";
    public DateTimeOffset CreatedAt { get; set; }
    public Guid? ReviewedByUserId { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
    public string? ReviewerNote { get; set; }
}
