# Публичный архив и каталог API (B1, Фаза 3)

## Границы этапа

Реализована анонимная read-only проекция главной платформы, отдельного мемориального архива, каталога, чтения опубликованных частей и SEO-файлов. Пути и DTO соответствуют `public-api-contract.md`. API записи архива, публикация новых редакций, hard delete, моратории и LegalHold в этот этап не входят.

## Модель и таблицы

Миграция: `20261230224943_AddPublicArchiveCatalog`.

| Таблица | Назначение |
|---|---|
| `author` | Автор, публичный slug, биография, признак мемориального поэта, опциональный `user_id` без FK к Identity |
| `work` | Произведение или библиографическая карточка, доступ, права, публикация, модерация, soft delete, теги и SEO-политика |
| `work_part` | Часть/глава; уникален `(work_id, slug)`; `current_published_version_id` — nullable Guid без циклического FK |
| `work_version` | Версия части; `blocks` в `jsonb`; уникален `(work_part_id, version_number)`; денормализованный `work_id` |
| `work_slug_history` | Старые slug произведений для canonical/moved-ответов |
| `removed_content_tombstone` | Только slug, вид объекта, время и роль удаления; без удалённого текста |
| `chronology_event` | Хронология архива с источником и статусом проверки |
| `archive_media_item` | Рукописи, фотографии, иллюстрации и аудио с alt, правами и транскриптами |

Enum в PostgreSQL хранятся строками, в JSON сериализуются camelCase. `Work.Type`, `AccessModel`, `RightsStatus`, статусы публикации/модерации и медиа-enum используют `HasConversion<string>()`. Теги — PostgreSQL `text[]`.

Индексы: уникальные slug авторов/произведений и старых slug, `(work_id, slug)` части, `(work_part_id, version_number)` версии, GIN для `work.tags`, GIN `gin_trgm_ops` для `work.title`, `work.annotation` и `author.display_name`. Связь `Work -> Author` использует `Restrict`; части, версии и история slug удаляются каскадом вслед за своим родителем на уровне будущих управляемых операций.

## Единая видимость

Точка правил: `src/Memorial.Api/Modules/Catalog/Application/PublicVisibility.cs`.

```text
PublicMetadata = Published
                 && ModerationApproved
                 && DeletedAt == null
                 && PublishedAt != null
                 && PublishedAt <= utcNow

PublicText = PublicMetadata
             && AccessModel == Free
             && RightsStatus == Confirmed
             && HasPublicText
             && AnonymousAccessAllowed

Indexable = PublicMetadata && IndexingPolicyAllows
```

Проверка `RightsStatus.Confirmed` не скрывает проверенные библиографические `metadataOnly` карточки, но дополнительно запрещает анонимный полный текст при неподтверждённых правах, даже если остальные access-флаги ошибочно разрешают чтение.

`PubliclyVisibleParts` требует `DeletedAt == null`, непустой `CurrentPublishedVersionId` и существование версии с тем же `Id`, `WorkPartId` и `WorkId`. Поэтому ссылка на версию другой части или другого произведения не делает часть публичной. Чтение всегда загружает только текущую назначенную версию, а не максимальный `VersionNumber`.

Home, мемориальная библиография, каталог и поиск, detail, related works, TOC, part content, sitemap и RSS используют эти методы. В `PubliclyVisible` и `PubliclyVisibleParts` оставлены единые места расширения для `Moratorium` и `LegalHold` Фазы 7; параллельные предикаты ограничений создавать не нужно.

### `accessModel` и `hasPublicText` для frontend

- `free`: публичные метаданные; `hasPublicText: true` только при реально доступном анонимном полном тексте.
- `paid`: публичная карточка допустима, но анонимный part endpoint возвращает 404; `hasPublicText: false`, даже если версия текста есть в БД.
- `metadataOnly`: библиографическая карточка без полного текста; `hasPublicText: false`. Она может быть `indexable: true` и присутствовать в sitemap.
- `partCount` — число публично видимых частей TOC. Поле `parts[].hasPublicText` показывает, можно ли гостю открыть содержимое соответствующей части.

## HTTP endpoints

Все endpoint'ы — `GET`, `[AllowAnonymous]`, не требуют регистрации и XSRF-token.

| Endpoint | Успех | Остальные статусы |
|---|---|---|
| `/api/v1/public/home` | 200 `HomeResponse`; platform works и отдельный memorial teaser | — |
| `/api/v1/public/memorial` | 200 `MemorialResponse` | 404, если мемориальный автор не инициализирован |
| `/api/v1/public/catalog` | 200 `PagedResult<WorkSummaryDto>` | 400 при неверных `type`, `access`, `page`, `pageSize` или формате query |
| `/api/v1/public/works/{slug}` | 200 `WorkDetailDto` | 404 для unknown/draft/rejected/pending/deleted/future; 410 для work tombstone |
| `/api/v1/public/works/{slug}/parts/{partSlug}` | 200 `PartContentDto` | 404 для закрытого/скрытого/платного/unknown/deleted/broken-version случая |
| `/sitemap.xml` | 200 `application/xml` | — |
| `/rss.xml` | 200 `application/rss+xml` | — |
| `/robots.txt` | 200 `text/plain` | — |

Каталог поддерживает `q`, `type`, `author`, `tag`, `year`, `collection`, `completed`, `access`, `page` и `pageSize`. Пагинация 1-based, `pageSize` по умолчанию 20, максимум 50. `q` переводится EF Core в PostgreSQL `ILIKE` по названию, аннотации и имени автора; `collection` совпадает с тегом или названием.

Старый slug из `WorkSlugHistory` возвращает 200 с актуальным `canonicalPath` и `movedFromSlug`; SSR преобразует его в 301. Detail не раскрывает причину скрытия. Tombstone возвращает ProblemDetails 410 с title `Произведение удалено`.

Canonical части имеет формат `/works/{workSlug}/part/{partSlug}` (единственное `part`), тогда как API-маршрут по контракту использует `/parts/`. `previousPartPath` и `nextPartPath` строятся только по публично видимым частям доступного для чтения произведения.

## SEO-файлы

`PublicSite:BaseUrl` задаёт абсолютную базу canonical/sitemap/RSS/robots; в appsettings по умолчанию `http://localhost:4200`, trailing slash удаляется.

Sitemap содержит `/`, `/memorial`, `/catalog`, `/works/{slug}` только для `Indexable` и `/works/{slug}/part/{partSlug}` только для `PublicText`. Query-фильтры, старые slug, скрытые и платные part URL не включаются. `lastmod` формируется как `yyyy-MM-ddTHH:mm:ssZ` из `UpdatedAt` соответствующего контента; у статических корневых URL `lastmod` нет.

RSS 2.0 содержит последние 20 публичных произведений/карточек, аннотации, canonical link/guid и `pubDate` RFC1123. Полные тексты в RSS не сериализуются. Robots разрешает поисковые `OAI-SearchBot`, `Claude-SearchBot` и `*`, запрещает `GPTBot`, `ClaudeBot`, `Google-Extended`, `CCBot`, содержит абсолютную строку `Sitemap:`.

## Честный seed

`PublicContentSeeder.SeedAsync(IServiceProvider, CancellationToken)` идемпотентен по slug автора/произведения/части и паре `DateLabel + Title` события. Повторный вызов не создаёт дубли.

- `Development`: вызывается из `Program.cs` после `RoleSeeder`, если БД доступна и нет неприменённых миграций.
- `Testing`: `MemorialApiFactory.InitializeAsync` вызывает его после `MigrateAsync` и `RoleSeeder`; это исключает гонку со стартом host.
- `Production`: автоматический seed не выполняется.

Мемориальный seed использует только `docs/research/svistunov-biography.md` и источник `https://stihi1941-1945.ru/item/svistunov-valerij`. Подтверждены дата рождения `1947-01-17`, место рождения, биографические события и 11 библиографических названий. Дата смерти и годы жизни не выдумываются; фраза «живёт и сейчас» не публикуется. У всех событий хронологии есть источник и `verifiedBySource`.

Все 11 книг — `metadataOnly`, `rightsStatus: pending`, `hasPublicText: false`, без частей и полного текста. Для «Россыпи» год намеренно null, указано многотомность. Сканов, фотографий, рукописей и аудио в seed нет: медиа-список честно пуст до получения реальных материалов и прав.

Два вымышленных автора и четыре оригинальных произведения явно обозначены как демонстрационные. Они нужны для проверки блоков, глав, тегов, фильтров и навигации. Технические fixture `hidden-draft-sample`, `hidden-softdeleted-sample` и `paid-sample-platform` содержат версии текста в БД, но публичная проекция их текст не выдаёт.

Публичные архивные медиа требуют `IsPublished`, непустые `Alt` и `Rights`, HTTPS или `/media/...` URL. Рукопись и аудио дополнительно требуют непустой транскрипт; `[неразборчиво]` остаётся plain text. Записи, не прошедшие эти правила, исключаются из `/memorial`.

## Команды и фактическая проверка

```bash
ConnectionStrings__DefaultConnection='Host=localhost;Port=55432;Database=memorial_dev;Username=postgres;SSL Mode=Disable' \
  dotnet ef database update --project src/Memorial.Api --startup-project src/Memorial.Api --configuration Release

dotnet format Memorial.sln
dotnet format Memorial.sln --verify-no-changes
dotnet build Memorial.sln -c Release
dotnet test Memorial.sln -c Release --no-build
```

Фактический результат после реализации:

- миграция `20261230224943_AddPublicArchiveCatalog` применена к `memorial_dev`;
- `dotnet format Memorial.sln --verify-no-changes` — успех;
- Release build — 0 ошибок, 0 предупреждений;
- tests — **56 passed, 0 failed, 0 skipped**: 11 прежних и 45 новых интеграционных исполнений на реальном PostgreSQL;
- живой Kestrel smoke на `localhost:5082`: home, memorial, part, sitemap, robots — 200; платная часть — 404. Процесс после проверки остановлен, listener и `Memorial.Api.exe` не остались.

Новые тесты находятся в `PublicArchiveCatalogTests.cs`, `PublicSeoVisibilityTests.cs` и используют `PublicTestData.cs`. Проверяются точные JSON-поля и enum, фильтры, поиск по части слова, пагинация, отсутствие скрытых/платных маркеров во всех выдачах, 404/410, slug history, текущая версия vs новый черновик, чужая ссылка версии, будущая публикация, soft delete части, noindex, медиа-транскрипты/alt/duration и идемпотентность seed.
