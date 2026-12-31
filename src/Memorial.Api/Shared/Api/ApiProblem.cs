using Microsoft.AspNetCore.Mvc;

namespace Memorial.Api.Shared.Api;

public static class ApiProblem
{
    public static ObjectResult Create(
        int statusCode,
        string code,
        string title,
        string? detail = null)
    {
        return new ObjectResult(new ProblemDetails
        {
            Status = statusCode,
            Title = title,
            Detail = detail,
            Extensions = { ["code"] = code }
        })
        {
            StatusCode = statusCode
        };
    }
}
