# UXV2-BASE · integration of PR #20 into current UIv2 Project Overview

This entry records the resolution of [PR #20](https://github.com/yuriyyak23/CircuitWeave.Studio/pull/20) against `master` at `3123eec11524400ecc4720c87cba89dd15310edf`. It is **not** evidence of a Windows build or hardware verification.

## Conflict and resolution

The later master already contains the compact eight-stage `StageOverviewProjector` + Project Overview matrix from PR #21, and separate S01/S03/S04/S05/S06 workbench changes. PR #20 had introduced a conflicting second `StageOverviewProjection` type, an earlier four-column tile layout, and changes to older test/project files.

- **Keep master**: content-first compact table; existing four independent conservative facets; no fabricated recent/demo, UI and stage router, all newer parallel stage code and smoke hooks.
- **Transfer PR #20's independent substantive improvement**: for S03, use the already deployed `HwirGraphCapture.Inspect(session, revision)` to require a uniquely identified, byte-size/SHA-matched accepted HWIR artifact and a valid module top. Graph node existence alone cannot mark HWIR as inspected.
- **Wire exact revision** from `WorkspaceRouter` via `OverviewProps`; keep immutable snapshot stale state, and do not publish a stale-positive count.
- **Keep negative coverage**, adapted to the single canonical `StageOverviewProjector`: absent, wrong SHA, wrong length, duplicate identity, invalid top, zero-length and stale; synthetic fixtures are TEST ONLY.
- **Do not reintroduce duplicate DTOs/enums** (`OverviewStageCapability`, `StageOverviewProjection`) or the fixed-height tiles; changing `UiTokens.TileHeight` is unnecessary after PR #21.
- **Keep existing .csproj and smoke entries**, append only the single new test source and hook.

## Trust and release gates

The snapshot validates observable artifact bytes, not execution, independently qualified evidence, or approved external tools. No EDA process, second parser, source execution path or verification authority is added. Physical reports remain separately scoped.

Portable smoke assertions are added, not claimed to have run. Windows .NET 11 WinUI build, accepted producer bundle, GUI screenshots, DPI/UIA/Narrator, stale rollback and zero external process instrumentation must still be run and recorded independently. A Git mergeability result is **not** a successful build.
