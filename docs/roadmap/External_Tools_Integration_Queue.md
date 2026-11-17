# External tools: очередь интеграции

Срез 17 ноября 2026. [Общие границы и состояние](External_Tools_Adoption_2026-11-10.md); [UX и native acceptance](External_Tools_Refactor_Plan.md). Проверяйте актуальные профиль и файлы перед выполнением. Отдельная [задача изоляции](external-tools-isolation-evidence/README.md) не является разрешением source execution.

1. **Native acceptance:** пройти чистый профиль, отсутствующие/stale pins и runtime DLL, ACL denial, отказ разрешения, timeout, отмену, повтор и смену workspace. Проверить клавиатуру, UIA/Narrator, DPI и отсутствие запуска при открытии проекта. По инструментам и оставшимся сценариям см. план рефакторинга.
2. **Graphviz:** synthetic host-wrapper smoke с fake runner покрывает фиксированные argv, approval bridge, SVG и отрицательные состояния. Реальный render остаётся NotRun до установки и закрепления executable и runtime; см. [EXT10](../implementation/EXT10_ToolPanels.md).
3. **GTKWave:** relocated Release нативно подтвердил handoff preparation, bounded demo preview/index и positive passive recheck: 330 profile-declared files matched; set SHA and trust caveat are in [EXT03](../implementation/EXT03_Viewers.md). Schema-valid TEMP-копия с изменённым DLL digest заблокировала stale runtime. P00 manifest совпал для 11 файлов, но не содержал demo VCD; one-use open был disabled до recheck, затем стал enabled и не активировался. При смене accepted workspace Studio сбросила sample, P00/runtime observations и handoff session, затем исходный manifest был восстановлен. Нативно подтверждены stale runtime и отмена **пассивной проверки runtime**; отмена approved handoff, запуск viewer, Narrator и полная UIA остаются открытыми. Не считать passive-check Cancel доказательством отмены уже разрешённого процесса.

2026-11-17 native automation follow-up: reacquired the Studio window, prepared a revision-4 GTKWave session, and saw the expected “no executable or version action has run” status with one-use open still disabled. An AX-index action intended for passive recheck instead opened a Windows app-picker for `circt-opt`; Escape closed it without selecting an app, and a post-action process query found no EDA/CIRCT process. This is recorded as a misdirected UI automation attempt, not a GTKWave check; use fresh native focus/keyboard acceptance before claiming recheck action accessibility. Read-only ToolProviders profile validation independently passed current local pins.

2026-11-17 native keyboard recheck completion: after a fresh Studio window binding, Tab visibly focused waveform picker, demo sample, Check candidate, then the runtime recheck. Enter on the focused recheck produced a positive 330-file match to the profile and set digest `71E05756EF7B3D42FDC04185F9E0CDE6C04A38981E85F4349CF6288449AAAA61`. UIA exposed the result and explicit publisher/system-DLL caveat; one-use open became enabled but was left untouched. Viewer/RTL remained `NotRun`; no GTKWave/version command ran. This resolves the native keyboard-to-passive-recheck route for this positive state, while Narrator, full UIA, stale/cancel states and approved launch remain open.

2026-11-17 relocated Release layout check: native view showed GTKWave passive check/recheck controls on row one and Index/Allow once/Cancel on row two, fully visible at the current window width. No candidate or runtime action was performed in this fresh session. Narrow-window/DPI behavior and full UIA/Narrator remain NotRun.

2026-11-17 current-state validation refresh: `ToolProviders.Smoke --validate-startup` passed the absent-profile/no-create control and loaded the actual LocalAppData profile (19 installation declarations, 64 download records) without recovery, scaffold creation or EDA launch. EXT15 `selftest` passed its current negative/security assertions, including tampered/oversized metadata, archive traversal, EDA executable bundling denial, and preservation of unknown user data; GUI smoke remains NotRun. This does not establish current archive availability, a signed release, CI execution or clean-image qualification.

2026-11-17 approved GTKWave handoff token-cancel smoke: UX11 fake-runner coverage now cancels the caller token after the opaque open-token action begins and observes `Cancelled` before runner completion; the existing session-dispose cancellation case remains. Release build and `--ux11-self-test` passed with 179 warnings and no errors. Native Cancel action, Narrator/UIA, process-tree termination and staging cleanup remain NotRun; no real GTKWave process was started.
4. **Producer compatibility:** сохранять bounded contracts и missing/stale fallback. Исторический composed page-fault v18 остаётся inconsistent и unbound (`candidateRtlSha256` `5eb304cf…b002e8` против опубликованного RTL `8e7cf40b…b8349c`). Фактическая публикация v7 прошла Studio production-loader probe с manifest-bound RTL и vectors. Typed-slot v2 теперь проходит точный 13-artifact profile и bounded receipt projection через существующий panel; actual positive load, altered receipt bytes и stale output observation проверены. Все claims остаются `UNQUALIFIED / StructuralOnly / Formal NotRun`; Studio не запускала simulation, equivalence или proof. Полный publisher/verifier execution не выполнялся. См. [EXT08](../implementation/EXT08_ProducerBundleProbe.md).
5. **Большие публикации:** общий workspace loader по-прежнему хеширует и staging-копирует все manifest artifacts, включая не показываемые в receipt summaries. Aggregate manifest-artifact budget проверен на остаток, рост источника, hash и отмену. Пять свежих EXT11 запусков на dispatch publication дали same-corpus p50/p95 для 94.7 MB; новый повторный цикл на pinned nomination-repeat (54.8 MiB, manifest SHA зафиксирован) дал p50/p95 admission 2.43/3.75 с и snapshot rehash 247/304 мс. OS cache не контролировался, RSS sampled процессно каждые 20 мс, producer origin independently unqualified; это локальные measurement observations, не release budget. Следующий шаг — независимо обоснованный representative corpus, контролируемые cache conditions и оценка staging/hash затрат. См. [EXT11](../implementation/EXT11_Performance.md).
6. **Packaging и offline web:** EXT15 selftest повторно прошёл 2026-11-17; [Windows no-EDA validation workflow](../../.github/workflows/external-tools-gates.yml) содержится в текущем `origin/master`, actions закреплены по SHA, SDK точно pinned, проверки включают Studio build/static apphost, ToolProviders fake-runner, EXT11, EXT15 и UX11 semantic smoke. Сам job может обращаться к сети за SDK и NuGet; EDA не запускает. Локально соответствующие smoke прошли, но фактический hosted workflow не подтверждён; `actionlint` не установлен, YAML engine validation — `NotRun`. Локальный `eng/build-winui.ps1` preflight по-прежнему блокируется host execution policy; обход не применялся. Остаются deployment identity, runtime closure/SBOM, clean-image/ARM64, лицензии, native accessibility и release qualification. Соблюдать [EXT09](../implementation/EXT09_WebViewer.md) и [EXT15](../implementation/EXT15_Release.md).

Текущие readers и их точные профили, проверки и ограничения описаны в [EXT08](../implementation/EXT08_ProducerBundleProbe.md). Полученные producer claims остаются `UNQUALIFIED / StructuralOnly / Formal NotRun`; generic loader может обрабатывать соседние source artifacts, даже если конкретная summary их не отображает.

## Локальная сверка 2026-11-16

Историческое наблюдение 16 ноября: тогда профиль и файлы основной копии установки дали совпадения для 10 EXE и объявленных runtime SHA (GTKWave 330, Yosys 9, CIRCT 11, firtool 11, vvp 7, Verilator 245, Icarus 43). Installation report отдельно декларировал 11 EXE; GTKWave в нём отсутствовал, Graphviz отсутствовал в профиле и отчёте. Это не проверка CLI-версий, PE для всех файлов, полного loader closure или разрешения запуска. `final` — отдельная копия.

## Повторная пассивная сверка 2026-11-17

Текущая пассивная сверка фактического startup profile из LocalAppData подтвердила: 10 executable pins, 19 installation declarations и 64 download metadata records. Все 10 pinned executables существуют и совпадают с profile SHA. Для 7 pins с одноимённой installation-report записью также совпали report SHA и declared version; `verible-format`, `vvp` и `gtkwave` не имеют одноимённой report declaration. Каждый файл и aggregate identity hash runtime maps совпали: GTKWave 330, Yosys 9, CIRCT 11, firtool 11, vvp 7, Verilator 245 и Icarus 43 файла; это объявленные ограниченные наборы. Все 10 profile limit overrides совпали с host defaults и остались в hard ceilings. PE version resources отсутствуют у восьми executable и равны `0` у CIRCT/firtool; CLI versions не подтверждены. `--validate-startup` теперь вызывает read-only `LoadForInspectionAsync`: отрицательный профиль без файла и родительского каталога не создаёт scaffold, а фактический профиль/отчёты загружаются без AppContainer recovery. EDA процесс не запускался. На этой дате основной installation report имел 11/11 существующих executable и совпадающих SHA; отдельная `final` копия также имела 10/10 profile executables и 656/656 runtime-файлов.

Download report/path audit (2026-11-17): the ExTool-root `download-report.json` contains 64 metadata records; all 12 records marked `downloaded` point to missing files under the former Studio `CircuitWeave_External_Tools_Downloader\downloaded` path. The Downloader tree is absent from Studio, Producer and ExTool, and no tracked/history source was found. Of four plausibly related cache archives checked by bytes and SHA, only slang-server (3,258,314 bytes) and Verible (6,903,862 bytes) match their report digests; the cached OSS CAD archive is 2026-11-10 and mismatches the 2026-11-14 record, and the cached CIRCT archive also mismatches its report record. A separate ExTool `downloads\download-report.json` has one gdsfactory wheel record whose file exists. Treat the 64-row report as historical metadata, not current archive availability or installation evidence. Do not reconstruct the missing Downloader checkout from this report/cache; recovery needs an authoritative source copy and checksum.

Однопроектное WinUI решение и `eng/run-winui`/`eng/build-winui.ps1` указывают на `src/CircuitWeave.Studio.WinUI`. Пользователь перенёс туда WinUIv2 без изменения кода; ссылки проекта синхронизированы. После переноса прямой Release `dotnet run -- --ux11-self-test` собрал актуальный проект и прошёл UX11; приложение также открылось для ограниченной нативной проверки ниже. `eng/build-winui.ps1` static PE/package gate остаётся `NotRun`, поскольку PowerShell отказал unsigned SDK preflight script при текущей execution policy. Native accessibility acceptance этим не закрыта.


### Отдельная копия `final`

16 ноября повторно разобран `final/installation-report.json` и пересчитаны SHA фактических байтов: все 11 записей с executable имеют существующий файл и совпадающий `executableSha256`. Каталог `final` содержит `packages`, `python`, `sources`, `cache` и report; отдельного `external-tools.local.json` в нём нет. Это подтверждает совпадение перечисленных байтов с декларацией, но не версию CLI, runtime closure, подпись/происхождение или разрешение запуска. В UI такое состояние остаётся `ObservedUnpinned` до отдельного локального pin и runtime inspection. Не переносить основной профиль на `final` автоматически.


EXT11 local follow-up (2026-11-16): one Windows run on a pinned 94.7 MB / 11-artifact producer publication completed admission, revalidation, cache miss/hit, CSR-vs-linear check and injected cancellation. See [EXT11](../implementation/EXT11_Performance.md) for manifest SHA and measured values. This is a single unqualified observation only; repeated p50/p95, representative provenance, VCD and Graphviz remain open.

EXT11 second corpus observation: the `dispatch-widedivrem-publication-v1` manifest (SHA-256 `b4ceb25b…598f75c`, 92.0 MB declared artifacts) completed one pinned `--bench` run on the same host; admission 3.81 s, snapshot revalidation 368 ms, 8,090 graph nodes / CSR build 84 ms, injected cancellation 22 ms. See [EXT11](../implementation/EXT11_Performance.md). Two distinct corpora do not constitute repeated-run statistics or release qualification; both remain unqualified and `Evidence NotRun`.

EXT08 page-fault fixture found and verified (2026-11-16): the v18 publication exists at `../CircuitWeave-main/artifacts/processor-20261114/pagefault-metadata-winner-studio-v18/studio.project.json`. The targeted probe passed on the actual manifest, including stale/root/project/snapshot/path/claim/output negatives and missing-receipt fallback. It confirms the producer RTL claim remains inconsistent with the published RTL pin and explicitly unbound. This does not establish equivalence or proof; see [EXT08](../implementation/EXT08_ProducerBundleProbe.md).

GTKWave native cancel follow-up (2026-11-16): in the relocated UI, the labeled demonstration VCD preview/index remained available with `viewer NotRun · RTL verification NotRun`. During an active no-launch profile-pinned runtime scan (330 declared files), the GTKWave panel Cancel action was enabled and invoked. The UI then reported `Cancelled`, stated runtime bytes were not freshly verified, and retained the preview. The one-use open action remained disabled. This confirms cancellation for that passive operation only; approved handoff/process cancellation, stale-runtime handling and UIA/accessibility acceptance remain `NotRun`.

GTKWave changed-waveform follow-up (2026-11-16): a temporary copy of the demo
VCD passed bounded preview; appending bytes externally caused the panel to clear
the candidate and report the selected source/directory as changed, with the
viewer action disabled. This confirms one best-effort monitor path, not every
race or post-check immutability. No project/publication bytes changed.

External-tool profile/startup refresh (2026-11-16): the current startup snapshot
validated with 19 installation declarations and 64 downloader metadata records;
the command explicitly reported no EDA executable launch. The full offline
ToolProviders smoke passed 250 main assertions plus fixture suites; two
symlink-specific negatives were skipped because of host privilege. WinUI now
accepts an explicit operator `--external-tools-profile` path. Loader/parser
smokes verify canonical local path validation and reject noncanonical, missing-
parent and directory paths before scaffold writes; direct profile-override
symlink acceptance remains untested. A native
first-run prompt was observed using a unique temporary override, showing that
path and the no-approval disclosure; inventory-panel inspection, actual ACL
denial, missing/stale-pin native states and broader UIA remain `NotRun`. The
override isolates the external-tools profile file only; user preferences and
AppContainer recovery still use the current user state.

WinUI relocation acceptance (2026-11-16): both solution files enumerate `src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj`; direct Release `dotnet run -- --ux11-self-test` built and passed UX11, Tool Center and cancellation smokes. `eng/build-winui.ps1` static PE/package gate is `NotRun` because PowerShell refused its unsigned SDK preflight script under the current execution policy. No execution-policy bypass, native GUI launch or accessibility acceptance was performed.

UI follow-up (2026-11-16): P00 checksum verification now locks the manifest field while busy and rejects completion tied to an older selection revision; GTKWave smoke covers the revision guard. Tool Center Advanced Details exposes downloader version separately from profile pin/report version, with a smoke assertion that download metadata remains non-actionable. UX11 passed after both changes; native UI acceptance remains open.

GTKWave host lifetime follow-up (2026-11-16): `ToolCenterHostSession.Dispose()` now cancels an in-flight approved GTKWave handoff through a host-owned linked token. UX11's deterministic fake-runner test disposes the accepted session during the pending open action and observes `Cancelled`; no real viewer starts. Native process-tree, staging cleanup and already-handed-off viewer behavior remain open.

Native UI follow-up (2026-11-16): the moved WinUI apphost is now targetable. It restored the saved `hybridcpu-issue-packet-create-materialization-composition-v2` workspace (Snapshot revision 1, `StructuralOnly / NOT VERIFIED`) with no VCD waveform. Opening Tool Center showed `Local operator profile: LOADED`, `Available: 0`, and `NOT RUN` before any inspection. Searching GTKWave showed one `Configured pin · not inspected` result; the explicit **Inspect file (passive)** action then reported `Pinned executable bytes inspected · unqualified` and `version NOT RUN, runtime/approval NOT VERIFIED`. The Tool Center receipt area said no process was launched by this session. This verifies only the exact pinned executable bytes observation and visible UI states; it does not verify runtime DLLs, version, viewer launch, project-open behavior across profiles, or full native accessibility. GTKWave no-consent/cancel/stale-runtime and broader keyboard/UIA acceptance remain open. The earlier attempt that could not target the window is superseded by this follow-up.

After the native passive observation, a host process snapshot found none of the GTKWave/Yosys/Slang/Graphviz/Icarus/vvp/Verilator/CIRCT process names. The moved-path Release `--ux11-self-test` was rerun and passed (`UX11 projection smoke: PASS`; Tool Center Graphviz and GTKWave cancellation synthetic cases also passed). This remains local smoke, not package/PE gate or release qualification.

Tool Center card readability fix (2026-11-16): native review found long GTKWave Preconditions/Constraints strings were clipped at the card edge. Capability, Preconditions and Limits text now wraps. UX11 passed from a separate temporary output directory because the original apphost was open and locked; that temporary build was opened and visually checked at 1466×913, where the complete GTKWave Preconditions and Limits were readable. Narrow-window/DPI and Narrator acceptance remain `NotRun`.

GTKWave internal-reader native pass (2026-11-16): entering the viewer workflow did not prepare the host session or launch GTKWave; the one-use open action remained disabled. The bundled sample was explicitly disclosed as a demonstration, not a simulation result. Preview stayed `viewer NotRun · RTL verification NotRun`; bounded indexing/reading showed 2 signals, 3 transitions, and `scalar_addw.clk` values at ticks 0 and 5. A passive recheck matched the 330 profile-declared runtime files to the declared set digest; publisher/system DLLs remain unauthenticated. No EDA process was present after the interaction. This closes only one native no-consent/read-only path, not actual one-use consent, cancel, stale-runtime or process cleanup acceptance; details are in [EXT03](../implementation/EXT03_Viewers.md).

Local refresh (2026-11-17): from the relocated `src/CircuitWeave.Studio.WinUI` project, Release `--ux11-self-test` passed UX11, Tool Center, GTKWave cancellation, and WaveCrux cancellation smokes. Build emitted nullable-reference and CsWinRT analyzer warnings; this does not establish package/PE or native accessibility acceptance. Workspace capture budget smoke passed 10 assertions, Studio cross-platform smoke passed, and EXT11 `--test` passed 24 synthetic/file-I/O groups. The current ToolProviders smoke passes 251 assertions; host privilege prevents two symlink-specific negatives. `--validate-startup` loaded 19 installation declarations and 64 downloader metadata records without launching EDA. The capture budget now rejects before writing beyond the aggregate remaining allowance; no representative large-corpus performance result follows from these controls. Native ACL/UIA acceptance, package/PE gate, and separate isolation evidence remain open.

Startup CLI follow-up (2026-11-17): native clean-profile override showed the selected temp profile path and no-approval disclosure. After UX review, invalid relative profile input now opens a separate usage dialog stating no profile was loaded and no tools were inspected/launched; this path skips default profile loading. Studio smoke passes the CLI parse cases, ToolProviders passes 250, and the relocated WinUI Release `--ux11-self-test` passes. The inventory panel, native ACL denial, and direct profile symlink negative remain `NotRun` on this host.

Native stale-pin follow-up (2026-11-17): a disposable profile copy kept every path/version/map structurally valid but changed the GTKWave executable SHA and its corresponding runtime-map entry, then recomputed the profile map identity. Studio loaded that profile without changing the real installation or LocalAppData profile. In Tool Center, **Inspect file (passive)** showed `BLOCKED passive inspection: Executable SHA-256 differs from the local profile pin` and marked the previous observation not current. No approval or Run was invoked and no EDA process appeared. Native stale-version output and stale-runtime-DLL interactions remain NotRun; approval-bound version-only execution was not attempted.

Native GTKWave runtime-stale follow-up (2026-11-17): in a fresh disposable profile copy, one GTKWave runtime-map DLL digest (`lib/iconv.dll`) was replaced by a syntactically valid wrong SHA and the aggregate map identity recomputed. The waveform workflow's explicit **Recheck pinned GTKWave runtime** action completed without launching a process and reported `Blocked · STALE: current GTKWave executable/runtime files differ from the trusted profile`; handoff remained `NOT READY`. The real install tree and LocalAppData profile were untouched. This validates the runtime-map stale indication only; no viewer fidelity, version or approval action was exercised.

Native declared-version mismatch follow-up (2026-11-17): an isolated copy changed only the profile's `circt` version string from the report-declared `firtool-1.163.0` to valid-but-wrong `firtool-9.999.0`. Startup showed the setup dialog for missing/incomplete settings and offered to open inventory; the dialog stated that reports grant no launch permission. The native automation API could not target that ownerless modal, so the inventory reason was not inspected. No tool or EDA process launched, and the real profile/files remained unchanged. This checks prelaunch profile/report version disagreement, not a wrong CLI `--version` response (that requires a separate explicitly approved version action).

Fresh relocated Debug consent precondition check (2026-11-17): Yosys Tool Center details showed the current configured pin, expected version and executable SHA. The fixed version action's one-use approval remained disabled until host inspection. No inspection, version action, approval or receipt occurred; Tool Center showed `NO RECEIPTS` and the closed Studio process snapshot was empty. Native consent issue/revoke and CLI version remain `NotRun`.

Source audit of the precondition (2026-11-17): `InspectHostAsync` delegates to `ToolCenterHostSession.InspectAsync` and `ApprovedCapabilityPanelSession.InspectCapabilityAsync`; the latter documents and performs only pinned executable/runtime byte checks and does not execute `--version` or any tool. Native passive inspection is therefore the next no-launch acceptance step; it was not completed in this pass.

Fresh native passive Yosys host inspection (2026-11-17): the relocated Debug Tool Center reported `Available: 1`, pinned executable and runtime map match, approval still required, CLI output `NOT OBSERVED`, Run disabled and `NO RECEIPTS`. A post-inspection process snapshot found no EDA processes. Native approval/revoke acceptance still awaits explicit user authorization; CLI version and source execution remain unverified/blocked respectively.

Stale-profile setup guidance update (2026-11-17): an isolated wrong-version fixture was reopened after changing setup guidance. The native first-run dialog now distinguishes an existing pinned profile from a no-pin first run and advises reviewing affected pins without reinstalling or overwriting the profile from report metadata. The dialog still states that reports grant no launch permission and that no tool was launched. Offline ToolProviders smoke passed 251 assertions; CLI wrong-version output remains untested without explicit one-use approval.

Native keyboard follow-up (2026-11-17): from the restored workspace, Tab focus visibly reached the top-level Tools button, and Enter opened Tool Center. The screen showed the local operator profile as loaded, `Available: 0`, and `NOT RUN`; no inspection or external process was started. Subsequent Tab moved focus to the top-level Help button, so keyboard traversal into the Tool Center's inner controls was not demonstrated. Full keyboard navigation, screen-reader announcements and accessibility acceptance remain `NotRun`.

Tool Center keyboard-entry improvement (2026-11-17): `ToolCenterPanel` now requests focus for its named search field when the center mounts, so keyboard users can start filtering immediately after opening it. Relocated Release `--ux11-self-test` passed after this change. A follow-up native verification is `NotRun`: multiple Studio windows were open and the automation tree/screenshot did not correspond to the same visible window, so no claim is made about actual focus transfer or full keyboard traversal.

GTKWave authority hardening (2026-11-17): removed the public handoff overload that built a host session from a newly captured runtime snapshot, because observed bytes alone are not an operator pin. The large-VCD harness now requires an explicit local profile and uses its GTKWave executable/runtime pins. Harness Release build passed; ToolProviders smoke passed 251 assertions. The >1 GiB external viewer scenario was not rerun and remains a deliberate approved action, not part of passive validation.

Accessibility status update (2026-11-17): asynchronous Tool Center host/file and Graphviz results, and GTKWave preview/handoff/runtime statuses, now set the platform's polite live-region mode and retain path-redacted bounded names. UX11 passed. Native Narrator verification is still required for announcement timing, cancellation/stale outcomes, verbosity and duplicates; no launch action was exercised.

2026-11-17 command-palette improvement: the UX02 local palette exposes
`Open Tools · Tool Center · no automatic launch`, routed through the same
workspace revision guard as the Tools navigation button. UX02 covers search
discovery, one-shot route dispatch and unknown-command refusal; Release UX02 and
UX11 passed. The search placeholder and AutomationName mention tools in English
and Russian. A fresh `bin\\Release` app's UIA tree showed the palette and its
Tool Center command, confirming the new assembly is visible in the native
surface. A subsequent native activation opened Tool Center; search accepted
text after a direct click, but initial focus remained on Explorer. Route
dispatch is confirmed, focus transfer fails, and full keyboard and Narrator
acceptance remain open. The first UX02 run
also exposed outdated 11-view and pin-state expectations; the smoke now matches
the current 13-view model.

2026-11-17 verification refresh from the relocated tree: ToolProviders smoke
passed 251 assertions (two symlink-specific negatives skipped because host
privilege was unavailable); Studio cross-platform smoke, UX02 and UX11 passed.
WinUI Release build to a temporary artifacts root completed with 0 errors and
179 nullable/CsWinRT warnings. `git diff --check` passed. Native UIA on the
fresh `bin\\Release` process exposed the palette command, but automation could
not target the search field after refreshing the tree; Tool Center dispatch,
focus transfer and accessibility acceptance remain `NotRun`. No EDA binary
was launched.

2026-11-17 passive PE version-resource check: all 10 current profile executable
paths exist and their SHA-256 values match the profile. Windows `VersionInfo`
has no usable version resource on the pinned Slang, Verible, oss-cad-suite and
GTKWave files; CIRCT and firtool report numeric zero. This cannot establish
their actual release versions. No executable was started; CLI version output
remains an explicitly approved fixed action.

Producer roadmap path reconciliation (2026-11-17): the supplied
`CircuitWeave-main/docs/roadmap/09_External_Tool_Adoption_2026-11-10.md` path
does not exist in the current producer checkout. Its current file is
`CircuitWeave-main/docs/roadmap/circuitweave/09_External_Tool_Adoption_2026-11-10.md`;
the requested `docs/architecture/STUDIO_COMPILER_TODO_IMPLEMENTATION.md` is
present. The current roadmap still treats adoption as a proposal and does not
qualify installed tools or RTL.

Native Tool Center route/focus follow-up (2026-11-17): a fresh Release process exposed the Tools navigation and opened Tool Center. The panel showed a loaded local profile and `Available: 0`; no inspection or launch occurred. Typing immediately after route entry did not populate the query; a coordinate click on the search field followed by typing did populate it and filter results. UIA continued to report Explorer as the focused element, so automatic focus transfer and UIA focus reporting are unresolved. Search itself works after explicit focus. Full keyboard traversal and Narrator acceptance remain open.

Relocated-project verification refresh (2026-11-17): Release build succeeded with 0 warnings and 0 errors; UX02 and UX11 semantic self-tests passed. EXT08 production-loader probes passed for actual v7 and v18 publications, preserving `UNQUALIFIED / StructuralOnly / Formal NotRun`. `git diff --check` reported no whitespace errors; Git printed mixed-line-ending conversion notices. No external EDA or proof process ran; Slang/Yosys source execution remains Blocked by the independent isolation evidence gate.

Native focus correction (2026-11-17): Tool Center search now requests focus from the TextBox `Loaded` event, after `XamlRoot` exists. A fresh Release process returned `TryFocusAsync` success and accepted typed search text without a direct click. The earlier fixed-delay/mount-time implementation is superseded. UIA still labels Explorer as focused; complete keyboard traversal, Narrator behavior and accessibility acceptance remain open. Build after cleanup: 179 warnings, 0 errors; UX02 and UX11 passed. No host inspection or EDA launch occurred.

Focus race follow-up (2026-11-17): replaced the asynchronous `TryFocusAsync`
request with a synchronous `TextBox.Focus(Keyboard)` inside `Loaded` after
`XamlRoot` exists. This removes the pending-request window in which a later
user keystroke could be stolen; the event boundary also contains teardown
exceptions. Release build succeeded (0 warnings, 0 errors); UX02 and UX11
semantic smokes passed, including GTKWave and WaveCrux cancellation checks.
The rebuilt native route was not conclusively verified because UI automation
continued reporting Explorer focus and did not produce consistent field input.
Automatic focus transfer, keyboard traversal and Narrator remain `NotRun`.

Same-corpus performance follow-up (2026-11-17): five fresh EXT11 runner
processes on the already pinned `dispatch-signedrem-publication-v1` manifest
and its manifest-bound VCD all returned `PASS_FOR_MEASURED_STAGES_ONLY`. See
[EXT11](../implementation/EXT11_Performance.md) for the current input hashes,
host, per-stage p50/p95/range and limits. This closes the specific gap of
having only single-run measurements for different corpora; it does not qualify
performance, provenance, VCD semantics or external backend parity. Graphviz,
Wellen and EDA tools were not run.

EXT11 runner regression pass (2026-11-17): Windows `--test` returned PASS for
all 24 groups after the five same-corpus benchmark runs. It covers synthetic
CSR controls and real temporary-file admission/tamper/cancellation/VCD limits;
it is not an EDA or equivalence result. See EXT11 for the per-run measurement
summary and limits.

Runtime inventory detail refresh (2026-11-17): passive rehash additionally
confirmed all 43 Icarus runtime-map files exist and match the current profile;
GTKWave 330 and Yosys 9 maps also remain matched. Maps are only the explicitly
declared runtime sets, not complete package loader-closure validation.

Native keyboard-entry verification refresh (2026-11-17): on a single fresh
Release Studio window, opening Tool Center from the Tools navigation showed a
visible caret in `Search tool or operation`. Without clicking the field, typing
`gtkwave` placed that text in the Tool Center field and reduced the catalog to
`1 matches · page 1 of 1` with the GTKWave card. Tab then moved the visible
focus ring through Clear, All capability area and HDL. The panel still showed
`Available: 0`, `NOT RUN` and no receipts; no host inspection or tool launch
occurred. UIA's structured focused-element value continued to report Explorer
throughout, inconsistent with the visible caret, typed value and Tab focus
rings. Initial keyboard entry and the first navigation steps are now confirmed;
UIA focus reporting, traversal through card actions, screen-reader/Narrator,
DPI and broader native acceptance remain open.

Native card-action traversal (2026-11-17): continuing from the visible HDL
capability focus, Tab crossed the remaining capability and trust filters and
reached the GTKWave card's passive Inspect file, Details and Existing workflow
buttons. Focus rings were visible; none of these buttons was activated. This
confirms keyboard access to card actions for a one-result filtered catalog.
UIA continued to report Explorer, so programmatic focus reporting is stale or
inconsistent. Multi-card order, paging, complete traversal and Narrator remain
`NotRun`.

Windows UIA harness follow-up (2026-11-17): the opt-in harness initially
stopped before touching the window because strict PowerShell XML property
access assumed every project `ItemGroup` had `PackageReference`. It now reads
package pins from XML nodes. The parse-only regression also exposed a broken
SHA-256 expression and repeated trailing fragments in the screenshot
comparator and capture-matrix scripts; those duplicate tails were removed and
all four QA scripts now parse on Windows PowerShell 5.1. The first
no-screenshot run exposed that the window was already on a loaded sample
workspace, so `NoProject` was the wrong fixture label. With `Loaded`, the
updated harness observed 100% DPI and passed active-document checks for
Architecture, Source Map and Verification through the native command palette;
the HWIR Graph command lookup still failed intermittently, although a separate
targeted UIA activation reached its active document. Eight keyboard focus names
were captured, but they describe a partial traversal, not a full order. UIA
focus consistency, multi-result paging/order, Narrator and full accessibility
acceptance remain open. No tool inspection or launch occurred. Reports are
local under `%TEMP%\cwstudio-ux18-*` and contain no screenshots.

Native Tool Center paging (2026-11-17): in the loaded sample workspace, UIA
cleared the filter and observed `75 matches · page 1 of 7 · 12 cards maximum`.
Invoking Next changed the UI to page 2 of 7; Previous returned to page 1. The
`gtkwave` filter was restored to one GTKWave card. Throughout, the local profile
remained loaded, `Available: 0`, passive inspection `NOT RUN`, and no receipts;
no tool was inspected or launched. This validates native button paging only,
not keyboard traversal across multiple cards or Narrator/accessibility.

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

WinUI project relocation check (2026-11-17): the project at
`src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj` builds from
the relocated tree with `dotnet build --no-restore`: exit 0, 0 errors and 179
warnings. Warnings include nullable analysis, CsWinRT collection-expression
compatibility and generated XAML type conflicts; they remain open cleanup items.
This is a compile result only. Native launch, UI accessibility acceptance and
external-tool execution were not part of this check.

UX18 QA hardening (2026-11-17): the Windows harness now verifies the target
image basename, reports caller-selected PID rather than claiming it was
user-started, marks non-NoProject scenario labels as operator-declared, and
bounds/redacts UIA focus names. Screenshot comparison validates report and PNG
sizes before hashing and requires both apphost and managed assembly SHA-256;
the capture matrix caps report count and PNG size. Parser and fixture-contract
checks pass. These are QA harness safeguards, not engineering evidence.

Native Tool Center keyboard sampling (2026-11-17): with the filter cleared on
the 75-result catalog, PowerShell UIA focused the search field and sampled 42
Tab transitions. UIA returned 42 distinct focus names across capability and
trust filters and several card actions, reaching GTKWave's passive Inspect
file action. No action was activated; the sample does not cover all rendered
cards, all pages, or Narrator. The query was restored to `gtkwave`; profile
status remained Available: 0 / NOT RUN with no receipts.

Waveform provenance and approved-panel cancellation follow-up (2026-11-17):
GTKWave preview now distinguishes a published workspace artifact, an operator-
selected local file and the explicitly labeled bundled demo sample. UX11
projection smoke verifies all three disclosures and that RTL remains `NotRun`;
native visual/Narrator review of the new labels remains `NotRun`. The shared
approved capability panel now reports explicit cancellation as `Cancelled`
while preserving tool/action identity and suppressing late output/artifact
hashes; stale/revoked workspace results remain `Blocked`. ToolProviders smoke
passed 252 assertions, EXT10 passed 76 mocked-runner assertions, and relocated
WinUI `--ux11-self-test` passed. No EDA binary was launched. These checks do not
close native consent/accessibility, installed-package qualification or the
separate Slang/Yosys isolation gate.

Formal report picker regression follow-up (2026-11-17): UX11 now exercises the
positive file-picker projection: nested files under the validated root map to
relative paths, selection clears a prior capture/report, and the message
states no tool ran. A selected file outside the root is rejected; cancellation
still preserves the prior selection and capture. The WinUI Debug build in a
temporary output directory succeeded with 0 errors (179 nullable, CsWinRT and
generated-XAML warnings), and the freshly built assembly's `--ux11-self-test`
passed. Native picker selection/cancel/access-denied, keyboard and Narrator
acceptance remain open; no EDA executable ran.

Native Tool Center retry (2026-11-17): the relocated temporary Debug build
opened on the saved sample workspace and reached Tool Center. The UI showed
`Local operator profile: LOADED`, `Available: 0`, and `NOT RUN`; no host
inspection, approval, receipt or external process followed navigation. The
accessibility snapshot exposed the search field but still reported
`Filter Explorer` as focused, so search focus/typing were not confirmed in this
retry. Native consent/version-action QA and complete keyboard/UIA/Narrator
acceptance remain open.

Native firtool host inspection (2026-11-17): keyboard search entered
`circt-firtool` and displayed one CIRCT firtool card, although UIA continued to
report Explorer as focused. The selected version workflow showed expected
`firtool-1.163.0` and CLI output `NOT OBSERVED`. Explicit passive runtime
inspection changed the catalog to `Available: 1` and reported the pinned
executable/runtime map matched. Approval was still required and disabled until
the next explicit user action; no approval or version invocation occurred.
The UI remained `NOT RUN` with no receipt, and the host process snapshot found
no external tool process. This confirms native discovery/filter/passive-pin
inspection, not CLI version, publisher or loader closure. Native consent and
version-output QA remain open.

Downloader metadata path correction (2026-11-17): startup now resolves the
optional report beside the installation report selected in the loaded operator
profile, even when Studio runs from an isolated build output. The focused
fixture and full ToolProviders smoke pass (256 assertions); current startup
validation loads 64 metadata rows with 19 declarations. Native inventory on a
fresh Debug output displayed the real profile/report paths and described the
OSS CAD Suite record as `download metadata only`, not an installation or pin.
No EDA process ran. Missing/malformed optional-report controls remain covered;
this change does not qualify package identity or CLI versions.

Native acceptance retry (2026-11-17): the rebuilt temporary WinUI app opened on
the saved sample workspace, but computer-use window tracking lost the process
identity before Tool Center or Formal Report could be reached. No picker,
preview label, inspection or launch action was performed. Native Formal picker
and waveform-origin label acceptance remain `NotRun`.

Fresh native waveform retry (2026-11-17; supersedes the preceding tracking
failure for this sample workflow): the relocated Debug build reached Waveforms
and the GTKWave panel. Selecting the bundled demonstration sample displayed
`not a simulation result`; Check showed `Bundled demonstration sample · viewer
NotRun · RTL verification NotRun`. Local index returned 2 signals, 3
transitions, tick 5, timescale 1 ns. Handoff session status later became ready,
but no runtime recheck, approval, executable/version action or viewer launch
was performed. No EDA process was present. This does not replace native
cancellation, stale-runtime, CLI-version, signal-reader or accessibility QA.

Fresh native GTKWave signal query (2026-11-17; supersedes the preceding
signal-query uncertainty): on the published workspace artifact, candidate
check showed `viewer NotRun · RTL verification NotRun`; indexing returned 2
signals, 3 transitions, tick 5 and 1 ns. Exact `scalar_addw.clk` over ticks
0–5 returned `0: 0` and `5: 1`. Unknown exact signal
`scalar_addw.missing` failed closed with `Blocked · Unknown exact hierarchical
VCD signal ID`; no page was retained. No GTKWave runtime recheck, approval,
version action or process launch occurred; the process snapshot had no EDA
tools. Keyboard/focus/accessibility acceptance and waveform fidelity remain
open.

Current relocated WinUI follow-up (2026-11-17):
`dotnet run --project src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj --no-restore -- --ux11-self-test`
exited 0 and reported `UX11 projection smoke: PASS`, including Tool Center,
profile guidance, cancellation and waveform-origin checks. Compilation emitted
nullable, CsWinRT and generated-XAML warnings; this is not a warning-free build.
A native run with a disposable `--external-tools-profile` whose GTKWave runtime
directory was absent displayed `BLOCKED setup` naming `lib/OpenAL32.dll`,
`Available: 0`, and `NOT RUN`; opening the center did not inspect or run a tool.
Clicking the visible Tool Center search field still left UIA `focused_element`
at `Filter Explorer`, so keyboard typing/accessibility remains unaccepted. The
test app was closed; its single-file temp profile cleanup was rejected by the
environment policy and remains in the reported TEMP path. The real profile and
installed files were untouched.

Native Tool Center search/UIA refresh (2026-11-17): supersedes the focus interpretation in the preceding entry for this interaction. In relocated Debug PID 10140, Windows UIA `FocusedElement` after clicking the search control was the named Tool Center `Edit` with keyboard focus. Typing `gtkwave` yielded one GTKWave match while Explorer stayed empty; Tab visibly focused Clear and Enter cleared the filter, restoring 75 matches. The CUA focus summary still named `Filter Explorer`, but direct system UIA and visible behavior show that summary was stale. Tool Center stayed `Available: 0` / `NOT RUN`; no host inspection, approval or EDA process occurred. This verifies only search and the first keyboard action; full card/page traversal, UIA tree and Narrator remain open.

Typed-slot facts current-publication refresh (2026-11-17): the previous
EXT08 attempt using the AddWord-specialized default harness was not a valid
compatibility test. Added `--generic-workspace` and reran against the current
Producer `typed-slot-facts-studio-publication-v2`: the production loader opened
all 13/13 manifest artifacts with exact declared size/SHA, imported the default
HWIR as StructuralOnly, and rejected a disposable copy with a changed HWIR pin
as `Artifact SHA-256 mismatch: hwir`. This is generic loader interoperability,
not a typed-slot receipt interpretation: there is no specialized typed-slot
projection in Studio, producer claims remain unqualified, and no EDA tool or
proof ran. Producer checkout remains untouched by this probe.

Native Tool Center keyboard traversal refresh (2026-11-17): relocated Debug
PID 19484 accepted keyboard search for `gtkwave`, showing one match on page 1
of 1. Visible Tab focus reached Clear, capability filters and trust-stage
filters, then scrolled to the GTKWave card and reached `Inspect file (passive)`,
`Details` and `Existing workflow` in sequence. No card action was activated;
status remained `Available: 0` / `NOT RUN` and no EDA process appeared. The CUA
focus summary stayed stale at `Filter Explorer`, so visible focus rings were
used. This closes one filtered-card keyboard route, not multi-card/page
traversal, full UIA, Narrator or accessibility acceptance.

Native multi-page keyboard follow-up (2026-11-17): on the relocated Debug app,
Tool Center displayed 75 matches across 7 pages. A mouse activation of Next
changed page 1→2; the new page retained direction focus, so Enter advanced 2→3.
Shift+Tab focused Previous and Enter returned 3→2. Before this change, a native
page replacement let subsequent Tab escape to the workspace Inspector. The
pager now restores its matching control focus after page changes. Tool Center
stayed Available: 0 / NOT RUN; no inspection, approval or EDA process occurred.
Debug build passed with 179 warnings and UX11 passed. Full keyboard traversal
from catalog entry through all pages, Narrator and full UIA acceptance remain
open.

Tool Center live page announcement (2026-11-17): result-count/current-page
summary now exposes a polite live-region setting, so screen readers can be
notified when filtering or paging changes it while focus stays on the pager.
The focused contract is covered by UX11, and the relocated Debug build plus
UX11 self-test pass. Native Narrator announcement/UIA tree acceptance remains
NotRun; the change does not close accessibility acceptance.

Current local profile/inventory audit (2026-11-17): effective profile byte
checks matched 10/10 executable pins and 656/656 runtime entries; 9 catalogued
execution-limit profiles matched their code defaults. The installation report
lists 19 declarations, 7 for pinned executable IDs with existing declared
paths. The download report's 64 metadata records include 12 absent historical
local paths. PE VersionInfo has no useful release identity (empty for 8 tools,
0.0 for the 2 CIRCT binaries). No CLI version action/tool ran. These checks
establish current pinned bytes and declared local files only, not CLI
compatibility, provenance or launch approval.

Fresh relocated native keyboard check (2026-11-17): after Tool Center opened,
keyboard input filtered 75 results to GTKWave (1); Ctrl+A/Backspace restored 75
results over 7 pages, and Tab visibly focused All capability area. The CUA
FocusedElement text remained stale at Explorer while search and visible focus
worked, so UIA focus is not claimed. No inspect/approval/receipt or EDA process
occurred. Full card/page traversal, UIA tree and Narrator remain NotRun.

Relocated-project recheck (2026-11-17): user confirmed the move to
`src/CircuitWeave.Studio.WinUI` did not change code. Root/project solutions and
launch/build scripts resolve to the moved project. Fresh Debug build completed
with 0 warnings/errors and `--ux11-self-test` passed. The current native pass
confirms only Tool Center search, clear-by-Ctrl+A/Backspace, and visible Tab
focus on All; CUA's focus summary still names Explorer. No host inspection,
approval or EDA process occurred. Full UIA/Narrator acceptance remains NotRun.

GTKWave handoff native check (2026-11-17): an explicit existing-workflow
handoff was prepared for the current accepted workspace revision, then a
bundled demonstration VCD was selected and explicitly labeled as not a
simulation result. Bounded preview captured 310 bytes, SHA-256
`62123CE77E50264BDC8566787E643C2272463367CE2AFB3846B6097C740C1386`; viewer
and RTL verification remained `NotRun`. Pinned runtime recheck matched the
profile's 330 local files (set SHA-256
`71E05756EF7B3D42FDC04185F9E0CDE6C04A38981E85F4349CF6288449AAAA61`), but
publisher and Windows system DLLs remain unauthenticated. “Allow once and
open” was enabled and deliberately left unselected. No version action or EDA
launch occurred. The empty post-close process snapshot supports only local
identity/sample-preview behavior; CLI compatibility, provenance, waveform
fidelity and launch remain unverified.

Fresh read-only profile/copy check (2026-11-17): ToolProviders `--validate-profile`
passed all 10 configured executable PE/SHA pins and each supported runtime map
(GTKWave 330; Yosys 9; CIRCT/firtool 11 each; Icarus 43; vvp 7; Verilator 245).
`--validate-startup` also passed the absent-profile/no-scaffold control and
loaded the active profile, 19 installation declarations and 64 download
metadata records without launching EDA. All 10 profile execution limits match
current code defaults. Current primary and separate `final` installation
reports each declare 11 executable files, all present with matching hashes;
`verified-install` has an empty `entries` object. This resolves current local
byte drift for those declarations only; publisher identity, complete loader
closure, actual CLI versions, and launch qualification remain open.

Fresh download-metadata path recheck (2026-11-17): all 12 records marked
`downloaded` in the ExTool-root 64-row report still point to absent payload
files. The separate `ExTool/downloads` report has one existing gdsfactory wheel
among 34 records (30 error, 3 manual). The metadata does not restore the absent
Studio Downloader source and does not change installed-tool status.

Disposable Yosys runtime-map native negative (2026-11-17): copied the effective
operator profile into TEMP, changed one fixed DLL digest to a different
well-formed SHA-256 and recomputed map identity. `--validate-profile` rejected
the stale map; then direct Debug EXE startup with the explicit profile override
was confirmed in the process command line. Passive Tool Center inspection
reported `Blocked · Yosys runtime identity differs from trusted host pins`,
`Available: 0`, consent `None`, Approve/Run disabled and `NO RECEIPTS`. Revoke
was enabled but there was no pending approval and it was left untouched. No
Yosys CLI action or EDA process ran; the real profile and runtime were not
modified. This verifies the controlled stale-map fail-closed path. Wrong
`--version` output, approval/revoke behavior and source execution remain open.

Yosys revoke-state correction (2026-11-17): native stale-runtime review found
Revoke enabled while consent was `None`. Tool Center now enables Revoke only
for a current pending one-use approval and atomically declines missing, expired,
stale or consumed grants. ToolProviders smoke passes 259 assertions including
None, revoke-once, replay and expiry; Debug build succeeded (179 warnings, 0
errors) and UX11 projection smoke passed. Native Narrator/accessibility remains
open.

Yosys missing-runtime startup negative (2026-11-17): an isolated profile copy
pointed the Yosys DLL library directory to an empty TEMP directory. The
relocated Debug EXE was launched directly with that profile override, verified
from the process command line, and showed the setup dialog describing missing,
stale or mismatched pins and stating no tool was launched. The actual profile,
package and DLLs remained untouched; no EDA process appeared. This confirms
the startup guidance path only; post-startup passive host inspection and CLI
version behavior for a missing DLL remain open.

Native setup inventory follow-up (2026-11-17): from the running relocated
Release UI, Tool Center opened Setup / advanced inventory and displayed the
current profile, installation report and adjacent download-report paths. The
screen labels declarations untrusted and downloads as metadata only. A fresh
file audit found 19 ExTool-root declarations with 11/11 executable hashes
matching, 18 separate `final` declarations with 11/11 executable hashes
matching, and 10 active profile pins. Of the 64-row ExTool-root download report,
all 12 entries marked downloaded point to absent payloads. The separate
34-row `downloads` report has one downloaded payload present with matching size
and digest. The UI continues to show those download records as metadata and
does not claim those missing payloads are installed. No receipts or EDA process
were observed. The startup prompt → inventory handoff and ACL-denial path remain
open; native startup prompt controls were not exercised in this session.

Yosys stale-runtime Revoke native recheck (2026-11-17): after the state fix,
the stale fixture's Tool Center detail showed `Available: 0`, consent `None`,
and disabled Approve, Run and Revoke; receipts remained absent. No EDA process
ran. This supersedes the pre-fix enabled-Revoke observation recorded in EXT10.

First-run setup handoff (2026-11-17): the relocated Debug app, launched with
an isolated empty profile, opened directly on `Tools / inventory`; first-run
guidance wrapped in-panel and was exposed through UIA with an accessible return
button. Activating it restored the Architecture workspace. Guidance explicitly
keeps installation/download reports informational and performs no automatic
scripts or tool launch. No EDA process or receipt appeared. Startup handoff and
dismissal are now natively checked; full keyboard, Narrator, ACL denial and
file-picker acceptance remain open.

Native Tool Center initial-keyboard-focus recheck (2026-11-17): on the
currently running relocated Release app, opening Tools and immediately typing
`gtkwave` without clicking the search field filtered 75 results to one GTKWave
card. Tab visibly moved focus to Clear; Enter cleared the query and restored
75 matches / page 1 of 7. Profile remained loaded, Available stayed 0,
passive inspection remained NOT RUN, and Tool Center showed NO RECEIPTS. No
inspection, approval or EDA process occurred. This supersedes the earlier
native NotRun result for initial search typing. The CUA accessibility summary
continued to report Explorer as focused despite successful input and the
visible Clear focus ring, so authoritative UIA focus reporting, complete
keyboard traversal and Narrator remain open.

Relocated project refresh (2026-11-17): isolated Release win-x64 build passed (0 errors, 179 warnings); UX02 and UX11 passed; ToolProviders S17 passed 259 assertions (host-privilege symlink negatives skipped). EXT08 generic typed-slot workspace probe passed on the current producer manifest (13 artifacts, size/digest validation, stale-HWIR refusal). Native GTKWave remains configured but not available/inspected in the current Tool Center, with no receipts; no viewer launched. UIA/accessibility and release CI/package acceptance remain open.

Native GTKWave passive preview refresh (2026-11-17): the relocated Release panel rechecked the pinned 330-file runtime and matched set digest `71E05756EF7B3D42FDC04185F9E0CDE6C04A38981E85F4349CF6288449AAAA61` (local byte identity only). It selected the labeled demonstration sample, built the bounded preview, indexed 2 signals / 3 transitions, and read `scalar_addw.clk` as `0` at tick 0 and `1` at tick 5. Selecting the new sample invalidated the prior runtime observation; the status returned to `not rechecked` and the viewer action stayed disabled. Viewer and RTL verification stayed `NotRun`; no version action, approval, viewer or proof tool ran. Publisher/system DLL authentication and accessibility acceptance remain open.

Native GTKWave stale-runtime negative (2026-11-17): using a schema-valid disposable TEMP profile with one deliberately mismatched `lib/iconv.dll` digest and correctly recomputed set identity, the relocated Release UI prepared the current workspace handoff and passively rechecked the pinned runtime. The panel reported `Blocked · STALE: current GTKWave executable/runtime files differ from the trusted profile`; `Allow once and open` remained disabled. The actual operator profile/runtime were untouched and no EDA/proof process ran. This closes one native stale-byte negative for GTKWave; wrong-version output, approval/cancellation and launch behavior remain open.

Native Tool Center entry-focus recheck (2026-11-17): on the rebuilt relocated Release app, opening Tools showed the search field's focus underline and keyboard text entered the search without a click; the query changed visible results. The CUA focus summary continued to report Explorer, so complete UIA focus traversal and Narrator remain open. The focus path now handles already-loaded and subsequently loaded TextBoxes and no longer suppresses entry focus through panel-wide input handlers. Build passed (179 warnings, 0 errors), UX11 passed, and no inspection/approval/EDA process occurred.
