# Frontend: Angular 22

## Решение

Для Memorial выбран **Angular 22.x**, последняя доступная minor/patch-версия ветки 22 с lockfile. Это соответствует ограничению «не ниже 21» и даёт новому проекту более длительное окно поддержки, чем Angular 21.

По [официальному календарю Angular](https://angular.dev/reference/releases): v21 находится в LTS до июня 2027 и получает преимущественно критические исправления; v22 активно поддерживается до июня 2027 и затем находится в LTS до июня 2028. Angular 23 на момент исследования ещё не является stable-основой для production.

## Почему 22, а не 21

- Standalone-компоненты, signals, zoneless и современный `@if` / `@for` / `@let` / `@defer`.
- В v22 стабильны Signal Forms, `resource` и `httpResource`; в v21 часть этих возможностей ещё экспериментальна.
- Zoneless и OnPush по умолчанию для новых приложений уменьшают лишнюю конфигурацию и класс ошибок change detection.
- SSR, hydration, prerender/SSG, incremental hydration и event replay подходят публичному каталогу и мемориалу.

Источники: [Angular 22](https://blog.angular.dev/announcing-angular-v22-c52bb83a4664), [Signal Forms](https://angular.dev/guide/forms/signals/overview), [httpResource](https://angular.dev/guide/http/http-resource), [zoneless](https://angular.dev/guide/zoneless), [гибридный рендеринг](https://angular.dev/guide/hybrid-rendering/).

## Эффективность по токенам

Общепринятого измерения «токенов LLM на production-ready проект» для Angular 21/22 и React нет, поэтому численный выигрыш не заявляется.

- На маленьких компонентах React/Next часто даёт меньше первоначального кода за счёт JSX и файлового роутинга.
- Angular может быть многословнее из-за декораторов, явных imports, DI и отдельных шаблонов.
- Angular 22 сокращает связующий код благодаря signals, Signal Forms, `httpResource`, встроенным Router/HttpClient/SSR и меньшему числу самостоятельно выбранных библиотек.
- Next добавляет границы Server/Client Components, сериализацию и правила кеширования; преимущество Next как BFF менее важно при уже выбранном C# backend.

**Практический вывод:** для статической страницы Next может потребовать меньше токенов. Для Memorial с формами, сложной читалкой, offline-синхронизацией и длительным развитием Angular 22 предсказуемее по архитектуре и, вероятно, потребует меньше корректирующих итераций, но гарантировать расход токенов нельзя.

Снизить затраты помогут OpenAPI-генерация TypeScript DTO, небольшие standalone-компоненты, единый стиль, официальные [Angular LLM-инструкции](https://angular.dev/ai/develop-with-ai) и [Angular CLI MCP](https://angular.dev/ai/mcp).

## Рендеринг

- Биография, хронология, авторы и публичные произведения: prerender/SSG там, где контент меняется редко; SSR для часто обновляемых страниц.
- Кабинет и интерактивная читалка: преимущественно CSR с lazy loading и `@defer`.
- SSR требует отдельного Node.js runtime рядом с ASP.NET Core. Статический output может отдаваться через CDN.
- Offline и синхронизация позиции строятся на IndexedDB, браузерных событиях и собственном sync API; Angular сам не решает конфликты устройств.

## Совместимость

При реализации закрепить версии Node.js и TypeScript по [официальной матрице](https://angular.dev/reference/versions). Для Angular 22 указаны TypeScript `>=6.0 <6.1` и Node.js `^22.22.3 || ^24.15.0 || ^26.0.0`; перед созданием package manifest матрицу нужно перепроверить.
