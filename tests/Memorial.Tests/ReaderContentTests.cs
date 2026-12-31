using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Identity.Application;
using Memorial.Api.Modules.Reading.Application;
using Memorial.Api.Modules.Reading.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Memorial.Tests;

public sealed class ReaderContentTests(MediaApiFactory factory) : IClassFixture<MediaApiFactory>
{
    [Fact]
    public async Task FreeWorkBootstrapAndContentAreAvailableToGuest()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        var published = await E1TestHelper.CreatePublishedWorkAsync(factory, author, moderator, "Открытая читалка");
        using var guest = ApiClient.Create(factory);

        using var bootstrapResponse = await guest.GetAsync($"/api/v1/reader/works/{published.Work.Id}");
        Assert.Equal(HttpStatusCode.OK, bootstrapResponse.StatusCode);
        var bootstrap = await bootstrapResponse.Content.ReadFromJsonAsync<ReaderWorkDto>(TestJson.Options);
        Assert.False(bootstrap!.IsAuthenticated);
        Assert.True(bootstrap.CanReadFullText);
        Assert.Equal(published.Work.AuthorId, bootstrap.AuthorId);
        Assert.Equal(published.Part.Id, bootstrap.DefaultPartId);
        Assert.True(Assert.Single(bootstrap.Parts).Accessible);
        Assert.True(bootstrap.Parts[0].HasPublicText);

        using var contentResponse = await guest.GetAsync(
            $"/api/v1/reader/works/{published.Work.Id}/parts/{published.Part.Id}/content");
        Assert.Equal(HttpStatusCode.OK, contentResponse.StatusCode);
        AssertPrivateNoStore(contentResponse);
        var content = await contentResponse.Content.ReadFromJsonAsync<ReaderPartContentDto>(TestJson.Options);
        Assert.Equal(published.Version.Id, content!.WorkVersionId);
        Assert.Equal("block-1", Assert.Single(content.Blocks).BlockId);
        Assert.False(content.RestrictCopying);
        Assert.Null(content.DeliveryToken);
        Assert.False(content.IsPaidFullContent);
    }

    [Fact]
    public async Task SoftDeletedWorkReturns404OnBothReaderEndpoints()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        var published = await E1TestHelper.CreatePublishedWorkAsync(factory, author, moderator, "Скрытая читалка");
        using var deleted = await author.Client.PostAsJsonAsync(
            $"/api/v1/studio/works/{published.Work.Id}/soft-delete", new { reason = "Проверка" });
        Assert.Equal(HttpStatusCode.OK, deleted.StatusCode);
        using var guest = ApiClient.Create(factory);
        Assert.Equal(HttpStatusCode.NotFound,
            (await guest.GetAsync($"/api/v1/reader/works/{published.Work.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await guest.GetAsync(
            $"/api/v1/reader/works/{published.Work.Id}/parts/{published.Part.Id}/content")).StatusCode);
    }

    [Fact]
    public async Task DraftWorkIsNotExposedByReader()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        var work = await D1TestHelper.CreateWorkAsync(author, "Черновик читалки");
        var part = await D1TestHelper.CreatePartAsync(author, work.Id);
        await D1TestHelper.SaveDraftAsync(author, part.Id, D1TestHelper.TextBlock("Секретный черновик"));
        using var guest = ApiClient.Create(factory);
        Assert.Equal(HttpStatusCode.NotFound, (await guest.GetAsync($"/api/v1/reader/works/{work.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await guest.GetAsync(
            $"/api/v1/reader/works/{work.Id}/parts/{part.Id}/content")).StatusCode);
    }

    [Fact]
    public async Task PaidGuestGets403WithoutBlocksOrSecretText()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        var published = await E1TestHelper.CreatePublishedWorkAsync(
            factory, author, moderator, "Платный секрет", "paid", true);
        using var guest = ApiClient.Create(factory);
        using var response = await guest.GetAsync(
            $"/api/v1/reader/works/{published.Work.Id}/parts/{published.Part.Id}/content");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        AssertPrivateNoStore(response);
        Assert.Equal("paid_access_required", await D1TestHelper.ProblemCodeAsync(response));
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("Текст Платный секрет блок 1", body);
        Assert.DoesNotContain("\"blocks\"", body);
    }

    [Fact]
    public async Task PaidPreviewIsPublicWithoutDeliveryTokenOrCopyRestriction()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        var published = await E1TestHelper.CreatePublishedWorkAsync(
            factory, author, moderator, "Платное превью", "paid", true, isPreview: true);
        using var guest = ApiClient.Create(factory);
        using var response = await guest.GetAsync(
            $"/api/v1/reader/works/{published.Work.Id}/parts/{published.Part.Id}/content");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var content = await response.Content.ReadFromJsonAsync<ReaderPartContentDto>(TestJson.Options);
        Assert.True(content!.IsPreview);
        Assert.False(content.IsPaidFullContent);
        Assert.False(content.RestrictCopying);
        Assert.Null(content.DeliveryToken);
        Assert.NotEmpty(content.Blocks);
    }

    [Fact]
    public async Task PaidOwnerGetsFullContentAndOpaqueDeliveryToken()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        var published = await E1TestHelper.CreatePublishedWorkAsync(
            factory, author, moderator, "Платная владельца", "paid", true);
        using var response = await author.Client.GetAsync(
            $"/api/v1/reader/works/{published.Work.Id}/parts/{published.Part.Id}/content");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var content = await response.Content.ReadFromJsonAsync<ReaderPartContentDto>(TestJson.Options);
        Assert.True(content!.IsPaidFullContent);
        Assert.True(content.RestrictCopying);
        Assert.NotNull(content.DeliveryToken);
        Assert.Equal(43, content.DeliveryToken.Length);
        Assert.False(Guid.TryParse(content.DeliveryToken, out _));
    }

    [Fact]
    public async Task GrantedAccessRotatesOpaqueTokensAndStoresOnlyHashes()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        var published = await E1TestHelper.CreatePublishedWorkAsync(
            factory, author, moderator, "Доступ по покупке", "paid", true);
        using (var scope = factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IWorkAccessService>()
                .GrantAccessAsync(reader.UserId, published.Work.Id, "test");
        }

        var tokens = new List<string>();
        for (var index = 0; index < 2; index++)
        {
            using var response = await reader.Client.GetAsync(
                $"/api/v1/reader/works/{published.Work.Id}/parts/{published.Part.Id}/content");
            var content = await response.Content.ReadFromJsonAsync<ReaderPartContentDto>(TestJson.Options);
            Assert.True(content!.RestrictCopying);
            Assert.NotNull(content.DeliveryToken);
            Assert.DoesNotContain(reader.UserId.ToString(), content.DeliveryToken);
            Assert.DoesNotContain(reader.Email, content.DeliveryToken);
            Assert.False(Guid.TryParse(content.DeliveryToken, out _));
            tokens.Add(content.DeliveryToken);
        }

        Assert.NotEqual(tokens[0], tokens[1]);
        using var scope2 = factory.Services.CreateScope();
        var db = scope2.ServiceProvider.GetRequiredService<MemorialDbContext>();
        var records = await db.Set<DeliveryTokenRecord>().Where(item => item.UserId == reader.UserId).ToListAsync();
        Assert.Equal(2, records.Count);
        Assert.All(records, record => Assert.Equal(64, record.TokenHash.Length));
        Assert.All(tokens, token => Assert.DoesNotContain(records, record => record.TokenHash == token));
    }

    [Fact]
    public async Task PaidFullContentCanLeaveCopyingUnrestricted()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        var published = await E1TestHelper.CreatePublishedWorkAsync(
            factory, author, moderator, "Платная без ограничения", "paid");
        using var response = await author.Client.GetAsync(
            $"/api/v1/reader/works/{published.Work.Id}/parts/{published.Part.Id}/content");
        var content = await response.Content.ReadFromJsonAsync<ReaderPartContentDto>(TestJson.Options);
        Assert.False(content!.RestrictCopying);
        Assert.NotNull(content.DeliveryToken);
    }

    [Fact]
    public async Task MemorialContentNeverGetsDeliveryTokenOrCopyRestriction()
    {
        using var admin = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Admin]);
        var published = await E1TestHelper.CreatePublishedWorkAsync(
            factory, admin, admin, "Мемориальный платный режим", "paid", true, isMemorial: true);
        using var response = await admin.Client.GetAsync(
            $"/api/v1/reader/works/{published.Work.Id}/parts/{published.Part.Id}/content");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var content = await response.Content.ReadFromJsonAsync<ReaderPartContentDto>(TestJson.Options);
        Assert.False(content!.RestrictCopying);
        Assert.Null(content.DeliveryToken);
        Assert.False(content.IsPaidFullContent);
    }

    [Fact]
    public async Task MetadataOnlyBootstrapHasNoPartsOrDefaultPart()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        var published = await E1TestHelper.CreatePublishedWorkAsync(
            factory, author, moderator, "Только библиография", "metadataOnly");
        using var guest = ApiClient.Create(factory);
        using var response = await guest.GetAsync($"/api/v1/reader/works/{published.Work.Id}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var dto = await response.Content.ReadFromJsonAsync<ReaderWorkDto>(TestJson.Options);
        Assert.False(dto!.CanReadFullText);
        Assert.Empty(dto.Parts);
        Assert.Null(dto.DefaultPartId);
    }

    [Fact]
    public async Task PrivateEndpointsReturn401WithoutHtmlRedirect()
    {
        using var guest = ApiClient.Create(factory);
        using var library = await guest.GetAsync("/api/v1/library/items");
        Assert.Equal(HttpStatusCode.Unauthorized, library.StatusCode);
        Assert.DoesNotContain("<html", await library.Content.ReadAsStringAsync());
        using var sync = await guest.PostAsJsonAsync("/api/v1/reading/sync", new
        {
            commands = new[] { new { commandId = Guid.NewGuid() } }
        });
        Assert.Equal(HttpStatusCode.Unauthorized, sync.StatusCode);
        Assert.DoesNotContain("<html", await sync.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task SyncWithoutAntiforgeryReturns400()
    {
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        using var response = await reader.Client.PostWithoutAntiforgeryAsync(
            "/api/v1/reading/sync", JsonContent.Create(new { commands = Array.Empty<object>() }));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task LegacyPublicPartEndpointStillDoesNotExposePaidText()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        var published = await E1TestHelper.CreatePublishedWorkAsync(
            factory, author, moderator, "Старый публичный API", "paid", isPreview: true);
        using var guest = ApiClient.Create(factory);
        using var response = await guest.GetAsync(
            $"/api/v1/public/works/{published.Work.Slug}/parts/{published.Part.Slug}");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.DoesNotContain("Текст Старый публичный API", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task ReaderRejectsPartFromAnotherWork()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        var first = await E1TestHelper.CreatePublishedWorkAsync(factory, author, moderator, "Первая пара");
        var second = await E1TestHelper.CreatePublishedWorkAsync(factory, author, moderator, "Вторая пара");
        using var response = await author.Client.GetAsync(
            $"/api/v1/reader/works/{first.Work.Id}/parts/{second.Part.Id}/content");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        AssertPrivateNoStore(response);
    }

    private static void AssertPrivateNoStore(HttpResponseMessage response)
    {
        var value = string.Join(',', response.Headers.CacheControl?.ToString() ??
            string.Join(',', response.Headers.GetValues("Cache-Control")));
        Assert.Contains("private", value);
        Assert.Contains("no-store", value);
    }
}
