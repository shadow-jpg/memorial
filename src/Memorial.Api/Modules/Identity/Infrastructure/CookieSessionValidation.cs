using System.Security.Claims;
using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Identity.Domain;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;

namespace Memorial.Api.Modules.Identity.Infrastructure;

public static class CookieSessionValidation
{
    private static readonly TimeSpan LastSeenUpdateInterval = TimeSpan.FromMinutes(5);

    public static async Task ValidateAsync(CookieValidatePrincipalContext context)
    {
        if (context.Principal?.Identity?.IsAuthenticated != true ||
            !Guid.TryParse(context.Principal.FindFirstValue("session_id"), out var sessionId) ||
            !Guid.TryParse(context.Principal.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            context.RejectPrincipal();
            return;
        }

        var scopeFactory = context.HttpContext.RequestServices.GetRequiredService<IServiceScopeFactory>();
        await using var scope = scopeFactory.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
        var now = DateTimeOffset.UtcNow;
        var session = await dbContext.Set<UserSession>().SingleOrDefaultAsync(
            candidate => candidate.Id == sessionId && candidate.UserId == userId,
            context.HttpContext.RequestAborted);
        if (session is null || session.RevokedAt is not null || session.ExpiresAt <= now)
        {
            context.RejectPrincipal();
            return;
        }

        if (now - session.LastSeenAt >= LastSeenUpdateInterval)
        {
            session.LastSeenAt = now;
            await dbContext.SaveChangesAsync(context.HttpContext.RequestAborted);
        }
    }
}
