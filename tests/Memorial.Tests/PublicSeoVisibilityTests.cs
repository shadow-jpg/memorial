using System.Net;
using System.Xml.Linq;
using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Catalog.Domain;
using Memorial.Api.Modules.Catalog.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Memorial.Tests;

public sealed class PublicSeoVisibilityTests(MemorialApiFactory factory) : IClassFixture<MemorialApiFactory>
{
    [Fact]
    public async Task SitemapIsValidAndContainsOnlyCanonicalPublicUrls()
    {
        var xml = await PublicTestData.GetSuccessStringAsync(factory, "/sitemap.xml");
        var document = XDocument.Parse(xml);
        XNamespace sitemap = "http://www.sitemaps.org/schemas/sitemap/0.9";
        var locations = document.Root!.Elements(sitemap + "url")
            .Select(url => url.Element(sitemap + "loc")!.Value)
            .ToArray();

        Assert.Contains("http://localhost:4200/", locations);
        Assert.Contains("http://localhost:4200/memorial", locations);
        Assert.Contains("http://localhost:4200/catalog", locations);
        Assert.Contains("http://localhost:4200/works/svistunov-kharakter-1979", locations);
        Assert.Contains("http://localhost:4200/works/demo-fonari-na-naberezhnoy/part/pribytie", locations);
        Assert.Contains("http://localhost:4200/works/demo-fonari-na-naberezhnoy/part/obratnyy-put", locations);
        Assert.DoesNotContain(locations, location => location.Contains('?', StringComparison.Ordinal));
        Assert.All(document.Root.Elements(sitemap + "url").Elements(sitemap + "lastmod"), lastmod =>
            Assert.Matches(@"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}Z$", lastmod.Value));
    }

    [Fact]
    public async Task SitemapExcludesHiddenSlugsAndNonPublicTextParts()
    {
        var xml = await PublicTestData.GetSuccessStringAsync(factory, "/sitemap.xml");
        Assert.DoesNotContain("hidden-draft-sample", xml, StringComparison.Ordinal);
        Assert.DoesNotContain("hidden-softdeleted-sample", xml, StringComparison.Ordinal);
        Assert.Contains("/works/paid-sample-platform<", xml, StringComparison.Ordinal);
        Assert.DoesNotContain("/works/paid-sample-platform/part/", xml, StringComparison.Ordinal);
        Assert.DoesNotContain("/works/svistunov-kharakter-1979/part/", xml, StringComparison.Ordinal);
        Assert.DoesNotContain(PublicContentSeeder.PaidTextMarker, xml, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RssIsValidAndContainsAnnotationsWithoutPrivateText()
    {
        var xml = await PublicTestData.GetSuccessStringAsync(factory, "/rss.xml");
        var document = XDocument.Parse(xml);
        Assert.Equal("rss", document.Root!.Name.LocalName);
        Assert.Equal("2.0", document.Root.Attribute("version")!.Value);
        var items = document.Root.Element("channel")!.Elements("item").ToArray();
        Assert.NotEmpty(items);
        Assert.Contains(items, item => item.Element("link")!.Value.EndsWith("/works/svistunov-kharakter-1979", StringComparison.Ordinal));
        Assert.All(items, item =>
        {
            Assert.Equal("true", item.Element("guid")!.Attribute("isPermaLink")!.Value);
            Assert.False(string.IsNullOrWhiteSpace(item.Element("pubDate")!.Value));
            Assert.False(string.IsNullOrWhiteSpace(item.Element("description")!.Value));
        });
        Assert.DoesNotContain(PublicContentSeeder.PaidTextMarker, xml, StringComparison.Ordinal);
        Assert.DoesNotContain(PublicContentSeeder.DraftTextMarker, xml, StringComparison.Ordinal);
        Assert.DoesNotContain("hidden-softdeleted-sample", xml, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RobotsContainsTrainingSearchAndSitemapPolicies()
    {
        var text = await PublicTestData.GetSuccessStringAsync(factory, "/robots.txt");
        foreach (var agent in new[] { "GPTBot", "ClaudeBot", "Google-Extended", "CCBot", "OAI-SearchBot", "Claude-SearchBot" })
        {
            Assert.Contains($"User-agent: {agent}", text, StringComparison.Ordinal);
        }

        Assert.Contains("User-agent: *\nAllow: /", text, StringComparison.Ordinal);
        Assert.Contains("Sitemap: http://localhost:4200/sitemap.xml", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DraftRejectedAndDeletedContentIsAbsentFromEveryPublicProjection()
    {
        const string rejectedSlug = "hidden-rejected-test-sample";
        const string rejectedMarker = "ОТКЛОНЁННЫЙ МАРКЕР 4A8F";
        await PublicTestData.InsertWorkAsync(
            factory,
            rejectedSlug,
            rejectedMarker,
            moderationStatus: ModerationStatus.Rejected);
        var paths = new[]
        {
            "/api/v1/public/home",
            "/api/v1/public/memorial",
            "/api/v1/public/catalog?pageSize=50",
            "/api/v1/public/catalog?q=%D0%9C%D0%90%D0%A0%D0%9A%D0%95%D0%A0&pageSize=50",
            "/sitemap.xml",
            "/rss.xml"
        };

        foreach (var path in paths)
        {
            var output = await PublicTestData.GetSuccessStringAsync(factory, path);
            Assert.DoesNotContain("hidden-draft-sample", output, StringComparison.Ordinal);
            Assert.DoesNotContain("hidden-softdeleted-sample", output, StringComparison.Ordinal);
            Assert.DoesNotContain(rejectedSlug, output, StringComparison.Ordinal);
            Assert.DoesNotContain(PublicContentSeeder.DraftTextMarker, output, StringComparison.Ordinal);
            Assert.DoesNotContain(PublicContentSeeder.DeletedTextMarker, output, StringComparison.Ordinal);
            Assert.DoesNotContain(rejectedMarker, output, StringComparison.Ordinal);
        }

        foreach (var slug in new[] { "hidden-draft-sample", "hidden-softdeleted-sample", rejectedSlug })
        {
            using var client = factory.CreateClient();
            using var workResponse = await client.GetAsync($"/api/v1/public/works/{slug}");
            Assert.Equal(HttpStatusCode.NotFound, workResponse.StatusCode);
        }
    }

    [Fact]
    public async Task PaidTextMarkerNeverAppearsInJsonXmlRssOrErrorBodies()
    {
        var paths = new[]
        {
            "/api/v1/public/home",
            "/api/v1/public/memorial",
            "/api/v1/public/catalog?pageSize=50",
            "/api/v1/public/catalog?access=paid",
            "/api/v1/public/works/paid-sample-platform",
            "/sitemap.xml",
            "/rss.xml"
        };
        foreach (var path in paths)
        {
            var output = await PublicTestData.GetSuccessStringAsync(factory, path);
            Assert.DoesNotContain(PublicContentSeeder.PaidTextMarker, output, StringComparison.Ordinal);
        }

        using var client = factory.CreateClient();
        using var partResponse = await client.GetAsync("/api/v1/public/works/paid-sample-platform/parts/zakrytaya-glava");
        Assert.Equal(HttpStatusCode.NotFound, partResponse.StatusCode);
        Assert.DoesNotContain(
            PublicContentSeeder.PaidTextMarker,
            await partResponse.Content.ReadAsStringAsync(),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task FuturePublicationIsInvisibleUntilPublicationTime()
    {
        const string slug = "future-publication-test-sample";
        const string marker = "БУДУЩАЯ ПУБЛИКАЦИЯ 2E7B";
        await PublicTestData.InsertWorkAsync(
            factory,
            slug,
            marker,
            publishedAt: DateTimeOffset.UtcNow.AddDays(1));

        using var client = factory.CreateClient();
        using var detailResponse = await client.GetAsync($"/api/v1/public/works/{slug}");
        Assert.Equal(HttpStatusCode.NotFound, detailResponse.StatusCode);
        var catalog = await PublicTestData.GetSuccessStringAsync(factory, "/api/v1/public/catalog?pageSize=50");
        var sitemap = await PublicTestData.GetSuccessStringAsync(factory, "/sitemap.xml");
        Assert.DoesNotContain(slug, catalog, StringComparison.Ordinal);
        Assert.DoesNotContain(slug, sitemap, StringComparison.Ordinal);
        Assert.DoesNotContain(marker, catalog, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SoftDeletedPartDisappearsFromTocPartApiAndSitemap()
    {
        const string slug = "visible-work-with-deleted-part-test";
        var inserted = await PublicTestData.InsertWorkAsync(factory, slug, "Открытый текст тестовой части.");
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
            var part = await db.Set<WorkPart>().SingleAsync(item => item.Id == inserted.PartId);
            part.DeletedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();
        }

        var detail = await PublicTestData.GetSuccessStringAsync(factory, $"/api/v1/public/works/{slug}");
        var sitemap = await PublicTestData.GetSuccessStringAsync(factory, "/sitemap.xml");
        using var client = factory.CreateClient();
        using var partResponse = await client.GetAsync($"/api/v1/public/works/{slug}/parts/test-part");
        Assert.Equal(HttpStatusCode.NotFound, partResponse.StatusCode);
        Assert.Contains("\"partCount\":0", detail, StringComparison.Ordinal);
        Assert.Contains("\"parts\":[]", detail, StringComparison.Ordinal);
        Assert.DoesNotContain($"/works/{slug}/part/test-part", sitemap, StringComparison.Ordinal);
    }

    [Fact]
    public async Task VersionFromAnotherPartCannotMakePartPublic()
    {
        const string firstSlug = "broken-version-owner-first-test";
        const string secondSlug = "broken-version-owner-second-test";
        var first = await PublicTestData.InsertWorkAsync(factory, firstSlug, "Первый текст.");
        var second = await PublicTestData.InsertWorkAsync(factory, secondSlug, "Второй текст.");
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
            var part = await db.Set<WorkPart>().SingleAsync(item => item.Id == first.PartId);
            part.CurrentPublishedVersionId = second.VersionId;
            await db.SaveChangesAsync();
        }

        var detail = await PublicTestData.GetSuccessStringAsync(factory, $"/api/v1/public/works/{firstSlug}");
        using var client = factory.CreateClient();
        using var partResponse = await client.GetAsync($"/api/v1/public/works/{firstSlug}/parts/test-part");
        Assert.Equal(HttpStatusCode.NotFound, partResponse.StatusCode);
        Assert.Contains("\"partCount\":0", detail, StringComparison.Ordinal);
        Assert.Contains("\"parts\":[]", detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PendingRightsNeverExposeFullTextDespiteFreeAccessFlags()
    {
        const string slug = "pending-rights-free-work-test";
        const string marker = "ТЕКСТ С НЕПОДТВЕРЖДЁННЫМИ ПРАВАМИ 8D2C";
        await PublicTestData.InsertWorkAsync(
            factory,
            slug,
            marker,
            rightsStatus: RightsStatus.Pending);

        var detail = await PublicTestData.GetSuccessStringAsync(factory, $"/api/v1/public/works/{slug}");
        var sitemap = await PublicTestData.GetSuccessStringAsync(factory, "/sitemap.xml");
        using var client = factory.CreateClient();
        using var partResponse = await client.GetAsync($"/api/v1/public/works/{slug}/parts/test-part");
        Assert.Equal(HttpStatusCode.NotFound, partResponse.StatusCode);
        Assert.Contains("\"hasPublicText\":false", detail, StringComparison.Ordinal);
        Assert.DoesNotContain(marker, detail, StringComparison.Ordinal);
        Assert.Contains($"/works/{slug}<", sitemap, StringComparison.Ordinal);
        Assert.DoesNotContain($"/works/{slug}/part/", sitemap, StringComparison.Ordinal);
    }

    [Fact]
    public async Task IndexingPolicyOnlyRemovesSitemapEntryAndSetsDetailFlag()
    {
        const string slug = "noindex-public-work-test";
        var inserted = await PublicTestData.InsertWorkAsync(factory, slug, "Публичный, но не индексируемый текст.");
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
            var work = await db.Set<Work>().SingleAsync(item => item.Id == inserted.WorkId);
            work.IndexingPolicyAllows = false;
            await db.SaveChangesAsync();
        }

        var detail = await PublicTestData.GetSuccessStringAsync(factory, $"/api/v1/public/works/{slug}");
        var sitemap = await PublicTestData.GetSuccessStringAsync(factory, "/sitemap.xml");
        Assert.Contains("\"indexable\":false", detail, StringComparison.Ordinal);
        Assert.DoesNotContain($"/works/{slug}", sitemap, StringComparison.Ordinal);
    }
}
