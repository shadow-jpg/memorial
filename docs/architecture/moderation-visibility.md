# Моратории, единая видимость и модерационные сервисы F1a

Документ фиксирует backend-контракт F1a для следующего этапа F1b (copyright и LegalHold). JSON API и DTO соответствуют `moderation-copyright-contract.md`.

## Модель данных

Миграция: `20261231133243_AddMoratoriumsMemoryBookModeration`.

Таблицы:

- `moratorium`: ограничение книги или части. `TargetType` хранится строкой `work`/`part`; `TargetId` не имеет полиморфного FK; `WorkId` всегда указывает на родительскую работу. `InitialEndsAt` не меняется при продлении. `(CreatedBy, IdempotencyKey)` — обычный unique index; PostgreSQL допускает несколько `NULL`.
- `moratorium_history`: append-only события `created`, `extended`, `reasonChanged`, `lifted`, `expired`. Чтение сортируется по `(OccurredAt, Id)`.
- `moratorium_appeal`: апелляции владельца со статусами `pending`/`accepted`/`rejected`.
- `notification_outbox`: письма с unique `IdempotencyKey`, `SendAfter`, `SentAt`, `AttemptCount` и безопасным `LastError` (только имя типа ошибки).
- `user_reputation_ledger`: приватные проверяемые дельты репутации; unique `(SourceKind, SourceRecordId)`, индекс `(UserId, Reversed)`.
- `memory_book_entry`: записи книги памяти со статусами `pending`/`approved`/`rejected`, флагом `SpamSuspected` и unique `(AuthorUserId, IdempotencyKey)`.

На `Work` добавлены:

```csharp
bool IsSearchIndexVisible = true;
bool PendingVisibilityReindex = false;
DateTimeOffset? LastVisibilityIndexAt;
DateTimeOffset? LastSubmittedAt;
```

В миграции `IsSearchIndexVisible` имеет `defaultValue: true`, поэтому существующие опубликованные работы не исчезли. `LastSubmittedAt` заполняется при `submit-review`. Ребилдер не меняет `UpdatedAt`, поэтому `lastmod` не зависит от технической переиндексации.

## Активность и единая видимость

До истечения активен мораторий с `LiftedAt == null`, для которого либо `IsIndefinite`, либо `EndsAt > utcNow`. После фиксации истечения процессором `ExpiredProcessedAt != null` запись также перестаёт считаться активной. Это делает явно вызванный для заданного UTC процессор и последующие HTTP-запросы согласованными.

`Memorial.Api.Modules.Catalog.Application.PublicVisibility`:

- `BasePubliclyVisible(source, db, utcNow)` проверяет публикацию, approve, отсутствие soft delete, наступивший `PublishedAt` и отсутствие активного моратория на работу. Флаг `IsSearchIndexVisible` здесь не проверяется.
- `PubliclyVisible(source, db, utcNow)` добавляет `IsSearchIndexVisible`.
- `PubliclyVisibleParts(source, db, utcNow)` проверяет неудалённую часть, валидную опубликованную версию, отсутствие активного part-моратория и видимость родительской работы через `PubliclyVisible`. Старая двухаргументная перегрузка сохранена и использует `DateTimeOffset.UtcNow`.
- `IsWorkPubliclyVisibleAsync(db, workId, utcNow, ct)` и `IsPartPubliclyVisibleAsync(db, workId, partId, utcNow, ct)` — SQL-проверки одиночных сущностей.

Каталог, поиск `q`, home, detail, `relatedWorks`, `partCount`, previous/next части, sitemap, RSS, reader, библиотека, история, уведомления о новых частях и публичные managed media используют эти проекции. Мораторий на часть не выключает индекс всей работы: detail возвращает только доступные части и `isIncomplete: true`, если есть неудалённые части под активным part-мораторием.

**Точки F1b:** в `PublicVisibility.BasePubliclyVisible` оставлен комментарий для активных LegalHold и блокирующих `CaseTarget.Action` уровня работы. Аналогичная точка есть в `PubliclyVisibleParts` для ограничений уровня части. Не добавлять LegalHold только в expiry: ребилдер обязан увидеть его через `BasePubliclyVisible`, иначе истечение моратория ошибочно откроет работу.

## Истечение и переиндексация

`IMoratoriumExpiryProcessor.ProcessExpiredAsync` возвращает число работ, для которых ребилдер успешно завершился в этом вызове.

1. В одной транзакции обрабатываются до 500 ограниченных мораториев с `EndsAt <= utcNow` и `ExpiredProcessedAt == null`: добавляются history `expired` и audit `moratorium.expired`, работам ставятся `PendingVisibilityReindex = true` и `IsSearchIndexVisible = false`.
2. К затронутым добавляются все работы с `PendingVisibilityReindex == true`, включая неудачи прошлых прогонов.
3. Каждая работа пересчитывается отдельно. Ошибка логируется без приватных данных, флаг pending остаётся, работа скрыта, остальные работы продолжают обработку.

Бессрочные записи не выбираются. Истечение не меняет `CurrentPublishedVersionId`, поэтому новая черновая версия не публикуется автоматически.

Ручной lift/extend/accepted appeal сохраняет действие и pending-флаг, вызывает ребилдер в той же транзакции и коммитит даже при ошибке ребилдера. Повтор подбирается процессором.

Hosted background service в F1a не зарегистрирован. F1b должен вызвать scoped `IMoratoriumExpiryProcessor` и `INotificationOutboxProcessor` из единого maintenance service вне `Testing`.

## Публичные C#-контракты для F1b

Все интерфейсы ниже зарегистрированы в DI как scoped. `MemorialDbContext` — `Memorial.Api.Infrastructure.Persistence.MemorialDbContext`.

### Моратории

Namespace: `Memorial.Api.Modules.Moderation.Application`; домен: `Memorial.Api.Modules.Moderation.Domain`.

```csharp
public interface IMoratoriumService
{
    Task<Moratorium> CreateCoreAsync(
        MemorialDbContext db, string targetType, Guid targetId,
        string reasonCode, string reasonText, string? internalNote,
        double? durationHours, bool isIndefinite, Guid? workVersionId,
        DateTimeOffset startsAt, Guid? createdBy, string actorRole,
        CancellationToken ct);

    Task<bool> LiftCoreAsync(
        MemorialDbContext db, Guid moratoriumId, string liftReason,
        Guid liftedByUserId, string actorRole, DateTimeOffset utcNow,
        CancellationToken ct);
}
```

Оба метода **не открывают транзакцию, не вызывают `SaveChangesAsync`, не пишут audit и не отправляют уведомления/outbox**. `CreateCoreAsync` добавляет мораторий и history `created`; для work-цели сразу ставит `IsSearchIndexVisible = false`. Для part-цели индекс работы не меняется. `LiftCoreAsync` возвращает `true`, если снял сейчас, и `false`, если запись отсутствует или уже снята; history добавляется только при переходе. Вызвавший F1b добавляет свои `CaseTarget`/`CaseEvent`/audit/outbox, затем делает один общий `SaveChangesAsync` в своей транзакции.

Если `workVersionId` существует и относится к работе, используется он. Иначе для части выбирается `CurrentPublishedVersionId`, для работы — `null`.

```csharp
public sealed class MoratoriumValidationException : Exception
{
    public string Code { get; }
}
```

Коды: `moratorium_duration_out_of_range`, `reason_required`, `invalid_reason_code`, `invalid_target_type`, `created_by_required`, `lift_reason_required` (HTTP 400); `moratorium_target_not_found` (HTTP 404). F1b может преобразовать `Code` напрямую в `ApiProblem`.

### Outbox и уведомления

Namespace outbox: `Memorial.Api.Modules.Moderation.Application`.

```csharp
public interface INotificationOutboxWriter
{
    Task<bool> EnqueueAsync(
        MemorialDbContext db, string recipientEmail, string subject,
        string plainTextBody, string templateKind, string idempotencyKey,
        DateTimeOffset utcNow, TimeSpan? delay = null,
        CancellationToken ct = default);
}

public interface INotificationOutboxProcessor
{
    Task<int> ProcessPendingAsync(int batchSize = 20, CancellationToken ct = default);
}
```

Writer не сохраняет изменения. Он проверяет и `DbSet.Local`, и БД; `true` означает добавление, `false` — дубль. Поэтому его можно вызвать в общей транзакции дела F1b с переданным тем же `db`. Processor отправляет через `IEmailSender`, сохраняет результат после каждого письма и возвращает число успешно отправленных. Отправленные повторно не выбираются.

Namespace кабинетных уведомлений: `Memorial.Api.Modules.Reading.Application`.

```csharp
public interface INotificationWriter
{
    Task NotifyUserAsync(
        MemorialDbContext db, Guid userId, string type, string title,
        string body, string url, Guid? workId, string dedupKey,
        DateTimeOffset utcNow, CancellationToken ct = default);
}
```

Он также не вызывает `SaveChangesAsync` и дедуплицирует по `(UserId, DedupKey)`.

### Индекс и процессор

Namespace: `Memorial.Api.Modules.Moderation.Application`.

```csharp
public interface IWorkVisibilityIndexRebuilder
{
    Task RebuildWorkIndexAsync(Guid workId, DateTimeOffset utcNow, CancellationToken ct = default);
}

public interface IMoratoriumExpiryProcessor
{
    Task<int> ProcessExpiredAsync(DateTimeOffset utcNow, CancellationToken ct = default);
}
```

Ребилдер вычисляет `BasePubliclyVisible`, ставит `PendingVisibilityReindex = false`, `LastVisibilityIndexAt = utcNow` и делает один `SaveChangesAsync` на scoped контексте. При внешней транзакции этот Save остаётся внутри неё и не коммитит её.

### Ledger репутации

Namespace: `Memorial.Api.Modules.Moderation.Domain`; F1b пишет через `db.Set<UserReputationLedgerEntry>()`:

```csharp
Guid Id;
Guid UserId;
string SourceKind;       // "copyright" или "moratorium"
Guid SourceRecordId;
int Delta;
bool Reversed;
string Reason;
DateTimeOffset CreatedAt;
```

Обычный мораторий не создает нарушение репутации. Подтверждение copyright-нарушения добавляет одну запись; отмена ставит `Reversed = true`, а не вставляет компенсирующий дубль.

### Audit и шифрование

`Memorial.Api.Shared.Domain.AuditEventWriter.Add(db, actorUserId, actorRole, action, targetKind, targetId, reasonCode = null, occurredAt = null)` только добавляет событие в контекст.

`Memorial.Api.Shared.Cryptography.IFieldEncryptionService` уже зарегистрирован в DI (`AesGcmFieldEncryptionService`) и предоставляет `Encrypt(plaintext, contextAad)` / `Decrypt(protectedValue, contextAad)`. В тестах `ICapturedEmailStore` получается из DI и возвращает письма через `GetEmails(string? toEmail)`.

## HTTP API

- `GET /api/v1/moderation/moratoriums` — staff, фильтры `activeOnly`, `targetType`, `targetId`, 200/400/401/403.
- `GET /api/v1/moderation/moratoriums/mine` — автор, последние 50 своих, без `internalNote`/`createdBy`.
- `GET /api/v1/moderation/moratoriums/{id:guid}` — staff, 200/404.
- `POST /api/v1/moderation/moratoriums` — staff, 201; повтор `Idempotency-Key` — 200; 400/404 для валидации/цели.
- `POST .../{id:guid}/lift`, `/extend`, `/reason` — staff, 200; пустые причины 400; extend снятого 409 `moratorium_not_active`; повтор lift идемпотентен.
- `POST .../{id:guid}/appeal` — владелец, 202; чужой 403; повтор pending возвращает тот же `appealId`.
- `GET /api/v1/moderation/moratorium-appeals` — staff, фильтр `status`.
- `POST /api/v1/moderation/moratorium-appeals/{appealId:guid}/resolve` — staff, 200/400/409; accepted снимает и переиндексирует, rejected не снимает.
- `GET /api/v1/public/memorial/memory-book` — anonymous, только approved, `Cache-Control: no-store`.
- `POST /api/v1/memorial/memory-book` — confirmed email, 202; текст 10..2000, иначе 400 `invalid_memory_book_text`; honeypot не меняет ответ.
- Staff `GET /api/v1/moderation/memory-book`, `POST .../{id:guid}/approve`, `/reject`, `/return-to-pending`; DELETE отсутствует.
- `GET /api/v1/moderation/reputation/{userId:guid}` и `GET /api/v1/moderation/metrics` — только `ModerationPolicy`.

`MoratoriumDeletionRule` возвращает `moratorium_active` при активном ограничении для не-Admin. `DeletionRuleContext.TargetId` и optional `IDeletionGuard.CheckDeleteAsync(..., targetId)` позволяют различать часть и работу; модератор по-прежнему получает 403 на delete независимо от моратория.

## Проверка

- `dotnet format Memorial.sln --verify-no-changes` — успешно.
- `dotnet build Memorial.sln -c Release` — 0 ошибок, 0 предупреждений.
- `dotnet test Memorial.sln -c Release --no-build` — **245 passed, 0 failed, 0 skipped**, из них 41 новый F1a-тест.
- Миграция применена к `memorial_dev`; `has-pending-model-changes` — «No changes».

Copyright, `LegalHold`, `CaseTarget` и их таблицы намеренно не реализованы в F1a.
