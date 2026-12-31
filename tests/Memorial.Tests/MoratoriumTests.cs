using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Catalog.Domain;
using Memorial.Api.Modules.Identity.Application;
using Memorial.Api.Modules.Moderation.Application;
using Memorial.Api.Modules.Moderation.Domain;
using Memorial.Api.Modules.Reading.Domain;
using Memorial.Api.Shared.Domain;
using Memorial.Api.Shared.Email;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Memorial.Tests;

public sealed class MoratoriumTests(MediaApiFactory factory) : IClassFixture<MediaApiFactory>
{
    [Fact]
    public async Task CreateUses48HoursByDefault()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        var published = await F1TestHelper.PublishedAsync(factory, author, moderator, "Срок по умолчанию F1");
        using var response = await F1TestHelper.CreateMoratoriumAsync(moderator, "work", published.Work.Id);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var dto = await response.Content.ReadFromJsonAsync<MoratoriumDto>(TestJson.Options);
        Assert.Equal(48, (dto!.EndsAt!.Value - dto.StartsAt).TotalHours, 3);
        Assert.Equal("active", dto.Status);
        Assert.Single(dto.History);
    }

    [Fact]
    public async Task IndefiniteIgnoresDurationAndDoesNotExpire()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        var published = await F1TestHelper.PublishedAsync(factory, author, moderator, "Бессрочный F1");
        using var response = await F1TestHelper.CreateMoratoriumAsync(moderator, "work", published.Work.Id, 11, true);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var dto = await response.Content.ReadFromJsonAsync<MoratoriumDto>(TestJson.Options);
        Assert.True(dto!.IsIndefinite);
        Assert.Null(dto.EndsAt);
        using (var scope = factory.Services.CreateScope())
        {
            var processor = scope.ServiceProvider.GetRequiredService<IMoratoriumExpiryProcessor>();
            await processor.ProcessExpiredAsync(DateTimeOffset.UtcNow.AddDays(365));
        }
        using var current = await moderator.Client.GetAsync($"/api/v1/moderation/moratoriums/{dto.Id}");
        var after = await current.Content.ReadFromJsonAsync<MoratoriumDto>(TestJson.Options);
        Assert.Equal("active", after!.Status);
        Assert.Null(after.LiftedAt);
    }

    [Theory]
    [InlineData(11)]
    [InlineData(192)]
    public async Task DurationOutsideRangeReturns400(double hours)
    {
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        using var response = await F1TestHelper.CreateMoratoriumAsync(moderator, "work", Guid.NewGuid(), hours);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("moratorium_duration_out_of_range", await D1TestHelper.ProblemCodeAsync(response));
    }

    [Theory]
    [InlineData(12)]
    [InlineData(168)]
    public async Task BoundaryDurationsAreAccepted(double hours)
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        var published = await F1TestHelper.PublishedAsync(factory, author, moderator, $"Граница {hours} F1");
        using var response = await F1TestHelper.CreateMoratoriumAsync(moderator, "work", published.Work.Id, hours);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var dto = await response.Content.ReadFromJsonAsync<MoratoriumDto>(TestJson.Options);
        Assert.Equal(hours, (dto!.EndsAt!.Value - dto.StartsAt).TotalHours, 3);
    }

    [Fact]
    public async Task GuestGets401WithoutHtmlRedirect()
    {
        using var guest = ApiClient.Create(factory);
        using var response = await guest.GetAsync("/api/v1/moderation/moratoriums");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.DoesNotContain("<html", await response.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AuthorAndMemorialEditorGet403OnStaffEndpoints()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var editor = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.MemorialEditor]);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        var published = await F1TestHelper.PublishedAsync(factory, author, moderator, "Роли staff F1");
        using var createdResponse = await F1TestHelper.CreateMoratoriumAsync(moderator, "work", published.Work.Id);
        var created = await createdResponse.Content.ReadFromJsonAsync<MoratoriumDto>(TestJson.Options);
        using var authorCreate = await F1TestHelper.CreateMoratoriumAsync(author, "work", Guid.NewGuid());
        using var editorCreate = await F1TestHelper.CreateMoratoriumAsync(editor, "work", Guid.NewGuid());
        using var lift = await author.Client.PostAsJsonAsync(
            $"/api/v1/moderation/moratoriums/{created!.Id}/lift", new { reason = "Самостоятельное снятие" });
        using var extend = await author.Client.PostAsJsonAsync(
            $"/api/v1/moderation/moratoriums/{created.Id}/extend",
            new { durationHours = 24, reasonText = "Самостоятельное продление" });
        using var reason = await author.Client.PostAsJsonAsync(
            $"/api/v1/moderation/moratoriums/{created.Id}/reason",
            new { reasonCode = "spam", reasonText = "Самостоятельная смена причины" });
        Assert.Equal(HttpStatusCode.Forbidden, authorCreate.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, editorCreate.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, lift.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, extend.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, reason.StatusCode);
        using var authorList = await author.Client.GetAsync("/api/v1/moderation/moratoriums");
        Assert.Equal(HttpStatusCode.Forbidden, authorList.StatusCode);
    }

    [Fact]
    public async Task AdminCanCreateAndStaffListValidatesFilters()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        using var admin = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Admin]);
        var published = await F1TestHelper.PublishedAsync(factory, author, moderator, "Админский мораторий F1");
        using var response = await F1TestHelper.CreateMoratoriumAsync(admin, "WORK", published.Work.Id);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var dto = await response.Content.ReadFromJsonAsync<MoratoriumDto>(TestJson.Options);
        Assert.Equal("work", dto!.TargetType);
        using var filtered = await moderator.Client.GetAsync(
            $"/api/v1/moderation/moratoriums?activeOnly=true&targetType=WORK&targetId={published.Work.Id}");
        Assert.Equal(HttpStatusCode.OK, filtered.StatusCode);
        Assert.Contains(dto.Id.ToString(), await filtered.Content.ReadAsStringAsync());
        using var invalidType = await moderator.Client.GetAsync("/api/v1/moderation/moratoriums?targetType=chapter");
        using var invalidId = await moderator.Client.GetAsync("/api/v1/moderation/moratoriums?targetId=not-guid");
        Assert.Equal(HttpStatusCode.BadRequest, invalidType.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, invalidId.StatusCode);
    }

    [Fact]
    public async Task InvalidReasonAndMissingTargetAreRejected()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        var published = await F1TestHelper.PublishedAsync(factory, author, moderator, "Валидация причин F1");
        using var shortReason = await F1TestHelper.CreateMoratoriumAsync(moderator, "work", published.Work.Id,
            reasonText: "abc");
        using var badCode = await F1TestHelper.CreateMoratoriumAsync(moderator, "work", published.Work.Id,
            reasonCode: "unknown");
        using var missing = await F1TestHelper.CreateMoratoriumAsync(moderator, "work", Guid.NewGuid());
        Assert.Equal(HttpStatusCode.BadRequest, shortReason.StatusCode);
        Assert.Equal("reason_required", await D1TestHelper.ProblemCodeAsync(shortReason));
        Assert.Equal(HttpStatusCode.BadRequest, badCode.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task IdempotencyKeyCreatesOneRowAndOneNotification()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        var published = await F1TestHelper.PublishedAsync(factory, author, moderator, "Идемпотентный мораторий F1");
        var key = $"key-{Guid.NewGuid():N}";
        using var first = await F1TestHelper.CreateMoratoriumWithKeyAsync(moderator, published.Work.Id, key);
        using var second = await F1TestHelper.CreateMoratoriumWithKeyAsync(moderator, published.Work.Id, key);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        var firstDto = await first.Content.ReadFromJsonAsync<MoratoriumDto>(TestJson.Options);
        var secondDto = await second.Content.ReadFromJsonAsync<MoratoriumDto>(TestJson.Options);
        Assert.Equal(firstDto!.Id, secondDto!.Id);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
        Assert.Equal(1, await db.Set<Moratorium>().CountAsync(item => item.TargetId == published.Work.Id));
        Assert.Equal(1, await db.Set<NotificationItem>().CountAsync(item =>
            item.UserId == author.UserId && item.Type == "moratorium" && item.WorkId == published.Work.Id));
    }

    [Fact]
    public async Task ExtendAppendsHistoryAndSendsSecondNotification()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        var published = await F1TestHelper.PublishedAsync(factory, author, moderator, "Продление моратория F1");
        using var createdResponse = await F1TestHelper.CreateMoratoriumAsync(moderator, "work", published.Work.Id);
        var created = await createdResponse.Content.ReadFromJsonAsync<MoratoriumDto>(TestJson.Options);
        using var extendedResponse = await moderator.Client.PostAsJsonAsync(
            $"/api/v1/moderation/moratoriums/{created!.Id}/extend",
            new { durationHours = 72, reasonText = "Продлено для повторной проверки" });
        Assert.Equal(HttpStatusCode.OK, extendedResponse.StatusCode);
        var extended = await extendedResponse.Content.ReadFromJsonAsync<MoratoriumDto>(TestJson.Options);
        Assert.Equal(2, extended!.History.Count);
        Assert.Equal(72, (extended.EndsAt!.Value - DateTimeOffset.UtcNow).TotalHours, 1);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
        var stored = await db.Set<Moratorium>().SingleAsync(item => item.Id == created.Id);
        Assert.Equal(created.EndsAt, stored.InitialEndsAt);
        Assert.Equal(2, await db.Set<NotificationItem>().CountAsync(item =>
            item.UserId == author.UserId && item.WorkId == published.Work.Id && item.Type == "moratorium"));
        using var liftedExtend = await moderator.Client.PostAsJsonAsync(
            $"/api/v1/moderation/moratoriums/{created.Id}/lift", new { reason = "Проверка завершена" });
        using var conflict = await moderator.Client.PostAsJsonAsync(
            $"/api/v1/moderation/moratoriums/{created.Id}/extend",
            new { durationHours = 24, reasonText = "Нельзя продлить снятый" });
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
    }

    [Fact]
    public async Task LiftIsIdempotentAndNewRestrictionUsesNewRow()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        var published = await F1TestHelper.PublishedAsync(factory, author, moderator, "Повторное ограничение F1");
        using var createdResponse = await F1TestHelper.CreateMoratoriumAsync(moderator, "work", published.Work.Id);
        var created = await createdResponse.Content.ReadFromJsonAsync<MoratoriumDto>(TestJson.Options);
        using var lifted = await moderator.Client.PostAsJsonAsync(
            $"/api/v1/moderation/moratoriums/{created!.Id}/lift", new { reason = "Ограничение снято" });
        using var repeated = await moderator.Client.PostAsJsonAsync(
            $"/api/v1/moderation/moratoriums/{created.Id}/lift", new { reason = "Повтор снятия" });
        Assert.Equal(HttpStatusCode.OK, lifted.StatusCode);
        Assert.Equal(HttpStatusCode.OK, repeated.StatusCode);
        var dto = await repeated.Content.ReadFromJsonAsync<MoratoriumDto>(TestJson.Options);
        Assert.Equal("lifted", dto!.Status);
        Assert.Equal(1, dto.History.Count(item => item.EventType == "lifted"));
        using var secondResponse = await F1TestHelper.CreateMoratoriumAsync(moderator, "work", published.Work.Id);
        var second = await secondResponse.Content.ReadFromJsonAsync<MoratoriumDto>(TestJson.Options);
        Assert.NotEqual(created.Id, second!.Id);
    }

    [Fact]
    public async Task ReasonChangeIsAppendOnly()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        var published = await F1TestHelper.PublishedAsync(factory, author, moderator, "Изменение причины F1");
        using var createdResponse = await F1TestHelper.CreateMoratoriumAsync(moderator, "work", published.Work.Id);
        var created = await createdResponse.Content.ReadFromJsonAsync<MoratoriumDto>(TestJson.Options);
        using var changed = await moderator.Client.PostAsJsonAsync(
            $"/api/v1/moderation/moratoriums/{created!.Id}/reason",
            new { reasonCode = "spam", reasonText = "Уточнённое обоснование модератора" });
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        var dto = await changed.Content.ReadFromJsonAsync<MoratoriumDto>(TestJson.Options);
        Assert.Equal("spam", dto!.ReasonCode);
        Assert.Equal(2, dto.History.Count);
        Assert.Contains(dto.History, item => item.EventType == "reasonChanged");
        Assert.Contains(dto.History, item => item.EventType == "created" && item.Note == created.ReasonText);
    }

    [Fact]
    public async Task MineContainsReasonButNeverInternalNoteOrCreator()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        var published = await F1TestHelper.PublishedAsync(factory, author, moderator, "Приватная заметка F1");
        using var created = await F1TestHelper.CreateMoratoriumAsync(moderator, "work", published.Work.Id,
            internalNote: "SECRET-INTERNAL-NOTE");
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var json = await author.Client.GetStringAsync("/api/v1/moderation/moratoriums/mine");
        Assert.Contains("Необходима дополнительная проверка", json);
        Assert.DoesNotContain("SECRET-INTERNAL-NOTE", json);
        Assert.DoesNotContain("internalNote", json);
        Assert.DoesNotContain("createdBy", json);
    }

    [Fact]
    public async Task ActiveMoratoriumBlocksAuthorSoftDelete()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        var published = await F1TestHelper.PublishedAsync(factory, author, moderator, "Запрет удаления F1");
        using var created = await F1TestHelper.CreateMoratoriumAsync(moderator, "work", published.Work.Id);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        using var delete = await author.Client.PostAsJsonAsync(
            $"/api/v1/studio/works/{published.Work.Id}/soft-delete", new { reason = "Попытка удалить" });
        Assert.Equal(HttpStatusCode.Forbidden, delete.StatusCode);
        Assert.Equal("moratorium_active", await D1TestHelper.ProblemCodeAsync(delete));
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
        Assert.Null(await db.Set<Work>().Where(item => item.Id == published.Work.Id).Select(item => item.DeletedAt).SingleAsync());
    }

    [Fact]
    public async Task OutboxWriterDeduplicatesInLocalBeforeSave()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
        var writer = scope.ServiceProvider.GetRequiredService<INotificationOutboxWriter>();
        var key = $"local-{Guid.NewGuid():N}";
        Assert.True(await writer.EnqueueAsync(db, "person@example.test", "Тема", "Текст", "test", key,
            DateTimeOffset.UtcNow));
        Assert.False(await writer.EnqueueAsync(db, "person@example.test", "Тема", "Текст", "test", key,
            DateTimeOffset.UtcNow));
        await db.SaveChangesAsync();
        Assert.Equal(1, await db.Set<NotificationOutboxMessage>().CountAsync(item => item.IdempotencyKey == key));
    }

    [Fact]
    public async Task MoratoriumEmailIsDeliveredOnceThroughOutboxProcessor()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        var published = await F1TestHelper.PublishedAsync(factory, author, moderator, "Outbox доставка F1");
        var sink = factory.Services.GetRequiredService<ICapturedEmailStore>();
        var before = sink.GetEmails(author.Email).Count;
        using var created = await F1TestHelper.CreateMoratoriumAsync(moderator, "work", published.Work.Id);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(before, sink.GetEmails(author.Email).Count);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
            Assert.Equal(1, await db.Set<NotificationOutboxMessage>().CountAsync(item =>
                item.RecipientEmail == author.Email && item.TemplateKind == "moratorium" && item.SentAt == null));
            var processor = scope.ServiceProvider.GetRequiredService<INotificationOutboxProcessor>();
            Assert.True(await processor.ProcessPendingAsync() >= 1);
            Assert.Equal(0, await processor.ProcessPendingAsync());
            Assert.True(await db.Set<NotificationOutboxMessage>().Where(item => item.RecipientEmail == author.Email)
                .AllAsync(item => item.SentAt != null));
        }
        Assert.Equal(before + 1, sink.GetEmails(author.Email).Count);
    }

    [Fact]
    public async Task AppealOwnershipResolutionAndStaffRulesAreEnforced()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var other = await D1TestHelper.CreateUserAsync(factory);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        var published = await F1TestHelper.PublishedAsync(factory, author, moderator, "Апелляция моратория F1");
        using var createdResponse = await F1TestHelper.CreateMoratoriumAsync(moderator, "work", published.Work.Id);
        var created = await createdResponse.Content.ReadFromJsonAsync<MoratoriumDto>(TestJson.Options);
        using var forbidden = await other.Client.PostAsJsonAsync(
            $"/api/v1/moderation/moratoriums/{created!.Id}/appeal", new { text = "Посторонняя апелляция" });
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        using var appealed = await author.Client.PostAsJsonAsync(
            $"/api/v1/moderation/moratoriums/{created.Id}/appeal", new { text = "Прошу пересмотреть ограничение" });
        Assert.Equal(HttpStatusCode.Accepted, appealed.StatusCode);
        using var appealJson = JsonDocument.Parse(await appealed.Content.ReadAsStringAsync());
        var appealId = appealJson.RootElement.GetProperty("appealId").GetGuid();
        using var authorStaff = await author.Client.GetAsync("/api/v1/moderation/moratorium-appeals");
        using var authorResolve = await author.Client.PostAsJsonAsync(
            $"/api/v1/moderation/moratorium-appeals/{appealId}/resolve",
            new { decision = "accepted", note = "Самостоятельное решение" });
        Assert.Equal(HttpStatusCode.Forbidden, authorStaff.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, authorResolve.StatusCode);
        using var resolved = await moderator.Client.PostAsJsonAsync(
            $"/api/v1/moderation/moratorium-appeals/{appealId}/resolve",
            new { decision = "accepted", note = "Ограничение было ошибочным" });
        Assert.Equal(HttpStatusCode.OK, resolved.StatusCode);
        using var publicWork = await author.Client.GetAsync($"/api/v1/public/works/{published.Work.Slug}");
        Assert.Equal(HttpStatusCode.OK, publicWork.StatusCode);
        using var repeated = await moderator.Client.PostAsJsonAsync(
            $"/api/v1/moderation/moratorium-appeals/{appealId}/resolve",
            new { decision = "accepted", note = "Повторное решение" });
        Assert.Equal(HttpStatusCode.Conflict, repeated.StatusCode);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
        Assert.True(await db.Set<MoratoriumHistoryEntry>().AnyAsync(item =>
            item.MoratoriumId == created.Id && item.EventType == "lifted"));
        Assert.True(await db.Set<AuditEvent>().AnyAsync(item =>
            item.TargetId == appealId && item.Action == "moratorium.appealResolved"));
    }

    [Fact]
    public async Task RejectedAppealDoesNotLiftMoratorium()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        var published = await F1TestHelper.PublishedAsync(factory, author, moderator, "Отклонённая апелляция F1");
        using var createdResponse = await F1TestHelper.CreateMoratoriumAsync(moderator, "work", published.Work.Id);
        var created = await createdResponse.Content.ReadFromJsonAsync<MoratoriumDto>(TestJson.Options);
        using var appealed = await author.Client.PostAsJsonAsync(
            $"/api/v1/moderation/moratoriums/{created!.Id}/appeal", new { text = "Прошу пересмотреть решение" });
        using var appealJson = JsonDocument.Parse(await appealed.Content.ReadAsStringAsync());
        var appealId = appealJson.RootElement.GetProperty("appealId").GetGuid();
        using var resolved = await moderator.Client.PostAsJsonAsync(
            $"/api/v1/moderation/moratorium-appeals/{appealId}/resolve",
            new { decision = "rejected", note = "Ограничение подтверждено" });
        Assert.Equal(HttpStatusCode.OK, resolved.StatusCode);
        using var publicWork = await author.Client.GetAsync($"/api/v1/public/works/{published.Work.Slug}");
        Assert.Equal(HttpStatusCode.NotFound, publicWork.StatusCode);
        using var current = await moderator.Client.GetAsync($"/api/v1/moderation/moratoriums/{created.Id}");
        var currentDto = await current.Content.ReadFromJsonAsync<MoratoriumDto>(TestJson.Options);
        Assert.Equal("active", currentDto!.Status);
        Assert.Null(currentDto.LiftedAt);
    }
}
