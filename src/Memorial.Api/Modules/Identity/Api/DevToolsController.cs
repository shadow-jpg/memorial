using Memorial.Api.Modules.Identity.Application;
using Memorial.Api.Modules.Identity.Domain;
using Memorial.Api.Shared.Email;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace Memorial.Api.Modules.Identity.Api;

[ApiController]
[Route("api/v1/dev")]
public sealed class DevToolsController(
    IHostEnvironment environment,
    ICapturedEmailStore capturedEmailStore,
    UserManager<ApplicationUser> userManager) : ControllerBase
{
    [AllowAnonymous]
    [HttpGet("captured-emails")]
    public ActionResult<IReadOnlyList<CapturedEmail>> CapturedEmails([FromQuery] string? to)
    {
        if (!IsAllowedEnvironment())
        {
            return NotFound();
        }

        return Ok(capturedEmailStore.GetEmails(to));
    }

    [AllowAnonymous]
    [HttpPost("test-role-grant")]
    public async Task<IActionResult> TestRoleGrant(TestRoleGrantRequest request)
    {
        if (!IsAllowedEnvironment())
        {
            return NotFound();
        }

        if (!MemorialRoles.All.Contains(request.Role))
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Неизвестная роль."
            });
        }

        var user = await userManager.FindByEmailAsync(request.Email);
        if (user is null)
        {
            return NotFound();
        }

        var result = await userManager.AddToRoleAsync(user, request.Role);
        if (!result.Succeeded && !result.Errors.Any(error => error.Code == "UserAlreadyInRole"))
        {
            throw new InvalidOperationException("Could not grant the requested development role.");
        }

        return NoContent();
    }

    private bool IsAllowedEnvironment()
    {
        return environment.IsDevelopment() || environment.IsEnvironment("Testing");
    }
}
