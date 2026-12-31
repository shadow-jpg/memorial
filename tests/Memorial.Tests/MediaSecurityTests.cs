using System.Net;
using System.Net.Http.Json;
using ImageMagick;
using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Identity.Application;
using Memorial.Api.Modules.Media.Application;
using Memorial.Api.Modules.Media.Domain;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Memorial.Tests;

public sealed class MediaSecurityTests(MediaApiFactory factory) : IClassFixture<MediaApiFactory>
{
    [Fact]
    public async Task SvgUploadIsRejectedBeforeStorageCall()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var response = await author.Client.PostAsJsonAsync("/api/v1/media/uploads", new
        {
            fileName = "vector.svg",
            contentType = "image/svg+xml",
            sizeBytes = 100,
            alt = "SVG",
            rights = "CC BY"
        });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task FakePngIsRejectedAndNeverServed()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        var (asset, key) = await CreateUploadAsync(author, "image/png", false);
        factory.Fake.Put(key, "<html>not an image</html>"u8.ToArray());
        using var response = await author.Client.PostAsync($"/api/v1/media/{asset.Id}/complete");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("invalid_image", await D1TestHelper.ProblemCodeAsync(response));
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
        Assert.Equal(MediaAssetStatus.Rejected,
            await db.Set<MediaAsset>().Where(item => item.Id == asset.Id).Select(item => item.Status).SingleAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await author.Client.GetAsync($"/api/v1/media/{asset.Id}/file")).StatusCode);
    }

    [Theory]
    [InlineData("image/jpeg", MagickFormat.Jpeg)]
    [InlineData("image/png", MagickFormat.Png)]
    [InlineData("image/webp", MagickFormat.WebP)]
    public async Task RealImageIsDecodedCleanedAndReady(string contentType, MagickFormat format)
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        var bytes = CreateImage(format);
        var (asset, key) = await CreateUploadAsync(author, contentType, false, bytes.LongLength);
        factory.Fake.Put(key, bytes);
        using var response = await author.Client.PostAsync($"/api/v1/media/{asset.Id}/complete");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var ready = await response.Content.ReadFromJsonAsync<MediaAssetDto>(TestJson.Options);
        Assert.Equal(MediaAssetStatus.Ready, ready!.Status);
        Assert.Equal(4, ready.Width);
        Assert.Equal(3, ready.Height);
        Assert.Equal(64, ready.Sha256!.Length);
        Assert.True(ready.SizeBytes > 0);
        using var decoded = new MagickImage(factory.Fake.Objects[key]);
        Assert.Equal(4u, decoded.Width);
        Assert.Equal(3u, decoded.Height);
    }

    [Fact]
    public async Task WebpBeyondDimensionLimitIsRejectedBeforeItBecomesReady()
    {
        using var owner = await D1TestHelper.CreateUserAsync(factory);
        using var image = new MagickImage(MagickColors.White, 12_001, 1) { Format = MagickFormat.WebP };
        using var stream = new MemoryStream();
        image.Write(stream);
        var bytes = stream.ToArray();
        var (asset, key) = await CreateUploadAsync(owner, "image/webp", true, bytes.LongLength);
        factory.Fake.Put(key, bytes);

        using var response = await owner.Client.PostAsync($"/api/v1/media/{asset.Id}/complete");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("invalid_image", await D1TestHelper.ProblemCodeAsync(response));
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
        Assert.Equal(MediaAssetStatus.Rejected,
            await db.Set<MediaAsset>().Where(item => item.Id == asset.Id).Select(item => item.Status).SingleAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await owner.Client.GetAsync($"/api/v1/media/{asset.Id}/file")).StatusCode);
    }

    [Fact]
    public async Task JpegExifIsRemovedAndPrivateFileAuthorizationIsEnforced()
    {
        using var owner = await D1TestHelper.CreateUserAsync(factory);
        using var other = await D1TestHelper.CreateUserAsync(factory);
        using var guest = ApiClient.Create(factory);
        var bytes = CreateImage(MagickFormat.Jpeg, withExif: true);
        var (asset, key) = await CreateUploadAsync(owner, "image/jpeg", true, bytes.LongLength);
        factory.Fake.Put(key, bytes);
        using var complete = await owner.Client.PostAsync($"/api/v1/media/{asset.Id}/complete");
        Assert.Equal(HttpStatusCode.OK, complete.StatusCode);
        using var cleaned = new MagickImage(factory.Fake.Objects[key]);
        Assert.Null(cleaned.GetExifProfile());

        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.GetAsync($"/api/v1/media/{asset.Id}/file")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.Client.GetAsync($"/api/v1/media/{asset.Id}/file")).StatusCode);
        using var ownerFile = await owner.Client.GetAsync($"/api/v1/media/{asset.Id}/file");
        Assert.Equal(HttpStatusCode.OK, ownerFile.StatusCode);
        Assert.Contains("private", ownerFile.Headers.GetValues("Cache-Control").Single());
        Assert.Equal("nosniff", ownerFile.Headers.GetValues("X-Content-Type-Options").Single());
    }

    [Fact]
    public async Task PublicFileIsAvailableToGuestWithPrivateCacheAndNosniff()
    {
        using var owner = await D1TestHelper.CreateUserAsync(factory);
        using var guest = ApiClient.Create(factory);
        var bytes = CreateImage(MagickFormat.Png);
        var (asset, key) = await CreateUploadAsync(owner, "image/png", false, bytes.LongLength);
        factory.Fake.Put(key, bytes);
        await owner.Client.PostAsync($"/api/v1/media/{asset.Id}/complete");
        using var response = await guest.GetAsync($"/api/v1/media/{asset.Id}/file");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("private", response.Headers.GetValues("Cache-Control").Single());
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("image/png", response.Content.Headers.ContentType!.MediaType);
    }

    [Fact]
    public async Task PendingAndDeletedAssetsReturn404EvenToOwner()
    {
        using var owner = await D1TestHelper.CreateUserAsync(factory);
        var (asset, key) = await CreateUploadAsync(owner, "image/png", false);
        factory.Fake.Put(key, CreateImage(MagickFormat.Png));
        Assert.Equal(HttpStatusCode.NotFound, (await owner.Client.GetAsync($"/api/v1/media/{asset.Id}/file")).StatusCode);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
            var tracked = await db.Set<MediaAsset>().SingleAsync(item => item.Id == asset.Id);
            tracked.DeletedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();
        }

        Assert.Equal(HttpStatusCode.NotFound, (await owner.Client.GetAsync($"/api/v1/media/{asset.Id}/file")).StatusCode);
    }

    [Fact]
    public async Task ExternalMediaIsStoredWithoutDownloadingAndRedirectsSafely()
    {
        using var owner = await D1TestHelper.CreateUserAsync(factory);
        using var guest = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        using var response = await owner.Client.PostAsJsonAsync("/api/v1/media/external", new
        {
            externalUrl = "https://cdn.example.org/pic.jpg",
            alt = "Внешнее изображение",
            rights = "CC BY"
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var asset = await response.Content.ReadFromJsonAsync<MediaAssetDto>(TestJson.Options);
        Assert.Equal("https://cdn.example.org/pic.jpg", asset!.Url);
        Assert.True(asset.IsExternal);
        Assert.Equal("cdn.example.org", asset.Source);
        Assert.DoesNotContain(factory.Fake.Objects.Keys, key => key.Contains(asset.Id.ToString("N"), StringComparison.Ordinal));
        using var file = await guest.GetAsync($"/api/v1/media/{asset.Id}/file");
        Assert.Equal(HttpStatusCode.Found, file.StatusCode);
        Assert.Equal(new Uri(asset.Url), file.Headers.Location);

        using var makePrivate = await owner.Client.PostAsJsonAsync(
            $"/api/v1/media/{asset.Id}/visibility", new { isPrivate = true });
        Assert.Equal(HttpStatusCode.OK, makePrivate.StatusCode);
        using var privateFile = await guest.GetAsync($"/api/v1/media/{asset.Id}/file");
        Assert.Equal(HttpStatusCode.Unauthorized, privateFile.StatusCode);
    }

    [Theory]
    [InlineData("file:///C:/x.png")]
    [InlineData("http://example.com/a.png")]
    [InlineData("https://127.0.0.1/a.png")]
    [InlineData("https://[::1]/a")]
    [InlineData("https://[::ffff:127.0.0.1]/a")]
    [InlineData("https://169.254.169.254/latest")]
    [InlineData("https://10.0.0.5/a")]
    [InlineData("https://user:pass@example.com/a")]
    [InlineData("https://localhost/a")]
    [InlineData("https://service.internal/a")]
    public async Task ExternalMediaRejectsUnsafeUrls(string url)
    {
        Assert.False(ExternalMediaUrlValidator.TryValidate(url, out _));
        using var owner = await D1TestHelper.CreateUserAsync(factory);
        using var response = await owner.Client.PostAsJsonAsync("/api/v1/media/external", new
        {
            externalUrl = url,
            alt = "Небезопасное",
            rights = "CC BY"
        });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task ExternalValidatorAcceptsPublicHttps()
    {
        Assert.True(ExternalMediaUrlValidator.TryValidate("https://good.example.com/a.png", out var error));
        Assert.Null(error);
    }

    [Fact]
    public async Task MetadataAndVisibilityAreRestrictedToOwner()
    {
        using var owner = await D1TestHelper.CreateUserAsync(factory);
        using var other = await D1TestHelper.CreateUserAsync(factory);
        var bytes = CreateImage(MagickFormat.Png);
        var (asset, key) = await CreateUploadAsync(owner, "image/png", true, bytes.LongLength);
        factory.Fake.Put(key, bytes);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.Client.GetAsync($"/api/v1/media/{asset.Id}")).StatusCode);
        using var response = await other.Client.PostAsJsonAsync(
            $"/api/v1/media/{asset.Id}/visibility", new { isPrivate = false });
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task PublishedImageFollowsWorkSoftDeleteAndRestoreForGuests()
    {
        using var owner = await D1TestHelper.CreateUserAsync(factory);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        using var guest = ApiClient.Create(factory);
        var bytes = CreateImage(MagickFormat.Png);
        var (asset, key) = await CreateUploadAsync(owner, "image/png", true, bytes.LongLength);
        factory.Fake.Put(key, bytes);
        using var complete = await owner.Client.PostAsync($"/api/v1/media/{asset.Id}/complete");
        Assert.Equal(HttpStatusCode.OK, complete.StatusCode);
        var work = await D1TestHelper.CreateWorkAsync(owner, "Скрытие опубликованной картинки");
        var part = await D1TestHelper.CreatePartAsync(owner, work.Id);
        await D1TestHelper.SaveDraftAsync(
            owner, part.Id, D1TestHelper.TextBlock("Публичный текст"), D1TestHelper.ImageBlock(asset.Id));
        await D1TestHelper.PublishAsync(owner, moderator, work.Id);
        Assert.Equal(HttpStatusCode.OK, (await guest.GetAsync($"/api/v1/media/{asset.Id}/file")).StatusCode);

        using var softDelete = await owner.Client.PostAsJsonAsync(
            $"/api/v1/studio/works/{work.Id}/soft-delete", new { reason = "Временное скрытие" });
        Assert.Equal(HttpStatusCode.OK, softDelete.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await guest.GetAsync($"/api/v1/media/{asset.Id}/file")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await owner.Client.GetAsync($"/api/v1/media/{asset.Id}/file")).StatusCode);

        using var restore = await owner.Client.PostAsJsonAsync(
            $"/api/v1/studio/works/{work.Id}/restore", new { });
        Assert.Equal(HttpStatusCode.OK, restore.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await guest.GetAsync($"/api/v1/media/{asset.Id}/file")).StatusCode);
    }

    private async Task<(MediaAssetDto Asset, string Key)> CreateUploadAsync(
        TestAccount account,
        string contentType,
        bool isPrivate,
        long? size = null)
    {
        using var response = await account.Client.PostAsJsonAsync("/api/v1/media/uploads", new
        {
            fileName = "image.bin",
            contentType,
            sizeBytes = size ?? 1000,
            alt = "Тестовое изображение",
            rights = "Права подтверждены",
            isPrivate
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var upload = await response.Content.ReadFromJsonAsync<MediaUploadResponse>(TestJson.Options);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
        var key = await db.Set<MediaAsset>().Where(item => item.Id == upload!.Asset.Id)
            .Select(item => item.StorageKey).SingleAsync();
        return (upload!.Asset, key!);
    }

    private static byte[] CreateImage(MagickFormat format, bool withExif = false)
    {
        using var image = new MagickImage(MagickColors.CornflowerBlue, 4, 3);
        image.Format = format;
        if (withExif)
        {
            var profile = new ExifProfile();
            profile.SetValue(ExifTag.DateTimeOriginal, "2024:01:02 03:04:05");
            image.SetProfile(profile);
        }

        using var output = new MemoryStream();
        image.Write(output);
        return output.ToArray();
    }
}
