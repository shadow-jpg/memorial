using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Catalog.Application;
using Memorial.Api.Modules.Catalog.Domain;
using Memorial.Api.Modules.Gamification.Application;
using Memorial.Api.Modules.Gamification.Domain;
using Memorial.Api.Modules.Recommendations.Domain;
using Microsoft.EntityFrameworkCore;

namespace Memorial.Api.Modules.Gamification.Infrastructure;

public static class GamificationAndRecommendationsSeeder
{
    public static async Task SeedAsync(
        IServiceProvider serviceProvider,
        CancellationToken cancellationToken = default)
    {
        using var scope = serviceProvider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
        var utcNow = DateTimeOffset.UtcNow;
        var definitions = await db.Set<AchievementDefinition>().ToDictionaryAsync(
            item => item.Code, cancellationToken);
        foreach (var seed in AchievementCatalog.Definitions)
        {
            if (definitions.TryGetValue(seed.Code, out var existing))
            {
                if (existing.Version != seed.Version) continue;
                existing.Name = seed.Name;
                existing.Description = seed.Description;
                existing.Category = seed.Category;
                existing.Milestone = seed.Milestone;
                existing.UnitLabel = seed.UnitLabel;
                existing.RuleType = seed.RuleType;
                existing.SortOrder = seed.SortOrder;
                continue;
            }

            db.Add(new AchievementDefinition
            {
                Id = Guid.NewGuid(),
                Code = seed.Code,
                Name = seed.Name,
                Description = seed.Description,
                Category = seed.Category,
                Milestone = seed.Milestone,
                UnitLabel = seed.UnitLabel,
                RuleType = seed.RuleType,
                SortOrder = seed.SortOrder,
                Version = seed.Version
            });
        }

        var homeWorkIds = await db.Set<Work>().AsNoTracking().PubliclyVisible(db, utcNow)
            .Where(work => !work.IsMemorial && work.AccessModel == AccessModel.Free)
            .OrderBy(work => work.Slug).Take(4).Select(work => work.Id).ToListAsync(cancellationToken);
        var memorialWorkIds = await db.Set<Work>().AsNoTracking().PubliclyVisible(db, utcNow)
            .Where(work => work.IsMemorial)
            .OrderBy(work => work.Slug).Take(3).Select(work => work.Id).ToListAsync(cancellationToken);
        var existingPicks = await db.Set<EditorialPick>().AsNoTracking()
            .Select(item => new { item.ShelfKey, item.WorkId }).ToListAsync(cancellationToken);
        var pickKeys = existingPicks.Select(item => Key(item.ShelfKey, item.WorkId))
            .ToHashSet(StringComparer.Ordinal);
        AddPicks(db, pickKeys, "home", homeWorkIds, utcNow);
        AddPicks(db, pickKeys, "memorial-collection", memorialWorkIds, utcNow);
        await db.SaveChangesAsync(cancellationToken);
    }

    private static void AddPicks(
        MemorialDbContext db,
        HashSet<string> existing,
        string shelfKey,
        IReadOnlyList<Guid> workIds,
        DateTimeOffset utcNow)
    {
        for (var index = 0; index < workIds.Count; index++)
        {
            if (!existing.Add(Key(shelfKey, workIds[index]))) continue;
            db.Add(new EditorialPick
            {
                Id = Guid.NewGuid(),
                ShelfKey = shelfKey,
                WorkId = workIds[index],
                Priority = index + 1,
                IsActive = true,
                CreatedAt = utcNow
            });
        }
    }

    private static string Key(string shelfKey, Guid workId) => $"{shelfKey}|{workId:N}";
}
