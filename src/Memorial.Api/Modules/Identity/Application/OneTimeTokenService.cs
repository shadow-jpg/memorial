using System.Security.Cryptography;
using System.Text;
using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Identity.Domain;
using Microsoft.EntityFrameworkCore;

namespace Memorial.Api.Modules.Identity.Application;

public sealed record OneTimeTokenIssue(string Token, DateTimeOffset ExpiresAt);

public sealed class OneTimeTokenService(MemorialDbContext dbContext)
{
    public const string MfaPurpose = "mfa";
    public const string ReauthPurpose = "reauth";

    public async Task<OneTimeTokenIssue> CreateAsync(
        Guid userId,
        string purpose,
        TimeSpan lifetime,
        string? payload = null,
        CancellationToken cancellationToken = default)
    {
        var rawBytes = RandomNumberGenerator.GetBytes(32);
        var rawToken = Encode(rawBytes);
        var now = DateTimeOffset.UtcNow;
        var expiresAt = now.Add(lifetime);
        dbContext.Set<AuthOneTimeToken>().Add(new AuthOneTimeToken
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            Purpose = purpose,
            TokenHash = Hash(rawBytes),
            Payload = payload,
            CreatedAt = now,
            ExpiresAt = expiresAt
        });
        await dbContext.SaveChangesAsync(cancellationToken);
        return new OneTimeTokenIssue(rawToken, expiresAt);
    }

    public Task<AuthOneTimeToken?> FindValidAsync(
        string rawToken,
        string purpose,
        CancellationToken cancellationToken = default)
    {
        byte[] rawBytes;
        try
        {
            rawBytes = Decode(rawToken);
        }
        catch (FormatException)
        {
            return Task.FromResult<AuthOneTimeToken?>(null);
        }

        var now = DateTimeOffset.UtcNow;
        var hash = Hash(rawBytes);
        return dbContext.Set<AuthOneTimeToken>().AsNoTracking().SingleOrDefaultAsync(
            token => token.Purpose == purpose &&
                     token.TokenHash == hash &&
                     token.ConsumedAt == null &&
                     token.ExpiresAt > now,
            cancellationToken);
    }

    public async Task<bool> ConsumeAsync(AuthOneTimeToken token, CancellationToken cancellationToken = default)
    {
        var consumedAt = DateTimeOffset.UtcNow;
        var updated = await dbContext.Set<AuthOneTimeToken>()
            .Where(candidate => candidate.Id == token.Id && candidate.ConsumedAt == null)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(candidate => candidate.ConsumedAt, consumedAt),
                cancellationToken);
        return updated == 1;
    }

    private static string Hash(byte[] rawBytes)
    {
        return Convert.ToHexString(SHA256.HashData(rawBytes));
    }

    private static string Encode(byte[] value)
    {
        return Convert.ToBase64String(value).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    private static byte[] Decode(string value)
    {
        if (value.Length != 43)
        {
            throw new FormatException("Invalid one-time token length.");
        }

        var base64 = value.Replace('-', '+').Replace('_', '/') + "=";
        return Convert.FromBase64String(base64);
    }
}
