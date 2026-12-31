# Memorial

Цифровой мемориал поэта **Валерия Егоровича Свистунова** и литературная платформа для публикации стихов, поэм, прозы, сборников и обычных книг. Мемориал — отдельный раздел, не домашняя страница.

## Продуктовые контуры

- **Мемориал:** биография, хронология, проверенные тексты и редакции, источники, рукописи, фотографии, аудио и премодерируемая книга памяти. Изменять архив могут только доверенные редакторы.
- **Литературный каталог:** единый аккаунт читателя и автора, публикация и модерация произведений, читалка, библиотека, рекомендации и достижения. Переход из мемориала — заметной кнопкой с иконкой книги в углу экрана.

## Предлагаемая платформа

- Backend: C#, ASP.NET Core, .NET 10 LTS, модульный монолит на старте.
- Frontend: Angular 22.x с SSR/prerender для публичных страниц и CSR для интерактивной читалки.
- Данные: PostgreSQL, включая полнотекстовый поиск, `pg_trgm` и структурированные блоки глав в `JSONB`.
- Медиа: S3-совместимое объектное хранилище; также планируется поддержка контролируемых внешних источников.

## Состояние

Фазы 2–8 реализованы кодом (модульный монолит `src/Memorial.Api` на .NET 10 + Angular 22 SSR в `web/`, тесты на реальном PostgreSQL, 351 backend-тест и 213 frontend-тестов зелёные на момент снимка); фазы 2–7 прошли независимые ревью с правками и живые Kestrel+SSR smoke. Фаза 9 (production release hardening) и открытый риск перекрытия интервалов чтения после остановленного Ревью G подробно описаны в [Оставшемся плане](docs/remaining-plan.md) и в `docs/phases.md`. Снимок проектных планов из Obsidian — в `docs/obsidian-snapshot/`.

Ключевые команды проверки:

- Backend (нужен PostgreSQL; строка задаётся через `ConnectionStrings__DefaultConnection`): `dotnet build Memorial.sln -c Release` и `dotnet test Memorial.sln -c Release`.
- Frontend в `web/` (Node `^22.22.3 || ^24.15.0`): `npm ci`, `npm run build`, `npm run test:ci`.

## Установка и локальный запуск

### Требования

- **.NET SDK 10** (`TargetFramework` — `net10.0`); локальный инструмент `dotnet-ef` восстанавливается из `.config/dotnet-tools.json` через `dotnet tool restore`.
- **Node.js** по `engines.node` в `web/package.json`: `^22.22.3 || ^24.15.0 || >=26.0.0`. В CI используется `24.15.0`; системный Node `24.14.0` не подходит — на этой машине используйте portable `.tools/node` или Node `24.15+` первым в `PATH`.
- **Docker** с Docker Compose для контейнеров PostgreSQL/MinIO (либо локальный PostgreSQL 18).
- **Клиентские утилиты PostgreSQL 18** (`pg_dump.exe`, `pg_restore.exe`, `psql.exe`) для backup/restore скриптов: по умолчанию ищутся в `$env:ProgramFiles\PostgreSQL\18\bin` (переопределяется параметром `-PgBinPath`).

### PostgreSQL и MinIO через Docker Compose

```bash
cp .env.example .env   # затем замените placeholder-пароли в .env на локальные
docker compose up -d postgres minio
docker compose --profile init run --rm minio-init   # создаёт bucket'ы memorial-media и memorial-private
```

- Порты публикуются только на `127.0.0.1`. В `.env.example` задано `POSTGRES_PORT=55432` (маппится на контейнерный `5432`); без `.env` `compose.yaml` использует `POSTGRES_PORT` по умолчанию `5432`. Постоянный том `postgres_data` монтируется в `/var/lib/postgresql` (PostgreSQL 18 хранит `PGDATA` в `/var/lib/postgresql/18/docker`).
- `compose.yaml` обязательно требует `POSTGRES_PASSWORD` и по умолчанию создаёт пользователя и БД `memorial` (`POSTGRES_USER` / `POSTGRES_DB`). При этом `ConnectionStrings__DefaultConnection` в `.env.example` и `appsettings.Development.json` указывает на `Database=memorial_dev;Username=postgres` — для работы с compose либо экспортируйте строку с `Username=memorial;Password=<POSTGRES_PASSWORD>;Database=memorial;SSL Mode=Disable` (или создайте БД `memorial_dev` и роль `postgres`), либо переопределите `POSTGRES_USER`/`POSTGRES_DB` до первой инициализации тома.
- **`.env` читает только Docker Compose, приложение его автоматически не загружает.** Для `dotnet run` и `dotnet ef` задайте `ConnectionStrings__DefaultConnection` (и `S3__*` при работе с медиа) через переменные окружения shell или `dotnet user-secrets`. Пароль и секреты в Git не коммитьте.
- `POSTGRES_HOST_AUTH_METHOD` в `compose.yaml` не пробрасывается: стандартный compose-запуск всегда работает по паролю.

### Локальный PostgreSQL с trust для тестов (только одноразовый контейнер)

Интеграционные тесты используют `MEMORIAL_TEST_POSTGRES` (дефолт `Host=localhost;Port=55432;Database=postgres;Username=postgres;SSL Mode=Disable`); фикстура создаёт и удаляет отдельные БД `memorial_test_<hex>`. Если нужен локальный Postgres без пароля на `localhost:55433` (как тестовый `memorial-test-pg`), поднимите выделенный одноразовый контейнер:

```bash
docker run -d --name memorial-test-pg \
  -e POSTGRES_USER=postgres \
  -e POSTGRES_PASSWORD=localdev \
  -e POSTGRES_HOST_AUTH_METHOD=trust \
  -e POSTGRES_INITDB_ARGS="--auth=trust" \
  -p 127.0.0.1:55433:5432 \
  -v memorial_test_pgdata:/var/lib/postgresql \
  postgres:18
```

И задайте переменную перед `dotnet test` (в PowerShell — `$env:MEMORIAL_TEST_POSTGRES = '...'`, в Git Bash — `export ...`):

```bash
export MEMORIAL_TEST_POSTGRES='Host=localhost;Port=55433;Database=postgres;Username=postgres;SSL Mode=Disable'
```

`trust` допустим только на локальной loopback-обвязке для одноразовых тестовых БД, никогда — для сетевых или production серверов.

### Backend: сборка, тесты, запуск

```bash
dotnet tool restore
dotnet build Memorial.sln
dotnet test Memorial.sln          # требует доступный PostgreSQL из MEMORIAL_TEST_POSTGRES
dotnet ef database update --project src/Memorial.Api --startup-project src/Memorial.Api
dotnet run --project src/Memorial.Api   # http://localhost:5080 (профиль http в launchSettings.json)
```

Health checks: `/health/live` и `/health/ready`. Подробнее — `docs/architecture/backend-foundation.md`.

### Frontend: сборка, тесты, запуск

```bash
# при системном Node ниже 24.15 предварительно: export PATH="/c/Users/shadow/Desktop/WebSItes/Memorial/.tools/node:$PATH"
cd web
npm ci
npm run build      # browser + SSR сборка в dist/memorial-web
npm run test:ci    # ng test --watch=false (Vitest + jsdom, браузер Chrome/Karma не требуется)
npm start          # ng serve на http://localhost:4200, прокси /api, /sitemap.xml, /rss.xml -> http://127.0.0.1:5080
```

Собранный SSR-сервер: `npm run serve:ssr:memorial-web` (слушает `PORT`, по умолчанию `4000`; базовый URL API для серверного рендера задаётся `API_INTERNAL_URL`, см. `docs/architecture/public-frontend.md`).

### Резервное копирование

```powershell
# Дефолты скрипта: -HostName localhost -Port 55432 -Database memorial_dev -Username postgres
$backup = & ./scripts/backup.ps1 -Port 55432 -Database memorial_dev
& ./scripts/restore-rehearsal.ps1 -BackupFile $backup.BackupFile -Port 55432
```

Скрипты используют `--no-password` (неинтерактивный режим): нужен `trust` или заранее заданная переменная окружения `PGPASSWORD`. `restore-rehearsal.ps1` создаёт временную БД `memorial_restore_test_<hex>` и удаляет её в `finally` — не запускайте его с правами/на серверах, где нельзя создавать и удалять БД.

## Материалы

- [Требования](docs/product/requirements.md)
- [Геймификация](docs/product/gamification.md)
- [Выбор Angular](docs/architecture/frontend.md)
- [Позиция чтения](docs/architecture/reading-position.md)
- [Хранение изображений](docs/architecture/media-storage.md)
- [Удаление книг и глав](docs/architecture/deletion-policy.md)
- [Модерация и моратории](docs/architecture/moderation-policy.md)
- [Защита данных и криптография](docs/security/cryptography.md)
- [Защита текстов и ограничение ИИ-сбора](docs/security/content-protection.md)
- [Жалобы на авторские права](docs/security/copyright-workflow.md)
- [SEO, доступность, антиспам и модерация](docs/operations/public-content-safety.md)
- [Биография Свистунова и источники](docs/research/svistunov-biography.md)
- [Цветовая система](design/color-system.md)
- [Дизайн-активы](design/README.md)
- [Интерактивные HTML-прототипы](design/prototypes/index.html)
- [Скриншоты светлой/тёмной/mobile тем](design/previews/README.md)
- [Фазовый план и фактический статус](docs/phases.md)
- [AI-инструменты и Skills](docs/architecture/ai-tooling.md)
