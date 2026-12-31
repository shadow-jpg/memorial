using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Catalog.Application;
using Memorial.Api.Modules.Catalog.Domain;
using Memorial.Api.Modules.Reading.Domain;
using Memorial.Api.Modules.Recommendations.Domain;
using Microsoft.EntityFrameworkCore;

namespace Memorial.Api.Modules.Recommendations.Application;

public interface IRecommendationService
{
    Task<RecommendationFeedDto> GetForYouAsync(Guid? userId, int limit, CancellationToken cancellationToken = default);
    Task<RecommendationFeedDto?> GetSimilarAsync(Guid workId, Guid? userId, int limit, CancellationToken cancellationToken = default);
    Task<UserWorkFeedbackDto?> SetFeedbackAsync(Guid userId, Guid workId, string? feedback, CancellationToken cancellationToken = default);
    Task<NotInterestedResponse> GetNotInterestedAsync(Guid userId, CancellationToken cancellationToken = default);
}

public sealed class RecommendationService(MemorialDbContext db) : IRecommendationService
{
    private const string ColdStartReason = "Персональных данных пока мало — показана спокойная подборка редакции и каталога";

    public async Task<RecommendationFeedDto> GetForYouAsync(
        Guid? userId,
        int limit,
        CancellationToken cancellationToken = default)
    {
        limit = Math.Clamp(limit, 1, 30);
        var utcNow = DateTimeOffset.UtcNow;
        var candidates = await VisibleCandidates(userId, utcNow).ToListAsync(cancellationToken);
        var editorialPriorities = await EditorialPrioritiesAsync("home", cancellationToken);
        if (userId is null)
        {
            return await ColdStartFeed(candidates, editorialPriorities, limit, utcNow, cancellationToken);
        }

        var preferences = await LoadPreferencesAsync(userId.Value, cancellationToken);
        if (!preferences.HasSignals)
        {
            return await ColdStartFeed(candidates, editorialPriorities, limit, utcNow, cancellationToken);
        }

        var scored = candidates.Select(work =>
        {
            var matchedTags = work.Tags.Where(preferences.TagWeights.ContainsKey).Take(3).ToArray();
            var tagScore = work.Tags.Sum(tag => preferences.TagWeights.GetValueOrDefault(tag)) * 2;
            var typeScore = preferences.TypeWeights.GetValueOrDefault(work.Type);
            var authorScore = preferences.AuthorWeights.GetValueOrDefault(work.AuthorId) * 3;
            var editorialScore = editorialPriorities.ContainsKey(work.Id) ? 1.5 : 0;
            var reasonCode = matchedTags.Length > 0 ? "personalizedTag" :
                preferences.AuthorWeights.ContainsKey(work.AuthorId) ? "authorFollowed" :
                editorialPriorities.ContainsKey(work.Id) ? "editorial" : "coldStart";
            var reason = reasonCode switch
            {
                "personalizedTag" => $"По вашим темам: {string.Join(", ", matchedTags)}",
                "authorFollowed" => "Вы интересуетесь творчеством этого автора",
                "editorial" => "Редакционный выбор",
                _ => "Подборка по теме каталога"
            };
            return new ScoredCandidate(work, tagScore + typeScore + authorScore + editorialScore,
                reasonCode, reason, reasonCode == "personalizedTag" ? matchedTags : []);
        })
        .OrderByDescending(item => item.Score)
        .ThenByDescending(item => item.Work.UpdatedAt)
        .ThenBy(item => item.Work.Id)
        .Take(limit)
        .ToArray();
        return new RecommendationFeedDto(
            await ToItemsAsync(scored, utcNow, cancellationToken), true, null);
    }

    public async Task<RecommendationFeedDto?> GetSimilarAsync(
        Guid workId,
        Guid? userId,
        int limit,
        CancellationToken cancellationToken = default)
    {
        limit = Math.Clamp(limit, 1, 30);
        var utcNow = DateTimeOffset.UtcNow;
        var source = await db.Set<Work>().AsNoTracking().Include(work => work.Author)
            .PubliclyVisible(db, utcNow).SingleOrDefaultAsync(work => work.Id == workId, cancellationToken);
        if (source is null) return null;
        var candidates = await VisibleCandidates(userId, utcNow)
            .Where(work => work.Id != workId)
            .ToListAsync(cancellationToken);
        var editorialPriorities = await EditorialPrioritiesAsync("home", cancellationToken);
        var scored = candidates.Select(work =>
        {
            var matchedTags = work.Tags.Where(tag => source.Tags.Contains(tag, StringComparer.Ordinal))
                .Take(3).ToArray();
            var sameGenre = work.Type == source.Type;
            var editorial = editorialPriorities.ContainsKey(work.Id);
            var score = matchedTags.Length * 10 + (sameGenre ? 3 : 0) + (editorial ? 1 : 0);
            var reasonCode = matchedTags.Length > 0 ? "sharedTag" :
                sameGenre ? "sameGenre" : editorial ? "editorial" : "coldStart";
            var reason = reasonCode switch
            {
                "sharedTag" => $"Похожая тематика: {string.Join(", ", matchedTags)}",
                "sameGenre" => $"Тот же жанр — {RussianTypeLabel(source.Type)}",
                "editorial" => "Редакционный выбор",
                _ => "Рекомендовано в каталоге"
            };
            return new ScoredCandidate(work, score, reasonCode, reason,
                reasonCode == "sharedTag" ? matchedTags : []);
        })
        .OrderByDescending(item => item.Score)
        .ThenByDescending(item => item.Work.UpdatedAt)
        .ThenBy(item => item.Work.Id)
        .Take(limit)
        .ToArray();
        return new RecommendationFeedDto(
            await ToItemsAsync(scored, utcNow, cancellationToken), userId is not null, null);
    }

    public async Task<UserWorkFeedbackDto?> SetFeedbackAsync(
        Guid userId,
        Guid workId,
        string? feedback,
        CancellationToken cancellationToken = default)
    {
        var utcNow = DateTimeOffset.UtcNow;
        if (!await PublicVisibility.IsWorkPubliclyVisibleAsync(db, workId, utcNow, cancellationToken)) return null;
        var existing = await db.Set<UserWorkFeedback>().SingleOrDefaultAsync(item =>
            item.UserId == userId && item.WorkId == workId, cancellationToken);
        if (feedback is null)
        {
            if (existing is not null) db.Remove(existing);
            await db.SaveChangesAsync(cancellationToken);
            return new UserWorkFeedbackDto(workId, null, utcNow);
        }

        if (existing is null)
        {
            existing = new UserWorkFeedback
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                WorkId = workId,
                Feedback = "notInterested",
                CreatedAt = utcNow,
                UpdatedAt = utcNow
            };
            db.Add(existing);
        }
        else if (existing.Feedback != "notInterested")
        {
            existing.Feedback = "notInterested";
            existing.UpdatedAt = utcNow;
        }

        await db.SaveChangesAsync(cancellationToken);
        return new UserWorkFeedbackDto(workId, "notInterested", existing.UpdatedAt);
    }

    public async Task<NotInterestedResponse> GetNotInterestedAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var utcNow = DateTimeOffset.UtcNow;
        var feedback = await db.Set<UserWorkFeedback>().AsNoTracking()
            .Where(item => item.UserId == userId && item.Feedback == "notInterested")
            .OrderByDescending(item => item.CreatedAt)
            .ToListAsync(cancellationToken);
        var workIds = feedback.Select(item => item.WorkId).ToArray();
        var visibleWorks = await db.Set<Work>().AsNoTracking().Include(work => work.Author)
            .Where(work => workIds.Contains(work.Id))
            .PubliclyVisible(db, utcNow)
            .ToListAsync(cancellationToken);
        var summaries = (await ToSummariesAsync(visibleWorks, utcNow, cancellationToken))
            .ToDictionary(item => item.Id);
        return new NotInterestedResponse(feedback.Select(item => new NotInterestedItemDto(
            item.WorkId,
            item.CreatedAt,
            summaries.GetValueOrDefault(item.WorkId))).ToArray());
    }

    private IQueryable<Work> VisibleCandidates(Guid? userId, DateTimeOffset utcNow)
    {
        var query = db.Set<Work>().AsNoTracking().Include(work => work.Author).PubliclyVisible(db, utcNow);
        if (userId is not null)
        {
            var uid = userId.Value;
            query = query.Where(work => !db.Set<UserWorkFeedback>().Any(item =>
                item.UserId == uid && item.WorkId == work.Id && item.Feedback == "notInterested"));
        }

        return query;
    }

    private async Task<RecommendationFeedDto> ColdStartFeed(
        IReadOnlyCollection<Work> candidates,
        IReadOnlyDictionary<Guid, int> editorialPriorities,
        int limit,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken)
    {
        var selected = candidates.Select(work => new ScoredCandidate(
                work,
                0,
                editorialPriorities.ContainsKey(work.Id) ? "editorial" : "coldStart",
                editorialPriorities.ContainsKey(work.Id) ? "Редакционный выбор" : "Подборка по теме каталога",
                []))
            .OrderBy(item => editorialPriorities.ContainsKey(item.Work.Id) ? 0 : 1)
            .ThenBy(item => editorialPriorities.GetValueOrDefault(item.Work.Id, int.MaxValue))
            .ThenByDescending(item => item.Work.UpdatedAt)
            .ThenBy(item => item.Work.Id)
            .Take(limit)
            .ToArray();
        return new RecommendationFeedDto(await ToItemsAsync(selected, utcNow, cancellationToken), false, ColdStartReason);
    }

    private async Task<PreferenceSnapshot> LoadPreferencesAsync(Guid userId, CancellationToken cancellationToken)
    {
        var snapshot = new PreferenceSnapshot();
        var library = await db.Set<LibraryEntry>().AsNoTracking().Include(item => item.Work)
            .Where(item => item.UserId == userId).ToListAsync(cancellationToken);
        foreach (var entry in library)
            snapshot.Add(entry.Work, entry.IsFavorite ? 3 : 2);
        var completed = await (
            from completion in db.Set<UserWorkCompletion>().AsNoTracking()
            where completion.UserId == userId
            join work in db.Set<Work>().AsNoTracking() on completion.WorkId equals work.Id
            select work).ToListAsync(cancellationToken);
        foreach (var work in completed) snapshot.Add(work, 3);
        var visited = await (
            from visit in db.Set<UserBlockVisit>().AsNoTracking()
            where visit.UserId == userId
            join part in db.Set<WorkPart>().AsNoTracking() on visit.WorkPartId equals part.Id
            join work in db.Set<Work>().AsNoTracking() on part.WorkId equals work.Id
            select work).Distinct().ToListAsync(cancellationToken);
        foreach (var work in visited) snapshot.Add(work, 1);
        var subscriptions = await db.Set<AuthorSubscription>().AsNoTracking()
            .Where(item => item.UserId == userId).Select(item => item.AuthorId).ToListAsync(cancellationToken);
        foreach (var authorId in subscriptions) snapshot.AddAuthor(authorId, 4);
        return snapshot;
    }

    private async Task<Dictionary<Guid, int>> EditorialPrioritiesAsync(
        string shelfKey,
        CancellationToken cancellationToken)
    {
        return await db.Set<EditorialPick>().AsNoTracking()
            .Where(item => item.ShelfKey == shelfKey && item.IsActive)
            .ToDictionaryAsync(item => item.WorkId, item => item.Priority, cancellationToken);
    }

    private async Task<RecommendationItemDto[]> ToItemsAsync(
        IReadOnlyCollection<ScoredCandidate> candidates,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken)
    {
        var summaries = (await ToSummariesAsync(candidates.Select(item => item.Work).ToArray(), utcNow, cancellationToken))
            .ToDictionary(item => item.Id);
        return candidates.Select(item => new RecommendationItemDto(
            summaries[item.Work.Id], item.Reason, item.ReasonCode, item.MatchedTags)).ToArray();
    }

    private async Task<WorkSummaryDto[]> ToSummariesAsync(
        IReadOnlyCollection<Work> works,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken)
    {
        if (works.Count == 0) return [];
        var workIds = works.Select(work => work.Id).ToArray();
        var partCounts = await db.Set<WorkPart>().AsNoTracking()
            .Where(part => workIds.Contains(part.WorkId))
            .PubliclyVisibleParts(db, utcNow)
            .GroupBy(part => part.WorkId)
            .Select(group => new { WorkId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.WorkId, item => item.Count, cancellationToken);
        return works.Select(work => PublicCatalogService.ToSummary(
            work, utcNow, partCounts.GetValueOrDefault(work.Id))).ToArray();
    }

    private static string RussianTypeLabel(WorkType type) => type switch
    {
        WorkType.Poem => "стихотворения",
        WorkType.LongPoem => "поэмы",
        WorkType.Prose => "проза",
        WorkType.Collection => "сборники",
        WorkType.Book => "книги",
        _ => "произведения"
    };

    private sealed record ScoredCandidate(
        Work Work,
        double Score,
        string ReasonCode,
        string Reason,
        string[] MatchedTags);

    private sealed class PreferenceSnapshot
    {
        public Dictionary<string, double> TagWeights { get; } = new(StringComparer.Ordinal);
        public Dictionary<WorkType, double> TypeWeights { get; } = new();
        public Dictionary<Guid, double> AuthorWeights { get; } = new();
        public bool HasSignals { get; private set; }

        public void Add(Work work, double weight)
        {
            HasSignals = true;
            foreach (var tag in work.Tags) TagWeights[tag] = TagWeights.GetValueOrDefault(tag) + weight;
            TypeWeights[work.Type] = TypeWeights.GetValueOrDefault(work.Type) + weight;
            AddAuthor(work.AuthorId, weight);
        }

        public void AddAuthor(Guid authorId, double weight)
        {
            HasSignals = true;
            AuthorWeights[authorId] = AuthorWeights.GetValueOrDefault(authorId) + weight;
        }
    }
}
