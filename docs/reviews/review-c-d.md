# Ревью 1 фаз 4–5: интеграция C# ↔ Angular, безопасность и исправления

Дата проверки: 2026-12-31.

## Итог

Проверены реальные контракты Auth/Account/Studio/Media/Moderation/Public, политики удаления и медиа, Angular-сервисы и страницы фаз 4–5. Основные имена JSON-полей, camelCase enum, HTTP-методы и вложенные маршруты совпали. `ProblemDetails.Extensions["code"]` фактически сериализуется как `code` в корне JSON.

Исправлено **5 production-дефектов: 3 High, 2 Medium; Critical не найдено**. Отдельно закрыт значительный пробел регрессионного покрытия: добавлены HTTP-проверки точными телами Angular, негативные сценарии токенов, платного/чернового доступа и медиа. Backend вырос со 150 до 162 tests, frontend — с 63 до 69 tests.

## High

### H1. Повтор любого HTTP 400 мог дважды выполнить unsafe-запрос

- **Файлы:** `web/src/app/core/studio/studio-api.service.ts:257`, `src/Memorial.Api/Infrastructure/Security/ApiAntiforgeryMiddleware.cs:41`.
- **Проявление:** `withXsrf()` повторял POST/PUT после любого 400. Например, неверное `exactTitle` при hard delete увеличивало `FailedAttempts` дважды; другие бизнес-ошибки также вызывали нежелательный повтор.
- **Исправление:** middleware возвращает машинный `code: "antiforgery_validation_failed"`; Angular очищает XSRF-кэш и повторяет запрос только для этого кода и только один раз. Бизнес-400 возвращается вызывающему коду без повтора.
- **Тесты:** `web/src/app/core/studio/studio-api.service.spec.ts` — antiforgery retry и отдельный regression на отсутствие retry для `duplicate_block_id`; `tests/Memorial.Tests/FrontendContractAlignmentTests.cs:500` — реальные 400 без XSRF с кодом и отсутствием side effects.

### H2. Байты изображений оставались публичными после soft delete работы

- **Файл:** `src/Memorial.Api/Modules/Media/Api/MediaController.cs:218-281`.
- **Проявление:** после approve гость получал `/api/v1/media/{assetId}/file` со статусом 200; после soft delete работы тот же гость всё ещё получал 200 вместо исчезновения скрытого контента из API.
- **Исправление:** для не-owner/non-admin добавлена проверка текущих ссылок `WorkVersionMedia`/`CoverMediaId`. Гостевой доступ сохраняется при наличии видимой публичной ссылки через центральные `PubliclyReadable`/`PubliclyVisible`; иначе 404. Общие изображения продолжают работать, пока есть видимая ссылка; unattached public asset не сломан. Владелец/admin сохраняют доступ.
- **Тест:** `tests/Memorial.Tests/MediaSecurityTests.cs:223` — фактическая последовательность approve→guest 200→soft delete→guest 404/owner 200→restore→guest 200. Полный media suite: 22 tests в составе общего прогона.

### H3. UI модерации фазы 5 был заглушкой

- **Файл:** `web/src/app/pages/moderation/moderation.page.ts:1-455`.
- **Проявление:** при готовых `StudioApiService.getModerationSubmissions/getModerationSubmission/approveSubmission/rejectSubmission` страница только показывала статический текст; модератор не мог прочитать редакцию и принять решение через UI.
- **Исправление:** реализованы session/role states, очередь, детали всех неудалённых частей и поданных блоков, безопасный текстовый рендер, approve `{ note }`, reject `{ reason }`, loading/error/empty/success states и responsive container layout. Маршруты не изменены; серверная авторизация остаётся обязательной.
- **Тесты:** новый `web/src/app/pages/moderation/moderation.page.spec.ts` — 4 tests: forbidden для User, queue/detail/safe text/approve, reason validation/reject, nullable empty rendering. Визуально проверены очередь и детали на 1440×900 и 390×844: длинные русские строки не обрезаются, mobile раскладка одноколоночная.

## Medium

### M1. Common-password list обходился пробелами по краям

- **Файл:** `src/Memorial.Api/Modules/Identity/Infrastructure/CommonPasswordValidator.cs:49`.
- **Проявление:** `"  password1234567  "` проходил регистрацию со статусом 202, хотя базовый пароль есть в common-list.
- **Исправление:** common-list сравнивается с `password.Trim()`; сам пароль для хэширования не изменяется. Ограничения длины и уникальных символов сохранены.
- **Тест:** `tests/Memorial.Tests/FrontendContractAlignmentTests.cs:474` — padded common password получает 400; там же numeric/hex loopback URL отклоняются.

### M2. `isPrivate=true` для external media игнорировался при redirect

- **Файл:** `src/Memorial.Api/Modules/Media/Api/MediaController.cs:214-231`.
- **Проявление:** ветка `ExternalHttps` выполняла redirect до private/owner проверки, поэтому гость мог получить redirect даже после установки `isPrivate=true`.
- **Исправление:** private/visibility authorization выполняется до external redirect: гость получает 401, чужой пользователь — 403.
- **Тест:** `tests/Memorial.Tests/MediaSecurityTests.cs:173` — после `visibility { isPrivate: true }` гость получает 401 вместо 302.

## Усиление регрессионного контура (не выдаётся за отдельные production-баги)

Новый `tests/Memorial.Tests/FrontendContractAlignmentTests.cs` использует реальные PostgreSQL, `MediaApiFactory`, `ApiClient`, `JsonDocument` и точные URL/методы/JSON Angular:

- `:25` — register→captured email→confirm→unconfirmed/login `code`→session→me, поля и типы AccountDto;
- `:102` — work→part→managed image complete→draft→review→moderator queue/detail/approve→public old/new revisions→draft-only part exclusion→part soft delete/restore→rename→reauth→hard delete→410 current/historical slugs→idempotent repeat→fake S3 cleanup;
- `:380` — confirmation token bound к `UserId`/`TargetKind`/`TargetId`, чужой reauth и `mfa` purpose запрещены;
- `:448` — approved Paid отдаёт metadata, но не полный текст гостю;
- `:474` — padded common password и `https://2130706433/`, `https://0x7f000001/`;
- `:500` — register/login/studio/media без XSRF не выполняют действие и получают идентифицируемый 400.

Дополнительно:

- `tests/Memorial.Tests/DeletionPolicyTests.cs:55` — Moderator 403 для work/part, soft/hard delete и обоих preview mode; `:260` — фактическое `AuthOneTimeToken.ConsumedAt` после reauth delete.
- `tests/Memorial.Tests/MediaSecurityTests.cs:72` — WebP выше dimension limit отклоняется и не становится Ready.
- `tests/Memorial.Tests/AuthSecurityTests.cs:102` — 3 cases malformed/foreign hash не проходят Argon2id verification; PBKDF2-fallback отсутствует.
- `web/src/app/pages/studio-editor/studio-editor.page.spec.ts` — новый race test доказывает, что ответ старого autosave не затирает более свежий ввод, а последний snapshot ставится в очередь. Сам механизм защиты уже присутствовал; production-код редактора не менялся.
- Существующие тесты также подтверждают стабильный `/api/v1/media/{id}/file` вместо expiring presign, EXIF cleanup, real S3 refcount/outbox retry, historical/current 410, отсутствие public rejection/delete internals.

## Фактическая верификация

Координатор повторно проверил текущее дерево в 15:20:

| Проверка | Результат |
|---|---|
| `dotnet format Memorial.sln` и `--verify-no-changes` | Успешно |
| `dotnet build Memorial.sln -c Release` | **0 errors, 0 warnings** |
| `dotnet test Memorial.sln -c Release --no-build` | **162 passed, 0 failed, 0 skipped** |
| `npm run test:ci` (portable Node) | **23 files, 69 passed, 0 failed** |
| `npm run build` | Browser + SSR успешно, без ошибок |
| `dotnet list Memorial.sln package --vulnerable --include-transitive` | Уязвимых пакетов в Memorial.Api/Memorial.Tests не найдено |

### Живой Release HTTP smoke

Выполнен отдельный Node-скрипт против реального Release `Memorial.Api.dll` на `http://127.0.0.1:5084`, Development helpers и PostgreSQL `memorial_dev`; cookie/XSRF jars автора, модератора и гостя были раздельными.

**Финальный результат: 30/30 шагов passed**, `LIVE_SMOKE_OK steps=30`, workId `8719daba-21bb-4c22-8b52-7ca9ec06867b`:

- health→register author/moderator→captured email confirm→dev role grant→login/session/me;
- create work/part→exact Angular draft→submit-review→queue/detail→approve;
- guest work/part 200 и отсутствие internal fields;
- soft delete→public 404→sitemap exclusion→restore→public 200;
- rename→historical slug canonical metadata→hard preview→reauthToken→hard delete;
- current и historical slug **410**→repeat `alreadyDeleted`→sitemap exclusion.

Два промежуточных failure относились к временному smoke-скрипту (XML был распарсен как JSON; rename совпал с автогенерированным slug), а не к API; после исправления скрипта финальный полный прогон прошёл 30/30. Повторный smoke по последнему запросу координатора не требовался и не выполнялся.

Browser approve в дополнительном визуальном стенде не засчитан: временный proxy некорректно передавал `Set-Cookie` и получил antiforgery 400 до выполнения действия. Серверный approve подтверждён живым 30-step smoke, UI approve/reject — Vitest. Desktop/mobile rendering проверен фактически. Все временные API/web процессы остановлены; порт 5084 и web-порты свободны, временные scripts/proxy удалены.

## Точные точки расширения для фазы 6 (Library/Reader)

### `libraryEntries` impact и hard-delete cleanup

Сейчас `LibraryEntry` в коде нет. В `src/Memorial.Api/Modules/Publishing/Api/DeletionController.cs:187-190` для обоих `mode: soft|hard` создаётся:

```csharp
new DeletionImpactDto(partIds.Count, versionIds.Count, imageIds.Count, 0, 0)
```

Четвёртый аргумент — `comments = 0`, пятый — `libraryEntries = 0`. После появления сущности пятый нуль нужно заменить реальным `Count` по `WorkId` (для part — по `part.WorkId`), чтобы preview показывал фактический impact.

Hard delete выполняется в `deleteTransaction` (`DeletionController.cs:281-349`): собираются `partIds`, `versionIds`, media candidates; для work добавляются tombstones текущего и всех старых slug; затем `db.Remove(work)` либо `db.Remove(part)` и первый `SaveChangesAsync` (`:319`). Текущие FK дают cascades:

- `Work` → `WorkPart` → `WorkVersion` → `WorkVersionMedia`;
- `Work` → `WorkSlugHistory`;
- orphan `MediaAsset` удаляется явно только после пересчёта оставшихся `WorkVersionMedia` и `CoverMediaId`; managed S3 получает `StorageCleanupTask`, затем второй `SaveChangesAsync` и commit.

**Cleanup `LibraryEntry` следует добавить в эту же `deleteTransaction` до commit**, с удалением записей целевого work (или обоснованным ограничением доступа купленного текста), и отдельным интеграционным тестом count/impact + физического удаления. Не использовать `IDeletionRule` для самого cleanup: интерфейс только возвращает denial code. `comments` остаётся честным 0 до появления модели комментариев.

### Поля доступа/защиты текста

`src/Memorial.Api/Modules/Catalog/Domain/Work.cs` уже содержит:

- `AccessModel AccessModel` — `Free | Paid | MetadataOnly`, JSON `free|paid|metadataOnly`;
- `bool AnonymousAccessAllowed`;
- `bool HasPublicText`;
- `RightsStatus RightsStatus`;
- `bool RestrictCopying`;
- `Guid? CoverMediaId`, `bool HasSoldCopies`.

`RestrictCopying=true` разрешён только при `AccessModel.Paid` в Create/Update Studio (`StudioController.cs:60-63,191-195`). При approve `AnonymousAccessAllowed = (AccessModel == Free)`; public text дополнительно требует `HasPublicText` и `RightsStatus.Confirmed`. Для paid читалки фазы 6 нельзя полагаться только на UI: нужен авторизованный endpoint с проверкой права на конкретную версию. Случайный `DeliveryId` ещё не реализован и не должен содержать GUID/PII в DOM.

## Точные точки расширения для фазы 7 (моратории/LegalHold/copyright)

### `IDeletionRule` и регистрация

Файл `src/Memorial.Api/Modules/Publishing/Application/DeletionGuard.cs:5-14`:

```csharp
public sealed record DeletionRuleContext(
    StudioActor Actor,
    Work Work,
    string TargetKind,
    string Mode);

public interface IDeletionRule
{
    Task<string?> CheckAsync(
        DeletionRuleContext context,
        CancellationToken cancellationToken = default);
}
```

Вернуть `null` для разрешения либо стабильный denial code, например `active_moratorium`/`legal_hold`. `DeletionGuard` сначала проверяет ownership, затем вызывает все `IEnumerable<IDeletionRule>` (`DeletionGuard.cs:31-50`). Он применяется при soft delete, обоих preview, hard delete и повторно после hard-delete intent.

Регистрация — `src/Memorial.Api/Program.cs:270-273`:

```csharp
builder.Services.AddScoped<IDeletionGuard, DeletionGuard>();
builder.Services.AddScoped<IDeletionRule, ActiveReviewDeletionRule>();
builder.Services.AddScoped<IDeletionRule, SoldCopiesDeletionRule>();
builder.Services.AddScoped<IDeletionRule, MoratoriumLegalHoldDeletionRule>(); // фаза 7
```

Для немедленного скрытия использовать единый контур `src/Memorial.Api/Modules/Catalog/Application/PublicVisibility.cs`: `PubliclyVisible`, `PubliclyVisibleParts`, `PubliclyReadable` и их boolean-проекции. Там уже отмечены места для `Moratorium`/`LegalHold`. Media `/file` после исправления H2 также использует эти queryable-проекции, поэтому центральные ограничения распространятся и на публичные байты.

### Audit

`src/Memorial.Api/Shared/Domain/AuditEventWriter.cs:7-15`:

```csharp
public static AuditEvent Add(
    MemorialDbContext db,
    Guid? actorUserId,
    string actorRole,
    string action,
    string targetKind,
    Guid targetId,
    string? reasonCode = null,
    DateTimeOffset? occurredAt = null)
```

Метод только добавляет `AuditEvent` в DbContext; `SaveChangesAsync` выполняет вызывающая операция в её транзакции. Не записывать удаляемый текст/название или приватные доказательства в `ReasonCode`; использовать устойчивый код и отдельное защищённое хранилище деталей.

## Media test seam для следующих фаз

`src/Memorial.Api/Modules/Media/Application/IObjectStorage.cs:16-19`:

```csharp
Task<byte[]?> ReadBytesAsync(
    string key,
    long maxBytes,
    CancellationToken cancellationToken = default);
```

Интерфейс также содержит `CreateUploadUrlAsync`, `CreateDownloadUrlAsync`, `DeleteAsync`, `GetMetadataAsync`, `ExistsAsync`, `UploadStreamAsync`, `GetPublicUrl`.

`tests/Memorial.Tests/MediaApiFactory.cs` заменяет singleton через `services.Replace(ServiceDescriptor.Singleton<IObjectStorage>(Fake))`. `FakeObjectStorage` предоставляет `Objects`, `Put(key, bytes)`, `FailNextDelete(key)` и реализацию чтения с `maxBytes+1`. Для cleanup вызывать scoped `IStorageCleanupProcessor.ProcessPendingAsync(int batchSize, CancellationToken)` напрямую; hosted service не регистрируется в `Testing` (`Program.cs:264-268`).

## Оставшиеся риски / вне области Ревью 1

- `LibraryEntry`, моратории, LegalHold, copyright workflow и reader sync относятся к фазам 6–7; их production-реализация не заявлялась и здесь не проверялась.
- S3 проверен через `FakeObjectStorage`, включая фактическое исчезновение объекта и retry; реальный внешний S3 endpoint не вызывался.
- Production обязан внешне задать HTTPS, `Security:CookieSecurePolicy=Always`, постоянный Data Protection key ring, S3/KMS/SMTP настройки. Локальные документированные HTTP defaults не изменялись.
- Не выполнялись git add/commit/push.
