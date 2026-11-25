# Stage 8 native status recheck · 2026-11-24

Studio worktree HEAD `a05a091196af21a69510dfdf1f1b87f15a571f12`; tree dirty, prior local edits preserved. The inspected Windows UI was the repository Release apphost with project title `HybridCPU partial scalar dispatch (STRUCTURAL ONLY — NOT VERIFIED)`. The app did not surface its manifest SHA; this is a native UI status observation, **not an exact-publication acceptance**.

The Physical Design page opened successfully from the stage navigator. UIA exposed its prerequisite/report tree and the expected fail-closed states: synthesis netlist and netlist structure `Absent`; SDC and libraries/corners `Unknown`; physical reports and signoff `NotSupported`; run/evidence `Unknown`. UIA also showed OpenSTA/OpenROAD pins unavailable, nextpnr package `Configured`, and candidate HX8K data pins present with no publication target selected. The UI stated that Physical Design is report-only and tool launch is unavailable.

After two `Tab` inputs, the helper still reported focus at the root pane; the screenshot did not make a descendant focus target unambiguous. Keyboard/focus acceptance is therefore `NotRun`/inconclusive, not a pass. Narrator, High Contrast and DPI were not tested. No external tool action was clicked. A post-navigation process inventory found no `nextpnr-ice40`, OpenROAD/OpenSTA, Yosys, Icarus/vvp, Verilator, Slang, Graphviz, Magic, Netgen, KLayout, GTKWave or Surfer process.

This confirms page rendering and accurate prerequisite presentation on the observed host. It does not prove exact-manifest loading, runtime capability, physical execution, target admission or signoff. Exact native replay remains to open a named manifest SHA in a fresh Release apphost, then test keyboard/focus, UIA/Narrator, High Contrast and DPI separately. Stage 8 stays blocked on Core's manifest-bound physical publication and the reviewed isolated cancellable execution host.

## Exact-publication Release replay · 2026-11-24

Studio HEAD `a05a091196af21a69510dfdf1f1b87f15a571f12` (dirty; no existing edits overwritten). Built the current UIv2 project in a unique OutDir with:

```powershell
dotnet build src\CircuitWeave.Studio.UIv2\CircuitWeave.Studio.UIv2.csproj --configuration Release --no-restore -p:Platform=x64 -p:OutDir=C:\Users\Yuriy\AppData\Local\Temp\cw-studio-native-exact-stage8-5e5037461b044d19b3b5df2568e3c878\ -v:q
```

Result: **0 errors / 64 warnings**. Launched the isolated apphost PID **15100** with `--project` and exact manifest `C:\Users\Yuriy\Desktop\CircuitWeave-main\artifacts\processor-20261114\dispatch-current-core-regenerated-release-20261124-v7\publisher-output\studio.project.json`; SHA-256 `42629D834FA0F8BE278D02A818C30EC4778A8A2601615780F6F3FDB2A6342DB1`.

Physical Design UIA showed netlist/structure `Absent`, SDC and libraries/corners `Unknown`, physical reports/signoff `NotSupported`, run/evidence `Unknown`. OpenROAD/OpenSTA were unpinned; nextpnr and candidate HX8K data were `Configured`, with no publication target selected. Keyboard opened the Physical Design stage, moved focus through the document tab and split control to the subpage combo, opened its options, moved the selected UIA list item from Overview to Timing with Down, then selected Timing with Enter. The Timing empty state rendered with the exact missing-input explanation. The helper reported the focused list item correctly inside the popup; for earlier tab stops, its focus summary remained on the root pane while a visible focus outline moved. Mark keyboard navigation `Partial`, and focus/UIA parity `Partial`.

After opening and keyboard navigation, the process inventory found no nextpnr, OpenROAD/OpenSTA, Yosys, Icarus/vvp, Verilator, Slang, Graphviz, Magic, Netgen, KLayout, GTKWave or Surfer process. No tool action was activated. The isolated acceptance apphost was closed; the other Studio process was not touched. Narrator, High Contrast, DPI, tool execution/cancellation and physical evidence remain `NotRun`.

This is exact-publication native rendering/navigation evidence only. The dispatch v7 manifest has no RTL, Yosys netlist, constraints, target, or physical reports, so it cannot exercise a physical run. The Core publication gate and reviewed isolated cancellable host remain outstanding.

## Current Release publication-open check · 2026-11-24

Launched the current isolated Release x64 apphost from `C:\Users\Yuriy\AppData\Local\Temp\cw-studio-stage8-1175d75939d142f4828e2ade20c48e6b\CircuitWeave.Studio.UIv2.exe` with `--project` pointing to the dispatch-v7 manifest SHA-256 `42629D834FA0F8BE278D02A818C30EC4778A8A2601615780F6F3FDB2A6342DB1`. The window title matched `HybridCPU partial scalar dispatch (STRUCTURAL ONLY — NOT VERIFIED)` and the UI Automation tree exposed Project Overview plus the `08 Physical Design` stage button. A process snapshot after launch/navigation setup found no named EDA process.

The CUA accessibility helper then returned `Transport closed` twice during `node_repl` initialization/reset. No stage navigation action was issued after that failure. Publication open/title and Overview tree: `Pass`; Physical page rendering, keyboard/focus traversal, page-specific UIA parity, Narrator, High Contrast and DPI: `NotRun`. No EDA or version probe ran. This acceptance app remains open on Project Overview for user inspection; it does not replace the earlier separate exact-Physical-page replay above.

## Current Release native replay · 2026-11-25

Built apphost `C:\Users\Yuriy\AppData\Local\Temp\cw-studio-stage8-native-current\CircuitWeave.Studio.UIv2.exe` from the current dirty Studio tree and opened Core dispatch-v7 with `--project` (manifest SHA-256 `42629D834FA0F8BE278D02A818C30EC4778A8A2601615780F6F3FDB2A6342DB1`). The window title matched `HybridCPU partial scalar dispatch (STRUCTURAL ONLY — NOT VERIFIED)`. Native navigation opened Physical Design; UIA showed netlist `Absent`, SDC and libraries/corners `Unknown`, physical reports and signoff `NotSupported`, execution/evidence `Unknown`, nextpnr configured, HX8K pins declared but no publication target, and no project-run action. This is a page-render/status-display pass for this exact publication. Tab input left UIA focus attributed to the root pane, so keyboard/focus is `NotRun`; Narrator, High Contrast and DPI are also `NotRun`. No EDA action was activated and no EDA execution is claimed.

## Native Timing keyboard follow-up · 2026-11-25

On the same Release x64 apphost and exact dispatch-v7 publication recorded above, opened the Physical Design subpage selector and observed UIA focus on the `Обзор` list item. Pressing `Down` then `Enter` selected `Тайминг`; UIA exposed `Нет допущенных значений тайминга`, the correct empty state for this publication. This is a partial keyboard interaction pass for the subpage selector, not full keyboard/focus acceptance. Narrator, High Contrast, DPI, Space activation and focus traversal/restoration remain `NotRun`. No external tool action was used.

## Consumer and contract smoke follow-up · 2026-11-25

Re-enumerated Core publication manifests without finding a newer producer publication: latest remains dispatch-v7 manifest SHA-256 `42629D834FA0F8BE278D02A818C30EC4778A8A2601615780F6F3FDB2A6342DB1`, with eight manifest artifact entries and no physical inputs/outputs. On the current dirty Studio tree, UIv2 pure smoke passed **1,112 checks** and the exact publication passed ConsumerE2E **21/21** through `StudioWorkspaceLoader`. MSBuild-server connection timed out once during ConsumerE2E, but `dotnet` fell back to the current build and the command exited 0. Physical remains `NotAssessed`; the positive consumer result confirms correct admission/status, not a producer contract or execution route. No EDA process was present.

**Timing page visual detail · 2026-11-25:** The timing empty-state screenshot also explicitly says OpenSTA requires exact SDC, Liberty, netlist, corner and pinned time-unit configuration; published path identifiers are absent. UIA text and the screenshot agree. This is a user-facing prerequisite explanation, not evidence that OpenSTA is installed, pinned or runnable.
