using Memorial.Api.Modules.Media.Domain;

namespace Memorial.Api.Modules.Media.Application;

public sealed record MediaAssetDto(
    Guid Id,
    Guid? OwnerUserId,
    MediaSourceType SourceType,
    string Url,
    string? ContentType,
    long? SizeBytes,
    int? Width,
    int? Height,
    string? Sha256,
    string Alt,
    string Caption,
    string Source,
    string Rights,
    MediaAssetStatus Status,
    bool IsPrivate,
    bool IsExternal,
    DateTimeOffset CreatedAt);

public sealed class CreateMediaUploadRequest
{
    public string FileName { get; set; } = string.Empty;
    public string ContentType { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
    public string Alt { get; set; } = string.Empty;
    public string? Caption { get; set; }
    public string? Source { get; set; }
    public string Rights { get; set; } = string.Empty;
    public bool? IsPrivate { get; set; }
}

public sealed class CreateExternalMediaRequest
{
    public string ExternalUrl { get; set; } = string.Empty;
    public string Alt { get; set; } = string.Empty;
    public string? Caption { get; set; }
    public string? Source { get; set; }
    public string Rights { get; set; } = string.Empty;
}

public sealed class MediaVisibilityRequest
{
    public bool IsPrivate { get; set; }
}

public sealed record MediaUploadResponse(
    MediaAssetDto Asset,
    string UploadUrl,
    DateTimeOffset ExpiresAt,
    IReadOnlyDictionary<string, string> Headers);

public static class MediaMapper
{
    public static MediaAssetDto ToDto(MediaAsset asset)
    {
        return new MediaAssetDto(
            asset.Id, asset.OwnerUserId, asset.SourceType,
            asset.SourceType == MediaSourceType.ExternalHttps
                ? asset.ExternalUrl ?? string.Empty
                : $"/api/v1/media/{asset.Id}/file",
            asset.ContentType, asset.SizeBytes, asset.Width, asset.Height, asset.Sha256,
            asset.Alt, asset.Caption, asset.Source, asset.Rights, asset.Status,
            asset.IsPrivate, asset.SourceType == MediaSourceType.ExternalHttps, asset.CreatedAt);
    }
}
