# Publisher / consumer milestone

[Run history](../current/STATUS.md#revision-baseline) · [Compatibility matrix](FORMATS_AND_EVIDENCE.md) · [Owner tasks](../current/BLOCKERS.md)

The file contract joins Core's [Studio snapshot publisher](https://github.com/yuriyyak23/CircuitWeave/blob/db75bd383d49b40db9400fb2c1dbf12271893929/src/CircuitWeave.Visualization.Publishing/StudioSnapshotPublisher.cs) with Studio's [workspace loader](../../src/CircuitWeave.Studio.Integration/WorkspaceReload/StudioWorkspaceLoader.cs). Core has [publisher smoke](https://github.com/yuriyyak23/CircuitWeave/blob/db75bd383d49b40db9400fb2c1dbf12271893929/tests/CircuitWeave.StudioPublication.Smoke/Program.cs) and [consumer interop](https://github.com/yuriyyak23/CircuitWeave/blob/db75bd383d49b40db9400fb2c1dbf12271893929/tests/CircuitWeave.StudioConsumer.Interop/Program.cs) drivers. Studio's [ConsumerE2E](../../tests/CircuitWeave.Studio.UIv2.ConsumerE2E.Smoke/Program.cs) supports the checked-in sample, explicit producer candidates, generic exact-path publications and deliberate refusal. The test modes are different evidence scopes.

A tracked example validates file shape and known pins. A source-derived HWIR publication adds candidate production provenance. An actual RTL artifact adds bytes eligible for the corresponding inspection. Independent equivalence and physical signoff require a verifier and ordered lineage that binds both inputs and outputs. Missing mappings are expected when producer bindings are absent.

## Current HLS acceptance scopes

| Observation | Scope |
|---|---|
| Tracked workspace and publisher/consumer smoke drivers | Fixture and interop contract coverage. These are the starting points for a fresh workspace or schema regression test. |
| Prepared publication opened in UIv2 | One admitted snapshot exposed captured C#, HWIR and candidate RTL. The recorded replay exercised exact location candidates and separately exercised multi-root selection. |
| Live pinned ToolProviders runs on 2026-11-29 | A supported single-root SDK project and a two-node analyzer-bearing ProjectReference graph completed capture, signed observation, request v10, production and normal loader admission. The unattested analyzer capture refused. Runtime locks and exact digest chains are recorded for that host. |
| Native UIv2 project button and distributed setup | Remaining acceptance covers the complete approval, fresh publication, same-snapshot inspection and refusal/cancellation flow on Windows, using a reproducible pinned installation. |

See the [prepared replay](../implementation/GENERAL_CSHARP_HLS_IMPORT_2026-11-28.md), the [live ToolProviders record](../technical-debt/TODO.md) and [run evidence and retention](FORMATS_AND_EVIDENCE.md#run-evidence-and-retention).

The [dispatch traceability replay](../implementation/TRACEABILITY_CORE_DISPATCH_REPLAY_2026-11-24.md), [MultiplyWord RTL replay](../implementation/RTL_CANDIDATE_MULTIPLYWORD_REPLAY_2026-11-24.md) and [Bridge parity audit](../implementation/CW_INT_03_Staged_Bridge_Producer_Parity.md) are historical receipts with their own revisions and working-tree conditions. Use each replay’s own source, runtime and artifact identities when assessing its pass counts.
