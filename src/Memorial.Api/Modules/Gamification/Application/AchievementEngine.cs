using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Gamification.Domain;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Memorial.Api.Modules.Gamification.Application;

public interface IAchievementEngine
{
    Task EvaluateUserAsync(Guid userId, CancellationToken cancellationToken = default);
}

public sealed class AchievementEngine(MemorialDbContext db) : IAchievementEngine
{
    public async Task EvaluateUserAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var settings = await db.Set<UserGamificationSettings>().AsNoTracking()
            .SingleOrDefaultAsync(item => item.UserId == userId, cancellationToken);
        if (settings is { AchievementsEnabled: false }) return;

        var definitions = AchievementRuleEvaluator.SortDefinitions(
            await db.Set<AchievementDefinition>().AsNoTracking().ToListAsync(cancellationToken));
        var existing = await db.Set<UserAchievement>()
            .Where(item => item.UserId == userId)
            .ToListAsync(cancellationToken);
        var existingByDefinition = existing.ToDictionary(item => item.AchievementDefinitionId);
        var metrics = await UserMetricsLoader.LoadAsync(db, userId, cancellationToken);
        var utcNow = DateTimeOffset.UtcNow;

        foreach (var definition in definitions)
        {
            var evaluation = AchievementRuleEvaluator.Evaluate(definition, metrics);
            var hasAchievement = existingByDefinition.TryGetValue(definition.Id, out var current);
            if (definition.Category == "supportAuthors" && !evaluation.Earned)
            {
                if (hasAchievement) db.Remove(current!);
                continue;
            }

            if (!evaluation.Earned || hasAchievement) continue;
            db.Add(new UserAchievement
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                AchievementDefinitionId = definition.Id,
                EarnedAt = utcNow,
                CalculationSource = "rule-engine-v1",
                DefinitionVersion = definition.Version
            });
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: "23505" })
        {
            foreach (var entry in db.ChangeTracker.Entries<UserAchievement>()
                         .Where(entry => entry.State == EntityState.Added).ToArray())
            {
                entry.State = EntityState.Detached;
            }
        }
    }
}
