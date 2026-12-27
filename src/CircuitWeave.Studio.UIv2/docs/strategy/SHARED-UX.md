# Общий UX-контракт восьми рабочих областей

**Актуализация 17.11.2026:** статус фактических исходников и открытых gate — [PHASE_PROGRESS](PHASE_PROGRESS.md). После PR #20 Project Overview — компактная матрица, а не обязательные фиксированные tiles. UXV2-DOCS добавляет в отдельном PR только разрешённые клавиши и MRU/quick navigation; это ещё не native Windows QA.

## 1. Каркас окна

Одна строка настоящего WinUI MenuBar: File / Edit / View / Project / Stages /
Tools / Window / Help. Ни одно меню не заменяет документ целой страницей кнопок.
Под меню — один toolbar контекстных действий, затем TabView документов. Слева
опциональный Project Explorer, справа Inspector/Properties, снизу сворачиваемые
Problems / Output / Evidence / Tool Log, внизу узкая status bar.

Рекомендуемый пример (схема расположения, не рендер фактических артефактов):

    File Edit View Project Stages Tools Window Help
    [Open] [Refresh] [Search]              [Project ▾] [Snapshot ▾]
    [Overview] [ClockedCpuExecute.cs] [transition.hwir] [transition.sv] [trace.vcd]
    +Explorer---------+Active editor / graph / timeline-------+Inspector-----+
    |sources/modules  | main engineering content              | selection     |
    |artifacts/reports|                                      | provenance    |
    +-----------------+--------------------------------------+---------------+
    [Problems] [Output] [Evidence] [Tool Log]
    Project | admitted snapshot/revision | data/evidence status

## 2. Унифицированный заголовок рабочей области

Строка: название этапа + выбранный документ/объект + компактная доступность;
рядом только 2–4 ключевых контекстных действия. Не повторять проект,
NotVerified, StructuralOnly, SHA, исходный путь в пяти разных местах.
Long-form claims — в Details/Evidence. Status bar сообщает факт принятого snapshot.

Общий блок каждого этапа:
- центральная специализированная визуализация (70–85% полезной площади);
- фильтр/поиск только для этого типа документа;
- инспектор выбранного объекта и точные идентичности;
- раскрываемые источники и диагностика;
- действия открытия/экспорта/внешнего просмотра лишь с корректным разрешением.

## 3. Таблица типов вкладок

- Project Overview: закреплённая одна вкладка, закрыть нельзя.
- Stage landing: не плодить несколько безымянных вкладок одного этапа.
- Artifact documents: отдельная вкладка по (projectId, accepted revision,
  artifactId, digest, viewKind); одинаковое имя НЕ является идентичностью.
- Comparison: два pinned sides с независимой provenance, никакого implicit join.
- Tool Center: отдельный utility-document, не подменяет текущий waveform/RTL.
- Допускается split по двум уже открытым документам с независимой прокруткой.
  Переключение/раскладка не приводит к reread manifest или запуску EDA.

Keyboard target: Ctrl+O, Ctrl+Tab/Shift+Tab, Ctrl+W, Ctrl+P, Ctrl+Shift+P, Ctrl+F, Alt+Left/Right, F12 только при exact mapping. **Источник UXV2-DOCS** связывает Ctrl+O/Tab/Shift+Tab/W/P/Shift+P и Escape панели; Ctrl+F остаётся локальным для редакторов. Alt+Left/Right добавлены в предлагаемый PR #28 через существующий
`WorkspaceShortcutIndex`; Ctrl+Tab сохраняет **MRU**, а не циклический
порядок визуальных вкладок. F12 **отложен** до exact source mapping.
Проверка UIA/Narrator и нативного поведения **NotRun** до Windows QA.
Детали: [UXV2-DOCS Phase II](migration/PLAN_UXV2-DOCS.md).

## 4. Первая загрузка и пустой проект

Скриншоты показывают No project + пустой Explorer; эта ситуация не ошибка.
На первой странице дать три явно разных сценария:
1) Open published studio.project.json — проверенный read-only импорт;
2) Open recent publication — повторная SHA/size валидация, без доверия к history;
3) Explore included demonstration — демо отдельно от реальных результатов.

Пункт "Create/Build from C#" может быть только ссылкой на отдельный **явный**
producer workflow после появления безопасного контракта интеграции. UIv2
не создаёт собственный compiler runner и не "угадывает" JSON в папке.
Empty state каждой стадии: What is missing → Why → Allowed action → Details.
У Stage 8 текст "No qualified physical report" не должен заменять весь проект:
когда нет отчёта, показать карту требуемых отчётов и disabled controls с причинами.

## 5. Stage overview: компактная матрица или адаптивные tiles 2.0

Компактная таблица в текущем UIv2 и плиточная адаптивная альтернатива должны иметь независимые поля:
- заголовок/назначение;
- Artifact: Present/Absent/Unsupported с количеством;
- Execution: Observed/NotRun/Blocked/Unknown;
- Evidence: Qualified/Unqualified/NotRun/Unknown (только полученная authority);
- Tool: Ready/NotInspected/Blocked/Unavailable, если имеются данные;
- переход "Open workspace".

Отдельный статус Stale показывается на уровне accepted snapshot/выбора,
не подменяет статус proof. Не использовать один зелёный чек на все измерения.
Числа входов/узлов/edges не становятся процентами прохождения pipeline.
Stage readiness — производная от доступных аттестованных полей; при их
отсутствии показывать "Unknown", а не "Passed".

## 6. Visual grammar и адаптивность

Segoe UI Variable для shell, Cascadia Mono для кодов/идентификаторов; native
Windows theme Light/Dark/System/High Contrast. Плотные таблицы вместо плиточных
карточек для тысяч записей. Крупные плитки допустимы только в Project Overview.
Любая визуализация должна иметь text-only fallback и virtualization.

Целевые разрешения 1366×768 и 1440×900: главная диаграмма/код видны без
предварительной вертикальной прокрутки. Explorer collapse, Inspector auto-hide,
нижняя панель 0–35% высоты по потребности; zoom/fit не должен сдвигать документацию
над graph. Screenshot baselines на DPI 100/125/150/200 и high contrast.
Не добавлять browser-like command ribbons, постоянные favorites/history buttons,
повторные breadcrumbs и мультирядные toolbars.

## 7. Кросс-навигация и контекст

Навигационная цепь Source → Bindings → HWIR → RTL → Trace → Evidence →
Physical — только на опубликованных exact relations. Если связи нет, явная
Unmapped/Unavailable и возможность открыть соседнюю стадию вручную.
Выбор объекта живёт в контексте identity+revision; stale async callbacks
не переносят selection, cursor или evidence на новый snapshot.

## 8. Приёмка общих компонентов

NoProject, Loaded, Missing, Blocked, Stale, Wrong SHA, Empty, Large Dataset;
меню/вкладки/клавиатура; screen reader и native Windows QA. Verify no tool
started merely by opening Overview, card, stage tab, changing view or project.
