# Frontend аутентификации и безопасности аккаунта (Фаза 4, Этап C2)

Реализация находится в `web/src/app/core/auth/`, страницах `web/src/app/pages/auth-*`, `account-security` и shell `web/src/app/app.*`. Маршруты и backend-контракт не изменяются. Внешние runtime-зависимости не добавляются.

## Состояние и XSRF

`AuthService` хранит аккаунт и признак загрузки сессии только в Angular signals. Вычисляемые признаки: `isAuthenticated`, `isAdmin`, `isModerator`, `roles`. MFA ticket, reset/confirm token и reauth token не записываются в `localStorage`/`sessionStorage`; reauth token не выводится в интерфейс.

`AuthApiService` выполняет каждый изменяющий запрос последовательно:

1. `GET /api/v1/auth/antiforgery` — backend ставит cookie `XSRF-TOKEN` и возвращает `{ token }`.
2. `POST` на нужный `/api/v1/auth/...` с явным заголовком `X-XSRF-TOKEN: <token>` и JSON body.

В браузере используются относительные URL через `apiUrl`; Angular `withXsrfConfiguration` остаётся дополнительным штатным слоем. Reset/confirm/MFA tickets передаются только в JSON body, не в query API.

`GET /session` вызывается в shell только в браузере. Поэтому SSR публичных страниц не делает лишний account-запрос и не зависит от cookie browser → Node. После входа и успешного MFA аккаунт обновляется из ответа; logout и 401 защищённых вызовов очищают локальное состояние.

## Страницы и состояния

- `/login`: credentials → MFA TOTP/recovery → обязательная настройка MFA → показ recovery codes → явное продолжение. `returnUrl` принимается только как same-origin путь, начинающийся с одного `/`; protocol-relative, absolute, javascript и backslash-варианты отклоняются.
- `/register`: display name, email, новый пароль с индикатором только длины; после 202 показывается серверное нейтральное сообщение и повторная отправка письма.
- `/confirm-email`: автоматического POST нет ни на SSR, ни при открытии ссылки в браузере. Явная кнопка «Подтвердить email» исключает сжигание одноразового токена почтовыми префетчерами. При неполной/недействительной ссылке доступна нейтральная повторная отправка.
- `/forgot-password`: нейтральный ответ сервера не раскрывает существование аккаунта.
- `/reset-password`: без `userId`/`token` форма недоступна; успех сообщает об обновлении пароля и завершении старых сессий.
- `/account/security`: CSR; проверка сессии, настройка/отключение MFA, recovery codes, повторная проверка пароля и список/отзыв сессий. Отзыв текущей сессии повторно загружает session status и переводит shell в гостевое состояние. Для `Admin` отказ 403 объясняется запретом отключения MFA.

## Доступность и безопасность форм

- Один `h1` на страницу/шаг, нативные `form`, `label for`, `button`, видимый фокус и основные цели не менее 44×44 CSS px.
- `novalidate` заменяет нативные всплывающие сообщения управляемыми русскими ошибками. После submit ошибки связываются через `aria-invalid`/`aria-describedby`, сводка получает фокус; при вводе фокус не перехватывается.
- При смене шага входа фокус переходит на `h1[tabindex="-1"]`; неактивные шаги удаляются из DOM и tab order.
- Пароли используют `current-password`/`new-password`, показ пароля — `type="button"` с `aria-pressed`, `aria-label`, `aria-controls`.
- TOTP — одно текстовое поле `type="text"`, `inputmode="numeric"`, `autocomplete="one-time-code"`, `pattern="[0-9]{6}"`, `maxlength="16"`. Перед отправкой удаляются пробелы/дефисы, поэтому полная вставка не обрезается. Paste и менеджеры паролей не блокируются; CAPTCHA нет.
- Пользовательские и серверные строки выводятся Angular-интерполяцией. `innerHTML`, `eval`, trust-bypass и запрет paste не используются.
- Ключи настройки и recovery codes переносятся через `overflow-wrap: anywhere`; мобильная ширина 320 CSS px не требует горизонтального скролла.
- `--error-text`: `#873f4b` в light и `#e5aab5` в dark. Контраст с `--bg`/`--surface`: 6.70/7.15 в light и 9.33/8.34 в dark; с фоном alert — 5.78/6.21 соответственно (норма обычного текста ≥4.5:1).

## SEO

`SeoService` задаёт canonical без query. `/login` и `/register` используют `index, follow`; `/forgot-password`, `/reset-password`, `/confirm-email` — `noindex, follow`; `/account/security` — `noindex, nofollow`. Заголовки соответствуют route title.

## Проверки

Команды выполняются из `web/` с portable Node `v24.15.0`:

```bash
npm run test:ci
npm run build
```

Unit/component тесты используют `HttpTestingController` и моки `AuthService`; живой backend не требуется. Проверяются последовательность antiforgery → POST, явный XSRF header, JSON-only reset token, generic login error, MFA/paste/recovery codes, отсутствие auto-confirm на SSR, неполный reset, гостевой кабинет, сессии, admin MFA 403, shell login/logout и safe return URLs.

Сборка сохраняет lazy loading всех auth-страниц. Собранный SSR фактически проверен HTTP-запросами на временном порту 4235: `/login`, `/register`, `/forgot-password`, `/reset-password` и `/confirm-email` возвращают 200 с формами, canonical без query и ожидаемыми robots; сервер остановлен, порт освобождён.

Визуальный desktop/mobile проход во встроенном браузере не завершён: при background-запуске и `ng serve`, и собранного SSR отдельные HTTP-подключения к 4235 зависали (`curl` timeout, browser `ERR_CONNECTION_TIMED_OUT`). Оба процесса остановлены. Интеграция с живым backend, визуальный desktop/mobile проход и ручная проверка NVDA/VoiceOver остаются отдельными этапами приёмки; unit-тесты и успешная foreground SSR-проверка их не заменяют.
