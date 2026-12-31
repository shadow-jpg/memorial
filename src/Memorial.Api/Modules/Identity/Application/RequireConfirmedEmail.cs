using System.Security.Claims;
using Memorial.Api.Modules.Identity.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;

namespace Memorial.Api.Modules.Identity.Application;

public sealed class RequireConfirmedEmailRequirement : IAuthorizationRequirement;

public sealed class RequireConfirmedEmailHandler(UserManager<ApplicationUser> userManager)
    : AuthorizationHandler<RequireConfirmedEmailRequirement>
{
    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        RequireConfirmedEmailRequirement requirement)
    {
        if (context.User.Identity?.IsAuthenticated != true ||
            !Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            return;
        }

        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user?.EmailConfirmed == true)
        {
            context.Succeed(requirement);
        }
    }
}
