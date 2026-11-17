# UX11 — External Tool Management Center и guided capability workflows

> **Статус:** план, ни один пункт не отмечен выполненным. **Приоритет:** P1. **Форма реализации:** собственный независимый PR. **Кодовая граница:** только `src/CircuitWeave.Studio.WinUI/**`.
> Другие UX-пакеты могут улучшить внешний вид, но отсутствие любого из них не должно блокировать изолированный PR этой фазы: сохранить существующие представления как fallback.

## Цель
Заменить developer-oriented формы paths/sha множеством понятных возможностей, сохранив строгие authority/consent границы.

## Кодовые точки
- `Components/ExternalTools/InstallationReportPanel.cs`
- `Components/ExternalTools/YosysNetlistPanel.cs`
- `Components/ExternalTools/SlangDefinitionPanel.cs`
- `Components/ExternalTools/VeribleLintPanel.cs`
- `Components/ExternalTools/WaveformViewerPreviewPanel.cs`
- `StudioWorkbench.cs (catalog)`

## Выявленные проблемы
- Много низкоуровневых полей absolute path, SHA и version в каждой панели.
- Каталог tools не отличает install/download/configure/run и фактическую готовность.
- Множество разных панелей не связано единым визуальным стандартом.

## Независимый пул задач фазы
- [ ] **UX-189** — Сгруппировать Installed/Configured/Blocked/Available/Unsupported по фактическим receipts.
- [ ] **UX-190** — Добавить Tool Center search.
- [ ] **UX-191** — Ввести фильтры HDL/Verification/Physical/Viewers/IP/CSR.
- [ ] **UX-192** — Отличать installed executable, source-only checkout и download-only metadata.
- [ ] **UX-193** — Сделать capability cards: назначение, supported action, ограничения и dependencies.
- [ ] **UX-194** — Скрыть ручные path/SHA/version в Advanced Details, без изменения pin validation.
- [ ] **UX-195** — Добавить Runtime Dependency Viewer из существующих inventory snapshots.
- [ ] **UX-196** — Сделать раскрываемый pinned DLL inventory.
- [ ] **UX-197** — Вывести диагностические причины configure/inspect failures в отдельный экран.
- [ ] **UX-198** — Разделить действия Inspect (passive) и Run (one-use approved) визуально и по flow.
- [ ] **UX-199** — До разрешённого запуска показывать explicit one-use consent и точную идентичность.
- [ ] **UX-200** — Показывать разрешённую операцию и фиксированные аргументы; не делать shell editor.
- [ ] **UX-201** — Отображать elapsed/status/output одного запуска только из receipt.
- [ ] **UX-202** — Добавить cancellation state, не скрывать предыдущий результат.
- [ ] **UX-203** — Объяснять Blocked и требуемое предусловие; не превращать кнопку в рабочую.
- [ ] **UX-204** — Дать контекстные ссылки на документацию и local profile help.
- [ ] **UX-205** — Сохранять read-only inventory view для отсутствующего провайдера.
- [ ] **UX-206** — Сделать список последних receipts только при существовании доступного UI API/local safe state.
- [ ] **UX-207** — Пояснить, что pin/version match и CompletedUnqualified не подтверждают HDL semantic correctness.

## План реализации
- [ ] Создать общий ToolCenter, CapabilityCard, RuntimePinDetails, ToolResultReceipt и ConsentSummary в WinUI.
- [ ] Текущие ToolProviders и ExternalToolHostSession не модифицировать; использовать только утверждённые capabilities.
- [ ] Не разблокировать Slang/Yosys source execution, PhysicalGuiHandoff, произвольный Process.Start или raw shell args.
- [ ] Сохранить доступ к Advanced Details для диагностики, но не помещать технические поля на главную страницу.
- [ ] Конфигурации и локальные предпочтения — только через действующие UI settings APIs.

## Definition of Done
- [ ] Только installed/report-declared инструмент не выглядит как qualified provider без runtime inspection.
- [ ] Tool Center Open/Filter/Search не запускает процессы.
- [ ] Запрещённые actions остаются disabled с причиной; никаких обходов approval/sandbox.
- [ ] Вкладки Yosys/Slang/GTKWave/Verible продолжают получать прежние props и receipts.
- [ ] На Windows выполнена сборка `dotnet build src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64`; логи приложены к PR.
- [ ] Проверены current/empty/stale/corrupt публикации и UI-only навигация; результаты GUI/manual tests указаны честно.
- [ ] Изменения PR остаются в WinUI, внешние проекты, producer, Contracts, ToolProviders и форматы не тронуты.

## Неизменяемые границы
- Обязательны WinUI 3, Microsoft.UI.Reactor и read-only опубликованные данные.
- Запрещено запускать процессы в `Render()` или обходить signed/approval/sandbox limits.
- Никакого повышения `NotRun`, `Blocked`, `Unqualified`, `StructuralOnly` до `Verified`.
- UI projections могут фильтровать/сравнивать отображение, но не создавать аппаратные факты и не мутировать evidence.
- Feature можно откатить локально до старой панели без изменений остальных проектов.

## Дополнительные задачи: Traceability · Evidence · Intelligence (15.11.2026)

> Это дополнение не меняет UX-ID, public API или scope; при отсутствующем upstream/independent authority показывать `Blocked (outside UI scope)` либо `Unmapped`, не реализовывать parser/runner в WinUI.

- [ ] Разделять download catalog, source checkout, extracted files, runtime-inspected, profile-pinned, approved invocation и квалифицированный producer receipt.
- [ ] Tool card раскрывает ровно доступные executable SHA/version, runtime dependencies, selected input, argv/consent/sandbox caveats; pin не даёт semantic correctness.
- [ ] Не превращать `CompletedUnqualified`/exit code 0 в evidence; показ tool output допускает только обратный переход к admitted artifact, если API его предоставляет.
- [ ] Существующие Slang/Yosys source-execution и physical GUI security blockers остаются disabled; никакого альтернативного Process.Start.
- [ ] **Отрицательная приёмка:** чужие digests, missing source/relationship, различные corners и необоснованный `PASS` не создают cross-layer proof; фактические Windows QA, compiler/build, NotRun и upstream blockers описать раздельно.

См. [общий аудит](TRACEABILITY_INTELLIGENCE_AUDIT_2026-11-15.md).
