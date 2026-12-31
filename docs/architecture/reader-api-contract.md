# Контракт API фазы 6 (Читалка, позиции чтения, синхронизация, библиотека, активность) — зафиксирован координатором

JSON camelCase, enum строками camelCase. Unsafe-запросы `/api` требуют XSRF (`GET /api/v1/auth/antiforgery` → header `X-XSRF-TOKEN`). Все приватные/персональные ответы (`/api/v1/reading/*`, `/api/v1/library/*`, закрытый контент читалки) должны иметь `Cache-Control: private, no-store` (сервер ставит заголовок, исключающий общий CDN кэш!).

## Существующие модели и точки интеграции

- Чтение публичных бесплатных текстов уже идёт через публичный контроллер фазы 3. В модели `Work` уже есть `RestrictCopying` (разрешён только для `AccessModel.Paid`), `AccessModel` (`Free`/`Paid`/`MetadataOnly`), `AnonymousAccessAllowed`, `HasPublicText`, `IsMemorial`. В `WorkPart` есть `IsPreview` (бесплатный фрагмент).
- Удаление: `DeletionController.cs` сейчас ставит `libraryEntries` в `new DeletionImpactDto(..., 0, 0)` (проверь реальный файл — ревьюер указал строку ~189 и deleteTransaction ~281). Фаза 6 ОБЯЗАНА: (a) считать реальное `CountAsync` `LibraryEntry` по `WorkId` в impact (для части — число библиотечных записей всей книги или 0 — зафиксируй: для части считать записи, связанные с частью? `LibraryEntry` привязана к `WorkId`, поэтому для части покажи число библиотечных записей родительской книги или 0 — лучше `0` для части с понятным label в UI «Записей библиотеки книги» нет, просто передай реальное количество по `WorkId` части и задокументируй); (b) при hard delete книги удалять связанные `LibraryEntry` и `UserReadingPosition`/`UserWorkCompletion` строки (если FK `ON DELETE CASCADE` на `Work` настроен — проверь, что EF/SQL реально удаляет их при hard delete, и тест проверяет отсутствие сирот после hard delete и `libraryEntries` точное число в preview!). Позиции чтения при SOFT delete сохраняются (restore сохраняет позиции чтения — инвариант AGENTS!).

## 1. Reader bootstrap и чтение контента (`/api/v1/reader`, `[AllowAnonymous]` контроллер с проверками внутри)

### `GET /api/v1/reader/works/{workId}` → **200** `ReaderWorkDto`
- Если работы нет, она `DeletedAt != null`, не публична (`PublicVisibility.PubliclyVisible` — используется `Status/ModerationStatus/DeletedAt/PublishedAt` и ограничения фазы 7): вернуть **404** для гостей и чужих авторов. (Владелец/Admin могут открыть свою опубликованную работу в студии; в читалке показываем публичные работы — для простоты строго `PublicMetadata`, чтобы читалка не утекала черновиками!)
- Для публичной работы (`200`):
  - `parts` — публично видимые части (не удалённые, с `CurrentPublishedVersionId`, отсортированные по `order`) + поля доступности. Для `Paid` книги в TOC можно включать также неопубликованные? Нет — только публично видимые опубликованные части, у каждой `accessible` (гостю — только `IsPreview == true` или работа `Free` с публичным текстом; авторизованному с правом полного чтения — все `true`).
  - Если `AccessModel == MetadataOnly` → вернуть **200** с `parts: []`, `canReadFullText: false`, `defaultPartId: null` (фронт покажет бейдж библиографической карточки и ссылку на `/works/{slug}` вместо пустой читалки).
- `ReaderWorkDto`:
  ```ts
  interface ReaderWorkDto {
    workId: string; workSlug: string; title: string; authorName: string;
    accessModel: 'free'|'paid'|'metadataOnly';
    isMemorial: boolean; isAuthenticated: boolean;
    canReadFullText: boolean;      // true для Free открытого текста, владельца, Admin или владельца UserWorkAccess (купившего)
    parts: Array<{ id: string; slug: string; title: string; order: number; hasPublicText: boolean; accessible: boolean }>;
    defaultPartId: string | null;  // первая доступная часть (предпочтительно первая не preview для читающего, иначе первая accessible)
  }
  ```

### `GET /api/v1/reader/works/{workId}/parts/{partId}/content` → **200** `ReaderPartContentDto`
- `partId` — Guid `WorkPart.Id` (если передан не-Guid slug — можно поддержать и поиск по slug внутри работы для удобства, но стандарт — Guid). Работа должна быть публична по `PublicMetadata` (`PublicVisibility`), часть `DeletedAt == null` и иметь валидную `CurrentPublishedVersionId` (принадлежащую этой части и работе) — иначе **404** (проверяется на каждый запрос: мораторий/soft delete/LegalHold сразу 404!).
- Право чтения полного текста конкретной части: `AccessModel == Free` (публичный текст с `RightsStatus == Confirmed`, `HasPublicText`, `AnonymousAccessAllowed`) ИЛИ `part.IsPreview == true` (бесплатный фрагмент) ИЛИ владелец работы (`OwnerUserId == currentUser`) / `Admin` ИЛИ для `Paid` — наличие записи доступа `UserWorkAccess` `(UserId, WorkId)`. Иначе → **403** ProblemDetails `{ status: 403, code: "paid_access_required", title: "...", detail: "Для полного чтения этой книги нужен доступ." }` — в теле ошибки НИКАКИХ блоков и текста произведения!
- `UserWorkAccess` (таблица `user_work_access`): `Id` Guid PK, `UserId` Guid, `WorkId` Guid, `GrantedAt` DateTimeOffset UTC, `Source` string (например `"purchase"`/`"editorial"`/`"test"`). Уникальный индекс `(UserId, WorkId)`. Сделай сервис/репозиторий доступа `IWorkAccessService` (`bool HasFullAccessAsync(Guid userId, Guid workId, ct)` / метод выдачи доступа `GrantAccessAsync(userId, workId, source, ct)` — фаза 8 при покупке будет вызывать этот `GrantAccessAsync`!).
- При успехе возвращается версия `CurrentPublishedVersionId` и её `Blocks`:
  ```ts
  interface ReaderPartContentDto {
    workId: string; workSlug: string; workTitle: string; authorName: string;
    workPartId: string; partSlug: string; partTitle: string; order: number;
    workVersionId: string;
    accessModel: 'free'|'paid'|'metadataOnly';
    isPreview: boolean;
    restrictCopying: boolean;     // true ТОЛЬКО если accessModel == 'paid' И work.RestrictCopying == true И читатель получил доступ!
    deliveryToken: string | null; // только для полного платного текста (accessModel == 'paid' && !isPreview): случайные 32 байта base64url (256 бит), НЕ Guid и без PII! Для Free/preview всегда null!
    blocks: PublicBlockDto[];     // используй существующий PublicBlockDto с isExternal — совместимый с фронтом фазы 3
    isPaidFullContent: boolean;   // true только когда выдан полный платный текст (не preview)
    cacheControlMustBePrivate?: boolean; // не надо в DTO — ставь HTTP заголовок Cache-Control
  }
  ```
- Для `deliveryToken`: генерируй `Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))` → base64url (замена `+`→`-`, `/`→`_`, trim `=` — или hex 64 символа; главное 256 бит случайности и НЕ Guid). Таблица `delivery_token_record` (`Id` Guid PK, `Token` string unique — токен не PII, хранить сам случайный токен или его хэш? Проще `TokenHash` SHA-256 hex unique + поля `UserId`, `WorkId`, `WorkPartId`, `WorkVersionId`, `SessionId` string? (можно `DeviceId`/сессионный id из claim `session_id`, nullable string — НЕ Guid пользователя в DOM и всё), `IssuedAt`, `ExpiresAt` — срок хранения связи ~30 дней для расследования утечек, `RevokedAt` nullable). В DTO отдаётся сам сырой случайный `deliveryToken` (например 64 hex символа или 43 символа base64url), а в DOM попадает только он — тест проверяет, что `deliveryToken` НЕ содержит `userId.ToString()` и не равен Guid format (`Guid.TryParse(deliveryToken)` == false!). `restrictCopying` false и `deliveryToken` null всегда на бесплатных и мемориальных текстах.

## 2. Позиции чтения и синхронизация (`/api/v1/reading`, `[Authorize]` на всех — гость хранит локально и синкает после входа)

Таблицы:
- `user_reading_position` (актуальная позиция книги на пользователя): composite PK `(UserId, WorkId)`, все поля `PositionDto` + `UpdatedAt` (клиентское время последнего явного выбора, UTC DateTimeOffset), `ServerUpdatedAt` (UTC время записи на сервере), `OverallProgress` (double 0..100), `ClientRevision` (long), `DeviceId` (string), `LastCommandId` (Guid).
- `reading_position_device_state` (последнее известное состояние каждого устройства для диагностики/защиты от переупорядочивания): PK `(UserId, WorkId, DeviceId)`, поля локатора, `ClientRevision`, `UpdatedAt`, `ServerReceivedAt`.
- `position_sync_command` (идемпотентность команд — PK composite `(UserId, CommandId)` или unique `CommandId` Guid, `Applied` bool, `ProcessedAt` UTC, `WorkId` Guid — чтобы повтор команды быстро находил результат и НЕ применял её повторно!). В той же DB транзакции с записью позиции вставляй маркер команды — если команда уже была обработана ранее, повторный запрос вернёт текущую серверную позицию без повторного применения и без дубля записи в истории/визитах.

`PositionCommandDto` (вход в batch sync):
```ts
interface PositionCommandDto {
  commandId: string;        // Guid строка от клиента (генерируется один раз на изменение позиции в outbox)
  workId: string;
  workPartId: string;
  workVersionId: string;
  blockId: string;          // стабильный BlockId из блоков этой версии (НЕ номер строки и не scrollY!)
  characterOffset: number;  // >= 0
  textPrefix: string;       // до ~64–120 символов (сервер обрежет до 120)
  textSuffix: string;       // сервер обрежет до 120
  blockScrollRatio: number; // 0..1
  viewportWidth: number;    // >= 0
  viewportHeight: number;   // >= 0
  readerSettingsHash: string; // <= 64 символов
  deviceId: string;         // <= 64 символа, случайный id устройства (не PII)
  clientRevision: number;   // >= 0 монотонный счётчик команды этого устройства
  updatedAt: string;        // ISO-8601 UTC момент явного изменения позиции на клиенте
  overallProgress: number;  // 0..100 — ТОЛЬКО статистика, НЕ критерий конфликта
}
```
`PositionDto` (ответ/выдача):
```ts
interface PositionDto {
  workId: string; workPartId: string; workVersionId: string;
  blockId: string; characterOffset: number; textPrefix: string; textSuffix: string;
  blockScrollRatio: number; viewportWidth: number; viewportHeight: number;
  readerSettingsHash: string; deviceId: string; clientRevision: number;
  updatedAt: string; overallProgress: number; serverUpdatedAt: string;
}
```
`PositionSyncResultDto`: `{ commandId: string, workId: string, applied: boolean, position: PositionDto | null }` (`position` — актуальная серверная позиция после разрешения конфликта, либо null если команда отклонена как невалидная с указанием в BatchResult `error`? Для невалидного `workId`/`workPartId` (чужой/несуществующий/не соответствующий части) не валить весь пакет 500 — в результате этого элемента `applied: false, position: null` и необязательное поле `reason: string | null` добавь в `PositionSyncResultDto`).

Endpoints:
- `POST /api/v1/reading/sync` (`[Authorize]`): body `{ commands: PositionCommandDto[] }` (непустой массив ≤ 100 команд, иначе **400**) → **200** `{ results: PositionSyncResultDto[] }`.
  - Валидация каждой команды: `work` существует (любое читаемое/видимое для пользователя произведение или не скрытое? Позиция сохраняется для существующих `Work` и `WorkPart`, где `part.WorkId == command.workId` и `version` существует и принадлежит `part` — проверяй принадлежность `workPartId` и `workVersionId`! Если `workVersionId` устарела относительно текущей опубликованной — всё равно валидна как историческая версия этой части: позиция привязана к версии! Не отклоняй просто потому, что вышла новая редакция — клиент сам делает fallback по тексту при открытии!). Проверка `command.blockId` присутствует в `version.Blocks` — если нет (блок удалили в новой редакции): прими команду если версия существует (сохраняй старый BlockId с контекстом для восстановления клиентом) ИЛИ отметь `applied: false`? Лучше принимай позицию с `blockId` версии, если блока нет в этой версии — всё равно можно сохранить для истории, но `blockId` непустой строкой обязателен (`string.IsNullOrWhiteSpace` → отклонить этот элемент `applied: false`). `characterOffset` clamp `>= 0` (отрицательный → 0 или отклонить — clamp безопаснее). `deviceId` trim непустой ≤64 (иначе `applied: false`).
  - Разрешение конфликта (важно — тестами покрыть!):
    1) Если `commandId` уже есть в `position_sync_command` для этого `UserId` → вернуть `applied: false` (повтор/идемпотентность, дублирования не происходит), `position` = текущая серверная позиция (или null), не меняя ничего.
    2) Проверка порядка на устройстве: если `reading_position_device_state` для `(UserId, WorkId, DeviceId)` уже существует и `command.ClientRevision < existingDevice.ClientRevision` (старое событие того же устройства, пришедшее позже) ИЛИ (`ClientRevision == existingDevice.ClientRevision` и `command.UpdatedAt <= existingDevice.UpdatedAt`) → команда считается старым дублем устройства → НЕ обновляет ни device_state, ни актуальную позицию, `applied: false`, записывается только маркер `commandId` как обработанный (чтобы не перерабатывать). Если `command.ClientRevision > existingDevice.ClientRevision` — обновляем `device_state` (это новая явная позиция этого устройства, даже если оно перечитывает назад!).
    3) Обновление актуальной позиции пользователя: применяется (`applied = true`), если актуальной позиции ещё нет ИЛИ `command.UpdatedAt > current.UpdatedAt` ИЛИ (`command.UpdatedAt == current.UpdatedAt` и `command.ClientRevision > current.ClientRevision`). Иначе `applied = false` (серверная более свежая позиция другого устройства сохраняется, но device history/device_state команды всё равно обновлена согласно п.2!). ВАЖНО: никакого сравнения по `OverallProgress` (пользователь вернулся назад читать с более поздним `UpdatedAt` → `applied: true` и серверная позиция становится меньшей по `overallProgress`!).
  - При успешном сохранении позиции (когда `applied` ИЛИ просто валидная команда устройства): обновляй `ReadingHistoryEntry` (`LastReadAt = command.UpdatedAt` или max по устройству — `LastReadAt` обновляй при применении новой активности, не задним числом) и **содержательный прогресс части**:
    - Таблица `user_block_visit`: PK `(UserId, WorkPartId, BlockId)` (FK на `WorkPart` — Cascade; проверь что удаление WorkPart каскадит и `UserBlockVisit` при hard delete части/книги — добавь `WorkPart` конфигурацию или явное удаление в `DeletionController`!). Вставляй `(UserId, partId, command.BlockId)` если такого блока в текстовых блоках версии и нет уже в визитах (только блоки `Type` в `Text`, `Quote` — текстовые содержательные блоки; считай `totalTextBlocks` числом таких текстовых блоков в текущей `CurrentPublishedVersion` или указанной версии — используй версию команды `command.workVersionId` чтобы blockId соответствовали).
    - Таблица `user_part_progress`: PK `(UserId, WorkPartId)`, поля `TextBlockCount` (int), `VisitedTextBlocks` (int — фактическое число строк `user_block_visit` для этой пары), `CompletedAt` (DateTimeOffset? — ставится ОДИН раз при достижении порога и НЕ сбрасывается при дальнейшем перечитывании!), `UpdatedAt`.
    - Порог завершения части: `totalTextBlocks == 0` → не завершается (только картинки — не считается чтением текста); иначе `VisitedTextBlocks >= Math.Max(1, (int)Math.Ceiling(totalTextBlocks * 0.8))` И дополнительно блок `command.BlockId` не должен быть «открытием последней страницы без прохода» — правило 80% различных посещённых текстовых блоков само по себе требует пройти ≥80% различных блоков (просто открыть последний блок один раз даст visited=1 из N → НЕ завершено!). Тест: команда с `blockId` последнего блока на пустую историю → `CompletedAt == null` в `UserPartProgress` и нет `UserWorkCompletion`; проход всех/80% блоков последовательно → `CompletedAt` появляется, повторные синки не меняют первый `CompletedAt`.
    - Таблица `user_work_completion`: PK `(UserId, WorkId)`, `CompletedAt` (DateTimeOffset — первая дата завершения, не меняется), `WorkType` string (снимок типа на момент завершения — или джойн к Work; хранить `CompletedAt` достаточно, джойн живого `Work` укажет актуальный Type/Tags, но для скрытых потом произведений достижения не должны отниматься — снимок `WorkType` и `AuthorId` на `user_work_completion` полезен, чтобы удаление/скрытие работы не обнуляло личный список прочитанного без злого умысла; храни `WorkType` (string) и `AuthorId` (Guid) на `user_work_completion`). Правило завершения работы: все неудалённые части работы имеют `UserPartProgress.CompletedAt != null` (или ≥80% частей завершены при частях ≥ 5 — выбери простое однозначное правило: завершены ВСЕ непустые неудалённые части либо ≥80% непустых неудалённых частей при их количестве > 1; зафиксируй: `completedPartsCount * 5 >= totalNonEmptyPartsCount * 4` — 80% частей, для 1 части нужна она одна). Вставляй `user_work_completion` идемпотентно (`AnyAsync` по PK → только если ещё нет). Это таблица, которую фаза 8 будет опрашивать для достижений «завершённые книги/жанры/поэзия»!
  - Ответ `PositionDto` в каждом элементе — результирующая актуальная позиция пользователя по этому `WorkId` (после применения пакета внутри одной транзакции пакета или последовательной обработки команд по порядку `UpdatedAt`/порядка массива — обрабатывай команды внутри пакета последовательно в одной транзакции и возвращай актуальную на конец пакета позицию для каждой команды или позицию сразу после её обработки — выбери «актуальная после обработки всего пакета» или «на момент обработки команды», опиши; для одиночных команд (типичный случай) идентичны). Заголовок `Cache-Control: private, no-store` на `/reading/*` и `/library/*`!
- `GET /api/v1/reading/positions?since=<ISO-8601 optional>` → **200** массив `PositionDto[]` (текущие позиции пользователя по всем его книгам; если `since` передан — фильтр `ServerUpdatedAt > since` или `UpdatedAt > since` — используй `ServerUpdatedAt >= since` и задокументируй; без `since` — все, лимит до 1000 последних по `UpdatedAt` DESC). Также для библиотеки удобен `GET /api/v1/reading/progress` → массив `{ workId, completedAt: string|null, completedPartsCount, totalPartsCount, overallProgress }` — добавь этот лёгкий endpoint, фронт библиотеки сможет показывать прогресс и фаза 8 получит готовый `progress`.

## 3. Активное время чтения (анти-накрутка, для фаз 6 и 8) — `POST /api/v1/reading/activity` (`[Authorize]`)

Body `{ intervals: ActiveReadingIntervalInputDto[] }`:
```ts
interface ActiveReadingIntervalInputDto {
  intervalId: string;      // Guid строка, уникальный ID интервала сгенерированный клиентом один раз
  workId: string;
  workPartId: string;
  startedAt: string;       // ISO UTC
  endedAt: string;         // ISO UTC
  activeSeconds: number;   // заявленное активное время в секундах (int)
  wasVisible: boolean;     // вкладка была видима
  hadInteraction: boolean; // было реальное взаимодействие/скролл/клавиша/мышь
}
```
Response **200** `{ acceptedCount: number, rejectedCount: number, duplicateCount: number, acceptedSeconds: number, totalActiveSeconds: number }` (`acceptedSeconds` — сколько секунд НОВОГО времени принято в ЭТОМ запросе; `totalActiveSeconds` — итоговый накопленный серверный счётчик пользователя после обработки).
- Идемпотентность: таблица `active_reading_interval` с PK `IntervalId`? Лучше `Id` = Guid (внутренний), `IntervalId` Guid + composite unique `(UserId, IntervalId)`. При повторной отправке того же `(UserId, IntervalId)` — попадает в `duplicateCount`, НЕ добавляет секунды и НЕ создаёт дубль (тест: отправка одного пакета 3 раза → `totalActiveSeconds` увеличился ровно один раз на сумму первого пакета!). Проверку уникальности в БД делай атомарно с учётом гонок (или `INSERT ... ON CONFLICT DO NOTHING` через Npgsql raw SQL / EF с обработкой `DbUpdateException` unique violation — проще последовательный запрос по известным ID в пакете + уникальный индекс в БД и отслеживание добавленных внутри пакета `HashSet` дублей в самом пакете — тест внутри одного пакета дважды один `intervalId` не задваивает!).
- Правила зачёта интервала (неправдоподобное НЕ засчитывается):
  - `wasVisible == true` и `hadInteraction == true` обязательно (иначе reject).
  - `workId` существует и `partId` принадлежит `workId` (иначе reject — нельзя накручивать часы на несуществующую работу).
  - `endedAt > startedAt`, `endedAt <= nowUtc.AddMinutes(5)` (не из будущего), `startedAt >= nowUtc.AddDays(-7)` (окно офлайн-синхронизации до 7 суток, старше — reject).
  - Длительность по часам `(endedAt - startedAt).TotalSeconds` должна быть ≥ 1 и ≤ 1800 (30 минут на один непрерывный агрегированный интервал — клиент режет длинные сессии на интервалы по ≤5–30 мин).
  - `activeSeconds` ≥ 1 и `activeSeconds <= (endedAt - startedAt).TotalSeconds + 15` (не больше реальной длины интервала с допуском 15 с на округление — нельзя прислать интервал длиной 1 минуту с `activeSeconds = 3600`!). Кроме того `activeSeconds <= 1800`.
  - Суточный предохранитель: сумма зачтённого `activeSeconds` пользователя за UTC-календарные сутки (по дате `startedAt` в UTC — храни колонку `UtcDate` `DateOnly` или `DateTime` date для индекса) вместе с новыми интервалами не может превышать **16 часов** (`16 * 3600 = 57600` сек в сутки — честный физический потолок активного чтения за календарные сутки): интервалы, которые в сумме выводят за 57600, принимаются только в пределах остатка суточного лимита (`allowed = min(activeSeconds, remainingDailyCapSeconds)`, если `allowed < 1` → reject; если принята часть — зачти `allowed`, отрази в ответе честно принятые секунды; либо отклоняй целиком интервалы, не влезающие в дневной лимит — выбери отклонение целиком (`activeSeconds <= remaining`) — проще детерминированно для тестов и понятно пользователю, опиши!). Так пакет «5000 часов» (18 млн сек) физически не пройдёт и не выдаст мгновенно награды «Вневременная библиотека» — тест проверяет, что накрученный гигантский пакет отклонён/почти не засчитан и счётчик часов остаётся правдоподобным!
- Итоговый накопленный счётчик: таблица `user_reading_total` (`UserId` PK, `TotalActiveSeconds` long) — увеличивается строго на `sum(acceptedSeconds)` в той же транзакции вставки интервалов. Фаза 8 читает `UserReadingTotal.TotalActiveSeconds` (сумма часов `TotalActiveSeconds / 3600.0`) для часовых достижений.

## 4. Библиотека, избранное, история, подписки, уведомления (`/api/v1/library`, `[Authorize]`)

Таблицы:
- `library_entry`: `Id` Guid PK, `UserId`, `WorkId` (FK на `Work` — `OnDelete(Cascade)` чтобы hard delete книги автоматически удалял библиотечные записи! Проверь настройки FK, чтобы не было multiple cascade paths в PostgreSQL — в PG нет ограничения multiple cascade paths как в SQL Server, EF создаст каскад спокойно; всё равно проверь миграцию), `Shelf` enum `LibraryShelf { Reading, Later, Finished }` хранить строкой camelCase (`reading`, `later`, `finished` — настрой `HasConversion` с camelCase значениями или enum int + маппинг в DTO строкой camelCase; проще строка/enum с конвертером, в DTO поле `shelf: 'reading'|'later'|'finished'` строго в этом регистре!), `IsFavorite` bool, `AddedAt`, `UpdatedAt`, unique index `(UserId, WorkId)`. Никаких снимков текста.
- `reading_history_entry`: `UserId`, `WorkId`, `WorkPartId` (Guid? nullable — последняя открытая часть), `LastReadAt` DateTimeOffset UTC — PK composite `(UserId, WorkId, WorkPartId)` или PK `(UserId, WorkId)` для последней истории книги: выбери PK `(UserId, WorkId, WorkPartId)` или история по частям — список истории в библиотеке показывает последние открытия книг/частей, отсортированные `LastReadAt DESC` (возьми PK `(UserId, WorkId, WorkPartId)` и в ответ группируй/сортируй `LastReadAt DESC`, limit 50). Обновляется автоматически при валидном sync позиции.
- `author_subscription`: PK composite `(UserId, AuthorId)`, `CreatedAt` UTC. Подписка на автора — `Author` из `Modules/Catalog/Domain/Author.cs` (`AuthorId` из `WorkDetailDto.work.authorId` — в `ReaderWorkDto` добавь `authorId: string`! Добавь поле `authorId` в `ReaderWorkDto` и в контракт фронта — я добавлю `authorId` ниже в спецификацию `ReaderWorkDto` тут: да, добавь `authorId: string` в `ReaderWorkDto`!).
- `notification_item`: `Id` Guid PK, `UserId`, `Type` string (`"newWork" | "newPart" | "moratorium" | "copyright" | "system"`), `Title` string (≤300 символов безопасный короткий заголовок), `Body` string (≤1000 символов — для подписок только название/автор, НЕ фрагменты текста скрытых работ), `Url` string (относительный путь `/works/...` или `/library` — проверяй на сервере, что начинается с `/` и не `//`!), `WorkId` Guid? (FK nullable на `Work` — для фильтрации скрытых `newWork`/`newPart` через `PublicVisibility`!), `DedupKey` string (обязательный, unique composite `(UserId, DedupKey)` — гарантирует одно понятное уведомление при повторной обработке события!), `CreatedAt` UTC, `ReadAt` DateTimeOffset? (null = непрочитано). При повторном событии с тем же `(UserId, DedupKey)` — ничего не вставлять и НЕ сбрасывать `ReadAt` уже прочитанного!

`LibraryItemDto`:
```ts
interface LibraryItemDto {
  workId: string;
  shelf: 'reading'|'later'|'finished';
  isFavorite: boolean;
  addedAt: string; updatedAt: string;
  work: WorkSummaryDto | null;  // null если работа сейчас НЕ публична (удалена/скрыта/мораторий/черновик) — фронт показывает нейтральное «Материал скрыт или удалён» БЕЗ названия и текста и даёт кнопку «Убрать из библиотеки»! Никогда не подставляй название скрытой работы!
  progress: number | null;      // OverallProgress текущей позиции 0..100 или null
}
interface AuthorSubscriptionDto { authorId: string, authorName: string, authorSlug: string, subscribedAt: string } // автор берётся живым по FK — Author не удаляется так просто
interface LibraryHistoryItemDto { workId: string, workPartId: string | null, lastReadAt: string, work: WorkSummaryDto | null, partTitle: string | null } // work null если скрыта (не выдавать title скрытой работы!), partTitle null если часть скрыта
interface NotificationDto { id: string, type: string, title: string, body: string, url: string, workId: string | null, createdAt: string, readAt: string | null, isWorkAvailable: boolean }
```
Для `NotificationDto`: если `Type` в `"newWork"`/`"newPart"` и `WorkId` связанная работа сейчас НЕ проходит `PublicVisibility` — **исключай** такие уведомления из `GET /notifications` и из `unreadCount` совсем (сразу скрыто из уведомлений по инварианту!). Если `Type` `"moratorium"`/`"copyright"`/`"system"` адресованные самому пользователю о его деле/работе — оставляй (автор должен знать причину ограничения своей работы), `isWorkAvailable` честно считай по `PublicVisibility` (`false` когда работа скрыта), `url` в таком случае веди на `/studio` (кабинет автора, не публичную 404 ссылку) — формируй `url` так безопасно на сервере.

Endpoints (`[Authorize]`):
- `GET /api/v1/library/items?shelf=reading` (shelf необязательный query: `reading|later|finished` — неверное значение **400**, без параметра — все полки) → **200** `LibraryItemDto[]` (сортировка `UpdatedAt DESC`).
- `GET /api/v1/library/favorites` → **200** `LibraryItemDto[]` (где `IsFavorite == true`).
- `PUT /api/v1/library/items/{workId}` body `{ shelf?: 'reading'|'later'|'finished', isFavorite?: boolean }` → **200** `LibraryItemDto` (upsert идемпотентный: если записи нет — создаёт с `shelf ?? "reading"` и `isFavorite ?? false`; если есть — меняет только явно переданные поля (`shelf` null → не менять; `isFavorite` null → не менять, в C# body record используй `string? Shelf, bool? IsFavorite` чтобы различать не передан и `false`!). Проверяет, что `Work` существует и видим пользователю (для публичной работы любому, для скрытой — только если запись уже есть? Не давай добавлять скрытую работу в библиотеку: несуществующий `WorkId` → **404**, скрытая/черновая работа → **404** (или 403 — выбери 404 чтобы не раскрывать существование чужого черновика!)). При добавлении `shelf == "finished"` сервер НЕ должен считать это «прочитанной книгой для достижений» — достижения берут только `UserWorkCompletion` из чтения позиций! (Учти это: `LibraryEntry.shelf == finished` — ручная полка, достижения считают по `user_work_completion`, а не по ручной полке — защита от накрутки одним кликом «Прочитано»!)
- `POST /api/v1/library/items/{workId}/remove` (без тела `{}` от фронта — фронт шлёт `{}` через свой API сервис, чтобы XSRF и content-type проходили чисто!) → **200** `{ removed: true }` (идемпотентно — повтор тоже 200 `{ removed: true }`).
- `GET /api/v1/library/history` → **200** `LibraryHistoryItemDto[]` (limit 50, `LastReadAt DESC`).
- `PUT /api/v1/library/subscriptions/{authorId}` body `{ subscribed: boolean }` → **200** `{ authorId: string, subscribed: boolean }` (идемпотентный insert/delete записи подписки; `authorId` должен существовать в `author` иначе 404). `GET /api/v1/library/subscriptions` → **200** `AuthorSubscriptionDto[]`.
- `GET /api/v1/library/notifications` → **200** `{ unreadCount: number, items: NotificationDto[] }` (последние 50, уже отфильтрованные скрытые `newWork`/`newPart`).
- `POST /api/v1/library/notifications/read` body `{ ids: string[] | null, all: boolean }` → **200** `{ unreadCount: number }` (отмечает прочитанными только уведомления ТЕКУЩЕГО пользователя — чужие `ids` игнорируются и не меняются; ставит `ReadAt = utcNow` только где `ReadAt == null` — не перезаписывает время первого прочтения).

Сервис уведомлений для других модулей: создай public интерфейс `INotificationWriter` (в `Modules/Reading/Application`) с методами:
- `Task NotifyUserAsync(MemorialDbContext db, Guid userId, string type, string title, string body, string url, Guid? workId, string dedupKey, DateTimeOffset utcNow, CancellationToken ct = default)` — добавляет `NotificationItem` в контекст `db` (БЕЗ собственного `SaveChangesAsync` — сохранение делает вызывающая транзакция/сервис! И проверка существования по `(UserId, DedupKey)` асинхронная `AnyAsync`, а при гонке unique constraint защищает в БД). Позволяет фазе 7 (моратории/copyright) вызывать `NotifyUserAsync` ВНУТРИ своей единой DB-транзакции вместе с изменением моратория/LegalHold и outbox — как требует спецификация «одна транзакция меняет дело, ограничение и outbox» и «автор получает одно понятное уведомление; при продлении — новое с новым `DedupKey`»!
- При модераторском `approve` новой работы (или новой части в уже опубликованной работе): вызывай `INotificationWriter.NotifyUserAsync` для всех активных подписчиков `Work.AuthorId` (`db.Set<AuthorSubscription>().Where(s => s.AuthorId == work.AuthorId)`) с типом `"newWork"` (первое появление `PublishedAt` был null до этого approve) или `"newPart"`, `DedupKey` = `"sub:newWork:{workId}"` / `"sub:newPart:{partId}"`, `Title` = название работы/главы (публичные метаданные на момент публикации), `Body` = краткая фраза с именем автора, `Url` = `"/works/" + work.Slug`, `WorkId = work.Id`. В тесте: подписчик автора получает уведомление после approve; при последующем soft delete работы это уведомление сразу пропадает из `GET /notifications` и уменьшается `unreadCount`, при restore снова видно (если было непрочитано); читатель с отметкой «Не интересно» (фаза 8) на это не влияет (уведомления подписок ≠ рекомендации, но скрытые работы не приходят никому).
- Также вызови `NotifyUserAsync` автору работы при `reject` модерации с типом `"moderation"` (`Title`: «Модерация: работа отклонена», `Body`: причина отклонения (её автору видеть можно — это его работа и причина!), `Url`: `"/studio/edit/" + work.Id`, `WorkId`: `work.Id`, `DedupKey`: `"mod:reject:{workId}:{submissionRound}"` — чтобы повторный reject без новой подачи не спамил дублями, можно использовать `submissionStatus` переход PendingReview→Rejected — вызывай `NotifyUserAsync` только когда работа реально была в `pendingReview` до этого reject! И для approve автору — `"moderation"`, `DedupKey` уникальный по циклу подачи или `workId + ApprovedAt` — чтобы автор получал уведомление об одобрении/отклонении без дублей). Возвращай из сервиса или ставь через DI — аккуратно с вызовом `NotifyUserAsync(db, ...)` внутри существующего контроллера/сервиса `SubmissionModerationController` (прочитай его — если логика approve/reject прямо в контроллере, добавь вызов туда через инжекцию `INotificationWriter` — E1 владеет `src/` в этой волне, можно аккуратно отредактировать `SubmissionModerationController.cs` сохранив существующие endpoints и тесты D1 зелёными!).
