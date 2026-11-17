# UX18 — baseline audit / 19-task implementation evidence

Дата: 2026-11-15. Прочитан обязательный фазовый Markdown UX18 и README/ARCHITECTURE_GUARDS/DEPENDENCY_GATES/BASELINE_PROBLEMS/AUDIT_2026-11-15 актуального master. Первоначально инвентаризированный master SHA: ec37538e9de4d4ad7b784d544adbebc14ca42471 (merge PR #4); после параллельных изменений master UX18 branch переоснована на 6a9f0c05ba7ce50833f6fd7d6944527d6d97f51c. QA commits изолированы одним изменением поверх этого master. Цель — отдельный draft PR, только src/CircuitWeave.Studio.WinUI/**.

## Baseline inventory

- WinUI проект: net11.0-windows10.0.22621.0, Reactor 0.1.0-preview.18, WindowsAppSDK 2.6.6-experimental, Microsoft.UI.Reactor/WinUI 3 сохранены.
- StudioWorkbench содержит bounded load gate, previous accepted snapshot on error/cancel, watcher и проверку SnapshotRevision в WorkbenchNavigation.
- WorkbenchNavigation содержит ровно 11 legacy views. Существующий Workbench.Smoke/Program.cs проверяет navigation/revisions/load gate, но не реальную GUI/Narrator/DPI/picker.
- Папка samples/HybridCPU присутствует; validated exact physical corner/independent qualified proof fixture для реального Windows QA не подтверждён.
- GitHub combined statuses для base SHA вернули 0 status contexts; workflow runs были пусты при инвентаризации. Это не доказательство успешного CI.
- Среда исполнителя: Linux, без dotnet, PowerShell, Windows Desktop и прямой сети к частному GitHub; доступ к репозиторию только через authenticated GitHub connector. Поэтому никакой actual Windows GUI, screenshot, native picker или .NET Release build не запускался.

Расхождение roadmap и baseline: UX18 требует screenshot baselines, UIA, Narrator, DPI/High Contrast и quantifiable load metrics, тогда как существующий smoke покрывает главным образом bounded semantic navigation/load contracts. В этой ветке добавлены локальные инструменты и developer-only synthetic view, не external test/CI wiring.

## Матрица UX-ID: status / test / limitation

implemented = subset создан в коде или документации, но не означает Windows validated; partial = отдельные обязательные части ещё NotRun; blocked = для проверки нужен недоступный Windows host/fixture.

| ID | Status | Evidence / test / missing |
|---|---|---|
| UX-315 | partial | QA matrix 11 views × 5 states в Debug Lab и fixtures/ux18-suite.json; реальные 55 сценариев NotRun |
| UX-316 | implemented | DEBUG-only Ux18QaLab с текстовым статусом/controls; Release excludes route; runtime GUI NotRun |
| UX-317 | implemented | 13 typed deterministic synthetic examples, no hardware data; --ux18-self-test defined, NotRun |
| UX-318 | partial | opt-in screenshot capture, pixel comparator, 4-theme matrix; approved baseline PNG отсутствуют |
| UX-319 | partial | 100/125/150/200% DPI plan, GetDpiForWindow and OS text-scale sample; real captures NotRun |
| UX-320 | partial | optional UIA keyboard focus sample, Tab/Shift+Tab/Escape; full focus traversal/Ctrl+Tab NotRun |
| UX-321 | partial | textual trust state/AutomationName; actual Narrator/Insights/Inspect NotRun |
| UX-322 | partial | UIA root and Open view navigation invoke; close tabs/select/refresh/cancel native script NotRun |
| UX-323 | blocked | manual picker denied/cancel/return/repeated-open checklist; Windows picker NotRun |
| UX-324 | partial | 0/10/100/884/10k/100k logical tiers with 32-row bounded paging; real 100k virtualization NotRun |
| UX-325 | partial | UIA Invoke-only p50/p95 metrics; input/filter/scroll/tabs/zoom to paint NotRun |
| UX-326 | partial | RSS/private memory snapshots, UIA ControlView count bounded at 6000; true XAML realized elements and managed/unmanaged heap NotRun |
| UX-327 | partial | semantic WorkbenchLoadGate cancel/dispose checks; GUI project-switch/unmount/tool-session cancellation NotRun |
| UX-328 | partial | stale ticket and SnapshotRevision self-test; actual watcher/refresh/window-close asynchronous race NotRun |
| UX-329 | partial | Windows script reports pinned versions, OS build, DPI, GPU names, High Contrast, optional text scale; no captured host report yet |
| UX-330 | implemented | UX18_REGRESSION_CHECKLIST.md for future UX phases with all negative cases |
| UX-331 | implemented | JSON separates actual observed vs explicit NotRun; synthetic QA never qualified hardware evidence |
| UX-332 | partial | trial/debug, fallback/legacy and revert procedure documented; actual rollback Windows check NotRun |
| UX-333 | partial | this inventory/report and fail-closed limitations; live Windows test evidence NotRun |

Дополнительные normative negatives: exact source relationships cannot be inferred from names, foreign SHA blocks cross-probe, stale scope does not promote current, raw PASS without independent proof stays Unqualified, physical corners/units/PDK constraints not guessed. These appear in typed QA fixtures and operator regression checklist; real producer evidence remains outside UX18 scope.

## Test observations

| Action / command | Actual status | Reason |
|---|---|---|
| GitHub master/WinUI docs/code/CI inventory | PASS (metadata read only) | base SHA and file contents were retrieved |
| dotnet build src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64 | NotRun | no dotnet/Windows SDK |
| dotnet run --project src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64 -- --ux18-self-test | NotRun | no .NET 11 Windows host |
| dotnet run --project tests/CircuitWeave.Studio.Workbench.Smoke/CircuitWeave.Studio.Workbench.Smoke.csproj -c Release | NotRun | no dotnet; test project untouched |
| powershell -NoProfile -ExecutionPolicy Bypass -File src/CircuitWeave.Studio.WinUI/Qa/Test-Ux18FixtureContract.ps1 | NotRun | no PowerShell installed |
| Native Windows GUI / UI Automation / accessibility / picker / screenshots | NotRun | no Windows session |
| DPI, text scale, High Contrast, p50/p95 paint, RSS cycles, XAML realization | NotRun | no matching Windows host and instrumentation |

No screenshot has been captured, no approved goldens, no performance values invented. UIA InvokePattern latency is NOT frame latency; QA ControlView count is NOT XAML realization; 32-row paging is NOT full virtualized 100k rendering.

## External prerequisites / safe rollback

Windows 11 desktop + .NET 11 SDK, WinUI runtime, real app window, UIAutomation/Narrator/Accessibility Insights and explicit local capture consent. For real physical/verification scenarios require producer-backed exact identities and qualified evidence; absence of upstream data is Blocked outside WinUI scope, not solved by synthetic fixtures. Existing EDA pins, consent, ToolBridge, source-execution restrictions and publications remain unchanged.

Rollback: drop/revert UX18 WinUI-only commits and restore small Program.cs and StudioWorkbench.cs guarded edits. Production Release does not expose the debug QA page; normal Workbench views and UX00 fallback remain. No migration or rewrite of project snapshots. Phase cannot be marked complete before Windows build/actual smoke/GUI/Narrator/DPI/performance and real negative cases have evidence.

## Post-merge correction

Этот отчёт фиксирует **первоначальную** базу PR #21 и не утверждает успешные Windows tests. PR #21 merged 2026-11-15T00:38:43Z; текущая исправленная матрица и отличие от первоначального 11-view smoke зафиксированы отдельно в [UX18_POSTMERGE_AUDIT_2026-11-15.md](UX18_POSTMERGE_AUDIT_2026-11-15.md). Исторические метрики сохраняются как история, не как обновлённый PASS.

## Current Windows verification refresh (2026-11-17)

| Action | Actual status | Limits |
|---|---|---|
| UX18 PowerShell parser | PASS, all four QA scripts | Syntax only |
| UX18 fixture contract | PASS, 19/19 UX IDs and declared matrix dimensions | Native GUI remains NotRun |
| Windows UIA, Loaded sample | Partial: 100% DPI; Architecture, Source Map and Verification active-document checks passed | Full HWIR Graph loop intermittent; separate targeted activation passed |
| Tool Center result paging | PASS, 75 matches / 7 pages; Next to page 2 and Previous to page 1 | UIA button activation, not keyboard page traversal |
| Tool Center multi-result Tab sample | 42 distinct focus names across filters and several cards, reaching GTKWave Inspect file | Partial page traversal; no action activation; Narrator NotRun |
| Screenshot capture | NotRun | No screenshot consent supplied |
| Security negative: missing managed assembly SHA | PASS, comparator rejected before PNG access | Synthetic local metadata only |
| Download report payload reconciliation | Four downloaded paths absent; downloader checkout/output directories absent | Metadata does not prove installation; no download or extraction |

The separate adoption roadmap and EXT10 implementation note retain the detailed
profile hashes, runtime maps, stale download paths and UIA limitations. No
external EDA or proof process ran; UX18 remains partial.
