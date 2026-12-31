namespace Memorial.Api.Modules.Catalog.Domain;

public sealed class RemovedContentTombstone
{
    public Guid Id { get; set; }
    public string OriginalSlug { get; set; } = string.Empty;
    public string Kind { get; set; } = string.Empty;
    public DateTimeOffset RemovedAt { get; set; }
    public string ActorRole { get; set; } = string.Empty;
}
