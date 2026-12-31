namespace Memorial.Api.Modules.Media.Domain;

public enum MediaSourceType
{
    ManagedS3,
    ExternalHttps
}

public enum MediaAssetStatus
{
    PendingUpload,
    Ready,
    Rejected,
    Deleted
}

public sealed class MediaAsset
{
    public Guid Id { get; set; }
    public Guid? OwnerUserId { get; set; }
    public MediaSourceType SourceType { get; set; }
    public string? StorageKey { get; set; }
    public string? ExternalUrl { get; set; }
    public string? ContentType { get; set; }
    public long? SizeBytes { get; set; }
    public int? Width { get; set; }
    public int? Height { get; set; }
    public string? Sha256 { get; set; }
    public string Alt { get; set; } = string.Empty;
    public string Caption { get; set; } = string.Empty;
    public string Source { get; set; } = string.Empty;
    public string Rights { get; set; } = string.Empty;
    public MediaAssetStatus Status { get; set; }
    public bool IsPrivate { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
}
