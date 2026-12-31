using System.Globalization;
using System.Xml.Linq;
using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Catalog.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Memorial.Api.Modules.Catalog.Application;

public sealed class PublicSeoService(
    MemorialDbContext db,
    IOptions<PublicSiteOptions> siteOptions)
{
    private static readonly XNamespace SitemapNamespace = "http://www.sitemaps.org/schemas/sitemap/0.9";

    public async Task<string> GetSitemapAsync(CancellationToken cancellationToken)
    {
        var utcNow = DateTimeOffset.UtcNow;
        var baseUrl = siteOptions.Value.GetBaseUrl();
        var works = await db.Set<Work>()
            .AsNoTracking()
            .PubliclyVisible(db, utcNow)
            .Where(work => work.IndexingPolicyAllows)
            .OrderBy(work => work.Slug)
            .ToListAsync(cancellationToken);
        var readableWorkIds = works
            .Where(work => PublicVisibility.HasPublicReadableText(work, utcNow))
            .Select(work => work.Id)
            .ToArray();
        var parts = await db.Set<WorkPart>()
            .AsNoTracking()
            .Where(part => readableWorkIds.Contains(part.WorkId))
            .PubliclyVisibleParts(db, utcNow)
            .OrderBy(part => part.Work.Slug)
            .ThenBy(part => part.Order)
            .ToListAsync(cancellationToken);
        var workSlugs = works.ToDictionary(work => work.Id, work => work.Slug);

        var root = new XElement(
            SitemapNamespace + "urlset",
            CreateUrl(baseUrl, "/", null),
            CreateUrl(baseUrl, "/memorial", null),
            CreateUrl(baseUrl, "/catalog", null));
        foreach (var work in works)
        {
            root.Add(CreateUrl(baseUrl, $"/works/{work.Slug}", work.UpdatedAt));
        }

        foreach (var part in parts)
        {
            root.Add(CreateUrl(
                baseUrl,
                $"/works/{workSlugs[part.WorkId]}/part/{part.Slug}",
                part.UpdatedAt));
        }

        return new XDocument(root).ToString();
    }

    public async Task<string> GetRssAsync(CancellationToken cancellationToken)
    {
        var utcNow = DateTimeOffset.UtcNow;
        var baseUrl = siteOptions.Value.GetBaseUrl();
        var works = await db.Set<Work>()
            .AsNoTracking()
            .Include(work => work.Author)
            .PubliclyVisible(db, utcNow)
            .OrderByDescending(work => work.PublishedAt)
            .ThenBy(work => work.Id)
            .Take(20)
            .ToListAsync(cancellationToken);
        var channel = new XElement(
            "channel",
            new XElement("title", "Memorial — литературная платформа и архив"),
            new XElement("link", baseUrl),
            new XElement("description", "Публичные произведения и проверенные библиографические записи."));

        foreach (var work in works)
        {
            var link = string.Concat(baseUrl, "/works/", work.Slug);
            var publicationDate = work.PublishedAt ?? work.UpdatedAt;
            channel.Add(new XElement(
                "item",
                new XElement("title", work.Title),
                new XElement("link", link),
                new XElement("guid", new XAttribute("isPermaLink", "true"), link),
                new XElement("pubDate", publicationDate.UtcDateTime.ToString("r", CultureInfo.InvariantCulture)),
                new XElement("description", work.Annotation)));
        }

        return new XDocument(new XElement("rss", new XAttribute("version", "2.0"), channel)).ToString();
    }

    public string GetRobotsText()
    {
        return $"""
            User-agent: GPTBot
            Disallow: /

            User-agent: ClaudeBot
            Disallow: /

            User-agent: Google-Extended
            Disallow: /

            User-agent: CCBot
            Disallow: /

            User-agent: OAI-SearchBot
            Allow: /

            User-agent: Claude-SearchBot
            Allow: /

            User-agent: *
            Allow: /

            Sitemap: {siteOptions.Value.GetBaseUrl()}/sitemap.xml
            """;
    }

    private static XElement CreateUrl(string baseUrl, string path, DateTimeOffset? updatedAt)
    {
        var url = new XElement(
            SitemapNamespace + "url",
            new XElement(SitemapNamespace + "loc", string.Concat(baseUrl, path)));
        if (updatedAt is not null)
        {
            url.Add(new XElement(
                SitemapNamespace + "lastmod",
                updatedAt.Value.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)));
        }

        return url;
    }
}
