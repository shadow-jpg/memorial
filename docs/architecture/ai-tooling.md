# AI-инструменты и проектные Skills

Проверено по официальной документации 2026-12-31.

## Модели

- Официальное имя: **K3.2 Flash**, model ID `k3.2-flash`; не `Kimi Flash 3.2`.
- Для архитектуры и сложного review: **K3.1 Pro**, model ID `k3.1-pro`.
- Для routine/research/parallel checks: K3.2 Flash.
- В Kimi Code обе поддерживают `low / high / max`, по умолчанию `high`; thinking отключать нельзя.
- Модель выбирается через Desktop model picker или CLI `/model`. Не записывать непроверенный alias.
- Отсутствие списка моделей в AGENTS.md не означает устаревание проекта. Модель — настройка запуска, не архитектурный инвариант.
- Silent fallback не считается гарантией. Фактическую модель проверять в Console → Usage history → Model calls.
- Смена модели/effort сбрасывает context cache; в рамках одной сессии не переключаться без необходимости.

Источник: [Kimi Code Model Configuration](https://www.kimi.com/code/docs/en/kimi-code/models.html).

## Skills Memorial

Существующие:

- `modern-web-guidance` — перед любым HTML/CSS/client JS.
- `premium-ui-design` — визуальная система и обязательный desktop/mobile review.
- `code-image-generation` — только настоящие дизайн-активы, не подмена архивных фото/рукописей.
- Chrome DevTools/a11y/performance/cookie skills — фактические браузерные проверки.

Проектные Skills в `.agents/skills/`:

- `memorial-invariants-review` — архив, права, удаление, мораторий и достижения.
- `memorial-authz-moderation-test` — матрица ролей и copyright/moderation.
- `memorial-reader-e2e` — восстановление позиции на разных экранах и версиях.
- `memorial-media-security` — S3, внешние URL, SSRF, права и доступность.

Это закрывают главный пробел общих Skills: **специфичные инварианты Memorial**. До появления production-кода не нужен отдельный Skill с выдуманными соглашениями про несуществующие папки и команды.

Создание и приоритет Skills: [официальная документация](https://www.kimi.com/code/docs/en/kimi-code-cli/customization/skills.html).

## Запуск и разрешения

PlasticCore `kilo.json` относится к Kilo, а не напрямую к Kimi Code. Для Memorial создан проектный `.kimi-code/local.toml`:

- read-only Git разрешён;
- `git push` и remotes запрещены;
- shell по умолчанию требует проверки;
- отдельно разрешён только modern-web-guidance;
- секреты и глобальная конфигурация не переносятся.

Это управление approvals, не sandbox. После появления приложения можно точечно разрешить существующие `dotnet build/test` и `npm run build/test/lint`, сверив фактические scripts. Установка пакетов, миграции, Docker и публикация остаются отдельными решениями.

Источник: [Configuration files](https://www.kimi.com/code/docs/en/kimi-code-cli/configuration/config-files.html).
