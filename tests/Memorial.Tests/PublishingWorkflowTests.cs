using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ImageMagick;
using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Catalog.Application;
using Memorial.Api.Modules.Catalog.Domain;
using Memorial.Api.Modules.Identity.Application;
using Memorial.Api.Modules.Media.Application;
using Memorial.Api.Modules.Media.Domain;
using Memorial.Api.Modules.Publishing.Application;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Memorial.Tests;

public sealed class PublishingWorkflowTests(MediaApiFactory factory) : IClassFixture<MediaApiFactory>
{
    [Fact]
    public async Task CrudPartsDraftVersionsAndMoveWorkTogether()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        var work = await D1TestHelper.CreateWorkAsync(author, "Щука и ёж");
        Assert.Equal("schuka-i-ezh", work.Slug);
        var first = await D1TestHelper.CreatePartAsync(author, work.Id, "Глава первая");
        var second = await D1TestHelper.CreatePartAsync(author, work.Id, "Глава вторая");
        var draft = await D1TestHelper.SaveDraftAsync(author, first.Id, D1TestHelper.TextBlock("Версия один"));
        Assert.True(draft.IsDraft);

        using var movedResponse = await author.Client.PostAsJsonAsync(
            $"/api/v1/studio/parts/{second.Id}/move", new { direction = "up" });
        Assert.Equal(HttpStatusCode.OK, movedResponse.StatusCode);
        var moved = await movedResponse.Content.ReadFromJsonAsync<StudioPartDto[]>(TestJson.Options);
        Assert.Equal(second.Id, moved![0].Id);
        Assert.Equal(1, moved[0].Order);
        Assert.Equal(2, moved[1].Order);

        using var restoreResponse = await author.Client.PostAsJsonAsync(
            $"/api/v1/studio/parts/{first.Id}/restore-version", new { versionId = draft.Id });
        Assert.Equal(HttpStatusCode.OK, restoreResponse.StatusCode);
        var restored = await restoreResponse.Content.ReadFromJsonAsync<StudioVersionDto>(TestJson.Options);
        Assert.True(restored!.IsDraft);
        Assert.Equal(2, restored.VersionNumber);
        Assert.Equal("Версия один", restored.Blocks[0].Text);

        using var detailResponse = await author.Client.GetAsync($"/api/v1/studio/parts/{first.Id}");
        var detail = await detailResponse.Content.ReadFromJsonAsync<StudioPartDetailDto>(TestJson.Options);
        Assert.Equal(2, detail!.Versions.Count);
        Assert.Equal(restored.Id, detail.Draft!.Id);
        Assert.Null(detail.Published);
    }

    [Fact]
    public async Task UnconfirmedEmailCanDraftButSubmitReturnsEmailNotConfirmed()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory, confirmed: false);
        var work = await D1TestHelper.CreateWorkAsync(author);
        var part = await D1TestHelper.CreatePartAsync(author, work.Id);
        await D1TestHelper.SaveDraftAsync(author, part.Id, D1TestHelper.TextBlock("Черновик без подтверждения"));

        using var response = await author.Client.PostAsJsonAsync(
            $"/api/v1/studio/works/{work.Id}/submit-review", new { rightsConfirmed = true });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("email_not_confirmed", await D1TestHelper.ProblemCodeAsync(response));
    }

    [Fact]
    public async Task OrdinaryAuthorCannotCreateMemorialWork()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var response = await author.Client.PostAsJsonAsync("/api/v1/studio/works", new
        {
            title = "Подделка архива",
            type = "book",
            isMemorial = true
        });
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task MemorialEditorCanEditButNotDeleteAndAuthorCannotEditArchive()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var editor = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.MemorialEditor]);
        Guid workId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
            workId = await db.Set<Work>().Where(work => work.IsMemorial).Select(work => work.Id).FirstAsync();
        }

        using var authorEdit = await author.Client.PutAsJsonAsync(
            $"/api/v1/studio/works/{workId}", new { annotation = "Недопустимая правка" });
        Assert.Equal(HttpStatusCode.Forbidden, authorEdit.StatusCode);
        using var editorEdit = await editor.Client.PutAsJsonAsync(
            $"/api/v1/studio/works/{workId}", new { annotation = "Уточнение доверенного редактора" });
        Assert.Equal(HttpStatusCode.OK, editorEdit.StatusCode);
        using var editorDelete = await editor.Client.PostAsJsonAsync(
            $"/api/v1/studio/works/{workId}/soft-delete", new { reason = "Попытка" });
        Assert.Equal(HttpStatusCode.Forbidden, editorDelete.StatusCode);
        Assert.Equal("memorial_editor_no_delete", await D1TestHelper.ProblemCodeAsync(editorDelete));
    }

    [Fact]
    public async Task PublicationLifecycleNeverExposesUnapprovedDraftRevision()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        var work = await D1TestHelper.CreateWorkAsync(author, "Жизненный цикл публикации");
        var part = await D1TestHelper.CreatePartAsync(author, work.Id);
        const string v1 = "Черновик v1 секретная фраза";
        const string v2 = "Черновая правка v2 которую ещё не одобрили";
        await D1TestHelper.SaveDraftAsync(author, part.Id, D1TestHelper.TextBlock(v1));

        Assert.Equal(HttpStatusCode.NotFound, (await author.Client.GetAsync($"/api/v1/public/works/{work.Slug}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await author.Client.GetAsync($"/api/v1/public/works/{work.Slug}/parts/{part.Slug}")).StatusCode);
        var pending = await D1TestHelper.SubmitAsync(author, work.Id);
        Assert.Equal("pendingReview", pending.SubmissionStatus);
        Assert.True(pending.IsSubmittedForReview);
        await D1TestHelper.ApproveAsync(moderator, work.Id);

        using var publicDetail = await author.Client.GetAsync($"/api/v1/public/works/{work.Slug}");
        Assert.Equal(HttpStatusCode.OK, publicDetail.StatusCode);
        var publishedPart = await ReadPublicPart(work.Slug, part.Slug);
        Assert.Equal(v1, publishedPart.Blocks[0].Text);
        await D1TestHelper.SaveDraftAsync(author, part.Id, D1TestHelper.TextBlock(v2));
        publishedPart = await ReadPublicPart(work.Slug, part.Slug);
        Assert.Equal(v1, publishedPart.Blocks[0].Text);
        Assert.DoesNotContain(v2, await (await author.Client.GetAsync(
            $"/api/v1/public/works/{work.Slug}/parts/{part.Slug}")).Content.ReadAsStringAsync());

        await D1TestHelper.SubmitAsync(author, work.Id);
        await D1TestHelper.ApproveAsync(moderator, work.Id);
        publishedPart = await ReadPublicPart(work.Slug, part.Slug);
        Assert.Equal(v2, publishedPart.Blocks[0].Text);
    }

    [Fact]
    public async Task RejectedRevisionKeepsPreviousPublicTextAndExposesReasonToOwner()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        var work = await D1TestHelper.CreateWorkAsync(author);
        var part = await D1TestHelper.CreatePartAsync(author, work.Id);
        await D1TestHelper.SaveDraftAsync(author, part.Id, D1TestHelper.TextBlock("Опубликованная версия"));
        await D1TestHelper.PublishAsync(author, moderator, work.Id);
        await D1TestHelper.SaveDraftAsync(author, part.Id, D1TestHelper.TextBlock("Отклонённый секрет"));
        await D1TestHelper.SubmitAsync(author, work.Id);

        using var reject = await moderator.Client.PostAsJsonAsync(
            $"/api/v1/moderation/submissions/{work.Id}/reject", new { reason = "Нужно уточнить источник текста" });
        Assert.Equal(HttpStatusCode.OK, reject.StatusCode);
        var rejected = await reject.Content.ReadFromJsonAsync<StudioWorkDto>(TestJson.Options);
        Assert.Equal("rejected", rejected!.SubmissionStatus);
        Assert.Equal("Нужно уточнить источник текста", rejected.ModerationRejectionReason);
        Assert.Equal(WorkStatus.Published, rejected.Status);
        var publicPart = await ReadPublicPart(work.Slug, part.Slug);
        Assert.Equal("Опубликованная версия", publicPart.Blocks[0].Text);
    }

    [Fact]
    public async Task DuplicateBlockIdReturns400()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        var work = await D1TestHelper.CreateWorkAsync(author);
        var part = await D1TestHelper.CreatePartAsync(author, work.Id);
        using var response = await author.Client.PutAsJsonAsync($"/api/v1/studio/parts/{part.Id}/draft", new
        {
            blocks = new[] { D1TestHelper.TextBlock("Один", "same-id"), D1TestHelper.TextBlock("Два", "same-id") }
        });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("duplicate_block_id", await D1TestHelper.ProblemCodeAsync(response));
    }

    [Fact]
    public async Task ImageRequiresAltAndRejectsForeignAsset()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var other = await D1TestHelper.CreateUserAsync(factory);
        var work = await D1TestHelper.CreateWorkAsync(author);
        var part = await D1TestHelper.CreatePartAsync(author, work.Id);
        using var foreignResponse = await other.Client.PostAsJsonAsync("/api/v1/media/external", new
        {
            externalUrl = "https://cdn.example.org/foreign.jpg",
            alt = "Чужое",
            rights = "CC BY"
        });
        var foreign = await foreignResponse.Content.ReadFromJsonAsync<MediaAssetDto>(TestJson.Options);
        using var foreignBlock = await author.Client.PutAsJsonAsync($"/api/v1/studio/parts/{part.Id}/draft", new
        {
            blocks = new[] { D1TestHelper.ImageBlock(foreign!.Id) }
        });
        Assert.Equal(HttpStatusCode.Forbidden, foreignBlock.StatusCode);

        Guid emptyAltId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
            var asset = new MediaAsset
            {
                Id = Guid.NewGuid(),
                OwnerUserId = author.UserId,
                SourceType = MediaSourceType.ExternalHttps,
                ExternalUrl = "https://cdn.example.org/no-alt.jpg",
                Alt = "",
                Rights = "CC BY",
                Status = MediaAssetStatus.Ready,
                CreatedAt = DateTimeOffset.UtcNow,
                UpdatedAt = DateTimeOffset.UtcNow
            };
            db.Add(asset);
            await db.SaveChangesAsync();
            emptyAltId = asset.Id;
        }

        using var noAlt = await author.Client.PutAsJsonAsync($"/api/v1/studio/parts/{part.Id}/draft", new
        {
            blocks = new[] { D1TestHelper.ImageBlock(emptyAltId, alt: " ") }
        });
        Assert.Equal(HttpStatusCode.BadRequest, noAlt.StatusCode);
        Assert.Equal("alt_required", await D1TestHelper.ProblemCodeAsync(noAlt));
    }

    [Fact]
    public async Task ClientJavascriptImageUrlIsReplacedByServerExternalUrl()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        var work = await D1TestHelper.CreateWorkAsync(author);
        var part = await D1TestHelper.CreatePartAsync(author, work.Id);
        using var mediaResponse = await author.Client.PostAsJsonAsync("/api/v1/media/external", new
        {
            externalUrl = "https://cdn.example.org/safe.jpg",
            alt = "Безопасное",
            rights = "CC BY"
        });
        var media = await mediaResponse.Content.ReadFromJsonAsync<MediaAssetDto>(TestJson.Options);
        var version = await D1TestHelper.SaveDraftAsync(
            author, part.Id, D1TestHelper.ImageBlock(media!.Id, imageUrl: "javascript:alert(1)"));
        var block = version.Blocks[0];
        Assert.Equal("https://cdn.example.org/safe.jpg", block.ImageUrl);
        Assert.True(block.IsExternal);
    }

    [Fact]
    public async Task ManagedImageUrlIsAlwaysGeneratedFromAssetId()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        var work = await D1TestHelper.CreateWorkAsync(author);
        var part = await D1TestHelper.CreatePartAsync(author, work.Id);
        using var image = new MagickImage(MagickColors.White, 2, 2) { Format = MagickFormat.Png };
        using var stream = new MemoryStream();
        image.Write(stream);
        var bytes = stream.ToArray();
        using var uploadResponse = await author.Client.PostAsJsonAsync("/api/v1/media/uploads", new
        {
            fileName = "managed.png",
            contentType = "image/png",
            sizeBytes = bytes.LongLength,
            alt = "Managed",
            rights = "CC BY",
            isPrivate = false
        });
        var upload = await uploadResponse.Content.ReadFromJsonAsync<MediaUploadResponse>(TestJson.Options);
        string? key;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
            key = await db.Set<MediaAsset>().Where(asset => asset.Id == upload!.Asset.Id)
                .Select(asset => asset.StorageKey).SingleAsync();
        }

        factory.Fake.Put(key!, bytes);
        await author.Client.PostAsync($"/api/v1/media/{upload!.Asset.Id}/complete");
        var version = await D1TestHelper.SaveDraftAsync(
            author, part.Id, D1TestHelper.ImageBlock(upload.Asset.Id, imageUrl: "javascript:alert(1)"));
        Assert.Equal($"/api/v1/media/{upload.Asset.Id}/file", version.Blocks[0].ImageUrl);
        Assert.False(version.Blocks[0].IsExternal);
    }

    [Fact]
    public async Task UpdateWorkDistinguishesOmittedFieldsFromExplicitNull()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        var work = await D1TestHelper.CreateWorkAsync(author);
        using (var set = await author.Client.PutAsJsonAsync($"/api/v1/studio/works/{work.Id}", new
        {
            isbn = "978-5-00000-000-0",
            publicationYear = 2026,
            coverUrl = "https://cdn.example.org/cover.jpg"
        }))
        {
            Assert.Equal(HttpStatusCode.OK, set.StatusCode);
        }

        using (var omitted = await author.Client.PutAsJsonAsync(
                   $"/api/v1/studio/works/{work.Id}", new { annotation = "Только аннотация" }))
        {
            var updated = await omitted.Content.ReadFromJsonAsync<StudioWorkDto>(TestJson.Options);
            Assert.Equal("978-5-00000-000-0", updated!.Isbn);
            Assert.Equal(2026, updated.PublicationYear);
        }

        using var cleared = await author.Client.PutAsJsonAsync($"/api/v1/studio/works/{work.Id}", new
        {
            isbn = (string?)null,
            publicationYear = (int?)null,
            coverUrl = (string?)null,
            coverMediaId = (Guid?)null
        });
        var clearedWork = await cleared.Content.ReadFromJsonAsync<StudioWorkDto>(TestJson.Options);
        Assert.Null(clearedWork!.Isbn);
        Assert.Null(clearedWork.PublicationYear);
        Assert.Null(clearedWork.CoverUrl);
    }

    [Fact]
    public async Task RestrictCopyingRequiresPaidAccessModel()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var free = await author.Client.PostAsJsonAsync("/api/v1/studio/works", new
        {
            title = "Бесплатная с защитой",
            type = "prose",
            accessModel = "free",
            restrictCopying = true
        });
        Assert.Equal(HttpStatusCode.BadRequest, free.StatusCode);
        var paid = await D1TestHelper.CreateWorkAsync(
            author, "Платная с ограничением", accessModel: "paid", restrictCopying: true);
        Assert.True(paid.RestrictCopying);
        Assert.Equal(AccessModel.Paid, paid.AccessModel);
    }

    [Fact]
    public async Task SubmitRequiresRightsAndNonemptyPart()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        var work = await D1TestHelper.CreateWorkAsync(author);
        await D1TestHelper.CreatePartAsync(author, work.Id);
        using var empty = await author.Client.PostAsJsonAsync(
            $"/api/v1/studio/works/{work.Id}/submit-review", new { rightsConfirmed = true });
        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);
        using var rights = await author.Client.PostAsJsonAsync(
            $"/api/v1/studio/works/{work.Id}/submit-review", new { rightsConfirmed = false });
        Assert.Equal(HttpStatusCode.BadRequest, rights.StatusCode);
        Assert.Equal("rights_confirmation_required", await D1TestHelper.ProblemCodeAsync(rights));
    }

    [Fact]
    public async Task ModerationQueueAndDetailAreRoleProtectedAndContainSubmittedText()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        using var guest = ApiClient.Create(factory);
        var work = await D1TestHelper.CreateWorkAsync(author);
        var part = await D1TestHelper.CreatePartAsync(author, work.Id);
        await D1TestHelper.SaveDraftAsync(author, part.Id, D1TestHelper.TextBlock("Текст для модератора"));
        Assert.Equal(HttpStatusCode.NotFound,
            (await moderator.Client.GetAsync($"/api/v1/moderation/submissions/{work.Id}")).StatusCode);
        await D1TestHelper.SubmitAsync(author, work.Id);
        Assert.Equal(HttpStatusCode.Forbidden, (await author.Client.GetAsync("/api/v1/moderation/submissions")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.GetAsync("/api/v1/moderation/submissions")).StatusCode);
        using var queueResponse = await moderator.Client.GetAsync("/api/v1/moderation/submissions");
        var queue = await queueResponse.Content.ReadFromJsonAsync<SubmissionQueueItemDto[]>(TestJson.Options);
        Assert.Contains(queue!, item => item.Work.Id == work.Id && item.AuthorDisplayName.Length > 0);
        using var detailResponse = await moderator.Client.GetAsync($"/api/v1/moderation/submissions/{work.Id}");
        var detail = await detailResponse.Content.ReadFromJsonAsync<SubmissionDetailDto>(TestJson.Options);
        Assert.Equal("Текст для модератора", detail!.Parts[0].Version!.Blocks[0].Text);
    }

    [Fact]
    public async Task HeadingIsClampedPageBreakNeedsNoTextAndBlockLimitIsEnforced()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        var work = await D1TestHelper.CreateWorkAsync(author);
        var part = await D1TestHelper.CreatePartAsync(author, work.Id);
        var version = await D1TestHelper.SaveDraftAsync(author, part.Id,
            new { blockId = "heading", type = "heading", text = "Заголовок", level = 99 },
            new { blockId = "break", type = "pageBreak", text = (string?)null });
        Assert.Equal(4, version.Blocks[0].Level);
        var tooMany = Enumerable.Range(0, 5001).Select(index => D1TestHelper.TextBlock($"x{index}")).ToArray();
        using var response = await author.Client.PutAsJsonAsync(
            $"/api/v1/studio/parts/{part.Id}/draft", new { blocks = tooMany });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("content_too_large", await D1TestHelper.ProblemCodeAsync(response));
    }

    [Fact]
    public async Task StudioReturns401404And403ForGuestMissingAndForeignIds()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var other = await D1TestHelper.CreateUserAsync(factory);
        using var guest = ApiClient.Create(factory);
        var work = await D1TestHelper.CreateWorkAsync(author);
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.GetAsync($"/api/v1/studio/works/{work.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.Client.GetAsync($"/api/v1/studio/works/{Guid.NewGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.Client.GetAsync($"/api/v1/studio/works/{work.Id}")).StatusCode);
    }

    private async Task<PartContentDto> ReadPublicPart(string workSlug, string partSlug)
    {
        using var response = await factory.CreateClient().GetAsync($"/api/v1/public/works/{workSlug}/parts/{partSlug}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PartContentDto>(TestJson.Options))!;
    }
}
