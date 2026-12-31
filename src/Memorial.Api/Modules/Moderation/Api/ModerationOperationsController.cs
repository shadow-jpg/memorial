using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Archive.Domain;
using Memorial.Api.Modules.Catalog.Domain;
using Memorial.Api.Modules.Identity.Application;
using Memorial.Api.Modules.Moderation.Application;
using Memorial.Api.Modules.Moderation.Domain;
using Memorial.Api.Shared.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Memorial.Api.Modules.Moderation.Api;

[ApiController]
[Authorize(Policy = AuthorizationPolicies.ModerationPolicy)]
[Route("api/v1/moderation")]
public sealed class ModerationOperationsController(MemorialDbContext db) : ControllerBase
{
    [HttpGet("reputation/{userId:guid}")]
    public async Task<ActionResult<UserReputationDto>> Reputation(Guid userId, CancellationToken cancellationToken)
    {
        var confirmed = await db.Set<UserReputationLedgerEntry>().AsNoTracking().CountAsync(
            item => item.UserId == userId && !item.Reversed && item.Delta > 0, cancellationToken);
        var overturned = await db.Set<UserReputationLedgerEntry>().AsNoTracking().CountAsync(
            item => item.UserId == userId && item.Reversed, cancellationToken);
        var appeals = await db.Set<ModerationAppeal>().AsNoTracking().CountAsync(
            item => item.AppellantUserId == userId && item.Status != "pending", cancellationToken);
        return Ok(new UserReputationDto(userId, confirmed, overturned, appeals,
            "Внутренний уровень учитывает только проверяемые действия и не является публичным рейтингом; страна, язык, VPN, инвалидность и другие личные характеристики не используются."));
    }

    [HttpGet("metrics")]
    public async Task<ActionResult<ModerationMetricsDto>> Metrics(CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var pendingSubmissions = await db.Set<Work>().AsNoTracking().CountAsync(item => item.IsSubmittedForReview,
            cancellationToken);
        var pendingMemoryBook = await db.Set<MemoryBookEntry>().AsNoTracking().CountAsync(item => item.Status == "pending",
            cancellationToken);
        var pendingAppeals = await db.Set<ModerationAppeal>().AsNoTracking().CountAsync(item => item.Status == "pending",
            cancellationToken);
        var decisions = await db.Set<AuditEvent>().AsNoTracking()
            .Where(item => item.TargetKind == "work" &&
                           (item.Action == "submission_approved" || item.Action == "submission_rejected"))
            .OrderByDescending(item => item.OccurredAt).Take(1000)
            .Select(item => new { item.TargetId, item.OccurredAt }).ToListAsync(cancellationToken);
        var workIds = decisions.Select(item => item.TargetId).Distinct().ToArray();
        var submissions = await db.Set<Work>().AsNoTracking().Where(item => workIds.Contains(item.Id))
            .Select(item => new { item.Id, item.LastSubmittedAt }).ToListAsync(cancellationToken);
        var submittedByWork = submissions.Where(item => item.LastSubmittedAt is not null)
            .GroupBy(item => item.Id).ToDictionary(group => group.Key, group => group.First().LastSubmittedAt!.Value);
        var durations = decisions.Where(item => submittedByWork.ContainsKey(item.TargetId))
            .Select(item => Math.Max(0, (item.OccurredAt - submittedByWork[item.TargetId]).TotalHours))
            .Where(double.IsFinite).ToArray();
        var appealCounts = await db.Set<ModerationAppeal>().AsNoTracking().Where(item => item.Status != "pending")
            .GroupBy(item => item.Status).Select(group => new { Status = group.Key, Count = group.Count() })
            .ToListAsync(cancellationToken);
        var accepted = appealCounts.SingleOrDefault(item => item.Status == "accepted")?.Count ?? 0;
        var rejected = appealCounts.SingleOrDefault(item => item.Status == "rejected")?.Count ?? 0;
        var appealSample = accepted + rejected;
        double? median = null;
        double? p95 = null;
        if (durations.Length > 0) (median, p95) = ModerationStats.ComputeMedianAndP95(durations);
        return Ok(new ModerationMetricsDto(now, pendingSubmissions + pendingMemoryBook + pendingAppeals,
            pendingSubmissions, pendingMemoryBook, pendingAppeals, median, p95,
            appealSample == 0 ? null : (double)accepted / appealSample, durations.Length, appealSample,
            "Очередь включает заявки на публикацию, книгу памяти и апелляции на моратории. Доля отменённых апелляций не является полной частотой ошибок."));
    }
}
