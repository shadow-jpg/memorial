# Frontend workspace: `web/` (Этап A2)

Каркас Angular 22 для фазы 2 создан в `web/` через `@angular/cli@22` (`ng new memorial-web --directory web --ssr --style=css --routing --skip-git --package-manager=npm --zoneless --defaults --interactive=false --ai-config=none`). Тяжёлых UI-библиотек (Angular Material, Tailwind) нет — только глобальный CSS по токенам `design/color-system.md` и `design/prototypes/assets/prototype.css`. Это каркас (scaffold), а не реализация продуктовых экранов и API-интеграций.

## Версии и окружение

Фактически установлено и проверено через `./node_modules/.bin/ng version` и `package-lock.json`:

| Компонент | Версия |
|---|---|
| Angular (`@angular/core`, `@angular/common`, `@angular/router`, `@angular/forms`) | `22.3.4` (`package.json`: `^22.3.0`, ветка 22.x) |
| Angular CLI (`@angular/cli`) и `@angular/build` | `22.3.2` (`package.json`: `^22.3.2`) |
| `@angular/ssr` | `22.3.2` (`^22.3.2`) |
| TypeScript | `6.0.3` (`package.json`: `~6.0.2`, в матрице `>=6.0.0 <6.1.0`) |
| Vitest / jsdom | `5.1.2` / `31.x` |
| Node.js / npm при сборке | `v24.15.0` (portable `.tools/node`) / `11.12.1` |

- `web/package.json` содержит `engines.node`: `^22.22.3 || ^24.15.0 || >=26.0.0` и lockfile `web/package-lock.json`.
- Zoneless: `zone.js` отсутствует в зависимостях, в `app.config.ts` нет `provideZoneChangeDetection`. Все компоненты standalone с явным `ChangeDetectionStrategy.OnPush` и сигналами (`ThemeService.isDark`).
- Для `schematics` `@angular/core:component` заданы `standalone: true` и `changeDetection: OnPush`.

## Команды (Windows Git Bash)

Системный Node `24.14.0` не подходит под `engines` Angular 22 — всегда ставьте portable Node первым в `PATH`:

```bash
export PATH="/c/Users/shadow/Desktop/WebSItes/Memorial/.tools/node:$PATH"
cd /c/Users/shadow/Desktop/WebSItes/Memorial/web

npm ci                  # чистая установка по package-lock.json
npm start               # ng serve: http://localhost:4200, прокси /api -> http://127.0.0.1:5080
npm run build           # browser + SSR server build в dist/memorial-web (backend не нужен)
npm run test:ci         # однократный прогон: ng test --watch=false (Vitest + jsdom, без окна браузера)
npm test                # ng test (в неинтерактивной среде тоже однократный, в TTY — watch)
npm run serve:ssr:memorial-web  # node dist/memorial-web/server/server.mjs (PORT, по умолчанию 4000)
```

Прямой запуск локального `ng` без глобальных пакетов: `./node_modules/.bin/ng ...` или `npx --no-install ng ...`. При `npx.cmd` предварительно экспортировать `PATH` с `.tools/node`.

### Результаты фактических проверок этапа A2

- `npm ci --no-audit --no-fund` — успешно (11 с, 371 пакет), lockfile синхронизирован.
- `npm run build` — успешная browser + SSR production сборка **без запущенного backend**: `Initial total` ≈ `297.56 kB` raw (`~80.7 kB` transfer), `Prerendered 0 static routes` (Prerender на этапе A2 намеренно не используется).
- `npm run test:ci` и `npm test` — зелёные: 4 файла, 8 тестов (skip-link и навигация shell, переключение темы, `buildApiUrl`/`resolveApiBaseUrl`/`API_BASE_URL`, `AppTitleStrategy`, `setHttpStatus`/`NotFoundPageComponent` 404). Vitest работает в jsdom без браузерного окна. Исправлена и устранена ошибка `NG0203` (`DestroyRef` захватывается в конструкторе, а не внутри `afterNextRender`) — тесты проходят без stderr.
- Живая проверка собранного SSR (`PORT=4317 node dist/memorial-web/server/server.mjs`):
  - `/`, `/memorial`, `/catalog`, `/works/demo-slug`, `/achievements`, `/copyright/new`, `/copyright/case/CP-1`, `/legal/terms` → `200` с отрендеренным `<h1>` и skip-link в исходном HTML; `<title>` вида `{data.title} — Memorial`.
  - `/read/abc`, `/library`, `/studio/new`, `/moderation` → `200` CSR-оболочка (`RenderMode.Client`).
  - `/definitely-missing` → HTTP `404` с SSR-страницей «Страница не найдена» и `<title>Страница не найдена — Memorial</title>`.
- Визуальная проверка в браузере (`ng serve` на `localhost:4200`): светлая и тёмная темы на desktop (`1440×900`), мемориал на mobile `320×800` CSS px. Горизонтального скролла, наложений и потери фокуса нет; переключение темы через кнопку и сохранение в `localStorage` работают. По итогам визуальной проверки добавлено правило `app-root { display: block; }` (без него inline-хост `<app-root>` обрезал фоновые полосы header/footer).

## Структура ключевых файлов

```text
web/
├── package.json / package-lock.json   # Angular 22, TS ~6.0.2, engines.node, test:ci
├── angular.json                       # build (SSR outputMode: server), serve (port 4200, proxyConfig), vitest unit-test
├── proxy.conf.json                    # /api -> http://127.0.0.1:5080 (secure: false, changeOrigin: true)
├── tsconfig.json / tsconfig.app.json / tsconfig.spec.json
├── src/
│   ├── index.html                     # lang="ru", data-theme="light", meta color-scheme, anti-FOUC script
│   ├── styles.css                     # токены light/dark, типографика, .container/.card/.btn/.field и др.
│   ├── main.ts / main.server.ts / server.ts
│   └── app/
│       ├── app.ts / app.html          # App shell (класс App), OnPush
│       ├── app.config.ts              # hydration + event replay, HttpClient + XSRF, router, TitleStrategy
│       ├── app.config.server.ts       # mergeApplicationConfig(appConfig, provideServerRendering(withRoutes(serverRoutes)))
│       ├── app.routes.ts              # все 23 маршрута, lazy loadComponent, data.title
│       ├── app.routes.server.ts       # ServerRoute[] для всех маршрутов
│       └── core/
│           ├── config/api-config.ts   # API_BASE_URL, API_V1_PREFIX, buildApiUrl, apiUrl, resolveApiBaseUrl
│           ├── http-status.ts         # setHttpStatus через RESPONSE_INIT из @angular/core
│           ├── app-title.strategy.ts  # AppTitleStrategy ({title} — Memorial)
│           ├── theme.service.ts       # ThemeService (signals + localStorage memorial-theme + color-scheme)
│           └── pages/                 # 20 каталогов страниц-заглушек <name>/<name>.page.ts
```

Каждая страница экспортирует требуемый класс и лежит строго по согласованному пути (`pages/home/home.page.ts` → `HomePageComponent`, …, `pages/not-found/not-found.page.ts` → `NotFoundPageComponent`). В `app.routes.ts` используются только `loadComponent`, поэтому следующие этапы перезаписывают файлы своих страниц/сервисов, **не меняя `app.routes.ts`**.

## Гибридный рендеринг (`RenderMode`)

Источник: `web/src/app/app.routes.server.ts`. На этапе A2 `RenderMode.Prerender` не применяется, чтобы `ng build` не зависел от поднятого backend и не требовал `getPrerenderParams` для маршрутов с параметрами.

| Маршрут Angular Router (`app.routes.ts`) | `app.routes.server.ts` | RenderMode |
|---|---|---|
| `/` (`''`) | `''` | `Server` |
| `/memorial` | `memorial` | `Server` |
| `/catalog` | `catalog` | `Server` |
| `/works/:slug` | `works/:slug` | `Server` |
| `/read/:workId` | `read/:workId` | `Client` |
| `/read/:workId/part/:partId` | `read/:workId/part/:partId` | `Client` |
| `/login` | `login` | `Server` |
| `/register` | `register` | `Server` |
| `/forgot-password` | `forgot-password` | `Server` |
| `/reset-password` | `reset-password` | `Server` |
| `/confirm-email` | `confirm-email` | `Server` |
| `/account/security` | `account/**` | `Client` |
| `/library` | `library` | `Client` |
| `/achievements` | `achievements` | `Server` |
| `/studio`, `/studio/new`, `/studio/edit/:workId` | `studio/**` | `Client` |
| `/moderation` | `moderation/**` | `Client` |
| `/copyright/new` | `copyright/new` | `Server` |
| `/copyright/case/:publicId` | `copyright/case/:publicId` | `Server` |
| `/legal/:page` | `legal/:page` | `Server` |
| `**` (NotFound) | `**` | `Server` |

Замечания для следующих этапов:

- В фазе 3 редко меняющиеся проверенные страницы (биография мемориала и т. п.) можно перевести на `RenderMode.Prerender` (`getPrerenderParams` для `:slug`, если контент доступен на этапе сборки), либо оставить `RenderMode.Server` для частых обновлений UGC.
- `RenderMode.Client` отдаёт статический CSR-shell без отрендеренного `<main>`-контента до запуска JS — поэтому читалка, кабинет и студия должны либо оставаться CSR за авторизацией, либо для публичных текстов глав читалки применять серверную выдачу публичного текста (см. `docs/operations/public-content-safety.md`).
- Маршрут `**` оставлен `RenderMode.Server`, потому что только SSR с `RESPONSE_INIT` формирует реальный HTTP `404`. Перевод `**` на `Prerender` или CSR вернёт статус `200` у «не найдено».

## HTTP, `API_BASE_URL` и XSRF

В `app.config.ts` подключены:

- `provideClientHydration(withEventReplay())`
- `provideHttpClient(withFetch(), withXsrfConfiguration({ cookieName: 'XSRF-TOKEN', headerName: 'X-XSRF-TOKEN' }))`
  - Примечание: в Angular 22.3 у `withFetch()` стоит JSDoc `@deprecated` («`FetchBackend` is the default `HttpBackend`»). Вызов сохранён явно по ТЗ A2, компилируется без предупреждений и ошибок; при желании его можно позже убрать — backend останется `FetchBackend`.
- `app.config.server.ts` объединяет браузерный конфиг через `mergeApplicationConfig(appConfig, serverConfig)` — дублировать HTTP/hydration провайдеры в серверном конфиге не нужно.

Использование базового URL из `web/src/app/core/config/api-config.ts`:

- Браузер: `API_BASE_URL === ''` — запросы идут на относительный путь `/api/v1/...`, в dev их проксирует `proxy.conf.json` на `http://127.0.0.1:5080`.
- SSR Node-сервер: `API_BASE_URL` равен `process.env['API_INTERNAL_URL']` (через безопасный cast `globalThis.process?.env` без обращения к глобальному `process` в браузере) или `http://127.0.0.1:5080` по умолчанию.

```ts
// Внутри injection context (конструктор, field initializer, factory, httpResource):
const http = inject(HttpClient);
const books = http.get<BookDto[]>(apiUrl(`${API_V1_PREFIX}/works`)); // /api/v1/works на клиенте

// Либо явно без DI-токена:
buildApiUrl(inject(API_BASE_URL), '/api/v1/works');
// SSR: http://127.0.0.1:5080/api/v1/works
// Browser: /api/v1/works
```

`apiUrl(path)` не добавляет `/api/v1` самостоятельно — передавайте полный путь `/api/v1/...` (или используйте экспортируемую константу `API_V1_PREFIX`). Это исключает двойной префикс.

Контракт XSRF с backend ASP.NET Core:

- Angular читает cookie `XSRF-TOKEN` и на изменяющих запросах (`POST/PUT/PATCH/DELETE`) к относительным (same-origin) URL добавляет заголовок `X-XSRF-TOKEN`. Для межсайтовых абсолютных URL (`http://127.0.0.1:5080/...` со стороны SSR Node-сервера) встроенный XSRF-интерцептор заголовок не ставит — это штатная защита Angular.
- Backend должен выставлять antiforgery-cookie с именем `XSRF-TOKEN` (и проверять заголовок `X-XSRF-TOKEN`), плюс корректные `HttpOnly` cookie сессии и SameSite/CORS-политику для dev-порта `4200` (при работе через `ng serve` запросы same-origin с точки зрения браузера — `localhost:4200`, проксируются dev-сервером).

## SSR и `allowedHosts`

В `angular.json` (`projects.memorial-web.architect.build.options.security.allowedHosts`) указано `["localhost", "127.0.0.1"]`. Это критично: с дефолтным пустым массивом `allowedHosts: []` встроенная в `@angular/ssr` защита от SSRF отклоняет **любой** Host-заголовок ответом `400 Bad Request` (`URL with hostname "..." is not allowed`), включая `localhost`.

Перед публичным запуском SSR:

1. Добавьте публичный домен(ы) в `security.allowedHosts` (не используйте `'*'` без внешней проверки `Host`/`X-Forwarded-Host` на reverse proxy). Не доверяйте прокси-заголовкам без настройки `trustProxyHeaders` — по умолчанию Angular удаляет недоверенные `Forwarded`/`X-Forwarded-*` заголовки.
2. На reverse proxy (или ASP.NET Core перед Node SSR) маршрутизируйте:
   - `/api/...` → Kestrel (`http://127.0.0.1:5080`);
   - браузерные запросы ссылок с корневого origin → настроенному домену из `allowedHosts`, HTML/SSR → Node SSR (`dist/memorial-web/server/server.mjs`, порт из `PORT`), статические файлы из `dist/memorial-web/browser` кэшируются с `max-age=1y` (immutable-хеши в production).

## `TitleStrategy` и статус 404

- `AppTitleStrategy` зарегистрирована провайдером `{ provide: TitleStrategy, useClass: AppTitleStrategy }` в `app.config.ts` (в Angular 22 нет `withTitleStrategy` — используется DI-токен `TitleStrategy`).
- Формат: `${title} — Memorial`, где `title` берётся из `this.buildTitle(snapshot)` (`Route.title`) или из самого глубокого `data.title` в primary outlet; без заголовка — `Memorial — литературный архив и каталог`. В `app.routes.ts` у всех маршрутов задан `data: { title: ... }`.
- `setHttpStatus(status, statusText?)` из `web/src/app/core/http-status.ts` использует `inject(RESPONSE_INIT, { optional: true })`.
  - Важно: в установленной версии Angular 22.3.4 токен `RESPONSE_INIT` экспортируется из **`@angular/core`**, а не из `@angular/common/http` (проверено по `node_modules/@angular/core/types/core.d.ts` и сборкой).
  - Возвращает `true`, если токен существует и мутабельный `ResponseInit` обновлён (используется `@angular/ssr` при создании `Response`), иначе возвращает `false` без ошибки (браузер, `ng build`, Prerender/SSG).
  - `NotFoundPageComponent` вызывает `setHttpStatus(404)` в конструкторе (injection context). Для других серверных «не найдено» (например удалённая работа или мораторий) вызывайте `setHttpStatus(404)` / `410` / `403` только когда страница рендерится в `RenderMode.Server` — и никогда не подменяйте серверную авторизацию скрытием на клиенте.

## Дизайн-система и темы

### Токены CSS (`web/src/styles.css`)

Основные роли совпадают с `design/color-system.md` и `prototype.css`:

- Light (`:root`, `color-scheme: light`): `--bg: #f1f5ee`, `--surface: #fafcf7`, `--surface-muted: #e2ece0`, `--text: #203028`, `--muted: #52635a`, `--accent: #35634b`, `--cta: #365f4b`, `--on-cta: #ffffff`.
- Dark IDE Dark (`:root[data-theme="dark"]`, `color-scheme: dark`): `--bg: #10161b`, `--surface: #182129`, `--surface-muted: #202c35`, `--text: #dce6ec`, `--muted: #a7b8c3`, `--accent: #a9c8e6`, `--cta: #b3cfe8`, `--on-cta: #15212b`.
- Семантические дополнительные токены: `--surface-strong`, `--border`, `--border-strong`, `--danger`/`--danger-soft`, `--warning`/`--warning-soft`, `--info`/`--info-soft`, `--focus-ring` (`#725a2c` light / `#ddc88f` dark), `--accent-soft` (фоновое свечение отключается в forced-colors).
- Размеры/геометрия: `--content: 1180px`, `--radius: 20px` (light) / `12px` (dark), `--radius-small: 12px` / `8px`, `--target-size: 44px`.
- Типографика: `--font-serif: Georgia, "PT Serif", "Times New Roman", serif` (заголовки, чтение, без внешних CDN), `--font-sans: Inter, ui-sans-serif, system-ui, ...` (UI), `--font-mono` для служебных надписей IDE Dark. Класс `.prose` (и `.reader-article`) задаёт serif, `line-height: 1.7`, `max-inline-size: 68ch`. В тёмной теме UI-элементы (навигация, кнопки, бейджи) используют моноширинный шрифт и меньшие радиусы по прототипу, а текст книг остаётся книжным serif.

### Темы и отсутствие FOUC

- Выбран один механизм без противоречивых переопределений: атрибут `data-theme` на `<html>` (`data-theme="light"` статически в `index.html` и на `:root`), тёмный блок — только `:root[data-theme="dark"]` (без параллельного `@media (prefers-color-scheme: dark)` для токенов).
- В `index.html` сразу после `<meta name="color-scheme" content="light dark">` стоит маленький синхронный inline-скрипт (не `module`/`defer`): читает `localStorage.getItem('memorial-theme')`, допускает только `'light'` или `'dark'` (whitelist, без `innerHTML`), иначе учитывает `matchMedia('(prefers-color-scheme: dark)')`, выставляет `data-theme` и `style.colorScheme`.
- В приложении темой управляет `ThemeService` (`web/src/app/core/theme.service.ts`): сигнал `isDark`, методы `toggle()` / `setTheme('light'|'dark')`, синхронизация между вкладками через событие `storage`, запись в `localStorage` под ключом `memorial-theme` с `try/catch` (если хранилище заблокировано, тема всё равно меняется на текущей странице).
- Кнопка в header: `<button type="button" aria-pressed="..." >Тёмная тема</button>` с постоянным доступным именем (без дублирования состояния в label) и размерами не меньше `44×44` CSS px.

### Контрасты WCAG 2.2 (расчёт по sRGB формуле)

Расчёт выполнен Node-скриптом по фактическим hex-токенам. **Все цвета взяты из `design/color-system.md` без изменений и без отклонений** — корректировать оттенки не потребовалось:

| Пара | Light | Dark | Норма AA |
|---|---:|---:|---|
| Основной текст (`--text`) / `--bg` | 12.57 | 14.38 | ≥4.5 (проходит AAA) |
| Основной текст / `--surface` (карточка) | 13.42 | 12.86 | ≥4.5 |
| Основной текст / `--surface-muted` | 11.43 | 11.25 | ≥4.5 |
| Вторичный текст (`--muted`) / `--bg` | 5.78 | 8.93 | ≥4.5 |
| Вторичный текст / `--surface` | 6.18 | 7.98 | ≥4.5 |
| Вторичный текст / `--surface-muted` | 5.26 | 6.98 | ≥4.5 |
| Ссылка / акцент (`--accent`) / `--bg` | 6.27 | 10.49 | ≥4.5 |
| Ссылка / акцент / `--surface` | 6.69 | 9.38 | ≥4.5 |
| Ссылка / акцент / `--surface-muted` | 5.70 | 8.21 | ≥4.5 |
| Текст кнопки CTA (`--on-cta`) / фон CTA (`--cta`) | 7.25 | 10.13 | ≥4.5 |
| Кольцо фокуса (`--focus-ring`) / `--bg` (не-текст) | 5.92 | 11.05 | ≥3.0 |
| Кольцо фокуса (`--focus-ring`) / `--surface` (не-текст) | 6.33 | 9.88 | ≥3.0 |
| Рамка контролов (`--border-strong`) / `--bg` | 4.08 | 5.82 | ≥3.0 |
| Рамка контролов (`--border-strong`) / `--surface` | 4.35 | 5.21 | ≥3.0 |

Полутоновая декоративная рамка `--border` (`2.11:1` в light) не используется для обозначения границ интерактивных полей и кнопок — у них применён `--border-strong` (≥4.08:1), поэтому различимость controls не опирается на низкий контраст. Ссылки в тексте подчёркнуты; активный пункт навигации отличается не только фоном/цветом, но и `font-weight: 700` + `text-decoration: underline` + `aria-current="page"`.

### Глобальные утилиты и компонентные классы

- Каркас: `.container` (max 1180px, адаптивные боковые отступы), `.page-shell`, `.page-header`, `.section`, `.card` / `.card-muted` / `.card-grid`, `.cluster`, `.stack`, `.eyebrow`, `.lead`, `.muted`, `.meta`, `.badge`, `.link-arrow`.
- Действия: `.btn` (≥44px), `.btn-primary` (пара `--cta`/`--on-cta`), `.btn-danger` (бордовый только для разрушительных действий), `.btn-primary` и `.theme-toggle[aria-pressed="true"]`.
- Формы: `.field` + глобальные `input`/`select`/`textarea`. Связывание label обязательно через `for`/`id` (или `formControlName` на контроле), подсказки и ошибки — через `aria-describedby`, без использования `placeholder` вместо подписи:
  ```html
  <div class="field">
    <label for="login-email">Email</label>
    <input id="login-email" type="email" autocomplete="username" aria-describedby="login-email-hint" />
    <small id="login-email-hint">Как при регистрации</small>
  </div>
  ```
  Для паролей указывать `autocomplete` (`new-password`/`current-password`), разрешать вставку и password manager, не блокировать paste. Диалоги подтверждения — нативный `<dialog>` с `.showModal()` и возвратом фокуса на вызвавшую кнопку.
- Доступность: `.skip-link` (виден при `:focus`, фокусирует `main#main-content[tabindex="-1"]`), `.sr-only` (и алиас `.visually-hidden`), `:focus-visible` с `outline: 3px solid var(--focus-ring)` (без `outline: none`), `scroll-padding-block` для якорей, `@media (prefers-reduced-motion: reduce)`, `@media (forced-colors: active)` с системными цветами (`Canvas`, `CanvasText`, `ButtonFace`, `ButtonText`, `LinkText`, `Highlight`, `border-color` на карточках/кнопках).
- Угловая кнопка каталога: готовый класс `.floating-books-link` (`position: fixed`, min `44×44` px, учёт `env(safe-area-inset-*)`, умеренный `z-index: 40` ниже header `50` и skip-link `1000`). На странице мемориала уже размещена ссылка «Все книги» с этим классом. Если этап мемориала подключит иконку `book-catalog-icon.png`, задать ей `alt=""` (accessible name задаёт текст «Все книги»), подготовить оптимизированные размеры и проверить, чтобы кнопка не перекрывала панели управления читалкой (footer имеет нижний отступ для плавного зазора). При появлении фиксированной нижней панели читалки поднимать `inset-block-end` выше неё через класс-модификатор.
- Адаптивность 320 CSS px: header и `ul` навигации переносятся (`flex-wrap: wrap`, без горизонтального скролл-контейнера), сетки используют `minmax(min(100%, 250px), 1fr)` (карточки не шире экрана), `overflow-wrap: break-word`, `code`/длинные slug не разрывают вёрстку. Кликабельных `div` в shell нет, роутинг без hash.

### Modern Web Guidance

Перед вёрсткой выполнены `search` (4 запроса) и `retrieve` через `npx.cmd -y modern-web-guidance@latest` с portable Node 24.15.0. Применённые гайды:

- **`accessibility`**: сделал цель skip-link программно фокусируемой без попадания в tab order, добавил `for`/`id` метки для полей и различимые `aria-label` для нескольких `<nav>` ("The recommended workaround is to make the target programmatically focusable, but not a part of the tab order, using `tabindex=\"-1\"`.").
- **`dark-mode`**: объявил `<meta name="color-scheme" content="light dark">` и `color-scheme` именно на `:root` (а не только на `body`), синхронизировал свойство `color-scheme` с выбранным вручную `data-theme` ("MANDATORY: Apply the `color-scheme` property to the `html` element or the `:root` pseudo-class.").
- **`dark-mode-toggle`**: применил микроскопический синхронный inline-скрипт сразу после `<meta>` с `try/catch` и чтением `localStorage` до первой отрисовки, чтобы не было вспышки чужой темы ("To avoid a flash of the wrong scheme, apply the stored value in an inline script (NOT `type=module`, NOT `defer`) placed immediately after the `<meta>` element:"). Хранение в своей модели `memorial-theme` (`light`/`dark`) согласовано с `data-theme`.
- **`navbar`**: оставил одну семантическую навигационную ссылочную структуру `<nav aria-label="Основная навигация"><ul>…</ul></nav>` без `menubar`-ролей и стрелочной клавиатурной навигации, с переносом строк на узком экране и `aria-current="page"` ("Use one `<nav>` landmark for narrow and wide layouts.").
- **`color`**: в `@media (forced-colors: active)` перевёл рамки, фон кнопок, ссылки и focus outline на системные ключевые слова, потому что авторские фоны/тени/градиенты в Windows High Contrast исчезают ("In Forced Colors Mode (High Contrast on Windows), the browser overrides author colors with system keywords, removes `box-shadow`, `text-shadow`, and gradient backgrounds, and may also remove `border-image`.").

## Заметки для следующих этапов

1. **Не меняйте `app.routes.ts` без согласования** — он уже содержит полный список lazy-маршрутов и `data.title`. Перезаписывайте только файлы своих страниц (`pages/<area>/*.page.ts`), добавляя свои сервисы/DTO в отдельные каталоги.
2. **Маршруты параметров**: компоненты страниц сейчас заглушки и не читают параметры. Для `/works/:slug`, `/read/:workId(/part/:partId)`, `/studio/edit/:workId`, `/copyright/case/:publicId`, `/legal/:page` используйте сигнальные `input()` с `withComponentInputBinding()` — **внимание**: `withComponentInputBinding()` сейчас не включён в `provideRouter(routes, ...)` (есть только `withInMemoryScrolling`). Если этап хочет `input()` для route params, добавьте `withComponentInputBinding()` в `app.config.ts` или читайте `ActivatedRoute` через `toSignal(route.paramMap)`. Изменение `app.config.ts` должно быть точечным, без замены существующих провайдеров.
3. **Приватность и публичная выдача**: клиентский скрытие/`noindex` не заменяет серверную фильтрацию (`PublicMetadata`, `PublicText` из `docs/operations/public-content-safety.md`). Не передавайте полные платные тексты, черновики, мораторий/LegalHold данные в SSR HTML, Open Graph или HTTP transfer cache (для приватных запросов используйте опции `withHttpTransferCacheOptions` либо отключение кеширования).
4. **Удаление/мораторий**: удаление автором/админом требует двойного подтверждения через доступный `<dialog>`, модераторские действия — мораторий (12ч–7д, дефолт 48ч, «Пока не сниму»). Гость читает открытые произведения и подаёт copyright-жалобу без регистрации.
5. **Формы**: в Angular 22 стабильны Signal Forms, также доступен Reactive Forms (`@angular/forms` в зависимостях). Для всех форм связывайте `<label for>` с `id` контрола, ошибки показывайте текстом (не только цветом) с `aria-describedby` и разумным фокусом на первое ошибочное поле после submit.
6. **SSR-прокси для `/api` в production**: `proxy.conf.json` работает только в `ng serve`. При запуске `node dist/memorial-web/server/server.mjs` браузерные запросы к `/api/v1/...` должны уходить на reverse proxy, маршрутизирующий `/api` к Kestrel; сами SSR-запросы компонентов ходят напрямую через `API_BASE_URL` на `http://127.0.0.1:5080` (или `API_INTERNAL_URL`).
7. **Навигация и фокус**: shell использует `withInMemoryScrolling({ anchorScrolling: 'enabled', scrollPositionRestoration: 'enabled' })` для плавной работы якорей и кнопки «Все книги». Не добавляйте `aria-live` на позицию скролла и не крадите фокус при фоновом восстановлении позиции чтения.
