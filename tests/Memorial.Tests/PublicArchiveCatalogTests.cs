using System.Net;
using System.Text.Json;
using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Archive.Domain;
using Memorial.Api.Modules.Catalog.Domain;
using Memorial.Api.Modules.Catalog.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Memorial.Tests;

public sealed class PublicArchiveCatalogTests(MemorialApiFactory factory) : IClassFixture<MemorialApiFactory>
{
    [Fact]
    public async Task HomeReturnsPlatformWorksAndExactSummaryContract()
    {
        var json = await PublicTestData.GetSuccessStringAsync(factory, "/api/v1/public/home");
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var featured = root.GetProperty("featuredWorks").EnumerateArray().ToArray();
        Assert.NotEmpty(featured);
        Assert.All(featured, work => Assert.False(work.GetProperty("isMemorial").GetBoolean()));
        Assert.NotEmpty(root.GetProperty("latestWorks").EnumerateArray());
        Assert.Equal("/memorial", root.GetProperty("memorialTeaser").GetProperty("href").GetString());

        var expectedProperties = new HashSet<string>(StringComparer.Ordinal)
        {
            "id", "slug", "title", "type", "authorId", "authorName", "authorSlug", "annotation",
            "isbn", "publicationYear", "isCompleted", "accessModel", "isMemorial", "hasPublicText",
            "rightsStatus", "publishedAt", "updatedAt", "tags", "coverUrl", "coverAlt", "sourceUrl",
            "partCount"
        };
        var actualProperties = featured[0].EnumerateObject().Select(property => property.Name).ToHashSet(StringComparer.Ordinal);
        Assert.True(expectedProperties.SetEquals(actualProperties), string.Join(", ", actualProperties));
        Assert.Equal("confirmed", featured[0].GetProperty("rightsStatus").GetString());
        Assert.True(DateTimeOffset.TryParse(featured[0].GetProperty("updatedAt").GetString(), out _));
    }

    [Fact]
    public async Task MemorialReturnsOnlyConfirmedBiographyAndMetadataBibliography()
    {
        var json = await PublicTestData.GetSuccessStringAsync(factory, "/api/v1/public/memorial");
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        Assert.Equal("Валерий Егорович Свистунов", root.GetProperty("poetName").GetString());
        Assert.Equal("1947-01-17", root.GetProperty("bornOn").GetString());
        Assert.Equal("Донецк", root.GetProperty("birthPlace").GetString());
        Assert.DoesNotContain("живёт и сейчас", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotMatch(@"1947\s*[–—-]\s*\d{4}", json);

        var bibliography = root.GetProperty("bibliography").EnumerateArray().ToArray();
        Assert.Equal(11, bibliography.Length);
        Assert.All(bibliography, work =>
        {
            Assert.True(work.GetProperty("isMemorial").GetBoolean());
            Assert.Equal("metadataOnly", work.GetProperty("accessModel").GetString());
            Assert.False(work.GetProperty("hasPublicText").GetBoolean());
            Assert.Equal("pending", work.GetProperty("rightsStatus").GetString());
            Assert.Equal(0, work.GetProperty("partCount").GetInt32());
            Assert.Equal("https://stihi1941-1945.ru/item/svistunov-valerij", work.GetProperty("sourceUrl").GetString());
        });
        Assert.Contains(bibliography, work =>
            work.GetProperty("slug").GetString() == "svistunov-rossyp" &&
            work.GetProperty("publicationYear").ValueKind == JsonValueKind.Null);
    }

    [Fact]
    public async Task MemorialChronologyHasSourceForEveryEventAndNoSeededMedia()
    {
        var json = await PublicTestData.GetSuccessStringAsync(factory, "/api/v1/public/memorial");
        using var document = JsonDocument.Parse(json);
        var chronology = document.RootElement.GetProperty("chronology").EnumerateArray().ToArray();
        Assert.NotEmpty(chronology);
        Assert.All(chronology, item =>
        {
            Assert.False(string.IsNullOrWhiteSpace(item.GetProperty("sourceUrl").GetString()));
            Assert.False(string.IsNullOrWhiteSpace(item.GetProperty("sourceTitle").GetString()));
            Assert.Equal("verifiedBySource", item.GetProperty("verificationStatus").GetString());
        });
        Assert.Empty(document.RootElement.GetProperty("media").EnumerateArray());
    }

    [Fact]
    public async Task CatalogCombinesTypeAuthorAndAccessFilters()
    {
        var json = await PublicTestData.GetSuccessStringAsync(
            factory,
            "/api/v1/public/catalog?type=book&author=valeriy-egorovich-svistunov&access=metadataOnly");
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        Assert.Equal(11, root.GetProperty("total").GetInt32());
        Assert.All(root.GetProperty("items").EnumerateArray(), work =>
        {
            Assert.Equal("book", work.GetProperty("type").GetString());
            Assert.Equal("metadataOnly", work.GetProperty("accessModel").GetString());
            Assert.Equal("valeriy-egorovich-svistunov", work.GetProperty("authorSlug").GetString());
        });
    }

    [Fact]
    public async Task CatalogCombinesTagYearAndCompletionFilters()
    {
        var json = await PublicTestData.GetSuccessStringAsync(
            factory,
            "/api/v1/public/catalog?tag=%D0%BF%D1%80%D0%B8%D1%80%D0%BE%D0%B4%D0%B0&year=2023&completed=true");
        using var document = JsonDocument.Parse(json);
        var item = Assert.Single(document.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal("demo-sad-posle-dozhdya", item.GetProperty("slug").GetString());
        Assert.Equal(2023, item.GetProperty("publicationYear").GetInt32());
    }

    [Theory]
    [InlineData("%D0%B1%D0%B8%D0%B1%D0%BB%D0%B8%D0%BE%D0%B3%D1%80%D0%B0%D1%84%D0%B8%D1%8F", 11)]
    [InlineData("%D0%A4%D0%BE%D0%BD%D0%B0%D1%80%D0%B8", 1)]
    public async Task CatalogCollectionMatchesTagOrTitle(string collection, int expectedTotal)
    {
        var json = await PublicTestData.GetSuccessStringAsync(
            factory,
            $"/api/v1/public/catalog?collection={collection}");
        using var document = JsonDocument.Parse(json);
        Assert.Equal(expectedTotal, document.RootElement.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task CatalogAccessFilterDistinguishesFreePaidAndAnonymousText()
    {
        using var client = factory.CreateClient();
        using var freeResponse = await client.GetAsync("/api/v1/public/catalog?access=free&pageSize=50");
        using var paidResponse = await client.GetAsync("/api/v1/public/catalog?access=paid");
        var freeJson = await freeResponse.Content.ReadAsStringAsync();
        var paidJson = await paidResponse.Content.ReadAsStringAsync();
        using var freeDocument = JsonDocument.Parse(freeJson);
        using var paidDocument = JsonDocument.Parse(paidJson);

        var freeItems = freeDocument.RootElement.GetProperty("items").EnumerateArray().ToArray();
        Assert.Equal(4, freeItems.Length);
        Assert.All(freeItems, work => Assert.True(work.GetProperty("hasPublicText").GetBoolean()));
        var paid = Assert.Single(paidDocument.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal("paid-sample-platform", paid.GetProperty("slug").GetString());
        Assert.Equal("paid", paid.GetProperty("accessModel").GetString());
        Assert.False(paid.GetProperty("hasPublicText").GetBoolean());
    }

    [Theory]
    [InlineData("%D0%B4%D0%BE%D0%B6%D0%B4%D1%8F", "demo-sad-posle-dozhdya")]
    [InlineData("%D0%B5%D1%80%D0%B5%D1%81%D0%BA%D0%BE%D0%B2", "demo-sad-posle-dozhdya")]
    [InlineData("%D0%9B%D0%B8%D1%80%D0%B8%D1%87%D0%B5%D1%81%D0%BA%D0%B8%D0%B5", "demo-tetrad-severnogo-vetra")]
    public async Task CatalogSearchMatchesPartialTitleAnnotationOrAuthor(string query, string expectedSlug)
    {
        var json = await PublicTestData.GetSuccessStringAsync(factory, $"/api/v1/public/catalog?q={query}&pageSize=50");
        using var document = JsonDocument.Parse(json);
        Assert.Contains(
            document.RootElement.GetProperty("items").EnumerateArray(),
            work => work.GetProperty("slug").GetString() == expectedSlug);
    }

    [Fact]
    public async Task CatalogPaginationIsOneBasedAndPageSizeFiftyIsAccepted()
    {
        using var client = factory.CreateClient();
        using var firstResponse = await client.GetAsync("/api/v1/public/catalog?page=1&pageSize=2");
        using var secondResponse = await client.GetAsync("/api/v1/public/catalog?page=2&pageSize=2");
        using var maximumResponse = await client.GetAsync("/api/v1/public/catalog?page=1&pageSize=50");
        var firstJson = await firstResponse.Content.ReadAsStringAsync();
        var secondJson = await secondResponse.Content.ReadAsStringAsync();
        using var first = JsonDocument.Parse(firstJson);
        using var second = JsonDocument.Parse(secondJson);

        Assert.Equal(2, first.RootElement.GetProperty("items").GetArrayLength());
        Assert.Equal(1, first.RootElement.GetProperty("page").GetInt32());
        Assert.Equal(2, first.RootElement.GetProperty("pageSize").GetInt32());
        Assert.True(first.RootElement.GetProperty("total").GetInt32() >= 16);
        Assert.Equal(2, second.RootElement.GetProperty("page").GetInt32());
        Assert.NotEqual(
            first.RootElement.GetProperty("items")[0].GetProperty("id").GetGuid(),
            second.RootElement.GetProperty("items")[0].GetProperty("id").GetGuid());
        Assert.Equal(HttpStatusCode.OK, maximumResponse.StatusCode);
    }

    [Theory]
    [InlineData("/api/v1/public/catalog?pageSize=51")]
    [InlineData("/api/v1/public/catalog?page=0")]
    [InlineData("/api/v1/public/catalog?type=unknown")]
    [InlineData("/api/v1/public/catalog?access=private")]
    public async Task CatalogRejectsInvalidPaginationAndEnumFilters(string path)
    {
        using var client = factory.CreateClient();
        using var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task WorkDetailReturnsPublicTocCanonicalAndNavigationMetadata()
    {
        var json = await PublicTestData.GetSuccessStringAsync(
            factory,
            "/api/v1/public/works/demo-fonari-na-naberezhnoy");
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        Assert.Equal("/works/demo-fonari-na-naberezhnoy", root.GetProperty("canonicalPath").GetString());
        Assert.Equal("http://localhost:4200/works/demo-fonari-na-naberezhnoy", root.GetProperty("canonicalUrl").GetString());
        Assert.Equal(JsonValueKind.Null, root.GetProperty("movedFromSlug").ValueKind);
        Assert.True(root.GetProperty("indexable").GetBoolean());
        Assert.Equal("Каталог", root.GetProperty("breadcrumb")[0].GetProperty("name").GetString());
        Assert.Equal(2, root.GetProperty("work").GetProperty("partCount").GetInt32());
        var parts = root.GetProperty("parts").EnumerateArray().ToArray();
        Assert.Equal([1, 2], parts.Select(part => part.GetProperty("order").GetInt32()).ToArray());
        Assert.All(parts, part => Assert.True(part.GetProperty("hasPublicText").GetBoolean()));
        Assert.All(root.GetProperty("relatedWorks").EnumerateArray(), work =>
            Assert.NotEqual("hidden-draft-sample", work.GetProperty("slug").GetString()));
    }

    [Fact]
    public async Task MemorialWorkDetailIsIndexableWithoutTextAndUsesMemorialBreadcrumb()
    {
        var json = await PublicTestData.GetSuccessStringAsync(
            factory,
            "/api/v1/public/works/svistunov-kharakter-1979");
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        Assert.True(root.GetProperty("indexable").GetBoolean());
        Assert.False(root.GetProperty("work").GetProperty("hasPublicText").GetBoolean());
        Assert.Empty(root.GetProperty("parts").EnumerateArray());
        Assert.Equal("Мемориал", root.GetProperty("breadcrumb")[0].GetProperty("name").GetString());
        Assert.Equal("/memorial", root.GetProperty("breadcrumb")[0].GetProperty("path").GetString());
    }

    [Fact]
    public async Task OldSlugReturnsCurrentWorkWithMovedFromSlug()
    {
        const string oldSlug = "demo-sad-posle-dozhdya-old-test-slug";
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
            var workId = await db.Set<Work>()
                .Where(work => work.Slug == "demo-sad-posle-dozhdya")
                .Select(work => work.Id)
                .SingleAsync();
            db.Add(new WorkSlugHistory
            {
                Id = Guid.NewGuid(),
                WorkId = workId,
                OldSlug = oldSlug,
                CreatedAt = DateTimeOffset.UtcNow
            });
            await db.SaveChangesAsync();
        }

        var json = await PublicTestData.GetSuccessStringAsync(factory, $"/api/v1/public/works/{oldSlug}");
        using var document = JsonDocument.Parse(json);
        Assert.Equal(oldSlug, document.RootElement.GetProperty("movedFromSlug").GetString());
        Assert.Equal("/works/demo-sad-posle-dozhdya", document.RootElement.GetProperty("canonicalPath").GetString());
    }

    [Fact]
    public async Task TombstoneSlugReturnsGoneWithoutContent()
    {
        const string slug = "hard-deleted-test-tombstone";
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
            db.Add(new RemovedContentTombstone
            {
                Id = Guid.NewGuid(),
                OriginalSlug = slug,
                Kind = "work",
                RemovedAt = DateTimeOffset.UtcNow,
                ActorRole = "Admin"
            });
            await db.SaveChangesAsync();
        }

        using var client = factory.CreateClient();
        using var response = await client.GetAsync($"/api/v1/public/works/{slug}");
        var json = await response.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.Gone, response.StatusCode);
        using var document = JsonDocument.Parse(json);
        Assert.Equal(410, document.RootElement.GetProperty("status").GetInt32());
        Assert.Equal("Произведение удалено", document.RootElement.GetProperty("title").GetString());
    }

    [Theory]
    [InlineData("hidden-draft-sample")]
    [InlineData("hidden-softdeleted-sample")]
    [InlineData("unknown-public-work")]
    public async Task HiddenAndUnknownWorkSlugsReturnNotFound(string slug)
    {
        using var client = factory.CreateClient();
        using var response = await client.GetAsync($"/api/v1/public/works/{slug}");
        var json = await response.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.DoesNotContain("Draft", json, StringComparison.Ordinal);
        Assert.DoesNotContain("причин", json, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("hidden-draft-sample", "cherrovaya-glava")]
    [InlineData("hidden-softdeleted-sample", "udalennaya-glava")]
    [InlineData("svistunov-kharakter-1979", "unknown-archive-part")]
    [InlineData("unknown-public-work", "unknown-part")]
    public async Task HiddenMetadataOnlyAndUnknownPartUrlsReturnNotFound(string workSlug, string partSlug)
    {
        using var client = factory.CreateClient();
        using var response = await client.GetAsync($"/api/v1/public/works/{workSlug}/parts/{partSlug}");
        var json = await response.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.DoesNotContain(PublicContentSeeder.DraftTextMarker, json, StringComparison.Ordinal);
        Assert.DoesNotContain(PublicContentSeeder.DeletedTextMarker, json, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PaidWorkExposesMetadataButPartIsNotFound()
    {
        var detailJson = await PublicTestData.GetSuccessStringAsync(
            factory,
            "/api/v1/public/works/paid-sample-platform");
        using var document = JsonDocument.Parse(detailJson);
        Assert.False(document.RootElement.GetProperty("work").GetProperty("hasPublicText").GetBoolean());
        Assert.False(document.RootElement.GetProperty("parts")[0].GetProperty("hasPublicText").GetBoolean());
        Assert.DoesNotContain(PublicContentSeeder.PaidTextMarker, detailJson, StringComparison.Ordinal);

        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/api/v1/public/works/paid-sample-platform/parts/zakrytaya-glava");
        var partJson = await response.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.DoesNotContain(PublicContentSeeder.PaidTextMarker, partJson, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PartContentReturnsStableBlocksAndNextNavigation()
    {
        const string path = "/api/v1/public/works/demo-fonari-na-naberezhnoy/parts/pribytie";
        var firstJson = await PublicTestData.GetSuccessStringAsync(factory, path);
        var secondJson = await PublicTestData.GetSuccessStringAsync(factory, path);
        using var first = JsonDocument.Parse(firstJson);
        using var second = JsonDocument.Parse(secondJson);
        var root = first.RootElement;
        Assert.Equal("pribytie", root.GetProperty("partSlug").GetString());
        Assert.Equal(JsonValueKind.Null, root.GetProperty("previousPartPath").ValueKind);
        Assert.Equal("/works/demo-fonari-na-naberezhnoy/part/obratnyy-put", root.GetProperty("nextPartPath").GetString());
        Assert.Equal("heading", root.GetProperty("blocks")[0].GetProperty("type").GetString());
        Assert.Equal(2, root.GetProperty("blocks")[0].GetProperty("level").GetInt32());
        Assert.Equal(
            root.GetProperty("blocks")[0].GetProperty("blockId").GetString(),
            second.RootElement.GetProperty("blocks")[0].GetProperty("blockId").GetString());
        Assert.Equal(root.GetProperty("workVersionId").GetGuid(), second.RootElement.GetProperty("workVersionId").GetGuid());
        Assert.Equal("/works/demo-fonari-na-naberezhnoy/part/pribytie", root.GetProperty("canonicalPath").GetString());
    }

    [Fact]
    public async Task SecondPartHasPreviousNavigationAndNoNext()
    {
        var json = await PublicTestData.GetSuccessStringAsync(
            factory,
            "/api/v1/public/works/demo-fonari-na-naberezhnoy/parts/obratnyy-put");
        using var document = JsonDocument.Parse(json);
        Assert.Equal("/works/demo-fonari-na-naberezhnoy/part/pribytie", document.RootElement.GetProperty("previousPartPath").GetString());
        Assert.Equal(JsonValueKind.Null, document.RootElement.GetProperty("nextPartPath").ValueKind);
        Assert.Contains(document.RootElement.GetProperty("blocks").EnumerateArray(), block =>
            block.GetProperty("type").GetString() == "quote");
    }

    [Fact]
    public async Task NewerDraftVersionDoesNotReplaceCurrentPublishedText()
    {
        const string draftMarker = "НОВАЯ ЧЕРНОВАЯ РЕДАКЦИЯ 6C4E";
        Guid publishedVersionId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
            var part = await db.Set<WorkPart>()
                .Include(item => item.Work)
                .SingleAsync(item => item.Work.Slug == "demo-sad-posle-dozhdya");
            publishedVersionId = part.CurrentPublishedVersionId!.Value;
            db.Add(new WorkVersion
            {
                Id = Guid.NewGuid(),
                WorkPartId = part.Id,
                WorkId = part.WorkId,
                VersionNumber = 2,
                Blocks =
                [
                    new ContentBlock
                    {
                        BlockId = Guid.NewGuid().ToString("N"),
                        Type = ContentBlockType.Text,
                        Text = draftMarker
                    }
                ],
                ChangeSummary = "Черновик, не назначенный текущей публикацией.",
                CreatedAt = DateTimeOffset.UtcNow
            });
            await db.SaveChangesAsync();
        }

        var json = await PublicTestData.GetSuccessStringAsync(
            factory,
            "/api/v1/public/works/demo-sad-posle-dozhdya/parts/sad-posle-dozhdya");
        using var document = JsonDocument.Parse(json);
        Assert.Equal(publishedVersionId, document.RootElement.GetProperty("workVersionId").GetGuid());
        Assert.DoesNotContain(draftMarker, json, StringComparison.Ordinal);
        Assert.Contains("Под дождём ожил", json, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ArchiveMediaRequiresTranscriptAndAltForPublicProjection()
    {
        await InsertMediaAsync(
            "valid-manuscript-test",
            ArchiveMediaKind.Manuscript,
            "Рукописная страница",
            "Текст страницы [неразборчиво]; редакционная расшифровка.",
            true);
        await InsertMediaAsync(
            "manuscript-without-transcript-test",
            ArchiveMediaKind.Manuscript,
            "Рукописная страница без расшифровки",
            null,
            true);
        await InsertMediaAsync(
            "photograph-without-alt-test",
            ArchiveMediaKind.Photograph,
            string.Empty,
            null,
            true);

        var json = await PublicTestData.GetSuccessStringAsync(factory, "/api/v1/public/memorial");
        using var document = JsonDocument.Parse(json);
        var media = document.RootElement.GetProperty("media").EnumerateArray().ToArray();
        var manuscript = Assert.Single(media, item => item.GetProperty("title").GetString() == "valid-manuscript-test");
        Assert.Equal("manuscript", manuscript.GetProperty("kind").GetString());
        Assert.Contains("[неразборчиво]", manuscript.GetProperty("transcript").GetString(), StringComparison.Ordinal);
        Assert.DoesNotContain(media, item => item.GetProperty("title").GetString() == "manuscript-without-transcript-test");
        Assert.DoesNotContain(media, item => item.GetProperty("title").GetString() == "photograph-without-alt-test");
    }

    [Fact]
    public async Task ArchiveAudioWithTranscriptReturnsDurationAndUnpublishedAudioStaysHidden()
    {
        await InsertMediaAsync(
            "valid-audio-test",
            ArchiveMediaKind.Audio,
            "Аудиозапись чтения",
            "Расшифровка аудиозаписи.",
            true,
            125);
        await InsertMediaAsync(
            "unpublished-audio-test",
            ArchiveMediaKind.Audio,
            "Неопубликованная аудиозапись",
            "Расшифровка аудиозаписи.",
            false,
            50);

        var json = await PublicTestData.GetSuccessStringAsync(factory, "/api/v1/public/memorial");
        using var document = JsonDocument.Parse(json);
        var media = document.RootElement.GetProperty("media").EnumerateArray().ToArray();
        var audio = Assert.Single(media, item => item.GetProperty("title").GetString() == "valid-audio-test");
        Assert.Equal("audio", audio.GetProperty("kind").GetString());
        Assert.Equal(125, audio.GetProperty("durationSeconds").GetInt32());
        Assert.DoesNotContain(media, item => item.GetProperty("title").GetString() == "unpublished-audio-test");
    }

    [Fact]
    public async Task PublicContentSeederIsIdempotent()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
        var authorCount = await db.Set<Author>().CountAsync();
        var workCount = await db.Set<Work>().CountAsync();
        var eventCount = await db.Set<ChronologyEvent>().CountAsync();

        await PublicContentSeeder.SeedAsync(factory.Services);

        Assert.Equal(authorCount, await db.Set<Author>().CountAsync());
        Assert.Equal(workCount, await db.Set<Work>().CountAsync());
        Assert.Equal(eventCount, await db.Set<ChronologyEvent>().CountAsync());
    }

    private async Task InsertMediaAsync(
        string title,
        ArchiveMediaKind kind,
        string alt,
        string? transcript,
        bool isPublished,
        int? durationSeconds = null)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
        db.Add(new ArchiveMediaItem
        {
            Id = Guid.NewGuid(),
            Kind = kind,
            Title = title,
            Url = $"/media/tests/{title}",
            Alt = alt,
            Caption = "Тестовая подпись.",
            SourceUrl = "https://example.com/source",
            Rights = "Тестовое разрешение на публикацию.",
            Transcript = transcript,
            TranscriptVerified = transcript is not null,
            DurationSeconds = durationSeconds,
            IsPublished = isPublished,
            SortOrder = 100,
            UpdatedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();
    }
}
