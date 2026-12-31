using System.Collections.Concurrent;
using Memorial.Api.Modules.Media.Application;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Memorial.Tests;

public sealed class MediaApiFactory : MemorialApiFactory
{
    public FakeObjectStorage Fake { get; } = new();

    protected override void ConfigureTestServices(IServiceCollection services)
    {
        services.Replace(ServiceDescriptor.Singleton<IObjectStorage>(Fake));
    }
}

public sealed class FakeObjectStorage : IObjectStorage
{
    private readonly ConcurrentDictionary<string, byte[]> _objects = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, byte> _failDeleteOnce = new(StringComparer.Ordinal);

    public IReadOnlyDictionary<string, byte[]> Objects => _objects;

    public void Put(string key, byte[] bytes) => _objects[key] = bytes;

    public void FailNextDelete(string key) => _failDeleteOnce[key] = 1;

    public Task<PresignedObjectUrl> CreateUploadUrlAsync(
        string key,
        string contentType,
        TimeSpan expires,
        CancellationToken cancellationToken = default)
    {
        var expiresAt = DateTimeOffset.UtcNow.Add(expires);
        return Task.FromResult(new PresignedObjectUrl(
            $"https://uploads.invalid/{key}", expiresAt,
            new Dictionary<string, string> { ["Content-Type"] = contentType }));
    }

    public Task<PresignedObjectUrl> CreateDownloadUrlAsync(
        string key,
        TimeSpan expires,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(new PresignedObjectUrl(
            $"https://downloads.invalid/{key}",
            DateTimeOffset.UtcNow.Add(expires),
            new Dictionary<string, string>()));
    }

    public Task<byte[]?> ReadBytesAsync(
        string key,
        long maxBytes,
        CancellationToken cancellationToken = default)
    {
        if (!_objects.TryGetValue(key, out var bytes)) return Task.FromResult<byte[]?>(null);
        if (bytes.LongLength <= maxBytes) return Task.FromResult<byte[]?>(bytes.ToArray());
        return Task.FromResult<byte[]?>(bytes.Take(checked((int)maxBytes + 1)).ToArray());
    }

    public Task DeleteAsync(string key, CancellationToken cancellationToken = default)
    {
        if (_failDeleteOnce.TryRemove(key, out _)) throw new IOException("Planned fake S3 failure.");
        _objects.TryRemove(key, out _);
        return Task.CompletedTask;
    }

    public Task<ObjectStorageMetadata?> GetMetadataAsync(string key, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(_objects.TryGetValue(key, out var bytes)
            ? new ObjectStorageMetadata(bytes.LongLength, "application/octet-stream", null, DateTimeOffset.UtcNow)
            : null);
    }

    public Task<bool> ExistsAsync(string key, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(_objects.ContainsKey(key));
    }

    public async Task UploadStreamAsync(
        string key,
        Stream content,
        string contentType,
        long? contentLength = null,
        CancellationToken cancellationToken = default)
    {
        using var output = new MemoryStream();
        await content.CopyToAsync(output, cancellationToken);
        _objects[key] = output.ToArray();
    }

    public string GetPublicUrl(string key) => $"https://cdn.invalid/{key}";
}
