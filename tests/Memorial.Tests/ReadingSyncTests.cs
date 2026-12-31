using System.Net;
using System.Net.Http.Json;
using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Identity.Application;
using Memorial.Api.Modules.Reading.Application;
using Memorial.Api.Modules.Reading.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Memorial.Tests;

public sealed class ReadingSyncTests(MediaApiFactory factory) : IClassFixture<MediaApiFactory>
{
    [Fact]
    public async Task EmptyAndOversizedSyncBatchesReturn400()
    {
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        using var empty = await reader.Client.PostAsJsonAsync("/api/v1/reading/sync", new
        {
            commands = Array.Empty<object>()
        });
        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);
        using var large = await reader.Client.PostAsJsonAsync("/api/v1/reading/sync", new
        {
            commands = Enumerable.Range(0, 101).Select(_ => new { commandId = Guid.NewGuid() }).ToArray()
        });
        Assert.Equal(HttpStatusCode.BadRequest, large.StatusCode);
    }

    [Fact]
    public async Task RepeatingCommandIsIdempotentAndDoesNotDuplicateVisits()
    {
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        var published = await Published(reader, "Идемпотентная команда");
        var command = E1TestHelper.Command(published);
        var first = await E1TestHelper.SyncAsync(reader, command);
        Assert.True(Assert.Single(first.Results).Applied);
        var serverUpdatedAt = first.Results[0].Position!.UpdatedAt;
        var second = await E1TestHelper.SyncAsync(reader, command);
        var third = await E1TestHelper.SyncAsync(reader, command);
        Assert.False(Assert.Single(second.Results).Applied);
        Assert.False(Assert.Single(third.Results).Applied);
        Assert.Equal(serverUpdatedAt, second.Results[0].Position!.UpdatedAt);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
        Assert.Equal(1, await db.Set<PositionSyncCommand>().CountAsync(item =>
            item.UserId == reader.UserId && item.CommandId == command.CommandId));
        Assert.Equal(1, await db.Set<UserBlockVisit>().CountAsync(item => item.UserId == reader.UserId));
        Assert.Equal(command.CommandId, await db.Set<UserReadingPosition>().Where(item =>
            item.UserId == reader.UserId && item.WorkId == published.Work.Id)
            .Select(item => item.LastCommandId).SingleAsync());
    }

    [Fact]
    public async Task SameRevisionAndTimestampFromDeviceDoesNotOverwritePosition()
    {
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        var published = await Published(reader, "Дубль ревизии");
        var timestamp = DateTimeOffset.UtcNow.AddMinutes(-1);
        var first = E1TestHelper.Command(published, clientRevision: 7, updatedAt: timestamp);
        first.CharacterOffset = 10;
        var duplicate = E1TestHelper.Command(published, clientRevision: 7, updatedAt: timestamp);
        duplicate.CharacterOffset = 90;
        Assert.True(Assert.Single((await E1TestHelper.SyncAsync(reader, first)).Results).Applied);
        var result = Assert.Single((await E1TestHelper.SyncAsync(reader, duplicate)).Results);
        Assert.False(result.Applied);
        Assert.Equal(10, result.Position!.CharacterOffset);
        Assert.Equal("stale_device_command", result.Reason);
    }

    [Fact]
    public async Task NewerDeviceRevisionCanMoveBackwardsInBook()
    {
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        var published = await Published(reader, "Перечитывание назад");
        var timestamp = DateTimeOffset.UtcNow.AddMinutes(-2);
        await E1TestHelper.SyncAsync(reader,
            E1TestHelper.Command(published, clientRevision: 1, updatedAt: timestamp, overallProgress: 90));
        var backwards = E1TestHelper.Command(
            published, clientRevision: 2, updatedAt: timestamp.AddMinutes(1), overallProgress: 5);
        backwards.CharacterOffset = 1;
        var result = Assert.Single((await E1TestHelper.SyncAsync(reader, backwards)).Results);
        Assert.True(result.Applied);
        Assert.Equal(5, result.Position!.OverallProgress);
        Assert.Equal(1, result.Position.CharacterOffset);
    }

    [Fact]
    public async Task CrossDeviceConflictUsesTimestampNotOverallProgress()
    {
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        var published = await Published(reader, "Два устройства");
        var t1 = DateTimeOffset.UtcNow.AddMinutes(-10);
        var t2 = t1.AddMinutes(5);
        await E1TestHelper.SyncAsync(reader,
            E1TestHelper.Command(published, "devA", 1, t2, 20));
        var offline = E1TestHelper.Command(published, "devB", 1, t1, 95);
        var stale = Assert.Single((await E1TestHelper.SyncAsync(reader, offline)).Results);
        Assert.False(stale.Applied);
        Assert.Equal(t2, stale.Position!.UpdatedAt, TimeSpan.FromTicks(10));
        Assert.Equal(20, stale.Position.OverallProgress);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
            var device = await db.Set<ReadingPositionDeviceState>().SingleAsync(item =>
                item.UserId == reader.UserId && item.WorkId == published.Work.Id && item.DeviceId == "devB");
            Assert.Equal(t1, device.UpdatedAt, TimeSpan.FromTicks(10));
            Assert.Equal(95, device.OverallProgress);
        }

        var reread = E1TestHelper.Command(published, "devB", 2, t2.AddMinutes(5), 5);
        var fresh = Assert.Single((await E1TestHelper.SyncAsync(reader, reread)).Results);
        Assert.True(fresh.Applied);
        Assert.Equal(5, fresh.Position!.OverallProgress);
        Assert.Equal("devB", fresh.Position.DeviceId);
    }

    [Fact]
    public async Task InvalidPartOrVersionRejectsOnlyThoseBatchItems()
    {
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        var first = await Published(reader, "Валидная часть пакета");
        var second = await Published(reader, "Чужая часть пакета");
        var valid = E1TestHelper.Command(first, updatedAt: DateTimeOffset.UtcNow.AddMinutes(-2));
        var wrongPart = E1TestHelper.Command(first, clientRevision: 2, updatedAt: DateTimeOffset.UtcNow.AddMinutes(-1));
        wrongPart.WorkPartId = second.Part.Id;
        var wrongVersion = E1TestHelper.Command(first, clientRevision: 3, updatedAt: DateTimeOffset.UtcNow);
        wrongVersion.WorkVersionId = Guid.NewGuid();
        var response = await E1TestHelper.SyncAsync(reader, valid, wrongPart, wrongVersion);
        Assert.Equal(3, response.Results.Count);
        Assert.True(response.Results[0].Applied);
        Assert.All(response.Results.Skip(1), result =>
        {
            Assert.False(result.Applied);
            Assert.Null(result.Position);
            Assert.Equal("invalid_part_or_version", result.Reason);
        });
    }

    [Fact]
    public async Task CompletionRequiresEightyPercentOfDistinctTextBlocks()
    {
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        var published = await Published(reader, "Содержательное завершение", 10);
        await E1TestHelper.SyncAsync(reader, E1TestHelper.Command(published, blockId: "block-10"));
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
            Assert.Null(await db.Set<UserPartProgress>().Where(item => item.UserId == reader.UserId)
                .Select(item => item.CompletedAt).SingleAsync());
            Assert.False(await db.Set<UserWorkCompletion>().AnyAsync(item =>
                item.UserId == reader.UserId && item.WorkId == published.Work.Id));
        }

        var started = DateTimeOffset.UtcNow.AddMinutes(-10);
        var commands = Enumerable.Range(1, 8).Select(index =>
            E1TestHelper.Command(published, clientRevision: index + 1,
                updatedAt: started.AddSeconds(index), blockId: $"block-{index}")).ToArray();
        await E1TestHelper.SyncAsync(reader, commands);
        DateTimeOffset completedAt;
        DateTimeOffset workCompletedAt;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
            var progress = await db.Set<UserPartProgress>().SingleAsync(item => item.UserId == reader.UserId);
            Assert.Equal(9, progress.VisitedTextBlocks);
            Assert.NotNull(progress.CompletedAt);
            completedAt = progress.CompletedAt.Value;
            var completion = await db.Set<UserWorkCompletion>().SingleAsync(item =>
                item.UserId == reader.UserId && item.WorkId == published.Work.Id);
            workCompletedAt = completion.CompletedAt;
            Assert.Equal("Prose", completion.WorkType);
            Assert.Equal(published.Work.AuthorId, completion.AuthorId);
        }

        var reread = E1TestHelper.Command(published, clientRevision: 20,
            updatedAt: started.AddMinutes(20), overallProgress: 2, blockId: "block-1");
        await E1TestHelper.SyncAsync(reader, reread);
        using var verify = factory.Services.CreateScope();
        var verifyDb = verify.ServiceProvider.GetRequiredService<MemorialDbContext>();
        Assert.Equal(completedAt, await verifyDb.Set<UserPartProgress>().Where(item => item.UserId == reader.UserId)
            .Select(item => item.CompletedAt).SingleAsync());
        Assert.Equal(workCompletedAt, await verifyDb.Set<UserWorkCompletion>().Where(item =>
            item.UserId == reader.UserId && item.WorkId == published.Work.Id)
            .Select(item => item.CompletedAt).SingleAsync());
    }

    [Fact]
    public async Task PositionKeepsHistoricalVersionAfterNewEditionIsPublished()
    {
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        var published = await Published(reader, "Историческая версия");
        await E1TestHelper.SyncAsync(reader, E1TestHelper.Command(published));
        var secondVersion = await D1TestHelper.SaveDraftAsync(
            reader, published.Part.Id, D1TestHelper.TextBlock("Новая редакция", "new-block"));
        await D1TestHelper.PublishAsync(reader, moderator, published.Work.Id);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
            Assert.Equal(published.Version.Id, await db.Set<UserReadingPosition>()
                .Where(item => item.UserId == reader.UserId && item.WorkId == published.Work.Id)
                .Select(item => item.WorkVersionId).SingleAsync());
        }

        using var contentResponse = await reader.Client.GetAsync(
            $"/api/v1/reader/works/{published.Work.Id}/parts/{published.Part.Id}/content");
        var content = await contentResponse.Content.ReadFromJsonAsync<ReaderPartContentDto>(TestJson.Options);
        Assert.Equal(secondVersion.Id, content!.WorkVersionId);
    }

    [Fact]
    public async Task MissingBlockCanBeSavedButNeverCountedAsVisit()
    {
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        var published = await Published(reader, "Удалённый блок");
        var command = E1TestHelper.Command(published, blockId: "block-from-old-edition");
        var result = Assert.Single((await E1TestHelper.SyncAsync(reader, command)).Results);
        Assert.True(result.Applied);
        Assert.Equal("block-from-old-edition", result.Position!.BlockId);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
        Assert.False(await db.Set<UserBlockVisit>().AnyAsync(item => item.UserId == reader.UserId));
        Assert.Null(await db.Set<UserPartProgress>().Where(item => item.UserId == reader.UserId)
            .Select(item => item.CompletedAt).SingleAsync());
    }

    [Fact]
    public async Task PositionsSinceAndProgressExposeServerState()
    {
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        var published = await Published(reader, "Прогресс библиотеки");
        await E1TestHelper.SyncAsync(reader, E1TestHelper.Command(published, overallProgress: 42));
        using var all = await reader.Client.GetAsync("/api/v1/reading/positions");
        var positions = await all.Content.ReadFromJsonAsync<PositionDto[]>(TestJson.Options);
        Assert.Contains(positions!, item => item.WorkId == published.Work.Id && item.OverallProgress == 42);
        using var none = await reader.Client.GetAsync(
            $"/api/v1/reading/positions?since={Uri.EscapeDataString(DateTimeOffset.UtcNow.AddDays(1).ToString("O"))}");
        Assert.Empty((await none.Content.ReadFromJsonAsync<PositionDto[]>(TestJson.Options))!);
        using var progressResponse = await reader.Client.GetAsync("/api/v1/reading/progress");
        var progress = await progressResponse.Content.ReadFromJsonAsync<ReadingProgressDto[]>(TestJson.Options);
        var item = Assert.Single(progress!, item => item.WorkId == published.Work.Id);
        Assert.Equal(1, item.CompletedPartsCount);
        Assert.Equal(1, item.TotalPartsCount);
        Assert.NotNull(item.CompletedAt);
    }

    [Fact]
    public async Task ServerNormalizesLocatorLengthsAndNumericRanges()
    {
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        var published = await Published(reader, "Нормализация");
        var command = E1TestHelper.Command(published, deviceId: "  device-normalized  ");
        command.CharacterOffset = -10;
        command.TextPrefix = new string('p', 200);
        command.TextSuffix = new string('s', 200);
        command.ReaderSettingsHash = new string('h', 100);
        command.BlockScrollRatio = 4;
        command.OverallProgress = 150;
        command.ViewportWidth = -1;
        command.ViewportHeight = -2;
        var result = Assert.Single((await E1TestHelper.SyncAsync(reader, command)).Results);
        Assert.True(result.Applied);
        Assert.Equal(0, result.Position!.CharacterOffset);
        Assert.Equal(120, result.Position.TextPrefix.Length);
        Assert.Equal(120, result.Position.TextSuffix.Length);
        Assert.Equal(64, result.Position.ReaderSettingsHash.Length);
        Assert.Equal(1, result.Position.BlockScrollRatio);
        Assert.Equal(100, result.Position.OverallProgress);
        Assert.Equal("device-normalized", result.Position.DeviceId);
        Assert.Equal(0, result.Position.ViewportWidth);
        Assert.Equal(0, result.Position.ViewportHeight);
    }

    [Fact]
    public async Task RepeatingBatchOfOneHundredDoesNotChangeVisitsOrCompletionDate()
    {
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        var published = await Published(reader, "Сто команд", 10);
        var started = DateTimeOffset.UtcNow.AddMinutes(-30);
        var commands = Enumerable.Range(0, 100).Select(index => E1TestHelper.Command(
            published, clientRevision: index + 1, updatedAt: started.AddSeconds(index),
            blockId: $"block-{index % 10 + 1}")).ToArray();
        var first = await E1TestHelper.SyncAsync(reader, commands);
        Assert.Equal(100, first.Results.Count);
        DateTimeOffset completedAt;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
            Assert.Equal(100, await db.Set<PositionSyncCommand>().CountAsync(item => item.UserId == reader.UserId));
            Assert.Equal(10, await db.Set<UserBlockVisit>().CountAsync(item => item.UserId == reader.UserId));
            completedAt = (await db.Set<UserPartProgress>().SingleAsync(item => item.UserId == reader.UserId))
                .CompletedAt!.Value;
        }

        var repeated = await E1TestHelper.SyncAsync(reader, commands);
        Assert.All(repeated.Results, result => Assert.False(result.Applied));
        using var verify = factory.Services.CreateScope();
        var verifyDb = verify.ServiceProvider.GetRequiredService<MemorialDbContext>();
        Assert.Equal(10, await verifyDb.Set<UserBlockVisit>().CountAsync(item => item.UserId == reader.UserId));
        Assert.Equal(completedAt, (await verifyDb.Set<UserPartProgress>().SingleAsync(item =>
            item.UserId == reader.UserId)).CompletedAt);
    }

    private async Task<E1Work> Published(TestAccount author, string title, int blocks = 1)
    {
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        return await E1TestHelper.CreatePublishedWorkAsync(factory, author, moderator, title, blockCount: blocks);
    }
}
