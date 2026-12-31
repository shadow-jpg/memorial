using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Catalog.Domain;
using Memorial.Api.Modules.Moderation.Domain;
using Memorial.Api.Modules.Moderation.Domain.Copyright;
using Microsoft.EntityFrameworkCore;

namespace Memorial.Api.Modules.Catalog.Application;

public static class PublicVisibility
{
    public static IQueryable<Work> BasePubliclyVisible(
        this IQueryable<Work> source,
        MemorialDbContext db,
        DateTimeOffset utcNow)
    {
        return source.Where(work =>
            work.Status == WorkStatus.Published &&
            work.ModerationStatus == ModerationStatus.Approved &&
            work.DeletedAt == null &&
            work.PublishedAt != null &&
            work.PublishedAt <= utcNow &&
            !db.Set<Moratorium>().Any(moratorium =>
                moratorium.TargetType == "work" &&
                moratorium.TargetId == work.Id &&
                moratorium.LiftedAt == null &&
                moratorium.ExpiredProcessedAt == null &&
                (moratorium.IsIndefinite ||
                 (moratorium.EndsAt != null && moratorium.EndsAt > utcNow))) &&
            !db.Set<LegalHold>().Any(hold =>
                hold.TargetType == "work" && hold.TargetId == work.Id && hold.LiftedAt == null) &&
            !db.Set<CaseTarget>().Any(target =>
                target.TargetType == "work" && target.TargetId == work.Id &&
                (target.Action == CaseTargetAction.TemporarilyDisabled || target.Action == CaseTargetAction.Disabled)));
    }

    public static IQueryable<Work> PubliclyVisible(
        this IQueryable<Work> source,
        MemorialDbContext db,
        DateTimeOffset utcNow)
    {
        return source.BasePubliclyVisible(db, utcNow).Where(work => work.IsSearchIndexVisible);
    }

    public static IQueryable<WorkPart> PubliclyVisibleParts(
        this IQueryable<WorkPart> source,
        MemorialDbContext db)
    {
        return source.PubliclyVisibleParts(db, DateTimeOffset.UtcNow);
    }

    public static IQueryable<WorkPart> PubliclyVisibleParts(
        this IQueryable<WorkPart> source,
        MemorialDbContext db,
        DateTimeOffset utcNow)
    {
        return source.Where(part =>
            part.DeletedAt == null &&
            part.CurrentPublishedVersionId != null &&
            db.Set<WorkVersion>().Any(version =>
                version.Id == part.CurrentPublishedVersionId &&
                version.WorkPartId == part.Id &&
                version.WorkId == part.WorkId &&
                !version.IsDraft) &&
            !db.Set<Moratorium>().Any(moratorium =>
                moratorium.TargetType == "part" &&
                moratorium.TargetId == part.Id &&
                moratorium.LiftedAt == null &&
                moratorium.ExpiredProcessedAt == null &&
                (moratorium.IsIndefinite ||
                 (moratorium.EndsAt != null && moratorium.EndsAt > utcNow))) &&
            !db.Set<LegalHold>().Any(hold =>
                hold.TargetType == "part" && hold.TargetId == part.Id && hold.LiftedAt == null) &&
            !db.Set<CaseTarget>().Any(target =>
                target.TargetType == "part" && target.TargetId == part.Id &&
                (target.Action == CaseTargetAction.TemporarilyDisabled || target.Action == CaseTargetAction.Disabled)) &&
            db.Set<Work>().PubliclyVisible(db, utcNow).Any(work => work.Id == part.WorkId));
    }

    public static IQueryable<Work> PubliclyReadable(
        this IQueryable<Work> source,
        MemorialDbContext db,
        DateTimeOffset utcNow)
    {
        return source.PubliclyVisible(db, utcNow).Where(work =>
            work.AccessModel == AccessModel.Free &&
            work.RightsStatus == RightsStatus.Confirmed &&
            work.HasPublicText &&
            work.AnonymousAccessAllowed);
    }

    public static Task<bool> IsWorkPubliclyVisibleAsync(
        MemorialDbContext db,
        Guid workId,
        DateTimeOffset utcNow,
        CancellationToken ct = default)
    {
        return db.Set<Work>().PubliclyVisible(db, utcNow).AnyAsync(work => work.Id == workId, ct);
    }

    public static Task<bool> IsPartPubliclyVisibleAsync(
        MemorialDbContext db,
        Guid workId,
        Guid partId,
        DateTimeOffset utcNow,
        CancellationToken ct = default)
    {
        return db.Set<WorkPart>().PubliclyVisibleParts(db, utcNow)
            .AnyAsync(part => part.Id == partId && part.WorkId == workId, ct);
    }

    public static bool HasPublicMetadata(Work work, DateTimeOffset utcNow)
    {
        return work.Status == WorkStatus.Published &&
               work.ModerationStatus == ModerationStatus.Approved &&
               work.DeletedAt == null &&
               work.PublishedAt != null &&
               work.PublishedAt <= utcNow &&
               work.IsSearchIndexVisible;
    }

    public static bool HasPublicReadableText(Work work, DateTimeOffset utcNow)
    {
        return HasPublicMetadata(work, utcNow) &&
               work.AccessModel == AccessModel.Free &&
               work.RightsStatus == RightsStatus.Confirmed &&
               work.HasPublicText &&
               work.AnonymousAccessAllowed;
    }
}
