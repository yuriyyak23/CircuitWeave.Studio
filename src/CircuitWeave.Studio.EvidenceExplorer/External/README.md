# External formal report observations (EXT06)

Typed bounded **read-only** native SBY/EQY/MCY report import is implemented in `NativeFormalReportReader.cs`. The existing `IExternalFormalReportReader` and `IExternalWitnessNavigator` contracts remain compatible via snapshot-bound adapters. Witness navigation only returns byte digests and property identities, not waveform samples. No process, tool install, IO, network, WebView2 changes or verification authority.

Every native PASS / completed MCY campaign remains **Unqualified**; FAIL may be **Failed**, absent status **NotRun**, malformed/stale/incomplete evidence **Blocked**. Only CircuitWeave.Verification may qualify proof; the Studio reader displays independently selected scope pins without attesting producer provenance.

See [EXT06 implementation and threat model](../../../docs/implementation/EXT06_FormalReports.md) and the independent EXT06 smoke/CI. The implementation has no new dependencies; source license follows Studio GPL-3.0-only.

**Post-merge audit (2026-11-11):** ambiguous multi-property SBY witnesses and contradictory DONE are now blocked, partial native captures are not mislabeled NotRun, and MCY queue/tag/result statistics are cross-checked. The legacy observation adapter hides witness digests for Blocked inputs. Selected ID counts and case-folded snapshot paths are bounded. The isolated suite now contains 52 assertions, but no executed PASS is claimed without a functioning .NET 11 CI runner. See the implementation guide for reproducible commands and EDA provenance blockers.
