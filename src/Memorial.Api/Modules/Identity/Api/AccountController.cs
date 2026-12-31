using System.Security.Claims;
using Memorial.Api.Modules.Identity.Application;
using Memorial.Api.Modules.Identity.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace Memorial.Api.Modules.Identity.Api;

[ApiController]
[Route("api/v1/account")]
[Authorize(Policy = AuthorizationPolicies.RequireMfa)]
public sealed class AccountController(UserManager<ApplicationUser> userManager) : ControllerBase
{
    [HttpGet("me")]
    public Task<ActionResult<AccountResponse>> Me(CancellationToken cancellationToken)
    {
        return GetCurrentAccount(cancellationToken);
    }

    [Authorize(Policy = AuthorizationPolicies.RequireConfirmedEmail)]
    [HttpGet("confirmed-profile")]
    public Task<ActionResult<AccountResponse>> ConfirmedProfile(CancellationToken cancellationToken)
    {
        return GetCurrentAccount(cancellationToken);
    }

    private async Task<ActionResult<AccountResponse>> GetCurrentAccount(CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null)
        {
            return Unauthorized();
        }

        var user = await userManager.FindByIdAsync(userId);
        if (user is null)
        {
            return NotFound();
        }

        var roles = await userManager.GetRolesAsync(user);
        return Ok(AccountResponse.From(user, roles));
    }
}
