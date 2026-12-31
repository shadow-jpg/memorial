using System.Net;
using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Catalog.Domain;
using Memorial.Api.Modules.Gamification.Application;
using Memorial.Api.Modules.Gamification.Domain;
using Memorial.Api.Modules.Reading.Application;
using Memorial.Api.Modules.Reading.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Memorial.Tests;

public sealed class AchievementRulesAndAntiCheatTests(MemorialApiFactory factory) : IClassFixture<MemorialApiFactory>
{
    [Fact]
    public async Task NewUserGets38UnearnedRulesAndGuestCannotReadOrChangePrivateData()
    {
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        var me = await G1TestHelper.MeAsync(reader);
        Assert.Equal(38, me.Achievements.Count);
        Assert.True(me.Settings.AchievementsEnabled);
        Assert.False(me.Settings.ShowPublic);
        Assert.Equal(0, me.Totals.ActiveHours);
        Assert.Equal(0, me.Totals.CompletedWorks);
        Assert.Empty(me.ReadingMap);
        var firstHour = Assert.Single(me.Achievements, item => item.Name == "Первый тихий час");
        Assert.False(firstHour.Earned);
        Assert.Equal(0, firstHour.Progress);
        using var guest = ApiClient.Create(factory);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await guest.GetAsync("/api/v1/gamification/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await guest.PutAsJsonAsync("/api/v1/gamification/settings", new { showPublic = true })).StatusCode);
    }

    [Fact]
    public async Task OneHourSurvivesOfflineRetriesAndRepeatedEngineEvaluationWithoutDuplicates()
    {
        using var owner = await D1TestHelper.CreateUserAsync(factory);
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        var work = await G1TestHelper.CreatePublishedWorkAsync(factory, owner);
        var now = DateTimeOffset.UtcNow;
        var intervals = new[] { Interval(work, now.AddSeconds(-3700)), Interval(work, now.AddSeconds(-1800)) };
        var first = await E1TestHelper.ActivityAsync(reader, intervals);
        Assert.Equal(3600, first.TotalActiveSeconds);
        Assert.Equal(2, (await E1TestHelper.ActivityAsync(reader, intervals)).DuplicateCount);
        Assert.Equal(2, (await E1TestHelper.ActivityAsync(reader, intervals)).DuplicateCount);
        var earned = await G1TestHelper.AchievementAsync(reader, "Первый тихий час");
        Assert.True(earned.Earned);
        Assert.NotNull(earned.EarnedAt);
        var secondHour = await G1TestHelper.AchievementAsync(reader, "Продолжение вечера");
        Assert.False(secondHour.Earned);
        Assert.Equal(1, secondHour.Progress);
        for (var index = 0; index < 3; index++) await G1TestHelper.MeAsync(reader);
        using (var scope = factory.Services.CreateScope())
        {
            var engine = scope.ServiceProvider.GetRequiredService<IAchievementEngine>();
            for (var index = 0; index < 5; index++) await engine.EvaluateUserAsync(reader.UserId);
            var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
            Assert.Equal(1, await db.Set<UserAchievement>().CountAsync(item =>
                item.UserId == reader.UserId && item.AchievementDefinition.Code == "hours-1"));
            var preserved = await G1TestHelper.AchievementAsync(reader, "Первый тихий час");
            Assert.Equal(earned.EarnedAt, preserved.EarnedAt);
        }
    }

    [Fact]
    public async Task MassiveTimeBatchCannotEarnFiveThousandHours()
    {
        using var owner = await D1TestHelper.CreateUserAsync(factory);
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        var work = await G1TestHelper.CreatePublishedWorkAsync(factory, owner);
        var intervals = Enumerable.Range(0, 100).Select(_ => Interval(work, DateTimeOffset.UtcNow.AddMinutes(-40))).ToArray();
        var result = await E1TestHelper.ActivityAsync(reader, intervals);
        Assert.Equal(32, result.AcceptedCount);
        Assert.Equal(57600, result.TotalActiveSeconds);
        Assert.False((await G1TestHelper.AchievementAsync(reader, "Вневременная библиотека")).Earned);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
        Assert.True(await db.Set<UserReadingTotal>().Where(item => item.UserId == reader.UserId)
            .Select(item => item.TotalActiveSeconds).SingleAsync() <= 57600);
    }

    [Fact]
    public async Task LastPageDoesNotCompleteButEightOfTenBlocksDoes()
    {
        using var owner = await D1TestHelper.CreateUserAsync(factory);
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        var work = await G1TestHelper.CreatePublishedWorkAsync(factory, owner, blockCount: 10);
        await G1TestHelper.VisitBlocksAsync(reader, work with
        {
            BlockIds = [work.BlockIds[^1]]
        }, 1);
        Assert.Equal(0, (await G1TestHelper.MeAsync(reader)).Totals.CompletedWorks);
        Assert.False((await G1TestHelper.AchievementAsync(reader, "Первый переплёт")).Earned);
        await G1TestHelper.VisitBlocksAsync(reader, work, 8, revisionStart: 2,
            startedAt: DateTimeOffset.UtcNow.AddHours(-1));
        Assert.Equal(1, (await G1TestHelper.MeAsync(reader)).Totals.CompletedWorks);
        Assert.True((await G1TestHelper.AchievementAsync(reader, "Первый переплёт")).Earned);
    }

    [Fact]
    public async Task ManualFinishedShelfDoesNotCreateCompletionAchievement()
    {
        using var owner = await D1TestHelper.CreateUserAsync(factory);
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        var work = await G1TestHelper.CreatePublishedWorkAsync(factory, owner);
        using var response = await reader.Client.PutAsJsonAsync($"/api/v1/library/items/{work.WorkId}",
            new { shelf = "finished" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var me = await G1TestHelper.MeAsync(reader);
        Assert.Equal(0, me.Totals.CompletedWorks);
        Assert.False(Assert.Single(me.Achievements, item => item.Name == "Первый переплёт").Earned);
        Assert.False(Assert.Single(me.Achievements, item => item.Name == "Две открытые двери").Earned);
    }

    [Fact]
    public async Task ThreeCompletedTypesUnlockGenreRuleAndReadingMap()
    {
        using var owner = await D1TestHelper.CreateUserAsync(factory);
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        foreach (var type in new[] { WorkType.Poem, WorkType.Poem })
        {
            var work = await G1TestHelper.CreatePublishedWorkAsync(factory, owner, type);
            await G1TestHelper.CompleteAsync(reader, work);
        }

        Assert.False((await G1TestHelper.AchievementAsync(reader, "Новая тропа")).Earned);
        var prose = await G1TestHelper.CreatePublishedWorkAsync(factory, owner, WorkType.Prose);
        await G1TestHelper.CompleteAsync(reader, prose);
        Assert.False((await G1TestHelper.AchievementAsync(reader, "Новая тропа")).Earned);
        var book = await G1TestHelper.CreatePublishedWorkAsync(factory, owner, WorkType.Book);
        await G1TestHelper.CompleteAsync(reader, book);
        Assert.True((await G1TestHelper.AchievementAsync(reader, "Новая тропа")).Earned);
        var me = await G1TestHelper.MeAsync(reader);
        Assert.Equal(3, Assert.Single(me.Achievements, item => item.Name == "Новая тропа").Progress);
        Assert.Equal(2, Assert.Single(me.ReadingMap, item => item.Label == "Стихотворения").Count);
        Assert.Equal(1, Assert.Single(me.ReadingMap, item => item.Label == "Проза").Count);
        Assert.Equal(1, Assert.Single(me.ReadingMap, item => item.Label == "Книги").Count);
    }

    [Fact]
    public async Task OutsideUsualGenreUsesInitialHistoryAndPreservesEarnedAt()
    {
        using var owner = await D1TestHelper.CreateUserAsync(factory);
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        foreach (var type in new[] { WorkType.Book, WorkType.Book, WorkType.Poem })
        {
            var work = await G1TestHelper.CreatePublishedWorkAsync(factory, owner, type);
            await G1TestHelper.CompleteAsync(reader, work);
        }

        var earned = await G1TestHelper.AchievementAsync(reader, "Дальняя полка");
        Assert.True(earned.Earned);
        var later = await G1TestHelper.CreatePublishedWorkAsync(factory, owner, WorkType.Prose);
        await G1TestHelper.CompleteAsync(reader, later);
        Assert.Equal(earned.EarnedAt, (await G1TestHelper.AchievementAsync(reader, "Дальняя полка")).EarnedAt);
    }

    [Fact]
    public async Task ThreeBooksOfSameTypeDoNotUnlockOutsideUsualGenre()
    {
        using var owner = await D1TestHelper.CreateUserAsync(factory);
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        for (var index = 0; index < 3; index++)
        {
            var work = await G1TestHelper.CreatePublishedWorkAsync(factory, owner);
            await G1TestHelper.CompleteAsync(reader, work);
        }

        Assert.False((await G1TestHelper.AchievementAsync(reader, "Дальняя полка")).Earned);
    }

    [Fact]
    public async Task RealBlockVisitsToFiveAuthorsUnlockReaderOfVoicesWithoutCompletion()
    {
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        for (var index = 0; index < 5; index++)
        {
            using var owner = await D1TestHelper.CreateUserAsync(factory);
            var work = await G1TestHelper.CreatePublishedWorkAsync(factory, owner);
            await G1TestHelper.VisitBlocksAsync(reader, work, 1);
        }

        var me = await G1TestHelper.MeAsync(reader);
        Assert.Equal(5, me.Totals.ReadAuthors);
        Assert.Equal(0, me.Totals.CompletedWorks);
        Assert.True(Assert.Single(me.Achievements, item => item.Name == "Читатель голосов").Earned);
    }

    [Fact]
    public async Task ManyBlocksFromOnlyTwoAuthorsDoNotUnlockReaderOfVoices()
    {
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        for (var index = 0; index < 2; index++)
        {
            using var owner = await D1TestHelper.CreateUserAsync(factory);
            var work = await G1TestHelper.CreatePublishedWorkAsync(factory, owner);
            await G1TestHelper.VisitBlocksAsync(reader, work, 5);
        }

        var me = await G1TestHelper.MeAsync(reader);
        Assert.Equal(2, me.Totals.ReadAuthors);
        Assert.False(Assert.Single(me.Achievements, item => item.Name == "Читатель голосов").Earned);
    }

    [Fact]
    public async Task ThreeOlderPublicationsUnlockOlderBooksRule()
    {
        using var owner = await D1TestHelper.CreateUserAsync(factory);
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        for (var index = 0; index < 3; index++)
        {
            var work = await G1TestHelper.CreatePublishedWorkAsync(factory, owner,
                publicationYear: DateTimeOffset.UtcNow.Year - 5);
            await G1TestHelper.CompleteAsync(reader, work);
        }

        Assert.True((await G1TestHelper.AchievementAsync(reader, "Не только новое")).Earned);
    }

    [Fact]
    public async Task CurrentYearPublicationsDoNotUnlockOlderBooksRule()
    {
        using var owner = await D1TestHelper.CreateUserAsync(factory);
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        for (var index = 0; index < 3; index++)
        {
            var work = await G1TestHelper.CreatePublishedWorkAsync(factory, owner,
                publicationYear: DateTimeOffset.UtcNow.Year);
            await G1TestHelper.CompleteAsync(reader, work);
        }

        Assert.False((await G1TestHelper.AchievementAsync(reader, "Не только новое")).Earned);
    }

    [Fact]
    public async Task CompositePoetryRuleNeedsBothFivePoemsAndLongPoem()
    {
        using var owner = await D1TestHelper.CreateUserAsync(factory);
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        for (var index = 0; index < 5; index++)
        {
            var poem = await G1TestHelper.CreatePublishedWorkAsync(factory, owner, WorkType.Poem);
            await G1TestHelper.CompleteAsync(reader, poem);
        }

        var before = await G1TestHelper.AchievementAsync(reader, "Слышать строку");
        Assert.False(before.Earned);
        Assert.Equal(5, before.Progress);
        Assert.Equal(6, before.Milestone);
        var longPoem = await G1TestHelper.CreatePublishedWorkAsync(factory, owner, WorkType.LongPoem);
        await G1TestHelper.CompleteAsync(reader, longPoem);
        var after = await G1TestHelper.AchievementAsync(reader, "Слышать строку");
        Assert.True(after.Earned);
        Assert.Equal(6, after.Progress);
    }

    [Fact]
    public async Task TenDifferentPoemsUnlockRhythmButRepeatingOneDoesNotInflateProgress()
    {
        using var owner = await D1TestHelper.CreateUserAsync(factory);
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        G1Work? first = null;
        for (var index = 0; index < 10; index++)
        {
            var poem = await G1TestHelper.CreatePublishedWorkAsync(factory, owner, WorkType.Poem);
            first ??= poem;
            await G1TestHelper.CompleteAsync(reader, poem);
        }

        Assert.True((await G1TestHelper.AchievementAsync(reader, "Точка ритма")).Earned);
        await G1TestHelper.VisitBlocksAsync(reader, first!, 5, revisionStart: 5,
            startedAt: DateTimeOffset.UtcNow.AddMinutes(-30));
        Assert.Equal(10, (await G1TestHelper.AchievementAsync(reader, "Точка ритма")).Progress);
        using var other = await D1TestHelper.CreateUserAsync(factory);
        await G1TestHelper.CompleteAsync(other, first!);
        await G1TestHelper.VisitBlocksAsync(other, first!, 5, revisionStart: 5,
            startedAt: DateTimeOffset.UtcNow.AddMinutes(-20));
        var single = await G1TestHelper.AchievementAsync(other, "Точка ритма");
        Assert.Equal(1, single.Progress);
        Assert.False(single.Earned);
    }

    [Fact]
    public async Task PoetryTagIsRequiredForCollectionAchievement()
    {
        using var owner = await D1TestHelper.CreateUserAsync(factory);
        using var taggedReader = await D1TestHelper.CreateUserAsync(factory);
        using var untaggedReader = await D1TestHelper.CreateUserAsync(factory);
        for (var index = 0; index < 3; index++)
        {
            var tagged = await G1TestHelper.CreatePublishedWorkAsync(factory, owner,
                WorkType.Collection, tags: ["поэзия"]);
            await G1TestHelper.CompleteAsync(taggedReader, tagged);
            var untagged = await G1TestHelper.CreatePublishedWorkAsync(factory, owner,
                WorkType.Collection, tags: ["проза"]);
            await G1TestHelper.CompleteAsync(untaggedReader, untagged);
        }

        Assert.True((await G1TestHelper.AchievementAsync(taggedReader, "Собиратель строф")).Earned);
        Assert.False((await G1TestHelper.AchievementAsync(untaggedReader, "Собиратель строф")).Earned);
    }

    private static ActiveReadingIntervalInputDto Interval(G1Work work, DateTimeOffset startedAt) => new()
    {
        IntervalId = Guid.NewGuid(),
        WorkId = work.WorkId,
        WorkPartId = work.PartId,
        StartedAt = startedAt,
        EndedAt = startedAt.AddSeconds(1800),
        ActiveSeconds = 1800,
        WasVisible = true,
        HadInteraction = true
    };
}
