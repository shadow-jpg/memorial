---
type: project
status: discovery
source: 'C:\Users\shadow\Desktop\WebSItes\Memorial'
tags:
  - project
  - literature
  - memorial
---
# Memorial

## Фокус

Цифровой мемориал деду-поэту **Валерию Егоровичу Свистунову** и литературная платформа: посетители изучают биографию, архив и произведения без регистрации, а другие авторы публикуют стихи, поэмы, сборники и прозу через личный кабинет. Мемориал находится в отдельном разделе и не является домашней страницей.

## Текущее состояние

- Проведён параллельный анализ LitRes, Author.Today и Litnet («Лит-Эра»).
- Сформулирован состав MVP и границы мемориальной и пользовательской частей.
- Изучены решения PlasticCore из `C:\Users\shadow\Desktop\parallel-worlds`.
- Предложены C# / ASP.NET Core, модульный монолит и PostgreSQL; MongoDB на старте признана избыточной.
- Инициализирован Git и создана документированная основа в `C:\Users\shadow\Desktop\WebSItes\Memorial`; production-код приложения ещё не создавался, реализованы только документация, дизайн-актив и HTML/CSS/JS-прототипы.
- Выбран Angular 22.x; добавлены требования к обычным книгам, смешанному каталогу, изображениям, внешним медиа, достижениям и точной позиции чтения.
- Для книг и глав предусмотрены soft delete и необратимое удаление с двойным подтверждением.

## Следующие шаги

- [ ] Уточнить имя проекта, материалы архива и права на публикацию текстов, фото и аудио.
- [ ] Составить контентную модель мемориала и импортировать первый небольшой корпус произведений.
- [ ] Согласовать прототипы главной, страницы поэта, читалки и авторского кабинета.
- [ ] Начать реализацию по [[Notes/План MVP|плану MVP]].

## Материалы

- [[Research/Сравнение литературных платформ|Сравнение LitRes, Author.Today и Litnet]]
- [[Decisions/Архитектура|Архитектурное решение и переиспользование PlasticCore]]
- [[Notes/План MVP|План реализации MVP]]
- `docs/product/requirements.md` — полные требования в Git-проекте
- `docs/architecture/reading-position.md` — синхронизация первой видимой строки
- `docs/architecture/media-storage.md` — изображения и внешние хранилища
- `docs/architecture/deletion-policy.md` — soft/hard delete
- `docs/product/gamification.md` — названия и правила достижений
- `docs/architecture/frontend.md` — Angular 22 и эффективность AI-разработки
- `docs/security/cryptography.md` — защита аккаунтов, данных, ключей и резервных копий
- `docs/security/content-protection.md` — варианты защиты текстов и частичного ограничения ИИ-сбора
- `design/color-system.md` — исследования, палитра и рассчитанные контрасты
- `design/assets/book-catalog-icon.png` — иконка перехода в общий каталог
- `design/prototypes/index.html` — обзор интерактивных прототипов
- `docs/research/svistunov-biography.md` — проверенные факты, библиография и неизвестные данные
- `docs/security/copyright-workflow.md` — жалобы на права, counter-notice, LegalHold и апелляции
- `docs/operations/public-content-safety.md` — SEO, WCAG, антиспам и аккуратная модерация
- `docs/phases.md` — фазы с фактическим статусом и критериями выхода
- `docs/architecture/ai-tooling.md` — K3.2 Flash/K3.1 Pro, настройки и Skills
- [[Reviews/Проверка прототипов|Фактически проверенные сценарии и ограничения]]

`Notes` — заметки и планы · `Decisions` — решения · `Research` — исследования · `Reviews` — проверки
