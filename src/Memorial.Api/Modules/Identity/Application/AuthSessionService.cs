using System.Security.Claims;
using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Identity.Domain;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Memorial.Api.Modules.Identity.Application;

public sealed class AuthSessionService(
    MemorialDbContext dbContext,
    SessionIdAccessor sessionIdAccessor,
    SignInManager<ApplicationUser> signInManager)
{
    public async Task<UserSession> SignInAsync(
        ApplicationUser user,
        bool rememberMe,
        HttpContext httpContext,
        CancellationToken cancellationToken = default,
        bool mfaVerified = false)
    {
        var now = DateTimeOffset.UtcNow;
        var session = new UserSession
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            CreatedAt = now,
            LastSeenAt = now,
            ExpiresAt = now.Add(rememberMe ? TimeSpan.FromDays(30) : TimeSpan.FromHours(12)),
            UserAgent = TruncateUserAgent(httpContext.Request.Headers.UserAgent.ToString())
        };
        dbContext.Set<UserSession>().Add(session);
        await dbContext.SaveChangesAsync(cancellationToken);
        sessionIdAccessor.SessionId = session.Id;
        sessionIdAccessor.MfaVerified = mfaVerified;
        await signInManager.SignInAsync(user, new AuthenticationProperties
        {
            IsPersistent = rememberMe,
            AllowRefresh = true,
            ExpiresUtc = session.ExpiresAt
        }, "password");
        return session;
    }

    public async Task RefreshMfaSignInAsync(ApplicationUser user, ClaimsPrincipal principal)
    {
        if (Guid.TryParse(principal.FindFirstValue("session_id"), out var sessionId))
        {
            sessionIdAccessor.SessionId = sessionId;
        }
        sessionIdAccessor.MfaVerified = true;
        await signInManager.RefreshSignInAsync(user);
    }

    public async Task RevokeCurrentAsync(ClaimsPrincipal principal, CancellationToken cancellationToken = default)
    {
        if (!Guid.TryParse(principal.FindFirstValue("session_id"), out var sessionId) ||
            !Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            return;
        }

        var session = await dbContext.Set<UserSession>().SingleOrDefaultAsync(
            candidate => candidate.Id == sessionId && candidate.UserId == userId,
            cancellationToken);
        if (session is not null)
        {
            session.RevokedAt = DateTimeOffset.UtcNow;
            await dbContext.SaveChangesAsync(cancellationToken);
        }
    }

    public async Task RevokeAllAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var revokedAt = DateTimeOffset.UtcNow;
        await dbContext.Set<UserSession>()
            .Where(session => session.UserId == userId && session.RevokedAt == null)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(session => session.RevokedAt, revokedAt),
                cancellationToken);
    }

    private static string? TruncateUserAgent(string? userAgent)
    {
        return string.IsNullOrWhiteSpace(userAgent) ? null : userAgent[..Math.Min(userAgent.Length, 200)];
    }
}
