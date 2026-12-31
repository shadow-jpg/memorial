using Memorial.Api.Modules.Identity.Application;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Memorial.Api.Modules.Moderation.Api;

[ApiController]
[Route("api/v1/moderation/access")]
public sealed class ModerationAccessController : ControllerBase
{
    [Authorize(Policy = AuthorizationPolicies.ModerationPolicy)]
    [HttpGet]
    public ActionResult<ModerationAccessResponse> Get()
    {
        return Ok(new ModerationAccessResponse(true));
    }
}

public sealed record ModerationAccessResponse(bool Allowed);
