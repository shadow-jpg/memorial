using Memorial.Api.Modules.Catalog.Domain;
using Memorial.Api.Modules.Gamification.Domain;

namespace Memorial.Api.Modules.Gamification.Application;

public sealed record AchievementEvaluation(double Progress, int Milestone, bool Earned);

public static class AchievementRuleEvaluator
{
    public static IReadOnlyList<AchievementDefinition> SortDefinitions(IEnumerable<AchievementDefinition> definitions)
    {
        return definitions.OrderBy(item => CategoryOrder(item.Category))
            .ThenBy(item => item.SortOrder)
            .ThenBy(item => item.Code, StringComparer.Ordinal)
            .ToArray();
    }

    public static AchievementEvaluation Evaluate(AchievementDefinition definition, UserMetricsSnapshot metrics)
    {
        var poems = metrics.CompletedWorks.Count(item => item.Type == WorkType.Poem);
        var longPoems = metrics.CompletedWorks.Count(item => item.Type == WorkType.LongPoem);
        switch (definition.RuleType)
        {
            case "activeHours":
                {
                    var hours = metrics.TotalActiveSeconds / 3600d;
                    return new AchievementEvaluation(
                        Math.Round(hours, 2, MidpointRounding.AwayFromZero),
                        definition.Milestone,
                        metrics.TotalActiveSeconds >= definition.Milestone * 3600L);
                }
            case "completedWorks":
                return Count(metrics.CompletedWorksCount, definition.Milestone);
            case "distinctPurchasedWorks":
                return Count(metrics.DistinctPurchasedWorks, definition.Milestone);
            case "distinctSupportedAuthors":
                return Count(metrics.DistinctSupportedAuthors, definition.Milestone);
            case "poemsCompleted":
                return Count(poems, definition.Milestone);
            case "poetryCollectionsCompleted":
                return Count(metrics.CompletedWorks.Count(item =>
                    item.Type == WorkType.Collection && item.Tags.Contains("поэзия", StringComparer.Ordinal)),
                    definition.Milestone);
            case "poemAndPoems":
                {
                    var progress = (longPoems >= 1 ? 1 : 0) + Math.Min(5, poems);
                    return new AchievementEvaluation(progress, 6, progress >= 6);
                }
            case "poetsMet":
                return Count(metrics.CompletedWorks
                    .Where(item => item.Type is WorkType.Poem or WorkType.LongPoem)
                    .Select(item => item.AuthorId)
                    .Distinct()
                    .Count(), definition.Milestone);
            case "genresCompleted":
                return Count(metrics.CompletedWorks.Select(item => item.Type).Distinct().Count(), definition.Milestone);
            case "outsideUsualGenre":
                {
                    var allTypes = metrics.CompletedWorks
                        .OrderBy(item => item.CompletedAt)
                        .ThenBy(item => item.WorkId)
                        .Select(item => item.Type)
                        .ToArray();
                    if (allTypes.Length < 2) return new AchievementEvaluation(0, 1, false);
                    var initialCount = Math.Min(3, allTypes.Length - 1);
                    var initialTypes = allTypes.Take(initialCount).ToHashSet();
                    var earned = allTypes.Skip(initialCount).Any(type => !initialTypes.Contains(type));
                    return new AchievementEvaluation(earned ? 1 : 0, 1, earned);
                }
            case "readAuthors":
                return Count(metrics.ReadAuthors, definition.Milestone);
            case "olderBooks":
                {
                    var maximumYear = metrics.UtcYear - 2;
                    return Count(metrics.CompletedWorks.Count(item =>
                        item.PublicationYear is not null && item.PublicationYear <= maximumYear), definition.Milestone);
                }
            case "chronologyEventsOpened":
                return Count(metrics.ChronologyEventsOpened, definition.Milestone);
            case "archiveSourcesOpened":
                return Count(metrics.ArchiveSourcesOpened, definition.Milestone);
            case "memorialCollectionCompleted":
                {
                    if (metrics.MemorialCollection.Count == 0)
                        return new AchievementEvaluation(0, 1, false);
                    var completedWorkIds = metrics.CompletedWorks.Select(item => item.WorkId).ToHashSet();
                    var progress = metrics.MemorialCollection.Count(item => item.RequiresCompletion
                        ? completedWorkIds.Contains(item.WorkId)
                        : metrics.CollectionItemKeys.Contains(item.WorkId.ToString("N")));
                    var milestone = metrics.MemorialCollection.Count;
                    return new AchievementEvaluation(progress, milestone, progress >= milestone);
                }
            default:
                throw new InvalidOperationException($"Unknown achievement rule '{definition.RuleType}'.");
        }
    }

    private static AchievementEvaluation Count(int progress, int milestone) =>
        new(progress, milestone, progress >= milestone);

    private static int CategoryOrder(string category) => category switch
    {
        "activeHours" => 0,
        "completedBooks" => 1,
        "supportAuthors" => 2,
        "poetry" => 3,
        "exploration" => 4,
        "memorial" => 5,
        _ => 6
    };
}
