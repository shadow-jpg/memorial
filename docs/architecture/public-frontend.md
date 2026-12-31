# Публичный frontend фазы 3

Этап B2 реализует публичные страницы Angular на строгом контракте `public-api-contract.md`. Главная `/` относится к литературной платформе; мемориальный архив Валерия Егоровича Свистунова находится отдельно на `/memorial`.

## Маршруты и выдача

| Маршрут | Компонент | RenderMode |
|---|---|---|
| `/` | `HomePageComponent` | `Server` |
| `/memorial` | `MemorialPageComponent` | `Server` |
| `/catalog` | `CatalogPageComponent` | `Server` |
| `/works/:slug` | `WorkDetailPageComponent` | `Server` |
| `/works/:slug/part/:partSlug` | `WorkPartPageComponent` | `Server` |
| `**` | `NotFoundPageComponent` | `Server`, HTTP 404 |

Интерактивная читалка `/read/...` остаётся CSR. Публичный текст главы находится в исходном HTML SEO-страницы части и не требует регистрации или выполнения JavaScript. Текстовые блоки выводятся интерполяцией Angular; стихи используют `white-space: pre-line` и сохраняют reflow на узком экране.

## Public API

DTO и `PublicApiService` расположены в `web/src/app/core/public-api/`. Сервис передаёт полный путь `/api/v1/public/...` в `apiUrl`: базовый префикс `/api/v1` автоматически не добавляется.

- На SSR `API_INTERNAL_URL` задаёт внутренний origin API, по умолчанию `http://127.0.0.1:5080`.
- В браузере используются относительные `/api`-запросы. `web/proxy.conf.json` проксирует `/api`, `/sitemap.xml` и `/rss.xml` на `127.0.0.1:5080` только во время `ng serve`.
- Production reverse proxy обязан направлять браузерные `/api`, `/sitemap.xml` и `/rss.xml` на backend. `API_INTERNAL_URL` сам по себе не создаёт browser-facing proxy для Node SSR.
- Первичные запросы страниц запускаются в injection context. Главная, мемориал, карточка и часть используют подписки конструктора и signals; каталог использует `toSignal(queryParamMap)` и `rxResource` с опцией `stream` (фактический API Angular 22.3). SSR дожидается `HttpClient`/resource pending tasks.

## SEO и title

`SeoService` (`web/src/app/core/seo/seo.service.ts`) принимает `title`, `description`, абсолютный `canonicalUrl`, `robots`, `ogType` и необязательный `jsonLd`.

- Canonical обновляется в одном `<link rel="canonical">`, без дублей при клиентских переходах.
- Robots выставляется явно на каждой странице: `index, follow` либо `noindex, nofollow`, поэтому значение не залипает после навигации.
- Каталог с любым query param получает `noindex, nofollow`; canonical всегда ведёт на чистый `/catalog`.
- JSON-LD находится в одном `script[data-memorial-jsonld]`, обновляется через `textContent` и сериализуется с заменой `<` на `\u003c`. Полный текст произведения в Schema.org не включается.
- `workJsonLd` создаёт `Book` для книг/сборников, `CreativeWork` для остальных типов, `genre: Poetry` только для стихотворения и поэмы, а также `BreadcrumbList`.
- `AppTitleStrategy` сохраняет title, уже установленный `SeoService` для canonical текущего URL. Это предотвращает перезапись названия работы маршрутной заглушкой после гидрации.

Пример:

```ts
this.seo.setMeta({
  title: detail.work.title,
  description: detail.description,
  canonicalUrl: detail.canonicalUrl,
  robots: detail.indexable ? 'index, follow' : 'noindex, nofollow',
  ogType: 'article',
  jsonLd: workJsonLd(detail),
});
```

## HTTP 301 / 404 / 410

`setHttpStatus` и `setHttpRedirect` находятся в `web/src/app/core/http-status.ts` и используют `RESPONSE_INIT` из `@angular/core`. Старый API `setHttpStatus(status, statusText?)` сохранён.

`setHttpRedirect(canonicalPath, 301)` записывает и status, и `Location` в `RESPONSE_INIT.headers`. Исторический slug сначала возвращает API 200 с `movedFromSlug`/canonical, а SSR превращает его в настоящий HTTP 301. На клиенте выполняется `navigateByUrl(..., { replaceUrl: true })`.

Функции используют `inject`, поэтому при вызове из асинхронного subscribe компонент сохраняет `Injector` и применяет `runInInjectionContext`. Отсутствующие работы и части получают HTTP 404, tombstone — HTTP 410, в обоих случаях `noindex, nofollow`. Сетевой сбой не маскируется под 404.

## Каталог и доступность

- GET-форма имеет `action="/catalog"`, явный submit и не отправляется автоматически при изменении полей.
- URL — источник состояния фильтров при прямом заходе, submit, пагинации и Back/Forward.
- `completed`: пустое значение не передаётся, `'true'` и `'false'` передаются только при явном выборе.
- Пагинация состоит из обычных `<a href>` и работает без JS. Счётчик результатов использует `role="status" aria-live="polite"`.
- Breadcrumbs — `<nav aria-label="Хлебные крошки"><ol>`, разделители создаются CSS с альтернативным пустым текстом.
- Контент и controls имеют цели не меньше 44×44 CSS px. Сетки используют `minmax(min(100%, 260px), 1fr)`, длинные строки переносятся.
- Публичный текст не блокирует выделение, copy или context menu. Кнопка цитирования действует только по явному клику и имеет ручной textarea fallback.
- Медиа мемориала имеют alt, числовые размеры, источник/права и HTML-транскрипт. Аудио не имеет `autoplay`; полный размер изображения доступен обычной ссылкой.
- `.floating-books-link` имеет точное имя «Все книги», видимый ярлык, title и safe-area offsets. `.app-shell:has(.floating-books-link) .footer-inner` добавляет нижний зазор, чтобы кнопка не закрывала конечные ссылки/footer и фокус.

Новые стили не используют inline `style`-атрибуты. Текст произведений остаётся `var(--font-serif)` в обеих темах; служебная моноширинная типографика тёмной темы применяется только к UI.

## Modern Web Guidance

Перед реализацией выполнены search/retrieve через `modern-web-guidance@latest`.

- `breadcrumbs`: использованы ordered list, текущий пункт с `aria-current="page"`, переносимая flex-раскладка и CSS-разделитель `content: "›" / ""` ("Wrap the trail in `<nav aria-label="Breadcrumbs">` containing an ordered list (`<ol>`)"; "Dividers are decorative. Do not put them in the markup as text.").
- `forms`: каталог — GET-форма с `action`, именованными controls, связанными `<label for>`, явными `type="submit"`/`type="button"` и status-регионом для результата ("DO use `method="GET"` for idempotent requests (e.g., search)"; "DON'T auto-submit a form when a user changes `<select>`...").
- `accessibility`: применены нативные controls, один `h1`, явные alt-тексты и открытый транскрипт для аудио ("Mandatory - Provide a transcript for audio-only content..."; "Prefer HTML elements and attributes to ARIA").
- `form-factor-adaptation`: добавлены safe-area offsets и нижний scroll/footer clearance для fixed CTA, адаптивные сетки и переносы длинных строк ("Fixed bars cover the content that scrolls under them... Set `scroll-padding-bottom`...").

## Проверка

Стандартные команды из `web/` с portable Node:

```bash
npm run test:ci
npm run build
API_INTERNAL_URL=http://127.0.0.1:5080 PORT=4321 node dist/memorial-web/server/server.mjs
```

Проверять нужно не только сборку: исходный HTML через `fetch(..., { redirect: 'manual' })`, JSON.parse содержимого JSON-LD, реальные 301/404/410, клиентский submit фильтров и визуально desktop/mobile в обеих темах. Автоматические тесты не заменяют ручную проверку NVDA/VoiceOver и полного WCAG-процесса.
