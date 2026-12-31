using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ImageMagick;
using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Catalog.Domain;
using Memorial.Api.Modules.Identity.Api;
using Memorial.Api.Modules.Identity.Application;
using Memorial.Api.Modules.Identity.Domain;
using Memorial.Api.Modules.Media.Application;
using Memorial.Api.Modules.Media.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Memorial.Tests;

public sealed class FrontendContractAlignmentTests(MediaApiFactory factory) : IClassFixture<MediaApiFactory>
{
    private const string Password = "Angular-Contract-42-Blue!";

    [Fact]
    public async Task AngularAuthRequestsAndCamelCaseResponsesAlignWithRealHttpJson()
    {
        using var client = ApiClient.Create(factory);
        var email = $"angular-{Guid.NewGuid():N}@example.test";
        using var registration = await client.PostAsJsonAsync("/api/v1/auth/register", new
        {
            email,
            password = Password,
            displayName = "Angular Автор"
        });
        using (var json = await ReadJson(registration, HttpStatusCode.Accepted))
        {
            Assert.True(json.RootElement.GetProperty("requiresEmailConfirmation").GetBoolean());
            Assert.Equal(JsonValueKind.String, json.RootElement.GetProperty("message").ValueKind);
        }

        using var capturedResponse = await client.GetAsync(
            $"/api/v1/dev/captured-emails?to={Uri.EscapeDataString(email)}");
        using var capturedJson = await ReadJson(capturedResponse, HttpStatusCode.OK);
        var captured = capturedJson.RootElement.EnumerateArray().First();
        var link = captured.GetProperty("textBody").GetString()!
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Single(line => line.StartsWith("http", StringComparison.Ordinal));
        var query = QueryHelpers.ParseQuery(new Uri(link).Query);
        var userId = query["userId"].ToString();
        var token = query["token"].ToString();

        using var unconfirmedLogin = await Login(client, email);
        using (var json = await ReadJson(unconfirmedLogin, HttpStatusCode.Forbidden))
        {
            Assert.Equal("email_not_confirmed", json.RootElement.GetProperty("code").GetString());
        }

        using var confirmation = await client.PostAsJsonAsync("/api/v1/auth/confirm-email", new { userId, token });
        using (var json = await ReadJson(confirmation, HttpStatusCode.OK))
        {
            Assert.True(json.RootElement.GetProperty("confirmed").GetBoolean());
            Assert.Equal(JsonValueKind.String, json.RootElement.GetProperty("message").ValueKind);
        }

        using var resend = await client.PostAsJsonAsync("/api/v1/auth/resend-confirmation", new { email });
        using (var json = await ReadJson(resend, HttpStatusCode.Accepted))
        {
            Assert.Equal(JsonValueKind.String, json.RootElement.GetProperty("message").ValueKind);
        }

        using var forgot = await client.PostAsJsonAsync("/api/v1/auth/forgot-password", new { email });
        using (var json = await ReadJson(forgot, HttpStatusCode.Accepted))
        {
            Assert.Equal(JsonValueKind.String, json.RootElement.GetProperty("message").ValueKind);
        }

        using var login = await Login(client, email);
        using (var json = await ReadJson(login, HttpStatusCode.OK))
        {
            var root = json.RootElement;
            Assert.Equal("authenticated", root.GetProperty("status").GetString());
            Assert.Equal(JsonValueKind.Null, root.GetProperty("mfaTicket").ValueKind);
            Assert.Equal(JsonValueKind.Null, root.GetProperty("expiresAt").ValueKind);
            AssertAccount(root.GetProperty("account"), userId, email);
        }

        using var session = await client.GetAsync("/api/v1/auth/session");
        using (var json = await ReadJson(session, HttpStatusCode.OK))
        {
            Assert.True(json.RootElement.GetProperty("authenticated").GetBoolean());
            AssertAccount(json.RootElement.GetProperty("account"), userId, email);
        }

        using var me = await client.GetAsync("/api/v1/account/me");
        using (var json = await ReadJson(me, HttpStatusCode.OK))
        {
            AssertAccount(json.RootElement, userId, email);
        }
    }

    [Fact]
    public async Task AngularStudioMediaModerationAndDeletionFlowMatchesPublicVisibilityAnd410()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        using var guest = ApiClient.Create(factory);
        Guid workId;
        string workSlug;
        const string title = "Angular полный цикл";
        using (var create = await author.Client.PostAsJsonAsync("/api/v1/studio/works", new
        {
            title,
            type = "book",
            annotation = "Интеграционный стык",
            tags = new[] { "angular", "contract" },
            isbn = (string?)null,
            publicationYear = 2026,
            accessModel = "free",
            restrictCopying = false,
            isMemorial = false
        }))
        using (var json = await ReadJson(create, HttpStatusCode.Created))
        {
            var work = json.RootElement;
            workId = work.GetProperty("id").GetGuid();
            workSlug = work.GetProperty("slug").GetString()!;
            Assert.Equal("book", work.GetProperty("type").GetString());
            Assert.Equal("free", work.GetProperty("accessModel").GetString());
            Assert.Equal(JsonValueKind.Array, work.GetProperty("tags").ValueKind);
            Assert.Equal(0, work.GetProperty("partCount").GetInt32());
            Assert.False(work.GetProperty("restrictCopying").GetBoolean());
        }

        using (var detail = await author.Client.GetAsync($"/api/v1/studio/works/{workId}"))
        using (var json = await ReadJson(detail, HttpStatusCode.OK))
        {
            Assert.Equal(workId, json.RootElement.GetProperty("work").GetProperty("id").GetGuid());
            Assert.Equal(JsonValueKind.Array, json.RootElement.GetProperty("parts").ValueKind);
        }

        Guid partId;
        string partSlug;
        using (var createPart = await author.Client.PostAsJsonAsync($"/api/v1/studio/works/{workId}/parts", new
        {
            title = "Первая глава Angular",
            isPreview = false
        }))
        using (var json = await ReadJson(createPart, HttpStatusCode.Created))
        {
            partId = json.RootElement.GetProperty("id").GetGuid();
            partSlug = json.RootElement.GetProperty("slug").GetString()!;
            Assert.Equal(workId, json.RootElement.GetProperty("workId").GetGuid());
            Assert.Equal(0, json.RootElement.GetProperty("versionCount").GetInt32());
        }

        var png = CreatePng();
        Guid mediaId;
        using (var upload = await author.Client.PostAsJsonAsync("/api/v1/media/uploads", new
        {
            fileName = "angular.png",
            contentType = "image/png",
            sizeBytes = png.LongLength,
            alt = "Angular изображение",
            caption = "Подпись",
            source = "Собственная работа",
            rights = "Права подтверждены",
            isPrivate = true
        }))
        using (var json = await ReadJson(upload, HttpStatusCode.Created))
        {
            var root = json.RootElement;
            mediaId = root.GetProperty("asset").GetProperty("id").GetGuid();
            Assert.Equal("pendingUpload", root.GetProperty("asset").GetProperty("status").GetString());
            Assert.StartsWith("https://uploads.invalid/", root.GetProperty("uploadUrl").GetString());
            Assert.Equal(JsonValueKind.Object, root.GetProperty("headers").ValueKind);
            Assert.Equal("image/png", root.GetProperty("headers").GetProperty("Content-Type").GetString());
        }

        string? storageKey;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
            storageKey = await db.Set<MediaAsset>().Where(asset => asset.Id == mediaId)
                .Select(asset => asset.StorageKey).SingleAsync();
        }
        factory.Fake.Put(storageKey!, png);
        using (var complete = await author.Client.PostAsJsonAsync($"/api/v1/media/{mediaId}/complete", new { }))
        using (var json = await ReadJson(complete, HttpStatusCode.OK))
        {
            var asset = json.RootElement;
            Assert.Equal("ready", asset.GetProperty("status").GetString());
            Assert.Equal($"/api/v1/media/{mediaId}/file", asset.GetProperty("url").GetString());
            Assert.Equal(2, asset.GetProperty("width").GetInt32());
            Assert.Equal(64, asset.GetProperty("sha256").GetString()!.Length);
        }

        const string publicV1 = "Публичная версия Angular V1";
        const string privateV2 = "Черновая версия Angular V2 — не публиковать";
        Guid draftVersionId;
        using (var save = await author.Client.PutAsJsonAsync($"/api/v1/studio/parts/{partId}/draft", new
        {
            blocks = new[]
                   {
                       D1TestHelper.TextBlock(publicV1),
                       D1TestHelper.ImageBlock(mediaId, imageUrl: "https://expired.invalid/presigned")
                   },
            changeSummary = "Первая редакция"
        }))
        using (var json = await ReadJson(save, HttpStatusCode.OK))
        {
            var version = json.RootElement;
            draftVersionId = version.GetProperty("id").GetGuid();
            Assert.True(version.GetProperty("isDraft").GetBoolean());
            var blocks = version.GetProperty("blocks");
            Assert.Equal(JsonValueKind.Array, blocks.ValueKind);
            Assert.Equal($"/api/v1/media/{mediaId}/file", blocks[1].GetProperty("imageUrl").GetString());
            Assert.False(blocks[1].GetProperty("isExternal").GetBoolean());
        }

        using (var part = await author.Client.GetAsync($"/api/v1/studio/parts/{partId}"))
        using (var json = await ReadJson(part, HttpStatusCode.OK))
        {
            Assert.Equal(partId, json.RootElement.GetProperty("part").GetProperty("id").GetGuid());
            Assert.Equal(draftVersionId, json.RootElement.GetProperty("draft").GetProperty("id").GetGuid());
            Assert.Equal(JsonValueKind.Null, json.RootElement.GetProperty("published").ValueKind);
            Assert.Equal(JsonValueKind.Array, json.RootElement.GetProperty("versions").ValueKind);
        }

        using (var submit = await author.Client.PostAsJsonAsync(
                   $"/api/v1/studio/works/{workId}/submit-review",
                   new { rightsConfirmed = true, rightsNote = "Собственный текст" }))
        using (var json = await ReadJson(submit, HttpStatusCode.OK))
        {
            Assert.Equal("pendingReview", json.RootElement.GetProperty("submissionStatus").GetString());
            Assert.True(json.RootElement.GetProperty("isSubmittedForReview").GetBoolean());
        }

        using (var queue = await moderator.Client.GetAsync("/api/v1/moderation/submissions"))
        using (var json = await ReadJson(queue, HttpStatusCode.OK))
        {
            var item = json.RootElement.EnumerateArray().Single(item =>
                item.GetProperty("work").GetProperty("id").GetGuid() == workId);
            Assert.Equal(JsonValueKind.String, item.GetProperty("authorDisplayName").ValueKind);
        }

        using (var detail = await moderator.Client.GetAsync($"/api/v1/moderation/submissions/{workId}"))
        using (var json = await ReadJson(detail, HttpStatusCode.OK))
        {
            var submittedPart = json.RootElement.GetProperty("parts").EnumerateArray().Single();
            Assert.Equal(partId, submittedPart.GetProperty("part").GetProperty("id").GetGuid());
            Assert.Equal(publicV1, submittedPart.GetProperty("version").GetProperty("blocks")[0]
                .GetProperty("text").GetString());
        }

        using (var approve = await moderator.Client.PostAsJsonAsync(
                   $"/api/v1/moderation/submissions/{workId}/approve", new { note = "Проверено Angular" }))
        using (var json = await ReadJson(approve, HttpStatusCode.OK))
        {
            Assert.Equal("published", json.RootElement.GetProperty("status").GetString());
            Assert.Equal("approved", json.RootElement.GetProperty("moderationStatus").GetString());
            Assert.Equal("approved", json.RootElement.GetProperty("submissionStatus").GetString());
            Assert.True(json.RootElement.GetProperty("hasPublicText").GetBoolean());
        }

        await AssertPublicWorkAndPart(workSlug, partSlug, publicV1, privateV2: null, expectedParts: 1);
        using (var image = await guest.GetAsync($"/api/v1/media/{mediaId}/file"))
        {
            Assert.Equal(HttpStatusCode.OK, image.StatusCode);
            Assert.Equal("nosniff", image.Headers.GetValues("X-Content-Type-Options").Single());
        }

        await D1TestHelper.SaveDraftAsync(author, partId, D1TestHelper.TextBlock(privateV2));
        Guid draftOnlyPartId;
        string draftOnlyPartSlug;
        using (var createDraftPart = await author.Client.PostAsJsonAsync(
                   $"/api/v1/studio/works/{workId}/parts",
                   new { title = "Новая неопубликованная глава", isPreview = false }))
        using (var json = await ReadJson(createDraftPart, HttpStatusCode.Created))
        {
            draftOnlyPartId = json.RootElement.GetProperty("id").GetGuid();
            draftOnlyPartSlug = json.RootElement.GetProperty("slug").GetString()!;
        }
        await D1TestHelper.SaveDraftAsync(
            author, draftOnlyPartId, D1TestHelper.TextBlock("Содержимое новой черновой главы"));
        await AssertPublicWorkAndPart(workSlug, partSlug, publicV1, privateV2, expectedParts: 1);
        Assert.Equal(HttpStatusCode.NotFound,
            (await guest.GetAsync($"/api/v1/public/works/{workSlug}/parts/{draftOnlyPartSlug}")).StatusCode);

        using (var softDelete = await author.Client.PostAsJsonAsync(
                   $"/api/v1/studio/parts/{partId}/soft-delete", new { reason = (string?)null }))
        using (var json = await ReadJson(softDelete, HttpStatusCode.OK))
        {
            Assert.Equal(JsonValueKind.String, json.RootElement.GetProperty("deletedAt").ValueKind);
        }
        await AssertPublicWorkAndPart(workSlug, partSlug, publicV1, privateV2, expectedParts: 0,
            expectPartStatus: HttpStatusCode.NotFound);

        using (var restore = await author.Client.PostAsJsonAsync(
                   $"/api/v1/studio/parts/{partId}/restore", new { }))
        using (var json = await ReadJson(restore, HttpStatusCode.OK))
        {
            Assert.Equal(JsonValueKind.Null, json.RootElement.GetProperty("deletedAt").ValueKind);
        }
        await AssertPublicWorkAndPart(workSlug, partSlug, publicV1, privateV2, expectedParts: 1);

        const string renamedSlug = "angular-contract-renamed";
        using (var rename = await author.Client.PutAsJsonAsync($"/api/v1/studio/works/{workId}", new { slug = renamedSlug }))
        using (var json = await ReadJson(rename, HttpStatusCode.OK))
        {
            Assert.Equal(renamedSlug, json.RootElement.GetProperty("slug").GetString());
        }
        using (var moved = await guest.GetAsync($"/api/v1/public/works/{workSlug}"))
        using (var json = await ReadJson(moved, HttpStatusCode.OK))
        {
            Assert.Equal($"/works/{renamedSlug}", json.RootElement.GetProperty("canonicalPath").GetString());
            Assert.Equal(workSlug, json.RootElement.GetProperty("movedFromSlug").GetString());
        }

        string confirmationToken;
        using (var preview = await author.Client.PostAsJsonAsync(
                   $"/api/v1/studio/works/{workId}/deletion-preview", new { mode = "hard" }))
        using (var json = await ReadJson(preview, HttpStatusCode.OK))
        {
            var root = json.RootElement;
            confirmationToken = root.GetProperty("confirmationToken").GetString()!;
            Assert.Equal("work", root.GetProperty("targetKind").GetString());
            Assert.Equal(title, root.GetProperty("objectTitle").GetString());
            Assert.True(root.GetProperty("requiresExactTitle").GetBoolean());
            Assert.True(root.GetProperty("requiresReauthentication").GetBoolean());
            Assert.Equal(JsonValueKind.Array, root.GetProperty("warnings").ValueKind);
            Assert.Equal(JsonValueKind.Number, root.GetProperty("impact").GetProperty("libraryEntries").ValueKind);
            Assert.Equal(2, root.GetProperty("impact").GetProperty("chapters").GetInt32());
        }

        string reauthToken;
        using (var reauth = await author.Client.PostAsJsonAsync(
                   "/api/v1/auth/reauthenticate", new { password = TestAccount.Password }))
        using (var json = await ReadJson(reauth, HttpStatusCode.OK))
        {
            reauthToken = json.RootElement.GetProperty("reauthToken").GetString()!;
            Assert.Equal(JsonValueKind.String, json.RootElement.GetProperty("expiresAt").ValueKind);
        }

        var hardBody = new
        {
            confirmationToken,
            exactTitle = title,
            password = (string?)null,
            reauthToken
        };
        using (var hard = await author.Client.PostAsJsonAsync(
                   $"/api/v1/studio/works/{workId}/hard-delete", hardBody))
        using (var json = await ReadJson(hard, HttpStatusCode.OK))
        {
            Assert.True(json.RootElement.GetProperty("deleted").GetBoolean());
            Assert.False(json.RootElement.GetProperty("alreadyDeleted").GetBoolean());
        }
        using (var repeated = await author.Client.PostAsJsonAsync(
                   $"/api/v1/studio/works/{workId}/hard-delete", hardBody))
        using (var json = await ReadJson(repeated, HttpStatusCode.OK))
        {
            Assert.True(json.RootElement.GetProperty("deleted").GetBoolean());
            Assert.True(json.RootElement.GetProperty("alreadyDeleted").GetBoolean());
        }

        Assert.Equal(HttpStatusCode.Gone, (await guest.GetAsync($"/api/v1/public/works/{renamedSlug}")).StatusCode);
        Assert.Equal(HttpStatusCode.Gone, (await guest.GetAsync($"/api/v1/public/works/{workSlug}")).StatusCode);
        var sitemap = await guest.GetStringAsync("/sitemap.xml");
        Assert.DoesNotContain(renamedSlug, sitemap, StringComparison.Ordinal);
        Assert.DoesNotContain(workSlug, sitemap, StringComparison.Ordinal);
        using (var scope = factory.Services.CreateScope())
        {
            var processor = scope.ServiceProvider.GetRequiredService<IStorageCleanupProcessor>();
            Assert.Equal(1, await processor.ProcessPendingAsync(20));
        }
        Assert.False(factory.Fake.Objects.ContainsKey(storageKey!));
    }

    [Fact]
    public async Task ConfirmationAndReauthenticationTokensAreBoundToUserTargetAndPurpose()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var other = await D1TestHelper.CreateUserAsync(factory);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        using var guest = ApiClient.Create(factory);
        var first = await D1TestHelper.CreateWorkAsync(author, "Первая книга токена");
        var second = await D1TestHelper.CreateWorkAsync(author, "Вторая книга токена");
        var otherWork = await D1TestHelper.CreateWorkAsync(other, "Собственная книга другого пользователя");
        using var preview = await Preview(author, first.Id);

        using (var wrongTarget = await author.Client.PostAsJsonAsync(
                   $"/api/v1/studio/works/{second.Id}/hard-delete",
                   new { confirmationToken = preview.RootElement.GetProperty("confirmationToken").GetString(), exactTitle = second.Title }))
        using (var json = await ReadJson(wrongTarget, HttpStatusCode.BadRequest))
        {
            Assert.Equal("invalid_confirmation", json.RootElement.GetProperty("code").GetString());
        }
        Assert.Equal(HttpStatusCode.OK,
            (await author.Client.GetAsync($"/api/v1/studio/works/{second.Id}")).StatusCode);

        using (var wrongUser = await other.Client.PostAsJsonAsync(
                   $"/api/v1/studio/works/{otherWork.Id}/hard-delete",
                   new { confirmationToken = preview.RootElement.GetProperty("confirmationToken").GetString(), exactTitle = otherWork.Title }))
        using (var json = await ReadJson(wrongUser, HttpStatusCode.BadRequest))
        {
            Assert.Equal("invalid_confirmation", json.RootElement.GetProperty("code").GetString());
        }
        Assert.Equal(HttpStatusCode.OK,
            (await other.Client.GetAsync($"/api/v1/studio/works/{otherWork.Id}")).StatusCode);

        var published = await D1TestHelper.CreateWorkAsync(author, "Опубликованная книга токена");
        var part = await D1TestHelper.CreatePartAsync(author, published.Id);
        await D1TestHelper.SaveDraftAsync(author, part.Id, D1TestHelper.TextBlock("Публичный текст токена"));
        await D1TestHelper.PublishAsync(author, moderator, published.Id);
        using var publishedPreview = await Preview(author, published.Id);
        string mfaTicket;
        string otherReauthToken;
        using (var scope = factory.Services.CreateScope())
        {
            var tokens = scope.ServiceProvider.GetRequiredService<OneTimeTokenService>();
            mfaTicket = (await tokens.CreateAsync(author.UserId, OneTimeTokenService.MfaPurpose, TimeSpan.FromMinutes(5))).Token;
        }
        using (var otherReauth = await other.Client.PostAsJsonAsync(
                   "/api/v1/auth/reauthenticate", new { password = TestAccount.Password }))
        using (var json = await ReadJson(otherReauth, HttpStatusCode.OK))
        {
            otherReauthToken = json.RootElement.GetProperty("reauthToken").GetString()!;
        }

        foreach (var invalidReauthToken in new[] { mfaTicket, otherReauthToken })
        {
            using var response = await author.Client.PostAsJsonAsync(
                $"/api/v1/studio/works/{published.Id}/hard-delete",
                new
                {
                    confirmationToken = publishedPreview.RootElement.GetProperty("confirmationToken").GetString(),
                    exactTitle = published.Title,
                    reauthToken = invalidReauthToken
                });
            using var json = await ReadJson(response, HttpStatusCode.Forbidden);
            Assert.Equal("reauthentication_required", json.RootElement.GetProperty("code").GetString());
            Assert.Equal(HttpStatusCode.OK,
                (await guest.GetAsync($"/api/v1/public/works/{published.Slug}")).StatusCode);
        }
    }

    [Fact]
    public async Task ApprovedPaidWorkExposesMetadataButNeverPartTextToGuest()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        using var guest = ApiClient.Create(factory);
        var work = await D1TestHelper.CreateWorkAsync(author, "Платный Angular текст", accessModel: "paid");
        var part = await D1TestHelper.CreatePartAsync(author, work.Id);
        const string secret = "Платный текст после approve не должен уйти гостю";
        await D1TestHelper.SaveDraftAsync(author, part.Id, D1TestHelper.TextBlock(secret));
        var approved = await D1TestHelper.PublishAsync(author, moderator, work.Id);
        Assert.Equal(AccessModel.Paid, approved.AccessModel);
        Assert.False(approved.HasPublicText);

        using var detail = await guest.GetAsync($"/api/v1/public/works/{work.Slug}");
        using (var json = await ReadJson(detail, HttpStatusCode.OK))
        {
            Assert.Equal("paid", json.RootElement.GetProperty("work").GetProperty("accessModel").GetString());
            Assert.False(json.RootElement.GetProperty("work").GetProperty("hasPublicText").GetBoolean());
            Assert.DoesNotContain(secret, json.RootElement.GetRawText(), StringComparison.Ordinal);
        }
        using var partResponse = await guest.GetAsync($"/api/v1/public/works/{work.Slug}/parts/{part.Slug}");
        Assert.Equal(HttpStatusCode.NotFound, partResponse.StatusCode);
        Assert.DoesNotContain(secret, await partResponse.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task PaddedCommonPasswordAndNumericLoopbackUrlsAreRejected()
    {
        using var client = ApiClient.Create(factory);
        using var registration = await client.PostAsJsonAsync("/api/v1/auth/register", new
        {
            email = $"padded-{Guid.NewGuid():N}@example.test",
            password = "  password1234567  ",
            displayName = "Пробельный пароль"
        });
        Assert.Equal(HttpStatusCode.BadRequest, registration.StatusCode);

        using var author = await D1TestHelper.CreateUserAsync(factory);
        foreach (var url in new[] { "https://2130706433/", "https://0x7f000001/" })
        {
            Assert.False(ExternalMediaUrlValidator.TryValidate(url, out _), url);
            using var response = await author.Client.PostAsJsonAsync("/api/v1/media/external", new
            {
                externalUrl = url,
                alt = "Loopback",
                rights = "Тест"
            });
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }
    }

    [Fact]
    public async Task UnsafeAngularEndpointsWithoutXsrfReturnIdentifiable400AndDoNotAct()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        var email = $"xsrf-{Guid.NewGuid():N}@example.test";
        var requests = new[]
        {
            ("/api/v1/auth/register", JsonContent.Create(new { email, password = Password, displayName = "No XSRF" })),
            ("/api/v1/auth/login", JsonContent.Create(new { email, password = Password, rememberMe = false })),
            ("/api/v1/studio/works", JsonContent.Create(new { title = "Без XSRF", type = "book" })),
            ("/api/v1/media/uploads", JsonContent.Create(new
            {
                fileName = "x.png", contentType = "image/png", sizeBytes = 100,
                alt = "Без XSRF", rights = "Тест"
            }))
        };
        foreach (var (uri, content) in requests)
        {
            using (content)
            using (var response = await author.Client.PostWithoutAntiforgeryAsync(uri, content))
            using (var json = await ReadJson(response, HttpStatusCode.BadRequest))
            {
                Assert.Equal("antiforgery_validation_failed", json.RootElement.GetProperty("code").GetString());
            }
        }

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
        Assert.False(await db.Set<Work>().AnyAsync(work => work.Title == "Без XSRF"));
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        Assert.Null(await users.FindByEmailAsync(email));
    }

    private async Task AssertPublicWorkAndPart(
        string workSlug,
        string partSlug,
        string expectedText,
        string? privateV2,
        int expectedParts,
        HttpStatusCode expectPartStatus = HttpStatusCode.OK)
    {
        using var guest = ApiClient.Create(factory);
        using var detail = await guest.GetAsync($"/api/v1/public/works/{workSlug}");
        using (var json = await ReadJson(detail, HttpStatusCode.OK))
        {
            var root = json.RootElement;
            Assert.Equal(expectedParts, root.GetProperty("parts").GetArrayLength());
            Assert.Equal(expectedParts, root.GetProperty("work").GetProperty("partCount").GetInt32());
            Assert.False(root.GetProperty("work").TryGetProperty("moderationRejectionReason", out _));
            Assert.False(root.GetProperty("work").TryGetProperty("deleteReason", out _));
            Assert.False(root.GetProperty("work").TryGetProperty("internalNote", out _));
            if (privateV2 is not null)
            {
                Assert.DoesNotContain(privateV2, root.GetRawText(), StringComparison.Ordinal);
            }
        }

        using var part = await guest.GetAsync($"/api/v1/public/works/{workSlug}/parts/{partSlug}");
        Assert.Equal(expectPartStatus, part.StatusCode);
        var body = await part.Content.ReadAsStringAsync();
        if (expectPartStatus == HttpStatusCode.OK)
        {
            using var json = JsonDocument.Parse(body);
            Assert.Equal(expectedText, json.RootElement.GetProperty("blocks")[0].GetProperty("text").GetString());
            Assert.Equal(JsonValueKind.Array, json.RootElement.GetProperty("blocks").ValueKind);
        }
        if (privateV2 is not null)
        {
            Assert.DoesNotContain(privateV2, body, StringComparison.Ordinal);
        }
    }

    private static async Task<JsonDocument> Preview(TestAccount account, Guid workId)
    {
        using var response = await account.Client.PostAsJsonAsync(
            $"/api/v1/studio/works/{workId}/deletion-preview", new { mode = "hard" });
        return await ReadJson(response, HttpStatusCode.OK);
    }

    private static Task<HttpResponseMessage> Login(ApiClient client, string email)
    {
        return client.PostAsJsonAsync("/api/v1/auth/login", new
        {
            email,
            password = Password,
            rememberMe = false
        });
    }

    private static void AssertAccount(JsonElement account, string userId, string email)
    {
        Assert.Equal(userId, account.GetProperty("userId").GetString());
        Assert.Equal(email, account.GetProperty("email").GetString());
        Assert.Equal(JsonValueKind.String, account.GetProperty("displayName").ValueKind);
        Assert.Equal(JsonValueKind.Array, account.GetProperty("roles").ValueKind);
        Assert.Contains(account.GetProperty("roles").EnumerateArray(), role => role.GetString() == MemorialRoles.User);
        Assert.True(account.GetProperty("emailConfirmed").GetBoolean());
        Assert.False(account.GetProperty("twoFactorEnabled").GetBoolean());
    }

    private static async Task<JsonDocument> ReadJson(HttpResponseMessage response, HttpStatusCode expected)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == expected,
            $"Expected {(int)expected}, got {(int)response.StatusCode}. Body: {body}");
        return JsonDocument.Parse(body);
    }

    private static byte[] CreatePng()
    {
        using var image = new MagickImage(MagickColors.White, 2, 2) { Format = MagickFormat.Png };
        using var stream = new MemoryStream();
        image.Write(stream);
        return stream.ToArray();
    }
}
