# Контракт API фазы 4 (Auth / Accounts / Security) — зафиксирован координатором

Формат: JSON camelCase, enum строками camelCase. Все unsafe-запросы `/api` требуют XSRF: сначала `GET /api/v1/auth/antiforgery` (ставит cookie `XSRF-TOKEN` и возвращает `{ token }`), затем заголовок `X-XSRF-TOKEN: <token>` (Angular HttpClient делает это автоматически для относительных URL, если cookie уже выставлена — поэтому перед первым POST на свежей странице фронт ВСЕГДА делает GET antiforgery). Ни один токен (reset, confirm, mfaTicket, reauthToken) НЕ передаётся в query string `/api/...` — только в JSON body (чтобы не попадать в URL-логи).

## Типы

```ts
interface AccountDto {
  userId: string;
  email: string | null;
  displayName: string;
  roles: string[];           // 'User' | 'Moderator' | 'MemorialEditor' | 'LegalReviewer' | 'Admin'
  emailConfirmed: boolean;
  twoFactorEnabled: boolean;
}
```

`GET /api/v1/account/me` (Authorize): существующие `userId, email, displayName, roles` СОХРАНЯЮТСЯ, добавляются `emailConfirmed, twoFactorEnabled` — итог ровно `AccountDto`. Гостю 401 без редиректа.

## Endpoints (префикс `/api/v1/auth`, все XSRF-защищены на POST)

1. `POST /register` (AllowAnonymous), body `{ email, password, displayName }` → **202** `{ message: string, requiresEmailConfirmation: true }` ВСЕГДА одинаковый ответ (не раскрывает занят ли email). Невалидный email или слабый/распространённый пароль (<15 символов, нет NIST-стойкости) → **400** ProblemDetails с `detail`/`errors` о пароле/email (без ссылки на существование email). Пароль хэшируется **Argon2id** PHC-строкой. Роль `User` выдаётся. Письмо подтверждения через `IEmailSender` содержит ссылку `{PublicSite:BaseUrl}/confirm-email?userId={userId}&token={Uri.EscapeDataString(token)}` (или `code` — договоримся строго `token` в query параметре фронта и `userId`).
2. `POST /confirm-email` (AllowAnonymous), body `{ userId: string, token: string }` → **200** `{ confirmed: true, message: string }` (повтор для уже подтверждённого — идемпотентный 200 или 400, зафиксируй 200 идемпотентно для уже подтверждённого userId если токен ещё валиден, иначе 400; проще: уже подтверждённый пользователь → всегда 200 `{ confirmed: true }`). Неверный/истёкший токен → **400** ProblemDetails.
3. `POST /resend-confirmation` (AllowAnonymous), body `{ email: string }` → **202** `{ message: string }` всегда одинаковый.
4. `POST /login` (AllowAnonymous), body `{ email: string, password: string, rememberMe?: boolean }` →
   - **200** `{ status: "authenticated", account: AccountDto, mfaTicket: null, expiresAt: null }` + HttpOnly cookie `Memorial.Auth` (`Secure` по конфигу, `SameSite=Lax`).
   - **200** `{ status: "mfaRequired", account: null, mfaTicket: string, expiresAt: string }` — пароль верный, у пользователя включена MFA; cookie НЕ выдаётся до проверки кода.
   - **200** `{ status: "mfaSetupRequired", account: null, mfaTicket: string, expiresAt: string }` — пользователь с ролью `Admin` без настроенной MFA: полная сессия не выдаётся, ticket позволяет ТОЛЬКО настроить и подтвердить MFA.
   - **401** ProblemDetails при неверных email/пароле и lockout — одинаковый текст («Неверный email или пароль.»), не раскрывает существование аккаунта. Если пароль верный, но email не подтверждён → **403** ProblemDetails с `code`/`extensions.code = "email_not_confirmed"` и понятным `title`/`detail` «Подтвердите email» (фронт показывает сообщение и кнопку повторной отправки письма).
5. `POST /mfa` (AllowAnonymous), body `{ ticket: string, code: string }` (TOTP 6 цифр) → **200** `{ status: "authenticated", account: AccountDto, mfaTicket: null, expiresAt: null }` + cookie `Memorial.Auth`; неверный код/просроченный ticket → **401**. `mfaTicket` одноразовый (consumes on success).
6. `POST /mfa/recovery` (AllowAnonymous), body `{ ticket: string, recoveryCode: string }` → как `/mfa` (одноразовый recovery code из таблицы хэшей; успешный расходует код и гасит ticket).
7. `POST /mfa/setup` — доступен либо по валидному `mfaTicket` из ответа `mfaSetupRequired`/`mfaRequired`, либо авторизованному пользователю (Authorize cookie). Body `{ ticket?: string | null }` → **200** `{ sharedKey: string, otpauthUri: string }` (base32 ключ из `UserManager.GetAuthenticatorKeyAsync` или созданный `ResetAuthenticatorKeyAsync`, `otpauth://totp/Memorial:email?secret=...&issuer=Memorial`).
8. `POST /mfa/enable` — body `{ code: string, ticket?: string | null }` (проверка кода через Identity TOTP provider `TokenOptions.DefaultAuthenticatorProvider`) →
   - если вызывался по `ticket` (незалогиненный pending) → **200** `{ status: "authenticated", account: AccountDto, recoveryCodes: string[] | null }` + выставляет cookie `Memorial.Auth` (полный вход после включения MFA).
   - если вызывался по существующей cookie-сессии → **200** `{ status: "enabled", account: AccountDto, recoveryCodes: string[] | null }` (cookie уже есть).
   - при неверном коде → **400/401**.
9. `POST /mfa/disable` (Authorize), body `{ code: string }` — проверяет TOTP код, выключает MFA и регенерирует ключ → **200** `{ status: "disabled" }`; для пользователей с ролью `Admin` → **403** (MFA администраторов отключить нельзя).
10. `POST /logout` (Authorize), без тела → **204** (гасит cookie `Memorial.Auth` и помечает текущую `UserSession` отозванной).
11. `POST /forgot-password` (AllowAnonymous), body `{ email: string }` → **202** `{ message: string }` ВСЕГДА одинаковый (не раскрывает email). Для существующего активного email письмо содержит ссылку `{PublicSite:BaseUrl}/reset-password?userId={userId}&token={Uri.EscapeDataString(resetToken)}` (token — Identity `GeneratePasswordResetTokenAsync` или собственный хэшированный одноразовый — выбери Identity token, т.к. `ResetPasswordAsync` инвалидирует SecurityStamp и одноразовость проверяется). Email приватный и не логируется целиком (в логах можно маску/не логировать адрес).
12. `POST /reset-password` (AllowAnonymous), body `{ userId: string, token: string, newPassword: string }` → **200** `{ reset: true }`; неверный/использованный токен или слабый пароль → **400** (не раскрывает лишнего). После успеха отзываются активные сессии пользователя (`UserSession.RevokedAt` + SecurityStamp обновлён).
13. `GET /session` (AllowAnonymous) → **200** всегда: гостю `{ authenticated: false, account: null }`; авторизованному (и неотозванной сессии) `{ authenticated: true, account: AccountDto }`.
14. `GET /sessions` (Authorize) → **200** массив `UserSessionDto[]`: `{ id: string, createdAt: string, lastSeenAt: string, expiresAt: string, current: boolean, userAgent: string | null }` (`userAgent` — укороченная безопасная строка ≤200 символов без лишних данных, nullable).
15. `POST /sessions/revoke` (Authorize), body `{ sessionId: string }` → **204** (отзывает ТОЛЬКО сессию того же пользователя — попытка отозвать чужую → **403/404**; если отозвана текущая — выходит из cookie). В БД таблица сессий проверяется cookie `OnValidatePrincipal`, чтобы отзыв сессии реально переставал работать сразу (тест: после revoke следующий запрос `/account/me` даёт 401).
16. `POST /reauthenticate` (Authorize), body `{ password: string }` → **200** `{ reauthToken: string, expiresAt: string }` (случайные 32 байта, в БД хэш SHA-256, TTL 10 минут, `Purpose = "reauth"`; фаза 5 будет принимать его для hard delete опубликованной книги). Неверный пароль → **403**.

## Dev/Testing-only helpers (НЕ маппятся в Production; тестом проверить отсутствие/404 в `Production`)

Под префиксом `/api/v1/dev`:
- `GET /captured-emails?to=<email>` → **200** массив `{ to, subject, textBody, sentAtUtc }` отсортированный от новых к старым (`textBody` — полное тело письма со ссылками/токенами для локального E2E и тестов; в логи HTTP-приложения тело письма не пишется). Хранится в потокобезопасном in-memory sink `ICapturedEmailStore` (singleton, ограниченный ring-buffer последних ~200 писем), куда `Development`/`Testing` `IEmailSender` складывает письма.
- `POST /test-role-grant` body `{ email, role }` → **204** (выдаёт существующему пользователю роль из `MemorialRoles.All`, без пароля — только для локального E2E в Dev/Testing; если user не найден → 404). XSRF применяется и к ним.

## Политики и правила для остальных модулей

- Существующие политики из `AuthorizationPolicies` (`ModerationPolicy`, `AdminOnly`, `MemorialEditorOnly`, `LegalReviewerOnly`, `RequireConfirmedEmail`) сохраняются; `RequireConfirmedEmail` уже работает через `RequireConfirmedEmailHandler`.
- Cookie `OnValidatePrincipal`: проверяет, что `session_id` claim существует в `UserSession` и не отозван (и не истёк `ExpiresAt`), и что у пользователя `SecurityStamp` совпадает (стандартный `SecurityStampValidator` уже делает часть — не отключай его без нужды, вызывай базовый делегат если переопределяешь `OnValidatePrincipal`!).
- Пароли: `Options.Password.RequiredLength = 15`, `RequiredUniqueChars = 1`, `RequireDigit/Uppercase/Lowercase/NonAlphanumeric = false`, `Options.Lockout.MaxFailedAccessAttempts` разумный (например 5 за 5 минут), `UserRequiresUniqueEmail = true`. `IPasswordHasher<ApplicationUser>` — Argon2id (`m=19456, t=2, p=1`, 16-байт соль, 32-байт хэш, PHC строка `$argon2id$v=19$m=19456,t=2,p=1$...`), в тесте проверить `user.PasswordHash.StartsWith("$argon2id$")` и что `UserManager.CheckPasswordAsync` принимает правильный и отвергает неверный.
- Rate limits: встроенный `Microsoft.AspNetCore.RateLimiting`, `AddRateLimiter` + `app.UseRateLimiter()` до `MapControllers`. Политики на контроллерах атрибутом `[EnableRateLimiting("auth")]` для login/register/forgot-password/reset-password/mfa (partition key: `user`/IP по безопасному ключу, permit limit из конфига `RateLimiting:AuthPermitLimit` default 20 за 5 мин с `QueueLimit = 0`, в `Testing` default высокий например 10000, если конфиг явно не задан — тогда тест с заданным `RateLimiting:AuthPermitLimit = 3` получает 429 и заголовок `Retry-After`!). Глобальный лимит не должен мешать остальным тестам.
- Криптография данных: `IFieldEncryptionService` AES-256-GCM envelope с DEK на операцию, `IKekProvider` (`LocalKmsKekProvider` из `Crypto:LocalKekBase64` 32-байт ключа base64 — в Development/Testing если ключ пуст, генерирует случайный ключ на процесс и пишет warning, в Production при пустом кидает при первом вызове/старте — задокументировать). Формат сохранённого значения самодостаточный версионированный (включает formatVersion, kmsKeyId, wrappedDek, nonce, tag, ciphertext), AAD = переданный контекст + formatVersion. Nonce каждый раз из `RandomNumberGenerator.GetBytes(12)`.
