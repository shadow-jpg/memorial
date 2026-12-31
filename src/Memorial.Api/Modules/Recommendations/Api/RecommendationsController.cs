using System.Security.Claims;
using Memorial.Api.Modules.Reading.Api;
using Memorial.Api.Modules.Recommendations.Application;
using Memorial.Api.Shared.Api;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Memorial.Api.Modules.Recommendations.Api;

[ApiController]
[Route("api/v1/recommendations")]
public sealed class RecommendationsController(IRecommendationService recommendations) : ControllerBase
{
    [AllowAnonymous]
    [HttpGet("for-you")]
    public async Task<ActionResult<RecommendationFeedDto>> ForYou(
        [FromQuery] int limit = 12,
        CancellationToken cancellationToken = default)
    {
        var userId = CurrentUserId();
        SetCacheHeaders(userId is not null);
        return Ok(await recommendations.GetForYouAsync(userId, limit, cancellationToken));
    }

    [AllowAnonymous]
    [HttpGet("works/{workId:guid}")]
    public async Task<ActionResult<RecommendationFeedDto>> Similar(
        Guid workId,
        [FromQuery] int limit = 6,
        CancellationToken cancellationToken = default)
    {
        var userId = CurrentUserId();
        SetCacheHeaders(userId is not null);
        var result = await recommendations.GetSimilarAsync(workId, userId, limit, cancellationToken);
        return result is null
            ? ApiProblem.Create(404, "work_not_found", "Произведение не найдено.")
            : Ok(result);
    }

    [Authorize]
    [PrivateNoStore]
    [HttpPut("works/{workId:guid}/feedback")]
    public async Task<ActionResult<UserWorkFeedbackDto>> SetFeedback(
        Guid workId,
        SetFeedbackRequest request,
        CancellationToken cancellationToken)
    {
        if (request.Feedback is not null &&
            !string.Equals(request.Feedback.Trim(), "notInterested", StringComparison.OrdinalIgnoreCase))
        {
            return ApiProblem.Create(400, "invalid_feedback_value", "Поддерживается только feedback notInterested или null.");
        }

        var result = await recommendations.SetFeedbackAsync(
            CurrentUserId()!.Value,
            workId,
            request.Feedback is null ? null : "notInterested",
            cancellationToken);
        return result is null
            ? ApiProblem.Create(404, "work_not_found", "Произведение не найдено.")
            : Ok(result);
    }

    [Authorize]
    [PrivateNoStore]
    [HttpGet("not-interested")]
    public async Task<ActionResult<NotInterestedResponse>> NotInterested(CancellationToken cancellationToken)
    {
        return Ok(await recommendations.GetNotInterestedAsync(CurrentUserId()!.Value, cancellationToken));
    }

    private Guid? CurrentUserId() =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId) ? userId : null;

    private void SetCacheHeaders(bool isPrivate) =>
        Response.Headers.CacheControl = isPrivate ? "private, no-store" : "no-cache";
}
