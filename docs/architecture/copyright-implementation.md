# Реализация copyright и LegalHold (F1b)

## Границы и модель

Backend F1b находится в модуле Moderation. Доменные типы и enums: `Memorial.Api.Modules.Moderation.Domain.Copyright`; контракты и сервисы: `Memorial.Api.Modules.Moderation.Application.Copyright`; HTTP API: `Memorial.Api.Modules.Moderation.Api`; EF-конфигурации: `Memorial.Api.Modules.Moderation.Infrastructure`.

Единственная миграция — `20261231142900_AddCopyrightAndLegalHold`. Она создаёт `copyright_case`, `case_party`, `claimed_work`, `case_target`, `evidence_item`, `case_declaration`, `counter_notice`, `legal_hold`, `court_action`, `case_event`, `case_message`, `case_appeal`, `confirmed_infringement_record`, `staff_command_record`. Enums хранятся читаемыми PascalCase-строками, а JSON использует camelCase.

Дочерние записи дела имеют cascade FK только на `copyright_case`; API удаления дела нет. `WorkId`, `WorkPartId`, `WorkVersionId` и `LinkedMoratoriumId` — обычные GUID-колонки без FK на контент. Поэтому hard delete книги не падает на ограничении и не стирает цель, доказательства или журнал жалобы.

`CaseTarget.TargetType` явно различает `work` и `part`; `TargetId` канонически равен соответственно `WorkId` или `WorkPartId`. Снимок сериализованных блоков публичной версии и его SHA-256 хранятся в БД, но в сторонние DTO попадает только хэш. Полный снимок доступен LegalReviewer/Admin отдельным audited endpoint.

## Контакты, токены и модель раскрытия

`CaseParty` хранит email, телефон и адрес через `IFieldEncryptionService`. Для всех операций используется один AAD-хелпер `CopyrightIntakeService.PartyFieldAad`: `caseparty|{partyId}|{field}`, где `{field}` — `email`, `phone` или `address`. Контакт counter-notice шифруется с AAD `counterNotice|{counterNoticeId}|contact`. Расшифровка claimant-контактов выполняется только на staff `/contacts` и сопровождается audit event; значения не пишутся в логи, сторонние DTO или уведомления другой стороне.

Для поиска предыдущих abuse-флагов используется `Memorial.Api.Shared.Cryptography.ILookupHashService` и singleton `HmacLookupHashService`. Метод `ComputeEmailHash` нормализует `Trim().ToLowerInvariant()` и вычисляет HMAC-SHA-256. Ключ берётся из `Crypto:LocalKekBase64`; при его локальном отсутствии создаётся случайный 32-байтовый ключ на время процесса. Blind index позволяет связать жалобы одного адреса без открытого email в индексе, но раскрывает факт совпадения нормализованных адресов и число связанных дел тому, кто имеет доступ к БД. Он не заменяет шифрование контакта и не является публичным идентификатором.

Access и email-confirmation токены содержат 32 случайных байта в base64url. В БД сохраняются только SHA-256-хэши; сырой access token отсутствует в ответе подачи и приходит только в outbox-письме. Авторские author-only действия требуют cookie владельца, claimant token их не заменяет.

## Подача и приватные доказательства

Подача анонимна, требует XSRF и возвращает ровно `202`. Номер `CR-` + 20 hex символов не является GUID. URL цели разбирается только как Memorial `/works/...` или `/read/...`; видимость проверяется через `PublicVisibility`, поэтому нельзя получить снимок черновика. Публичный `Idempotency-Key` возвращает прежний номер без дубля целей и outbox.

Evidence поддерживает PNG/JPEG/WebP (сигнатура + чтение `MagickImageInfo`), PDF (сигнатура) и валидный UTF-8 TXT. SHA-256 вычисляется по реальным байтам. Сначала файл загружается в приватное `IObjectStorage`, затем вставляется запись БД; ошибка хранилища даёт `503 media_storage_unavailable` без полузаписанной строки. Скачивание всегда attachment + `nosniff` + `private, no-store`. Чужой непереданный файл недоступен; staff share меняет доступ и пишет событие только при переходе `false → true`.

`scanStatus = formatChecked` честно описывает выполненную проверку. Внешний антивирусный движок не подключался; антивирусного статуса «clean» система не выдаёт.

## Staff-команды

`CopyrightCommandExecutor` — единая реализация optimistic concurrency и идемпотентности. Для workflow, restriction, counter-notice review, court actions, confirm-infringement, abuse flag и resolve appeal:

1. Проверяется `Idempotency-Key` (иначе `400 idempotency_key_required`).
2. SHA-256 считается от сериализации типизированного request в общих `CopyrightJson.Options`.
3. В транзакции ищется `(UserId, IdempotencyKey)` в `staff_command_record`. Совпавшие case/request возвращают сохранённый `CopyrightCaseStaffDto` до проверки версии; другое тело или дело даёт `409 idempotency_payload_mismatch`.
4. Несовпавший `expectedVersion` даёт `409 version_conflict`.
5. Бизнес-операция, ограничения, audit, внутренние уведомления и outbox выполняются на одном scoped `MemorialDbContext`. После успеха версия увеличивается ровно один раз, DTO перечитывается `AsNoTracking`, сохраняется response JSON и только затем делается единственный commit. Ошибка откатывает все промежуточные сохранения внутри транзакции.

Сообщения сторон и staff share намеренно не меняют `Version`; сообщения не требуют command key. `GET /appeals` возвращает плоский массив. Апелляцию на решение исходного reviewer разрешается рассматривать только другому LegalReviewer/Admin (`409 different_reviewer_required`). Accepted appeal снимает ограничения и LegalHold только своего дела и реверсирует infringement/ledger, независимые удержания других дел сохраняются.

## Видимость и удаление

`PublicVisibility.BasePubliclyVisible` теперь исключает активный work `LegalHold` и work `CaseTarget.Action` в `TemporarilyDisabled`/`Disabled`. `PubliclyVisibleParts` аналогично исключает part-ограничения, а родительская work-проекция закрывает все части скрытой книги. Каталог, поиск, detail, home, related, sitemap, RSS, reader, библиотека и media наследуют эти SQL-предикаты.

`WorkVisibilityIndexRebuilder` использует тот же `BasePubliclyVisible`, поэтому истечение одного моратория не может вернуть `IsSearchIndexVisible`, пока остаётся LegalHold, другой мораторий или блок другого дела. Restore, accepted appeal, clear LegalHold и reinstatement processor перестраивают затронутые работы в текущей транзакции.

`CopyrightAndLegalHoldDeletionRule` (`Memorial.Api.Modules.Publishing.Application`) возвращает `legal_hold_active` при активном удержании цели или родительской книги для всех акторов. Блокирующий `CaseTarget` даёт `copyright_restriction_active` для не-Admin. Модератор по-прежнему отсекается базовой авторизацией delete.

## Counter-notice и maintenance

`BusinessCalendar.AddBusinessDays` сохраняет UTC-время и пропускает субботу/воскресенье. DMCA forward устанавливает earliest = +10 и latest = +14 рабочих дней; general-профиль не получает этих дат. Повторный forward запрещён, чтобы не перезапускать окно. Активный `CourtAction` блокирует процессор; clear сохраняет историю и позволяет обработать запись повторно.

Публичный интерфейс `Memorial.Api.Modules.Moderation.Application.Copyright.ICopyrightReinstatementProcessor`:

```csharp
Task<int> ProcessDueReinstatementsAsync(
    DateTimeOffset utcNow,
    CancellationToken ct = default);
```

Каждое дело обрабатывается в отдельной транзакции. Процессор снимает `CaseTarget.Action` и только связанные с делом моратории, с системным history actor `null`, но никогда не снимает LegalHold. После перестроения индекса он проверяет фактическую видимость каждой work/part цели. Полная видимость даёт `Completed`, `Reinstated`, `Closed`; независимый блок оставляет `ReinstatementScheduled`, чтобы следующий запуск после снятия блока завершил процесс. Возвращается число записей, доведённых до `Completed`; фоновый проход не меняет `Version`.

`Memorial.Api.Infrastructure.Maintenance.MaintenanceBackgroundService` после стартовой паузы раз в минуту создаёт scope и последовательно вызывает `IMoratoriumExpiryProcessor`, `ICopyrightReinstatementProcessor`, `INotificationOutboxProcessor`. Каждый шаг изолирован по ошибкам и логирует только тип исключения. Hosted service регистрируется только вне `Testing`.

## Проверка

53 новых F1b-теста в четырёх файлах `Copyright*Tests.cs` работают на реальном PostgreSQL; evidence использует `MediaApiFactory` и `FakeObjectStorage`. Матрица соответствия: `docs/security/copyright-moderation-test-matrix.md`.
