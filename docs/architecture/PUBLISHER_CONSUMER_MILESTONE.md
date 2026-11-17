# Studio ↔ CircuitWeave file transport milestone (.NET 11)

## Actual baselines

- CircuitWeave producer `main` at `4a9e3b388de25d3cb6e51d87c2c74772d67a16fe` provides `StudioSnapshotPublisher`, content-addressed `snapshots/<digest>`, stable root `studio.project.json`, `hwir-preview.json`, `source-map.json`, candidate `systemVerilog`, `vcdWaveform`, `retireTrace`, and unreferenced `studio-build-state.json`.
- CircuitWeave-Studio consumer reads `cwstudio.project/v1`, `hwir/v0.1`, `cwstudio.sourcemap/v1`. It does not run compiler tools or independently verify hardware.
- The candidate JSONL retire header has `schemaVersion=cwstudio.retire-trace/v1`, `sourceKind=golden|rtl`, `disposition=candidateUnqualified`; events carry numeric 64-bit PC/instruction, context and sequence.
- The VCD timeline is a deliberately supported subset: ordered `#` time, scalar `0/1/x/z`, and binary vector `b` events with declared widths. The exact bit pattern (including X/Z) is displayed. Limits: 16 MiB and 100,000 value changes. Unsupported VCD operations fail closed; FST not supported.
- Studio can derive `studio-build-state.json` from the already-inspected HWIR snapshot folder, with strict `cwstudio.build-state/v1` and `candidateOnly` checks; **this file is not referenced by the manifest or covered by its declared digest**. It remains purely diagnostic, regardless of reported stage status.

## Restoration and regression

A merge of PR #3 inadvertently removed files introduced by PR #2 (Reactor Workbench, file reader, File Picker, startup profiles, tests, and compiler TODO). This milestone restores them from the prior merged commit without overwriting CMD/PowerShell launcher fixes. The Windows workflow also checks for a real WinUI `.exe`, not only a `.dll`.

## Test gates

- Linux + Windows Core smoke: actual producer-shaped project layout and manifest SHA256/length; VCD X/Z values and monotonic timestamps; retire ulong parsing, first mismatch, invalid disposition/ordering; refused hashes and unpinned snapshots; unqualified build state.
- Windows WinUI compile + executable apphost check. The headless Windows CI **does not prove interactive window launch or accessibility**; full P3 acceptance remains open.
- No runtime CIRCT invocation or end-to-end Golden RTL verification is part of this consumer milestone.
- Project metadata is data only. Absolute paths, traversal, reparse points, malformed metadata and forbidden versions must never execute source, DLLs or external tools.

## Remaining compiler responsibilities

Real Golden AddWord Roslyn lowering, qualified HWIR validator/serializer, actual CIRCT SystemVerilog emission, independent source-to-RTL mapping evidence, retire-trace oracle and 4-context/8-lane probes remain owned by [CircuitWeave](https://github.com/yuriyyak23/CircuitWeave) and explicitly NOT RUN here. Matching local traces are **not** proof.

## Future Studio milestones

- P1: resolve TOCTOU with handle-based snapshot reads; validate duplicate JSON keys and all graph semantics.
- P3: real interactive Windows UI startup/F5/keyboard/theme evidence, cancellation and watcher debouncing.
- P4/P5: qualified graph layout and RTL schematic providers.
- P6: streaming VCD/FST time range indexing, bus search/zoom, million-event perf.
- P7/P8: signed independent verification evidence, cycle/retire and CPU probe mappings.
