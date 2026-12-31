using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Catalog.Domain;
using Memorial.Api.Modules.Moderation.Domain;
using Memorial.Api.Modules.Moderation.Domain.Copyright;
using Microsoft.EntityFrameworkCore;

namespace Memorial.Api.Modules.Publishing.Application;

public sealed record DeletionRuleContext(
    StudioActor Actor,
    Work Work,
    string TargetKind,
    string Mode,
    Guid? TargetId = null);

public interface IDeletionRule
{
    Task<string?> CheckAsync(DeletionRuleContext context, CancellationToken cancellationToken = default);
}

public sealed record DeletionGuardResult(string? Code, string? Reason)
{
    public bool Allowed => Code is null;
}

public interface IDeletionGuard
{
    Task<DeletionGuardResult> CheckDeleteAsync(
        StudioActor actor,
        Work work,
        string targetKind,
        string mode,
        CancellationToken cancellationToken = default,
        Guid? targetId = null);
}

public sealed class DeletionGuard(
    IStudioAuthorization authorization,
    IEnumerable<IDeletionRule> rules) : IDeletionGuard
{
    public async Task<DeletionGuardResult> CheckDeleteAsync(
        StudioActor actor,
        Work work,
        string targetKind,
        string mode,
        CancellationToken cancellationToken = default,
        Guid? targetId = null)
    {
        var ownershipError = authorization.DeleteDenialCode(actor, work);
        if (ownershipError is not null) return new DeletionGuardResult(ownershipError, "Недостаточно прав для удаления.");
        foreach (var rule in rules)
        {
            var code = await rule.CheckAsync(new DeletionRuleContext(actor, work, targetKind, mode, targetId), cancellationToken);
            if (code is not null) return new DeletionGuardResult(code, "Удаление сейчас заблокировано.");
        }

        return new DeletionGuardResult(null, null);
    }
}

public sealed class ActiveReviewDeletionRule : IDeletionRule
{
    public Task<string?> CheckAsync(DeletionRuleContext context, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(!context.Actor.IsAdmin && context.Work.IsSubmittedForReview
            ? "active_review_lock"
            : null);
    }
}

public sealed class MoratoriumDeletionRule(MemorialDbContext db) : IDeletionRule
{
    public async Task<string?> CheckAsync(DeletionRuleContext context, CancellationToken cancellationToken = default)
    {
        if (context.Actor.IsAdmin) return null;
        var now = DateTimeOffset.UtcNow;
        var targetType = context.TargetKind == "part" ? "part" : "work";
        var targetId = context.TargetId ?? context.Work.Id;
        return await db.Set<Moratorium>().AsNoTracking().AnyAsync(item =>
            item.TargetType == targetType && item.TargetId == targetId && item.LiftedAt == null &&
            item.ExpiredProcessedAt == null && (item.IsIndefinite || (item.EndsAt != null && item.EndsAt > now)), cancellationToken)
            ? "moratorium_active"
            : null;
    }
}

public sealed class CopyrightAndLegalHoldDeletionRule(MemorialDbContext db) : IDeletionRule
{
    public async Task<string?> CheckAsync(DeletionRuleContext context, CancellationToken cancellationToken = default)
    {
        if (!context.TargetKind.Equals("work", StringComparison.OrdinalIgnoreCase) &&
            !context.TargetKind.Equals("part", StringComparison.OrdinalIgnoreCase)) return null;
        var targetType = context.TargetKind.ToLowerInvariant();
        var targetId = context.TargetId ?? context.Work.Id;
        var hasLegalHold = await db.Set<LegalHold>().AsNoTracking().AnyAsync(item =>
            item.LiftedAt == null &&
            ((item.TargetType == targetType && item.TargetId == targetId) ||
             (targetType == "part" && item.TargetType == "work" && item.TargetId == context.Work.Id)), cancellationToken);
        if (hasLegalHold) return "legal_hold_active";
        if (context.Actor.IsAdmin) return null;

        return await db.Set<CaseTarget>().AsNoTracking().AnyAsync(item =>
            (item.Action == CaseTargetAction.TemporarilyDisabled || item.Action == CaseTargetAction.Disabled) &&
            ((item.TargetType == targetType && item.TargetId == targetId) ||
             (targetType == "part" && item.TargetType == "work" && item.TargetId == context.Work.Id)), cancellationToken)
            ? "copyright_restriction_active"
            : null;
    }
}

public sealed class SoldCopiesDeletionRule : IDeletionRule
{
    public Task<string?> CheckAsync(DeletionRuleContext context, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(!context.Actor.IsAdmin && context.Mode == "hard" && context.Work.HasSoldCopies
            ? "sold_copies_restricted"
            : null);
    }
}
