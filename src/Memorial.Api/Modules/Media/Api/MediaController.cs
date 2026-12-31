using System.Security.Claims;
using System.Security.Cryptography;
using ImageMagick;
using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Catalog.Application;
using Memorial.Api.Modules.Catalog.Domain;
using Memorial.Api.Modules.Identity.Application;
using Memorial.Api.Modules.Media.Application;
using Memorial.Api.Modules.Media.Domain;
using Memorial.Api.Modules.Publishing.Domain;
using Memorial.Api.Shared.Api;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Memorial.Api.Modules.Media.Api;

[ApiController]
[Authorize]
[Route("api/v1/media")]
public sealed class MediaController(
    MemorialDbContext db,
    IObjectStorage storage,
    IOptions<MediaOptions> options,
    ILogger<MediaController> logger) : ControllerBase
{
    [HttpPost("uploads")]
    public async Task<IActionResult> CreateUpload(
        CreateMediaUploadRequest request,
        CancellationToken cancellationToken)
    {
        var userId = CurrentUserId();
        if (request.ContentType is not ("image/jpeg" or "image/png" or "image/webp") ||
            request.SizeBytes <= 0 || request.SizeBytes > options.Value.MaxBytes ||
            string.IsNullOrWhiteSpace(request.Alt) || string.IsNullOrWhiteSpace(request.Rights))
        {
            return ApiProblem.Create(400, "invalid_upload", "Проверьте формат, размер, alt-текст и права изображения.");
        }

        var now = DateTimeOffset.UtcNow;
        var asset = new MediaAsset
        {
            Id = Guid.NewGuid(),
            OwnerUserId = userId,
            SourceType = MediaSourceType.ManagedS3,
            ContentType = request.ContentType,
            SizeBytes = request.SizeBytes,
            Alt = request.Alt.Trim(),
            Caption = request.Caption?.Trim() ?? string.Empty,
            Source = request.Source?.Trim() ?? string.Empty,
            Rights = request.Rights.Trim(),
            Status = MediaAssetStatus.PendingUpload,
            IsPrivate = request.IsPrivate ?? true,
            CreatedAt = now,
            UpdatedAt = now
        };
        asset.StorageKey = $"media/{userId:N}/{asset.Id:N}";
        db.Add(asset);
        await db.SaveChangesAsync(cancellationToken);
        try
        {
            var upload = await storage.CreateUploadUrlAsync(
                asset.StorageKey,
                request.ContentType,
                TimeSpan.FromMinutes(10),
                cancellationToken);
            return StatusCode(201, new MediaUploadResponse(
                MediaMapper.ToDto(asset), upload.Url, upload.ExpiresAt, upload.Headers));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning("S3 upload URL is unavailable: {ExceptionType}", exception.GetType().Name);
            return ApiProblem.Create(503, "media_storage_unavailable", "Хранилище изображений временно недоступно.");
        }
    }

    [HttpPost("{assetId:guid}/complete")]
    public async Task<IActionResult> Complete(Guid assetId, CancellationToken cancellationToken)
    {
        var userId = CurrentUserId();
        var asset = await db.Set<MediaAsset>().SingleOrDefaultAsync(
            item => item.Id == assetId && item.DeletedAt == null,
            cancellationToken);
        if (asset is null) return NotFound();
        if (asset.OwnerUserId != userId) return ApiProblem.Create(403, "not_owner", "Недостаточно прав.");
        if (asset.SourceType != MediaSourceType.ManagedS3 || string.IsNullOrWhiteSpace(asset.StorageKey))
            return ApiProblem.Create(400, "invalid_image", "Этот ресурс не является загрузкой S3.");
        if (asset.Status == MediaAssetStatus.Ready) return Ok(MediaMapper.ToDto(asset));

        byte[]? bytes;
        try
        {
            bytes = await storage.ReadBytesAsync(asset.StorageKey, options.Value.MaxBytes, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning("S3 read is unavailable: {ExceptionType}", exception.GetType().Name);
            return ApiProblem.Create(503, "media_storage_unavailable", "Хранилище изображений временно недоступно.");
        }

        if (bytes is null || bytes.Length == 0)
        {
            asset.Status = MediaAssetStatus.Rejected;
            asset.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
            return ApiProblem.Create(400, "upload_not_found", "Загруженный объект не найден.");
        }

        if (bytes.Length > options.Value.MaxBytes || !HasExpectedSignature(bytes, asset.ContentType) ||
            !TryCleanImage(bytes, asset.ContentType, out var cleanBytes, out var width, out var height))
        {
            asset.Status = MediaAssetStatus.Rejected;
            asset.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
            return ApiProblem.Create(400, "invalid_image", "Файл не является допустимым JPEG, PNG или WebP изображением.");
        }

        try
        {
            await using var cleanStream = new MemoryStream(cleanBytes!, writable: false);
            await storage.UploadStreamAsync(
                asset.StorageKey,
                cleanStream,
                asset.ContentType!,
                cleanBytes!.LongLength,
                cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning("S3 clean image rewrite is unavailable: {ExceptionType}", exception.GetType().Name);
            return ApiProblem.Create(503, "media_storage_unavailable", "Хранилище изображений временно недоступно.");
        }

        asset.SizeBytes = cleanBytes!.LongLength;
        asset.Width = width;
        asset.Height = height;
        asset.Sha256 = Convert.ToHexString(SHA256.HashData(cleanBytes));
        asset.Status = MediaAssetStatus.Ready;
        asset.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return Ok(MediaMapper.ToDto(asset));
    }

    [HttpPost("external")]
    public async Task<IActionResult> CreateExternal(
        CreateExternalMediaRequest request,
        CancellationToken cancellationToken)
    {
        if (!ExternalMediaUrlValidator.TryValidate(request.ExternalUrl, out var error) ||
            string.IsNullOrWhiteSpace(request.Alt) || string.IsNullOrWhiteSpace(request.Rights))
        {
            return ApiProblem.Create(400, "invalid_external_media", error ?? "Укажите alt-текст и права.");
        }

        var uri = new Uri(request.ExternalUrl.Trim(), UriKind.Absolute);
        var now = DateTimeOffset.UtcNow;
        var asset = new MediaAsset
        {
            Id = Guid.NewGuid(),
            OwnerUserId = CurrentUserId(),
            SourceType = MediaSourceType.ExternalHttps,
            ExternalUrl = request.ExternalUrl.Trim(),
            Alt = request.Alt.Trim(),
            Caption = request.Caption?.Trim() ?? string.Empty,
            Source = string.IsNullOrWhiteSpace(request.Source) ? uri.Host : request.Source.Trim(),
            Rights = request.Rights.Trim(),
            Status = MediaAssetStatus.Ready,
            IsPrivate = false,
            CreatedAt = now,
            UpdatedAt = now
        };
        db.Add(asset);
        await db.SaveChangesAsync(cancellationToken);
        return StatusCode(201, MediaMapper.ToDto(asset));
    }

    [HttpPost("{assetId:guid}/visibility")]
    public async Task<IActionResult> SetVisibility(
        Guid assetId,
        MediaVisibilityRequest request,
        CancellationToken cancellationToken)
    {
        var asset = await db.Set<MediaAsset>().SingleOrDefaultAsync(
            item => item.Id == assetId && item.DeletedAt == null,
            cancellationToken);
        if (asset is null) return NotFound();
        if (asset.OwnerUserId != CurrentUserId() && !User.IsInRole(MemorialRoles.Admin))
            return ApiProblem.Create(403, "not_owner", "Недостаточно прав.");
        asset.IsPrivate = request.IsPrivate;
        asset.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return Ok(MediaMapper.ToDto(asset));
    }

    [HttpGet("{assetId:guid}")]
    public async Task<IActionResult> GetAsset(Guid assetId, CancellationToken cancellationToken)
    {
        var asset = await db.Set<MediaAsset>().AsNoTracking().SingleOrDefaultAsync(
            item => item.Id == assetId && item.DeletedAt == null,
            cancellationToken);
        if (asset is null) return NotFound();
        if (asset.OwnerUserId != CurrentUserId() && !User.IsInRole(MemorialRoles.Admin))
            return ApiProblem.Create(403, "not_owner", "Недостаточно прав.");
        return Ok(MediaMapper.ToDto(asset));
    }

    [AllowAnonymous]
    [HttpGet("{assetId:guid}/file")]
    public async Task<IActionResult> FileContent(Guid assetId, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var asset = await db.Set<MediaAsset>().AsNoTracking().SingleOrDefaultAsync(
            item => item.Id == assetId && item.DeletedAt == null,
            cancellationToken);
        if (asset is null || asset.Status != MediaAssetStatus.Ready) return NotFound();
        var userId = CurrentUserId();
        var isOwnerOrAdmin = asset.OwnerUserId == userId || User.IsInRole(MemorialRoles.Admin);
        if (asset.IsPrivate)
        {
            if (User.Identity?.IsAuthenticated != true) return StatusCode(401);
            if (!isOwnerOrAdmin) return StatusCode(403);
        }
        else if (!isOwnerOrAdmin && await HasOnlyHiddenReferences(asset.Id, cancellationToken))
        {
            return NotFound();
        }

        if (asset.SourceType == MediaSourceType.ExternalHttps)
            return Redirect(asset.ExternalUrl!);
        if (string.IsNullOrWhiteSpace(asset.StorageKey)) return NotFound();
        byte[]? bytes;
        try
        {
            bytes = await storage.ReadBytesAsync(asset.StorageKey, options.Value.MaxBytes, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning("S3 file read is unavailable: {ExceptionType}", exception.GetType().Name);
            return ApiProblem.Create(503, "media_storage_unavailable", "Хранилище изображений временно недоступно.");
        }

        if (bytes is null || bytes.Length > options.Value.MaxBytes) return NotFound();
        Response.Headers.CacheControl = "private, max-age=300";
        Response.Headers.XContentTypeOptions = "nosniff";
        return File(bytes, asset.ContentType ?? "application/octet-stream");
    }

    private async Task<bool> HasOnlyHiddenReferences(Guid assetId, CancellationToken cancellationToken)
    {
        var hasVersionReferences = await db.Set<WorkVersionMedia>()
            .AnyAsync(reference => reference.MediaAssetId == assetId, cancellationToken);
        var hasCoverReferences = await db.Set<Work>()
            .AnyAsync(work => work.CoverMediaId == assetId, cancellationToken);
        if (!hasVersionReferences && !hasCoverReferences) return false;

        var utcNow = DateTimeOffset.UtcNow;
        var hasPublicContentReference = await db.Set<WorkVersionMedia>()
            .Where(reference => reference.MediaAssetId == assetId)
            .AnyAsync(reference => db.Set<WorkPart>().PubliclyVisibleParts(db, utcNow).Any(part =>
                part.WorkId == reference.WorkId && part.CurrentPublishedVersionId == reference.WorkVersionId &&
                db.Set<Work>().PubliclyReadable(db, utcNow).Any(work => work.Id == reference.WorkId)),
                cancellationToken);
        if (hasPublicContentReference) return false;

        var hasPublicCoverReference = await db.Set<Work>()
            .Where(work => work.CoverMediaId == assetId)
            .PubliclyVisible(db, utcNow)
            .AnyAsync(cancellationToken);
        return !hasPublicCoverReference;
    }

    private bool TryCleanImage(
        byte[] bytes,
        string? contentType,
        out byte[]? cleanBytes,
        out int width,
        out int height)
    {
        cleanBytes = null;
        width = 0;
        height = 0;
        try
        {
            var info = new MagickImageInfo(bytes);
            if (info.Width <= 0 || info.Height <= 0 ||
                info.Width > options.Value.MaxDimension || info.Height > options.Value.MaxDimension ||
                (long)info.Width * info.Height > (long)options.Value.MaxMegapixels * 1_000_000)
                return false;
            using var image = new MagickImage(bytes);
            image.RemoveProfile("exif");
            image.RemoveProfile("xmp");
            image.RemoveProfile("iptc");
            image.RemoveProfile("8bim");
            image.Format = contentType switch
            {
                "image/jpeg" => MagickFormat.Jpeg,
                "image/png" => MagickFormat.Png,
                "image/webp" => MagickFormat.WebP,
                _ => MagickFormat.Unknown
            };
            if (image.Format == MagickFormat.Unknown) return false;
            using var output = new MemoryStream();
            image.Write(output);
            cleanBytes = output.ToArray();
            width = checked((int)image.Width);
            height = checked((int)image.Height);
            return cleanBytes.LongLength <= options.Value.MaxBytes;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogDebug("Image validation failed: {ExceptionType}", exception.GetType().Name);
            return false;
        }
    }

    private static bool HasExpectedSignature(byte[] bytes, string? contentType)
    {
        return contentType switch
        {
            "image/jpeg" => bytes.Length >= 3 && bytes[0] == 0xff && bytes[1] == 0xd8 && bytes[2] == 0xff,
            "image/png" => bytes.Length >= 8 && bytes[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a }),
            "image/webp" => bytes.Length >= 12 && bytes[0] == (byte)'R' && bytes[1] == (byte)'I' &&
                            bytes[2] == (byte)'F' && bytes[3] == (byte)'F' && bytes[8] == (byte)'W' &&
                            bytes[9] == (byte)'E' && bytes[10] == (byte)'B' && bytes[11] == (byte)'P',
            _ => false
        };
    }

    private Guid CurrentUserId()
    {
        return Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)
            ? userId
            : Guid.Empty;
    }
}
