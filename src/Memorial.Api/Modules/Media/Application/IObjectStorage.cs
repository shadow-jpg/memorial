namespace Memorial.Api.Modules.Media.Application;

public interface IObjectStorage
{
    Task<PresignedObjectUrl> CreateUploadUrlAsync(
        string key,
        string contentType,
        TimeSpan expires,
        CancellationToken cancellationToken = default);

    Task<PresignedObjectUrl> CreateDownloadUrlAsync(
        string key,
        TimeSpan expires,
        CancellationToken cancellationToken = default);

    Task<byte[]?> ReadBytesAsync(
        string key,
        long maxBytes,
        CancellationToken cancellationToken = default);

    Task DeleteAsync(string key, CancellationToken cancellationToken = default);

    Task<ObjectStorageMetadata?> GetMetadataAsync(string key, CancellationToken cancellationToken = default);

    Task<bool> ExistsAsync(string key, CancellationToken cancellationToken = default);

    Task UploadStreamAsync(
        string key,
        Stream content,
        string contentType,
        long? contentLength = null,
        CancellationToken cancellationToken = default);

    string GetPublicUrl(string key);
}

public sealed record PresignedObjectUrl(
    string Url,
    DateTimeOffset ExpiresAt,
    IReadOnlyDictionary<string, string> Headers);

public sealed record ObjectStorageMetadata(
    long ContentLength,
    string ContentType,
    string? ETag,
    DateTimeOffset? LastModified);
