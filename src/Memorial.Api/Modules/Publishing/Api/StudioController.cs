using System.Text.Json;
using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Catalog.Application;
using Memorial.Api.Modules.Catalog.Domain;
using Memorial.Api.Modules.Identity.Application;
using Memorial.Api.Modules.Identity.Domain;
using Memorial.Api.Modules.Media.Domain;
using Memorial.Api.Modules.Publishing.Application;
using Memorial.Api.Modules.Publishing.Domain;
using Memorial.Api.Shared.Api;
using Memorial.Api.Shared.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Memorial.Api.Modules.Publishing.Api;

[ApiController]
[Authorize]
[Route("api/v1/studio")]
public sealed class StudioController(
    MemorialDbContext db,
    IStudioAuthorization authorization,
    UserManager<ApplicationUser> userManager) : ControllerBase
{
    private static readonly JsonSerializerOptions ComparisonJsonOptions = new(JsonSerializerDefaults.Web);

    [HttpGet("works")]
    public async Task<ActionResult<StudioWorkDto[]>> ListWorks(CancellationToken cancellationToken)
    {
        var actor = authorization.GetActor(User);
        var works = await db.Set<Work>().AsNoTracking()
            .Where(work => work.OwnerUserId == actor.UserId)
            .OrderByDescending(work => work.UpdatedAt)
            .ToListAsync(cancellationToken);
        var workIds = works.Select(work => work.Id).ToArray();
        var counts = await db.Set<WorkPart>().AsNoTracking()
            .Where(part => workIds.Contains(part.WorkId) && part.DeletedAt == null)
            .GroupBy(part => part.WorkId)
            .Select(group => new { WorkId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.WorkId, item => item.Count, cancellationToken);
        return Ok(works.Select(work => StudioMapper.Work(work, counts.GetValueOrDefault(work.Id))).ToArray());
    }

    [HttpPost("works")]
    public async Task<IActionResult> CreateWork(CreateStudioWorkRequest request, CancellationToken cancellationToken)
    {
        var actor = authorization.GetActor(User);
        if (string.IsNullOrWhiteSpace(request.Title) || request.Title.Trim().Length > 400)
        {
            return ApiProblem.Create(400, "invalid_title", "Укажите название произведения.");
        }

        if (request.IsMemorial && !actor.IsAdmin && !actor.IsMemorialEditor)
        {
            return ApiProblem.Create(403, "memorial_edit_forbidden", "Недостаточно прав для редактирования мемориального архива.");
        }

        if (request.RestrictCopying && request.AccessModel != AccessModel.Paid)
        {
            return ApiProblem.Create(400, "restrict_copying_paid_only", "Ограничение копирования доступно только для платных произведений.");
        }

        var user = await userManager.FindByIdAsync(actor.UserId.ToString());
        if (user is null)
        {
            return Unauthorized();
        }

        var author = await EnsureAuthorAsync(request.IsMemorial, user, cancellationToken);
        var now = DateTimeOffset.UtcNow;
        var work = new Work
        {
            Id = Guid.NewGuid(),
            AuthorId = author.Id,
            OwnerUserId = request.IsMemorial ? null : actor.UserId,
            Title = request.Title.Trim(),
            Slug = await SlugGenerator.UniqueWorkSlugAsync(db, request.Title, null, cancellationToken),
            Type = request.Type,
            Annotation = request.Annotation?.Trim() ?? string.Empty,
            Isbn = request.Isbn,
            PublicationYear = request.PublicationYear,
            AccessModel = request.AccessModel,
            AnonymousAccessAllowed = request.AccessModel == AccessModel.Free,
            RestrictCopying = request.RestrictCopying,
            IsMemorial = request.IsMemorial,
            Status = WorkStatus.Draft,
            ModerationStatus = ModerationStatus.Pending,
            SubmissionStatus = "none",
            RightsStatus = RightsStatus.Pending,
            Tags = request.Tags ?? [],
            CreatedAt = now,
            UpdatedAt = now
        };
        db.Add(work);
        await db.SaveChangesAsync(cancellationToken);
        return CreatedAtAction(nameof(GetWork), new { workId = work.Id }, StudioMapper.Work(work, 0));
    }

    [HttpGet("works/{workId:guid}")]
    public async Task<IActionResult> GetWork(Guid workId, CancellationToken cancellationToken)
    {
        var work = await db.Set<Work>().AsNoTracking().Include(item => item.Parts).ThenInclude(part => part.Versions)
            .SingleOrDefaultAsync(item => item.Id == workId, cancellationToken);
        if (work is null)
        {
            return NotFound();
        }

        if (!authorization.CanEdit(authorization.GetActor(User), work))
        {
            return ApiProblem.Create(403, "not_owner", "Недостаточно прав для просмотра произведения.");
        }

        var parts = work.Parts.OrderBy(part => part.Order).ThenBy(part => part.Id).ToArray();
        return Ok(new StudioWorkDetailDto(
            StudioMapper.Work(work, parts.Count(part => part.DeletedAt == null)),
            parts.Select(StudioMapper.Part).ToArray()));
    }

    [HttpPut("works/{workId:guid}")]
    public async Task<IActionResult> UpdateWork(
        Guid workId,
        UpdateStudioWorkRequest request,
        CancellationToken cancellationToken)
    {
        var actor = authorization.GetActor(User);
        var work = await db.Set<Work>().SingleOrDefaultAsync(item => item.Id == workId, cancellationToken);
        if (work is null)
        {
            return NotFound();
        }

        if (!authorization.CanEdit(actor, work))
        {
            return ApiProblem.Create(403, "not_owner", "Недостаточно прав для редактирования произведения.");
        }

        if (work.DeletedAt is not null)
        {
            return ApiProblem.Create(409, "work_deleted", "Сначала восстановите произведение.");
        }

        if (request.Title is not null)
        {
            if (string.IsNullOrWhiteSpace(request.Title) || request.Title.Trim().Length > 400)
            {
                return ApiProblem.Create(400, "invalid_title", "Укажите название произведения.");
            }

            work.Title = request.Title.Trim();
        }

        if (!string.IsNullOrWhiteSpace(request.Slug) &&
            !string.Equals(work.Slug, request.Slug, StringComparison.Ordinal))
        {
            var slug = request.Slug.Trim();
            if (slug.Length > 240 || !System.Text.RegularExpressions.Regex.IsMatch(slug, "^[a-z0-9]+(-[a-z0-9]+)*$"))
            {
                return ApiProblem.Create(400, "invalid_slug", "Slug должен содержать только строчные латинские буквы, цифры и дефисы.");
            }

            if (await SlugGenerator.WorkSlugExistsAsync(db, slug, work.Id, cancellationToken))
            {
                return ApiProblem.Create(409, "slug_conflict", "Этот slug уже занят.");
            }

            db.Add(new WorkSlugHistory
            {
                Id = Guid.NewGuid(),
                WorkId = work.Id,
                OldSlug = work.Slug,
                CreatedAt = DateTimeOffset.UtcNow
            });
            work.Slug = slug;
        }

        if (request.Type is { } type) work.Type = type;
        if (request.Annotation is not null) work.Annotation = request.Annotation.Trim();
        if (request.Tags is not null) work.Tags = request.Tags;
        if (request.IsbnSpecified) work.Isbn = request.Isbn;
        if (request.PublicationYearSpecified) work.PublicationYear = request.PublicationYear;
        if (request.IsCompleted is { } isCompleted) work.IsCompleted = isCompleted;
        if (request.AccessModel is { } accessModel)
        {
            work.AccessModel = accessModel;
            work.AnonymousAccessAllowed = accessModel == AccessModel.Free;
        }

        if (request.RestrictCopying is { } restrictCopying) work.RestrictCopying = restrictCopying;
        if (work.RestrictCopying && work.AccessModel != AccessModel.Paid)
        {
            return ApiProblem.Create(400, "restrict_copying_paid_only", "Ограничение копирования доступно только для платных произведений.");
        }

        if (request.CoverUrlSpecified) work.CoverUrl = request.CoverUrl;
        if (request.CoverAlt is not null) work.CoverAlt = request.CoverAlt;
        if (request.CoverMediaIdSpecified && request.CoverMediaId is null) work.CoverMediaId = null;
        if (request.CoverMediaId is { } coverMediaId)
        {
            var cover = await db.Set<MediaAsset>().SingleOrDefaultAsync(
                asset => asset.Id == coverMediaId && asset.DeletedAt == null,
                cancellationToken);
            if (cover is null || cover.Status != MediaAssetStatus.Ready ||
                (cover.OwnerUserId != actor.UserId && !actor.IsAdmin && !actor.IsMemorialEditor))
            {
                return ApiProblem.Create(400, "invalid_cover_media", "Обложка недоступна.");
            }

            work.CoverMediaId = coverMediaId;
            work.CoverUrl = cover.SourceType == MediaSourceType.ExternalHttps
                ? cover.ExternalUrl
                : $"/api/v1/media/{cover.Id}/file";
            if (string.IsNullOrWhiteSpace(work.CoverAlt)) work.CoverAlt = cover.Alt;
        }

        work.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        var partCount = await db.Set<WorkPart>().CountAsync(
            part => part.WorkId == work.Id && part.DeletedAt == null,
            cancellationToken);
        return Ok(StudioMapper.Work(work, partCount));
    }

    [HttpPost("works/{workId:guid}/submit-review")]
    public async Task<IActionResult> SubmitReview(
        Guid workId,
        SubmitReviewRequest request,
        CancellationToken cancellationToken)
    {
        var actor = authorization.GetActor(User);
        var work = await db.Set<Work>().Include(item => item.Parts).ThenInclude(part => part.Versions)
            .SingleOrDefaultAsync(item => item.Id == workId, cancellationToken);
        if (work is null) return NotFound();
        if (!authorization.CanEdit(actor, work))
        {
            return ApiProblem.Create(403, "not_owner", "Недостаточно прав для отправки на проверку.");
        }

        if (work.DeletedAt is not null) return ApiProblem.Create(409, "work_deleted", "Сначала восстановите произведение.");
        var user = await userManager.FindByIdAsync(actor.UserId.ToString());
        if (user?.EmailConfirmed != true)
        {
            return ApiProblem.Create(403, "email_not_confirmed", "Подтвердите email перед отправкой на модерацию.");
        }

        if (!request.RightsConfirmed)
        {
            return ApiProblem.Create(400, "rights_confirmation_required", "Подтвердите права на публикацию.");
        }

        var hasContent = work.Parts.Where(part => part.DeletedAt == null)
            .Any(part => part.Versions.Any(version => version.Blocks.Any(block =>
                block.Type != ContentBlockType.PageBreak &&
                (!string.IsNullOrWhiteSpace(block.Text) || block.MediaAssetId != null))));
        if (!hasContent)
        {
            return ApiProblem.Create(400, "empty_work", "Добавьте хотя бы одну непустую главу.");
        }

        work.SubmissionStatus = "pendingReview";
        work.IsSubmittedForReview = true;
        work.LastSubmittedAt = DateTimeOffset.UtcNow;
        work.RightsStatus = RightsStatus.Confirmed;
        work.ModerationRejectionReason = null;
        work.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return Ok(StudioMapper.Work(work, work.Parts.Count(part => part.DeletedAt == null)));
    }

    [HttpPost("works/{workId:guid}/parts")]
    public async Task<IActionResult> CreatePart(
        Guid workId,
        CreatePartRequest request,
        CancellationToken cancellationToken)
    {
        var actor = authorization.GetActor(User);
        var work = await db.Set<Work>().Include(item => item.Parts)
            .SingleOrDefaultAsync(item => item.Id == workId, cancellationToken);
        if (work is null) return NotFound();
        if (!authorization.CanEdit(actor, work)) return ApiProblem.Create(403, "not_owner", "Недостаточно прав.");
        if (work.DeletedAt is not null) return ApiProblem.Create(409, "work_deleted", "Сначала восстановите произведение.");
        if (string.IsNullOrWhiteSpace(request.Title) || request.Title.Trim().Length > 400)
        {
            return ApiProblem.Create(400, "invalid_title", "Укажите название главы.");
        }

        var now = DateTimeOffset.UtcNow;
        var part = new WorkPart
        {
            Id = Guid.NewGuid(),
            WorkId = work.Id,
            Title = request.Title.Trim(),
            Slug = await SlugGenerator.UniquePartSlugAsync(db, work.Id, request.Title, null, cancellationToken),
            Order = work.Parts.Count == 0 ? 1 : work.Parts.Max(item => item.Order) + 1,
            IsPreview = request.IsPreview,
            CreatedAt = now,
            UpdatedAt = now
        };
        work.UpdatedAt = now;
        db.Add(part);
        await db.SaveChangesAsync(cancellationToken);
        return CreatedAtAction(nameof(GetPart), new { partId = part.Id }, StudioMapper.Part(part));
    }

    [HttpGet("parts/{partId:guid}")]
    public async Task<IActionResult> GetPart(Guid partId, CancellationToken cancellationToken)
    {
        var part = await db.Set<WorkPart>().AsNoTracking().Include(item => item.Work)
            .Include(item => item.Versions)
            .SingleOrDefaultAsync(item => item.Id == partId, cancellationToken);
        if (part is null) return NotFound();
        if (!authorization.CanEdit(authorization.GetActor(User), part.Work))
        {
            return ApiProblem.Create(403, "not_owner", "Недостаточно прав.");
        }

        var ordered = part.Versions.OrderByDescending(version => version.VersionNumber).ToArray();
        var draft = ordered.FirstOrDefault(version => version.IsDraft);
        var published = ordered.FirstOrDefault(version => version.Id == part.CurrentPublishedVersionId);
        return Ok(new StudioPartDetailDto(
            StudioMapper.Part(part),
            draft is null ? null : StudioMapper.Version(draft, part.CurrentPublishedVersionId),
            published is null ? null : StudioMapper.Version(published, part.CurrentPublishedVersionId),
            ordered.Select(version => StudioMapper.Summary(version, part.CurrentPublishedVersionId)).ToArray()));
    }

    [HttpPut("parts/{partId:guid}")]
    public async Task<IActionResult> UpdatePart(
        Guid partId,
        UpdatePartRequest request,
        CancellationToken cancellationToken)
    {
        var actor = authorization.GetActor(User);
        var part = await db.Set<WorkPart>().Include(item => item.Work).Include(item => item.Versions)
            .SingleOrDefaultAsync(item => item.Id == partId, cancellationToken);
        if (part is null) return NotFound();
        if (!authorization.CanEdit(actor, part.Work)) return ApiProblem.Create(403, "not_owner", "Недостаточно прав.");
        if (part.Work.DeletedAt is not null || part.DeletedAt is not null)
        {
            return ApiProblem.Create(409, "part_deleted", "Сначала восстановите главу и произведение.");
        }

        if (request.Title is not null)
        {
            if (string.IsNullOrWhiteSpace(request.Title) || request.Title.Trim().Length > 400)
                return ApiProblem.Create(400, "invalid_title", "Укажите название главы.");
            part.Title = request.Title.Trim();
        }

        if (!string.IsNullOrWhiteSpace(request.Slug) && request.Slug != part.Slug)
        {
            var slug = request.Slug.Trim();
            if (slug.Length > 240 || !System.Text.RegularExpressions.Regex.IsMatch(slug, "^[a-z0-9]+(-[a-z0-9]+)*$"))
                return ApiProblem.Create(400, "invalid_slug", "Некорректный slug.");
            var exists = await db.Set<WorkPart>().AnyAsync(
                item => item.WorkId == part.WorkId && item.Slug == slug && item.Id != part.Id,
                cancellationToken);
            if (exists) return ApiProblem.Create(409, "slug_conflict", "Этот slug уже занят.");
            part.Slug = slug;
        }

        if (request.IsPreview is { } isPreview) part.IsPreview = isPreview;
        part.UpdatedAt = DateTimeOffset.UtcNow;
        part.Work.UpdatedAt = part.UpdatedAt;
        await db.SaveChangesAsync(cancellationToken);
        return Ok(StudioMapper.Part(part));
    }

    [HttpPost("parts/{partId:guid}/move")]
    public async Task<IActionResult> MovePart(
        Guid partId,
        MovePartRequest request,
        CancellationToken cancellationToken)
    {
        var actor = authorization.GetActor(User);
        var part = await db.Set<WorkPart>().Include(item => item.Work)
            .SingleOrDefaultAsync(item => item.Id == partId, cancellationToken);
        if (part is null) return NotFound();
        if (!authorization.CanEdit(actor, part.Work)) return ApiProblem.Create(403, "not_owner", "Недостаточно прав.");
        if (part.DeletedAt is not null || part.Work.DeletedAt is not null)
            return ApiProblem.Create(409, "part_deleted", "Сначала восстановите главу и произведение.");
        if (request.Direction is not ("up" or "down"))
            return ApiProblem.Create(400, "invalid_direction", "Направление должно быть up или down.");

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var parts = await db.Set<WorkPart>().Include(item => item.Versions)
            .Where(item => item.WorkId == part.WorkId && item.DeletedAt == null)
            .OrderBy(item => item.Order).ThenBy(item => item.Id).ToListAsync(cancellationToken);
        var index = parts.FindIndex(item => item.Id == partId);
        var otherIndex = request.Direction == "up" ? index - 1 : index + 1;
        if (index >= 0 && otherIndex >= 0 && otherIndex < parts.Count)
        {
            (parts[index].Order, parts[otherIndex].Order) = (parts[otherIndex].Order, parts[index].Order);
            part.Work.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        var ordered = parts.OrderBy(item => item.Order).ThenBy(item => item.Id).ToArray();
        return Ok(ordered.Select(StudioMapper.Part).ToArray());
    }

    [HttpPut("parts/{partId:guid}/draft")]
    public async Task<IActionResult> SaveDraft(
        Guid partId,
        SaveDraftRequest request,
        CancellationToken cancellationToken)
    {
        var actor = authorization.GetActor(User);
        var part = await db.Set<WorkPart>().Include(item => item.Work).Include(item => item.Versions)
            .SingleOrDefaultAsync(item => item.Id == partId, cancellationToken);
        if (part is null) return NotFound();
        if (!authorization.CanEdit(actor, part.Work)) return ApiProblem.Create(403, "not_owner", "Недостаточно прав.");
        if (part.Work.DeletedAt is not null || part.DeletedAt is not null)
            return ApiProblem.Create(409, "part_deleted", "Сначала восстановите главу и произведение.");
        if (request.Blocks.Count > 5000 || request.Blocks.Sum(block => block.Text?.Length ?? 0) > 200_000)
            return ApiProblem.Create(400, "content_too_large", "Превышен лимит блоков или текста.");

        var blockIds = request.Blocks.Where(block => !string.IsNullOrWhiteSpace(block.BlockId))
            .Select(block => block.BlockId).ToArray();
        if (blockIds.Distinct(StringComparer.Ordinal).Count() != blockIds.Length)
            return ApiProblem.Create(400, "duplicate_block_id", "Идентификаторы блоков должны быть уникальными.");

        var mediaIds = request.Blocks.Where(block => block.Type == ContentBlockType.Image)
            .Select(block => block.MediaAssetId).ToArray();
        if (mediaIds.Any(id => id is null))
            return ApiProblem.Create(400, "media_required", "Для изображения необходим mediaAssetId.");
        var distinctMediaIds = mediaIds.Select(id => id!.Value).Distinct().ToArray();
        var assets = await db.Set<MediaAsset>()
            .Where(asset => distinctMediaIds.Contains(asset.Id))
            .ToDictionaryAsync(asset => asset.Id, cancellationToken);
        foreach (var block in request.Blocks)
        {
            if (string.IsNullOrWhiteSpace(block.BlockId)) block.BlockId = Guid.NewGuid().ToString("N");
            if (block.Type == ContentBlockType.Heading) block.Level = Math.Clamp(block.Level ?? 2, 2, 4);
            if (block.Type != ContentBlockType.Image) continue;
            var assetId = block.MediaAssetId!.Value;
            if (!assets.TryGetValue(assetId, out var asset) || asset.Status != MediaAssetStatus.Ready ||
                asset.DeletedAt is not null)
                return ApiProblem.Create(400, "invalid_media", "Изображение не готово к использованию.");
            if (asset.OwnerUserId != actor.UserId && !actor.IsAdmin && !actor.IsMemorialEditor)
                return ApiProblem.Create(403, "media_not_owned", "Нельзя использовать чужое изображение.");
            block.Alt = string.IsNullOrWhiteSpace(block.Alt) ? asset.Alt : block.Alt.Trim();
            if (string.IsNullOrWhiteSpace(block.Alt))
                return ApiProblem.Create(400, "alt_required", "Для изображения необходим alt-текст.");
            block.Rights = string.IsNullOrWhiteSpace(block.Rights) ? asset.Rights : block.Rights.Trim();
            if (string.IsNullOrWhiteSpace(block.Rights))
                return ApiProblem.Create(400, "rights_required", "Для изображения необходимо указать права.");
            block.Caption ??= asset.Caption;
            block.Source = string.IsNullOrWhiteSpace(block.Source) ? asset.Source : block.Source;
            block.ImageUrl = asset.SourceType == MediaSourceType.ExternalHttps
                ? asset.ExternalUrl
                : $"/api/v1/media/{asset.Id}/file";
            block.Width = asset.Width;
            block.Height = asset.Height;
            block.IsExternal = asset.SourceType == MediaSourceType.ExternalHttps;
        }

        var latest = part.Versions.OrderByDescending(version => version.VersionNumber).FirstOrDefault();
        var changed = latest is null || !latest.IsDraft ||
                      JsonSerializer.Serialize(latest.Blocks, ComparisonJsonOptions) !=
                      JsonSerializer.Serialize(request.Blocks, ComparisonJsonOptions) ||
                      latest.ChangeSummary != (request.ChangeSummary?.Trim() ?? string.Empty);
        WorkVersion version;
        if (latest?.IsDraft == true)
        {
            version = latest;
            version.Blocks = StudioMapper.CloneBlocks(request.Blocks);
            version.ChangeSummary = request.ChangeSummary?.Trim() ?? string.Empty;
        }
        else
        {
            version = new WorkVersion
            {
                Id = Guid.NewGuid(),
                WorkPartId = part.Id,
                WorkId = part.WorkId,
                VersionNumber = (latest?.VersionNumber ?? 0) + 1,
                Blocks = StudioMapper.CloneBlocks(request.Blocks),
                ChangeSummary = request.ChangeSummary?.Trim() ?? string.Empty,
                IsDraft = true,
                CreatedAt = DateTimeOffset.UtcNow
            };
            db.Add(version);
        }

        var oldReferences = await db.Set<WorkVersionMedia>()
            .Where(reference => reference.WorkVersionId == version.Id).ToListAsync(cancellationToken);
        db.RemoveRange(oldReferences);
        foreach (var mediaId in distinctMediaIds)
        {
            db.Add(new WorkVersionMedia { WorkVersionId = version.Id, MediaAssetId = mediaId, WorkId = part.WorkId });
        }

        if (changed)
        {
            part.UpdatedAt = DateTimeOffset.UtcNow;
            part.Work.UpdatedAt = part.UpdatedAt;
        }

        await db.SaveChangesAsync(cancellationToken);
        return Ok(StudioMapper.Version(version, part.CurrentPublishedVersionId));
    }

    [HttpGet("parts/{partId:guid}/versions/{versionId:guid}")]
    public async Task<IActionResult> GetVersion(Guid partId, Guid versionId, CancellationToken cancellationToken)
    {
        var part = await db.Set<WorkPart>().AsNoTracking().Include(item => item.Work)
            .SingleOrDefaultAsync(item => item.Id == partId, cancellationToken);
        if (part is null) return NotFound();
        if (!authorization.CanEdit(authorization.GetActor(User), part.Work))
            return ApiProblem.Create(403, "not_owner", "Недостаточно прав.");
        var version = await db.Set<WorkVersion>().AsNoTracking().SingleOrDefaultAsync(
            item => item.Id == versionId && item.WorkPartId == partId,
            cancellationToken);
        return version is null ? NotFound() : Ok(StudioMapper.Version(version, part.CurrentPublishedVersionId));
    }

    [HttpPost("parts/{partId:guid}/restore-version")]
    public async Task<IActionResult> RestoreVersion(
        Guid partId,
        RestoreVersionRequest request,
        CancellationToken cancellationToken)
    {
        var actor = authorization.GetActor(User);
        var part = await db.Set<WorkPart>().Include(item => item.Work).Include(item => item.Versions)
            .SingleOrDefaultAsync(item => item.Id == partId, cancellationToken);
        if (part is null) return NotFound();
        if (!authorization.CanEdit(actor, part.Work)) return ApiProblem.Create(403, "not_owner", "Недостаточно прав.");
        if (part.DeletedAt is not null || part.Work.DeletedAt is not null)
            return ApiProblem.Create(409, "part_deleted", "Сначала восстановите главу и произведение.");
        var source = part.Versions.SingleOrDefault(version => version.Id == request.VersionId);
        if (source is null) return NotFound();
        var version = new WorkVersion
        {
            Id = Guid.NewGuid(),
            WorkPartId = part.Id,
            WorkId = part.WorkId,
            VersionNumber = part.Versions.Max(item => item.VersionNumber) + 1,
            Blocks = StudioMapper.CloneBlocks(source.Blocks),
            ChangeSummary = $"Восстановление версии {source.VersionNumber}.",
            IsDraft = true,
            CreatedAt = DateTimeOffset.UtcNow
        };
        db.Add(version);
        foreach (var mediaId in source.Blocks.Where(block => block.MediaAssetId != null)
                     .Select(block => block.MediaAssetId!.Value).Distinct())
        {
            db.Add(new WorkVersionMedia { WorkVersionId = version.Id, MediaAssetId = mediaId, WorkId = part.WorkId });
        }

        part.UpdatedAt = DateTimeOffset.UtcNow;
        part.Work.UpdatedAt = part.UpdatedAt;
        await db.SaveChangesAsync(cancellationToken);
        return Ok(StudioMapper.Version(version, part.CurrentPublishedVersionId));
    }

    private async Task<Author> EnsureAuthorAsync(
        bool isMemorial,
        ApplicationUser user,
        CancellationToken cancellationToken)
    {
        if (isMemorial)
        {
            var memorialAuthor = await db.Set<Author>().SingleOrDefaultAsync(
                author => author.Slug == PublicCatalogService.MemorialAuthorSlug,
                cancellationToken);
            if (memorialAuthor is not null) return memorialAuthor;
        }

        var existing = await db.Set<Author>().SingleOrDefaultAsync(author => author.UserId == user.Id, cancellationToken);
        if (existing is not null) return existing;
        var now = DateTimeOffset.UtcNow;
        var author = new Author
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            Slug = $"author-{user.Id:N}",
            DisplayName = string.IsNullOrWhiteSpace(user.DisplayName) ? "Автор Memorial" : user.DisplayName,
            Biography = string.Empty,
            CreatedAt = now,
            UpdatedAt = now
        };
        db.Add(author);
        return author;
    }
}
