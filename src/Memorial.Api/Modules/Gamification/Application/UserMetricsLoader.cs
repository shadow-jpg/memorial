using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Catalog.Application;
using Memorial.Api.Modules.Catalog.Domain;
using Memorial.Api.Modules.Gamification.Domain;
using Memorial.Api.Modules.Reading.Domain;
using Memorial.Api.Modules.Recommendations.Domain;
using Microsoft.EntityFrameworkCore;

namespace Memorial.Api.Modules.Gamification.Application;

public sealed record CompletedWorkMetric(
    Guid WorkId,
    Guid AuthorId,
    WorkType Type,
    string[] Tags,
    int? PublicationYear,
    DateTimeOffset CompletedAt);

public sealed record MemorialCollectionItemMetric(Guid WorkId, bool RequiresCompletion);

public sealed class UserMetricsSnapshot
{
    public long TotalActiveSeconds { get; init; }
    public int CompletedWorksCount { get; init; }
    public IReadOnlyList<CompletedWorkMetric> CompletedWorks { get; init; } = [];
    public int DistinctPurchasedWorks { get; init; }
    public int DistinctSupportedAuthors { get; init; }
    public int ReadAuthors { get; init; }
    public int ChronologyEventsOpened { get; init; }
    public int ArchiveSourcesOpened { get; init; }
    public HashSet<string> CollectionItemKeys { get; init; } = new(StringComparer.Ordinal);
    public IReadOnlyList<MemorialCollectionItemMetric> MemorialCollection { get; init; } = [];
    public int UtcYear { get; init; }
}

public static class UserMetricsLoader
{
    public static async Task<UserMetricsSnapshot> LoadAsync(
        MemorialDbContext db,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var utcNow = DateTimeOffset.UtcNow;
        var totalActiveSeconds = await db.Set<UserReadingTotal>().AsNoTracking()
            .Where(item => item.UserId == userId)
            .Select(item => (long?)item.TotalActiveSeconds)
            .SingleOrDefaultAsync(cancellationToken) ?? 0;
        var completedWorksCount = await db.Set<UserWorkCompletion>().AsNoTracking()
            .CountAsync(item => item.UserId == userId, cancellationToken);
        var completedWorks = await (
            from completion in db.Set<UserWorkCompletion>().AsNoTracking()
            where completion.UserId == userId
            join work in db.Set<Work>().AsNoTracking() on completion.WorkId equals work.Id
            orderby completion.CompletedAt, completion.WorkId
            select new CompletedWorkMetric(
                completion.WorkId,
                work.AuthorId,
                work.Type,
                work.Tags,
                work.PublicationYear,
                completion.CompletedAt))
            .ToListAsync(cancellationToken);
        var activePurchases = await db.Set<PurchaseRecord>().AsNoTracking()
            .Where(item => item.UserId == userId && item.RefundedAt == null)
            .Select(item => new { item.WorkId, item.AuthorId })
            .ToListAsync(cancellationToken);
        var readAuthors = await (
            from visit in db.Set<UserBlockVisit>().AsNoTracking()
            where visit.UserId == userId
            join part in db.Set<WorkPart>().AsNoTracking() on visit.WorkPartId equals part.Id
            join work in db.Set<Work>().AsNoTracking() on part.WorkId equals work.Id
            select work.AuthorId)
            .Distinct()
            .CountAsync(cancellationToken);
        var chronologyEventsOpened = await db.Set<UserMemorialExploration>().AsNoTracking()
            .CountAsync(item => item.UserId == userId && item.Kind == "chronology", cancellationToken);
        var archiveSourcesOpened = await db.Set<UserMemorialExploration>().AsNoTracking()
            .CountAsync(item => item.UserId == userId && item.Kind == "source", cancellationToken);
        var collectionKeys = await db.Set<UserMemorialExploration>().AsNoTracking()
            .Where(item => item.UserId == userId && item.Kind == "collectionItem")
            .Select(item => item.TargetKey)
            .ToListAsync(cancellationToken);
        var pickWorkIds = await db.Set<EditorialPick>().AsNoTracking()
            .Where(item => item.ShelfKey == "memorial-collection" && item.IsActive)
            .OrderBy(item => item.Priority)
            .ThenBy(item => item.WorkId)
            .Take(3)
            .Select(item => item.WorkId)
            .ToListAsync(cancellationToken);
        var publiclyReadableIds = (await db.Set<Work>().AsNoTracking()
            .Where(work => pickWorkIds.Contains(work.Id))
            .PubliclyReadable(db, utcNow)
            .Select(work => work.Id)
            .ToListAsync(cancellationToken)).ToHashSet();

        return new UserMetricsSnapshot
        {
            TotalActiveSeconds = totalActiveSeconds,
            CompletedWorksCount = completedWorksCount,
            CompletedWorks = completedWorks,
            DistinctPurchasedWorks = activePurchases.Select(item => item.WorkId).Distinct().Count(),
            DistinctSupportedAuthors = activePurchases.Select(item => item.AuthorId).Distinct().Count(),
            ReadAuthors = readAuthors,
            ChronologyEventsOpened = chronologyEventsOpened,
            ArchiveSourcesOpened = archiveSourcesOpened,
            CollectionItemKeys = collectionKeys.ToHashSet(StringComparer.Ordinal),
            MemorialCollection = pickWorkIds
                .Select(workId => new MemorialCollectionItemMetric(
                    workId,
                    publiclyReadableIds.Contains(workId)))
                .ToArray(),
            UtcYear = utcNow.Year
        };
    }
}
