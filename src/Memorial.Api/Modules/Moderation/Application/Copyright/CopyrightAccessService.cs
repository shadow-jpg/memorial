using System.Security.Cryptography;
using System.Text;
using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Catalog.Domain;
using Memorial.Api.Modules.Moderation.Domain.Copyright;
using Microsoft.EntityFrameworkCore;

namespace Memorial.Api.Modules.Moderation.Application.Copyright;

public sealed record CopyrightAccessResult(CopyrightCase? Case, string? ViewerRole, int? ErrorStatus)
{
    public bool Success => Case is not null && ViewerRole is not null;
}

public sealed class CopyrightAccessService(MemorialDbContext db)
{
    public async Task<CopyrightAccessResult> ResolveAsync(
        string caseNumber,
        string? accessToken,
        Guid? userId,
        bool isStaff,
        CancellationToken ct)
    {
        var item = await db.Set<CopyrightCase>().SingleOrDefaultAsync(
            x => x.PublicCaseNumber.ToLower() == caseNumber.Trim().ToLower(), ct);
        if (item is null) return new CopyrightAccessResult(null, null, 404);
        return await ResolveAsync(item, accessToken, userId, isStaff, ct);
    }

    public async Task<CopyrightAccessResult> ResolveAsync(
        CopyrightCase item,
        string? accessToken,
        Guid? userId,
        bool isStaff,
        CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(accessToken))
        {
            var hash = HashToken(accessToken.Trim());
            if (string.Equals(hash, item.AccessTokenHash, StringComparison.Ordinal))
                return new CopyrightAccessResult(item, "claimant", null);
            return new CopyrightAccessResult(null, null, 403);
        }

        if (userId is not null && item.ClaimantUserId == userId)
            return new CopyrightAccessResult(item, "claimant", null);
        if (userId is not null && await IsOwnerAsync(item.Id, userId.Value, ct))
            return new CopyrightAccessResult(item, "author", null);
        if (userId is not null && isStaff) return new CopyrightAccessResult(item, "staff", null);
        return new CopyrightAccessResult(null, null, userId is null ? 401 : 403);
    }

    public async Task<bool> IsOwnerAsync(Guid caseId, Guid userId, CancellationToken ct)
    {
        return await db.Set<CaseTarget>().AsNoTracking().Where(target => target.CaseId == caseId)
            .Join(db.Set<Work>().AsNoTracking(), target => target.WorkId, work => work.Id, (_, work) => work)
            .AnyAsync(work => work.OwnerUserId == userId || work.Author.UserId == userId, ct);
    }

    public async Task<Guid?> FirstOwnerUserIdAsync(Guid caseId, CancellationToken ct)
    {
        var work = await db.Set<CaseTarget>().AsNoTracking().Where(target => target.CaseId == caseId)
            .OrderBy(target => target.CreatedAt).ThenBy(target => target.Id)
            .Join(db.Set<Work>().AsNoTracking().Include(x => x.Author), target => target.WorkId, work => work.Id,
                (_, work) => work)
            .FirstOrDefaultAsync(ct);
        return work?.OwnerUserId ?? work?.Author.UserId;
    }

    public static string HashToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();
}
