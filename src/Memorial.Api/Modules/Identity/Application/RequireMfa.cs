using System.Security.Claims;
using Memorial.Api.Modules.Identity.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;

namespace Memorial.Api.Modules.Identity.Application;

public sealed class RequireMfaRequirement : IAuthorizationRequirement;

public sealed class RequireMfaHandler(UserManager<ApplicationUser> userManager)
    : AuthorizationHandler<RequireMfaRequirement>
{
    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        RequireMfaRequirement requirement)
    {
        if (context.User.Identity?.IsAuthenticated != true ||
            !Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            return;
        }

        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return;
        }

        var roles = await userManager.GetRolesAsync(user);
        if (!user.TwoFactorEnabled && !roles.Any(MemorialRoles.RequiresMfa))
        {
            context.Succeed(requirement);
            return;
        }

        if (string.Equals(context.User.FindFirstValue("mfa_verified"), "true", StringComparison.Ordinal))
        {
            context.Succeed(requirement);
        }
    }
}
