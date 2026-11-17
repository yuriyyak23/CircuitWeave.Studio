# External Tools adoption — текущее состояние

Срез 17 ноября 2026. Реальные установки, профили, бинарники и CI необходимо проверять заново: результаты предыдущих запусков не являются текущим подтверждением. Актуальный WinUIv2 проект расположен в `src/CircuitWeave.Studio.WinUI`; перенос из `src/WinUI3v2` выполнен без изменения кода и подтверждён пользователем, ссылки запуска синхронизированы.

## Границы

- Доступность в каталоге или download report не означает установку, идентичность или разрешение запуска. Installation report — декларация; локальный профиль закрепляет исполняемые файлы и runtime.
- Запуск выполняется только по явному действию пользователя через закреплённую capability, approval bridge, лимиты и отмену. Проектные файлы не предоставляют права на запуск hooks или произвольных команд.
- Source execution Slang/Yosys остаётся **Blocked**. [Отдельный план изоляции](external-tools-isolation-evidence/README.md) и [промпт](external-tools-isolation-evidence/PROMPT.md) определяют необходимые независимые проверки на pinned инструментах. Version probe не является доказательством границы.
- Producer receipts и отчёты показываются как `UNQUALIFIED`; `StructuralOnly` и `Formal NotRun` не повышаются на основании producer PASS, SHA или открытия viewer. C#↔HWIR↔RTL и formal equivalence этим не доказаны.
- WebView policy не ослабляется; сеть требует отдельного security проекта. VCD/Yosys readers и fallback сохраняются.

## Реализованные направления

Tool Center объединяет profile-backed fixed-version actions и одноразовые разрешения. GTKWave использует отдельный handoff; verible предоставляет явные действия lint/format. Формальные SBY/EQY/MCY маршруты читают отчёты, IP/CSR панели — ограниченные данные без resolver/hooks. Source-only и library entries не объявляются установленными программами. Точный перечень возможностей определяется текущим registry и локальным профилем.

Verification показывает ограниченные, manifest-checked producer receipts с пояснением происхождения и незакреплённых утверждений. Подробнее о поддерживаемых публикациях, отказах и ограничениях — [EXT08](../implementation/EXT08_ProducerBundleProbe.md). Реальный Graphviz render остаётся NotRun при отсутствии pinned установки; синтетический wrapper smoke описан в [EXT10](../implementation/EXT10_ToolPanels.md).

Native acceptance refresh (2026-11-16): relocated WinUI Release app restored a saved structural-only workspace. Tool Center showed a loaded local profile and `Available: 0`; passive inspection matched GTKWave EXE bytes, then a separate no-launch runtime recheck matched its 330 declared files. Publisher and Windows system DLLs remain unauthenticated. The viewer workflow stayed unprepared and the one-use open action disabled. The explicitly labeled demo VCD passed bounded preview/index/read (2 signals, 3 transitions) with viewer and RTL verification NotRun; no EDA process was observed. A later native pass started and cancelled an active passive runtime recheck; the UI reported `Cancelled`, said runtime bytes were not freshly verified, and retained the waveform preview. A separate temporary waveform copy passed preview; an external byte change cleared the candidate and produced a stale status, confirming one best-effort waveform-change path. UX11 passed after the card-wrapping fix. This does not qualify launch behavior or close stale-runtime, approved-handoff cancellation or UIA/accessibility acceptance; details are in the integration queue and implementation notes.

Operator profile startup refresh (2026-11-17): WinUI now accepts `--external-tools-profile` independently of `--project`. A unique temporary profile produced an empty scaffold and the native setup dialog displayed that path and reiterated that inventory metadata grants no launch permission. Invalid relative profile syntax also showed a dedicated usage dialog and reported that no profile was loaded or tools inspected/launched. Parser/provider smokes cover invalid/noncanonical paths, missing parent and directory targets; ToolProviders passed 250 assertions with two symlink-specific cases skipped for host privilege. This is profile-file isolation only: per-user preferences and AppContainer recovery remain shared.

Native inventory follow-up (2026-11-17): with that temporary empty profile selected, Tool Center showed `Available: 0`, `NOT INSPECTED`, and a blocked setup state naming missing Verible format sibling/version pin and GTKWave runtime. The inventory view described the installation report as untrusted declarations and explicitly said its paths, versions and archive hashes do not prove executable identity or permission. The downloaded-artifact view labeled the report `metadata only`, showed `oss-cad-suite` as `download metadata only`, and said artifacts are not installations or executable pins. No tool was pinned, inspected, approved, or launched. Native ACL denial, actual missing/stale local-pin flows, keyboard/UIA acceptance, and whether the attempted installation-report read completed are still `NotRun`; per-user preferences and AppContainer recovery remain shared.

Current startup-profile validation (2026-11-17): `--validate-startup` now uses `LoadForInspectionAsync`, which skips AppContainer recovery and scaffold creation. The command passed an absent-profile/no-create control and loaded the actual LocalAppData profile (10 executable pins, 19 installation declarations, 64 download metadata records) without starting EDA. Passive rehash confirmed all 10 executable pins and every file plus aggregate identity hash in runtime maps: GTKWave 330, Yosys 9, CIRCT 11, firtool 11, vvp 7, Verilator 245 and Icarus 43. Seven same-ID installation declarations matched executable SHA and declared version; Verible formatter, vvp and GTKWave have no same-ID declaration. All 10 execution-limit overrides match host defaults and hard ceilings. PE version resources are absent on eight executables and `0` for CIRCT/firtool, so CLI versions remain unverified. These checks do not establish publisher identity, full loader closure or runtime execution. Current file audit below corrects the older inference from report status: the 2026-11-14 OSS CAD record says `downloaded`, but its recorded local archive path is absent and the available 2026-11-10 cache archive has a different size/SHA.

Current download-path audit (2026-11-17): all 12 records marked `downloaded` in the ExTool-root report point to missing files under the former Studio downloader path. The `CircuitWeave_External_Tools_Downloader` checkout is absent from Studio, Producer and ExTool, and no tracked/history source was found. Two cache archives (slang-server and Verible) match their recorded SHA and sizes; the available OSS CAD and CIRCT archives do not match the corresponding report records. A separate ExTool downloads report contains one existing gdsfactory wheel. The 64-row report remains historical metadata; none of these records proves current downloaded payload availability, installation or launch permission. Restore the downloader only from a trusted source copy with verified checksums.

## Открытая работа

Приоритеты и конкретные блокировки — в [очереди интеграции](External_Tools_Integration_Queue.md); UX и native acceptance — в [плане рефакторинга](External_Tools_Refactor_Plan.md). Архитектурные контракты: [providers](../architecture/PROVIDERS.md), [publication и launch](../architecture/FILE_PUBLICATION_AND_LAUNCH.md), [security/UI](../architecture/SECURITY_AND_UI.md), [external tools](../architecture/external-tools/README.md). Исторические наблюдения сохранены в [локальном журнале](../sources/External_Tools_Local_History_2026-11-14.md) и истории Git; они не заменяют текущую проверку.

EXT08 page-fault update (2026-11-17): the producer's actual `pagefault-delivery-composed-studio-v7` publication now exists and the production Studio loader/probe accepts its manifest-bound v2 receipt and RTL/vector bytes. This confirms byte association only; the receipt remains `UNQUALIFIED / StructuralOnly / Formal NotRun`, with no equivalence or proof claim. The inconsistent v18 publication remains unchanged and unbound. No publisher or EDA tool ran in this Studio verification.

Native stale-pin follow-up (2026-11-17): a disposable profile copy used a validly structured but wrong GTKWave executable SHA and a correspondingly stale runtime map identity. Tool Center loaded it; passive inspection showed a blocked executable-SHA mismatch and invalidated the previous observation. No approval or execution action was taken, the installed binary and real startup profile were not changed, and no EDA process was present. Native wrong-version and stale-runtime-DLL states remain open.

Native GTKWave stale-runtime follow-up (2026-11-17): a structurally valid
isolated profile with a wrong `lib/iconv.dll` digest produced
`Blocked · STALE: current GTKWave executable/runtime files differ from the
trusted profile` after the explicit runtime recheck. The handoff remained
`NOT READY`; no viewer or EDA process launched. Actual installation bytes and
the LocalAppData startup profile were unchanged. This confirms a passive stale
runtime-map path only; native consent and launch acceptance remain open.

Native declared-version mismatch (2026-11-17): on a disposable profile with
`circt` declared as `firtool-9.999.0` while the installation report declares
`firtool-1.163.0`, startup opened the incomplete-settings dialog and disclosed
that reports do not authorize launch. The ownerless modal could not be targeted
to read inventory details, so the exact per-tool blocked row remains NotRun.
No EDA process ran. CLI wrong-version output still requires a separate explicit
version-only approval test.

Stale-profile guidance follow-up (2026-11-17): native wrong-version startup now
identifies that a local profile already contains pins and recommends reviewing
mismatched entries instead of reinstalling or overwriting from report metadata.
The dialog continues to state that report metadata grants no launch permission.
ToolProviders smoke passed 251 assertions; no EDA tool was launched.

UX/provider cancellation follow-up (2026-11-17): waveform preview now labels
published workspace artifacts, operator-selected local files and the bundled
demo sample separately; the sample remains explicitly “not a simulation
result.” Explicit approved-panel cancellation returns `Cancelled` and suppresses
late output while stale/revoked workspace results stay `Blocked`. ToolProviders
smoke passed 252 assertions, EXT10 passed 76 mocked-runner assertions and the
relocated WinUI UX11 self-test passed. Native rendering/Narrator acceptance of
the new labels remains `NotRun`; these checks do not change tool qualification
or the Slang/Yosys source-execution gate.

Native keyboard follow-up (2026-11-17): Tab reached the top-level Tools button and Enter opened Tool Center with the profile loaded, `Available: 0` and `NOT RUN`; the navigation itself did not inspect or launch a tool. Further Tab moved to top-level Help rather than an inner Tool Center control. Full keyboard traversal, screen-reader announcements and accessibility acceptance remain `NotRun`.

Fresh UIA snapshot (2026-11-17): while Waveforms was visible, the reported
focused element was `Filter Explorer` (element 109). This snapshot does not
verify keyboard traversal or Narrator output; native focus placement remains
an open acceptance item, as recorded in [EXT10](../implementation/EXT10_ToolPanels.md).

The UX02 command palette now includes an explicit Tool Center entry routed
through the existing workspace-revision guard. Release UX02 search/dispatch
smoke and UX11 passed after the change. A fresh `bin\\Release` app exposed the
palette and Tool Center command in its native UIA tree. A subsequent native
activation opened Tool Center; search accepted text after a direct click, but
initial focus remained on Explorer. Route dispatch is confirmed, focus transfer
fails, and keyboard and Narrator acceptance remain open.
Passive `VersionInfo` inspection found no usable release-version resource on
the pinned binaries (CIRCT/firtool expose numeric zero); this does not replace
the fixed CLI-version actions, which remain user-approved operations.

Native Tool Center route/focus (2026-11-17): a fresh Release process exposed the palette command and opened Tool Center. The panel showed a loaded local profile and `Available: 0`; no inspection or launch occurred. Search accepted input after a direct click, but route entry left focus on Explorer and typing did not populate the query. Route dispatch is confirmed; automatic initial search focus, keyboard traversal and Narrator acceptance remain open.

Relocated-project verification refresh (2026-11-17): `dotnet build src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64 --no-restore -v:q` succeeded with 0 warnings and 0 errors. UX02 and UX11 semantic self-tests passed. EXT08 actual producer v7 and v18 production-loader probes passed; `git diff --check` reported no whitespace errors (Git emitted line-ending conversion notices for the existing mixed working tree). Native Tool Center showed a loaded profile and `Available: 0`; explicit search-field click and input worked, while immediate route-entry typing and UIA focus reporting remain unresolved. No EDA or proof tool ran. Source execution for Slang/Yosys remains Blocked pending the separate isolation evidence gate.

Focus fix verification (2026-11-17): Tool Center now requests search focus on the TextBox `Loaded` event, after `XamlRoot` exists, and removes the event handler on unmount. Native `TryFocusAsync` succeeded and typed input populated the search without clicking the field. UIA continued to label Explorer as focused; this discrepancy and full keyboard/Narrator acceptance remain open. The final clean Release build for this edit succeeded with 179 warnings and 0 errors; UX02/UX11 passed. No EDA or proof action ran.

Focus race hardening refresh (2026-11-17): replaced `TryFocusAsync` with a
synchronous keyboard-focus request from `Loaded` to remove the in-flight
request race, and contained focus exceptions during teardown. Relocated Release
build: 0 warnings, 0 errors; UX02 and UX11 passed. The rebuilt native run did
not independently confirm keyboard focus; UIA continued to report Explorer.
Automatic initial search focus and complete keyboard/screen-reader acceptance
remain open. No EDA or proof tool ran.

Current profile inventory refresh (2026-11-17): a second passive audit confirmed
all 10 pinned executable bytes and GTKWave (330), Yosys (9) and Icarus (43)
runtime-map entries match their local profile hashes. Seven same-ID install
report declarations also match profile version and digest; three pins have no
same-ID declaration. The installation report remains OSS CAD Suite 2026-11-10;
the separate 2026-11-14 download record says `downloaded` / `NOT RUN`, and its
archive is absent from the expected cache path. Therefore there is still no
evidence that the newer package was installed. No binaries were launched.

Native keyboard-entry confirmation (2026-11-17): on the rebuilt app, Tool Center
search received `gtkwave` immediately after route entry without a mouse click;
the visible result count narrowed to one GTKWave card. Tab visibly advanced
from Clear to All capability and HDL. UIA continued to identify Explorer as the
focused element, so structured focus reporting is unreliable/inconsistent; full
card-action traversal, Narrator and broader native acceptance remain `NotRun`.
No profile inspection, approval or tool launch occurred.

Native card traversal follow-up (2026-11-17): on the filtered one-card GTKWave
result, keyboard Tab moved from category and trust filters through passive
Inspect file, Details and Existing workflow. No button was activated; Tool
Center remained `Available: 0` / `NOT RUN` with no receipts. UIA continued to
report Explorer as focused. This confirms one-result card-action traversal only;
full result paging/order, Narrator and accessibility acceptance remain open.

Windows UIA harness refresh (2026-11-17): repaired strict-mode package pin
lookup and two malformed/duplicated UX18 QA scripts; all four parse-only checks
pass on Windows PowerShell 5.1. The live harness observed 100% DPI and eight
focus names, but its NoProject label and UIA navigation checks failed. This
leaves native UIA navigation/focus consistency and complete accessibility
acceptance open; the separate visible keyboard traversal remains limited to
one filtered GTKWave card. No EDA tool was inspected or launched.

2026-11-17 UIA correction: the earlier no-project run was misdeclared; the
window contained an already loaded sample workspace. A `Loaded` rerun observed
100% DPI and reached Architecture, Source Map and Verification with native
command-palette UIA, then intermittently failed HWIR Graph lookup. A separate
bounded UIA activation reached HWIR Graph and its active-document status. Focus
sampling covered only eight controls; full route/focus/accessibility acceptance
remains open.

Local downloader path reconciliation (2026-11-17): the current bootstrap tree
contains `downloader-catalog.json` and `scripts/catalog_download.py`, but the
separate `CircuitWeave_External_Tools_Downloader` checkout and its `downloaded`
folder are absent from the Studio workspace and have no recoverable path history
in the local Studio/Producer Git refs. The tracked bootstrap catalog is the only
locally confirmed catalog; it is not evidence of the missing checkout's contents.
Its standalone script defaults to `CircuitWeave_External_Tools_Install\downloaded`,
while the historical report points to the missing sibling checkout. The Installer
README separately documents `downloads/<tool-id>` for its integrated profile.
These are distinct output contracts; do not infer they share a root or recreate a
catalog by copying the bootstrap catalog. The current local download report
contains 64 records (12 downloaded, 47 errors, 3 manual, 2 bundled) and remains
`NOT RUN` for installation/execution. All 12 downloaded records contain a
`local_path`, but none of those targets currently exists. Hash comparison found
exact payload bytes elsewhere for the Slang Server and Verible archives under
renamed files in `ExTool\cache`, and for the
gdsfactory wheel under `ExTool\downloads`; these are artifacts only. Streaming
SHA of the uniquely matching Slang Server and Verible executable entries
inside those ZIPs matched the current profile-pinned executable bytes. This is
byte correspondence, not archive publisher authentication, loader closure or
permission to launch; Tool Center remains `Available: 0` until a separate
explicit host inspection. The cached OSS CAD Suite file is the 2026-11-10
archive and does not match the 2026-11-14 report SHA; the cached CIRCT archive
also has a different size/SHA from its report entry. The active profile and
installation declarations remain on the 2026-11-10 package. No download,
extraction or EDA launch was performed.

Formal report picker state follow-up (2026-11-17): UX11 now covers successful
in-root file selection, relative-path mapping, prior-capture invalidation,
no-tool-run disclosure and rejection of an out-of-root choice, in addition to
preserving state on cancel. The relocated WinUI Debug build succeeded in a
temporary output directory (0 errors, 179 warnings) and its
`--ux11-self-test` passed. Native picker/accessibility acceptance remains
NotRun; source execution for Slang/Yosys remains Blocked by the independent
isolation evidence gate.

Native Tool Center firtool pass (2026-11-17): on the relocated temporary Debug
build and saved sample workspace, the local profile loaded and initially showed
`Available: 0` / `NOT RUN`. Keyboard search selected the single `CIRCT firtool`
card; its expected CLI version was `firtool-1.163.0`, still `NOT OBSERVED`.
Explicit passive host inspection matched the pinned executable and separate
runtime map, advancing the UI to `Available: 1`; approval remained required and
no version invocation or external process occurred. UIA continues to report
Explorer as focused despite visible search interaction. This does not establish
publisher identity, complete loader closure, CLI version or compiler behavior.
Native consent/cancellation and full accessibility acceptance remain open.

Downloader-report discovery correction (2026-11-17): native use of the moved
WinUI build exposed that optional metadata lookup followed the temporary
`AppContext.BaseDirectory` rather than the selected local profile's
installation-report path. Studio now discovers the sibling report from the
loaded profile while retaining app-directory first-run hints. Full ToolProviders
smoke passed 256 assertions; startup validation loaded 19 declarations and 64
download metadata records; WinUI Debug build passed with zero warnings/errors
and UX11 passed. Native Advanced Inventory showed the actual report paths and
the suite row as metadata only. No EDA executable was launched. Download status
does not prove installation, pins or permission; native consent and CLI version
checks remain open.

Fresh GTKWave sample preview (2026-11-17): on the corrected relocated Debug
build, the bundled VCD was explicitly labeled a demonstration sample, not a
simulation result. Bounded preview retained `viewer NotRun · RTL verification
NotRun`; local indexing reported 2 signals, 3 transitions, tick 5 and 1 ns.
The handoff panel later reported session ready, but no runtime recheck,
approval, version action or viewer launch occurred. A process snapshot found no
EDA tool. This confirms sample-origin disclosure on this build, not waveform
fidelity or native accessibility; signal query was not completed.

Fresh native published-VCD signal query (2026-11-17): the relocated WinUI
build indexed the exact published workspace artifact and returned 2 signals,
3 transitions, tick 5 and timescale 1 ns. Exact `scalar_addw.clk` over ticks
0–5 returned `0: 0` and `5: 1`; unknown `scalar_addw.missing` returned
`Blocked · Unknown exact hierarchical VCD signal ID`. Viewer and RTL
verification stayed `NotRun`; no GTKWave runtime check, approval, version
command or launch occurred. No EDA process appeared in the post-check snapshot.
This closes one native signal-query positive/negative observation only; it
leaves keyboard/accessibility acceptance and waveform fidelity open.

Relocated WinUI smoke/native follow-up (2026-11-17): the current
`src/CircuitWeave.Studio.WinUI` Debug project ran `--ux11-self-test` with exit
0 and `UX11 projection smoke: PASS`; its compilation emitted nullable, CsWinRT
and generated-XAML warnings. An isolated-profile native startup with an absent
GTKWave runtime directory showed `BLOCKED setup` naming `lib/OpenAL32.dll`,
`Available: 0`, and `NOT RUN`; opening Tool Center performed no inspection or
launch. UIA continued to report `Filter Explorer` focused after the visible
Tool Center search field was clicked, leaving native keyboard/search acceptance
open. The real LocalAppData profile and installed runtime were not modified.
Environment policy rejected cleanup of the one-file temp test profile; the
Studio window itself was closed.

Native search/UIA correction (2026-11-17): a fresh relocated Debug interaction was checked using Windows UI Automation `FocusedElement`, not the CUA summary. After clicking search, UIA identified `Search tool, capability and operation` as the focused Edit in Studio PID 10140. Typing `gtkwave` showed one matching card; Tab visibly focused Clear and Enter cleared the query, restoring 75 matches. The CUA summary's `Filter Explorer` label was stale for this interaction. Tool Center remained `Available: 0` / `NOT RUN`; no inspection, approval or EDA process occurred. This confirms that search path only; broad keyboard, paging and Narrator acceptance remain open. Earlier observations are retained as historical results.

EXT08 generic loader compatibility (2026-11-17): the former AddWord-specific
default probe rejected `typed-slot-facts` at its project-ID assertion after the
production loader had opened it; that failure was harness scope, not consumer
incompatibility. New `--generic-workspace` probe passed against the actual
Producer publication (13 manifest artifacts, all declared sizes and SHA-256
matched, default HWIR StructuralOnly) and a disposable well-formed stale-HWIR
pin was refused. This does not add a typed-slot receipt reader or validate its
producer assertions. No EDA tool/proof ran; producer worktree was not changed.

Native keyboard traversal refresh (2026-11-17): on the relocated Debug app,
keyboard search reached the single GTKWave result (1 match, page 1 of 1). Tab
moved through visible capability/setup filters and automatically scrolled to
the card; focus reached the passive inspect, details and existing-workflow
buttons. No button was activated; Tool Center stayed `Available: 0` / `NOT RUN`
and no EDA process appeared. The CUA focus summary remained stale, but visible
focus rings showed the actual control. This confirms one filtered-card route;
all-card/page traversal, UIA tree and Narrator are still open.

Native Tool Center multi-page keyboard follow-up (2026-11-17): the relocated
Debug catalog showed 75 results on 7 pages. After the first mouse click to Next,
Enter advanced page 2→3, Shift+Tab focused Previous and Enter returned 3→2.
Studio now restores focus to the pager direction after page replacement; before
the change, focus escaped to the workspace after a card-set rerender. No file
inspection or tool action was activated; Tool Center stayed Available: 0 / NOT
RUN, with no EDA process. Build passed with 179 warnings and UX11 smoke passed.
This is adjacent-page keyboard evidence, not complete all-page, UIA or Narrator
acceptance.

Tool Center live page announcement (2026-11-17): the result-count/current-page
summary now carries a polite live-region setting to announce updates after
filtering and paging. UX11 checks the setting and the relocated Debug build plus
`--ux11-self-test` pass. Native Narrator and full UIA acceptance remain NotRun;
this does not close accessibility acceptance.

Current host inventory refresh (2026-11-17): read-only SHA-256 verification of
the effective local profile found 10/10 executable pins and 656/656 declared
runtime files matching. The 9 executable-limit profiles corresponding to
catalogued host actions match code defaults. The installation report has 19
inventory declarations; 7 correspond to pinned executable IDs and their
declared executable paths exist. The download report contains 64 metadata
records; 12 historical local paths are absent. PE VersionInfo was empty for 8
tools and 0/0 for the two CIRCT binaries. No CLI version probes or EDA tools ran.
This confirms current byte identity/inventory only, not package authenticity,
CLI compatibility or permission to execute; Slang/Yosys/Icarus source gates are
unchanged.

Fresh relocated native keyboard check (2026-11-17): Studio Debug was launched
from the relocated project. On entering Tool Center, keyboard input `gtkwave`
filtered the 75-result catalog to GTKWave (1 result); `Ctrl+A` and Backspace
restored 75 results across 7 pages. Tab visibly focused the All capability
filter. CUA's FocusedElement summary continued to name Explorer despite the
visible focus ring and successful search input, so it is not treated as UIA
focus proof. Tool Center remained `Available: 0` / `NOT RUN`, no receipt or
inspection occurred, and no EDA process was present. Full page/card traversal,
UIA tree completeness and native Narrator announcement remain NotRun.

Relocated-project confirmation (2026-11-17): user confirmed WinUIv2 was moved
to `src/CircuitWeave.Studio.WinUI` without code changes. The root and project
solutions and `eng` launch/build scripts point to that project; remaining
`src/WinUI3v2` references are historical documentation. A fresh Debug
`dotnet build --no-restore` completed with 0 warnings/errors, and the matching
`--ux11-self-test` passed. A fresh native Tool Center check again filtered to
one GTKWave result, restored 75 results / 7 pages with Ctrl+A/Backspace, and
visibly focused All capability area with Tab. The CUA FocusedElement summary
remained stale at Explorer, so no UIA focus claim is made. Status stayed
`Available: 0` / `NOT RUN`; no receipt, inspection, approval or EDA process.
Full keyboard traversal, UIA tree completeness, Narrator and native
accessibility acceptance remain NotRun.

2026-11-17 relocated native GTKWave handoff pass: the workflow prepared a
session bound to the current accepted workspace revision without launching a
tool. The selected bundled demonstration VCD was explicitly labeled as not a
simulation result; its bounded candidate preview was 310 bytes with SHA-256
`62123CE77E50264BDC8566787E643C2272463367CE2AFB3846B6097C740C1386`.
Viewer and RTL verification remained `NotRun`. Pinned-runtime recheck matched
330 local profile-declared files (set SHA-256
`71E05756EF7B3D42FDC04185F9E0CDE6C04A38981E85F4349CF6288449AAAA61`), with an
explicit disclosure that publisher and Windows system DLLs are not
authenticated. “Allow once and open” became enabled but was not selected; no
version action or EDA launch occurred. The post-close process snapshot was
empty. This confirms local byte identity and bounded sample handling only,
not provenance, CLI compatibility, waveform fidelity or launch behavior.

Fresh profile/install-copy audit (2026-11-17): current LocalAppData profile
passed the read-only ToolProviders `--validate-profile` mode: all 10 executable
pins are current native x64 PE bytes, and GTKWave (330), Yosys (9), CIRCT (11),
firtool (11), Icarus (43), vvp (7), and Verilator (245) declared runtime maps
match their files and aggregate identities. `--validate-startup` passed its
absent-profile/no-scaffold control and loaded 19 installation declarations plus
64 download metadata records without recovery, scaffold creation or EDA launch.
All 10 profile execution limits equal current host defaults. Both the main
ExTool-root report and separate `final` report have 11 existing executable
entries with matching SHA-256; `verified-install` has an empty report `entries`
object. This is byte consistency for the declared sets, not publisher trust,
complete dependency closure or CLI version confirmation.

Fresh local report-path check (2026-11-17): the ExTool-root download report has
64 records, 12 labeled `downloaded`, and none of those 12 recorded local payload
paths currently exists. The separate `ExTool/downloads/download-report.json`
has 34 records: one gdsfactory wheel is present, 30 are errors and 3 are
manual. This is not a source for restoring the missing Studio Downloader or
proof that any additional tool is installed.

Fresh relocated Debug consent precondition check (2026-11-17): Yosys details
showed the configured executable pin and fixed `version` action, but host runtime
was `NOT INSPECTED`; Approve, Run, and Revoke remained disabled. No version
action, consent, receipt or EDA process occurred. Native consent issue/revoke
and CLI version remain `NotRun`; reaching them requires the explicit host
inspection step. A current source audit confirms the host inspection itself
uses the read-only `InspectCapabilityAsync` path and never invokes `--version`
or a tool. Fresh native Debug inspection then showed `Available: 1`, pinned
Yosys executable/runtime-map match, approval still required, `CLI output NOT
OBSERVED`, Run disabled and `NO RECEIPTS`. The post-inspection EDA process
snapshot was empty. Native approval issue/revoke awaits explicit user
authorization; CLI version remains `NotRun`.

Disposable Yosys stale runtime native negative (2026-11-17): a temporary copy
changed `libgcc_s_seh-1.dll` to a different valid SHA-256 and recomputed its
runtime-map aggregate. ToolProviders `--validate-profile` rejected the altered
inventory (exit 1) after executable pin and GTKWave checks passed. Direct launch
of the relocated Debug EXE with `--external-tools-profile <fixture>` was
confirmed from its process command line. Tool Center passive inspection then
reported `Blocked · Yosys runtime identity differs from trusted host pins`,
`Available: 0`, consent `None`, Approve and Run disabled, and `NO RECEIPTS`.
No `--version` or source action ran, and the post-check EDA process snapshot
was empty. The real profile and installed files were untouched. This closes the
stale runtime-map prelaunch UI negative only; CLI version, approval issue/revoke,
and the separate Slang/Yosys source-execution evidence gate remain open.

Yosys revoke-state fix and missing-runtime startup negative (2026-11-17): the
native stale-map session showed Revoke enabled despite consent `None`. Tool
Center now gates Revoke on a live current grant and performs the revoke
atomically; smoke covers None, single revoke, replay and expiry. Full provider
smoke passed 259 assertions, relocated Debug build succeeded (179 warnings, 0
errors), and UX11 smoke passed. Separately, direct Debug startup with a TEMP
profile whose Yosys runtime directory was empty showed the native setup dialog
for missing/stale pins and stated no tool was launched. Neither the real profile
nor installed package was modified, and no EDA process appeared. This does not
verify post-startup missing-DLL passive inspect or a CLI version result.

Native setup inventory follow-up (2026-11-17): the running relocated Release
UI opened Setup / advanced inventory from Tool Center. It displayed the
effective profile and ExTool-root report paths and labeled report entries as
untrusted declarations and downloads as metadata only. Fresh local checks
showed 11/11 executable SHA matches in each current 19-entry ExTool-root and
separate 18-entry `final` installation report, with 10 active profile pins.
The ExTool-root download report contains 64 records; all 12 marked downloaded
have absent payload paths. A distinct 34-record report under `downloads` has
one downloaded payload present with matching size and digest. Tool Center
showed no receipts, and a process snapshot found no EDA process. No profile,
installation or downloaded payload was modified. This closes native inventory
screen access and a fresh local declaration/payload audit only; direct
startup-dialog handoff, ACL denial and broader accessibility remain open.

Revoke post-fix native recheck (2026-11-17): with the disposable stale Yosys
runtime fixture, consent was `None`, `Available: 0`, and Approve, Run and Revoke
were disabled; no receipts or EDA process appeared. This supersedes the earlier
pre-fix Revoke-enabled observation in EXT10.

First-run in-app setup route (2026-11-17): a fresh relocated Debug startup
with an isolated empty profile opened `Tools / inventory` directly. The guidance
wrapped in-panel and appeared in UIA as `External-tool first-run setup guidance`
with an accessible `Return from external-tool setup inventory to workspace`
button. Activating Return returned to Architecture workspace. The guidance
states that reports do not grant launch permission and scripts do not run
automatically. No EDA process or receipt was observed. This closes the startup
handoff/dismissal check; full keyboard/Narrator acceptance, ACL denial and
file-picker paths remain open.

Native Tool Center keyboard-entry recheck (2026-11-17): the current relocated
Release window accepted `gtkwave` immediately after opening Tools, without a
mouse click in search; the catalog showed one GTKWave card. Tab visibly focused
Clear and Enter restored all 75 results / page 1 of 7. Tool Center remained
profile-loaded, `Available: 0`, `NOT RUN`, and `NO RECEIPTS`; no host inspection,
approval or EDA process occurred. This closes the initial keyboard-search route
for this native pass, while UIA's focused-element summary still named Explorer.
Full UIA focus reporting, all-card/page traversal and Narrator remain NotRun.

Packaging refresh (2026-11-17): current EXT15 Release `selftest` passed its
offline archive-integrity, denied-EXE bundling and safe install/uninstall cases;
GUI smoke is explicitly `NOT RUN`, no archive was published, and no EDA process
started. At this point `.github` and workflow YAML were absent, so CI was
`NotRun`. The relocated `eng/build-winui.ps1` static Release/apphost gate also
remained `NotRun`; a local security selftest does not qualify package identity,
signing, clean-image, SBOM/license closure or release CI.

Offline CI configuration follow-up (2026-11-17): the current branch contains a
Windows 2022 workflow with the exact .NET 11.0.100 SDK, existing static
WinUI/apphost gate, and offline ToolProviders, EXT11, EXT15 and UX11 suites.
Local matching test commands passed, including ToolProviders 259 assertions
(host-privilege symlink cases skipped), EXT11 24 groups, EXT15 negative/security
selftest, and UX11 projection smoke. Workflow execution, actionlint/YAML engine
validation, GUI/accessibility, signing, clean-image install and production
isolation remain `NotRun`; this source configuration does not qualify CI.

Relocated project verification refresh (2026-11-17): the active `src/CircuitWeave.Studio.WinUI` Release `win-x64` project built successfully into an isolated TEMP artifacts path while the native app remained open (0 errors, 179 warnings). UX02 and UX11 semantic smokes passed; ToolProviders passed 259 assertions, with host-privilege symlink cases reported as skips. The current Producer `typed-slot-facts-studio-publication-v2` passed EXT08 `--generic-workspace`: 13 manifest artifacts were opened and hash/size checked, and a stale HWIR pin was refused. The actual running Tool Center still showed GTKWave `Available: 0`, passive inspection `NOT RUN`, and `NO RECEIPTS`; this check did not inspect or launch the viewer. Native UIA/accessibility and release package/CI gates remain open.

Native GTKWave sample refresh (2026-11-17): in the relocated Release app, passive pinned-runtime recheck matched the 330-file profile set. The bundled demonstration sample was explicitly labeled, bounded preview and VCD indexing succeeded (2 signals, 3 transitions, last tick 5, 1 ns), and exact `scalar_addw.clk` read returned `0` at tick 0 and `1` at tick 5. Selecting the new sample invalidated the prior runtime observation; the status returned to `not rechecked` and the viewer action remained disabled. Viewer and RTL verification remained `NotRun`; no GTKWave/version/proof executable ran. A later native follow-up explicitly prepared the accepted workspace handoff session, passively rechecked all 330 profile files to the same declared set SHA, and observed the one-use open action become enabled; it was not activated. No EDA process was observed. This adds one confirmed no-consent session-preparation path; it does not establish waveform fidelity, publisher/system DLL trust, approved launch, cancellation, cleanup or UIA/Narrator acceptance.

Native GTKWave stale-runtime negative (2026-11-17): using a schema-valid disposable TEMP profile with one deliberately mismatched `lib/iconv.dll` digest and correctly recomputed set identity, the relocated Release UI prepared the current workspace handoff and passively rechecked the pinned runtime. The panel reported `Blocked · STALE: current GTKWave executable/runtime files differ from the trusted profile`; `Allow once and open` remained disabled. The actual operator profile/runtime were untouched and no EDA/proof process ran. This closes one native stale-byte negative for GTKWave; wrong-version output, approval/cancellation and launch behavior remain open.

Fresh native demo-preview refresh (2026-11-17): in the relocated Release handoff at accepted packet-owner revision 4, selected the labeled bundled demonstration `scalar_addw.sample.vcd` and ran **Check candidate**. Studio showed a bounded VCD candidate of 310 bytes, SHA-256 `62123CE77E50264BDC8566787E643C2272463367CE2AFB3846B6097C740C1386`; the UI explicitly says it is not a simulation result and does not configure or authorize GTKWave. Viewer and RTL verification stayed `NotRun`, runtime was not rechecked, and **Allow once and open** remained disabled. This freshens passive sample-preview evidence only; no waveform-fidelity/provenance claim or EDA execution is made.

Native keyboard runtime-recheck completion (2026-11-17): from the relocated Release UI, visible Tab focus moved waveform picker → demonstration sample → Check candidate → **Recheck pinned GTKWave runtime**. Enter started only the passive byte scan. UIA then reported a match for all 330 profile-declared runtime files, set SHA-256 `71E05756EF7B3D42FDC04185F9E0CDE6C04A38981E85F4349CF6288449AAAA61`, and disclosed publisher/Windows-system-DLL authentication limits. One-use open became enabled and was not selected; no version action or GTKWave launch occurred. This closes the keyboard-to-positive-passive-recheck route on this build only. Wrong-version output, cancellation/stale UIA/Narrator states, launch behavior and publisher trust remain open.

Native P00-to-waveform binding negative (2026-11-17): the relocated WinUI Release app verified the existing P00 checksum manifest (879 bytes; SHA-256 `4334DCD006651B27622771FCB155516F418DDDEE0EDC03A79E54340571839B90`) and matched its 11 listed local files. The selected bundled demonstration VCD was not listed in that pack, so GTKWave one-use open remained disabled. The sample remained labeled as demonstrative; RTL verification remained `NotRun`. No project/manifest was modified and no new tool action ran. The unsigned local checksum list establishes only byte consistency and does not authenticate producer provenance. This closes one current UI trace-to-pack mismatch guard; workspace-switch invalidation and UIA/Narrator remain open.

Native GTKWave workspace-switch invalidation (2026-11-17): with a demo waveform candidate, matching local P00 checksums and a current passive runtime observation on packet-owner partial-grant revision 2, Studio accepted `retire-trace-interop\studio.project.json` as P13 Synthetic revision 3 (4 artifacts; 2,974 declared bytes). Tool Center reported `Available: 0`, passive inspection `NOT RUN` and `NO RECEIPTS`. GTKWave Existing workflow showed `Handoff session NOT READY`, no waveform selected, runtime not rechecked and one-use open disabled; prior sample, P00 and runtime observations did not carry across workspace. The original packet-owner v4 manifest was restored as revision 4. No project files changed and no EDA/proof process was observed. This confirms one native workspace-switch invalidation/restore path; keyboard/accessibility and approved launch remain open.

Current profile byte audit refresh (2026-11-17): read-only SHA-256 rehash of the actual LocalAppData startup profile matched all 10 pinned executables and every declared runtime-map entry/aggregate identity: GTKWave 330, Yosys 9, CIRCT 11, firtool 11, vvp 7, Verilator 245 and Icarus 43. PE version resources remain absent on eight executables and `0` for CIRCT/firtool; profile labels are not CLI version observations. `ToolProviders.Smoke --validate-startup` separately confirmed the absent-profile no-create control and loaded the current startup inventory (19 installation declarations, 64 download records) without recovery or tool launch. EXT15 selftest passed its current negative/security cases; no package, CI run or GUI qualification was produced.

Approved GTKWave cancellation propagation refresh (2026-11-17): UX11 now tests caller operation-token cancellation after its fake runner receives the bound GTKWave open-token action; session-disposal cancellation remains separately covered. Release build and UX11 selftest passed (179 build warnings, 0 errors). This is inert host-wrapper evidence only; native Cancel behavior, screen-reader status, real process-tree termination/cleanup and approved viewer launch remain `NotRun`.

Native Tool Center entry-focus refresh (2026-11-17): in the current relocated Release build, `ToolCenterPanel` now focuses the search synchronously if it is already loaded and otherwise uses a one-shot `Loaded` handler; the broad panel handlers that cancelled entry focus were removed. After opening Tools, the search showed its focus underline and accepted `gtk-focus-check` via keyboard without a field click. The CUA focus summary still named Explorer, disagreeing with the screenshot and input behavior; this run confirms initial keyboard search, not full UIA/Narrator acceptance. Release build passed (179 warnings, 0 errors), UX11 passed, `git diff --check` passed. No inspection, approval or EDA/proof process ran.

Typed-slot v2 receipt compatibility (2026-11-17): Studio now admits only the
surveyed 13-artifact manifest profile and shows the manifest-bound producer
simulation receipt in the existing receipt panel. Positive actual-loader smoke
reported 12,002 vectors and zero producer-reported errors; altered receipt
bytes and a stale RTL observation were rejected. UX11 projection tests verify
path/command omission and stale/missing suppression. Studio did not run Icarus;
claims remain `UNQUALIFIED / StructuralOnly / Formal NotRun`, with no
C#↔HWIR↔RTL, scheduler, temporal or Golden equivalence. No new UI surface or
external tool execution was introduced.

EXT11 larger-corpus refresh (2026-11-17): rehashed all eight artifacts in the
local SMT nomination-repeat publication (57,508,999 declared bytes) and ran
five fresh benchmark processes pinned to manifest SHA-256
`d407c8d6d8b980b4f751887e751817b996fb65262e58cef1bfe1f82cd3b78e94`. Admission
p50/p95 was 2.43/3.75 s; snapshot rehash was 247/304 ms. This is one local
producer corpus with uncontrolled OS cache, sampled process-only RSS and no
independent provenance; no VCD, Graphviz, EDA or proof ran. See EXT11 for the
full ranges and limits.

EXT15 payload identity follow-up (2026-11-17): package admission now checks
bounded PE headers by content for every `app/` asset, in addition to the
existing `.exe` deny rule. The required apphost must be an x64 executable PE,
not a DLL. EXT15 selftest passed with actual Windows `notepad.exe` and
`kernel32.dll` fixtures: `.exe` and extensionless executable images were
rejected, while ordinary and extensionless DLLs remained accepted. A forged
ZIP with matching manifest pins and archive sidecar was rejected by Verify for
both `.exe` and extensionless executable payloads. This closes the previously
open extensionless-PE bundle gap; it does not detect arbitrary script formats
or qualify package authenticity/signing. Hosted workflow, release qualification,
clean-image/ARM64 and native accessibility remain open.
