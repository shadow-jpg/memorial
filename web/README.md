# memorial-web

Каркас фронтенда Memorial (Angular 22, standalone, zoneless, signals, OnPush, SSR + hydration).

Подробная документация workspace: [`../docs/architecture/frontend-workspace.md`](../docs/architecture/frontend-workspace.md).

## Быстрый старт (Windows Git Bash)

Используется portable Node `24.15.0` из `.tools/node` (системный Node `24.14.0` ниже минимального для Angular 22):

```bash
export PATH="/c/Users/shadow/Desktop/WebSItes/Memorial/.tools/node:$PATH"
cd /c/Users/shadow/Desktop/WebSItes/Memorial/web

npm ci
npm start          # http://localhost:4200, прокси /api -> http://127.0.0.1:5080
npm run build      # browser + SSR сборка в dist/memorial-web
npm run test:ci    # однократный прогон Vitest в jsdom (без браузера)
```

Проверка собранного SSR-сервера (порт задаётся `PORT`, по умолчанию `4000`):

```bash
npm run build
PORT=4000 npm run serve:ssr:memorial-web
```
