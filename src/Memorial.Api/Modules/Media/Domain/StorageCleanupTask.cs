namespace Memorial.Api.Modules.Media.Domain;

public sealed class StorageCleanupTask
{
    public Guid Id { get; set; }
    public Guid? MediaAssetId { get; set; }
    public string StorageKey { get; set; } = string.Empty;
    public string Status { get; set; } = "pending";
    public int AttemptCount { get; set; }
    public DateTimeOffset NextAttemptAt { get; set; }
    public string? LastError { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
}
