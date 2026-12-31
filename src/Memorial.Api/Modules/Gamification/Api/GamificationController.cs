using System.Security.Claims;
using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Archive.Domain;
using Memorial.Api.Modules.Catalog.Application;
using Memorial.Api.Modules.Catalog.Domain;
using Memorial.Api.Modules.Gamification.Application;
using Memorial.Api.Modules.Gamification.Domain;
using Memorial.Api.Modules.Identity.Application;
using Memorial.Api.Modules.Reading.Api;
using Memorial.Api.Modules.Recommendations.Domain;
using Memorial.Api.Shared.Api;
using Memorial.Api.Shared.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Memorial.Api.Modules.Gamification.Api;

[ApiController]
[Authorize]
[PrivateNoStore]
[Route("api/v1/gamification")]
public sealed class GamificationController(
    MemorialDbContext db,
    IAchievementEngine achievementEngine,
    IPurchaseService purchases) : ControllerBase
{
    [HttpGet("me")]
    public async Task<ActionResult<GamificationMeDto>> Me(CancellationToken cancellationToken)
    {
        var userId = CurrentUserId();
        var settings = await db.Set<UserGamificationSettings>().AsNoTracking()
            .SingleOrDefaultAsync(item => item.UserId == userId, cancellationToken);
        var settingsDto = new GamificationSettingsDto(settings?.AchievementsEnabled ?? true, settings?.ShowPublic ?? false);
        if (settingsDto.AchievementsEnabled)
            await achievementEngine.EvaluateUserAsync(userId, cancellationToken);
        var metrics = await UserMetricsLoader.LoadAsync(db, userId, cancellationToken);
        var totals = new GamificationTotalsDto(
            Math.Round(metrics.TotalActiveSeconds / 3600d, 2, MidpointRounding.AwayFromZero),
            metrics.CompletedWorksCount,
            metrics.DistinctPurchasedWorks,
            metrics.DistinctSupportedAuthors,
            metrics.ReadAuthors);
        var readingMap = metrics.CompletedWorks.GroupBy(item => item.Type)
            .OrderBy(group => group.Key)
            .Select(group => new ReadingMapItemDto(RussianTypeLabel(group.Key), group.Count()))
            .ToArray();
        if (!settingsDto.AchievementsEnabled)
            return Ok(new GamificationMeDto(settingsDto, totals, [], readingMap));

        var definitions = AchievementRuleEvaluator.SortDefinitions(
            await db.Set<AchievementDefinition>().AsNoTracking().ToListAsync(cancellationToken));
        var earned = await db.Set<UserAchievement>().AsNoTracking()
            .Where(item => item.UserId == userId)
            .ToDictionaryAsync(item => item.AchievementDefinitionId, item => item.EarnedAt, cancellationToken);
        var achievements = definitions.Select(definition =>
        {
            var evaluation = AchievementRuleEvaluator.Evaluate(definition, metrics);
            var hasEarned = earned.TryGetValue(definition.Id, out var earnedAt);
            return new AchievementDto(
                definition.Code,
                definition.Name,
                definition.Description,
                definition.Category,
                evaluation.Milestone,
                evaluation.Progress,
                definition.UnitLabel,
                hasEarned,
                hasEarned ? earnedAt : null,
                definition.Version);
        }).ToArray();
        return Ok(new GamificationMeDto(settingsDto, totals, achievements, readingMap));
    }

    [HttpPut("settings")]
    public async Task<ActionResult<GamificationSettingsDto>> UpdateSettings(
        UpdateGamificationSettingsRequest request,
        CancellationToken cancellationToken)
    {
        var userId = CurrentUserId();
        var settings = await db.Set<UserGamificationSettings>()
            .SingleOrDefaultAsync(item => item.UserId == userId, cancellationToken);
        if (settings is null)
        {
            settings = new UserGamificationSettings { UserId = userId };
            db.Add(settings);
        }

        if (request.AchievementsEnabled is not null) settings.AchievementsEnabled = request.AchievementsEnabled.Value;
        if (request.ShowPublic is not null) settings.ShowPublic = request.ShowPublic.Value;
        settings.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        if (settings.AchievementsEnabled)
            await achievementEngine.EvaluateUserAsync(userId, cancellationToken);
        return Ok(new GamificationSettingsDto(settings.AchievementsEnabled, settings.ShowPublic));
    }

    [Authorize(Policy = AuthorizationPolicies.AdminOnly)]
    [HttpPost("purchases")]
    public async Task<ActionResult<PurchaseRecordDto>> RegisterPurchase(
        RegisterPurchaseRequest request,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(request.UserId, out var userId) || !Guid.TryParse(request.WorkId, out var workId))
            return ApiProblem.Create(400, "invalid_purchase_target", "userId и workId должны быть GUID.");
        var record = await purchases.RegisterPurchaseAsync(
            userId, workId, "admin-record", request.IdempotencyKey, CurrentUserId(), cancellationToken);
        if (record is null)
            return ApiProblem.Create(404, "purchase_target_not_found", "Пользователь или произведение не найдены.");
        AuditEventWriter.Add(db, CurrentUserId(), MemorialRoles.Admin, "purchase.recorded", "purchase", record.Id);
        await db.SaveChangesAsync(cancellationToken);
        await achievementEngine.EvaluateUserAsync(record.UserId, cancellationToken);
        return Ok(ToDto(record));
    }

    [Authorize(Policy = AuthorizationPolicies.AdminOnly)]
    [HttpPost("purchases/{purchaseId:guid}/refund")]
    public async Task<ActionResult<RefundPurchaseResponse>> RefundPurchase(
        Guid purchaseId,
        [FromBody] RefundPurchaseRequest? request = null,
        CancellationToken cancellationToken = default)
    {
        var record = await purchases.RefundPurchaseAsync(purchaseId, cancellationToken);
        if (record is null)
            return ApiProblem.Create(404, "purchase_not_found", "Покупка не найдена.");
        AuditEventWriter.Add(db, CurrentUserId(), MemorialRoles.Admin, "purchase.refunded", "purchase", record.Id);
        await db.SaveChangesAsync(cancellationToken);
        await achievementEngine.EvaluateUserAsync(record.UserId, cancellationToken);
        return Ok(new RefundPurchaseResponse(record.Id, true, record.RefundedAt));
    }

    [HttpPost("memorial/activity")]
    public async Task<ActionResult<MemorialActivityResultDto>> MemorialActivity(
        MemorialActivityRequest request,
        CancellationToken cancellationToken)
    {
        if (request.Events is null || request.Events.Count is 0 or > 50)
            return ApiProblem.Create(400, "invalid_memorial_activity_batch", "Передайте от 1 до 50 событий.");
        var userId = CurrentUserId();
        var existing = await db.Set<UserMemorialExploration>().AsNoTracking()
            .Where(item => item.UserId == userId)
            .Select(item => new { item.Kind, item.TargetKey })
            .ToListAsync(cancellationToken);
        var seen = existing.Select(item => Key(item.Kind, item.TargetKey)).ToHashSet(StringComparer.Ordinal);
        var chronologyIds = ValidGuids(request.Events, "chronologyOpened");
        var knownChronologyIds = (await db.Set<ChronologyEvent>().AsNoTracking()
            .Where(item => chronologyIds.Contains(item.Id)).Select(item => item.Id)
            .ToListAsync(cancellationToken)).ToHashSet();
        var collectionIds = ValidGuids(request.Events, "collectionItemViewed");
        var knownCollectionIds = (await db.Set<EditorialPick>().AsNoTracking()
            .Where(item => item.ShelfKey == "memorial-collection" && item.IsActive && collectionIds.Contains(item.WorkId))
            .Select(item => item.WorkId).ToListAsync(cancellationToken)).ToHashSet();
        var sourceWorkIds = ValidGuids(request.Events, "sourceOpened");
        var knownSourceWorkIds = (await db.Set<Work>().AsNoTracking()
            .Where(item => item.IsMemorial && sourceWorkIds.Contains(item.Id)).Select(item => item.Id)
            .ToListAsync(cancellationToken)).ToHashSet();
        var sourceUrls = request.Events
            .Where(item => item.Kind == "sourceOpened" && !string.IsNullOrWhiteSpace(item.TargetId))
            .Select(item => item.TargetId!.Trim()).Where(item => item.Length <= 200)
            .Distinct(StringComparer.Ordinal).ToArray();
        var chronologyUrls = await db.Set<ChronologyEvent>().AsNoTracking()
            .Where(item => sourceUrls.Contains(item.SourceUrl)).Select(item => item.SourceUrl)
            .ToListAsync(cancellationToken);
        var workUrls = await db.Set<Work>().AsNoTracking()
            .Where(item => item.IsMemorial && item.SourceUrl != null && sourceUrls.Contains(item.SourceUrl))
            .Select(item => item.SourceUrl!).ToListAsync(cancellationToken);
        var knownSourceUrls = chronologyUrls.Concat(workUrls).ToHashSet(StringComparer.Ordinal);
        var acceptedCount = 0;
        var duplicateOrInvalidCount = 0;
        var utcNow = DateTimeOffset.UtcNow;
        foreach (var item in request.Events)
        {
            var (kind, targetKey) = Validate(item, knownChronologyIds, knownCollectionIds,
                knownSourceWorkIds, knownSourceUrls);
            if (kind is null || targetKey is null || targetKey.Length > 200 || !seen.Add(Key(kind, targetKey)))
            {
                duplicateOrInvalidCount++;
                continue;
            }

            db.Add(new UserMemorialExploration
            {
                UserId = userId,
                Kind = kind,
                TargetKey = targetKey,
                FirstOpenedAt = utcNow
            });
            acceptedCount++;
        }

        await db.SaveChangesAsync(cancellationToken);
        await achievementEngine.EvaluateUserAsync(userId, cancellationToken);
        var chronologyCount = await db.Set<UserMemorialExploration>().AsNoTracking()
            .CountAsync(item => item.UserId == userId && item.Kind == "chronology", cancellationToken);
        var sourceCount = await db.Set<UserMemorialExploration>().AsNoTracking()
            .CountAsync(item => item.UserId == userId && item.Kind == "source", cancellationToken);
        return Ok(new MemorialActivityResultDto(acceptedCount, duplicateOrInvalidCount, chronologyCount, sourceCount));
    }

    [AllowAnonymous]
    [HttpGet("memorial/collection")]
    public async Task<ActionResult<MemorialCollectionResponse>> MemorialCollection(CancellationToken cancellationToken)
    {
        var utcNow = DateTimeOffset.UtcNow;
        var workIds = await db.Set<EditorialPick>().AsNoTracking()
            .Where(item => item.ShelfKey == "memorial-collection" && item.IsActive)
            .OrderBy(item => item.Priority).ThenBy(item => item.WorkId).Take(3)
            .Select(item => item.WorkId).ToListAsync(cancellationToken);
        var works = await db.Set<Work>().AsNoTracking().Include(work => work.Author)
            .Where(work => workIds.Contains(work.Id)).PubliclyVisible(db, utcNow)
            .ToListAsync(cancellationToken);
        var visibleIds = works.Select(work => work.Id).ToArray();
        var partCounts = await db.Set<WorkPart>().AsNoTracking()
            .Where(part => visibleIds.Contains(part.WorkId)).PubliclyVisibleParts(db, utcNow)
            .GroupBy(part => part.WorkId).Select(group => new { WorkId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.WorkId, item => item.Count, cancellationToken);
        var summaries = works.ToDictionary(work => work.Id, work =>
            PublicCatalogService.ToSummary(work, utcNow, partCounts.GetValueOrDefault(work.Id)));
        return Ok(new MemorialCollectionResponse(workIds.Where(summaries.ContainsKey)
            .Select(workId => new MemorialCollectionItemDto(workId, summaries[workId])).ToArray()));
    }

    private static (string? Kind, string? TargetKey) Validate(
        MemorialActivityItemDto item,
        HashSet<Guid> chronologyIds,
        HashSet<Guid> collectionIds,
        HashSet<Guid> sourceWorkIds,
        HashSet<string> sourceUrls)
    {
        var target = item.TargetId?.Trim();
        if (string.IsNullOrWhiteSpace(target) || target.Length > 200) return (null, null);
        switch (item.Kind)
        {
            case "chronologyOpened" when Guid.TryParse(target, out var id) && chronologyIds.Contains(id):
                return ("chronology", id.ToString("N"));
            case "collectionItemViewed" when Guid.TryParse(target, out var id) && collectionIds.Contains(id):
                return ("collectionItem", id.ToString("N"));
            case "sourceOpened" when Guid.TryParse(target, out var id) && sourceWorkIds.Contains(id):
                return ("source", $"work:{id:N}");
            case "sourceOpened" when sourceUrls.Contains(target):
                return ("source", $"url:{target}");
            default:
                return (null, null);
        }
    }

    private static Guid[] ValidGuids(IEnumerable<MemorialActivityItemDto> events, string kind) => events
        .Where(item => item.Kind == kind)
        .Select(item => Guid.TryParse(item.TargetId?.Trim(), out var id) ? id : Guid.Empty)
        .Where(id => id != Guid.Empty).Distinct().ToArray();

    private static string Key(string kind, string targetKey) => $"{kind}|{targetKey}";

    private static PurchaseRecordDto ToDto(PurchaseRecord record) => new(
        record.Id, record.UserId, record.WorkId, record.AuthorId, record.PurchasedAt, record.RefundedAt);

    private static string RussianTypeLabel(WorkType type) => type switch
    {
        WorkType.Poem => "Стихотворения",
        WorkType.LongPoem => "Поэмы",
        WorkType.Prose => "Проза",
        WorkType.Collection => "Сборники",
        WorkType.Book => "Книги",
        _ => "Произведения"
    };

    private Guid CurrentUserId() => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
}
