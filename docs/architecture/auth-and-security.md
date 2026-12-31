# Аккаунты и безопасность: реализация фазы 4

## Общая модель

Backend использует ASP.NET Core Identity с cookie `Memorial.Auth` и BFF-подходом. Cookie `HttpOnly`, `SameSite=Lax`, `SecurePolicy` задаётся через `Security:CookieSecurePolicy`. API не перенаправляет гостя на HTML-страницу: возвращаются 401/403. Все unsafe `/api`-запросы проходят `ApiAntiforgeryMiddleware`; request token получается через `GET /api/v1/auth/antiforgery` и передаётся в `X-XSRF-TOKEN`.

Миграция `20261231073330_AddIdentitySecurity` добавляет таблицы `user_session` и `auth_one_time_token`. Центральный `MemorialDbContext` обнаруживает их `IEntityTypeConfiguration` через `ApplyConfigurationsFromAssembly`.

## Пароли

`Argon2PasswordHasher` использует managed-библиотеку `Isopoh.Cryptography.Argon2` 2.0.0. Формат:

```text
$argon2id$v=19$m=19456,t=2,p=1$<base64-no-pad-salt-16>$<base64-no-pad-hash-32>
```

Проверка разбирает параметры из PHC-строки. Если алгоритм, версия, m/t/p, длина соли или выхода отличаются от целевых, успешная проверка возвращает `SuccessRehashNeeded`.

Политика Identity: длина 15–128 символов, уникальный email, пять неудачных попыток и lockout на пять минут, подтверждённый email для входа. Обязательных классов символов нет. Дополнительный валидатор отклоняет встроенный список распространённых паролей без учёта регистра и значения менее чем с пятью разными символами.

## Сессии и claims

При полном входе `AuthSessionService` сначала создаёт `user_session`, затем помещает её Guid в scoped `SessionIdAccessor` и вызывает `SignInManager.SignInAsync`. `AppUserClaimsPrincipalFactory` добавляет в principal:

- `session_id` — Guid записи `user_session`;
- `email_verified` — `true`/`false`;
- стандартные Identity claims и роли.

Для `rememberMe=false` серверный срок сессии — 12 часов, для `rememberMe=true` — 30 дней. Общий cookie lifetime — 30 дней со sliding expiration; не-persistent cookie не получает постоянного срока хранения, но в любом случае ограничивается `user_session.expires_at`.

`OnValidatePrincipal` сначала выполняет сохранённый Identity `SecurityStampValidator`, затем `CookieSessionValidation` в отдельном DI scope проверяет соответствие `session_id` и пользователя, `revoked_at IS NULL` и `expires_at > now`. При неуспехе principal отклоняется. `last_seen_at` обновляется не чаще одного раза в пять минут. Logout, revoke и смена пароля поэтому действуют на следующий запрос без ожидания cookie expiration.

## Одноразовые токены

`auth_one_time_token` хранит только SHA-256 hex случайных 32 байт. Сырое значение передаётся клиенту как base64url. Поля: `id`, `user_id`, `purpose`, `token_hash`, необязательный несекретный `payload`, `created_at`, `expires_at`, `consumed_at`.

- `mfa`: TTL пять минут; payload сохраняет только признак `rememberMe`; атомарно расходуется после успешного TOTP/recovery/enable.
- `reauth`: TTL десять минут; выдаётся после повторной проверки пароля для последующих чувствительных операций фазы 5.

Пароли, reset/confirm tokens и содержимое писем в эту таблицу и в логи не записываются.

## HTTP API

Контрактный префикс — `/api/v1/auth`; DTO используют camelCase.

| Метод | Успех | Основные ошибки |
|---|---|---|
| `POST /register` | 202, одинаковый ответ для нового/существующего email | 400 для невалидных данных |
| `POST /confirm-email` | 200; уже подтверждённый email идемпотентно 200 | 400 для неверного токена |
| `POST /resend-confirmation` | 202, одинаковый ответ | — |
| `POST /login` | 200 `authenticated`, `mfaRequired` или `mfaSetupRequired` | 401 неверные данные/lockout; 403 `email_not_confirmed` |
| `POST /mfa` | 200 `authenticated` + cookie | 401 неверный код/ticket |
| `POST /mfa/recovery` | 200 `authenticated` + cookie | 401 неверный code/ticket |
| `POST /mfa/setup` | 200 `sharedKey`, `otpauthUri` | 401 без cookie или ticket |
| `POST /mfa/enable` | 200 `enabled` по cookie либо `authenticated` по ticket + recovery codes | 400 неверный код; 401 без субъекта |
| `POST /mfa/disable` | 200 `disabled` | 400 неверный код; 403 для Admin |
| `POST /logout` | 204, revoke текущей сессии + удаление cookie | 401 гостю |
| `POST /forgot-password` | 202, одинаковый ответ | — |
| `POST /reset-password` | 200 `{ reset: true }`, revoke всех сессий | 400 слабый пароль/неверный или использованный token |
| `GET /session` | 200 для гостя и пользователя | — |
| `GET /sessions` | 200 массив активных сессий | 401 гостю |
| `POST /sessions/revoke` | 204 | 404 для чужой/неизвестной сессии |
| `POST /reauthenticate` | 200 `reauthToken`, `expiresAt` | 403 неверный пароль |

`GET /api/v1/account/me` возвращает ровно `userId`, `email`, `displayName`, `roles`, `emailConfirmed`, `twoFactorEnabled`. Дополнительный аддитивный `GET /api/v1/account/confirmed-profile` возвращает тот же DTO под политикой `RequireConfirmedEmail`.

MFA использует стандартный Identity authenticator provider (RFC 6238, шесть цифр). Recovery codes генерируются и расходуются через `UserManager.GenerateNewTwoFactorRecoveryCodesAsync` и `RedeemTwoFactorRecoveryCodeAsync`. Администратор без MFA получает только пятиминутный setup ticket; полная cookie выдаётся после успешного `mfa/enable`. Privileged authorization policies дополнительно используют `RequireMfaHandler`.

## Email и dev helpers

Общий для последующих модулей интерфейс:

```csharp
Task SendAsync(string toEmail, string subject, string plainTextBody, CancellationToken cancellationToken = default);
```

Он находится в `Memorial.Api.Shared.Email.IEmailSender`. Development/Testing используют singleton `CapturedEmailSink` с потокобезопасной очередью последних 200 писем; наружу письма не отправляются. `ICapturedEmailStore.GetEmails(toEmail)` возвращает записи `CapturedEmail(to, subject, textBody, sentAtUtc)` от новых к старым. Production использует `SmtpEmailSender` и конфигурацию `Email:*`; секреты задаются переменными окружения, не репозиторием.

Только Development/Testing возвращают данные через:

- `GET /api/v1/dev/captured-emails?to=<email>`;
- `POST /api/v1/dev/test-role-grant` с XSRF.

В остальных окружениях оба маршрута возвращают 404 до выполнения прикладной логики.

## Field encryption для следующих фаз

`Memorial.Api.Shared.Cryptography.IFieldEncryptionService`:

```csharp
string Encrypt(string plaintext, string contextAad);
string Decrypt(string protectedValue, string contextAad);
```

`IKekProvider` предоставляет `KeyId`, `WrapDek(byte[])`, `UnwrapDek(byte[])`. Для каждой операции создаются новый 32-байтовый DEK и 12-байтовый nonce. Данные и DEK независимо шифруются AES-256-GCM с 16-байтовым tag. AAD данных — `field|{contextAad}|v1`; AAD обёртки DEK — `dek-wrap|{keyId}|v1`.

Самодостаточный формат:

```text
v1.{keyId}.{base64url(wrappedDek)}.{base64url(nonce)}.{base64url(tag)}.{base64url(ciphertext)}
```

`wrappedDek` — бинарный пакет `wrapNonce[12] || wrapTag[16] || encryptedDek[32]`. Таким образом сохраняются formatVersion, kmsKeyId, wrappedDek, nonce, tag и ciphertext. Неверный AAD, ключ, tag или ciphertext приводит к `CryptographicException`/`AuthenticationTagMismatchException`.

`LocalKmsKekProvider` читает `Crypto:LocalKekBase64` (ровно 32 байта) и `Crypto:LocalKeyId`. При пустом ключе Development/Testing создают временный процессный ключ с warning; Production стартует, но первое обращение к шифрованию выбрасывает понятное `InvalidOperationException`. Это локальный провайдер, а не замена managed KMS/HSM в production.

## Rate limits и proxy

Встроенный `Microsoft.AspNetCore.RateLimiting` применяет:

- глобальный fixed-window лимит по IP;
- политику `auth` по IP на auth POST actions, без ограничения GET antiforgery/session;
- независимый account/email fixed-window фильтр для дорогих auth операций.

429 содержит ProblemDetails и `Retry-After`. Основные настройки — `RateLimiting:GlobalPermitLimit`, `AuthPermitLimit`, `AccountPermitLimit` и соответствующие окна. Testing fixture задаёт высокие лимиты, а специальные тесты используют отдельные хосты с низкими значениями.

`ForwardedHeaders:Enabled` включает обработку X-Forwarded-For/Proto. Доверяются только `ForwardedHeaders:KnownProxies`; если список пуст — только IPv4/IPv6 loopback. Произвольные сети не разрешены. `Microsoft.AspNetCore.Hosting.Diagnostics` установлен в `Warning`, чтобы штатные request-finished логи не сохраняли query string frontend-ссылок с токенами.
