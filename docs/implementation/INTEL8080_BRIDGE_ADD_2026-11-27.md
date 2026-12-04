# Intel 8080 ADD Bridge candidate · historical boundary

The 2026-11-27 Studio route exercised one bounded `Ops.ADD` sum9 candidate using a local staged Bridge runtime. It emitted HWIR and a loader-compatible candidate publication; it did not implement full 8080 behavior, flags, RTL, independent equivalence or target qualification. Keep this result `CandidateOnly / StructuralOnly / NOT VERIFIED`.

That ADD-only path is separate from the current universal HardwareBridge capture route. It does not satisfy M0: the fresh 8080 evaluation remains blocked by `CWHLS3001` pending the approved import/SDK/effects contract and exact aligned Core pins. Use the universal Bridge and current status for active work; do not treat machine-local `intel8080-bridge-profile.local.json`, runtime bundles or old wizard receipts as portable or fresh capture evidence.

The useful Studio contract from the prior experiment is retained: bind the reviewed draft manifest and each selected source byte identity to the exact producer/runtime, endpoint, publication and emitted HWIR; validate bounded receipts and reopen only the resulting manifest through `StudioWorkspaceLoader`; isolate the selected input/runtime and output; enforce explicit approval, cancellation, limits and cleanup. A bounded receipt proves those byte bindings only and does not authenticate execution unless its host/provenance contract does so.

See [current Studio STATUS](../current/STATUS.md), [Core M0 status](../../../CircuitWeave-main/docs/current/STATUS.md), [open owner tasks](../current/BLOCKERS.md), and the [C# HLS import roadmap](../roadmap/general-csharp-hls-import/README.md). The retained sample candidate limitations are described in [HybridCPU sample notes](../../samples/HybridCPU/README.md).
