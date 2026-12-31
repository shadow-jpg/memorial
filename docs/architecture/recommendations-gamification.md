# Рекомендации и геймификация — реализация G1

Документ описывает backend-реализацию Фазы 8. Точный межкомандный HTTP-контракт находится в `recommendations-gamification-contract.md`; здесь зафиксированы фактическая структура кода, формулы, ограничения и результаты проверки.

## Модули и хранение

Код расположен в `Modules/Recommendations` и `Modules/Gamification`. EF-конфигурации обнаруживаются через `ApplyConfigurationsFromAssembly`; центральный `MemorialDbContext` не изменялся. Миграция `20261231154912_AddRecommendationsAndGamification` создаёт семь таблиц.

| Таблица | Назначение и ключи |
|---|---|
| `editorial_pick` | Редакционные подборки. PK `id`, уникальный `(shelf_key, work_id)`, индекс `(shelf_key, is_active)`. FK на `work` имеет `ON DELETE CASCADE`. |
| `user_work_feedback` | Отметка `notInterested`. PK `id`, уникальный `(user_id, work_id)`. FK на `work` имеет `ON DELETE CASCADE`. |
| `achievement_definition` | Версионированный каталог правил. PK `id`, уникальный `code`, индекс `category`. |
| `user_achievement` | Полученные награды. PK `id`, уникальный `(user_id, achievement_definition_id)`. FK на определение — `RESTRICT`. |
| `user_gamification_settings` | PK `user_id`; `achievements_enabled = true` и `show_public = false` по умолчанию. |
| `purchase_record` | Подтверждённые покупки и возвраты. PK `id`, индекс `(user_id, refunded_at)`, уникальный `(user_id, idempotency_key)` с поддержкой множества NULL в PostgreSQL. |
| `user_memorial_exploration` | Первые проверенные открытия. Составной PK `(user_id, kind, target_key)`; `kind` до 32 и `target_key` до 200 символов. |

В `PurchaseRecord` намеренно нет цены, суммы, валюты и платёжных реквизитов. `WorkId` и `AuthorId` — скалярные Guid без FK на `Work`: hard delete не уничтожает подтверждённую историю и не отзывает покупные награды без возврата. `EditorialPick` и `UserWorkFeedback` удаляются каскадом при существующем EF hard delete произведения; отдельная очистка в `DeletionController` не требуется.

## Рекомендации

`IRecommendationService` и `RecommendationService` находятся в `Memorial.Api.Modules.Recommendations.Application`. Кандидаты до сортировки и ограничения выборки фильтруются SQL-предикатами `PublicVisibility.PubliclyVisible` и отсутствия активной `notInterested` текущего пользователя. История снятых мораториев не штрафует работу; `UserAchievement` в рекомендациях не читается и не влияет на порядок.

Карточки используют существующий `PublicCatalogService.ToSummary`. Число публично видимых частей вычисляется одним пакетным `GroupBy` по `PubliclyVisibleParts` для всей выдачи, без N+1. В `not-interested` скрытая работа возвращается как `work: null`, без названия и других метаданных.

### Персональная лента

Позитивные сигналы формируют веса тегов, типов и авторов:

- запись библиотеки — вес 2, избранное — 3;
- серверное завершение — 3;
- реальный визит текстового блока — 1;
- подписка на автора — дополнительный авторский вес 4.

Балл кандидата: `Σ(вес общего тега) × 2 + вес типа + вес автора × 3 + 1.5` за активный `home` pick. Порядок: убывание балла, `UpdatedAt`, затем `Id`. Причина выбирается детерминированно: `personalizedTag` (до трёх общих тегов), `authorFollowed`, `editorial`, затем `coldStart`.

Гость и пользователь без сигналов получают `isPersonalized: false`, редакционные `home` picks по приоритету и свежие публичные работы. `coldStartReason` объясняет отсутствие персональных данных. Оба GET возвращают единый `RecommendationFeedDto { items, isPersonalized, coldStartReason }`.

### Похожие произведения

Исходная работа должна быть публично видимой, иначе 404. Сама работа исключается. Общие теги дают 10 баллов каждый, тот же тип — 3, активный `home` pick — 1. Причины: `sharedTag`, `sameGenre`, `editorial`, `coldStart`. Ответ содержит только метаданные, включая карточки платных работ, но никогда полный текст.

Персональные ответы имеют `Cache-Control: private, no-store`; гостевые рекомендации — `no-cache`. Публичный профиль достижений всегда `no-store`.

## Каталог из 38 достижений

Каталог находится в `AchievementCatalog.Definitions`; сидер синхронизирует записи по `Code`, сохраняет `Id` и использует `Version = 1`. Порядок выдачи — шесть категорий контракта, затем `SortOrder` и `Code`.

| Категория | Code | Название | Правило / порог |
|---|---|---|---|
| activeHours | `hours-1` | Первый тихий час | 1 час |
| activeHours | `hours-2` | Продолжение вечера | 2 часа |
| activeHours | `hours-5` | Пять огней | 5 часов |
| activeHours | `hours-10` | Свет над страницей | 10 часов |
| activeHours | `hours-25` | Сутки с книгой | 25 часов |
| activeHours | `hours-50` | Летопись страниц | 50 часов |
| activeHours | `hours-100` | Хранитель тихих часов | 100 часов |
| activeHours | `hours-250` | Картограф миров | 250 часов |
| activeHours | `hours-500` | Дом за пределами часов | 500 часов |
| activeHours | `hours-1000` | Тысяча часов среди миров | 1000 часов |
| activeHours | `hours-2500` | Собиратель лет | 2500 часов |
| activeHours | `hours-5000` | Вневременная библиотека | 5000 часов |
| completedBooks | `books-1` | Первый переплёт | 1 завершение |
| completedBooks | `books-2` | Две открытые двери | 2 завершения |
| completedBooks | `books-5` | Собственная полка | 5 завершений |
| completedBooks | `books-10` | Дом открытых историй | 10 завершений |
| completedBooks | `books-25` | Круг прочитанного | 25 завершений |
| completedBooks | `books-50` | Созвездие книг | 50 завершений |
| completedBooks | `books-100` | Сто прожитых миров | 100 завершений |
| completedBooks | `books-250` | Большая библиотека | 250 завершений |
| completedBooks | `books-500` | Пятьсот открытых миров | 500 завершений |
| completedBooks | `books-1000` | Тысяча прожитых книг | 1000 завершений |
| supportAuthors | `support-1-work` | Жест поддержки | 1 разная активная покупка |
| supportAuthors | `support-5-works` | Личное собрание | 5 разных книг |
| supportAuthors | `support-3-authors` | Друг независимых голосов | 3 разных автора |
| supportAuthors | `support-10-authors` | Меценат слова | 10 разных авторов |
| supportAuthors | `support-25-works` | Основатель библиотеки | 25 разных книг |
| poetry | `poem-10` | Точка ритма | 10 разных `Poem` |
| poetry | `poetry-collection-3` | Собиратель строф | 3 `Collection` с тегом `поэзия` |
| poetry | `longpoem-and-poems` | Слышать строку | 1 `LongPoem` + 5 `Poem` |
| poetry | `poets-5` | Поэтическая карта | 5 авторов `Poem`/`LongPoem` |
| exploration | `genres-3` | Новая тропа | 3 разных типа |
| exploration | `outside-usual-1` | Дальняя полка | Новый тип после стартовой группы |
| exploration | `read-authors-5` | Читатель голосов | 5 авторов по реальным блокам |
| exploration | `older-books-3` | Не только новое | 3 издания с годом ≤ текущий год − 2 |
| memorial | `memorial-chronology-5` | Пять страниц жизни | 5 разных событий хронологии |
| memorial | `archive-sources-3` | Читатель архива | 3 разных источника/карточки |
| memorial | `memorial-collection-1` | Собрание памяти | Все 3 элемента подборки |

## Движок и точные формулы

Публичный интерфейс `Memorial.Api.Modules.Gamification.Application.IAchievementEngine` предоставляет `EvaluateUserAsync(Guid, CancellationToken)`. Реализация scoped и сама сохраняет изменения. `UserMetricsLoader` одним комплектом запросов загружает секунды, завершения с нужными полями произведений, активные покупки, число авторов через плоские SQL join, мемориальные открытия и подборку. Правила по списку завершений вычисляются в памяти, без 38 отдельных тяжёлых запросов.

- Часы: `progress = round(TotalActiveSeconds / 3600, 2)`; получение сравнивает целые секунды `TotalActiveSeconds >= milestone × 3600`.
- Завершения: только `UserWorkCompletion`, ручная полка `finished` не участвует.
- Покупки: distinct `WorkId`/`AuthorId` только среди `RefundedAt == null`.
- `Слышать строку`: `progress = (longPoems >= 1 ? 1 : 0) + min(5, poems)`, `earned = progress >= 6`.
- `Дальняя полка`: завершения сортируются по `CompletedAt`, затем `WorkId`; стартовая группа — первые `min(3, count − 1)` типов. Награда возникает, если в оставшемся хвосте есть тип вне HashSet стартовой группы.
- `Не только новое`: не-null `PublicationYear <= utcNow.Year − 2`.
- `Собрание памяти`: первые три активных `memorial-collection` picks по `Priority`, затем `WorkId`. Для публично читаемого текста требуется `UserWorkCompletion`; для metadata-only — проверенный `collectionItem` с Guid в формате `N`. При пустой подборке награда не выдаётся.

При `AchievementsEnabled == false` движок ничего не добавляет и не удаляет; `/me` возвращает реальные totals/readingMap и `achievements: []`. Повторное включение догоняет накопленные метрики. Непокупные строки никогда не удаляются и их `EarnedAt` не перезаписывается. Для `supportAuthors` строка удаляется только если текущая активная поддержка упала ниже порога. Уникальный индекс и обработка PostgreSQL `23505` предотвращают дубли и 500 при гонке пересчётов.

## Покупки, доступ и возврат

`IPurchaseService` (`Memorial.Api.Modules.Gamification.Application`) проверяет существование пользователя/работы, повторный `IdempotencyKey` и уже активную покупку той же книги. `AuthorId` берётся из `Work`, а не из запроса. Новая покупка вызывает `IWorkAccessService.GrantAccessAsync(..., "purchase")`.

В `IWorkAccessService` добавлен реальный идемпотентный `RevokeAccessAsync`; реализация удаляет `UserWorkAccess`, если строка существует. Первый возврат фиксирует `RefundedAt`, отзывает доступ и запускает пересчёт. Повторный возврат сохраняет исходный `RefundedAt` и не повторяет side effects. Контроллер пишет `purchase.recorded`/`purchase.refunded` в audit без денежных сумм. Ответ refund содержит ровно `id`, `refunded`, `refundedAt`.

Реального платёжного провайдера в MVP нет: `AdminOnly` API регистрирует уже подтверждённую внешнюю транзакцию. Обычный пользователь получает 403, гость — 401.

## Мемориальная активность и приватность

Пакет содержит 1–50 событий. Ключи дедуплицируются внутри пакета и против существующих строк до `SaveChanges`:

- `chronologyOpened` — только существующий `ChronologyEvent.Id`, ключ Guid `N`;
- `sourceOpened` — существующая мемориальная `Work` (`work:{guid:N}`) либо реальный `SourceUrl` хронологии/мемориальной работы (`url:{url}`);
- `collectionItemViewed` — только работа из активной `memorial-collection`, ключ Guid `N`.

Повтор не меняет `FirstOpenedAt`; выдуманные Guid, URL и посторонние работы попадают в `duplicateOrInvalidCount` и не сохраняются. Нет наград за даты смерти, траур, комментарии, стрики, скорость или соревнование.

`showPublic` по умолчанию false. Публичный endpoint при скрытии не раскрывает ни display name, ни названия наград. При явном opt-in возвращает только earned-элементы с пятью полями `code`, `name`, `description`, `category`, `earnedAt`. В `/gamification/me` totals содержит `activeHours`, `completedWorks`, `distinctPurchasedWorks`, `distinctSupportedAuthors`, `readAuthors`.

## Сидер

`GamificationAndRecommendationsSeeder.SeedAsync(IServiceProvider)` идемпотентно создаёт 38 определений, четыре `home` picks на публичные Free работы и три `memorial-collection` picks на публичные мемориальные карточки. В тестах он вызывается сразу после `PublicContentSeeder`; в Development — в том же стартовом блоке после проверки отсутствия pending migrations. `dotnet ef database update` применяет только схему; контентный сидер выполняется при следующем запуске Development-приложения.

## Проверка 31.12.2026

- `dotnet format Memorial.sln` и `dotnet format Memorial.sln --verify-no-changes` — успешно.
- `dotnet build Memorial.sln -c Release` — 0 ошибок, 0 предупреждений.
- `dotnet test Memorial.sln -c Release --no-build` — **351 passed, 0 failed, 0 skipped** за 51 с: 305 прежних и 46 новых PostgreSQL integration tests.
- Миграция применена к `memorial_dev`; `dotnet ef migrations has-pending-model-changes` — `No changes have been made to the model since the last migration.`

Тесты используют реальные `/reading/sync` и `/reading/activity`, включая растущие `clientRevision`, дедупликацию интервалов, порог 80% блоков и дневной cap. Отдельно проверены мораторий/LegalHold, hard delete с feedback/pick, платный доступ до/после покупки и возврата, отзыв только покупных наград, приватность, все специальные формулы и валидированные мемориальные события.

Ограничение: скоринг детерминированный и выполняется в памяти над SQL-отфильтрованными публичными кандидатами; ML и внешние рекомендательные сервисы не используются. Нагрузочное тестирование большого каталога и реальная платёжная интеграция относятся к последующим фазам.
