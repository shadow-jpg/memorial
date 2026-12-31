using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Catalog.Application;
using Memorial.Api.Modules.Catalog.Domain;
using Memorial.Api.Modules.Identity.Application;
using Memorial.Api.Modules.Media.Domain;
using Memorial.Api.Modules.Moderation.Application;
using Memorial.Api.Modules.Moderation.Domain;
using Memorial.Api.Modules.Publishing.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace Memorial.Tests;

public sealed class MoratoriumVisibilityAndIndexTests(MediaApiFactory factory) : IClassFixture<MediaApiFactory>
{
    [Fact]
    public async Task WorkMoratoriumHidesEveryPublicProjectionAndLibrarySummary()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        var unique = Guid.NewGuid().ToString("N")[..10];
        var title = $"Скрытая книга {unique}";
        var published = await F1TestHelper.PublishedAsync(factory, author, moderator, title);
        var other = await F1TestHelper.PublishedAsync(factory, author, moderator, $"Соседняя книга {unique}");
        await F1TestHelper.AddToLibraryAsync(reader, published.Work.Id);
        await E1TestHelper.SyncAsync(reader, E1TestHelper.Command(published));
        using var created = await F1TestHelper.CreateMoratoriumAsync(moderator, "work", published.Work.Id,
            reasonText: "PRIVATE-REASON-MORATORIUM");
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        using var guest = ApiClient.Create(factory);

        foreach (var uri in new[]
                 {
                     "/api/v1/public/catalog", $"/api/v1/public/catalog?q={unique}", "/api/v1/public/home",
                     $"/api/v1/public/works/{other.Work.Slug}"
                 })
        {
            var json = await guest.GetStringAsync(uri);
            Assert.DoesNotContain(published.Work.Slug, json);
            if (uri.EndsWith(other.Work.Slug, StringComparison.Ordinal))
            {
                using var document = JsonDocument.Parse(json);
                Assert.DoesNotContain(document.RootElement.GetProperty("relatedWorks").EnumerateArray(),
                    item => item.GetProperty("slug").GetString() == published.Work.Slug);
            }
        }

        foreach (var uri in new[]
                 {
                     $"/api/v1/public/works/{published.Work.Slug}",
                     $"/api/v1/public/works/{published.Work.Slug}/parts/{published.Part.Slug}",
                     $"/api/v1/reader/works/{published.Work.Id}",
                     $"/api/v1/reader/works/{published.Work.Id}/parts/{published.Part.Id}/content"
                 })
        {
            using var response = await guest.GetAsync(uri);
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            var body = await response.Content.ReadAsStringAsync();
            Assert.DoesNotContain("PRIVATE-REASON-MORATORIUM", body);
            Assert.DoesNotContain($"Текст {title}", body);
        }

        var sitemap = await guest.GetStringAsync("/sitemap.xml");
        var rss = await guest.GetStringAsync("/rss.xml");
        Assert.DoesNotContain($"/works/{published.Work.Slug}", sitemap);
        Assert.DoesNotContain($"/works/{published.Work.Slug}", rss);
        var library = await reader.Client.GetStringAsync("/api/v1/library/items");
        Assert.DoesNotContain(title, library);
        using var libraryJson = JsonDocument.Parse(library);
        var entry = libraryJson.RootElement.EnumerateArray().Single(item => item.GetProperty("workId").GetGuid() == published.Work.Id);
        Assert.Equal(JsonValueKind.Null, entry.GetProperty("work").ValueKind);
        var history = await reader.Client.GetStringAsync("/api/v1/library/history");
        Assert.DoesNotContain(title, history);
        using var historyJson = JsonDocument.Parse(history);
        var historyEntry = historyJson.RootElement.EnumerateArray().Single(item =>
            item.GetProperty("workId").GetGuid() == published.Work.Id);
        Assert.Equal(JsonValueKind.Null, historyEntry.GetProperty("work").ValueKind);
        Assert.Equal(JsonValueKind.Null, historyEntry.GetProperty("partTitle").ValueKind);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
            Assert.False(await PublicVisibility.IsWorkPubliclyVisibleAsync(db, published.Work.Id, DateTimeOffset.UtcNow));
            Assert.False(await PublicVisibility.IsPartPubliclyVisibleAsync(db, published.Work.Id, published.Part.Id,
                DateTimeOffset.UtcNow));
        }
    }

    [Fact]
    public async Task PartMoratoriumMakesWorkIncompleteAndSkipsPartUntilLift()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        var hiddenTitle = $"SECRET-PART-{Guid.NewGuid():N}";
        var published = await F1TestHelper.PublishedTwoPartsAsync(factory, author, moderator,
            "Неполная книга F1", hiddenTitle);
        using var created = await F1TestHelper.CreateMoratoriumAsync(moderator, "part", published.SecondPart.Id);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var moratorium = await created.Content.ReadFromJsonAsync<MoratoriumDto>(TestJson.Options);
        using var guest = ApiClient.Create(factory);
        var detailJson = await guest.GetStringAsync($"/api/v1/public/works/{published.Work.Slug}");
        Assert.DoesNotContain(hiddenTitle, detailJson);
        using (var detail = JsonDocument.Parse(detailJson))
        {
            Assert.Equal(1, detail.RootElement.GetProperty("work").GetProperty("partCount").GetInt32());
            Assert.Single(detail.RootElement.GetProperty("parts").EnumerateArray());
            Assert.True(detail.RootElement.GetProperty("isIncomplete").GetBoolean());
        }
        using var publicPart = await guest.GetAsync(
            $"/api/v1/public/works/{published.Work.Slug}/parts/{published.SecondPart.Slug}");
        using var readerPart = await guest.GetAsync(
            $"/api/v1/reader/works/{published.Work.Id}/parts/{published.SecondPart.Id}/content");
        Assert.Equal(HttpStatusCode.NotFound, publicPart.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, readerPart.StatusCode);
        var firstJson = await guest.GetStringAsync(
            $"/api/v1/public/works/{published.Work.Slug}/parts/{published.FirstPart.Slug}");
        using (var first = JsonDocument.Parse(firstJson))
        {
            Assert.Equal(JsonValueKind.Null, first.RootElement.GetProperty("nextPartPath").ValueKind);
        }
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
            Assert.True(await db.Set<Work>().Where(item => item.Id == published.Work.Id)
                .Select(item => item.IsSearchIndexVisible).SingleAsync());
        }
        using var lifted = await moderator.Client.PostAsJsonAsync(
            $"/api/v1/moderation/moratoriums/{moratorium!.Id}/lift", new { reason = "Глава проверена" });
        Assert.Equal(HttpStatusCode.OK, lifted.StatusCode);
        var restoredJson = await guest.GetStringAsync($"/api/v1/public/works/{published.Work.Slug}");
        using var restored = JsonDocument.Parse(restoredJson);
        Assert.Equal(2, restored.RootElement.GetProperty("work").GetProperty("partCount").GetInt32());
        Assert.False(restored.RootElement.GetProperty("isIncomplete").GetBoolean());
        using var restoredPart = await guest.GetAsync(
            $"/api/v1/reader/works/{published.Work.Id}/parts/{published.SecondPart.Id}/content");
        Assert.Equal(HttpStatusCode.OK, restoredPart.StatusCode);
    }

    [Fact]
    public async Task ExpiryReindexesAndRestoresCatalogSitemapAndRss()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        var unique = Guid.NewGuid().ToString("N")[..10];
        var published = await F1TestHelper.PublishedAsync(factory, author, moderator, $"Истёкшая книга {unique}");
        using var created = await F1TestHelper.CreateMoratoriumAsync(moderator, "work", published.Work.Id);
        var moratorium = await created.Content.ReadFromJsonAsync<MoratoriumDto>(TestJson.Options);
        using (var scope = factory.Services.CreateScope())
        {
            var processor = scope.ServiceProvider.GetRequiredService<IMoratoriumExpiryProcessor>();
            Assert.Equal(1, await processor.ProcessExpiredAsync(moratorium!.EndsAt!.Value.AddMinutes(1)));
            var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
            var work = await db.Set<Work>().SingleAsync(item => item.Id == published.Work.Id);
            Assert.True(work.IsSearchIndexVisible);
            Assert.False(work.PendingVisibilityReindex);
            Assert.NotNull(work.LastVisibilityIndexAt);
            var baseVisible = await db.Set<Work>().BasePubliclyVisible(db, DateTimeOffset.UtcNow)
                .AnyAsync(item => item.Id == work.Id);
            Assert.True(baseVisible, $"Base projection false: {work.Status}, {work.ModerationStatus}, {work.PublishedAt:O}");
            Assert.True(await PublicVisibility.IsWorkPubliclyVisibleAsync(db, work.Id, DateTimeOffset.UtcNow));
            Assert.Equal(1, await db.Set<MoratoriumHistoryEntry>().CountAsync(item =>
                item.MoratoriumId == moratorium.Id && item.EventType == "expired"));
        }
        using var guest = ApiClient.Create(factory);
        Assert.Contains(published.Work.Slug, await guest.GetStringAsync($"/api/v1/public/catalog?q={unique}"));
        Assert.Contains($"/works/{published.Work.Slug}", await guest.GetStringAsync("/sitemap.xml"));
        Assert.Contains($"/works/{published.Work.Slug}", await guest.GetStringAsync("/rss.xml"));
    }

    [Fact]
    public async Task ExpiringOneOfTwoMoratoriumsDoesNotRestoreWork()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        var published = await F1TestHelper.PublishedAsync(factory, author, moderator, "Два ограничения F1");
        using var firstResponse = await F1TestHelper.CreateMoratoriumAsync(moderator, "work", published.Work.Id, 12);
        using var secondResponse = await F1TestHelper.CreateMoratoriumAsync(moderator, "work", published.Work.Id,
            isIndefinite: true);
        var first = await firstResponse.Content.ReadFromJsonAsync<MoratoriumDto>(TestJson.Options);
        using (var scope = factory.Services.CreateScope())
        {
            var processor = scope.ServiceProvider.GetRequiredService<IMoratoriumExpiryProcessor>();
            await processor.ProcessExpiredAsync(first!.EndsAt!.Value.AddMinutes(1));
            var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
            var work = await db.Set<Work>().SingleAsync(item => item.Id == published.Work.Id);
            Assert.False(work.IsSearchIndexVisible);
            Assert.False(work.PendingVisibilityReindex);
        }
        using var guest = ApiClient.Create(factory);
        using var detail = await guest.GetAsync($"/api/v1/public/works/{published.Work.Slug}");
        Assert.Equal(HttpStatusCode.NotFound, detail.StatusCode);
    }

    [Fact]
    public async Task ExpiryRestoresPublishedVersionNotNewDraft()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        var published = await F1TestHelper.PublishedAsync(factory, author, moderator, "Старая редакция F1");
        using var created = await F1TestHelper.CreateMoratoriumAsync(moderator, "work", published.Work.Id);
        var moratorium = await created.Content.ReadFromJsonAsync<MoratoriumDto>(TestJson.Options);
        await D1TestHelper.SaveDraftAsync(author, published.Part.Id,
            D1TestHelper.TextBlock("новая непроверенная правка F1"));
        using (var scope = factory.Services.CreateScope())
        {
            var processor = scope.ServiceProvider.GetRequiredService<IMoratoriumExpiryProcessor>();
            await processor.ProcessExpiredAsync(moratorium!.EndsAt!.Value.AddMinutes(1));
        }
        var json = await author.Client.GetStringAsync(
            $"/api/v1/public/works/{published.Work.Slug}/parts/{published.Part.Slug}");
        Assert.Contains($"Текст {published.Work.Title}", json);
        Assert.DoesNotContain("новая непроверенная правка F1", json);
        using var scopeAfter = factory.Services.CreateScope();
        var dbAfter = scopeAfter.ServiceProvider.GetRequiredService<MemorialDbContext>();
        Assert.Equal(published.Version.Id, await dbAfter.Set<WorkPart>().Where(item => item.Id == published.Part.Id)
            .Select(item => item.CurrentPublishedVersionId).SingleAsync());
    }

    [Fact]
    public async Task ManagedFileIsHiddenWithWorkMoratoriumButOwnerKeepsAccess()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        var published = await F1TestHelper.PublishedAsync(factory, author, moderator, "Медиа мораторий F1");
        var assetId = Guid.NewGuid();
        var key = $"images/{assetId:N}.png";
        factory.Fake.Put(key, [1, 2, 3]);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
            db.Add(new MediaAsset
            {
                Id = assetId,
                OwnerUserId = author.UserId,
                SourceType = MediaSourceType.ManagedS3,
                StorageKey = key,
                ContentType = "image/png",
                SizeBytes = 3,
                Status = MediaAssetStatus.Ready,
                IsPrivate = false,
                CreatedAt = DateTimeOffset.UtcNow,
                UpdatedAt = DateTimeOffset.UtcNow
            });
            db.Add(new WorkVersionMedia
            {
                WorkVersionId = published.Version.Id,
                WorkId = published.Work.Id,
                MediaAssetId = assetId
            });
            await db.SaveChangesAsync();
        }
        using var guest = ApiClient.Create(factory);
        using var visible = await guest.GetAsync($"/api/v1/media/{assetId}/file");
        Assert.Equal(HttpStatusCode.OK, visible.StatusCode);
        using var created = await F1TestHelper.CreateMoratoriumAsync(moderator, "work", published.Work.Id);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        using var hidden = await guest.GetAsync($"/api/v1/media/{assetId}/file");
        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
        using var owner = await author.Client.GetAsync($"/api/v1/media/{assetId}/file");
        Assert.Equal(HttpStatusCode.OK, owner.StatusCode);
    }
}

public sealed class MoratoriumReindexTestFactory : MemorialApiFactory
{
    public ReindexControl Control { get; } = new();

    protected override void ConfigureTestServices(IServiceCollection services)
    {
        services.Replace(ServiceDescriptor.Scoped<IWorkVisibilityIndexRebuilder>(provider =>
            new ControllableReindexer(Control, new WorkVisibilityIndexRebuilder(
                provider.GetRequiredService<MemorialDbContext>()))));
    }
}

public sealed class ReindexControl
{
    public bool ShouldFail { get; set; }
}

public sealed class ControllableReindexer(ReindexControl control, IWorkVisibilityIndexRebuilder inner)
    : IWorkVisibilityIndexRebuilder
{
    public Task RebuildWorkIndexAsync(Guid workId, DateTimeOffset utcNow, CancellationToken ct = default)
    {
        return control.ShouldFail ? throw new IOException("Planned reindex failure") : inner.RebuildWorkIndexAsync(workId, utcNow, ct);
    }
}

public sealed class FailedReindexTests(MoratoriumReindexTestFactory factory) : IClassFixture<MoratoriumReindexTestFactory>
{
    [Fact]
    public async Task FailedReindexKeepsWorkHiddenAndPendingUntilSuccessfulRetry()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        var unique = Guid.NewGuid().ToString("N")[..10];
        var work = await D1TestHelper.CreateWorkAsync(author, $"Ожидает индекс {unique}");
        var part = await D1TestHelper.CreatePartAsync(author, work.Id);
        await D1TestHelper.SaveDraftAsync(author, part.Id, D1TestHelper.TextBlock("Опубликованный текст"));
        await D1TestHelper.PublishAsync(author, moderator, work.Id);
        using var created = await F1TestHelper.CreateMoratoriumAsync(moderator, "work", work.Id);
        var moratorium = await created.Content.ReadFromJsonAsync<MoratoriumDto>(TestJson.Options);
        factory.Control.ShouldFail = true;
        using (var scope = factory.Services.CreateScope())
        {
            var processor = scope.ServiceProvider.GetRequiredService<IMoratoriumExpiryProcessor>();
            Assert.Equal(0, await processor.ProcessExpiredAsync(moratorium!.EndsAt!.Value.AddMinutes(1)));
            var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
            var stored = await db.Set<Work>().SingleAsync(item => item.Id == work.Id);
            Assert.False(stored.IsSearchIndexVisible);
            Assert.True(stored.PendingVisibilityReindex);
        }
        using var guest = ApiClient.Create(factory);
        Assert.DoesNotContain(work.Slug, await guest.GetStringAsync($"/api/v1/public/catalog?q={unique}"));
        Assert.DoesNotContain($"/works/{work.Slug}", await guest.GetStringAsync("/sitemap.xml"));
        factory.Control.ShouldFail = false;
        using (var scope = factory.Services.CreateScope())
        {
            var processor = scope.ServiceProvider.GetRequiredService<IMoratoriumExpiryProcessor>();
            Assert.Equal(1, await processor.ProcessExpiredAsync(moratorium.EndsAt!.Value.AddMinutes(2)));
            var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
            var stored = await db.Set<Work>().SingleAsync(item => item.Id == work.Id);
            Assert.True(stored.IsSearchIndexVisible);
            Assert.False(stored.PendingVisibilityReindex);
        }
        Assert.Contains(work.Slug, await guest.GetStringAsync($"/api/v1/public/catalog?q={unique}"));
        Assert.Contains($"/works/{work.Slug}", await guest.GetStringAsync("/rss.xml"));
    }
}
