using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Catalog.Application;
using Memorial.Api.Modules.Catalog.Domain;
using Memorial.Api.Modules.Moderation.Domain;
using Memorial.Api.Shared.Domain;
using Microsoft.EntityFrameworkCore;

namespace Memorial.Api.Modules.Moderation.Application;

public interface IWorkVisibilityIndexRebuilder
{
    Task RebuildWorkIndexAsync(Guid workId, DateTimeOffset utcNow, CancellationToken ct = default);
}

public interface IMoratoriumExpiryProcessor
{
    Task<int> ProcessExpiredAsync(DateTimeOffset utcNow, CancellationToken ct = default);
}

public sealed class WorkVisibilityIndexRebuilder(MemorialDbContext db) : IWorkVisibilityIndexRebuilder
{
    public async Task RebuildWorkIndexAsync(Guid workId, DateTimeOffset utcNow, CancellationToken ct = default)
    {
        var work = await db.Set<Work>().SingleOrDefaultAsync(item => item.Id == workId, ct);
        if (work is null) return;
        work.IsSearchIndexVisible = await db.Set<Work>().AsNoTracking()
            .BasePubliclyVisible(db, utcNow).AnyAsync(item => item.Id == workId, ct);
        work.PendingVisibilityReindex = false;
        work.LastVisibilityIndexAt = utcNow.ToUniversalTime();
        await db.SaveChangesAsync(ct);
    }
}

public sealed class MoratoriumExpiryProcessor(
    MemorialDbContext db,
    IWorkVisibilityIndexRebuilder indexRebuilder,
    ILogger<MoratoriumExpiryProcessor> logger) : IMoratoriumExpiryProcessor
{
    public async Task<int> ProcessExpiredAsync(DateTimeOffset utcNow, CancellationToken ct = default)
    {
        utcNow = utcNow.ToUniversalTime();
        var affectedWorkIds = new HashSet<Guid>();
        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            var expired = await db.Set<Moratorium>()
                .Where(item => !item.IsIndefinite && item.LiftedAt == null && item.EndsAt != null &&
                               item.EndsAt <= utcNow && item.ExpiredProcessedAt == null)
                .OrderBy(item => item.EndsAt).ThenBy(item => item.Id).Take(500).ToListAsync(ct);
            var workIds = expired.Select(item => item.WorkId).Distinct().ToArray();
            var works = await db.Set<Work>().Where(item => workIds.Contains(item.Id)).ToListAsync(ct);
            foreach (var moratorium in expired)
            {
                moratorium.ExpiredProcessedAt = utcNow;
                db.Add(new MoratoriumHistoryEntry
                {
                    Id = Guid.NewGuid(),
                    MoratoriumId = moratorium.Id,
                    EventType = "expired",
                    OccurredAt = utcNow,
                    OldEndsAt = moratorium.EndsAt,
                    NewEndsAt = null,
                    IsIndefinite = false,
                    Note = "Истёк срок моратория"
                });
                AuditEventWriter.Add(db, null, "system", "moratorium.expired", "moratorium", moratorium.Id,
                    moratorium.ReasonCode, utcNow);
                affectedWorkIds.Add(moratorium.WorkId);
            }

            foreach (var work in works)
            {
                work.PendingVisibilityReindex = true;
                work.IsSearchIndexVisible = false;
            }

            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }

        var pendingWorkIds = await db.Set<Work>().AsNoTracking()
            .Where(item => item.PendingVisibilityReindex).Select(item => item.Id).ToListAsync(ct);
        affectedWorkIds.UnionWith(pendingWorkIds);
        var rebuilt = 0;
        foreach (var workId in affectedWorkIds)
        {
            try
            {
                await indexRebuilder.RebuildWorkIndexAsync(workId, utcNow, ct);
                rebuilt++;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogWarning("Visibility reindex failed for {WorkId}: {ExceptionType}", workId,
                    exception.GetType().Name);
            }
        }

        return rebuilt;
    }
}
