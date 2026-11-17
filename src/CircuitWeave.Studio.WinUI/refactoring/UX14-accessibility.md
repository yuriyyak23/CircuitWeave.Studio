# UX14 — Accessibility, keyboard-first UX, DPI и локализация

2026-11-15 Tool Center search affordance: Clear is disabled when the query is
empty and gains a descriptive `Clear tool search` AutomationName. UX11
projection smoke checks the name and enabled-state rule. Native UIA focus and
Narrator announcement remain open.

2026-11-15 Tool Center pagination: the filtered result count and current page
are now exposed as a named summary. Previous/Next controls announce the current
page context, and the empty result case reports page 1 of 1. UX11 checks the
summary and button-name projections; native Narrator announcement remains open.

2026-11-15 Tool Center dependency pagination: the pinned runtime DLL inventory
count/page is a named summary; Previous/Next announce current page. UX11 covers
a second page and empty 1/1 state. Native Narrator remains open.

2026-11-15 local declaration-reader states: FuseSoC, PeakRDL and SystemRDL
share tested blank/busy Read gating, selection-required NotRun prompts and a
bounded access-denied Blocked message that omits the absolute file path. UX11
projection smoke covers the contract; native WinUI and real ACL interaction
remain open.

2026-11-15 Bender/Edalize declaration preview details: observed source path,
captured SHA-256 and truncation disclosure now have separate AutomationNames in
both bounded raw-text readers. UX11 verifies the names are present and unique;
this does not certify native UIA/Narrator announcement or change the readers'
inert, bounded behavior.

2026-11-15 Installation Report row actions: configured-pin and declared-program
inspection buttons now include their tool ID in the AutomationName; GTKWave
suite-candidate inspection is also named per declaration. The four setup
handoff buttons have explicit names. The UI neutralizes control, bidi and other
non-ASCII identifier characters before they enter accessibility names. UX11
checks unique representative names and unsafe-ID handling; native UIA/Narrator
remains open.

> **Статус:** план, ни один пункт не отмечен полностью выполненным. **Приоритет:** P0. **Форма реализации:** отдельные небольшие изменения с evidence. **Кодовая граница:** текущая модернизация доступна в `src/CircuitWeave.Studio.WinUI/**`; legacy `src/CircuitWeave.Studio.WinUI/**` не менять без документированной необходимости.
> Другие UX-пакеты могут улучшить внешний вид, но отсутствие любого из них не должно блокировать изолированный PR этой фазы: сохранить существующие представления как fallback.

## Цель
Сделать профессиональную инженерную среду доступной с клавиатуры, screen reader и при разных масштабах, не меняя логику tooling.

## Кодовые точки
- `StudioWorkbench.cs (shell labels, russian/english toggle)`
- `Components/WorkbenchTabs.cs`
- `Components/WorkbenchSidePanels.cs`
- `Components/ExternalTools/*.cs`
- `Components/ImportWizard/*.cs`

## Выявленные проблемы
- Смешанные русско-английские подписи и Unicode-значки без общего стандарта.
- UI формы богаты кнопками и могут иметь неочевидный фокус.
- Новые графы/timelines обязаны поддерживать альтернативную текстовую навигацию.

## Независимый пул задач фазы
- [ ] **UX-243** — Создать и документировать unified keyboard shortcut map.
- [ ] **UX-244** — Ctrl+P открывает navigation to file/view без произвольного filesystem access.
- [ ] **UX-245** — Ctrl+Shift+P открывает Command Palette для разрешённых UI действий.
- [ ] **UX-246** — Ctrl+F ищет в активной панели.
- [ ] **UX-247** — Ctrl+Tab переключает открытые view tabs.
- [ ] **UX-248** — F12 выполняет Go to Definition лишь при точном объявленном mapping.
- [ ] **UX-249** — Alt+Left/Right делает Back/Forward по UI history.
- [ ] **UX-250** — Escape закрывает transient panels или отменяет локальное cancellable действие.
- [ ] **UX-251** — Организовать предсказуемый focus order между ActivityBar/Explorer/Document/Inspector/BottomPanel.
- [ ] **UX-252** — Задать screen reader names для узлов, сигналов, edges, statuses.
- [ ] **UX-253** — Проставить AutomationProperties и labels всем новым controls. **Частично:** добавлены явные описания waveform viewer handoff, Python inventory controls, Verible source/lint/formatter actions, Tool Center filters, Clear, результатов/страниц каталога и DLL inventory, а также GTKWave Cancel; UX11 projection smoke проверяет эти контракты. Остаются остальные панели и native UIA/Narrator.
- [ ] **UX-254** — Не кодировать состояние только цветом или геометрией.
- [ ] **UX-255** — Поддержать Windows High Contrast themes и проверять contrast.
- [ ] **UX-256** — Проверить layout на 100/125/150/200% DPI.
- [ ] **UX-257** — Проверить увеличенный системный размер шрифта и min hit targets.
- [ ] **UX-258** — Локализовать shell labels на русский и английский, без изменения content bytes.
- [ ] **UX-259** — Согласовать инженерские статусы на двух языках.
- [ ] **UX-260** — Позволить выбирать monospace font/size для code/IDs.
- [ ] **UX-261** — Обеспечить клавиатурную навигацию по graph selection и signal rows.
- [ ] **UX-262** — Добавить опцию отключения необязательных анимаций и уважать системные настройки.

## План реализации
- [ ] Определить shortcut routing в UI shell, не перехватывать системные/текстовые комбинации.
- [ ] Использовать Native WinUI Automation UI patterns; Reactor остаётся владельцем компонентов.
- [ ] Не переводить actual tool output и immutable artifacts; локализуются только shell, labels и пояснения.
- [ ] Оставить текстовые alternatives для графов и waveform, в том числе для screen reader.
- [ ] Создать проверочный manual accessibility protocol с Windows Narrator, keyboard-only и разных DPI.

## Definition of Done
- [ ] Полный путь Open Project → Explore → Select → Inspect → Back работает без мыши.
- [ ] Не теряется фокус и не возникает keyboard trap у dock/flyout/popup.
- [ ] Русский/английский shell не меняет published HTML/SV/JSON/evidence content.
- [ ] Screen reader различает Blocked/NotRun/Unqualified и Read-only.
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

> Эти критерии уточняют приёмку имеющихся UX-ID, не создают новых идентификаторов. Только WinUI/read-only UI projection: отсутствие upstream data, native approval или qualified evidence остаётся `Blocked (outside UI scope)`.

- [ ] Screen reader произносит evidence class, scope, provenance available/unavailable и Exact/Ambiguous/Unmapped/Blocked, а не только цвет узла.
- [ ] Клавиатурный маршрут selected object → relation details → raw evidence → Back доступен, missing relation имеет доступное объяснение.
- [ ] Графы, waveform и physical heatmaps имеют bounded текстовую альтернативу с units, IDs, trust-states без inference по цветам.
- [ ] **Отрицательная приёмка:** чужие digests, отсутствие источника, stale scope, missing units и необоснованный вывод `Verified` не проходят; результаты Windows QA и upstream limitations фиксировать отдельно.

См. [общий аудит](TRACEABILITY_INTELLIGENCE_AUDIT_2026-11-15.md).

### WinUI3v2 external-viewer accessibility follow-up — 2026-11-15

`WaveformViewerPreviewPanel` now exposes descriptive AutomationNames for
viewer selection, published-artifact selection, waveform/P00 pickers, bounded
candidate checking and indexing, runtime recheck, cancellation, and the
explicit one-use GTKWave action. Names state whether an action is read-only,
may launch the viewer, or leaves proof NotRun. This is a partial implementation
of UX-253, limited to the waveform handoff flow; it does not establish native
UI Automation discovery, keyboard order, focus behavior, or Narrator output.
Verify those manually on Windows before marking the checklist complete.

`PythonRuntimePanel` now names its two directory inputs, inventory/recheck,
metadata and declaration actions, cancellation, status, and captured inventory
summary. The descriptions state that the actions inspect bytes/metadata and do
not execute code. This extends UX-253 to the Python inventory flow; native UIA,
keyboard order, and Narrator output remain unverified. Windows manual acceptance
must check the spoken names and enabled states in idle, busy, captured, stale,
and cancelled states before UX-253 can be completed.

2026-11-15 Verible lint/formatter follow-up: `VeribleLintPanel` now assigns
distinct AutomationNames to the source picker, pin check, explicit lint and
format actions, source rechecks, cancel action, formatter inspection and status
text. UX11 verifies the action-name set is complete and collision-free. Native
UIA tree inspection, keyboard focus order and Narrator announcement remain
unverified; they are required before UX-253 can be completed.

2026-11-15 WaveCrux CSV panel follow-up: the file picker, byte inspection,
observed-hash selection, import, recheck, cancellation and status now have
distinct AutomationNames that identify their data-only/candidate behavior.
UX11 checks all seven names are present and unique. Native UIA tree, keyboard
focus and Narrator states remain unverified; manual acceptance must cover idle,
inspected, import-ready, busy, stale and cancelled states.

2026-11-15 Installation report panel follow-up: the profile path/load action,
installation report path/read action, downloader metadata path/read action,
cancellation and status now have distinct AutomationNames. UX11 checks all
eight names are present and unique. Native UIA tree, keyboard focus and Narrator
states remain unverified; acceptance should cover idle, loading, loaded,
blocked and cancelled states.

2026-11-15 CSR candidate receipt follow-up: no-project/unavailable states,
producer-reported candidate summary, structural/formal qualification boundary,
raw producer status/trust label, receipt digest and bounded run-HWIR node/edge
sections now expose distinct AutomationNames. UX11 checks all twelve names for
presence and uniqueness. These names expose the existing read-only text; they
do not validate producer assertions. Native UIA tree, keyboard focus and
Narrator output remain unverified and must be checked with the available,
unavailable and populated receipt states before UX-253 is complete.

2026-11-15 IP Providers navigation: the explicit Tool Center action has a
descriptive AutomationName and is disabled when the workspace is absent or
stale. UX11 covers the revision/epoch/warning guard. Native UIA tree, keyboard
focus and Narrator behavior remain open; verify both enabled and disabled
states. Navigation is passive and grants no tool capability.

2026-11-15 Yosys netlist panel: executable/runtime identity inspection,
multi-file source selection, explicitly blocked source action, existing JSON
selection/load/recheck/cancel, structural lookup/filter and dynamic module/cell
navigation now have distinct descriptive AutomationNames. UX11 verifies all 27
static/dynamic-name prefixes are present and unique. Native UIA tree, keyboard
focus and Narrator output remain unverified; test both disabled source execution
and loaded unqualified netlist states.

2026-11-15 FuseSoC core panel: selected local path, picker, unparsed text read,
recheck, cancel, status, digest, header, bounded preview and truncation notice
now have distinct descriptive AutomationNames. UX11 verifies the complete set
is present and unique. The reader remains text-only and does not resolve YAML,
dependencies, generators or hooks. Native UIA discovery, keyboard focus and
Narrator announcements remain open; inspect idle, selected, loaded, stale,
busy and cancelled states.

Historical 2026-11-15 Bender/Edalize check (superseded by the detail coverage
above): both panels now expose ten distinct AutomationNames covering path,
picker, inert read, recheck, cancel, status, observed path, captured digest,
preview and truncation. UX11 checks both ten-name sets for presence and
uniqueness. Readers remain bounded text previews and do not resolve
dependencies, execute hooks, download sources or invoke backends. Native UIA
tree, focus order and Narrator output remain open; inspect idle, loaded, stale
and cancelled states.

2026-11-15 native Tool Center observation: the rebuilt WinUI3v2 app opened on the
current accepted workspace with its local profile Loaded, `Available: 0`, and
host runtime NOT INSPECTED; opening Tools did not inspect or launch an EDA tool.
The UIA tree exposed the catalog and search controls. Clicking the visible search
field then pressing Tab visibly moved keyboard focus to Clear, but the computer
use accessibility `focused_element` summary continued to report the unrelated
Explorer filter field. Treat keyboard traversal as observed, but do not use this
summary as native focus proof; direct UIA/Narrator verification and picker
interaction remain open.

2026-11-15 SystemRDL raw source panel: path, picker, bounded raw read, recheck,
cancel, status, captured digest, preview and truncation notice now have distinct
AutomationNames. UX11 checks the complete set for presence and uniqueness.
The panel does not evaluate includes/properties or infer a relation to a dump.
Native UIA tree, keyboard focus and Narrator behavior remain open; inspect idle,
loaded, stale, busy and cancelled states.

2026-11-17 native Tool Center keyboard/UIA refresh: on the relocated Debug
process (PID 10140), Windows UI Automation `FocusedElement` after clicking the
search field was `Search tool, capability and operation` (`Edit`,
`HasKeyboardFocus=True`). Typing `gtkwave` produced one GTKWave result while the
Explorer query remained empty. Tab visibly focused Clear; Enter cleared the
query and restored 75 matches. The CUA summary continued to say `Filter
Explorer`; direct system UIA plus the visible state show that summary was stale
for this interaction. No EDA inspection, approval, receipt or process occurred;
Tool Center remained `Available: 0` / `NOT RUN`. This confirms the search field
and its first keyboard action only. Full catalog/page traversal, native UIA
tree coverage and Narrator acceptance remain open.

2026-11-15 PeakRDL dump panel: file selection/read/recheck/cancel, read status,
address lookup/results, register filter, captured digest, duplicate/overlap
summary and result count now have distinct AutomationNames. UX11 checks the
complete set for presence and uniqueness. Reader semantics remain read-only
candidate observations. Native UIA, keyboard and Narrator verification remains
open; inspect empty, loaded, filtered, address-match, stale and cancelled states.

2026-11-15 formal report reader disclosure: the panel now distinguishes an
explicitly selected unbound report, a current manifest-bound producer candidate,
and a stale candidate. The current case says the producer-declared scope/report
bytes are bound but unauthenticated, unqualified and Formal NotRun; it does not
claim proof or change explicit file selection/Read behavior. UX11 checks all
three disclosures. Native picker and accessibility review remains open.

2026-11-15 Python runtime cancellation feedback: explicit Cancel now announces
that it is waiting for the metadata operation to stop, then reports the
operation-specific outcome for inventory, recheck, package read or declaration
review. These messages distinguish “no new result accepted” from “existing
snapshot not refreshed”; selection-change cancellation remains a separate
NotRun state and cannot be overwritten by the explicit-cancel completion. UX11
checks all four status projections. Native keyboard/Narrator timing remains
open.

2026-11-15 Verible cancellation feedback: explicit Cancel first announces that
the current operation is stopping, then reports operation-specific completion.
For lint/format rechecks it explicitly preserves the captured result while
stating that current source bytes were not reverified. Completion is bound to
the exact user-cancelled operation; selection invalidation does not overwrite
the new NotRun state. UX11 checks the status projections. Native keyboard and
Narrator timing remains open.

2026-11-15 WaveCrux CSV cancellation: completion is bound to the exact active
operation and reports the operation-specific result. Selection change and
component unmount clear pending explicit-cancel state; UX11 smoke checks the
operation set, wrong-operation binding, replay and invalidation cases. Native
keyboard/Narrator timing remains open.

2026-11-15 Verification dashboard RTL mapping candidate expander: each bounded
row shows graph node/instance, proposed RTL symbol, and producer digest claims
as text. The label explicitly states that the sidecar is unindexed and lacks a
manifest SHA; no source link, navigation, highlight or equivalence claim is
created. UX11 checks route-level status only, not a native row-level UIA tree.
Native keyboard, screen-reader, disclosure at 0/1/100/>100 rows, and stale
workspace/snapshot change behavior remain open.

2026-11-15 GTKWave cancellation: the Cancel action now names its broad scope
and reports exact-operation completion for runtime, session, preview, VCD and
viewer handoff operations. The UX11 smoke checks 11 operation states, exact CTS
binding, one-shot behavior and invalidation suppression. Native keyboard and
Narrator timing remains open.

2026-11-15 native fresh-build check: Tool Center is reachable from the actual
accepted workspace and begins with profile Loaded, host NOT INSPECTED and
Available 0; a Yosys search stays passive and presents source execution as
Blocked. Verification's absent mapping sidecar expands to a zero-row message
with unindexed/UNQUALIFIED/no-navigation disclosure. This confirms route and
fallback presentation only; no positive row data was present. Direct UIA,
keyboard, Narrator and project-switch behavior remain open.

2026-11-15 Tool Center selected-detail placement follow-up: the selected tool
summary, consent controls and fixed workflow details now render above the
paginated catalog. This keeps explicit host actions reachable without scrolling
past a long tool list; approval/session gates are unchanged. UX11 projection smoke
and the WinUI3v2 Release build pass. Native keyboard order, UIA/Narrator reading
order and multi-DPI layout remain unverified, so UX-253 stays Partial.

2026-11-15 GTKWave cancellation follow-up: the Cancel AutomationName now names
runtime check, preview, indexing and handoff operations rather than describing
only the former subset. The dedicated cancellation smoke checks this action
name together with exact-operation completion, invalidation and retained-state
disclosures. Native UIA/Narrator output remains to be verified.

2026-11-15 formal report reader projection: operation status and the explicit captured-text preview now expose separate AutomationNames for file identity, character range and text. UX11 verifies the names are present and unique. This does not establish native screen-reader announcement or change report trust; raw reports remain bounded and unqualified.

2026-11-15 WaveCrux candidate observations: the total/first-100 disclosure and
each visible row now expose distinct, bounded AutomationNames with tick range,
transaction kind and unqualified status. Dynamic transaction labels are
ASCII/control/bidi-neutralized before entering names. UX11 checks distinct row
names, total/preview wording, hostile-label sanitation and length bounds. Native
UIA/Narrator behavior remains open; data and import authority are unchanged.

2026-11-15 producer receipt dashboard: the captured producer run receipts expander
and each summary card now expose distinct-purpose accessible names with the
summary count and detail count. Names are bounded and path-free; UX11 checks the
projection contract. Native UIA/Narrator reading order and announcements remain
NotRun.

2026-11-16 scheduler TDM receipt summary: the bounded Verification row labels
producer counts and manifest-bound receipt/RTL/testbench/log hashes while
separating the producer-declared scheduler/method/HWIR digests as unbound claims.
It states the candidate-model and non-equivalence limits and omits source-map
paths. UX11 checks these disclosures plus missing/stale fallback. Native
UIA/Narrator reading order remains NotRun.

2026-11-16 IP binding inspection status: the initial prompt, picker cancellation,
read/recheck result and blocked diagnostic now share a descriptive AutomationName.
The name uses the Tool Center status sanitizer, so absolute paths and their
remaining diagnostic text are omitted and the final name is bounded. UX11 covers
initial, cancellation, blocked path-redaction and maximum-length cases. Native
UIA/Narrator announcement behavior remains NotRun.

2026-11-16 Slang session status: the disabled-source-session prompt and operation
diagnostics now expose a descriptive AutomationName through the same bounded
path sanitizer used by Tool Center. UX11 covers initial, cancellation, blocked
path-redaction and maximum-length names. Source execution remains Blocked and
native UIA/Narrator announcements remain NotRun.

2026-11-16 scheduler TDM legacy-rank summary: Verification displays all dynamic
gate inputs for both exact profiles (including the four explicit port/runnable
masks in v2), fixed rank claims and producer counts. It distinguishes four
manifest-bound artifacts from the remaining unbound producer digests and omits
large source paths. UX11 covers bounded counts, limits, current/missing/stale
states. Native UIA/Narrator remains NotRun.

2026-11-16 Graphviz candidate status: CandidateReady/Blocked outcome and
diagnostic now expose a separate AutomationName. Dynamic diagnostic text passes
through the shared path-redacting bounded status projection. UX11 covers success,
blocked paths containing spaces and length limits. Render consent and SVG
sanitization policy are unchanged; native UIA/Narrator remains NotRun.

2026-11-16 vector-segment lifecycle summary: the Verification row separates
manifest-bound receipt/lifecycle outputs from the unbound producer log digest,
shows fixed vector and port counts, and omits tool/runtime/source paths. UX11
covers current, missing and stale summaries. The claim remains
UNQUALIFIED/StructuralOnly/Formal NotRun; native dashboard UIA/Narrator remains
NotRun.

2026-11-16 SMT legality guard-plane summary: Verification presents the
manifest-bound receipt digest and producer-reported vector count/oracle while
stating that certificate allow is supplied input and no equivalence/proof follows.
Tool/version/source metadata and paths are omitted. UX11 covers current,
missing and stale projections; native UIA/Narrator remains NotRun.

2026-11-16 composed page-fault v18 summary: the Verification row keeps the
producer candidate RTL digest separate from the mismatching published RTL pin,
labels the receipt inconsistent, and shows only manifest-bound receipt,
published artifact, HWIR, MLIR and vector hashes. UX11 covers the mismatch,
UNQUALIFIED/StructuralOnly/Formal NotRun, no-equivalence boundary and
current/missing/stale projections. Native UIA/Narrator remains NotRun.

2026-11-16 SMT duplicate-retry summary: the Verification row labels the
producer-reported abstract attempt-state crosscheck and binds only its receipt
digest; no output artifact relation or equivalence is implied. UX11 covers
current/missing/stale states, Formal NotRun, scope limits and path omission.
Native UIA/Narrator remains NotRun.

2026-11-16 SMT nomination-repeat summary: Verification shows the unqualified
producer admission scope, source input count, and manifest-bound receipt SHA.
Producer source paths/digests and sibling graph/IR values are excluded. UX11
covers source-path omission, no-equivalence boundary, Formal NotRun, and
current/missing/stale states. Native UIA/Narrator remains NotRun.

2026-11-17 native Tool Center keyboard traversal refresh: in relocated Debug PID
19484, visible focus moved from search to Clear, through the capability filters
and trust-stage filters, then scrolled the catalog to the one-result GTKWave
card. Tab reached `Inspect file (passive)`, `Details` and `Existing workflow`
in order; none was activated. The result count was 1, page 1 of 1. Tool Center
remained `Available: 0` / `NOT RUN`; no inspection, approval, handoff or EDA
process occurred. This confirms one filtered card's keyboard path only. The
computer-use focus summary remained stale at `Filter Explorer`; visible focus
rings were used for this pass. Multi-card/multi-page traversal, full UIA tree,
Narrator and broader accessibility acceptance remain open.

2026-11-17 Tool Center pager focus follow-up: changing a 75-result catalog
page replaced the card set and left the next Tab focus outside Tool Center. Pager
buttons now keep their WinUI element references; after a real page change the
component restores keyboard focus to the same direction (Next or Previous),
without moving focus for search/filter rerenders. Relocated Debug native
acceptance showed 75 matches / 7 pages: after clicking Next once, Enter advanced
page 2→3; Shift+Tab focused Previous and Enter returned page 3→2. Tool Center
remained Available: 0 / NOT RUN; no passive inspection, approval, receipt or
EDA process occurred. Build succeeded with 179 warnings; UX11 projection smoke
passed. This verifies pager focus on adjacent pages, not full keyboard traversal
from search through all 7 pages, UIA tree completeness or Narrator behavior.

2026-11-17 Tool Center page announcement follow-up: the result-count/current-page
summary is now a polite live region so a page or filter update can be announced
while keyboard focus remains on the pager. UX11 smoke checks the live-setting
contract and the relocated Debug build plus `--ux11-self-test` pass. Native
Narrator announcement and full UIA acceptance remain NotRun.

2026-11-17 fresh relocated native keyboard check: after entering Tool Center,
keyboard input filtered 75 results to GTKWave (1); Ctrl+A/Backspace restored
75 results over 7 pages. Tab visibly focused All capability area. The CUA
FocusedElement text remained at Explorer despite the visible focus and working
search, so it is not accepted as UIA focus proof. No inspect/approval/receipt or
EDA process occurred. Full card/page traversal, UIA tree and Narrator remain
NotRun.

2026-11-17 relocated-project recheck: the user confirmed the WinUIv2 move to
`src/CircuitWeave.Studio.WinUI` did not change code. Fresh Debug build passed
with 0 warnings/errors and UX11 projection self-test passed. Native keyboard
search/clear again showed GTKWave 1/1 then 75/7 and visible Tab focus on All;
the CUA focus summary remained stale at Explorer. This is not full keyboard,
UIA tree or Narrator acceptance, all of which remain NotRun.

2026-11-17 native GTKWave handoff keyboard follow-up: from the existing
waveform handoff view, visible Tab focus traversed the P00 manifest field and
picker, skipped disabled P00 Verify, reached the session preparation button,
then the waveform path, picker and explicitly labeled demonstration-sample
button, followed by Check candidate. `Allow once and open` was visibly disabled.
The focused Check candidate action was invoked without selecting a sample; the
panel correctly reported `Blocked · Select an absolute local waveform path.`
No handoff preparation, sample selection, runtime recheck, approval or EDA
process occurred. This confirms only the visible keyboard order and missing-path
negative; sample preview and native UIA/Narrator acceptance remain open.

2026-11-17 native demo-preview follow-up: selected the bundled demo VCD and
ran bounded Check candidate. The panel exposed the candidate file and digest,
kept `Allow once and open` disabled, and reported viewer/RTL verification
`NotRun`; the UI identifies the file as a demonstration, not a simulation
result. No runtime recheck or launch occurred. This confirms one passive sample
preview state, not screen-reader announcement, waveform fidelity or approval
accessibility; native UIA/Narrator acceptance remains open.

2026-11-17 native keyboard runtime-check route: after reacquiring Studio, Tab
focus visibly traversed waveform picker → demonstration sample → Check candidate
→ Recheck pinned GTKWave runtime. Enter activated only the focused passive
recheck; busy controls disabled while 330 profile-declared runtime files were
checked. The completion state was exposed in the UIA tree with matching set
SHA-256 and the publisher/system-DLL caveat. One-use open became enabled and
was left untouched. This confirms keyboard access and resulting status text for
one current positive runtime-check state; spoken Narrator announcement,
complete UIA tree, stale/cancelled outcomes and the approved-action route remain
unverified.

2026-11-17 relocated Release layout check: GTKWave candidate/recheck actions
are grouped in the first row; VCD index, one-use open and Cancel are in the
second row. A native screenshot at the current 1466-pixel window width showed
all three second-row controls fully inside the viewport. In this fresh session
no waveform was selected, so Index and Allow once remained disabled; no
candidate check, runtime recheck, approval or launch occurred. This confirms
visible layout only, not keyboard/UIA/Narrator access or narrow-window/DPI
behavior.

2026-11-17 GTKWave approved-handoff cancellation smoke: UX11 now cancels the
caller operation token after the fake runner receives the one-use opaque open
token, and observes cancellation before runner completion; session-disposal
cancellation remains covered separately. This validates host-wrapper token
propagation only. Native Cancel activation/status, UIA/Narrator, real process
tree termination and staging cleanup remain NotRun.

2026-11-17 Tool Center entry-focus follow-up: the search mount handler now
focuses immediately when the TextBox is already loaded, otherwise it attaches a
one-shot `Loaded` handler; panel-wide pointer/key handlers that suppressed this
entry focus were removed. On the rebuilt relocated Release app, opening Tools
showed the search focus underline and immediate keyboard text populated the
search without clicking it. The CUA focus summary still named `Filter Explorer`,
so its focused-element report disagreed with the visible focus ring and typed
input. Tool Center remained `Available: 0` / `NOT RUN`; no inspection, approval
or external process occurred. Initial search typing is confirmed for this run;
authoritative full UIA traversal and Narrator acceptance remain open.
