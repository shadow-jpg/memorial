using System.Net;
using System.Net.Http.Json;
using ImageMagick;
using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Catalog.Application;
using Memorial.Api.Modules.Catalog.Domain;
using Memorial.Api.Modules.Identity.Api;
using Memorial.Api.Modules.Identity.Application;
using Memorial.Api.Modules.Identity.Domain;
using Memorial.Api.Modules.Media.Application;
using Memorial.Api.Modules.Media.Domain;
using Memorial.Api.Modules.Publishing.Application;
using Memorial.Api.Modules.Publishing.Domain;
using Memorial.Api.Shared.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Memorial.Tests;

public sealed class DeletionPolicyTests(MediaApiFactory factory) : IClassFixture<MediaApiFactory>
{
    [Fact]
    public async Task ModeratorCannotSoftPreviewOrHardDeleteOwnOrForeignWork()
    {
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        using var author = await D1TestHelper.CreateUserAsync(factory);
        var own = await D1TestHelper.CreateWorkAsync(moderator, "Книга модератора");
        var foreign = await D1TestHelper.CreateWorkAsync(author, "Чужая книга");
        foreach (var work in new[] { own, foreign })
        {
            using var soft = await moderator.Client.PostAsJsonAsync(
                $"/api/v1/studio/works/{work.Id}/soft-delete", new { reason = "Нет полномочий" });
            Assert.Equal(HttpStatusCode.Forbidden, soft.StatusCode);
            Assert.Equal("moderator_delete_forbidden", await D1TestHelper.ProblemCodeAsync(soft));
            using var softPreview = await moderator.Client.PostAsJsonAsync(
                $"/api/v1/studio/works/{work.Id}/deletion-preview", new { mode = "soft" });
            Assert.Equal(HttpStatusCode.Forbidden, softPreview.StatusCode);
            Assert.Equal("moderator_delete_forbidden", await D1TestHelper.ProblemCodeAsync(softPreview));
            using var preview = await moderator.Client.PostAsJsonAsync(
                $"/api/v1/studio/works/{work.Id}/deletion-preview", new { mode = "hard" });
            Assert.Equal(HttpStatusCode.Forbidden, preview.StatusCode);
            using var hard = await moderator.Client.PostAsJsonAsync(
                $"/api/v1/studio/works/{work.Id}/hard-delete", new
                {
                    confirmationToken = "invalid",
                    exactTitle = work.Title,
                    password = TestAccount.Password
                });
            Assert.Equal(HttpStatusCode.Forbidden, hard.StatusCode);
        }
    }

    [Fact]
    public async Task ModeratorCannotSoftPreviewOrHardDeletePart()
    {
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        using var author = await D1TestHelper.CreateUserAsync(factory);
        var own = await D1TestHelper.CreateWorkAsync(moderator, "Книга модератора с главой");
        var foreign = await D1TestHelper.CreateWorkAsync(author, "Чужая книга с главой");
        var ownPart = await D1TestHelper.CreatePartAsync(moderator, own.Id);
        var foreignPart = await D1TestHelper.CreatePartAsync(author, foreign.Id);
        foreach (var part in new[] { ownPart, foreignPart })
        {
            using var soft = await moderator.Client.PostAsJsonAsync(
                $"/api/v1/studio/parts/{part.Id}/soft-delete", new { reason = "Нет полномочий" });
            Assert.Equal(HttpStatusCode.Forbidden, soft.StatusCode);
            foreach (var mode in new[] { "soft", "hard" })
            {
                using var preview = await moderator.Client.PostAsJsonAsync(
                    $"/api/v1/studio/parts/{part.Id}/deletion-preview", new { mode });
                Assert.Equal(HttpStatusCode.Forbidden, preview.StatusCode);
                Assert.Equal("moderator_delete_forbidden", await D1TestHelper.ProblemCodeAsync(preview));
            }
            using var hard = await moderator.Client.PostAsJsonAsync(
                $"/api/v1/studio/parts/{part.Id}/hard-delete", new
                {
                    confirmationToken = "invalid",
                    exactTitle = part.Title,
                    password = TestAccount.Password
                });
            Assert.Equal(HttpStatusCode.Forbidden, hard.StatusCode);
        }
    }

    [Fact]
    public async Task AdminCanSoftAndHardDeleteMemorialWork()
    {
        using var admin = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Admin]);
        var work = await D1TestHelper.CreateWorkAsync(admin, "Архивная тестовая запись", isMemorial: true);
        using var soft = await admin.Client.PostAsJsonAsync(
            $"/api/v1/studio/works/{work.Id}/soft-delete", new { reason = "Административная проверка" });
        Assert.Equal(HttpStatusCode.OK, soft.StatusCode);
        await admin.Client.PostAsync($"/api/v1/studio/works/{work.Id}/restore");
        var preview = await Preview(admin, work.Id, "work");
        using var hard = await HardDelete(admin, work.Id, "work", preview.ConfirmationToken!, work.Title, null);
        Assert.Equal(HttpStatusCode.OK, hard.StatusCode);
    }

    [Fact]
    public async Task ForeignAuthorAndGuestCannotDeleteAnotherUsersWork()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var other = await D1TestHelper.CreateUserAsync(factory);
        using var guest = ApiClient.Create(factory);
        var work = await D1TestHelper.CreateWorkAsync(author);
        using var foreign = await other.Client.PostAsJsonAsync(
            $"/api/v1/studio/works/{work.Id}/soft-delete", new { reason = "Чужой" });
        Assert.Equal(HttpStatusCode.Forbidden, foreign.StatusCode);
        Assert.Equal("not_owner", await D1TestHelper.ProblemCodeAsync(foreign));
        using var preview = await other.Client.PostAsJsonAsync(
            $"/api/v1/studio/works/{work.Id}/deletion-preview", new { mode = "hard" });
        Assert.Equal(HttpStatusCode.Forbidden, preview.StatusCode);
        using var guestResponse = await guest.PostAsJsonAsync(
            $"/api/v1/studio/works/{work.Id}/soft-delete", new { reason = "Гость" });
        Assert.Equal(HttpStatusCode.Unauthorized, guestResponse.StatusCode);
    }

    [Fact]
    public async Task ActiveReviewLocksAuthorDeleteUntilModerationEnds()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        var work = await D1TestHelper.CreateWorkAsync(author);
        var part = await D1TestHelper.CreatePartAsync(author, work.Id);
        await D1TestHelper.SaveDraftAsync(author, part.Id, D1TestHelper.TextBlock("Текст"));
        await D1TestHelper.SubmitAsync(author, work.Id);
        using var locked = await author.Client.PostAsJsonAsync(
            $"/api/v1/studio/works/{work.Id}/soft-delete", new { reason = "Во время review" });
        Assert.Equal(HttpStatusCode.Forbidden, locked.StatusCode);
        Assert.Equal("active_review_lock", await D1TestHelper.ProblemCodeAsync(locked));
        using var preview = await author.Client.PostAsJsonAsync(
            $"/api/v1/studio/works/{work.Id}/deletion-preview", new { mode = "hard" });
        Assert.Equal(HttpStatusCode.Forbidden, preview.StatusCode);
        await moderator.Client.PostAsJsonAsync(
            $"/api/v1/moderation/submissions/{work.Id}/reject", new { reason = "Нужна доработка" });
        using var unlocked = await author.Client.PostAsJsonAsync(
            $"/api/v1/studio/works/{work.Id}/soft-delete", new { reason = "После review" });
        Assert.Equal(HttpStatusCode.OK, unlocked.StatusCode);
    }

    [Fact]
    public async Task SoftDeleteRestorePreservesOrdersVersionsAndIndividuallyHiddenPart()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        var work = await D1TestHelper.CreateWorkAsync(author, "Восстановление структуры");
        var first = await D1TestHelper.CreatePartAsync(author, work.Id, "Первая");
        var second = await D1TestHelper.CreatePartAsync(author, work.Id, "Вторая");
        await D1TestHelper.SaveDraftAsync(author, first.Id, D1TestHelper.TextBlock("Первая публичная"));
        await D1TestHelper.SaveDraftAsync(author, second.Id, D1TestHelper.TextBlock("Вторая публичная"));
        await D1TestHelper.PublishAsync(author, moderator, work.Id);
        var firstPublic = await ReadPublicPart(work.Slug, first.Slug);
        var secondPublic = await ReadPublicPart(work.Slug, second.Slug);
        Assert.Equal($"/works/{work.Slug}/part/{second.Slug}", firstPublic.NextPartPath);

        await author.Client.PostAsJsonAsync($"/api/v1/studio/parts/{second.Id}/soft-delete", new { reason = "Отдельно" });
        using var detailAfterPart = await author.Client.GetAsync($"/api/v1/public/works/{work.Slug}");
        var detail = await detailAfterPart.Content.ReadFromJsonAsync<WorkDetailDto>(TestJson.Options);
        Assert.Single(detail!.Parts);
        Assert.Equal(1, detail.Work.PartCount);
        firstPublic = await ReadPublicPart(work.Slug, first.Slug);
        Assert.Null(firstPublic.NextPartPath);
        Assert.Equal(HttpStatusCode.NotFound,
            (await author.Client.GetAsync($"/api/v1/public/works/{work.Slug}/parts/{second.Slug}")).StatusCode);

        await author.Client.PostAsJsonAsync($"/api/v1/studio/works/{work.Id}/soft-delete", new { reason = "Вся книга" });
        Assert.Equal(HttpStatusCode.NotFound, (await author.Client.GetAsync($"/api/v1/public/works/{work.Slug}")).StatusCode);
        Assert.DoesNotContain(work.Slug, await author.Client.GetStringAsync("/sitemap.xml"));
        Assert.DoesNotContain(work.Slug, await author.Client.GetStringAsync("/rss.xml"));
        Assert.DoesNotContain(work.Slug, await author.Client.GetStringAsync("/api/v1/public/catalog"));

        await author.Client.PostAsync($"/api/v1/studio/works/{work.Id}/restore");
        Assert.Equal(HttpStatusCode.OK, (await author.Client.GetAsync($"/api/v1/public/works/{work.Slug}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await author.Client.GetAsync($"/api/v1/public/works/{work.Slug}/parts/{second.Slug}")).StatusCode);
        firstPublic = await ReadPublicPart(work.Slug, first.Slug);
        Assert.Equal(1, firstPublic.Order);
        await author.Client.PostAsync($"/api/v1/studio/parts/{second.Id}/restore");
        secondPublic = await ReadPublicPart(work.Slug, second.Slug);
        Assert.Equal(2, secondPublic.Order);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
        var secondId = await db.Set<WorkPart>().Where(part => part.Id == second.Id)
            .Select(part => part.CurrentPublishedVersionId).SingleAsync();
        Assert.NotNull(secondId);
    }

    [Fact]
    public async Task HardDeleteRequiresTitleAndReauthCreates410ForCurrentAndHistoricalSlugAndIsIdempotent()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        var work = await D1TestHelper.CreateWorkAsync(author, "Необратимое удаление");
        var part = await D1TestHelper.CreatePartAsync(author, work.Id);
        await D1TestHelper.SaveDraftAsync(author, part.Id, D1TestHelper.TextBlock("Публичный текст"));
        await D1TestHelper.PublishAsync(author, moderator, work.Id);
        var oldSlug = work.Slug;
        using var rename = await author.Client.PutAsJsonAsync(
            $"/api/v1/studio/works/{work.Id}", new { slug = "renamed-before-hard-delete" });
        Assert.Equal(HttpStatusCode.OK, rename.StatusCode);
        var preview = await Preview(author, work.Id, "work");
        Assert.Equal(1, preview.Impact.Chapters);
        Assert.Equal(1, preview.Impact.Versions);
        Assert.True(preview.RequiresExactTitle);
        Assert.True(preview.RequiresReauthentication);
        Assert.False(string.IsNullOrWhiteSpace(preview.ConfirmationToken));

        using var empty = await HardDelete(author, work.Id, "work", preview.ConfirmationToken!, "", null);
        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);
        Assert.Equal("title_mismatch", await D1TestHelper.ProblemCodeAsync(empty));
        using var wrongTitle = await HardDelete(author, work.Id, "work", preview.ConfirmationToken!, "Неверно", null);
        Assert.Equal(HttpStatusCode.BadRequest, wrongTitle.StatusCode);
        using var noPassword = await HardDelete(author, work.Id, "work", preview.ConfirmationToken!, work.Title, null);
        Assert.Equal(HttpStatusCode.Forbidden, noPassword.StatusCode);
        Assert.Equal("reauthentication_required", await D1TestHelper.ProblemCodeAsync(noPassword));
        using var wrongPassword = await HardDelete(author, work.Id, "work", preview.ConfirmationToken!, work.Title, "Wrong-password-12345");
        Assert.Equal(HttpStatusCode.Forbidden, wrongPassword.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await author.Client.GetAsync("/api/v1/public/works/renamed-before-hard-delete")).StatusCode);

        using var deleted = await HardDelete(
            author, work.Id, "work", preview.ConfirmationToken!, work.Title, TestAccount.Password);
        Assert.Equal(HttpStatusCode.OK, deleted.StatusCode);
        var deletedPayload = await deleted.Content.ReadFromJsonAsync<HardDeleteResponse>(TestJson.Options);
        Assert.True(deletedPayload!.Deleted);
        Assert.False(deletedPayload.AlreadyDeleted);
        Assert.Equal(HttpStatusCode.Gone, (await author.Client.GetAsync("/api/v1/public/works/renamed-before-hard-delete")).StatusCode);
        Assert.Equal(HttpStatusCode.Gone, (await author.Client.GetAsync($"/api/v1/public/works/{oldSlug}")).StatusCode);
        Assert.DoesNotContain("renamed-before-hard-delete", await author.Client.GetStringAsync("/sitemap.xml"));
        Assert.DoesNotContain("renamed-before-hard-delete", await author.Client.GetStringAsync("/api/v1/public/catalog"));
        using var repeated = await HardDelete(
            author, work.Id, "work", preview.ConfirmationToken!, work.Title, TestAccount.Password);
        Assert.Equal(HttpStatusCode.OK, repeated.StatusCode);
        Assert.True((await repeated.Content.ReadFromJsonAsync<HardDeleteResponse>(TestJson.Options))!.AlreadyDeleted);
    }

    [Fact]
    public async Task ReauthenticationTokenCanAuthorizeHardDeleteAndIsConsumed()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        var work = await D1TestHelper.CreateWorkAsync(author);
        var part = await D1TestHelper.CreatePartAsync(author, work.Id);
        await D1TestHelper.SaveDraftAsync(author, part.Id, D1TestHelper.TextBlock("Публичный текст"));
        await D1TestHelper.PublishAsync(author, moderator, work.Id);
        using var reauth = await author.Client.PostAsJsonAsync("/api/v1/auth/reauthenticate", new { password = TestAccount.Password });
        var reauthPayload = await reauth.Content.ReadFromJsonAsync<ReauthenticateResponse>();
        var preview = await Preview(author, work.Id, "work");
        using var response = await author.Client.PostAsJsonAsync($"/api/v1/studio/works/{work.Id}/hard-delete", new
        {
            confirmationToken = preview.ConfirmationToken,
            exactTitle = work.Title,
            reauthToken = reauthPayload!.ReauthToken
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
        var storedToken = await db.Set<AuthOneTimeToken>().SingleAsync(token =>
            token.UserId == author.UserId && token.Purpose == OneTimeTokenService.ReauthPurpose);
        Assert.NotNull(storedToken.ConsumedAt);
    }

    [Fact]
    public async Task FiveWrongTitlesInvalidateConfirmationWithoutDeletingWork()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        var work = await D1TestHelper.CreateWorkAsync(author);
        var preview = await Preview(author, work.Id, "work");
        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var wrong = await HardDelete(author, work.Id, "work", preview.ConfirmationToken!, "wrong", null);
            Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
            Assert.Equal("title_mismatch", await D1TestHelper.ProblemCodeAsync(wrong));
        }

        using var correct = await HardDelete(author, work.Id, "work", preview.ConfirmationToken!, work.Title, null);
        Assert.Equal(HttpStatusCode.BadRequest, correct.StatusCode);
        Assert.Equal("invalid_confirmation", await D1TestHelper.ProblemCodeAsync(correct));
        Assert.Equal(HttpStatusCode.OK, (await author.Client.GetAsync($"/api/v1/studio/works/{work.Id}")).StatusCode);
    }

    [Fact]
    public async Task UnpublishedDraftHardDeleteDoesNotRequirePassword()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        var work = await D1TestHelper.CreateWorkAsync(author);
        var preview = await Preview(author, work.Id, "work");
        Assert.False(preview.RequiresReauthentication);
        using var response = await HardDelete(author, work.Id, "work", preview.ConfirmationToken!, work.Title, null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(HttpStatusCode.Gone, (await author.Client.GetAsync($"/api/v1/public/works/{work.Slug}")).StatusCode);
    }

    [Fact]
    public async Task PartHardDeleteLeavesSiblingAndWritesMetadataOnlyAudit()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        var work = await D1TestHelper.CreateWorkAsync(author, "Книга с двумя главами");
        var first = await D1TestHelper.CreatePartAsync(author, work.Id, "Удаляемая глава");
        var second = await D1TestHelper.CreatePartAsync(author, work.Id, "Остающаяся глава");
        await D1TestHelper.SaveDraftAsync(author, first.Id, D1TestHelper.TextBlock("Секретный текст удаляемой главы"));
        await D1TestHelper.SaveDraftAsync(author, second.Id, D1TestHelper.TextBlock("Текст остающейся главы"));
        await D1TestHelper.PublishAsync(author, moderator, work.Id);
        var preview = await Preview(author, first.Id, "part");
        Assert.Equal(1, preview.Impact.Chapters);
        Assert.Equal(1, preview.Impact.Versions);
        using var response = await HardDelete(author, first.Id, "part", preview.ConfirmationToken!, first.Title, TestAccount.Password);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await author.Client.GetAsync($"/api/v1/public/works/{work.Slug}/parts/{second.Slug}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await author.Client.GetAsync($"/api/v1/public/works/{work.Slug}/parts/{first.Slug}")).StatusCode);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
        Assert.False(await db.Set<WorkVersion>().AnyAsync(version => version.WorkPartId == first.Id));
        var audit = await db.Set<AuditEvent>().SingleAsync(item =>
            item.TargetId == first.Id && item.Action == "hard_delete_completed");
        Assert.Equal(author.UserId, audit.ActorUserId);
        Assert.Equal("part", audit.TargetKind);
        Assert.True(audit.ReasonCode == null ||
                    (!audit.ReasonCode.Contains(first.Title) && !audit.ReasonCode.Contains("Секретный текст")));
    }

    [Fact]
    public async Task SoldCopiesRestrictAuthorHardDelete()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        var work = await D1TestHelper.CreateWorkAsync(author);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
            var tracked = await db.Set<Work>().SingleAsync(item => item.Id == work.Id);
            tracked.HasSoldCopies = true;
            await db.SaveChangesAsync();
        }

        using var preview = await author.Client.PostAsJsonAsync(
            $"/api/v1/studio/works/{work.Id}/deletion-preview", new { mode = "hard" });
        Assert.Equal(HttpStatusCode.Forbidden, preview.StatusCode);
        Assert.Equal("sold_copies_restricted", await D1TestHelper.ProblemCodeAsync(preview));
    }

    [Fact]
    public async Task SharedMediaSurvivesFirstDeleteThenOutboxRetriesAndRemovesAfterLastReference()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        var bytes = CreatePng();
        var (asset, key) = await CreateManagedAsset(author, bytes);
        var first = await D1TestHelper.CreateWorkAsync(author, "Первая общая картинка");
        var firstPart = await D1TestHelper.CreatePartAsync(author, first.Id);
        await D1TestHelper.SaveDraftAsync(author, firstPart.Id, D1TestHelper.ImageBlock(asset.Id));
        var second = await D1TestHelper.CreateWorkAsync(author, "Вторая общая картинка");
        var secondPart = await D1TestHelper.CreatePartAsync(author, second.Id);
        await D1TestHelper.SaveDraftAsync(author, secondPart.Id, D1TestHelper.ImageBlock(asset.Id));

        var firstPreview = await Preview(author, first.Id, "work");
        await HardDelete(author, first.Id, "work", firstPreview.ConfirmationToken!, first.Title, null);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
            Assert.True(await db.Set<MediaAsset>().AnyAsync(item => item.Id == asset.Id));
            Assert.False(await db.Set<StorageCleanupTask>().AnyAsync(item => item.StorageKey == key));
        }

        Assert.Equal(HttpStatusCode.OK, (await author.Client.GetAsync($"/api/v1/media/{asset.Id}/file")).StatusCode);
        var secondPreview = await Preview(author, second.Id, "work");
        await HardDelete(author, second.Id, "work", secondPreview.ConfirmationToken!, second.Title, null);
        Assert.Equal(HttpStatusCode.NotFound, (await author.Client.GetAsync($"/api/v1/media/{asset.Id}/file")).StatusCode);
        factory.Fake.FailNextDelete(key);
        using (var scope = factory.Services.CreateScope())
        {
            var processor = scope.ServiceProvider.GetRequiredService<IStorageCleanupProcessor>();
            Assert.Equal(0, await processor.ProcessPendingAsync(10));
            var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
            var task = await db.Set<StorageCleanupTask>().SingleAsync(item => item.StorageKey == key);
            Assert.Equal("pending", task.Status);
            Assert.Equal(1, task.AttemptCount);
            Assert.True(factory.Fake.Objects.ContainsKey(key));
        }

        Assert.Equal(HttpStatusCode.Gone, (await author.Client.GetAsync($"/api/v1/public/works/{second.Slug}")).StatusCode);
        using (var scope = factory.Services.CreateScope())
        {
            var processor = scope.ServiceProvider.GetRequiredService<IStorageCleanupProcessor>();
            Assert.Equal(1, await processor.ProcessPendingAsync(10));
            var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
            Assert.Equal("completed", await db.Set<StorageCleanupTask>().Where(item => item.StorageKey == key)
                .Select(item => item.Status).SingleAsync());
            Assert.False(factory.Fake.Objects.ContainsKey(key));
        }
    }

    private async Task<DeletionPreviewDto> Preview(TestAccount account, Guid targetId, string kind)
    {
        using var response = await account.Client.PostAsJsonAsync(
            $"/api/v1/studio/{(kind == "work" ? "works" : "parts")}/{targetId}/deletion-preview",
            new { mode = "hard" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<DeletionPreviewDto>(TestJson.Options))!;
    }

    private static Task<HttpResponseMessage> HardDelete(
        TestAccount account,
        Guid targetId,
        string kind,
        string token,
        string title,
        string? password)
    {
        return account.Client.PostAsJsonAsync(
            $"/api/v1/studio/{(kind == "work" ? "works" : "parts")}/{targetId}/hard-delete",
            new { confirmationToken = token, exactTitle = title, password });
    }

    private async Task<PartContentDto> ReadPublicPart(string workSlug, string partSlug)
    {
        using var response = await factory.CreateClient().GetAsync($"/api/v1/public/works/{workSlug}/parts/{partSlug}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PartContentDto>(TestJson.Options))!;
    }

    private async Task<(MediaAssetDto Asset, string Key)> CreateManagedAsset(TestAccount account, byte[] bytes)
    {
        using var response = await account.Client.PostAsJsonAsync("/api/v1/media/uploads", new
        {
            fileName = "shared.png",
            contentType = "image/png",
            sizeBytes = bytes.LongLength,
            alt = "Общее изображение",
            rights = "Права подтверждены",
            isPrivate = false
        });
        var upload = await response.Content.ReadFromJsonAsync<MediaUploadResponse>(TestJson.Options);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
        var key = await db.Set<MediaAsset>().Where(item => item.Id == upload!.Asset.Id)
            .Select(item => item.StorageKey).SingleAsync();
        factory.Fake.Put(key!, bytes);
        using var complete = await account.Client.PostAsync($"/api/v1/media/{upload!.Asset.Id}/complete");
        Assert.Equal(HttpStatusCode.OK, complete.StatusCode);
        return ((await complete.Content.ReadFromJsonAsync<MediaAssetDto>(TestJson.Options))!, key!);
    }

    private static byte[] CreatePng()
    {
        using var image = new MagickImage(MagickColors.Green, 2, 2) { Format = MagickFormat.Png };
        using var stream = new MemoryStream();
        image.Write(stream);
        return stream.ToArray();
    }
}
