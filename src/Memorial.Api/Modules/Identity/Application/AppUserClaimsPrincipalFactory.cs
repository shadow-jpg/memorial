using System.Security.Claims;
using Memorial.Api.Modules.Identity.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Memorial.Api.Modules.Identity.Application;

public sealed class AppUserClaimsPrincipalFactory(
    UserManager<ApplicationUser> userManager,
    RoleManager<IdentityRole<Guid>> roleManager,
    IOptions<IdentityOptions> optionsAccessor,
    SessionIdAccessor sessionIdAccessor)
    : UserClaimsPrincipalFactory<ApplicationUser, IdentityRole<Guid>>(userManager, roleManager, optionsAccessor)
{
    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(ApplicationUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);
        identity.AddClaim(new Claim("email_verified", user.EmailConfirmed ? "true" : "false"));
        if (sessionIdAccessor.SessionId is { } sessionId)
        {
            identity.AddClaim(new Claim("session_id", sessionId.ToString()));
        }
        if (sessionIdAccessor.MfaVerified)
        {
            identity.AddClaim(new Claim("mfa_verified", "true"));
        }

        return identity;
    }
}
