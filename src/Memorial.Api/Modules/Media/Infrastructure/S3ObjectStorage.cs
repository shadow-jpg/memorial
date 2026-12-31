using System.Net;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using Memorial.Api.Modules.Media.Application;
using Microsoft.Extensions.Options;

namespace Memorial.Api.Modules.Media.Infrastructure;

public sealed class S3ObjectStorage : IObjectStorage, IDisposable
{
    private static readonly TimeSpan MaximumPresignedLifetime = TimeSpan.FromDays(7);
    private readonly IOptions<S3Options> _options;
    private readonly Lazy<AmazonS3Client> _client;

    public S3ObjectStorage(IOptions<S3Options> options)
    {
        _options = options;
        _client = new Lazy<AmazonS3Client>(CreateClient);
    }

    public Task<PresignedObjectUrl> CreateUploadUrlAsync(
        string key,
        string contentType,
        TimeSpan expires,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateKey(key);
        ValidateLifetime(expires);

        if (string.IsNullOrWhiteSpace(contentType))
        {
            throw new ArgumentException("Content type is required.", nameof(contentType));
        }

        var expiresAt = DateTimeOffset.UtcNow.Add(expires);
        var request = new GetPreSignedUrlRequest
        {
            BucketName = _options.Value.Bucket,
            Key = key,
            Verb = HttpVerb.PUT,
            ContentType = contentType,
            Expires = expiresAt.UtcDateTime
        };
        var url = _client.Value.GetPreSignedURL(request);
        var headers = new Dictionary<string, string> { ["Content-Type"] = contentType };
        return Task.FromResult(new PresignedObjectUrl(url, expiresAt, headers));
    }

    public Task<PresignedObjectUrl> CreateDownloadUrlAsync(
        string key,
        TimeSpan expires,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateKey(key);
        ValidateLifetime(expires);

        var expiresAt = DateTimeOffset.UtcNow.Add(expires);
        var request = new GetPreSignedUrlRequest
        {
            BucketName = _options.Value.Bucket,
            Key = key,
            Verb = HttpVerb.GET,
            Expires = expiresAt.UtcDateTime
        };
        var url = _client.Value.GetPreSignedURL(request);
        return Task.FromResult(new PresignedObjectUrl(url, expiresAt, new Dictionary<string, string>()));
    }

    public async Task<byte[]?> ReadBytesAsync(
        string key,
        long maxBytes,
        CancellationToken cancellationToken = default)
    {
        ValidateKey(key);
        if (maxBytes <= 0 || maxBytes >= int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(maxBytes));
        }

        try
        {
            using var response = await _client.Value.GetObjectAsync(
                _options.Value.Bucket,
                key,
                cancellationToken);
            await using var source = response.ResponseStream;
            var output = new MemoryStream();
            var buffer = new byte[81920];
            while (output.Length <= maxBytes)
            {
                var remaining = maxBytes + 1 - output.Length;
                var read = await source.ReadAsync(
                    buffer.AsMemory(0, (int)Math.Min(buffer.Length, remaining)),
                    cancellationToken);
                if (read == 0)
                {
                    break;
                }

                output.Write(buffer, 0, read);
            }

            return output.ToArray();
        }
        catch (AmazonS3Exception exception) when (exception.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    public async Task DeleteAsync(string key, CancellationToken cancellationToken = default)
    {
        ValidateKey(key);
        await _client.Value.DeleteObjectAsync(_options.Value.Bucket, key, cancellationToken);
    }

    public async Task<ObjectStorageMetadata?> GetMetadataAsync(
        string key,
        CancellationToken cancellationToken = default)
    {
        ValidateKey(key);
        try
        {
            var response = await _client.Value.GetObjectMetadataAsync(
                _options.Value.Bucket,
                key,
                cancellationToken);
            return new ObjectStorageMetadata(
                response.ContentLength,
                response.ContentType,
                response.ETag,
                response.LastModified);
        }
        catch (AmazonS3Exception exception) when (exception.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    public async Task<bool> ExistsAsync(string key, CancellationToken cancellationToken = default)
    {
        return await GetMetadataAsync(key, cancellationToken) is not null;
    }

    public async Task UploadStreamAsync(
        string key,
        Stream content,
        string contentType,
        long? contentLength = null,
        CancellationToken cancellationToken = default)
    {
        ValidateKey(key);
        ArgumentNullException.ThrowIfNull(content);
        if (string.IsNullOrWhiteSpace(contentType))
        {
            throw new ArgumentException("Content type is required.", nameof(contentType));
        }

        var request = new PutObjectRequest
        {
            BucketName = _options.Value.Bucket,
            Key = key,
            InputStream = content,
            ContentType = contentType,
            AutoCloseStream = false,
            AutoResetStreamPosition = false
        };
        if (contentLength.HasValue)
        {
            request.Headers.ContentLength = contentLength.Value;
        }

        await _client.Value.PutObjectAsync(request, cancellationToken);
    }

    public string GetPublicUrl(string key)
    {
        ValidateKey(key);
        var publicBaseUrl = _options.Value.PublicBaseUrl;
        if (string.IsNullOrWhiteSpace(publicBaseUrl))
        {
            throw new InvalidOperationException("S3:PublicBaseUrl is not configured.");
        }

        var escapedKey = string.Join('/', key.Split('/').Select(Uri.EscapeDataString));
        return $"{publicBaseUrl.TrimEnd('/')}/{escapedKey}";
    }

    public void Dispose()
    {
        if (_client.IsValueCreated)
        {
            _client.Value.Dispose();
        }
    }

    private AmazonS3Client CreateClient()
    {
        var options = _options.Value;
        if (string.IsNullOrWhiteSpace(options.Endpoint) ||
            string.IsNullOrWhiteSpace(options.Bucket) ||
            string.IsNullOrWhiteSpace(options.AccessKey) ||
            string.IsNullOrWhiteSpace(options.SecretKey))
        {
            throw new InvalidOperationException(
                "S3 is not configured. Set S3:Endpoint, S3:Bucket, S3:AccessKey and S3:SecretKey.");
        }

        if (!Uri.TryCreate(options.Endpoint, UriKind.Absolute, out _))
        {
            throw new InvalidOperationException("S3:Endpoint must be an absolute URL.");
        }

        var config = new AmazonS3Config
        {
            ServiceURL = options.Endpoint,
            ForcePathStyle = true,
            UseHttp = !options.UseSsl,
            AuthenticationRegion = options.Region
        };
        return new AmazonS3Client(new BasicAWSCredentials(options.AccessKey, options.SecretKey), config);
    }

    private static void ValidateKey(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            throw new ArgumentException("Object key is required.", nameof(key));
        }
    }

    private static void ValidateLifetime(TimeSpan expires)
    {
        if (expires <= TimeSpan.Zero || expires > MaximumPresignedLifetime)
        {
            throw new ArgumentOutOfRangeException(
                nameof(expires),
                "Presigned URL lifetime must be positive and no longer than seven days.");
        }
    }
}
