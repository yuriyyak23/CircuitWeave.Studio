# UX00 — Design System, семантика состояний и единый визуальный язык

> **Состояние:** план / задачи не выполнены. **Приоритет:** P0. **Тип поставки:** отдельный небольший PR. **Владение:** исключительно `src/CircuitWeave.Studio.WinUI/**`. 
> **Независимость:** пакет можно реализовывать отдельно при сохранении текущих public contracts. Если иной UX-пакет отсутствует, использовать существующий UI как fallback.

## Цель и результат
Ввести единый визуальный контракт Fluent/WinUI, исключить разнородные цвета и вводящие в заблуждение статусы, не меняя доменную семантику.

## Привязка к коду (`master` на дату аудита)
- `StudioWorkbench.cs (toolbar/theme)`
- `Components/WorkbenchContent.cs (global trust banner)`
- `Components/SystemVerilogCodeView.cs (hard-coded syntax colors)`
- `Components/ExternalTools/*.cs (status strings)`

## Выявленные проблемы, закрываемые фазой
- Жёсткие цвета RTL и ограниченная настройка темы.
- Дублирование карточек, типографики и статусов по панелям.
- Смешанные Unicode-иконки и языки.
- Риск визуально принять CompletedUnqualified за Verified.

## Независимый пул UX-задач
- [ ] **UX-019** — Light, Dark и System theme с локальным сохранением выбора; по умолчанию уважать ОС.
- [ ] **UX-020** — Применить Windows High Contrast и системные цвета без подмены их кастомной палитрой.
- [ ] **UX-021** — Создать локальные DesignTokens: отступы, размеры, цвета, радиусы, слои, состояния.
- [ ] **UX-022** — Задать типографику: Segoe UI Variable для shell, Cascadia Mono для кода и ID, масштабируемые стили.
- [ ] **UX-023** — Разграничить semantic colors для selection, warnings, errors, blocked и unqualified.
- [ ] **UX-024** — Сделать текстовые имена статусов вместе с цветом/иконкой; не полагаться на цвет.
- [ ] **UX-025** — Унифицировать иерархию: страница → workspace → секция → объект → свойство.
- [ ] **UX-026** — Заменить смешанные символы на согласованный набор Fluent icons с accessible names.
- [ ] **UX-027** — Создать общий заголовок представления с источником, статусом и контекстными действиями.
- [ ] **UX-028** — Ввести разные empty states: NoProject, NoArtifact, NotRun, Blocked, Unsupported, Error.
- [ ] **UX-029** — Использовать summary cards лишь для агрегатов, строки данных оформлять плотнее.
- [ ] **UX-030** — Унифицировать selection highlight для explorer, графа, таблиц и Inspector.
- [ ] **UX-031** — Отделить contextual toolbar от навигации и служебных настроек.
- [ ] **UX-032** — Дать краткие tooltips с определениями engineering терминов и ограничениями доверия.
- [ ] **UX-033** — Ограничить анимацию: не анимировать массивы узлов и таблицы, уважать Reduced Motion.
- [ ] **UX-034** — Реализовать Comfortable/Balanced/Compact с вариантами layout, а не простым уменьшением шрифта.
- [ ] **UX-035** — Визуально отделить read-only artifact view от конфигурации и явного разрешения запуска.
- [ ] **UX-036** — Ввести scoped loading skeleton/progress без скрытия предыдущего проверенного snapshot.

## Технические задачи реализации
- [ ] Добавить только локальные Reactor components/resources в WinUI; другие проекты и версии пакетов не менять.
- [ ] Сохранить принудительную read-only семантику: StructuralOnly/NotRun/Unqualified/Blocked/Stale/Truncated не конвертировать в Verified.
- [ ] Сначала внедрить общие компоненты на одном экране, затем постепенно заменить дублирующий markup.
- [ ] Оставить raw diagnostic/tool receipts доступными без потери информации.

## Приёмка и регрессии
- [ ] Одинаковая семантика статуса во всех shell/tool панелях, никаких зелёных success-индикаторов для Unqualified.
- [ ] Нативные Light/Dark/System/High Contrast и 100–200% DPI сохраняют читаемость.
- [ ] Ввод в настройках не меняет ни один published artifact; отмена импорта сохраняет принятый snapshot.
- [ ] Оригинальные smoke-тесты navigation/load gate остаются применимы.
- [ ] `dotnet build src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64` на подходящем Windows/.NET 11 host; результат записать в PR.
- [ ] Проверить navigation/load-gate smoke там, где пакет затрагивает их, и выполнить UI keyboard/DPI/manual smoke; не считать непроведённый GUI тест пройденным.
- [ ] PR diff содержит исходные изменения **только внутри WinUI**; опубликованные файлы/другие проекты/схемы/EDA tools не изменены.

## Инварианты и запреты
- WinUI 3 + Microsoft.UI.Reactor сохраняются, новые элементы используют Reactors components или локальные WinUI adapters.
- `StudioWorkspaceSession` и immutable published artifacts — только чтение; не писать в HDL/HWIR/RTL/VCD/evidence.
- Не выполнять tool/IO в `Render()`, не обходить approval, provider registry, sandbox или текущие source-execution blocks.
- `NotRun`, `Unqualified`, `StructuralOnly`, `Blocked`, `Stale` не объявляются `Verified`.
- Rollback — удаление/отключение локального WinUI feature без необходимости отката других проектов.

## Выходные артефакты PR
Изменённый UI + проверенные screenshots/видео с реальными и пустыми данными + результаты smoke/build + текст о границах реализации. Этот Markdown — спецификация будущего пакета, не утверждение о выполнении.
