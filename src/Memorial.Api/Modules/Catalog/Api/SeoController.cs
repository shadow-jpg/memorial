using System.Text;
using Memorial.Api.Modules.Catalog.Application;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Memorial.Api.Modules.Catalog.Api;

[ApiController]
[AllowAnonymous]
[Route("")]
public sealed class SeoController(PublicSeoService publicSeo) : ControllerBase
{
    [HttpGet("sitemap.xml")]
    public async Task<IActionResult> Sitemap(CancellationToken cancellationToken)
    {
        return Content(await publicSeo.GetSitemapAsync(cancellationToken), "application/xml", Encoding.UTF8);
    }

    [HttpGet("rss.xml")]
    public async Task<IActionResult> Rss(CancellationToken cancellationToken)
    {
        return Content(await publicSeo.GetRssAsync(cancellationToken), "application/rss+xml", Encoding.UTF8);
    }

    [HttpGet("robots.txt")]
    public IActionResult Robots()
    {
        return Content(publicSeo.GetRobotsText(), "text/plain", Encoding.UTF8);
    }
}
