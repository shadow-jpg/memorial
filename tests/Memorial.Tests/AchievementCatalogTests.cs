using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Catalog.Domain;
using Memorial.Api.Modules.Gamification.Domain;
using Memorial.Api.Modules.Gamification.Infrastructure;
using Memorial.Api.Modules.Recommendations.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Memorial.Tests;

public sealed class AchievementCatalogTests(MemorialApiFactory factory) : IClassFixture<MemorialApiFactory>
{
    private static readonly string[] ExpectedNames =
    [
        "Первый тихий час", "Продолжение вечера", "Пять огней", "Свет над страницей",
        "Сутки с книгой", "Летопись страниц", "Хранитель тихих часов", "Картограф миров",
        "Дом за пределами часов", "Тысяча часов среди миров", "Собиратель лет", "Вневременная библиотека",
        "Первый переплёт", "Две открытые двери", "Собственная полка", "Дом открытых историй",
        "Круг прочитанного", "Созвездие книг", "Сто прожитых миров", "Большая библиотека",
        "Пятьсот открытых миров", "Тысяча прожитых книг",
        "Жест поддержки", "Личное собрание", "Друг независимых голосов", "Меценат слова", "Основатель библиотеки",
        "Точка ритма", "Собиратель строф", "Слышать строку", "Поэтическая карта",
        "Новая тропа", "Дальняя полка", "Читатель голосов", "Не только новое",
        "Пять страниц жизни", "Читатель архива", "Собрание памяти"
    ];

    [Fact]
    public async Task SeederCreatesExact38DefinitionsAndThresholds()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
        var definitions = await db.Set<AchievementDefinition>().AsNoTracking().ToListAsync();
        Assert.Equal(38, definitions.Count);
        Assert.Equal(38, definitions.Select(item => item.Code).Distinct(StringComparer.Ordinal).Count());
        Assert.All(definitions, item => Assert.Equal(1, item.Version));
        var actualNames = definitions.Select(item => item.Name).ToHashSet(StringComparer.Ordinal);
        Assert.True(actualNames.SetEquals(ExpectedNames));
        Assert.All(definitions, item =>
        {
            Assert.DoesNotContain("смерть", item.Name, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("рейтинг", item.Name, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("стрик", item.Name, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("день подряд", item.Name, StringComparison.OrdinalIgnoreCase);
        });
        Assert.Equal([1, 2, 5, 10, 25, 50, 100, 250, 500, 1000, 2500, 5000],
            definitions.Where(item => item.Category == "activeHours").OrderBy(item => item.SortOrder)
                .Select(item => item.Milestone).ToArray());
        Assert.Equal([1, 2, 5, 10, 25, 50, 100, 250, 500, 1000],
            definitions.Where(item => item.Category == "completedBooks").OrderBy(item => item.SortOrder)
                .Select(item => item.Milestone).ToArray());
        Assert.Equal(5, definitions.Count(item => item.Category == "supportAuthors"));
        Assert.Equal(4, definitions.Count(item => item.Category == "poetry"));
        Assert.Equal(4, definitions.Count(item => item.Category == "exploration"));
        Assert.Equal(3, definitions.Count(item => item.Category == "memorial"));
    }

    [Fact]
    public async Task SeederIsIdempotentAndPreservesDefinitionIds()
    {
        Guid[] before;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
            before = await db.Set<AchievementDefinition>().AsNoTracking().OrderBy(item => item.Code)
                .Select(item => item.Id).ToArrayAsync();
        }

        await GamificationAndRecommendationsSeeder.SeedAsync(factory.Services);
        await GamificationAndRecommendationsSeeder.SeedAsync(factory.Services);
        using var verificationScope = factory.Services.CreateScope();
        var verificationDb = verificationScope.ServiceProvider.GetRequiredService<MemorialDbContext>();
        var after = await verificationDb.Set<AchievementDefinition>().AsNoTracking().OrderBy(item => item.Code)
            .Select(item => item.Id).ToArrayAsync();
        Assert.Equal(before, after);
        Assert.Equal(38, after.Length);
        Assert.Equal(4, await verificationDb.Set<EditorialPick>().CountAsync(item => item.ShelfKey == "home"));
        Assert.Equal(3, await verificationDb.Set<EditorialPick>().CountAsync(item => item.ShelfKey == "memorial-collection"));
    }

    [Fact]
    public async Task MemorialCollectionSeedTargetsThreeVisibleMetadataCards()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
        var picks = await db.Set<EditorialPick>().AsNoTracking().Include(item => item.Work)
            .Where(item => item.ShelfKey == "memorial-collection")
            .OrderBy(item => item.Priority).ToListAsync();
        Assert.Equal(3, picks.Count);
        Assert.All(picks, item =>
        {
            Assert.True(item.Work.IsMemorial);
            Assert.Equal(AccessModel.MetadataOnly, item.Work.AccessModel);
            Assert.Null(item.Work.DeletedAt);
        });
    }
}
