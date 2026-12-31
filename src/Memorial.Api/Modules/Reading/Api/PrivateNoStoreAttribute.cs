using Microsoft.AspNetCore.Mvc.Filters;

namespace Memorial.Api.Modules.Reading.Api;

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class PrivateNoStoreAttribute : ActionFilterAttribute
{
    public override void OnActionExecuting(ActionExecutingContext context)
    {
        context.HttpContext.Response.Headers.CacheControl = "private, no-store";
    }
}
