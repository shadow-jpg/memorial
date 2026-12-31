---
name: memorial-reader-e2e
description: Сквозная проверка читалки и синхронизации позиции Memorial между экранами
whenToUse: При разработке или проверке читалки, IndexedDB, offline sync, настроек текста, изображений и новых редакций
---
# Memorial reader end-to-end

1. Прочитать `docs/architecture/reading-position.md` и требования читалки.
2. Основной якорь: `WorkVersionId + WorkPartId + BlockId + CharacterOffset`; номер строки, процент и scrollY только вспомогательны.
3. Проверить первую видимую строку после reload, desktop → mobile, поворот, 200% text, ширину/интервалы и 320 CSS px.
4. Дождаться шрифтов и размеров изображений; не красть фокус и не создавать неожиданную смену контекста.
5. Проверить новую редакцию и текстовый fallback без перехода к чужому произведению.
6. Проверить IndexedDB, offline queue, pagehide, идемпотентность и конфликт устройств; фоновая вкладка не даёт часов.
7. Проверить клавиатуру, NVDA/VoiceOver, status messages без aria-live на каждый scroll.
8. Если включён платный режим, один overlay не мешает pan-y, а разрешённая цитата копируется с источником.
9. Не выдавать упрощённый прототип block+ratio за проверку полного production CharacterOffset.
