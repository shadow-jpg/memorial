# Контракт публичного API фазы 3 (зафиксирован координатором)

Этот файл задаёт точные пути, DTO и правила видимости для параллельной реализации этапа B. Поля JSON — camelCase, enum — строки в camelCase (уже настроено в backend). Ничего не добавлять/не переименовывать в существующих полях без необходимости; дополнительные необязательные поля можно добавлять только аддитивно.

## Enum-значения в JSON

- `WorkType`: `"poem" | "longPoem" | "prose" | "collection" | "book"` (C# enum: `Poem, LongPoem, Prose, Collection, Book`)
- `ModerationStatus`: `"pending" | "approved" | "rejected"`
- `RightsStatus`: `"pending" | "confirmed"` (для seed прав архива Свистунова на тексты/сканы — `"pending"`)
- `AccessModel`: `"free" | "paid" | "metadataOnly"`
- `BlockType`: `"text" | "heading" | "quote" | "image" | "footnote" | "pageBreak"`
- `ArchiveMediaKind`: `"manuscript" | "photograph" | "illustration" | "audio"`
- `VerificationStatus`: `"verifiedBySource" | "needsConfirmation"`

## Публичные endpoint'ы (все AllowAnonymous, GET, без регистрации)

Базовый префикс: `/api/v1/public`.

1. `GET /api/v1/public/home` → `HomeResponse`
   ```json
   {
     "featuredWorks": [WorkSummaryDto],
     "latestWorks": [WorkSummaryDto],
     "memorialTeaser": { "title": "...", "description": "...", "href": "/memorial" }
   }
   ```
2. `GET /api/v1/public/memorial` → `MemorialResponse`
   ```json
   {
     "poetName": "Валерий Егорович Свистунов",
     "bornOn": "1947-01-17",
     "birthPlace": "Донецк",
     "lifeDatesNote": "Пояснение: дата рождения подтверждена источником, дата смерти и ряд сведений уточняются по семейным/архивным материалам; неподтверждённые даты не публикуются.",
     "biography": ["абзац 1", "абзац 2"],
     "chronology": [
       { "id": "guid", "dateLabel": "1966", "sortYear": 1966, "title": "Переезд в Волжский", "description": "...", "sourceUrl": "https://stihi1941-1945.ru/item/svistunov-valerij", "sourceTitle": "Свистунов Валерий Егорович — stihi1941-1945.ru", "verificationStatus": "verifiedBySource" }
     ],
     "bibliography": [WorkSummaryDto],
     "media": [ArchiveMediaItemDto],
     "sources": [ { "title": "Свистунов Валерий Егорович — stihi1941-1945.ru", "url": "https://stihi1941-1945.ru/item/svistunov-valerij", "note": "Биография и список книг; дата смерти источником не указана." } ],
     "rightsNote": "Тексты и сканы публикуются только при подтверждённых правах и источнике."
   }
   ```
   `bibliography` включает публично показываемые библиографические карточки мемориала (в т.ч. `accessModel: "metadataOnly"`, `hasPublicText: false`) — они НЕ содержат выдуманных стихов. Обычный `/api/v1/public/catalog` по умолчанию показывает только произведения, доступные для чтения или метаданные (каталог включает публичные библиографические записи тоже, но помечает `accessModel`); невидимые/черновики/удалённые/немодерированные никогда не попадают никуда.

3. `GET /api/v1/public/catalog` → `PagedResult<WorkSummaryDto>`
   Query: `q`, `type`, `author` (slug), `tag`, `year` (int, фильтр по `publicationYear`), `collection` (string — совпадение по тегу/коллекции или названию сборника), `completed` (`true|false`), `access` (`free|paid|metadataOnly`), `page` (1-based, default 1), `pageSize` (default 20, max 50, max 200? нет — max 50).
   Response: `{ "items": [WorkSummaryDto], "total": 0, "page": 1, "pageSize": 20 }`.
   Поиск `q`: ILIKE / pg_trgm по названию, аннотации и имени автора (GIN trigram индексы в миграции).

4. `GET /api/v1/public/works/{slug}` → `WorkDetailDto` (HTTP 200)
   - Если `slug` находится в истории смены slug (`WorkSlugHistory`) и у произведения сейчас другой `slug` → ответ **200** с `canonicalPath: "/works/{newSlug}"`, `movedFromSlug: "{oldSlug}"` и актуальными данными произведения (фронт на SSR превратит это в HTTP 301 `Location: {canonicalPath}`). Прямой API-клиент видит `canonicalPath` и `movedFromSlug`.
   - Неизвестный slug, `Status != Published`, `ModerationStatus != Approved`, `DeletedAt != null` → HTTP **404** ProblemDetails `{ status: 404, title: "...", detail: "..." }` (причина скрытия в detail НЕ раскрывается — просто «Произведение не найдено»).
   - Hard-deleted tombstone slug (таблица tombstone удалённых slug) → HTTP **410** ProblemDetails `{ status: 410, title: "Произведение удалено" }`.

5. `GET /api/v1/public/works/{slug}/parts/{partSlug}` → `PartContentDto`
   - Только если произведение проходит `PublicMetadata` И `AnonymousAccessAllowed == true` (`accessModel == "free"`, `hasPublicText == true`) И часть публична (`DeletedAt == null`, опубликованная версия есть). Иначе **404** (для платного/приватного — **404**, без выдачи текста в теле ошибки; hard-deleted part не существует в публичном API).
   - Никаких полных текстов черновиков/неопубликованных версий: берётся ТОЛЬКО `CurrentPublishedVersionId` части.

6. Файлы поисковых роботов (на уровне корня сайта API-хоста, без `/api`):
   - `GET /sitemap.xml` → `application/xml`, только canonical публичные URL (`/`, `/memorial`, `/catalog`, `/works/{slug}` и `/works/{slug}/part/{partSlug}` для публичных текстовых частей) — абсолютные URL с базой из конфига `PublicSite:BaseUrl` (default `http://localhost:4200`). В sitemap НЕЛЬЗЯ включать query-фильтры, черновики, скрытые, удалённые, моратории, платный полный текст. `lastmod` только реальное `updatedAt` контента.
   - `GET /rss.xml` → `application/rss+xml`, последние публичные произведения/обновления из той же проекции видимости, только разрешённые метаданные/краткая аннотация (никаких закрытых полных текстов).
   - `GET /robots.txt` → `text/plain` с политикой из `docs/security/content-protection.md` (GPTBot/ClaudeBot/Google-Extended/CCBot `Disallow: /`, OAI-SearchBot/Claude-SearchBot/`*` `Allow: /`). Frontend также раздаёт статический `web/public/robots.txt` с тем же содержимым и `Sitemap:` строкой.

## DTO формы (TypeScript-совместимые точные имена полей)

```ts
interface WorkSummaryDto {
  id: string; slug: string; title: string;
  type: 'poem'|'longPoem'|'prose'|'collection'|'book';
  authorId: string; authorName: string; authorSlug: string;
  annotation: string;
  isbn: string | null;
  publicationYear: number | null;
  isCompleted: boolean;
  accessModel: 'free'|'paid'|'metadataOnly';
  isMemorial: boolean;
  hasPublicText: boolean;
  rightsStatus: 'pending'|'confirmed';
  publishedAt: string | null;
  updatedAt: string;
  tags: string[];
  coverUrl: string | null;
  coverAlt: string | null;
  sourceUrl: string | null;
  partCount: number;
}

interface WorkDetailDto {
  work: WorkSummaryDto;
  parts: Array<{ id: string; slug: string; title: string; order: number; hasPublicText: boolean }>;
  canonicalPath: string;          // "/works/{slug}"
  movedFromSlug: string | null;
  indexable: boolean;             // false если accessModel paid/metadataOnly? нет: metadataOnly может быть indexable как библиографическая карточка, но индексируется только публичная выдача; задаёт правило IndexingPolicyAllows
  description: string;            // SEO meta description (без закрытого текста)
  canonicalUrl: string;           // абсолютный URL
  breadcrumb: Array<{ name: string; path: string }>;
  relatedWorks: WorkSummaryDto[]; // только видимые публичные работы, max 4
}

interface PublicBlockDto {
  blockId: string;                // стабильный идентификатор блока (НЕ позиция строки)
  type: 'text'|'heading'|'quote'|'image'|'footnote'|'pageBreak';
  text: string | null;
  level: number | null;
  mediaAssetId: string | null;
  imageUrl: string | null;
  alt: string | null;
  caption: string | null;
  source: string | null;
  rights: string | null;
  width: number | null;
  height: number | null;
}

interface PartContentDto {
  workId: string; workSlug: string; workTitle: string; authorName: string;
  workVersionId: string; workPartId: string;
  partSlug: string; partTitle: string; order: number;
  blocks: PublicBlockDto[];
  canonicalPath: string;          // "/works/{workSlug}/part/{partSlug}"
  canonicalUrl: string;
  description: string;
  previousPartPath: string | null; // "/works/{slug}/part/{prevSlug}" или null
  nextPartPath: string | null;
  indexable: boolean;
}

interface ArchiveMediaItemDto {
  id: string;
  kind: 'manuscript'|'photograph'|'illustration'|'audio';
  title: string;
  url: string;
  alt: string;
  caption: string;
  sourceUrl: string | null;
  rights: string;
  transcript: string | null;      // plain text с отметками [неразборчиво]; рендерить ТОЛЬКО через интерполяцию Angular, не innerHTML
  transcriptVerified: boolean;
  durationSeconds: number | null;
  updatedAt: string;
}
```

## Правило единой видимости (серверная проекция)

`PublicMetadata = Status == Published && ModerationStatus == Approved && DeletedAt == null && PublishedAt != null` (плюс проверки активных ограничений из модулей модерации, когда они появятся — фаза 7 расширит ЕДИНЫЙ метод, а не копии).
`PublicText = PublicMetadata && AccessModel == Free && HasPublicText && AnonymousAccessAllowed`.
`Indexable = PublicMetadata && IndexingPolicyAllows` (фильтры/поиск на фронте всегда `noindex`).

Все публичные запросы (home, memorial bibliography, catalog, search, work detail, parts, relatedWorks, sitemap, RSS) обязаны использовать один общий queryable-хелпер `PublicVisibility` (статический extension класс в `Modules/Catalog/Application/PublicVisibility.cs`), принимающий `MemorialDbContext` и `DateTimeOffset utcNow`, чтобы фаза 7 добавила проверки моратория/LegalHold в одном месте. У каждого WorkPart/WorkVersion также проверяется `DeletedAt == null` у части.
