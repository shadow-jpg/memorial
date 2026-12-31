# Ревью 2 — фазы 6 и 7 (E/F)

Дата: 2026-12-31. Проверялись реальные C# records/контроллеры против Angular-сервисов и шаблонов, логика читалки, синхронизации, видимости, MFA, мораториев и copyright. Эталонные контракты, `AGENTS.md`, `README.md`, `docs/phases.md` и seed-биография не изменялись.

## Итог

Исходная база была зелёной: backend **298/298**, frontend **177/177**. Найден и исправлен один High-дефект безопасности сессии и один Low-рассинхрон TS-типа; отдельно исправлена поддержка MFA enrollment в test helper для LegalReviewer без Admin. Добавлено **7 backend** и **2 frontend** регрессионных теста. Финально: backend **305/305**, frontend **179/179**, живой Kestrel + Angular SSR smoke **64/64**.

## Findings

### High — `RequireMfa` принимал аккаунт с MFA без доказательства MFA в текущей сессии

- **Место:** `src/Memorial.Api/Modules/Identity/Application/RequireMfa.cs`, `AuthSessionService.cs`, `AppUserClaimsPrincipalFactory.cs`, `SessionIdAccessor.cs`; `src/Memorial.Api/Modules/Identity/Api/AuthController.cs`.
- **Проявление:** обработчик проверял `user.TwoFactorEnabled`, но не способ входа текущей cookie. Cookie, выпущенная до включения MFA, проходила `RequireMfa`, хотя пользователь не подтверждал второй фактор в этой сессии. Тот же обработчик используется privileged policies.
- **Исправление:** добавлен серверный claim `mfa_verified`. Он выставляется только при создании сессии после TOTP/recovery или privileged MFA enrollment. При включении MFA из существующей сессии cookie обновляется после проверенного TOTP через `RefreshSignInAsync`, без создания лишней `UserSession`. Пользователи без MFA и без privileged role сохраняют прежнее поведение. Старые privileged/MFA-сессии без claim получают 403 и должны войти заново.
- **Регрессионный тест:** `tests/Memorial.Tests/AuthSecurityTests.cs` — `PasswordOnlySessionIssuedBeforeMfaEnrollmentCannotUseMfaProtectedApi`; проходит. Полный набор подтверждает, что обычное включение/отключение MFA и privileged enrollment не сломаны.
- **Живое подтверждение:** изолированный LegalReviewer прошёл registration → role grant → password login → `mfaSetupRequired` → TOTP enable → cookie, затем успешно выполнил staff restriction и counter-notice forward.

### Low — `ReadingProgressDto.overallProgress` был необязательным в JSON, но обязательным `number` в TS

- **Место:** backend `src/Memorial.Api/Modules/Reading/Application/ReadingContracts.cs`; frontend `web/src/app/core/reader/reader.models.ts`.
- **Проявление:** при наличии `UserPartProgress` без текущей `UserReadingPosition` backend сериализует `overallProgress: null`; TS объявлял `number`, что создавало ложную гарантию для дальнейших вычислений.
- **Исправление:** TS-тип изменён на `number | null`.
- **Тесты:** `tests/Memorial.Tests/ReaderContractAlignmentTests.cs` — `OneHundredFakeBlockIdsCannotCreateVisitsOrCompletionAndDuplicateActivityCountsOnce` проверяет фактический `JsonValueKind.Null`; `web/src/app/core/reader/reader-api.service.spec.ts` — `accepts a null overall progress when only part progress exists`; оба проходят.

### Low / test infrastructure — LegalReviewer без Admin не мог быть создан helper'ом с MFA

- **Место:** `tests/Memorial.Tests/D1TestHelper.cs`.
- **Проявление:** helper запускал MFA enrollment только при наличии `Admin`, хотя `LegalReviewer` тоже входит в `MemorialRoles.RequiresMfa`. Поэтому прежние copyright-тесты использовали пару `LegalReviewer + Admin` и не проверяли изолированную роль.
- **Исправление:** условие заменено на `roles.Any(MemorialRoles.RequiresMfa)`.
- **Тест:** `tests/Memorial.Tests/ModerationCopyrightContractAlignmentTests.cs` — `IsolatedLegalReviewerCanRunAngularRestrictionCommandsButModeratorCannot`; роль Admin в ответе аккаунта явно отсутствует, команды возвращают 200, Moderator получает 403.

Других подтверждённых production-дефектов контрактов в проверенных стыках не найдено. Ошибки первых прогонов новых тестов относились к самим тестам (`ValueKind` и порядок токенов `Cache-Control`) и были исправлены без изменения приложения.

## Сверка Frontend ↔ Backend

| Стык | Фактически проверено | Статус |
|---|---|---|
| Reader bootstrap/content | URL, `ReaderWorkDto`, `ReaderPartContentDto`, preview/paid flags, `restrictCopying`, `deliveryToken`, blocks, private/no-store | Совпадает |
| Reading sync | `{ commands }`, все locator-поля, `{ results }`, `commandId/workId/applied/position/reason`, timestamps/revision, `positions`, `progress` | Совпадает; nullable TS-тип исправлен |
| Activity | `{ intervals }`, accepted/rejected/duplicate counts, дубли в одном пакете, дневной cap | Совпадает |
| Library | PUT nullable shelf/favorite, POST remove `{}`, subscriptions, notifications/read, `work:null`, history/items | Совпадает |
| ReaderSyncService | Читает именно серверные `results`/`position`; свежая локальная позиция не перезаписывается старой | Совпадает; существующие Vitest подтверждены |
| Моратории | create 201/replay 200, lift/extend/reason, 202 appeal, `history[].note`, `AuthorMoratoriumDto` без internalNote/createdBy, root `code` | Совпадает |
| Memory book | 202 submit, `{ items }` для public/staff, approve/reject/return-to-pending, премодерация | Совпадает |
| Metrics/reputation | Все 11 полей metrics и 5 полей reputation, nullable metric values | Совпадает |
| Copyright public | 202 create, confirm-email, view, messages, counter-notice, appeals, `X-Case-Access-Token`, enum camelCase | Совпадает |
| Copyright evidence | Точный multipart key `file`, 201, `scanStatus`, `sharedWithOtherParty`, download attachment/no-store, отсутствие `storageKey` | Совпадает |
| Copyright staff | `{ items,total,page,pageSize }`, полный staff DTO от команд/resolve, плоский `GET /appeals`, `targetType`, 9 полей LegalHold с `liftReason` | Совпадает |
| Ошибки/XSRF | Корневой `code`, `antiforgery_validation_failed`, один retry со свежим token и сохранением `Idempotency-Key` | Совпадает |

## Проверки по проектным Skills

### `memorial-reader-e2e`

- Проверен основной якорь `WorkVersionId + WorkPartId + BlockId + CharacterOffset`; `OverallProgress` не участвует в конфликте. Существующие тесты backward/cross-device подтверждены полным прогоном.
- `findContextOffset` уже ищет prefix+suffix по всем вхождениям; Vitest с повторяющимся контекстом проходит. `routeOperation`/`restoreOperation` отсекают устаревшие загрузки и восстановления; отдельный тест переключения части проходит.
- Новый тест отправляет **100 фиктивных blockId**: `UserBlockVisit` остаётся 0, `VisitedTextBlocks` 0, `UserWorkCompletion` не создаётся. Чужие part/version отклоняются существующим тестом.
- Дубли `intervalId` в одном пакете засчитываются один раз. Существующий пакет из 100 интервалов подтверждает cap 57600 секунд; `SaveChanges` в цикле учитывает ранее принятые интервалы пакета.
- Библиотека использует `@if (item.work; as work)` / `@if (entry.work; as work)`; голого `item.work.title` нет. Новый реальный JSON-тест проверяет `work:null` и отсутствие скрытого title.
- Платный текст не попадает в 403-ответ; существующие paid/SSR/SEO тесты зелёные. Free/preview не получают overlay/token; paid full content получает 256-бит random token, в БД только SHA-256.

### `memorial-authz-moderation-test`

- Изолированный LegalReviewer (без Admin) реально выполняет `temporaryMoratorium` и `legalHold`; Moderator получает 403 на list/contacts/restriction. Существующая матрица delete подтверждена полным прогоном.
- Автор получает 403 на lift; `/mine` не содержит internalNote/createdBy. Проверены 11 часов → 400 `moratorium_duration_out_of_range`, 48 часов, продление и history note/old/new dates.
- Независимый LegalHold не снимается accepted appeal; восстановление блокируется активным hold, вторым делом и CourtAction. Counter-notice использует 10–14 рабочих дней только для DMCA.
- `AnonymousComplaintCannotCapturePrivateDraftSnapshot` подтверждает 404 `target_not_found`, отсутствие строки `case_target` и секретного текста в snapshot; privacy/idempotency/outbox тесты также проходят. Неверный access token даёт 403 и не открывает дело даже при наличии других cookie.

### `memorial-invariants-review`

- `BasePubliclyVisible` и `PubliclyVisibleParts` содержат SQL-проверки moratorium/LegalHold/CaseTarget, а `PubliclyVisible` дополнительно требует `IsSearchIndexVisible`; каталог/related/SEO используют общий предикат.
- `PublicContentSeeder` пропускает существующие work/part и не перезаписывает флаги видимости при рестарте. Seed-контент не изменялся.
- Живой smoke подтвердил исключение работы из SSR, каталога, sitemap и RSS при моратории и немедленное возвращение после lift.

### `memorial-media-security`

- Evidence хранится через `IObjectStorage`, не Base64/PostgreSQL; интеграционные тесты используют `MediaApiFactory`/`FakeObjectStorage` (MinIO не запускался).
- Проверены формат TXT, SHA-256 metadata, отсутствие `StorageKey` в party JSON, share-before-download, `Content-Disposition: attachment`, `nosniff`, `private, no-store`.

## Добавленные тесты

Backend:

- `tests/Memorial.Tests/ReaderContractAlignmentTests.cs` — 2 теста: точные reader/sync/library JSON и fake-block/activity/progress сценарии.
- `tests/Memorial.Tests/ModerationCopyrightContractAlignmentTests.cs` — 4 теста: isolated LegalReviewer/Moderator, party view/multipart/download, moratorium/memory-book/metrics/error codes, приватный draft без snapshot.
- `tests/Memorial.Tests/AuthSecurityTests.cs` — 1 тест старой password-only сессии.

Frontend:

- `web/src/app/core/reader/reader-api.service.spec.ts` — nullable progress.
- `web/src/app/core/moderation/unsafe-api.service.spec.ts` — refresh XSRF и сохранение command headers при одном retry.

## Фактические команды и результаты

- `dotnet format Memorial.sln` — успешно; `dotnet format Memorial.sln --verify-no-changes` — успешно.
- `dotnet build Memorial.sln -c Release --no-restore` — **0 errors, 0 warnings**.
- `dotnet test Memorial.sln -c Release --no-build` — **Passed 305, Failed 0, Skipped 0, Total 305**.
- `npm run test:ci` — **43 test files, 179 passed, 0 failed**.
- `npm run build` — browser и server/SSR bundles собраны без ошибок; `web/dist/memorial-web/server/server.mjs` создан.
- `dotnet list Memorial.sln package --vulnerable --include-transitive` — уязвимых пакетов в Memorial.Api/Memorial.Tests не найдено.
- `dotnet ef migrations has-pending-model-changes ... --configuration Release --no-build` — `No changes have been made to the model since the last migration.` Миграции не добавлялись, схема и `memorial_dev` не менялись.

## Живой HTTP + SSR smoke

Release Kestrel на 5085 и production Angular SSR на 4326; реальные cookie jar, XSRF, captured emails и `memorial_dev`. Итог: **`LIVE_SMOKE pass=64 fail=0`**.

Ключевые фактические шаги:

- SSR `/`, `/memorial`, открытая demo-часть — 200; текст доступен в HTML.
- Register 202 → confirm 200 → login 200/cookie; LegalReviewer: MFA setup/enable 200 и cookie только после TOTP.
- Create work 201, part 201, draft 200, submit 200, approve 200; новая SSR-часть 200 с marker text.
- Sync device A/B 200/`applied:true`; `GET positions` восстановил одинаковые blockId/characterOffset.
- Memory submit 202: pending отсутствует в API и SSR; approve 200: запись появилась в API и свежем SSR.
- Moratorium create 201: SSR 404, catalog/sitemap/RSS не содержат slug; `/mine` показывает ограничение без internal note. Lift 200: SSR 200, slug снова в sitemap.
- Copyright create 202 → email confirmation 200 → claimant view 200 → isolated LegalReviewer restriction 200 → SSR 404 → author counter-notice 200 → staff forward 200 → claimant видит text и даты 10/14 рабочих дней; до окна SSR остаётся 404.
- Cleanup вернул `remaining=0` для созданных work/case/memory/author/moratorium/users. Временные скрипты и логи удалены. Активных tool background tasks нет; LISTENING на 5085/4326/5080 отсутствует (после последнего smoke наблюдался только TIME_WAIT на 4326).

## Остаточные риски и рекомендации для фаз 8–9

- Не проводились нагрузочные/параллельные гонки: дневной cap и idempotency протестированы последовательно и внутри пакета, но конкурентные запросы стоит проверить под нагрузкой до начисления достижений фазы 8.
- Оффлайн-outbox и IndexedDB не покрыты сменой аккаунта A→B на одном устройстве; рекомендуется отдельный тест изоляции локальных позиций/активности пользователей.
- NVDA/VoiceOver, реальные desktop→mobile/rotation, 200% text и 320 CSS px в браузере не запускались; подтверждены только DOM/geometry unit-тесты и живой SSR.
- Живой S3/MinIO не проверялся; evidence проверен через FakeObjectStorage. `scanStatus=formatChecked` не следует выдавать за антивирусную проверку.
- Перед фазой 9 отдельно проверить CSP с Angular inline `<style>`, production proxy/cache headers и устойчивость SSR к длительным/параллельным запросам.

## Modern Web Guidance

Проверены `retry failed request` и общий `js` guide; существующие RxJS/HttpClient patterns уже соответствовали задаче, поэтому новых Web API или дополнительных fallback'ов не применялось.
