namespace Memorial.Api.Modules.Catalog.Domain;

public sealed class WorkSlugHistory
{
    public Guid Id { get; set; }
    public Guid WorkId { get; set; }
    public Work Work { get; set; } = null!;
    public string OldSlug { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
}
