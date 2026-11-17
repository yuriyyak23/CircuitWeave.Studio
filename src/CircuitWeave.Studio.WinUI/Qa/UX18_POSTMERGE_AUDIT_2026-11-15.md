# UX18 post-merge audit — 2026-11-15

**Status: open / partial.** PR #21 действительно merged **2026-11-15T00:38:43Z**; master HEAD, проверенный для исправлений: `ddbcb93bd3777a05c479cff96f1c7abbf34de625`. Корректирующая ветка: `fix/ux18-postmerge-qa-gates-20261115`, исключительно `src/CircuitWeave.Studio.WinUI/**`. Нормативная база: refactoring/UX18-visual-qa-lab.md и README, ARCHITECTURE_GUARDS, DEPENDENCY_GATES, BASELINE_PROBLEMS, AUDIT_2026-11-15. Прочитан WorkbenchNavigationSurface (текущая UX02 native TabView/NavigationView) и WinUI csproj. Reactor 0.1.0-preview.18, WindowsAppSDK 2.6.6-experimental остались pinned.

## Аудит выявленных дефектов PR #21

- **Severity high / semantic self-test broken:** `Ux18SemanticSmoke` ожидает `AvailablePanels.Count == 11`, а текущий master имеет **13** основных панелей и одну отдельную `Engineering Analytics`. Проверка устарела после слияния других фаз. Исправлено: контракт 11 legacy сохраняется как **subset**, но QA matrix и smoke охватывают все 14 текущих панелей.
- **Severity medium / screenshot false equivalence:** прежний PNG comparator не проверял фактический SHA-256 файла и связь с JSON; два внешне одинаковых изображения с произвольными отчетами могли стать PASS. Исправлено: требовать `-ReviewedBaseline`, два observation JSON, exact PNG filename/SHA-256, `studioExecutableSha256` и одинаковый environment/scenario fingerprint (включая EXE и UI assembly; SHA одного apphost недостаточно). Без этого fail-closed NotComparable.
- **Severity medium / UIA false positive:** прежняя `-ExerciseNavigation` находила ту же кнопку после Invoke, не проверяя активное содержимое. По умолчанию UX02 уже использует **native** NavigationView/TabView, а не legacy `Open view` buttons. Исправлено: native selection, ограниченный fallback via command palette или legacy buttons и проверка UIA `Document and evidence availability <view>`. Если UIA content не появляется — FAIL, не PASS. Проверка не измеряет painted frame.
- **Severity medium / screenshot safety:** добавлена проверка foreground Studio перед CopyFromScreen и ограничение площади 16,777,216 пикселей; high contrast mismatch явно FAIL. Screenshots могут быть перекрыты и всё ещё требуют ручной privacy/occlusion review.
- **Severity medium / incomplete matrix:** формализована 80-cell матрица 5 trust states × 4 темы × 4 DPI, с SHA-256 для captured PNG и строгим `NotRun` для отсутствующих файлов. `CapturedUnreviewed` не является golden approval. Добавлен parse-only PowerShell QA test, не изменён CI.

## Все 19 UX-ID — фактическое покрытие

`Implemented` означает, что внесён bounded code/script/document subset, а не успешный Windows test. `Partial` означает незакрытый обязательный критерий. Ни один NotRun не превращён в PASS.

| ID | Status after fixes | Evidence и что осталось |
|---|---|---|
| UX-315 | Partial | Current 14 × 5 state matrix, legacy 11 retained; actual GUI matrix NotRun |
| UX-316 | Implemented subset | Debug-only QA Lab; GUI runtime NotRun |
| UX-317 | Implemented subset | 13 synthetic cases and semantic self-test; dotnet run NotRun |
| UX-318 | Partial | Strict reviewed baseline comparator + 4 themes; approved PNG baselines NotRun |
| UX-319 | Partial | All 4 DPIs, 80-cell status matrix + text scale; Windows captures NotRun |
| UX-320 | Partial | UIA sampled Tab/Shift+Tab/Escape focus; complete keyboard traversal NotRun |
| UX-321 | Partial | Textual trust and AutomationName; real Narrator/Inspect/Insights NotRun |
| UX-322 | Partial | Native/legacy/command-palette UIA plus active document check; close/select/refresh/cancel NotRun |
| UX-323 | Blocked (host) | Native picker denied/cancel/return/reopen manual test NotRun |
| UX-324 | Partial | 0/10/100/884/10k/100k logical tiers, max 32-page demo; true large viewport recycling NotRun |
| UX-325 | Partial | UIA status-response p50/p95 (not paint); real filter/scroll/input/zoom NotRun |
| UX-326 | Partial | UIA ControlView count + process RSS/private; actual realized XAML/managed/unmanaged breakdown NotRun |
| UX-327 | Partial | Load gate/dispose headless semantics; actual switch/unmount/tool cancellation NotRun |
| UX-328 | Partial | Old revision/ticket tests; real refresh/watcher/window-close race NotRun |
| UX-329 | Partial | Pinned packages/Windows build/DPI/GPU driver/contrast/EXE+managed-assembly SHA; real report NotRun |
| UX-330 | Implemented subset | Updated future-PR accessibility/visual regression checklist |
| UX-331 | Implemented subset | JSON and matrix use OBSERVED/CapturedUnreviewed/NotRun; none is hardware proof |
| UX-332 | Partial | Debug trial/legacy fallback/rollback instructions retained; Windows rollback NotRun |
| UX-333 | Partial | This audit and explicit fail-closed limitations; actual Windows evidence NotRun |

## Проверки / точные команды

**PASS (remote source audit only):** PR #21 merged fact; latest master and normative documents read; WinUI scope and source files inspected. GitHub Actions baseline: 0 runs (это **не PASS CI**).

**NotRun — executor is Linux, dotnet/PowerShell/Windows UIA отсутствуют:**

    dotnet build src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64
    dotnet run --project src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64 -- --ux18-self-test
    dotnet run --project tests/CircuitWeave.Studio.Workbench.Smoke/CircuitWeave.Studio.Workbench.Smoke.csproj -c Release
    powershell -NoProfile -ExecutionPolicy Bypass -File src/CircuitWeave.Studio.WinUI/Qa/Test-Ux18FixtureContract.ps1
    powershell -NoProfile -ExecutionPolicy Bypass -File src/CircuitWeave.Studio.WinUI/Qa/Test-Ux18PowerShellParser.ps1

On Windows, start Studio manually and pass PID to `Invoke-Ux18WindowsQa.ps1` (see Qa/README). Screenshot capture requires `-CaptureScreenshot -IApproveCaptureOfVisibleContent`. Render matrix with `Get-Ux18CaptureMatrix.ps1 -CaptureDirectory <QA-captures> -OutputJson <QA-report.json>`. The comparator requires `-ReviewedBaseline`, 2 PNGs and matching 2 JSON reports. Native picker/Narrator/HighContrast/manual click-through and performance profiling are **separate required gates**; this PR does not claim those tests ran.

## Negative/evidence boundaries and safe rollback

Negative fixtures include name-only match, wrong SHA, stale scope, raw PASS without qualified issuer, physical corner mismatch and absent physical units, corrupt publication. These are UI observations only. No compiler producer/verification evidence or physical claims are synthesized. Existing WorkbenchLoadGate, manual priority, read-only snapshot, cancellation, native provider pins, single-use consent and prohibited source execution are untouched.

Rollback: revert only the corrective WinUI commit/files; QA Lab remains DEBUG-only, Release Workbench and preexisting UX pilots unchanged. No published snapshot mutation, no migration, no updates under tests/, .github/workflows/, or other src/ projects. This phase **must not be marked complete** before actual Windows build/smokes/Narrator/picker/DPI/screenshots and true latency/realized-element measurements.
