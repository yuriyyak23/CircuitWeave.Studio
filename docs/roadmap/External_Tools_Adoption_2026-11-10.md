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
