# S01 · C# Sources — стратегия

**Цель.** Сделать исходники и их семантический контекст первой полноценной
рабочей областью, а не списком строк из SourceInventory. Пользователь должен
найти точную исходную функцию, понять, какие её части были реально допущены
Roslyn/HardwareBridge, и перейти к соответствующему HWIR только если mapping
достоверен. Source-only данные НЕ являются доказательством hardware lowering.

## Реальные входы и зависимости

- UIv2: SourceWorkspacePage, StudioWorkspaceSession.SourceInventory,
  CapturedSourceTexts, SourceDependencies, BridgeProvenance, SourceMap при наличии.
- Producer: exact C# assembly/method identity, repository/commit/digest, Roslyn
  CFG/effects admission, typed closure, rejected constructs, genuine HWIR relation.
- Не читать живую локальную копию файла как автоматически идентичную опубликованной.
  Не исполнять и не компилировать C# через UIv2.

## Компоновка вкладки

Левая треть по потребности: Solution/Source Explorer (assemblies, namespaces,
types, methods, source files) со значками file/contract availability. Центр —
read-only code editor с номерами строк, search/filter, сворачиванием блоков,
goto exact symbol и подсветкой *только опубликованных* locations. Справа —
Symbol Inspector: метод, сигнатура, hash/commit, source identity,
observed dependencies, Roslyn admission diagnostics, extent of HWIR mapping.
Снизу по запросу открываются Compiler Facts по выбранному symbol. В Sources
нижняя панель фактов и боковой Inspector показываются по отдельности.
Поиск остаётся над кодом. Переход к строке, масштаб текста, сравнение и
контекстные действия доступны через More actions.

### Главные сценарии

1. Открыть публикацию → Sources → выбрать assembly/type/method → увидеть
   сохранённый текст, а если текста нет — объяснение о наличии одних metadata.
2. Search by symbol/file, отбор admitted/rejected/unknown; filter строго UI-only.
3. Navigate to HWIR возможен только при exact digest-bound single mapping;
   Unmapped/ambiguous/candidate выделяются как отдельные состояния.
4. Compare source captures между двумя accepted snapshots только при сохранении
   обеих идентичностей; не подгружать актуальную файловую систему молча.
5. Скопировать диагностические сведения из безопасного Inspector с явным
   указанием "observed producer facts".

## Внешние инструменты и безопасность

Roslyn admission принадлежит CircuitWeave.Frontend.Roslyn; HardwareBridge —
producer export. Опциональный LSP/Slang source analysis лишь после отдельного
pin/isolation approval, не из факта открытия вкладки. No shell, hooks,
навигационного запуска и несанкционированной записи исходников.

## Типы пустых/отрицательных состояний

NoProject, no captured text (only inventory), missing symbol, ambiguous
overloads, source hash drift, unsupported construct, incomplete body,
NotRun, Blocked, stale mapping, same symbol name with different assembly ID.
Кнопка "Open HWIR" disabled при отсутствии точной связи с причиной.
Не раскрашивать функцию зелёным при одной лишь source inventory.

## Delivery / acceptance

**S01-A** Tree+read-only editor+symbol search; **S01-B** Roslyn facts/
admission overlay; **S01-C** exact cross-probe to HWIR; **S01-D** QA.
Acceptance: при настоящем accepted capture доступны файл/символ и исходный
контекст без прокрутки длинного метаотчёта; одинаковые имена разных symbols
не смешиваются; отсутствие текста корректно объясняется; смена snapshot
отменяет прежние transition/cross-probe; 1000+ symbols обрабатываются
виртуализацией; Windows keyboard/Narrator и NoProject QA проходят.
Связанные core роли: Roslyn P05, provenance P13, Studio source explorer P2.


## Реализация по итерациям (checkpoint S01-IV · 17.11.2026)

Этот раздел отражает **реализованный код**, а не подтверждённую нативную приёмку
или факт compiler/hardware execution. Полные статусы и негативные тесты:
[S01 Stage IV Evidence](migration/PLAN_S01-SOURCES.md).

| Направление | Статус на этапе IV | Основание / граница |
|---|---|---|
| S01-A: SourceInventory, overload-aware outline, search, captured read-only editor | **Implemented UI-only** | Строгий уже принятый StudioWorkspaceSession; bounded text/virtualization, SHA разделены по уровням; без live-file fallback |
| S01-A: запоминание выбора между stage tabs | **Implemented UI-only** | projectId + accepted revision; reset на успешном новом snapshot |
| S01-A: несколько C# файлов в пределах Sources | **Implemented UI-only, Stage IV** | До четырёх source-file tabs по project/revision + inspected container IDs/SHAs + raw file digest/path/assembly; локальный TabView-подобный ряд, не новые глобальные artifact tabs; закрытие, Ctrl+PgUp/PgDn, независимый поиск и курсор |
| S01-B: источники producer-facts, blockers, source dependencies | **Partial** | Наблюдаемые значения в facts/Inspector; невозможна точная per-member Roslyn CFG/effect admission без producer DTO |
| S01-C: exact C# member → HWIR navigation | **Blocked / producer** | SourceMap не предоставляет versioned single digest-bound full Member.Id inverse relation. Open HWIR остается disabled |
| S01-D: negative pure smoke | **Authored, execution NotRun здесь** | wrong SHA, duplicate, overload, stale, wrong revision, tab cap/close, collisions, bounded source |
| S01-D: Windows x64 GUI, Narrator/UIA, keyboard, DPI, RSS/p95 | **NotRun** | На соответствующем native host нужны реальные accepted HybridCPU artifacts и измерения |
| Global artifact-specific TabView / split editor | **NotImplemented / separate UXV2-DOCS** | Четыре локальных S01 file tabs **не считаются** shell-wide artifact documents |

### Текущие пользовательские сценарии

Открыть принятую публикацию → C# Sources → выбрать **точный** метод/файл →
вкладка опубликованного файла → открыть до четырёх файлов → переключаться
между ними, сохраняя отдельные локальные поиск/строку; закрывать вкладки.
Файлы с одинаковым display-name из разных identity не объединяются.
При пятом файле явный отказ до закрытия вкладки, без скрытого LRU-удаления
открытого документа. При принятии новой ревизии tab-state сбрасывается,
при неуспешной/отменённой повторной загрузке остаётся последняя accepted
сессия с маркировкой STALE. Несовпадение SHA, duplicate или stale tab
не разрешает новую навигацию. Ни один tab не читает текущую файловую систему.

### Что дальше

1. S01-D: выполнить pinned .NET 11 Windows build/smoke, GUI screenshots на
   1366×768 и 1440×900 при DPI 100/125/150/200, High Contrast,
   клавиатурный фокус/UIA/Narrator, p95/RSS на 1k/25k symbols и реальном
   accepted HybridCPU captured source; записать отдельные PASS/FAIL/NotRun.
2. UXV2-DOCS: единые typed artifact tabs, MRU/split и focus restoration
   на уровне общего shell, не создавать вторую систему импортирования.
3. Producer/Integration: versioned bounded per-member Roslyn admission с
   диапазонами diagnostics и source digest; затем exact digest-bound
   full overload Member.Id → canonical HWIR relation с validation. После
   этого — отдельный PR на cross-probe. До него **Blocked**, не Verified.

**S01 viewer implementation остаётся Partial** до закрытия нативной QA
и producer-dependent функций. Срабатывание search/статус producer не
являются доказательством синтеза, lowering или verification.


## S01-UX-NEXT — модернизация IDE-интерфейса (предложение)

[План и промпт модернизации](migration/PLAN_S01-SOURCES-UX-MODERNIZATION.md): плоское дерево, display labels отдельно от exact identity, компактный read-only editor с gutter, нативные document tabs, структурированный Inspector и local draft integration. Статус: Proposed, реализация и native acceptance не подтверждены. Существующие границы доверия сохраняются.
