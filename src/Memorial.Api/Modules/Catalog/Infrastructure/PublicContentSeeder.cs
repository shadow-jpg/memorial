using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Archive.Domain;
using Memorial.Api.Modules.Catalog.Application;
using Memorial.Api.Modules.Catalog.Domain;
using Microsoft.EntityFrameworkCore;

namespace Memorial.Api.Modules.Catalog.Infrastructure;

public static class PublicContentSeeder
{
    public const string PaidTextMarker = "ПЛАТНЫЙ МАРКЕР 7F3A: за закрытой страницей слышен прибой.";
    public const string DraftTextMarker = "ЧЕРНОВОЙ МАРКЕР 91B7: эта строка не предназначена для публикации.";
    public const string DeletedTextMarker = "УДАЛЁННЫЙ МАРКЕР 52D0: восстановление возможно только редактором.";

    private const string SourceUrl = "https://stihi1941-1945.ru/item/svistunov-valerij";
    private const string SourceTitle = "Свистунов Валерий Егорович — stihi1941-1945.ru";

    public static async Task SeedAsync(
        IServiceProvider serviceProvider,
        CancellationToken cancellationToken = default)
    {
        using var scope = serviceProvider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
        await SeedAsync(db, cancellationToken);
    }

    public static async Task SeedAsync(
        MemorialDbContext db,
        CancellationToken cancellationToken = default)
    {
        var utcNow = DateTimeOffset.UtcNow;
        var memorialAuthor = await EnsureAuthorAsync(
            db,
            new Author
            {
                Id = Guid.NewGuid(),
                Slug = PublicCatalogService.MemorialAuthorSlug,
                DisplayName = "Валерий Егорович Свистунов",
                Biography = string.Join("\n\n", [
                    "Валерий Егорович Свистунов родился 17 января 1947 года в Донецке и воспитывался в детдоме.",
                    "В школе-интернате он освоил профессии арматурщика и оператора полуавтоматов контактной сварки арматуры.",
                    "Летом 1966 года переехал в Волжский. Работал на домостроительном и химическом комбинатах, затем электрослесарем КИПиА. Работал редактором радио, корреспондентом и заведующим отделом многотиражной газеты «Знамя труда», сотрудничал с «Вечерним Волгоградом» и «Маяком».",
                    "В 1971 году поступил в Московский инженерно-строительный институт. Позднее работал в районных газетах «Красное знамя» и «Гжатский вестник», на областном радио в Смоленске; переехал в Гагарин Смоленской области.",
                    "Как поэт публикуется с 1967 года: в «Волжской правде», областных газетах, сборниках и альманахах, включая «Поэзию» и «Истоки»."
                ]),
                IsMemorialPoet = true,
                CreatedAt = utcNow,
                UpdatedAt = utcNow
            },
            cancellationToken);
        var marta = await EnsureAuthorAsync(
            db,
            DemoAuthor("marta-vereskova-demo", "Марта Верескова (демо)", utcNow),
            cancellationToken);
        var ilya = await EnsureAuthorAsync(
            db,
            DemoAuthor("ilya-rechnoy-demo", "Илья Речной (демо)", utcNow),
            cancellationToken);

        await SeedBibliographyAsync(db, memorialAuthor.Id, utcNow, cancellationToken);
        await SeedChronologyAsync(db, utcNow, cancellationToken);
        await SeedPlatformWorksAsync(db, marta.Id, ilya.Id, utcNow, cancellationToken);
    }

    private static async Task<Author> EnsureAuthorAsync(
        MemorialDbContext db,
        Author author,
        CancellationToken cancellationToken)
    {
        var existing = await db.Set<Author>()
            .SingleOrDefaultAsync(item => item.Slug == author.Slug, cancellationToken);
        if (existing is not null)
        {
            return existing;
        }

        db.Add(author);
        await db.SaveChangesAsync(cancellationToken);
        return author;
    }

    private static Author DemoAuthor(string slug, string displayName, DateTimeOffset utcNow)
    {
        return new Author
        {
            Id = Guid.NewGuid(),
            Slug = slug,
            DisplayName = displayName,
            Biography = "Демонстрационный автор для проверки платформы. Вымышленное лицо; опубликованные здесь тексты созданы специально как оригинальные демонстрационные материалы.",
            IsMemorialPoet = false,
            CreatedAt = utcNow,
            UpdatedAt = utcNow
        };
    }

    private static async Task SeedBibliographyAsync(
        MemorialDbContext db,
        Guid authorId,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken)
    {
        var records = new[]
        {
            new BibliographyRecord("Характер", "svistunov-kharakter-1979", 1979, null),
            new BibliographyRecord("Уходя, оглянись", "svistunov-uhodya-oglynis-1990", 1990, null),
            new BibliographyRecord("Ваганты", "svistunov-vaganty-1990", 1990, null),
            new BibliographyRecord("Моя холодная звезда", "svistunov-moya-holodnaya-zvezda", null, null),
            new BibliographyRecord("Чёрное зеркало", "svistunov-chernoe-zerkalo", null, null),
            new BibliographyRecord("На семи ветрах", "svistunov-na-semi-vetrah", null, null),
            new BibliographyRecord("Последнее вино", "svistunov-poslednee-vino", null, null),
            new BibliographyRecord("Монолог", "svistunov-monolog", null, null),
            new BibliographyRecord("Избранная лирика", "svistunov-izbrannaya-lirika", null, "Сборник избранной лирики (библиографическая запись)."),
            new BibliographyRecord("Россыпь", "svistunov-rossyp", null, "Многотомное издание; год публикации по имеющемуся источнику не уточнён."),
            new BibliographyRecord("Поэтические венки", "svistunov-poeticheskie-venki", null, null)
        };

        foreach (var record in records)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (await db.Set<Work>().AnyAsync(work => work.Slug == record.Slug, cancellationToken))
            {
                continue;
            }

            var annotation = record.Description ??
                             $"Книга «{record.Title}» из библиографии Валерия Егоровича Свистунова по указанному источнику.";
            db.Add(new Work
            {
                Id = Guid.NewGuid(),
                AuthorId = authorId,
                Title = record.Title,
                Slug = record.Slug,
                Type = WorkType.Book,
                Annotation = string.Concat(
                    annotation,
                    " Полный текст публикуется после подтверждения прав; сейчас доступны только библиографические метаданные."),
                PublicationYear = record.Year,
                IsCompleted = true,
                AccessModel = AccessModel.MetadataOnly,
                AnonymousAccessAllowed = false,
                IsMemorial = true,
                HasPublicText = false,
                RightsStatus = RightsStatus.Pending,
                Status = WorkStatus.Published,
                ModerationStatus = ModerationStatus.Approved,
                IndexingPolicyAllows = true,
                PublishedAt = utcNow.AddDays(-30),
                Tags = ["библиография"],
                SourceUrl = SourceUrl,
                CreatedAt = utcNow,
                UpdatedAt = utcNow
            });
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private static async Task SeedChronologyAsync(
        MemorialDbContext db,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken)
    {
        var events = new[]
        {
            new ChronologyEvent
            {
                DateLabel = "17 января 1947",
                SortYear = 1947,
                SortOrder = 10,
                Title = "Рождение в Донецке",
                Description = "Валерий Егорович Свистунов родился в Донецке; воспитывался в детдоме."
            },
            new ChronologyEvent
            {
                DateLabel = "Годы учёбы",
                SortYear = null,
                SortOrder = 20,
                Title = "Школа-интернат и рабочие профессии",
                Description = "В школе-интернате освоил профессии арматурщика и оператора полуавтоматов контактной сварки арматуры."
            },
            new ChronologyEvent
            {
                DateLabel = "Лето 1966",
                SortYear = 1966,
                SortOrder = 30,
                Title = "Переезд в Волжский",
                Description = "Переехал в Волжский; работал на домостроительном и химическом комбинатах, затем электрослесарем КИПиА."
            },
            new ChronologyEvent
            {
                DateLabel = "1967",
                SortYear = 1967,
                SortOrder = 40,
                Title = "Начало поэтических публикаций",
                Description = "Начал публиковаться как поэт: «Волжская правда», областные газеты, сборники и альманахи, включая «Поэзию» и «Истоки»."
            },
            new ChronologyEvent
            {
                DateLabel = "1971",
                SortYear = 1971,
                SortOrder = 50,
                Title = "Поступление в Московский инженерно-строительный институт",
                Description = "Поступил в Московский инженерно-строительный институт."
            },
            new ChronologyEvent
            {
                DateLabel = "Годы работы в Волжском",
                SortYear = null,
                SortOrder = 60,
                Title = "Радио и газеты",
                Description = "Работал редактором радио, корреспондентом и заведующим отделом многотиражной газеты «Знамя труда»; сотрудничал с «Вечерним Волгоградом» и «Маяком»."
            },
            new ChronologyEvent
            {
                DateLabel = "Смоленская область",
                SortYear = null,
                SortOrder = 70,
                Title = "Районные газеты, областное радио и Гагарин",
                Description = "Работал в газетах «Красное знамя» и «Гжатский вестник», на областном радио в Смоленске; переехал в Гагарин Смоленской области."
            }
        };

        foreach (var item in events)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var exists = await db.Set<ChronologyEvent>().AnyAsync(
                existing => existing.DateLabel == item.DateLabel && existing.Title == item.Title,
                cancellationToken);
            if (exists)
            {
                continue;
            }

            item.Id = Guid.NewGuid();
            item.SourceUrl = SourceUrl;
            item.SourceTitle = SourceTitle;
            item.VerificationStatus = VerificationStatus.VerifiedBySource;
            item.UpdatedAt = utcNow;
            db.Add(item);
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private static async Task SeedPlatformWorksAsync(
        MemorialDbContext db,
        Guid martaId,
        Guid ilyaId,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken)
    {
        var garden = await EnsurePlatformWorkAsync(
            db,
            PlatformWork(
                martaId,
                "Сад после дождя",
                "demo-sad-posle-dozhdya",
                WorkType.Poem,
                "Стихотворение о тихом саде, где после дождя возвращаются знакомые запахи и разговоры.",
                2023,
                true,
                ["природа", "память"],
                utcNow.AddDays(-24)),
            cancellationToken);
        await EnsurePartAsync(
            db,
            garden,
            "sad-posle-dozhdya",
            "Сад после дождя",
            1,
            [
                TextBlock("Под дождём ожил смородинный лист,\nи тёплый пар поднялся от дорожек.\nМы говорили — тихо, без хитростей,\nи капли отвечали из ложбинок.\n\nНа старой скамье высыхал носок,\nзабытый кем-то рядом с лейкой синей.\nТы улыбнулась: «Время не берёг\nмы здесь — оно нас прятало в тени»."),
                TextBlock("Я вспомнил этот сад среди ноября,\nкогда метель закрашивала улицы:\nзелёный лист, два стула у крыльца\nи дождь, который снова может сниться.")
            ],
            utcNow,
            cancellationToken);

        var embankment = await EnsurePlatformWorkAsync(
            db,
            PlatformWork(
                ilyaId,
                "Фонари на набережной",
                "demo-fonari-na-naberezhnoy",
                WorkType.Prose,
                "Небольшая проза в двух частях о возвращении в город и свете вечерних фонарей.",
                2024,
                true,
                ["город", "память"],
                utcNow.AddDays(-20)),
            cancellationToken);
        await EnsurePartAsync(
            db,
            embankment,
            "pribytie",
            "Прибытие",
            1,
            [
                HeadingBlock("Прибытие", 2),
                TextBlock("Автобус остановился у реки раньше, чем объявили конечную. Пассажиры вышли, и среди них — Лев с одной сумкой, в которой лежали рубашка, кружка и адрес дома, где он не был восемнадцать лет."),
                TextBlock("Набережную расширили, но липы оставили. Их кроны смыкались над дорожкой так же неровно, как прежде. Лев шёл медленно, узнавая не здания, а промежутки между ними: просвет к воде, тёмную арку, крутой спуск к пристани."),
                TextBlock("Когда зажглись фонари, свет лёг на воду отдельными дорожками. Он достал из кармана старый ключ, хотя дверь дома давно заменили, и впервые за вечер позволил себе остановиться.")
            ],
            utcNow,
            cancellationToken);
        await EnsurePartAsync(
            db,
            embankment,
            "obratnyy-put",
            "Обратный путь",
            2,
            [
                HeadingBlock("Обратный путь", 2),
                TextBlock("Утром город оказался не свидетелем, а собеседником. Дворник у подъезда спросил, куда идти, и сам показал короткую дорогу через рынок. В стакане чая на пристани плавало два листа мяты."),
                TextBlock("Лев не открыл старую дверь и не нашёл прежних соседей. Зато на скамье у лип прочитал вслух несколько строк из своей записной книжки. Прохожий не оглянулся, а река приняла голос без эха."),
                QuoteBlock("Возвращение — не дверь, которую открывают прежним ключом, а место, где снова можно постоять."),
                TextBlock("К полудню он купил билет на вечер. До отхода автобуса оставалось много времени, и впервые это не тревожило его: у набережной теперь было продолжение, а не только прошлое.")
            ],
            utcNow,
            cancellationToken);

        var winter = await EnsurePlatformWorkAsync(
            db,
            PlatformWork(
                martaId,
                "Тетрадь северного ветра",
                "demo-tetrad-severnogo-vetra",
                WorkType.LongPoem,
                "Лирические зарисовки о зимней дороге, работе памяти и незавершённой тетради.",
                2025,
                false,
                ["зима", "природа"],
                utcNow.AddDays(-16)),
            cancellationToken);
        await EnsurePartAsync(
            db,
            winter,
            "pervye-stranitsy",
            "Первые страницы",
            1,
            [
                HeadingBlock("Белая дорога", 2),
                TextBlock("Ветер перевернул рассвет,\nкак непрочитанный лист.\nЗа рекою знакомый след\nтерялся и становился чист.\n\nМы не искали короткий путь:\nснежинки таяли на рукаве.\nИ только чайник где-нибудь\nзвучал теплом в сырой траве."),
                QuoteBlock("Не всякий белый лист пустой — на некоторых продолжается дорога."),
                TextBlock("Я приоткрыл тетрадь опять,\nно не торопился писать:\nза строчкой слышалось дыханье,\nза строчкой — новое начало.")
            ],
            utcNow,
            cancellationToken);

        var station = await EnsurePlatformWorkAsync(
            db,
            PlatformWork(
                ilyaId,
                "Дом у тихого вокзала",
                "demo-dom-u-tihogo-vokzala",
                WorkType.Prose,
                "Повествование о доме у маленькой станции и соседях, которые учатся замечать настоящее.",
                2026,
                false,
                ["город", "память"],
                utcNow.AddDays(-12)),
            cancellationToken);
        await EnsurePartAsync(
            db,
            station,
            "utro-na-stantsii",
            "Утро на станции",
            1,
            [
                TextBlock("Поезд приходил сюда дважды в сутки, поэтому часы на вокзале почти не спешили. Нина узнавала утро не по ним, а по запаху тёплых пирожков из буфета и по стуку ставен в доме напротив."),
                TextBlock("Каждую среду она несла дежурному ветку мяты. Он ставил её в эмалированную кружку и делал вид, что так положено по инструкции. Пассажиров это не касалось, зато зал ожидания пах летом даже в феврале."),
                TextBlock("Однажды между рейсами пришёл мальчик и спросил, где здесь хранятся уехавшие поезда. Нина показала на расписание, потом на железнодорожную колею, а потом призналась, что точного ответа у неё нет."),
                TextBlock("Они сели у окна и стали составлять собственное расписание: поезд к морю, поезд к бабушке, поезд, который возвращается за забытым зонтом. Дежурный молча выдал им второй лист бумаги.")
            ],
            utcNow,
            cancellationToken);

        var paid = await EnsurePlatformWorkAsync(
            db,
            PlatformWork(
                ilyaId,
                "Закрытая тетрадь (платный образец)",
                "paid-sample-platform",
                WorkType.Prose,
                "Демонстрационный автор для проверки платформы. Публичная карточка платного произведения; полный текст гостю не предоставляется.",
                2026,
                true,
                ["память"],
                utcNow.AddDays(-8),
                AccessModel.Paid,
                false),
            cancellationToken);
        await EnsurePartAsync(
            db,
            paid,
            "zakrytaya-glava",
            "Закрытая глава",
            1,
            [TextBlock(PaidTextMarker)],
            utcNow,
            cancellationToken);

        var draft = await EnsurePlatformWorkAsync(
            db,
            PlatformWork(
                martaId,
                "Скрытый черновик",
                "hidden-draft-sample",
                WorkType.Prose,
                "Техническая фикстура для проверки невидимости черновика.",
                2026,
                false,
                ["память"],
                utcNow.AddDays(-4)),
            cancellationToken);
        draft.Status = WorkStatus.Draft;
        draft.ModerationStatus = ModerationStatus.Pending;
        await db.SaveChangesAsync(cancellationToken);
        await EnsurePartAsync(
            db,
            draft,
            "cherrovaya-glava",
            "Черновая глава",
            1,
            [TextBlock(DraftTextMarker)],
            utcNow,
            cancellationToken);

        var deleted = await EnsurePlatformWorkAsync(
            db,
            PlatformWork(
                ilyaId,
                "Скрытое удалённое произведение",
                "hidden-softdeleted-sample",
                WorkType.Prose,
                "Техническая фикстура для проверки невидимости восстановимо удалённого произведения.",
                2026,
                true,
                ["память"],
                utcNow.AddDays(-2)),
            cancellationToken);
        deleted.DeletedAt = utcNow;
        deleted.DeleteReason = "Техническая фикстура восстановимого удаления.";
        await db.SaveChangesAsync(cancellationToken);
        await EnsurePartAsync(
            db,
            deleted,
            "udalennaya-glava",
            "Удалённая глава",
            1,
            [TextBlock(DeletedTextMarker)],
            utcNow,
            cancellationToken);
    }

    private static Work PlatformWork(
        Guid authorId,
        string title,
        string slug,
        WorkType type,
        string annotation,
        int publicationYear,
        bool isCompleted,
        string[] tags,
        DateTimeOffset publishedAt,
        AccessModel accessModel = AccessModel.Free,
        bool anonymousAccessAllowed = true)
    {
        var utcNow = DateTimeOffset.UtcNow;
        return new Work
        {
            Id = Guid.NewGuid(),
            AuthorId = authorId,
            Title = title,
            Slug = slug,
            Type = type,
            Annotation = annotation.StartsWith("Демонстрационный автор", StringComparison.Ordinal)
                ? annotation
                : $"Демонстрационный автор для проверки платформы. {annotation}",
            PublicationYear = publicationYear,
            IsCompleted = isCompleted,
            AccessModel = accessModel,
            AnonymousAccessAllowed = anonymousAccessAllowed,
            IsMemorial = false,
            HasPublicText = true,
            RightsStatus = RightsStatus.Confirmed,
            Status = WorkStatus.Published,
            ModerationStatus = ModerationStatus.Approved,
            IndexingPolicyAllows = true,
            PublishedAt = publishedAt,
            Tags = tags,
            CreatedAt = utcNow,
            UpdatedAt = utcNow
        };
    }

    private static async Task<Work> EnsurePlatformWorkAsync(
        MemorialDbContext db,
        Work work,
        CancellationToken cancellationToken)
    {
        var existing = await db.Set<Work>()
            .SingleOrDefaultAsync(item => item.Slug == work.Slug, cancellationToken);
        if (existing is not null)
        {
            return existing;
        }

        db.Add(work);
        await db.SaveChangesAsync(cancellationToken);
        return work;
    }

    private static async Task EnsurePartAsync(
        MemorialDbContext db,
        Work work,
        string slug,
        string title,
        int order,
        ContentBlock[] blocks,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken)
    {
        if (await db.Set<WorkPart>().AnyAsync(
                part => part.WorkId == work.Id && part.Slug == slug,
                cancellationToken))
        {
            return;
        }

        var partId = Guid.NewGuid();
        var versionId = Guid.NewGuid();
        db.Add(new WorkPart
        {
            Id = partId,
            WorkId = work.Id,
            Title = title,
            Slug = slug,
            Order = order,
            CurrentPublishedVersionId = versionId,
            CreatedAt = utcNow,
            UpdatedAt = utcNow
        });
        db.Add(new WorkVersion
        {
            Id = versionId,
            WorkPartId = partId,
            WorkId = work.Id,
            VersionNumber = 1,
            Blocks = blocks.ToList(),
            ChangeSummary = "Начальная опубликованная редакция.",
            CreatedAt = utcNow
        });
        await db.SaveChangesAsync(cancellationToken);
    }

    private static ContentBlock TextBlock(string text)
    {
        return new ContentBlock
        {
            BlockId = Guid.NewGuid().ToString("N"),
            Type = ContentBlockType.Text,
            Text = text
        };
    }

    private static ContentBlock HeadingBlock(string text, int level)
    {
        return new ContentBlock
        {
            BlockId = Guid.NewGuid().ToString("N"),
            Type = ContentBlockType.Heading,
            Text = text,
            Level = level
        };
    }

    private static ContentBlock QuoteBlock(string text)
    {
        return new ContentBlock
        {
            BlockId = Guid.NewGuid().ToString("N"),
            Type = ContentBlockType.Quote,
            Text = text
        };
    }

    private sealed record BibliographyRecord(
        string Title,
        string Slug,
        int? Year,
        string? Description);
}
