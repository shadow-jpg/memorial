# Backend читалки, библиотеки и прогресса (E1)

Реализация находится в `src/Memorial.Api/Modules/Reading`. JSON-контракт соответствует `reader-api-contract.md`; этот документ фиксирует persistence-решения и точки интеграции для следующих фаз.

## Миграция и таблицы

Добавлена единственная миграция `20261231124312_AddReadingLibraryAndProgress`. Она применена к `memorial_dev`. Все классы конфигурации находятся в `Modules/Reading/Infrastructure/ReadingEntityConfigurations.cs` и подхватываются через `ApplyConfigurationsFromAssembly`; центральный `MemorialDbContext` не расширялся вручную.

| Таблица | Ключ и назначение |
|---|---|
| `user_work_access` | `id`; unique `(user_id, work_id)`. Запись о праве полного чтения платной работы, `granted_at`, `source`. |
| `delivery_token_record` | `id`; unique `token_hash`. Связь SHA-256 метки выдачи с `user_id`, `work_id`, `work_part_id`, `work_version_id`, `session_id`, `issued_at`, `expires_at`, `revoked_at`. Сырой токен не хранится. |
| `user_reading_position` | PK `(user_id, work_id)`. Актуальный семантический локатор книги и `last_command_id`. |
| `reading_position_device_state` | PK `(user_id, work_id, device_id)`. Последнее принятое состояние каждого устройства, включая проигравшую конфликт позицию. |
| `position_sync_command` | PK `(user_id, command_id)`; `work_id`, `applied`, `processed_at`. Маркер идемпотентности. |
| `library_entry` | `id`; unique `(user_id, work_id)`; `shelf`, `is_favorite`, `added_at`, `updated_at`. Полки в БД: `reading`, `later`, `finished`. |
| `reading_history_entry` | PK `(user_id, work_id, work_part_id)`; `last_read_at`. |
| `author_subscription` | PK `(user_id, author_id)`; `created_at`. |
| `notification_item` | `id`; unique `(user_id, dedup_key)`; тип, безопасные короткие тексты, относительный URL, необязательный `work_id`, `created_at`, `read_at`. |
| `user_block_visit` | PK `(user_id, work_part_id, block_id)`; `first_visited_at`. Только реальные Text/Quote блоки версии команды. |
| `user_part_progress` | PK `(user_id, work_part_id)`; `text_block_count`, `visited_text_blocks`, `completed_at`, `updated_at`. |
| `user_work_completion` | PK `(user_id, work_id)`; `completed_at`, снимки `work_type`, `author_id`. |
| `active_reading_interval` | `id`; unique `(user_id, interval_id)`; интервал, принятые секунды и `utc_date` для суточного лимита. |
| `user_reading_total` | PK `user_id`; `total_active_seconds`. |

Связи с `Work`/`WorkPart` имеют `ON DELETE CASCADE`, поэтому hard delete очищает библиотеку, позиции, историю, визиты, прогресс, завершения, интервалы и связанные метки выдачи. Soft delete этих таблиц не касается: после восстановления возвращаются прежние позиции и записи библиотеки.

## Reader bootstrap и платный контент

`ReaderController` использует `PublicVisibility.PubliclyVisible`, `PubliclyVisibleParts`, `HasPublicReadableText` и общий `PublicCatalogService.MapBlock`/`ToSummary`. Публичный endpoint фазы 3 не ослаблен и по-прежнему не выдаёт платные части.

Полный платный не-preview текст непубличной мемориальной работы недоступен анонимно. При выданном доступе для обычной платной работы создаются 32 случайных байта и base64url-токен длиной 43 символа без `=`. В БД сохраняется только SHA-256 hex. Каждый запрос создаёт новую метку со сроком связи 30 дней. `restrictCopying` зависит от авторского `Work.RestrictCopying`. Бесплатный, preview и мемориальный контент всегда получает `deliveryToken: null` и `restrictCopying: false`.

Все ответы reader content, включая 403/404, а также персональные `/reading/*` и `/library/*`, имеют `Cache-Control: private, no-store`. Ошибка доступа 403 содержит `code: paid_access_required` и не содержит блоков или фрагментов текста.

## Синхронизация и конфликты

`POST /api/v1/reading/sync` принимает 1–100 команд и выполняет их последовательно в одной DB-транзакции. Результат каждого элемента содержит актуальную позицию сразу после обработки этого элемента. Невалидная принадлежность части/версии даёт `applied: false`, `position: null`, `reason: invalid_part_or_version` и не отменяет остальные элементы.

Порядок обработки:

1. Существующий `(user_id, command_id)` возвращает `applied: false`, `reason: already_processed`; визиты, история и позиция повторно не изменяются.
2. Проверяются работа, часть и историческая версия: версия должна принадлежать именно этой части и работе. Текущей опубликованной версией быть не обязана.
3. `blockId` и `deviceId` обязательны; устройство ограничено 64 символами. Отсутствующий в версии непустой `blockId` сохраняется в локаторе с текстовым контекстом, но не создаёт визит.
4. Старый дубль устройства отклоняется при меньшей `clientRevision` либо при равной ревизии и `updatedAt <=` сохранённого. В этом случае записывается только маркер команды.
5. Новое состояние устройства сохраняется даже если оно проигрывает актуальной позиции другого устройства.
6. Актуальная позиция меняется только при более позднем `updatedAt`, либо при равном времени и большей `clientRevision`. `overallProgress` в конфликте не участвует, поэтому явное перечитывание назад работает.
7. Валидная новая активность устройства обновляет историю без сдвига `last_read_at` назад, визиты и содержательный прогресс.

Сервер ограничивает prefix/suffix 120 символами, settings hash 64, приводит offset/viewport к неотрицательным значениям, ratio к 0..1, progress к 0..100. Клиентское `updatedAt` переводится в UTC и округляется вниз до микросекунд до сравнений, поскольку PostgreSQL `timestamptz` имеет микросекундную точность; это исключает ложное «более новое» событие после повторной загрузки.

`GET /reading/positions?since=...` использует `server_updated_at >= since`, сортирует по клиентскому `updated_at DESC` и возвращает до 1000 записей. `GET /reading/progress` возвращает завершение, число завершённых/непустых частей и текущий `overallProgress`.

## Формула содержательного завершения

Для версии команды текстовыми считаются только блоки `ContentBlockType.Text` и `Quote` с непустым `BlockId`.

```text
requiredVisits = max(1, ceil(textBlockCount * 0.8))
partCompleted = textBlockCount > 0 && visitedDistinctTextBlocks >= requiredVisits
```

`visited_text_blocks` — фактическое число строк `user_block_visit` пользователя для части. Первый `UserPartProgress.CompletedAt` фиксируется и больше не изменяется. Открытие только последнего блока не завершает часть.

Непустая часть работы — неудалённая часть, у которой текущая опубликованная версия содержит хотя бы один Text/Quote блок. Работа завершается идемпотентно при:

```text
totalNonEmptyParts > 0 && completedPartsCount * 5 >= totalNonEmptyParts * 4
```

Для одной части требуется её завершение. Первый `UserWorkCompletion.CompletedAt` также не изменяется при перечитывании. Ручная полка `finished` на это правило не влияет.

## Активное время и защита от накрутки

`POST /reading/activity` принимает до 100 интервалов. Повтор `(user_id, interval_id)` учитывается только в `duplicateCount` и не добавляет секунды. Интервал засчитывается целиком, если:

- вкладка была видима и было взаимодействие;
- работа существует, часть принадлежит работе;
- `endedAt > startedAt`, окончание не позднее server UTC + 5 минут, начало не старше 7 суток;
- длительность по часам 1–1800 секунд;
- `activeSeconds` 1–1800 и не превышает длительность более чем на 15 секунд;
- после добавления интервала сумма за `utc_date` не превышает 57 600 секунд (16 часов).

Интервал, не помещающийся в остаток суточного лимита, отклоняется целиком. Все принятые строки и прирост `UserReadingTotal.TotalActiveSeconds` сохраняются в одной транзакции.

## Public API для фаз F/G и достижений

```csharp
public interface IWorkAccessService
{
    Task<bool> HasFullAccessAsync(
        Guid userId,
        Guid workId,
        CancellationToken cancellationToken = default);

    Task GrantAccessAsync(
        Guid userId,
        Guid workId,
        string source,
        CancellationToken cancellationToken = default);
}
```

`GrantAccessAsync` идемпотентно создаёт `UserWorkAccess` и сам вызывает `SaveChangesAsync`. Фаза покупок вызывает его после подтверждения оплаты; реального платёжного провайдера в E1 нет.

```csharp
public interface INotificationWriter
{
    Task NotifyUserAsync(
        MemorialDbContext db,
        Guid userId,
        string type,
        string title,
        string body,
        string url,
        Guid? workId,
        string dedupKey,
        DateTimeOffset utcNow,
        CancellationToken ct = default);
}
```

Writer не вызывает `SaveChangesAsync`: вызывающий модуль сохраняет уведомление в своей транзакции. Дедупликация проверяет и tracked-записи текущего контекста, и БД; unique `(user_id, dedup_key)` является последней защитой от гонки. URL должен начинаться с `/`, но не с `//`.

Фаза 8 читает сущности через `db.Set<T>()`:

```csharp
public sealed class UserWorkCompletion
{
    public Guid UserId { get; set; }                 // PK вместе с WorkId
    public Guid WorkId { get; set; }                 // PK вместе с UserId
    public DateTimeOffset CompletedAt { get; set; }
    public string WorkType { get; set; }             // "Poem", "LongPoem", "Prose", "Collection", "Book"
    public Guid AuthorId { get; set; }
}

public sealed class UserReadingTotal
{
    public Guid UserId { get; set; }                 // PK
    public long TotalActiveSeconds { get; set; }
}

public sealed class ActiveReadingInterval
{
    public Guid Id { get; set; }                     // PK
    public Guid UserId { get; set; }
    public Guid IntervalId { get; set; }             // unique вместе с UserId
    public Guid WorkId { get; set; }
    public Guid WorkPartId { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset EndedAt { get; set; }
    public int ActiveSeconds { get; set; }
    public bool WasVisible { get; set; }
    public bool HadInteraction { get; set; }
    public DateOnly UtcDate { get; set; }
    public DateTimeOffset ReceivedAt { get; set; }
}
```

Часовые достижения используют `TotalActiveSeconds / 3600.0`, завершённые книги/типы/авторов — `UserWorkCompletion`. Ручная полка и заявленный процент позиции не являются доказательством завершения.

## Интеграция с удалением и модерацией

`DeletionController` в preview возвращает реальный `LibraryEntry.Count` по `WorkId`. Для части это число записей родительской книги, поскольку библиотечная запись привязана к работе, а не к части. Hard delete использует описанные FK cascade; тест подтверждает отсутствие сирот после удаления.

`SubmissionModerationController`:

- при approve отправляет автору одно `moderation`-уведомление цикла;
- при первом `PublishedAt` отправляет подписчикам `newWork` с `sub:newWork:{workId}`;
- при появлении ранее не опубликованной части существующей работы отправляет `newPart` с `sub:newPart:{partId}`;
- при reject отправляет автору `moderation` с причиной в `body`;
- не меняет прежние статусы и коды ответов и сохраняет уведомления в той же операции/транзакции.

`GET /library/notifications` исключает `newWork`/`newPart` скрытых работ и из items, и из unreadCount. `moderation`, `system`, будущие `moratorium`/`copyright` остаются владельцу; для скрытой работы URL заменяется на `/studio`. Библиотека и история возвращают `work: null` и не подставляют название скрытой работы; после restore публичный summary возвращается.

## Проверка

Фактические команды на PostgreSQL `localhost:55432`:

- `dotnet format Memorial.sln --verify-no-changes` — успешно;
- `dotnet ef migrations has-pending-model-changes` — изменений после миграции нет;
- `dotnet build Memorial.sln -c Release` — 0 ошибок, 0 предупреждений;
- `dotnet test Memorial.sln -c Release --no-build` — **204 passed, 0 failed, 0 skipped** (162 прежних + 42 новых).

Новые тесты находятся в `ReaderContentTests.cs`, `ReadingSyncTests.cs`, `LibraryAndActivityTests.cs` и используют реальные временные PostgreSQL-базы; S3 заменён существующим `MediaApiFactory`/`FakeObjectStorage`.

Ограничение этапа: покупки и подтверждение платежей вне MVP E1. Доступ для интеграционных проверок и будущей фазы оплаты выдаётся через `IWorkAccessService.GrantAccessAsync`.
