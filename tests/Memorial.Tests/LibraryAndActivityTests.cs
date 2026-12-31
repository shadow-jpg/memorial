using System.Net;
using System.Net.Http.Json;
using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Identity.Application;
using Memorial.Api.Modules.Publishing.Application;
using Memorial.Api.Modules.Reading.Application;
using Memorial.Api.Modules.Reading.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Memorial.Tests;

public sealed class LibraryAndActivityTests(MediaApiFactory factory) : IClassFixture<MediaApiFactory>
{
    [Fact]
    public async Task LibraryUpsertPreservesOmittedShelfAndExplicitFavoriteFalse()
    {
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        var published = await Published(reader, "Полки библиотеки");
        var later = await PutLibrary(reader, published.Work.Id, new { shelf = "later" });
        Assert.Equal("later", later.Shelf);
        Assert.False(later.IsFavorite);
        var favorite = await PutLibrary(reader, published.Work.Id, new { isFavorite = true });
        Assert.Equal("later", favorite.Shelf);
        Assert.True(favorite.IsFavorite);
        using var favoritesResponse = await reader.Client.GetAsync("/api/v1/library/favorites");
        Assert.Contains((await favoritesResponse.Content.ReadFromJsonAsync<LibraryItemDto[]>(TestJson.Options))!,
            item => item.WorkId == published.Work.Id);
        var notFavorite = await PutLibrary(reader, published.Work.Id, new { isFavorite = false });
        Assert.Equal("later", notFavorite.Shelf);
        Assert.False(notFavorite.IsFavorite);

        using var laterResponse = await reader.Client.GetAsync("/api/v1/library/items?shelf=later");
        Assert.Contains((await laterResponse.Content.ReadFromJsonAsync<LibraryItemDto[]>(TestJson.Options))!,
            item => item.WorkId == published.Work.Id);
        using var readingResponse = await reader.Client.GetAsync("/api/v1/library/items?shelf=reading");
        Assert.DoesNotContain((await readingResponse.Content.ReadFromJsonAsync<LibraryItemDto[]>(TestJson.Options))!,
            item => item.WorkId == published.Work.Id);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await reader.Client.GetAsync("/api/v1/library/items?shelf=bogus")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await reader.Client.PutAsJsonAsync(
            $"/api/v1/library/items/{published.Work.Id}", new { shelf = "bogus" })).StatusCode);
    }

    [Fact]
    public async Task RemoveIsIdempotentAndMissingWorkCannotBeAdded()
    {
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        var published = await Published(reader, "Удаление из библиотеки");
        await PutLibrary(reader, published.Work.Id, new { });
        for (var index = 0; index < 2; index++)
        {
            using var response = await reader.Client.PostAsJsonAsync(
                $"/api/v1/library/items/{published.Work.Id}/remove", new { });
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.True(JsonProperty(await response.Content.ReadAsStringAsync(), "removed"));
        }

        Assert.Equal(HttpStatusCode.NotFound, (await reader.Client.PutAsJsonAsync(
            $"/api/v1/library/items/{Guid.NewGuid()}", new { shelf = "reading" })).StatusCode);
    }

    [Fact]
    public async Task SoftDeleteHidesWorkSummaryButRestorePreservesLibraryFields()
    {
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        var published = await Published(reader, "Название скрытой книги E1");
        await PutLibrary(reader, published.Work.Id, new { shelf = "later", isFavorite = true });
        using var deleted = await reader.Client.PostAsJsonAsync(
            $"/api/v1/studio/works/{published.Work.Id}/soft-delete", new { reason = "Скрытие" });
        Assert.Equal(HttpStatusCode.OK, deleted.StatusCode);
        using var hiddenResponse = await reader.Client.GetAsync("/api/v1/library/items");
        var hiddenJson = await hiddenResponse.Content.ReadAsStringAsync();
        Assert.DoesNotContain(published.Work.Title, hiddenJson);
        var hidden = await hiddenResponse.Content.ReadFromJsonAsync<LibraryItemDto[]>(TestJson.Options);
        var hiddenItem = Assert.Single(hidden!, item => item.WorkId == published.Work.Id);
        Assert.Null(hiddenItem.Work);

        using var restored = await reader.Client.PostAsync($"/api/v1/studio/works/{published.Work.Id}/restore");
        Assert.Equal(HttpStatusCode.OK, restored.StatusCode);
        using var visibleResponse = await reader.Client.GetAsync("/api/v1/library/items");
        var visible = await visibleResponse.Content.ReadFromJsonAsync<LibraryItemDto[]>(TestJson.Options);
        var visibleItem = Assert.Single(visible!, item => item.WorkId == published.Work.Id);
        Assert.NotNull(visibleItem.Work);
        Assert.Equal("later", visibleItem.Shelf);
        Assert.True(visibleItem.IsFavorite);
    }

    [Fact]
    public async Task HardDeletePreviewCountsLibraryAndCascadeRemovesReadingRows()
    {
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        var published = await Published(reader, "Каскадное удаление E1");
        await PutLibrary(reader, published.Work.Id, new { shelf = "reading" });
        await E1TestHelper.SyncAsync(reader, E1TestHelper.Command(published));
        using var previewResponse = await reader.Client.PostAsJsonAsync(
            $"/api/v1/studio/works/{published.Work.Id}/deletion-preview", new { mode = "hard" });
        Assert.Equal(HttpStatusCode.OK, previewResponse.StatusCode);
        var preview = await previewResponse.Content.ReadFromJsonAsync<DeletionPreviewDto>(TestJson.Options);
        Assert.Equal(1, preview!.Impact.LibraryEntries);
        using var deleted = await reader.Client.PostAsJsonAsync(
            $"/api/v1/studio/works/{published.Work.Id}/hard-delete", new
            {
                confirmationToken = preview.ConfirmationToken,
                exactTitle = published.Work.Title,
                password = TestAccount.Password
            });
        Assert.Equal(HttpStatusCode.OK, deleted.StatusCode);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
        Assert.False(await db.Set<LibraryEntry>().AnyAsync(item => item.WorkId == published.Work.Id));
        Assert.False(await db.Set<UserReadingPosition>().AnyAsync(item => item.WorkId == published.Work.Id));
        Assert.False(await db.Set<UserPartProgress>().AnyAsync(item => item.WorkPartId == published.Part.Id));
        Assert.False(await db.Set<UserBlockVisit>().AnyAsync(item => item.WorkPartId == published.Part.Id));
        Assert.False(await db.Set<ReadingHistoryEntry>().AnyAsync(item => item.WorkId == published.Work.Id));
        Assert.False(await db.Set<UserWorkCompletion>().AnyAsync(item => item.WorkId == published.Work.Id));
    }

    [Fact]
    public async Task HistoryContainsSyncedPartAndHidesTitleAfterSoftDelete()
    {
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        var published = await Published(reader, "История скрытой книги E1");
        await E1TestHelper.SyncAsync(reader, E1TestHelper.Command(published));
        using var initialResponse = await reader.Client.GetAsync("/api/v1/library/history");
        var initial = await initialResponse.Content.ReadFromJsonAsync<LibraryHistoryItemDto[]>(TestJson.Options);
        var initialItem = Assert.Single(initial!, item => item.WorkId == published.Work.Id);
        Assert.Equal(published.Part.Id, initialItem.WorkPartId);
        Assert.NotNull(initialItem.Work);
        Assert.Equal(published.Part.Title, initialItem.PartTitle);

        await reader.Client.PostAsJsonAsync($"/api/v1/studio/works/{published.Work.Id}/soft-delete",
            new { reason = "Скрыть историю" });
        using var hiddenResponse = await reader.Client.GetAsync("/api/v1/library/history");
        var json = await hiddenResponse.Content.ReadAsStringAsync();
        Assert.DoesNotContain(published.Work.Title, json);
        var hidden = await hiddenResponse.Content.ReadFromJsonAsync<LibraryHistoryItemDto[]>(TestJson.Options);
        var hiddenItem = Assert.Single(hidden!, item => item.WorkId == published.Work.Id);
        Assert.Null(hiddenItem.Work);
        Assert.Null(hiddenItem.PartTitle);
    }

    [Fact]
    public async Task SubscriptionUpsertIsIdempotentAndValidatesAuthor()
    {
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        var published = await Published(reader, "Автор подписки");
        for (var index = 0; index < 2; index++)
        {
            using var response = await reader.Client.PutAsJsonAsync(
                $"/api/v1/library/subscriptions/{published.Work.AuthorId}", new { subscribed = true });
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        using var subscriptionsResponse = await reader.Client.GetAsync("/api/v1/library/subscriptions");
        var subscriptions = await subscriptionsResponse.Content.ReadFromJsonAsync<AuthorSubscriptionDto[]>(TestJson.Options);
        Assert.Single(subscriptions!, item => item.AuthorId == published.Work.AuthorId);
        Assert.Equal(HttpStatusCode.NotFound, (await reader.Client.PutAsJsonAsync(
            $"/api/v1/library/subscriptions/{Guid.NewGuid()}", new { subscribed = true })).StatusCode);
        using var removed = await reader.Client.PutAsJsonAsync(
            $"/api/v1/library/subscriptions/{published.Work.AuthorId}", new { subscribed = false });
        Assert.Equal(HttpStatusCode.OK, removed.StatusCode);
        using var empty = await reader.Client.GetAsync("/api/v1/library/subscriptions");
        Assert.DoesNotContain((await empty.Content.ReadFromJsonAsync<AuthorSubscriptionDto[]>(TestJson.Options))!,
            item => item.AuthorId == published.Work.AuthorId);
    }

    [Fact]
    public async Task NewWorkNotificationDisappearsOnSoftDeleteAndReturnsOnRestore()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var subscriber = await D1TestHelper.CreateUserAsync(factory);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        var draft = await D1TestHelper.CreateWorkAsync(author, "Уведомление новой книги E1");
        using var subscribed = await subscriber.Client.PutAsJsonAsync(
            $"/api/v1/library/subscriptions/{draft.AuthorId}", new { subscribed = true });
        Assert.Equal(HttpStatusCode.OK, subscribed.StatusCode);
        var part = await D1TestHelper.CreatePartAsync(author, draft.Id);
        await D1TestHelper.SaveDraftAsync(author, part.Id, D1TestHelper.TextBlock("Текст"));
        await D1TestHelper.PublishAsync(author, moderator, draft.Id);

        var initial = await Notifications(subscriber);
        Assert.Equal(1, initial.UnreadCount);
        Assert.Single(initial.Items, item => item.Type == "newWork" && item.WorkId == draft.Id);
        await author.Client.PostAsJsonAsync($"/api/v1/studio/works/{draft.Id}/soft-delete", new { reason = "Скрыть" });
        var hidden = await Notifications(subscriber);
        Assert.Equal(0, hidden.UnreadCount);
        Assert.DoesNotContain(hidden.Items, item => item.Type == "newWork" && item.WorkId == draft.Id);
        await author.Client.PostAsync($"/api/v1/studio/works/{draft.Id}/restore");
        var restored = await Notifications(subscriber);
        Assert.Equal(1, restored.UnreadCount);
        Assert.Single(restored.Items, item => item.Type == "newWork" && item.WorkId == draft.Id);
    }

    [Fact]
    public async Task NotificationWriterDeduplicatesWithinAndAcrossTransactions()
    {
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
            var writer = scope.ServiceProvider.GetRequiredService<INotificationWriter>();
            await writer.NotifyUserAsync(db, reader.UserId, "system", "Один", "Тело", "/library", null,
                "same-key", DateTimeOffset.UtcNow);
            await writer.NotifyUserAsync(db, reader.UserId, "system", "Один", "Тело", "/library", null,
                "same-key", DateTimeOffset.UtcNow);
            await db.SaveChangesAsync();
            await writer.NotifyUserAsync(db, reader.UserId, "system", "Один", "Тело", "/library", null,
                "same-key", DateTimeOffset.UtcNow);
            await db.SaveChangesAsync();
            Assert.Equal(1, await db.Set<NotificationItem>().CountAsync(item =>
                item.UserId == reader.UserId && item.DedupKey == "same-key"));
        }
    }

    [Fact]
    public async Task NotificationReadIgnoresForeignIdsAndAllClearsUnreadCount()
    {
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        using var other = await D1TestHelper.CreateUserAsync(factory);
        Guid ownId;
        Guid foreignId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
            ownId = await AddNotification(db, reader.UserId, "own");
            foreignId = await AddNotification(db, other.UserId, "foreign");
            await db.SaveChangesAsync();
        }

        using var foreignRead = await reader.Client.PostAsJsonAsync("/api/v1/library/notifications/read", new
        {
            ids = new[] { foreignId.ToString() },
            all = false
        });
        Assert.Equal(HttpStatusCode.OK, foreignRead.StatusCode);
        Assert.Equal(1, (await Notifications(reader)).UnreadCount);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
            Assert.Null(await db.Set<NotificationItem>().Where(item => item.Id == foreignId)
                .Select(item => item.ReadAt).SingleAsync());
            Assert.Null(await db.Set<NotificationItem>().Where(item => item.Id == ownId)
                .Select(item => item.ReadAt).SingleAsync());
        }

        using var readAll = await reader.Client.PostAsJsonAsync("/api/v1/library/notifications/read",
            new { ids = (string[]?)null, all = true });
        Assert.Equal(HttpStatusCode.OK, readAll.StatusCode);
        Assert.Equal(0, (await Notifications(reader)).UnreadCount);
    }

    [Fact]
    public async Task RejectCreatesModerationNotificationWithReasonForAuthor()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        var work = await D1TestHelper.CreateWorkAsync(author, "Отклонённая работа E1");
        var part = await D1TestHelper.CreatePartAsync(author, work.Id);
        await D1TestHelper.SaveDraftAsync(author, part.Id, D1TestHelper.TextBlock("Текст"));
        await D1TestHelper.SubmitAsync(author, work.Id);
        const string reason = "Нужно указать точный источник публикации";
        using var rejected = await moderator.Client.PostAsJsonAsync(
            $"/api/v1/moderation/submissions/{work.Id}/reject", new { reason });
        Assert.Equal(HttpStatusCode.OK, rejected.StatusCode);
        var notifications = await Notifications(author);
        var notification = Assert.Single(notifications.Items, item => item.Type == "moderation");
        Assert.Equal(reason, notification.Body);
        Assert.False(notification.IsWorkAvailable);
        Assert.Equal("/studio", notification.Url);
    }

    [Fact]
    public async Task NewPartInPublishedWorkNotifiesSubscriberOnce()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var subscriber = await D1TestHelper.CreateUserAsync(factory);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        var published = await E1TestHelper.CreatePublishedWorkAsync(factory, author, moderator, "Новая часть E1");
        await subscriber.Client.PutAsJsonAsync($"/api/v1/library/subscriptions/{published.Work.AuthorId}",
            new { subscribed = true });
        var second = await D1TestHelper.CreatePartAsync(author, published.Work.Id, "Вторая часть");
        await D1TestHelper.SaveDraftAsync(author, second.Id, D1TestHelper.TextBlock("Новая глава"));
        await D1TestHelper.PublishAsync(author, moderator, published.Work.Id);
        var notifications = await Notifications(subscriber);
        Assert.Single(notifications.Items, item => item.Type == "newPart" && item.WorkId == published.Work.Id);
        Assert.Equal(1, notifications.UnreadCount);
        using var repeated = await moderator.Client.PostAsJsonAsync(
            $"/api/v1/moderation/submissions/{published.Work.Id}/approve", new { note = "Повтор" });
        Assert.Equal(HttpStatusCode.Conflict, repeated.StatusCode);
        Assert.Single((await Notifications(subscriber)).Items, item => item.Type == "newPart");
    }

    [Fact]
    public async Task ValidActivityCountsOnceAcrossThreeOfflineRetries()
    {
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        var published = await Published(reader, "Активное время");
        var interval = E1TestHelper.Interval(published);
        var first = await E1TestHelper.ActivityAsync(reader, interval);
        Assert.Equal(1, first.AcceptedCount);
        Assert.Equal(600, first.AcceptedSeconds);
        Assert.Equal(600, first.TotalActiveSeconds);
        var second = await E1TestHelper.ActivityAsync(reader, interval);
        var third = await E1TestHelper.ActivityAsync(reader, interval);
        Assert.Equal(1, second.DuplicateCount);
        Assert.Equal(1, third.DuplicateCount);
        Assert.Equal(0, second.AcceptedSeconds);
        Assert.Equal(600, third.TotalActiveSeconds);
    }

    [Fact]
    public async Task InvisibleOrInteractionlessIntervalsAreRejected()
    {
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        var published = await Published(reader, "Фоновая вкладка");
        var invisible = E1TestHelper.Interval(published, wasVisible: false);
        var passive = E1TestHelper.Interval(published, hadInteraction: false);
        var response = await E1TestHelper.ActivityAsync(reader, invisible, passive);
        Assert.Equal(0, response.AcceptedCount);
        Assert.Equal(2, response.RejectedCount);
        Assert.Equal(0, response.TotalActiveSeconds);
    }

    [Fact]
    public async Task ImplausibleDurationAndActiveSecondsAreRejected()
    {
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        var published = await Published(reader, "Неправдоподобные часы");
        var started = DateTimeOffset.UtcNow.AddMinutes(-10);
        var exaggerated = E1TestHelper.Interval(published);
        exaggerated.StartedAt = started;
        exaggerated.EndedAt = started.AddMinutes(5);
        exaggerated.ActiveSeconds = 3600;
        var tooLong = E1TestHelper.Interval(published);
        tooLong.StartedAt = started;
        tooLong.EndedAt = started.AddMinutes(31);
        tooLong.ActiveSeconds = 1800;
        var response = await E1TestHelper.ActivityAsync(reader, exaggerated, tooLong);
        Assert.Equal(0, response.AcceptedCount);
        Assert.Equal(2, response.RejectedCount);
        Assert.Equal(0, response.TotalActiveSeconds);
    }

    [Fact]
    public async Task FutureAndForeignPartIntervalsAreRejected()
    {
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        var published = await Published(reader, "Границы интервалов");
        var future = E1TestHelper.Interval(published, startedAt: DateTimeOffset.UtcNow.AddHours(1));
        var foreign = E1TestHelper.Interval(published);
        foreign.WorkPartId = Guid.NewGuid();
        var response = await E1TestHelper.ActivityAsync(reader, future, foreign);
        Assert.Equal(0, response.AcceptedCount);
        Assert.Equal(2, response.RejectedCount);
        Assert.Equal(0, response.TotalActiveSeconds);
    }

    [Fact]
    public async Task DailyCapRejectsWholeIntervalsAboveSixteenHours()
    {
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        var published = await Published(reader, "Дневной предохранитель");
        var intervals = Enumerable.Range(0, 100).Select(_ =>
            E1TestHelper.Interval(published, activeSeconds: 1800)).ToArray();
        var response = await E1TestHelper.ActivityAsync(reader, intervals);
        Assert.Equal(32, response.AcceptedCount);
        Assert.Equal(68, response.RejectedCount);
        Assert.Equal(57600, response.AcceptedSeconds);
        Assert.Equal(57600, response.TotalActiveSeconds);
        var extra = await E1TestHelper.ActivityAsync(reader, E1TestHelper.Interval(published, activeSeconds: 1));
        Assert.Equal(0, extra.AcceptedCount);
        Assert.Equal(1, extra.RejectedCount);
        Assert.Equal(57600, extra.TotalActiveSeconds);
    }

    private async Task<E1Work> Published(TestAccount author, string title)
    {
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        return await E1TestHelper.CreatePublishedWorkAsync(factory, author, moderator, title);
    }

    private static async Task<LibraryItemDto> PutLibrary(TestAccount reader, Guid workId, object body)
    {
        using var response = await reader.Client.PutAsJsonAsync($"/api/v1/library/items/{workId}", body);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<LibraryItemDto>(TestJson.Options))!;
    }

    private static async Task<NotificationsResponse> Notifications(TestAccount reader)
    {
        using var response = await reader.Client.GetAsync("/api/v1/library/notifications");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<NotificationsResponse>(TestJson.Options))!;
    }

    private static async Task<Guid> AddNotification(MemorialDbContext db, Guid userId, string key)
    {
        var id = Guid.NewGuid();
        db.Add(new NotificationItem
        {
            Id = id,
            UserId = userId,
            Type = "system",
            Title = key,
            Body = key,
            Url = "/library",
            DedupKey = key,
            CreatedAt = DateTimeOffset.UtcNow
        });
        await Task.CompletedTask;
        return id;
    }

    private static bool JsonProperty(string json, string property)
    {
        using var document = System.Text.Json.JsonDocument.Parse(json);
        return document.RootElement.GetProperty(property).GetBoolean();
    }
}
