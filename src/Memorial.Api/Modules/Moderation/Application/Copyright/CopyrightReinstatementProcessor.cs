using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Catalog.Application;
using Memorial.Api.Modules.Moderation.Domain;
using Memorial.Api.Modules.Moderation.Domain.Copyright;
using Memorial.Api.Shared.Domain;
using Microsoft.EntityFrameworkCore;

namespace Memorial.Api.Modules.Moderation.Application.Copyright;

public interface ICopyrightReinstatementProcessor
{
    Task<int> ProcessDueReinstatementsAsync(DateTimeOffset utcNow, CancellationToken ct = default);
}

public sealed class CopyrightReinstatementProcessor(
    MemorialDbContext db,
    IWorkVisibilityIndexRebuilder indexRebuilder,
    CopyrightNotificationService notifications,
    ILogger<CopyrightReinstatementProcessor> logger) : ICopyrightReinstatementProcessor
{
    public async Task<int> ProcessDueReinstatementsAsync(DateTimeOffset utcNow, CancellationToken ct = default)
    {
        utcNow = utcNow.ToUniversalTime();
        var candidateIds = await db.Set<CounterNotice>().AsNoTracking()
            .Where(x => (x.Status == CounterNoticeStatus.Forwarded ||
                         x.Status == CounterNoticeStatus.ReinstatementScheduled ||
                         x.Status == CounterNoticeStatus.CourtActionReported) &&
                        x.EarliestReinstatementDate != null && x.EarliestReinstatementDate <= utcNow)
            .Join(db.Set<CopyrightCase>().AsNoTracking().Where(x => x.JurisdictionProfile == "dmca"),
                notice => notice.CaseId, item => item.Id, (notice, _) => notice.Id)
            .ToListAsync(ct);
        var completed = 0;
        foreach (var counterNoticeId in candidateIds)
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            try
            {
                var notice = await db.Set<CounterNotice>().SingleOrDefaultAsync(x => x.Id == counterNoticeId, ct);
                if (notice is null) continue;
                var item = await db.Set<CopyrightCase>().SingleAsync(x => x.Id == notice.CaseId, ct);
                if (await db.Set<CourtAction>().AnyAsync(x => x.CaseId == item.Id && x.ResolvedAt == null, ct))
                    continue;
                notice.Status = CounterNoticeStatus.ReinstatementScheduled;
                var targets = await db.Set<CaseTarget>().Where(x => x.CaseId == item.Id).ToListAsync(ct);
                var linkedIds = targets.Where(x => x.LinkedMoratoriumId != null)
                    .Select(x => x.LinkedMoratoriumId!.Value).Distinct().ToArray();
                var linked = await db.Set<Moratorium>().Where(x => linkedIds.Contains(x.Id)).ToListAsync(ct);
                foreach (var target in targets) target.Action = CaseTargetAction.Reinstated;
                foreach (var moratorium in linked.Where(x => x.LiftedAt == null))
                {
                    moratorium.LiftedAt = utcNow;
                    moratorium.LiftReason = "Автовосстановление по окну counter-notice";
                    db.Add(new MoratoriumHistoryEntry
                    {
                        Id = Guid.NewGuid(),
                        MoratoriumId = moratorium.Id,
                        EventType = "lifted",
                        ActorUserId = null,
                        OccurredAt = utcNow,
                        ReasonCode = moratorium.ReasonCode,
                        Note = "Завершение окна counter-notice",
                        OldEndsAt = moratorium.EndsAt,
                        NewEndsAt = moratorium.EndsAt,
                        IsIndefinite = moratorium.IsIndefinite
                    });
                }

                await db.SaveChangesAsync(ct);
                foreach (var workId in targets.Select(x => x.WorkId).Distinct())
                    await indexRebuilder.RebuildWorkIndexAsync(workId, utcNow, ct);
                var allVisible = true;
                foreach (var target in targets)
                {
                    var visible = target.TargetType == "part"
                        ? await PublicVisibility.IsPartPubliclyVisibleAsync(db, target.WorkId, target.TargetId, utcNow, ct)
                        : await PublicVisibility.IsWorkPubliclyVisibleAsync(db, target.WorkId, utcNow, ct);
                    if (!visible)
                    {
                        allVisible = false;
                        break;
                    }
                }

                if (allVisible)
                {
                    notice.Status = CounterNoticeStatus.Completed;
                    item.Resolution = CaseResolution.Reinstated;
                    item.CaseStatus = CaseStatus.Closed;
                    item.TargetAction = CaseTargetAction.Reinstated;
                    item.UpdatedAt = utcNow;
                    var caseEvent = new CaseEvent
                    {
                        Id = Guid.NewGuid(),
                        CaseId = item.Id,
                        EventType = "reinstated",
                        PublicSummary = "Доступ к материалу восстановлен после окна возражения",
                        ActorUserId = null,
                        CreatedAt = utcNow
                    };
                    db.Add(caseEvent);
                    AuditEventWriter.Add(db, null, "system", "copyright.reinstated", "copyright_case", item.Id, null, utcNow);
                    await notifications.NotifyPartiesAsync(item, $"Доступ восстановлен по делу {item.PublicCaseNumber}",
                        "Окно возражения завершено. Доступ к материалу восстановлен; независимые ограничения проверены.",
                        $"reinstated:{caseEvent.Id}", utcNow, ct);
                    completed++;
                }
                else
                {
                    item.UpdatedAt = utcNow;
                }

                await db.SaveChangesAsync(ct);
                await transaction.CommitAsync(ct);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                await transaction.RollbackAsync(ct);
                logger.LogWarning("Copyright reinstatement failed for {CounterNoticeId}: {ExceptionType}",
                    counterNoticeId, exception.GetType().Name);
            }
        }

        return completed;
    }
}
