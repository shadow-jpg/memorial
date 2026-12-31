# Backend foundation (A1, Фаза 2)

## Стек и структура

Backend — модульный монолит на .NET 10 / ASP.NET Core с PostgreSQL и S3-совместимым хранилищем. Solution содержит:

- `src/Memorial.Api` — единственный хост `Microsoft.NET.Sdk.Web`;
- `tests/Memorial.Tests` — xUnit и `Microsoft.AspNetCore.Mvc.Testing`;
- `compose.yaml` — только PostgreSQL, MinIO и одноразовая инициализация bucket;
- `.github/workflows/ci.yml` — backend build/format/test и frontend build/test.

Внутри хоста модули расположены в `Modules/<Module>/{Domain,Application,Infrastructure,Api}`: `Identity`, `Archive`, `Catalog`, `Publishing`, `Media`, `Reading`, `Moderation`, `Recommendations`, `Gamification`. Общие EF Core и инфраструктурные сервисы находятся в `Infrastructure`, контракты без инфраструктурных зависимостей — в `Shared` или `Application` соответствующего модуля.

Мемориальный архив остаётся отдельным модулем `Archive`: политика `MemorialEditorOnly` не включает обычную роль `User`. Этап A1 не реализует публикации, удаление, моратории или читалку; их продуктовые инварианты не считаются внедрёнными этим каркасом.

## Запуск и конфигурация

```bash
dotnet tool restore
dotnet restore Memorial.sln
dotnet ef database update --project src/Memorial.Api --startup-project src/Memorial.Api
dotnet run --project src/Memorial.Api
```

Development использует `src/Memorial.Api/appsettings.Development.json`. Вне репозитория конфигурация переопределяется стандартными env-переменными ASP.NET Core:

- `ConnectionStrings__DefaultConnection` — строка подключения Npgsql;
- `S3__Endpoint`, `S3__Bucket`, `S3__PublicBaseUrl`;
- `S3__AccessKey`, `S3__SecretKey` — только env/user-secrets/менеджер секретов;
- `Security__RequireHttps`, `Security__CookieSecurePolicy`;
- `ForwardedHeaders__Enabled`, `ForwardedHeaders__KnownProxies__0`.

Локальный `.env` не читается приложением автоматически: `.env.example` показывает имена переменных, которые нужно экспортировать в shell или задать через user-secrets. Настоящие секреты в Git не записываются.

`EnableRetryOnFailure` намеренно не включён. Следующие этапы могут использовать явные `BeginTransactionAsync` и собственные транзакционные границы без необходимости оборачивать всё в retrying execution strategy. Повтор transient-ошибок, если понадобится, проектируется отдельно вокруг идемпотентной операции.

## EF Core и добавление сущностей

`MemorialDbContext` наследует `IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>`, регистрирует `pg_trgm` и вызывает `ApplyConfigurationsFromAssembly`. Для новой сущности:

1. Добавить класс в `Modules/<Module>/Domain`.
2. Добавить `IEntityTypeConfiguration<T>` в `Modules/<Module>/Infrastructure`.
3. Использовать `db.Set<T>()` в сервисах. Добавлять `DbSet` или менять `OnModelCreating` не требуется.
4. Создать миграцию:

```bash
dotnet ef migrations add <Name> --project src/Memorial.Api --startup-project src/Memorial.Api
```

Миграции находятся в `Infrastructure/Persistence/Migrations`. Используется `UseSnakeCaseNamingConvention`; таблица истории на PostgreSQL называется `__EFMigrationsHistory`, её столбцы — `migration_id` и `product_version`. Identity-схема входит в `InitialCreate`.

`RoleSeeder.SeedAsync` идемпотентно создаёт `User`, `Moderator`, `MemorialEditor`, `LegalReviewer`, `Admin` через `RoleManager`. В Development он вызывается при старте после того, как разработчик применил миграции. В Production его нужно вызвать явно в управляемом migration/bootstrap-процессе. Пользователи и пароли не сидируются.

## Identity / BFF

Аутентификация использует `IdentityConstants.ApplicationScheme`, `AddIdentityCore`, `AddIdentityCookies` и `SignInManager`. Имя session cookie — `Memorial.Auth`; она `HttpOnly`, `SameSite=Lax`, `Path=/`. `SecurePolicy` задаётся `Security:CookieSecurePolicy`, по умолчанию `SameAsRequest` для локального HTTP.

Для Stage C:

- вход выполнять через `SignInManager.PasswordSignInAsync` или `SignInManager.SignInAsync(user, isPersistent)`;
- не создавать параллельную схему `CookieAuthenticationDefaults.AuthenticationScheme`;
- если нужен прямой вызов, использовать `HttpContext.SignInAsync(IdentityConstants.ApplicationScheme, principal)` с principal из `SignInManager.CreateUserPrincipalAsync(user)`, чтобы включить роли;
- `GET /api/v1/account/me` возвращает `{ userId, email, displayName, roles }` текущей сессии.

Для `/api/*` cookie events не делают HTML redirect: отсутствие аутентификации даёт `401`, недостаток прав — `403`.

Зарегистрированные политики:

- `ModerationPolicy`: `Moderator` или `Admin`;
- `AdminOnly`: `Admin`;
- `MemorialEditorOnly`: `MemorialEditor` или `Admin`;
- `LegalReviewerOnly`: `LegalReviewer` или `Admin`;
- `RequireConfirmedEmail`: аутентифицированный пользователь с `ApplicationUser.EmailConfirmed=true`; handler получает пользователя через `UserManager`. Stage C может заменить чтение БД на проверку свежего claim, сохранив requirement и имя политики.

Эти роли не расширяют полномочия: модератор не получает delete API, а `MemorialEditor` не получает прав hard delete. Такие команды реализуются с отдельной backend-проверкой владельца и прав в следующих этапах.

## Antiforgery / XSRF flow

`ApiAntiforgeryMiddleware` проверяет все `POST`, `PUT`, `PATCH`, `DELETE` под `/api`, включая login и будущую публичную copyright-жалобу. `[IgnoreAntiforgeryToken]` является явной точкой исключения и должен применяться только после отдельного security review.

1. Клиент вызывает `GET /api/v1/auth/antiforgery` с cookies (`credentials: include` при другом origin).
2. Endpoint через `IAntiforgery.GetAndStoreTokens` ставит cookie `XSRF-TOKEN` (`HttpOnly=false`, `SameSite=Lax`) и возвращает `{ "token": "..." }`.
3. Перед unsafe-запросом клиент отправляет токен из JSON или значение cookie в заголовке `X-XSRF-TOKEN`.
4. Session cookie и XSRF cookie передаются вместе с запросом. Отсутствующий/неверный токен даёт `400 application/problem+json` без раскрытия деталей проверки.

Тестовый `tests/Memorial.Tests/ApiClient.cs` автоматически выполняет этот flow и сохраняет cookies через `WebApplicationFactoryClientOptions.HandleCookies=true`.

## S3

`Modules/Media/Application/IObjectStorage.cs` определяет:

- `CreateUploadUrlAsync(key, contentType, expires, ct)` — presigned PUT и обязательный `Content-Type`;
- `CreateDownloadUrlAsync(key, expires, ct)` — presigned GET;
- `DeleteAsync`, `GetMetadataAsync`, `ExistsAsync`;
- `UploadStreamAsync` — серверная загрузка приватных файлов/evidence;
- `GetPublicUrl` — только для объектов, действительно предназначенных для публичной выдачи.

`S3ObjectStorage` использует `AmazonS3Client` с `ServiceURL`, `ForcePathStyle=true`, настраиваемыми `Region` и `UseSsl`. Presigned lifetime должен быть положительным и не превышать 7 дней; приложение должно выбирать короткий TTL. Клиент создаётся лениво, поэтому пустой S3 config не мешает старту и `/health/live`; вызов S3-метода без конфигурации выдаёт понятное исключение.

Бинарные данные и Base64 в PostgreSQL не сохраняются. Черновики и evidence должны использовать приватный bucket и авторизацию/presigned GET, не `GetPublicUrl`. Проверки MIME/сигнатуры, размера, мегапикселей, EXIF, случайные ключи и связи `WorkPartMedia` относятся к этапу медиа, а не к этой транспортной абстракции.

Compose profile `init` создаёт `memorial-media` и `memorial-private`:

```bash
docker compose up -d postgres minio
docker compose --profile init run --rm minio-init
```

## HTTP, логи и health

- JSON-контракты используют camelCase; enum сериализуются строками camelCase через `JsonStringEnumConverter(JsonNamingPolicy.CamelCase)`.
- `X-Correlation-Id` принимается, если это не более 128 печатных ASCII-символов без пробелов; иначе создаётся 32-символьный hex GUID. Значение возвращается в response и входит в logging scope.
- Встроенный JSON console logger включён с scopes. Пароли, токены, секреты, полные приватные тексты и контакты запрещено помещать в structured state или exception messages.
- Необработанные ошибки проходят через `IExceptionHandler` и `application/problem+json`; stack trace наружу не возвращается, correlation ID включён в ответ.
- `/health/live` не обращается к БД, `/health/ready` проверяет PostgreSQL через `CanConnectAsync`. Строка подключения и детали инфраструктуры не возвращаются.
- OpenAPI мапится только в Development.
- `Security:RequireHttps=true` включает HTTPS redirect и HSTS вне Development. Kestrel HTTPS ограничен TLS 1.2/1.3, предпочтителен TLS 1.3.
- Forwarded headers обрабатываются только при `ForwardedHeaders:Enabled=true` и только от явно перечисленных `KnownProxies`; в Development доверие произвольным proxy-заголовкам не включено.
- Production требует постоянный защищённый ASP.NET Core Data Protection key ring, вынесенный из ephemeral контейнера; его резервное восстановление проверяется отдельно в Фазе 9.

## Интеграционные тесты

Тесты не используют InMemory, SQLite или Testcontainers. `MEMORIAL_TEST_POSTGRES` принимает обычную Npgsql-строку подключения к административной БД; `Database` принудительно заменяется на `postgres`. Значение по умолчанию:

```text
Host=localhost;Port=55432;Database=postgres;Username=postgres;SSL Mode=Disable
```

Каждый fixture создаёт `memorial_test_<hex>`, применяет `MigrateAsync` и `RoleSeeder`, передаёт connection string в `WebApplicationFactory<Program>` через `UseSetting`, а при dispose удаляет базу `DROP DATABASE ... WITH (FORCE)`. Для другого сервера достаточно задать `MEMORIAL_TEST_POSTGRES`, не меняя код.

```bash
dotnet test Memorial.sln -c Release
```

## Backup / restore rehearsal

`scripts/backup.ps1` выполняет custom-format `pg_dump` и проверяет архив через `pg_restore --list`. `scripts/restore-rehearsal.ps1` восстанавливает архив в `memorial_restore_test_<hex>`, проверяет public tables и `InitialCreate`, затем удаляет временную БД в блоке `finally`. Пароль при необходимости передаётся только через `PGPASSWORD` или локальный `trust`; `--no-password` запрещает интерактивный ввод.

Оба скрипта вызывают локальные клиентские утилиты из `-PgBinPath` (по умолчанию `$env:ProgramFiles\PostgreSQL\18\bin`, не `docker exec`). Дефолтные порты (`55432`) совпадают с `.env.example`, но дефолтная `-Database memorial_dev` отличается от `POSTGRES_DB=memorial` в compose — для compose-БД передавайте `-Database memorial -Username memorial`. Сам `compose.yaml` пробрасывает `POSTGRES_PASSWORD`, но не `POSTGRES_HOST_AUTH_METHOD`: trust-режим задаётся только в отдельном контейнере через `docker run -e POSTGRES_HOST_AUTH_METHOD=trust ...` (см. `README.md`). Поле `TemporaryDatabaseRemoved = $true` в выводе `restore-rehearsal.ps1` формируется внутри `try` до выполнения `finally`, поэтому при падении удаления скрипт завершится исключением после уже выведенного объекта.

```powershell
$backup = & ./scripts/backup.ps1 -Database memorial_dev   # или -Database memorial для дефолтного compose
& ./scripts/restore-rehearsal.ps1 -BackupFile $backup.BackupFile -Port 55432
```

При проверке A1 на `localhost:55432` архив содержал 43 записи; restore дал 8 public tables и 1 запись `InitialCreate`, временная база была удалена. Это rehearsal только PostgreSQL: S3, KMS и Data Protection key ring проверяются отдельно перед production release.
