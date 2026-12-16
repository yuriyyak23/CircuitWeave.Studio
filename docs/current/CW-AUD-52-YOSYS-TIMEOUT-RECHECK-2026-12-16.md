# CW-AUD-52 · Yosys timeout current-tree recheck · 2026-12-16

## Source and configuration

- Studio tree reference: `f15dce22471e79fb0408439d752353adfdc7f87e`.
- The UIv2 path is `StudioRoot.RunPhysicalYosysAsync` → `YosysWslStructuralRun.RunAsync`, using the pinned WSL Yosys runtime from the accepted tool profile.
- `YosysWslStructuralRun.DefaultWallBudget` is `TimeSpan.FromSeconds(20)`. This is the production WSL runner's own deadline.
- `samples/HybridCPU/external-tools.local.json` separately configures `executionLimits.yosys.maximumDurationMilliseconds=20000`. That entry is consumed by the generic `ApprovedToolExecutor`; it is not passed into the WSL physical Yosys runner. The matching default exists in `ExternalToolExecutionLimitDefaults`.
- Current exact SHA-256 pins: `YosysWslStructuralRun.cs` `DE7C0087FCB1B45FBDE0D72E2D508DEFCA2B30861BDAF1E5149C6C56DF0C8F66`; `ExternalToolExecutionLimitDefaults.cs` `CD86F9582713DF3ECE60453896C84DDF847382E26B7EE4C755159E99BE868898`; active `external-tools.local.json` `41261BB1B4AB144A5DCD537DA6C29DB8D16F745ED64DBCB5C30BF348B658C452`; `external-tools-toolchain-lock.json` `DD1FF1B252E4F0E848E607CA30B0BAEC76B5514DEEA8253B3D0C3E0DECDF1255`.

## Historical report versus current evidence

The S08 strategy note says a pinned Yosys 0.52 production-host run on generated 400,000-stage XOR RTL reached the 20 s wall deadline, returned no JSON, exited Yosys/WSL and cleaned its cgroup. It also reports a transient cgroup `rmdir` race fixed by a bounded 3 s retry. The note points to `samples/HybridCPU/physical-experiment/results/yosys-live-wall-timeout-20261126-092040.json`, but that receipt is absent from the current tree. Consequently the historical workload, exact command, runtime identity and exit/result cannot be independently rechecked from that claimed receipt here.

The latest existing runtime audit is `docs/evidence/studio-uiv2-checks/20261216-40fed7c/runtime-audit.json`, generated `2026-12-15T22:48:46Z`, SHA-256 `13F34D9ABF56B31182FA79EE3CFBB8058BD24EE5525D36B5C22DE4580F97D387`. Its Yosys WSL config map is `Blocked` (26/300 exact), the lock is `Blocked` (27/304 exact), and the sandbox pin is `Blocked` because `usr/bin/bwrap` is missing. This does not satisfy the approved runtime gate for a fresh actual workload.

## Current timeout-probe attempt

The focused `CircuitWeave.Studio.ToolProviders.Smoke` Debug build passed with zero warnings and errors:

```powershell
dotnet build tests/CircuitWeave.Studio.ToolProviders.Smoke/CircuitWeave.Studio.ToolProviders.Smoke.csproj -c Debug -m:1 -nr:false --no-restore -p:RunAnalyzers=false
```

The direct DLL timeout-probe invocation used the canonical absolute profile path:

```powershell
dotnet tests/CircuitWeave.Studio.ToolProviders.Smoke/bin/Debug/net11.0/CircuitWeave.Studio.ToolProviders.Smoke.dll --yosys-wsl-wall-timeout-probe C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\samples\HybridCPU\external-tools.local.json
```

It returned exit 1 before any Yosys or WSL launch: `Blocked · WSL Yosys run refused (FileNotFoundException). · phases=observedYosys=False; lastGuestProbe=not started; cleanupCalls=0; ... stageRemoved=False`. A relative profile path and a hand-normalized forward-slash absolute path were also refused as noncanonical/absolute. This is the expected missing-runtime-file precondition evidenced by the audit, not a timeout observation and not evidence of a code regression. No Yosys workload ran.

## Archive source check

The official locked Linux x64 archive was read-only checked at size `750,251,529` bytes; SHA-256 `9571B5E82A20D7710D3452704644927B0DF0068AE7258E944F9FC03B3940BB8F` matched the lock. A read-only tar-to-profile-map comparison found 128 exact files, 57 absent files, and 115 mismatches across the current 300-file Yosys WSL profile map. The archive omits required `cw-*` helpers and many expected system files, so it cannot safely restore the configured runtime. No runtime, configuration, or pins were changed. The temporary archive and candidate extraction were removed after verification; no archive was installed.

## Disposition

The source-level timeout is localized, but the reported actual run is not reproducible from the present evidence. The focused probe is built, but the runtime refuses before launch because a pinned file is missing; it does not demonstrate timeout behavior. CW-AUD-52 remains open. Owner: HybridCPU external-toolchain custodian (Yuriy). Recheck when the exact historical receipt and an approved, fully pinned WSL Yosys runtime closure are available; bind the replay to the exact operation, RTL SHA/length, Studio revision, effective runtime pins/configuration, exit status, cleanup and result-admission state. No timeout or runtime pins were changed.
