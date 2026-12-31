using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Archive.Domain;
using Memorial.Api.Modules.Catalog.Domain;
using Memorial.Api.Modules.Moderation.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Memorial.Api.Modules.Catalog.Application;

public sealed class PublicCatalogService(
    MemorialDbContext db,
    IOptions<PublicSiteOptions> siteOptions)
{
    public const string MemorialAuthorSlug = "valeriy-egorovich-svistunov";

    private const string SourceUrl = "https://stihi1941-1945.ru/item/svistunov-valerij";
    private const string SourceTitle = "Свистунов Валерий Егорович — stihi1941-1945.ru";

    public async Task<HomeResponse> GetHomeAsync(CancellationToken cancellationToken)
    {
        var utcNow = DateTimeOffset.UtcNow;
        var featured = await VisibleWorks(utcNow)
            .Where(work => !work.IsMemorial)
            .OrderByDescending(work => work.UpdatedAt)
            .ThenBy(work => work.Id)
            .Take(4)
            .ToListAsync(cancellationToken);
        var latest = await VisibleWorks(utcNow)
            .Where(work => !work.IsMemorial)
            .OrderByDescending(work => work.PublishedAt)
            .ThenBy(work => work.Id)
            .Take(8)
            .ToListAsync(cancellationToken);

        return new HomeResponse(
            await ToSummariesAsync(featured, utcNow, cancellationToken),
            await ToSummariesAsync(latest, utcNow, cancellationToken),
            new MemorialTeaserDto(
                "Архив Валерия Егоровича Свистунова",
                "Проверенная биография, хронология и библиография с указанием источников и состояния прав.",
                "/memorial"));
    }

    public async Task<MemorialResponse?> GetMemorialAsync(CancellationToken cancellationToken)
    {
        var utcNow = DateTimeOffset.UtcNow;
        var author = await db.Set<Author>()
            .AsNoTracking()
            .SingleOrDefaultAsync(item => item.Slug == MemorialAuthorSlug && item.IsMemorialPoet, cancellationToken);
        if (author is null)
        {
            return null;
        }

        var bibliography = await VisibleWorks(utcNow)
            .Where(work => work.IsMemorial && work.AuthorId == author.Id)
            .OrderBy(work => work.PublicationYear == null)
            .ThenBy(work => work.PublicationYear)
            .ThenBy(work => work.Title)
            .ToListAsync(cancellationToken);
        var chronology = await db.Set<ChronologyEvent>()
            .AsNoTracking()
            .OrderBy(item => item.SortYear == null)
            .ThenBy(item => item.SortYear)
            .ThenBy(item => item.SortOrder)
            .ThenBy(item => item.Id)
            .Select(item => new ChronologyEventDto(
                item.Id,
                item.DateLabel,
                item.SortYear,
                item.Title,
                item.Description,
                item.SourceUrl,
                item.SourceTitle,
                item.VerificationStatus))
            .ToListAsync(cancellationToken);
        var media = await PublicMedia()
            .OrderBy(item => item.SortOrder)
            .ThenBy(item => item.Id)
            .Select(item => new ArchiveMediaItemDto(
                item.Id,
                item.Kind,
                item.Title,
                item.Url,
                item.Alt,
                item.Caption,
                item.SourceUrl,
                item.Rights,
                item.Transcript,
                item.TranscriptVerified,
                item.DurationSeconds,
                item.UpdatedAt))
            .ToListAsync(cancellationToken);

        return new MemorialResponse(
            author.DisplayName,
            "1947-01-17",
            "Донецк",
            "Дата рождения 17 января 1947 года подтверждена источником. Дата смерти источником не подтверждена и не публикуется; устаревшие формулировки источника не используются как актуальные сведения.",
            author.Biography.Split("\n\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
            chronology,
            await ToSummariesAsync(bibliography, utcNow, cancellationToken),
            media,
            [new ArchiveSourceDto(
                SourceTitle,
                SourceUrl,
                "Биография и список книг; дата смерти источником не указана.")],
            "Тексты и сканы публикуются только при подтверждённых правах и источнике.");
    }

    public async Task<PagedResult<WorkSummaryDto>> GetCatalogAsync(
        CatalogQuery query,
        CancellationToken cancellationToken)
    {
        var utcNow = DateTimeOffset.UtcNow;
        var works = VisibleWorks(utcNow);

        if (!string.IsNullOrWhiteSpace(query.Q))
        {
            var pattern = $"%{query.Q.Trim()}%";
            works = works.Where(work =>
                EF.Functions.ILike(work.Title, pattern) ||
                EF.Functions.ILike(work.Annotation, pattern) ||
                EF.Functions.ILike(work.Author.DisplayName, pattern));
        }

        if (query.Type is not null)
        {
            works = works.Where(work => work.Type == query.Type);
        }

        if (!string.IsNullOrWhiteSpace(query.Author))
        {
            var authorSlug = query.Author.Trim();
            works = works.Where(work => work.Author.Slug == authorSlug);
        }

        if (!string.IsNullOrWhiteSpace(query.Tag))
        {
            var tag = query.Tag.Trim();
            works = works.Where(work => work.Tags.Contains(tag));
        }

        if (query.Year is not null)
        {
            works = works.Where(work => work.PublicationYear == query.Year);
        }

        if (!string.IsNullOrWhiteSpace(query.Collection))
        {
            var collection = query.Collection.Trim();
            var pattern = $"%{collection}%";
            works = works.Where(work =>
                work.Tags.Contains(collection) || EF.Functions.ILike(work.Title, pattern));
        }

        if (query.Completed is not null)
        {
            works = works.Where(work => work.IsCompleted == query.Completed);
        }

        if (query.Access is not null)
        {
            works = works.Where(work => work.AccessModel == query.Access);
        }

        var total = await works.CountAsync(cancellationToken);
        var pageItems = await works
            .OrderByDescending(work => work.PublishedAt)
            .ThenBy(work => work.Id)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .ToListAsync(cancellationToken);

        return new PagedResult<WorkSummaryDto>(
            await ToSummariesAsync(pageItems, utcNow, cancellationToken),
            total,
            query.Page,
            query.PageSize);
    }

    public async Task<WorkDetailResult> GetWorkAsync(string slug, CancellationToken cancellationToken)
    {
        var utcNow = DateTimeOffset.UtcNow;
        var work = await VisibleWorks(utcNow)
            .SingleOrDefaultAsync(item => item.Slug == slug, cancellationToken);
        string? movedFromSlug = null;

        if (work is null)
        {
            var movedWorkId = await db.Set<WorkSlugHistory>()
                .AsNoTracking()
                .Where(history => history.OldSlug == slug)
                .Select(history => (Guid?)history.WorkId)
                .SingleOrDefaultAsync(cancellationToken);
            if (movedWorkId is not null)
            {
                work = await VisibleWorks(utcNow)
                    .SingleOrDefaultAsync(item => item.Id == movedWorkId, cancellationToken);
                if (work is not null)
                {
                    movedFromSlug = slug;
                }
            }
        }

        if (work is null)
        {
            var gone = await db.Set<RemovedContentTombstone>()
                .AsNoTracking()
                .AnyAsync(item => item.OriginalSlug == slug && item.Kind == "work", cancellationToken);
            return new WorkDetailResult(
                gone ? WorkDetailResultStatus.Gone : WorkDetailResultStatus.NotFound,
                null);
        }

        var parts = await PublicParts(work.Id, utcNow)
            .OrderBy(part => part.Order)
            .ThenBy(part => part.Id)
            .ToListAsync(cancellationToken);
        var hasPublicText = PublicVisibility.HasPublicReadableText(work, utcNow);
        var canonicalPath = $"/works/{work.Slug}";
        var related = await VisibleWorks(utcNow)
            .Where(item => item.Id != work.Id &&
                           (item.Type == work.Type || item.Tags.Any(tag => work.Tags.Contains(tag))))
            .OrderByDescending(item => item.UpdatedAt)
            .ThenBy(item => item.Id)
            .Take(4)
            .ToListAsync(cancellationToken);
        var firstBreadcrumb = work.IsMemorial
            ? new BreadcrumbDto("Мемориал", "/memorial")
            : new BreadcrumbDto("Каталог", "/catalog");
        var isIncomplete = await db.Set<WorkPart>().AsNoTracking().AnyAsync(part =>
            part.WorkId == work.Id && part.DeletedAt == null &&
            db.Set<Moratorium>().Any(moratorium =>
                moratorium.TargetType == "part" && moratorium.TargetId == part.Id && moratorium.LiftedAt == null &&
                moratorium.ExpiredProcessedAt == null && (moratorium.IsIndefinite || (moratorium.EndsAt != null && moratorium.EndsAt > utcNow))),
            cancellationToken);

        return new WorkDetailResult(
            WorkDetailResultStatus.Found,
            new WorkDetailDto(
                ToSummary(work, utcNow, parts.Count),
                parts.Select(part => new PartSummaryDto(
                    part.Id,
                    part.Slug,
                    part.Title,
                    part.Order,
                    hasPublicText)).ToArray(),
                canonicalPath,
                movedFromSlug,
                work.IndexingPolicyAllows,
                CreateDescription(work.Annotation, $"{work.Title}. {work.Author.DisplayName}.", 240),
                AbsoluteUrl(canonicalPath),
                [firstBreadcrumb, new BreadcrumbDto(work.Title, canonicalPath)],
                await ToSummariesAsync(related, utcNow, cancellationToken),
                isIncomplete));
    }

    public async Task<PartContentDto?> GetPartAsync(
        string workSlug,
        string partSlug,
        CancellationToken cancellationToken)
    {
        var utcNow = DateTimeOffset.UtcNow;
        var work = await db.Set<Work>()
            .AsNoTracking()
            .Include(item => item.Author)
            .PubliclyReadable(db, utcNow)
            .SingleOrDefaultAsync(item => item.Slug == workSlug, cancellationToken);
        if (work is null)
        {
            return null;
        }

        var parts = await PublicParts(work.Id, utcNow)
            .OrderBy(part => part.Order)
            .ThenBy(part => part.Id)
            .ToListAsync(cancellationToken);
        var partIndex = parts.FindIndex(part => part.Slug == partSlug);
        if (partIndex < 0)
        {
            return null;
        }

        var part = parts[partIndex];
        var version = await db.Set<WorkVersion>()
            .AsNoTracking()
            .SingleOrDefaultAsync(item =>
                item.Id == part.CurrentPublishedVersionId &&
                item.WorkPartId == part.Id &&
                item.WorkId == work.Id,
                cancellationToken);
        if (version is null)
        {
            return null;
        }

        var canonicalPath = $"/works/{work.Slug}/part/{part.Slug}";
        var previousPath = partIndex > 0
            ? $"/works/{work.Slug}/part/{parts[partIndex - 1].Slug}"
            : null;
        var nextPath = partIndex + 1 < parts.Count
            ? $"/works/{work.Slug}/part/{parts[partIndex + 1].Slug}"
            : null;
        var firstText = version.Blocks
            .Where(block => block.Type == ContentBlockType.Text)
            .Select(block => block.Text)
            .FirstOrDefault(text => !string.IsNullOrWhiteSpace(text));

        return new PartContentDto(
            work.Id,
            work.Slug,
            work.Title,
            work.Author.DisplayName,
            version.Id,
            part.Id,
            part.Slug,
            part.Title,
            part.Order,
            version.Blocks.Select(MapBlock).ToArray(),
            canonicalPath,
            AbsoluteUrl(canonicalPath),
            CreateDescription(firstText ?? string.Empty, $"{work.Title}. {part.Title}.", 160),
            previousPath,
            nextPath,
            work.IndexingPolicyAllows);
    }

    private IQueryable<Work> VisibleWorks(DateTimeOffset utcNow)
    {
        return db.Set<Work>()
            .AsNoTracking()
            .Include(work => work.Author)
            .PubliclyVisible(db, utcNow);
    }

    private IQueryable<WorkPart> PublicParts(Guid workId, DateTimeOffset utcNow)
    {
        return db.Set<WorkPart>()
            .AsNoTracking()
            .Where(part => part.WorkId == workId)
            .PubliclyVisibleParts(db, utcNow);
    }

    private IQueryable<ArchiveMediaItem> PublicMedia()
    {
        return db.Set<ArchiveMediaItem>()
            .AsNoTracking()
            .Where(item =>
                item.IsPublished &&
                item.Alt.Trim() != string.Empty &&
                item.Rights.Trim() != string.Empty &&
                (item.Url.StartsWith("https://") || item.Url.StartsWith("/media/")) &&
                ((item.Kind != ArchiveMediaKind.Manuscript && item.Kind != ArchiveMediaKind.Audio) ||
                 (item.Transcript != null && item.Transcript.Trim() != string.Empty)));
    }

    private async Task<IReadOnlyList<WorkSummaryDto>> ToSummariesAsync(
        IReadOnlyCollection<Work> works,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken)
    {
        if (works.Count == 0)
        {
            return [];
        }

        var workIds = works.Select(work => work.Id).ToArray();
        var partCounts = await db.Set<WorkPart>()
            .AsNoTracking()
            .Where(part => workIds.Contains(part.WorkId))
            .PubliclyVisibleParts(db, utcNow)
            .GroupBy(part => part.WorkId)
            .Select(group => new { WorkId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.WorkId, item => item.Count, cancellationToken);

        return works.Select(work =>
            ToSummary(work, utcNow, partCounts.GetValueOrDefault(work.Id))).ToArray();
    }

    public static WorkSummaryDto ToSummary(Work work, DateTimeOffset utcNow, int partCount)
    {
        return new WorkSummaryDto(
            work.Id,
            work.Slug,
            work.Title,
            work.Type,
            work.AuthorId,
            work.Author.DisplayName,
            work.Author.Slug,
            work.Annotation,
            work.Isbn,
            work.PublicationYear,
            work.IsCompleted,
            work.AccessModel,
            work.IsMemorial,
            PublicVisibility.HasPublicReadableText(work, utcNow),
            work.RightsStatus,
            work.PublishedAt,
            work.UpdatedAt,
            work.Tags.ToArray(),
            TrustedPublicUrl(work.CoverUrl),
            work.CoverAlt,
            work.SourceUrl,
            partCount);
    }

    public static PublicBlockDto MapBlock(ContentBlock block)
    {
        return new PublicBlockDto(
            block.BlockId,
            block.Type,
            block.Text,
            block.Level,
            block.MediaAssetId,
            TrustedPublicUrl(block.ImageUrl),
            block.Alt,
            block.Caption,
            block.Source,
            block.Rights,
            block.Width,
            block.Height,
            block.IsExternal);
    }

    private static string? TrustedPublicUrl(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        if (value.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            return value;
        }

        return value.StartsWith('/') && !value.StartsWith("//", StringComparison.Ordinal)
            ? value
            : null;
    }

    private static string CreateDescription(string source, string fallback, int maximumLength)
    {
        var value = string.IsNullOrWhiteSpace(source) ? fallback : source;
        value = string.Join(' ', value.Split(
            [' ', '\r', '\n', '\t'],
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        return value.Length <= maximumLength
            ? value
            : string.Concat(value[..(maximumLength - 1)].TrimEnd(), "…");
    }

    private string AbsoluteUrl(string path)
    {
        return string.Concat(siteOptions.Value.GetBaseUrl(), path);
    }
}
