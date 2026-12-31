using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Catalog.Application;
using Memorial.Api.Modules.Catalog.Domain;
using Memorial.Api.Modules.Identity.Application;
using Memorial.Api.Modules.Reading.Application;
using Memorial.Api.Modules.Reading.Domain;
using Memorial.Api.Shared.Api;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Memorial.Api.Modules.Reading.Api;

[ApiController]
[AllowAnonymous]
[Route("api/v1/reader")]
public sealed class ReaderController(MemorialDbContext db, IWorkAccessService workAccess) : ControllerBase
{
    [HttpGet("works/{workId:guid}")]
    public async Task<ActionResult<ReaderWorkDto>> GetWork(Guid workId, CancellationToken cancellationToken)
    {
        PrivateNoStore();
        var now = DateTimeOffset.UtcNow;
        var work = await db.Set<Work>().AsNoTracking().Include(item => item.Author)
            .PubliclyVisible(db, now).SingleOrDefaultAsync(item => item.Id == workId, cancellationToken);
        if (work is null) return NotFound();

        var userId = CurrentUserId();
        var hasFullAccess = await HasFullAccessAsync(work, userId, cancellationToken);
        var hasPublicText = PublicVisibility.HasPublicReadableText(work, now);
        if (work.AccessModel == AccessModel.MetadataOnly)
        {
            return Ok(new ReaderWorkDto(
                work.Id, work.Slug, work.Title, work.AuthorId, work.Author.DisplayName, work.AccessModel,
                work.IsMemorial, userId is not null, false, [], null));
        }

        var parts = await db.Set<WorkPart>().AsNoTracking().Where(part => part.WorkId == workId)
            .PubliclyVisibleParts(db, now).OrderBy(part => part.Order).ThenBy(part => part.Id)
            .ToListAsync(cancellationToken);
        var readerParts = parts.Select(part => new ReaderPartDto(
            part.Id, part.Slug, part.Title, part.Order, hasPublicText,
            hasPublicText || part.IsPreview || hasFullAccess)).ToArray();
        var defaultPart = readerParts.FirstOrDefault(part => part.Accessible &&
            !parts.Single(item => item.Id == part.Id).IsPreview) ?? readerParts.FirstOrDefault(part => part.Accessible);
        var canReadFullText = work.AccessModel != AccessModel.MetadataOnly && (hasPublicText || hasFullAccess);
        return Ok(new ReaderWorkDto(
            work.Id, work.Slug, work.Title, work.AuthorId, work.Author.DisplayName, work.AccessModel,
            work.IsMemorial, userId is not null, canReadFullText, readerParts, defaultPart?.Id));
    }

    [HttpGet("works/{workId:guid}/parts/{partId:guid}/content")]
    public async Task<IActionResult> GetPartContent(
        Guid workId,
        Guid partId,
        CancellationToken cancellationToken)
    {
        PrivateNoStore();
        var now = DateTimeOffset.UtcNow;
        var work = await db.Set<Work>().AsNoTracking().Include(item => item.Author)
            .PubliclyVisible(db, now).SingleOrDefaultAsync(item => item.Id == workId, cancellationToken);
        if (work is null) return NotFound();
        var part = await db.Set<WorkPart>().AsNoTracking().Where(item => item.WorkId == workId && item.Id == partId)
            .PubliclyVisibleParts(db, now).SingleOrDefaultAsync(cancellationToken);
        if (part is null) return NotFound();
        var version = await db.Set<WorkVersion>().AsNoTracking().SingleOrDefaultAsync(item =>
            item.Id == part.CurrentPublishedVersionId && item.WorkPartId == part.Id && item.WorkId == workId &&
            !item.IsDraft, cancellationToken);
        if (version is null) return NotFound();

        var userId = CurrentUserId();
        var hasFullAccess = await HasFullAccessAsync(work, userId, cancellationToken);
        var canRead = PublicVisibility.HasPublicReadableText(work, now) || part.IsPreview || hasFullAccess;
        if (!canRead)
        {
            return ApiProblem.Create(
                StatusCodes.Status403Forbidden,
                "paid_access_required",
                "Нужен доступ к полному тексту",
                "Для полного чтения этой книги нужен доступ.");
        }

        var isPaidFullContent = work.AccessModel == AccessModel.Paid && !part.IsPreview && !work.IsMemorial;
        string? deliveryToken = null;
        if (isPaidFullContent)
        {
            if (userId is null)
                return ApiProblem.Create(403, "paid_access_required", "Нужен доступ к полному тексту");
            deliveryToken = Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
            db.Add(new DeliveryTokenRecord
            {
                Id = Guid.NewGuid(),
                TokenHash = Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(deliveryToken))),
                UserId = userId.Value,
                WorkId = work.Id,
                WorkPartId = part.Id,
                WorkVersionId = version.Id,
                SessionId = Truncate(User.FindFirst("session_id")?.Value, 128),
                IssuedAt = now,
                ExpiresAt = now.AddDays(30)
            });
            await db.SaveChangesAsync(cancellationToken);
        }

        return Ok(new ReaderPartContentDto(
            work.Id, work.Slug, work.Title, work.Author.DisplayName,
            part.Id, part.Slug, part.Title, part.Order, version.Id, work.AccessModel, part.IsPreview,
            isPaidFullContent && work.RestrictCopying, deliveryToken,
            version.Blocks.Select(PublicCatalogService.MapBlock).ToArray(), isPaidFullContent));
    }

    private async Task<bool> HasFullAccessAsync(Work work, Guid? userId, CancellationToken cancellationToken)
    {
        if (userId is null) return false;
        if (work.OwnerUserId == userId || User.IsInRole(MemorialRoles.Admin)) return true;
        return work.AccessModel == AccessModel.Paid &&
               await workAccess.HasFullAccessAsync(userId.Value, work.Id, cancellationToken);
    }

    private Guid? CurrentUserId()
    {
        return Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId) ? userId : null;
    }

    private void PrivateNoStore() => Response.Headers.CacheControl = "private, no-store";

    private static string Base64UrlEncode(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static string? Truncate(string? value, int length) =>
        string.IsNullOrWhiteSpace(value) ? null : value[..Math.Min(value.Length, length)];
}
