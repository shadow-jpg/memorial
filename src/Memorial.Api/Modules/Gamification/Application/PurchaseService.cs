using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Catalog.Domain;
using Memorial.Api.Modules.Gamification.Domain;
using Memorial.Api.Modules.Identity.Domain;
using Memorial.Api.Modules.Reading.Application;
using Memorial.Api.Modules.Reading.Domain;
using Microsoft.EntityFrameworkCore;

namespace Memorial.Api.Modules.Gamification.Application;

public interface IPurchaseService
{
    Task<PurchaseRecord?> RegisterPurchaseAsync(
        Guid userId,
        Guid workId,
        string? source = null,
        string? idempotencyKey = null,
        Guid? recordedByUserId = null,
        CancellationToken cancellationToken = default);

    Task<PurchaseRecord?> RefundPurchaseAsync(Guid purchaseId, CancellationToken cancellationToken = default);
}

public sealed class PurchaseService(MemorialDbContext db, IWorkAccessService workAccess) : IPurchaseService
{
    public async Task<PurchaseRecord?> RegisterPurchaseAsync(
        Guid userId,
        Guid workId,
        string? source = null,
        string? idempotencyKey = null,
        Guid? recordedByUserId = null,
        CancellationToken cancellationToken = default)
    {
        if (!await db.Set<ApplicationUser>().AnyAsync(user => user.Id == userId, cancellationToken) ||
            !await db.Set<Work>().AnyAsync(work => work.Id == workId, cancellationToken))
        {
            return null;
        }

        var normalizedKey = string.IsNullOrWhiteSpace(idempotencyKey) ? null : idempotencyKey.Trim();
        if (normalizedKey is not null)
        {
            var idempotent = await db.Set<PurchaseRecord>().SingleOrDefaultAsync(item =>
                item.UserId == userId && item.IdempotencyKey == normalizedKey, cancellationToken);
            if (idempotent is not null) return idempotent;
        }

        var active = await db.Set<PurchaseRecord>().SingleOrDefaultAsync(item =>
            item.UserId == userId && item.WorkId == workId && item.RefundedAt == null, cancellationToken);
        if (active is not null) return active;

        var authorId = await db.Set<Work>().AsNoTracking().Where(work => work.Id == workId)
            .Select(work => work.AuthorId).SingleAsync(cancellationToken);
        var record = new PurchaseRecord
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            WorkId = workId,
            AuthorId = authorId,
            PurchasedAt = DateTimeOffset.UtcNow,
            RecordedByUserId = recordedByUserId,
            Source = string.IsNullOrWhiteSpace(source) ? "purchase-service" : source.Trim(),
            IdempotencyKey = normalizedKey
        };
        db.Add(record);
        await db.SaveChangesAsync(cancellationToken);
        await workAccess.GrantAccessAsync(userId, workId, "purchase", cancellationToken);
        return record;
    }

    public async Task<PurchaseRecord?> RefundPurchaseAsync(
        Guid purchaseId,
        CancellationToken cancellationToken = default)
    {
        var record = await db.Set<PurchaseRecord>().SingleOrDefaultAsync(
            item => item.Id == purchaseId, cancellationToken);
        if (record is null || record.RefundedAt is not null) return record;

        var utcNow = DateTimeOffset.UtcNow;
        record.RefundedAt = new DateTimeOffset(utcNow.Ticks - utcNow.Ticks % 10, TimeSpan.Zero);
        await db.SaveChangesAsync(cancellationToken);
        await workAccess.RevokeAccessAsync(record.UserId, record.WorkId, cancellationToken);
        return record;
    }
}
