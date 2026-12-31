using System.Security.Claims;
using System.Threading.RateLimiting;
using Memorial.Api.Modules.Identity.Api;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Memorial.Api.Infrastructure.Security;

public sealed class AuthAccountRateLimitFilter(AuthAccountRateLimiter rateLimiter) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var accountKey = GetAccountKey(context);
        if (accountKey is null)
        {
            await next();
            return;
        }

        using var lease = rateLimiter.AttemptAcquire(accountKey);
        if (!lease.IsAcquired)
        {
            var retryAfter = lease.TryGetMetadata(MetadataName.RetryAfter, out var leaseRetryAfter)
                ? leaseRetryAfter
                : rateLimiter.Window;
            context.HttpContext.Response.Headers.RetryAfter = Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds))
                .ToString(System.Globalization.CultureInfo.InvariantCulture);
            context.Result = new ObjectResult(new ProblemDetails
            {
                Status = StatusCodes.Status429TooManyRequests,
                Title = "Слишком много запросов.",
                Detail = "Повторите запрос после времени, указанного в Retry-After.",
                Extensions = { ["correlationId"] = context.HttpContext.TraceIdentifier }
            })
            {
                StatusCode = StatusCodes.Status429TooManyRequests
            };
            return;
        }

        await next();
    }

    private static string? GetAccountKey(ActionExecutingContext context)
    {
        foreach (var argument in context.ActionArguments.Values)
        {
            switch (argument)
            {
                case RegisterRequest request when !string.IsNullOrWhiteSpace(request.Email):
                    return EmailKey(request.Email);
                case LoginRequest request when !string.IsNullOrWhiteSpace(request.Email):
                    return EmailKey(request.Email);
                case EmailRequest request when !string.IsNullOrWhiteSpace(request.Email):
                    return EmailKey(request.Email);
                case ConfirmEmailRequest request when !string.IsNullOrWhiteSpace(request.UserId):
                    return UserKey(request.UserId);
                case ResetPasswordRequest request when !string.IsNullOrWhiteSpace(request.UserId):
                    return UserKey(request.UserId);
                case ReauthenticateRequest:
                case MfaDisableRequest:
                    var userId = context.HttpContext.User.FindFirstValue(ClaimTypes.NameIdentifier);
                    return userId is null ? null : UserKey(userId);
            }
        }

        return null;
    }

    private static string EmailKey(string email)
    {
        return $"email:{email.Trim().ToUpperInvariant()}";
    }

    private static string UserKey(string userId)
    {
        return $"user:{userId.Trim()}";
    }
}
