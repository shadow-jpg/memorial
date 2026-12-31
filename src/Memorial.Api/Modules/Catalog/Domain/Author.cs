namespace Memorial.Api.Modules.Catalog.Domain;

public sealed class Author
{
    public Guid Id { get; set; }
    public string Slug { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string Biography { get; set; } = string.Empty;
    public bool IsMemorialPoet { get; set; }
    public Guid? UserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public List<Work> Works { get; set; } = [];
}
