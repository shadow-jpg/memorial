using Memorial.Api.Modules.Catalog.Domain;

namespace Memorial.Api.Modules.Recommendations.Domain;

public sealed class EditorialPick
{
    public Guid Id { get; set; }
    public Guid WorkId { get; set; }
    public Work Work { get; set; } = null!;
    public string ShelfKey { get; set; } = string.Empty;
    public int Priority { get; set; }
    public string? Note { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class UserWorkFeedback
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid WorkId { get; set; }
    public Work Work { get; set; } = null!;
    public string Feedback { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
