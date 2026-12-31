using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;

namespace Memorial.Api.Infrastructure.Security;

public sealed class ApiAntiforgeryMiddleware(
    RequestDelegate next,
    IAntiforgery antiforgery,
    IProblemDetailsService problemDetailsService,
    ILogger<ApiAntiforgeryMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        if (!RequiresValidation(context) ||
            context.GetEndpoint()?.Metadata.GetMetadata<IgnoreAntiforgeryTokenAttribute>() is not null)
        {
            await next(context);
            return;
        }

        try
        {
            await antiforgery.ValidateRequestAsync(context);
            await next(context);
        }
        catch (AntiforgeryValidationException)
        {
            logger.LogWarning(
                "Antiforgery validation failed. CorrelationId: {CorrelationId}",
                context.TraceIdentifier);
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
            {
                HttpContext = context,
                ProblemDetails = new ProblemDetails
                {
                    Status = StatusCodes.Status400BadRequest,
                    Title = "Antiforgery token validation failed.",
                    Extensions =
                    {
                        ["code"] = "antiforgery_validation_failed",
                        ["correlationId"] = context.TraceIdentifier
                    }
                }
            });
        }
    }

    private static bool RequiresValidation(HttpContext context)
    {
        return context.Request.Path.StartsWithSegments("/api") &&
               (HttpMethods.IsPost(context.Request.Method) ||
                HttpMethods.IsPut(context.Request.Method) ||
                HttpMethods.IsPatch(context.Request.Method) ||
                HttpMethods.IsDelete(context.Request.Method));
    }
}
