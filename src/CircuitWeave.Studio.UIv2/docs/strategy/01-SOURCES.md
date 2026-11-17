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
Снизу Problems/Compiler Facts по выбранному symbol; не выводить 100 строк
пояснений перед кодом.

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
