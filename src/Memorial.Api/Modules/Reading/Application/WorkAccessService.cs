using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Reading.Domain;
using Microsoft.EntityFrameworkCore;

namespace Memorial.Api.Modules.Reading.Application;

public interface IWorkAccessService
{
    Task<bool> HasFullAccessAsync(Guid userId, Guid workId, CancellationToken cancellationToken = default);
    Task GrantAccessAsync(Guid userId, Guid workId, string source, CancellationToken cancellationToken = default);
    Task RevokeAccessAsync(Guid userId, Guid workId, CancellationToken cancellationToken = default);
}

public sealed class WorkAccessService(MemorialDbContext db) : IWorkAccessService
{
    public Task<bool> HasFullAccessAsync(Guid userId, Guid workId, CancellationToken cancellationToken = default)
    {
        return db.Set<UserWorkAccess>().AsNoTracking()
            .AnyAsync(access => access.UserId == userId && access.WorkId == workId, cancellationToken);
    }

    public async Task GrantAccessAsync(
        Guid userId,
        Guid workId,
        string source,
        CancellationToken cancellationToken = default)
    {
        if (!await db.Set<UserWorkAccess>().AnyAsync(
                access => access.UserId == userId && access.WorkId == workId,
                cancellationToken))
        {
            db.Add(new UserWorkAccess
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                WorkId = workId,
                GrantedAt = DateTimeOffset.UtcNow,
                Source = string.IsNullOrWhiteSpace(source) ? "unspecified" : source.Trim()[..Math.Min(source.Trim().Length, 100)]
            });
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    public async Task RevokeAccessAsync(
        Guid userId,
        Guid workId,
        CancellationToken cancellationToken = default)
    {
        var access = await db.Set<UserWorkAccess>().SingleOrDefaultAsync(
            item => item.UserId == userId && item.WorkId == workId,
            cancellationToken);
        if (access is null) return;
        db.Remove(access);
        await db.SaveChangesAsync(cancellationToken);
    }
}
