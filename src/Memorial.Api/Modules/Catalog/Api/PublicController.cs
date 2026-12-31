using Memorial.Api.Modules.Catalog.Application;
using Memorial.Api.Modules.Catalog.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Memorial.Api.Modules.Catalog.Api;

[ApiController]
[AllowAnonymous]
[Route("api/v1/public")]
public sealed class PublicController(PublicCatalogService publicCatalog) : ControllerBase
{
    [HttpGet("home")]
    public async Task<ActionResult<HomeResponse>> Home(CancellationToken cancellationToken)
    {
        return Ok(await publicCatalog.GetHomeAsync(cancellationToken));
    }

    [HttpGet("memorial")]
    public async Task<ActionResult<MemorialResponse>> Memorial(CancellationToken cancellationToken)
    {
        var response = await publicCatalog.GetMemorialAsync(cancellationToken);
        return response is null
            ? Problem(statusCode: StatusCodes.Status404NotFound, title: "Мемориальный архив не найден")
            : Ok(response);
    }

    [HttpGet("catalog")]
    public async Task<ActionResult<PagedResult<WorkSummaryDto>>> Catalog(
        [FromQuery] string? q,
        [FromQuery] string? type,
        [FromQuery] string? author,
        [FromQuery] string? tag,
        [FromQuery] int? year,
        [FromQuery] string? collection,
        [FromQuery] bool? completed,
        [FromQuery] string? access,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        if (page < 1 || pageSize is < 1 or > 50)
        {
            return Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Некорректные параметры каталога",
                detail: "page должен быть не меньше 1, pageSize — от 1 до 50.");
        }

        if (!TryParseOptionalEnum<WorkType>(type, out var workType))
        {
            return InvalidFilter("type");
        }

        if (!TryParseOptionalEnum<AccessModel>(access, out var accessModel))
        {
            return InvalidFilter("access");
        }

        var query = new CatalogQuery(
            q,
            workType,
            author,
            tag,
            year,
            collection,
            completed,
            accessModel,
            page,
            pageSize);
        return Ok(await publicCatalog.GetCatalogAsync(query, cancellationToken));
    }

    [HttpGet("works/{slug}")]
    public async Task<ActionResult<WorkDetailDto>> Work(
        string slug,
        CancellationToken cancellationToken)
    {
        var result = await publicCatalog.GetWorkAsync(slug, cancellationToken);
        return result.Status switch
        {
            WorkDetailResultStatus.Found => Ok(result.Detail),
            WorkDetailResultStatus.Gone => Problem(
                statusCode: StatusCodes.Status410Gone,
                title: "Произведение удалено"),
            _ => Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Произведение не найдено",
                detail: "Произведение не найдено.")
        };
    }

    [HttpGet("works/{slug}/parts/{partSlug}")]
    public async Task<ActionResult<PartContentDto>> Part(
        string slug,
        string partSlug,
        CancellationToken cancellationToken)
    {
        var response = await publicCatalog.GetPartAsync(slug, partSlug, cancellationToken);
        return response is null
            ? Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Часть произведения не найдена",
                detail: "Часть произведения не найдена.")
            : Ok(response);
    }

    private static bool TryParseOptionalEnum<T>(string? value, out T? result)
        where T : struct, Enum
    {
        result = null;
        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        if (!Enum.TryParse<T>(value, ignoreCase: true, out var parsed) ||
            !Enum.GetNames<T>().Any(name => string.Equals(name, value, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        result = parsed;
        return true;
    }

    private ObjectResult InvalidFilter(string name)
    {
        return Problem(
            statusCode: StatusCodes.Status400BadRequest,
            title: "Некорректные параметры каталога",
            detail: $"Недопустимое значение фильтра '{name}'.");
    }
}
