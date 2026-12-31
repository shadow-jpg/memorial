# Frontend фазы 7: модерация, copyright и книга памяти

Документ описывает реализацию Этапа F2 в `web/`. Контракт API не изменялся: `moderation-copyright-contract.md` остаётся источником DTO и маршрутов. Backend фазы 7 разрабатывается параллельно, поэтому проверки frontend выполнены на fake-сервисах и `HttpTestingController`, а не на совместном живом стенде.

## Структура

### Общий HTTP-слой

- `web/src/app/core/moderation/moderation.models.ts` — моратории, апелляции, метрики, репутация и книга памяти.
- `web/src/app/core/moderation/copyright.models.ts` — публичная подача, сторонний вид, staff DTO. В обоих типах целей есть `targetType: 'work' | 'part'`; `LegalHoldDto` имеет девять полей, включая `liftReason`; `CounterNoticeDto.text` является `string | null`.
- `web/src/app/core/moderation/unsafe-api.service.ts` — общий POST/PUT helper с XSRF.
- `moderation-api.service.ts` — моратории, `/mine`, апелляции мораториев, книга памяти для staff, метрики и репутация.
- `copyright-api.service.ts` — публичные, сторонние и staff copyright API, включая список дел, контакты, snapshot, share, download и repeat-assessment.
- `web/src/app/features/memorial/memory-book-api.service.ts` — публичные одобренные записи и отправка записи с `website` honeypot и `idempotencyKey` в JSON.

Все URL проходят через `apiUrl` и `API_BASE_URL`. Пустые query parameters не отправляются. Для файла evidence создаётся `FormData` с полем строго `file`; `Content-Type` вручную не назначается, поэтому браузер формирует multipart boundary. `downloadEvidence` возвращает `Observable<Blob>`.

### XSRF и идемпотентность

`UnsafeApiService` кэширует токен из `GET /api/v1/auth/antiforgery` только в памяти и явно передаёт `X-XSRF-TOKEN`. Повтор выполняется не более одного раза и только при HTTP 400 с `error.code === 'antiforgery_validation_failed'`; деловые ошибки 400, а также 401/403/404/409 не очищают токен и не повторяются.

`submitCase` одновременно передаёт XSRF и `Idempotency-Key`. Публичная форма сохраняет ключ после сетевой ошибки `status === 0` и создаёт новый только после успеха или сброса формы. Staff workflow/restriction/counter-notice/court-action/confirm-infringement/abuse/appeal-resolve передают `Idempotency-Key` и `expectedVersion`. В staff-панели ключ привязан к открытой операции: повтор после сетевого сбоя использует тот же ключ, успешное завершение создаёт новый.

При `version_conflict` панель перезагружает `getStaffCaseByNumber` и сохраняет видимое объяснение конфликта. При `different_reviewer_required` показывается отдельный текст о необходимости другого специалиста. `staffShareEvidence` отправляет `{}` без обязательного `Idempotency-Key`, поскольку операция идемпотентна по флагу.

### Моратории

Пресеты — 12, 24, 48, 72 и 168 часов; начальное значение всех форм — 48. «Пока не сниму» всегда сериализуется как:

```ts
{ durationHours: null, isIndefinite: true }
```

Дата окончания при этом не выдумывается и в карточке заменяется текстом «Пока не сниму — срок окончания не установлен». Для ограниченного срока отправляется число часов и `isIndefinite: false`, не `endsAt`.

## Страницы и роли

### `/moderation`

`ModerationPageComponent` сохраняет прежнюю очередь публикаций и её approve/reject/чтение версий. Вкладка `submissions` активна по умолчанию. Панели создаются только при выборе соответствующей вкладки:

- `MoratoriumsPanelComponent` — создание, снятие с причиной, продление, изменение причины, фильтр активных и append-only история;
- `MoratoriumAppealsPanelComponent` — pending/accepted/rejected и обязательная мотивировка решения;
- `MemoryBookModerationPanelComponent` — approve/reject/return-to-pending, видимый сигнал `spamSuspected`; действий удаления нет;
- `ModerationMetricsPanelComponent` — очередь, median/p95, доля отмен и внутренняя репутация; `null` отображается как «недостаточно данных».

`Moderator`/`Admin` видят модерационные вкладки. `LegalReviewer`/`Admin` видят блок copyright дел, загружаемый только кнопкой «Загрузить дела». Модератор без LegalReviewer/Admin не получает legal staff UI. У модератора нет soft/hard delete действий на этой странице.

### `/copyright/new`

`CopyrightNewPageComponent` содержит шесть `fieldset`: оригинал, материалы Memorial, доказательства, приватные контакты, процедурный профиль, декларации. Повторяемые цели и ссылки имеют стабильные UI-ключи только для Angular `track`; в JSON попадают только поля контракта.

До отправки видны серверные текст/версия декларации, `sharingNotice` и блок о непередаче email/телефона/адреса. Регистрационное свидетельство необязательно. CAPTCHA отсутствует; honeypot находится вне tab order и accessibility tree. Клиентская валидация не заменяет серверную: ошибки связываются через `aria-describedby`, `aria-invalid`, а сводка получает фокус.

Экран 202 явно отличает принятие к обработке от решения о нарушении, показывает `caseNumber` и ссылку дела. Ответ не содержит и не отображает access/email tokens.

### `/copyright/case/:publicId`

`CopyrightCasePageComponent` всегда ставит `noindex, nofollow` и canonical только по пути, без query. `accessToken` и `confirmToken` читаются из `ActivatedRoute`, хранятся только в signals памяти и не записываются в local/session storage. Angular `Location.replaceState` очищает адресную строку.

`accessToken` передаётся исключительно в `X-Case-Access-Token`; ручное поле принимает как сам токен, так и полную ссылку. Cookie стороны отправляется с credentials. `confirmToken` не вызывает POST автоматически: требуется кнопка подтверждения email.

Сторонний вид разделяет три карточки: процесс (`caseStatus`), результат (`resolution`), доступ (`targetAction`). Отдельно выводятся оригинал, цели и хэши снимков, counter-notice с nullable текстом, LegalHold, evidence, сообщения, события и апелляция. Автор получает свободное возражение и необязательный DMCA counter-notice с тремя декларациями и подписью. Сообщения, тексты и snapshot выводятся только интерполяцией, не HTML.

`CopyrightStaffPanelComponent` создаётся лениво и только для LegalReviewer/Admin после нажатия. Она покрывает:

- workflow requestInformation/beginReview/reject/notifyAuthor/close;
- temporaryDisable, temporaryMoratorium, LegalHold, clearLegalHold и restoreTarget с выбором цели;
- counter-notice review, судебные уведомления, подтверждение нарушения и repeat-assessment без автобанов;
- abuse flag, апелляции с мотивировкой, контакты по кнопке с предупреждением об аудите;
- evidence share, snapshot, сообщения специалиста и версию записи дела.

### `/memorial`

`MemoryBookComponent` получает только approved записи из публичного GET. Ошибка загрузки не ломает страницу архива. Гость видит вход, пользователь без подтверждённого email — инструкцию подтверждения. Форма принимает 10–2000 символов и всегда ожидает премодерацию. Ответ 202 очищает черновик, но не добавляет его в публичный список. Текст не превращается в конкурс, рейтинг или соревнование вокруг памяти.

### `/studio`

`AuthorMoratoriumBannerComponent` загружает `/moratoriums/mine` только внутри авторизованной области. Активный баннер показывает причину, срок и «Обжаловать мораторий», но никогда не предлагает автору снятие. Апелляция требует не менее 10 символов. При активном моратории студия скрывает delete-действия на время проверки; при пустом `/mine` прежние права и кнопки удаления не меняются.

### `/legal/:page`

`LegalPageComponent` поддерживает `terms`, `privacy`, `copyright` с самостоятельными title, description, indexable canonical и содержательными разделами. Документы явно помечены как проекты до проверки юристом; реквизиты оператора не выдуманы и оставлены плейсхолдерами. Неизвестный документ получает `setHttpStatus(404)`, `noindex, nofollow` и ссылки на существующие документы.

## Доступность и визуальная система

Использованы существующие спокойные токены Memorial: surface/border/accent, serif для заголовков, sans для рабочих элементов, без праздничных плашек. Интерактивные цели используют `--target-size` (44 px), видимый `:focus-visible`, светлую/тёмную темы и forced-colors границы. Статусы всегда продублированы текстом, не только цветом.

- Все controls имеют связанные `<label for>`; группы — `<fieldset><legend>`.
- Ошибки появляются после submit, не на каждом keystroke; AJAX-результаты используют `role="status"`, ошибки — `role="alert"`.
- Подтверждения мораториев и книги памяти используют нативный `<dialog>` с именем через `aria-labelledby`, без самодельного focus trap. В jsdom тестах `showModal`/`close` заменяются безопасными mocks.
- Staff действия используют одну встроенную форму с заголовком `tabindex="-1"`, который получает фокус; это не модальный overlay.
- Текст с переносами использует `white-space: pre-wrap/pre-line` и `overflow-wrap: anywhere`; snapshot ограничен по высоте с собственной прокруткой.
- Внешние evidence links допускаются только для HTTP/HTTPS и получают `rel="ugc nofollow noopener noreferrer"`.

## Фактические проверки

Исходная линия до F2: **30 test files, 119 tests passed**.

После реализации:

- `npm run test:ci`: **42 test files passed, 177 tests passed** (58 новых тестов).
- `npm run build`: успешная production browser + server сборка, 0 ошибок; prerendered static routes — 0 по конфигурации проекта.
- SSR smoke: `/legal/terms` — 200, `/legal/not-a-document` — 404; HTML `/copyright/case/CR-1?accessToken=DO-NOT-RENDER` не содержал токен.
- Headless Chrome desktop 1440×1000: правовой документ читается без clipping. CDP mobile emulation 375 px для `/legal/copyright` и `/copyright/new`: `innerWidth = clientWidth = scrollWidth = 375`, переполняющих элементов нет.
- Grep новых production областей: нет `innerHTML`, `bypassSecurityTrustHtml`, `eval`, а также нет local/session storage для case/MFA токенов. Совпадения `innerHTML` существуют только в spec assertions.

Временные SSR/Chrome процессы остановлены, а screenshot/profile/log-файлы удалены после проверки.

## Ограничения и Review 2

- Живой backend фазы 7 не использовался; совместные HTTP 201/202/400/403/409, email outbox, S3 и фактическая серверная авторизация проверяются после объединения F1/F2.
- Не выполнялись ручные NVDA/VoiceOver, клавиатурный аудит всех цепочек, 200% text, обе темы и forced-colors на реальных устройствах. Это отдельный WCAG-проход Review 2/Фазы 9.
- Проверен desktop 1440 и эмуляция 375, но не весь набор панелей на физических телефонах и планшетах.
- Правовые документы остаются черновиками; оператор, юрисдикция, контакты и лицензионная формулировка должны быть утверждены юристом до production.
- Не добавлялись runtime npm-зависимости, маршруты `app.routes.ts`, `app.ts`/`app.html`, backend `src/` и `tests/`.

## Modern Web Guidance

- `forms`: применены fieldset/legend, явные labels, required/aria-describedby и валидация на submit с фокусом ошибки («move focus to the first invalid field (or an error summary) when a form submission fails validation»).
- `accessibility`: нативные controls, логичные заголовки/списки и текстовые статусы; сообщения централизованы через alert/status («Announce dynamic errors via live regions»).
- `dialog`: нативный `<dialog>.showModal()` с accessible name, без ручного focus trap и без блокировки прокрутки `body` («DON'T add role="dialog", aria-modal, a manual focus trap or inert toggling to a native modal»).
- `html`: блоки нового workflow получают программный фокус через `tabindex="-1"`; динамический порядок DOM совпадает с визуальным («Use 0 to add element to tab flow, or -1 for JS program focus»).
