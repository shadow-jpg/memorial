namespace Memorial.Api.Modules.Catalog.Domain;

public sealed class WorkPart
{
    public Guid Id { get; set; }
    public Guid WorkId { get; set; }
    public Work Work { get; set; } = null!;
    public string Title { get; set; } = string.Empty;
    public string Slug { get; set; } = string.Empty;
    public int Order { get; set; }
    public bool IsPreview { get; set; }
    public Guid? CurrentPublishedVersionId { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public List<WorkVersion> Versions { get; set; } = [];
}
