<!-- SPDX-License-Identifier: GPL-3.0-only -->
# EXT13 — physical-report view: post-merge audit and fail-closed remediation

> **Current reading guide (2026-11-16):** WinUI3v2 routes OpenROAD/OpenSTA catalog entries to the read-only Physical Dashboard for published reports. External physical GUI execution remains Blocked; report data is unqualified.
> Current adoption and pending acceptance: [roadmap](../roadmap/External_Tools_Adoption_2026-11-10.md) and [integration queue](../roadmap/External_Tools_Integration_Queue.md). Dated entries below retain their historical scope.

**Status:** scoped read-only report projection, **NOT production-qualified**; native external GUI execution **BLOCKED** pending secure input broker and WinUI wiring. This document supersedes the merged PR #54 handoff description, which had incorrectly implied that a caller-provided SHA digest was sufficient to authorize a GUI launch. Parent reviewed: current Studio main `bfdee9cb56144db1c0d786f54dcd88991a8eaf49`, after merged [#54](https://github.com/yuriyyak23/CircuitWeave-Studio/pull/54). No producer-side changes and no changes outside EXT13 allowlist.

## Native smoke repeat · 2026-11-23

`dotnet run --project tests/CircuitWeave.Studio.EXT13.Physical/CircuitWeave.Studio.EXT13.Physical.csproj --no-restore` first stopped before compilation because this checkout had no `obj/project.assets.json` (`NETSDK1004`). After `dotnet restore tests/CircuitWeave.Studio.EXT13.Physical/CircuitWeave.Studio.EXT13.Physical.csproj --disable-parallel` exited 0, the same `--no-restore` command passed **45 assertions**. Coverage included exact target/version and digest binding, stale/malformed/oversized report refusals, consent and GUI input gates, URL/URI injection, and no approval callback or executor before a secure input broker. Native EDA invocations: `NOT RUN`. This is a local contract regression, not a physical tool qualification or signoff result.

## Post-merge audit: defects and fixes

| ID | Severity | Merged #54 defect | Remediation |
| --- | --- | --- | --- |
| EXT13-A1 | High | Report SHA-256 was checked only against the accompanying report-supplied digest, allowing a forged report with a matching attacker-computed digest to be projected as current (though never Verified). | Require trusted `PhysicalCurrentTarget.SelectedReportSha256`, exact `SelectedReportBytes` and `SelectedReportProducedUtc`, **independently selected by the host**; compare against report identity, then hash actual defensively copied bytes. |
| EXT13-A2 | High | Consent + a digest *string* could pass to `IStudioToolExecutor` without cryptographically/OS-handle binding the approved argv to the native GDS/DEF/OpenDB bytes later opened by a GUI. There is no Windows secure native DB broker in scope. | `PhysicalGuiHandoff` now rejects **all** native launch attempts (including nominally consented ones) without calling the approval delegate or executor. Host-level secure input broker, binding of argv to the protected input and independently audited GUI lifecycle are prerequisites. |
| EXT13-A3 | Medium | Same target/version pins could be applied to a different physical tool kind. | Explicit `PhysicalCurrentTarget.Tool`, exact match against report tool and supported-format lookup. |
| EXT13-A4 | Medium | The OpenSTA parser silently dropped arbitrarily many trailing empty lines; OpenROAD extracted the first of several potentially different stage-area values. | Reject extraneous OpenSTA lines, repeated area summaries, standalone carriage returns and terminal escape controls. |
| EXT13-A5 | Medium | Prior smoke tests called a recording executor for nominally valid GUI inputs, which could be interpreted as qualified handoff despite known missing file broker. | Negative tests now assert **zero** approval/executor calls for all GUI cases. Add spoofed self-consistent SHA, wrong tool, UTC, report size/digest and duplicate PPA regressions. |

These are **code findings**; there is still **no assertion that a C# build, Windows UI acceptance or real EDA invocation passed**. The isolation/approval contracts added by other Studio PRs remain unchanged.

## Read-only physical report contract

`PhysicalReportProjection.Read(ReadOnlyMemory<byte>, PhysicalReportIdentity, PhysicalCurrentTarget)` is a pure managed projection. It does **no file IO, launch, network, scripting, HTML/SVG, shell or PATH search**. It accepts a bounded byte snapshot from a separate host-controlled secure artifact reader. The independently host-selected `PhysicalCurrentTarget` must contain:

- Exact named target, tool family `OpenSta`/`OpenRoad`/`NextPnr`, version pin and executable SHA-256.
- Exact selected immutable snapshot SHA-256, active constraints SHA-256, selected report SHA-256, selected report byte length and report timestamp in UTC. All values must match the report identity.
- For OpenSTA: exact Liberty SHA-256; OpenROAD: exact Liberty and physical technology/LEF SHA-256; nextpnr: exact device/part database SHA-256.
- Host obtains current target, selection, constraints and digests *outside* project/report metadata, from its verified artifact inventory. Merely constructing matching `PhysicalCurrentTarget` from an untrusted report is a policy violation and is not an attestation.

**Byte budget:** 256 KiB, no more than 4096 lines or 4096 characters/line, printable ASCII plus TAB/LF/CRLF (standalone CR rejected). All actual bytes are defensively copied once before hashing and parsing. Unknown format versions, stale/wrong digests, missing constraints, malformed values or non-ASCII/control characters **Block** via `InvalidDataException`; unsupported whole-report grammar is never interpreted as verified evidence.

| Format | Recognized metrics | Required target constraints | Behavior otherwise |
| --- | --- | --- | --- |
| `opensta/wns-tns-text/v1` | Exactly two lines `wns NUMBER`, `tns NUMBER` (finite); unit shown as *tool-configured time unit* | Liberty + SDC/constraints, target, tool, selected report hash/length/time | Block on extra rows, NaN, unknown syntax, missing/stale pins |
| `openroad/placement-text/v1` | At most one exact `Design area N um^2 P% utilization.` line, finite N and 0–100% P | Liberty + LEF/technology + constraints | Unknown bounded text shown with **zero metrics**; repeated area summary blocks |
| `nextpnr/fpga-text/v1` | No generic FPGA resource metrics; device log formats differ | Exact named device + constraints | Bounded text only, **zero metrics** |

Every `PhysicalMetric` includes its named `TargetId`, `PhysicalTool`, `ToolVersion` and `ReportSha256`. Any text, metric, digest agreement or external PASS/NotRun/exit 0 is **UNQUALIFIED**; `PhysicalReportView.IsVerifiedEvidence` is permanently false. No internal STA, floorplanner, P&R engine, ASIC sign-off or verification authority is implemented.

`PhysicalReportPanelDescriptors` remains declaration-only via the existing `IExternalToolPanelDescriptors` contract. The WinUI/Reactor host is not modified by this PR; no new selectable production panel is claimed.

## Native GUI versus inline summary — explicit security gate

| Property | Read-only inline summary | Native KLayout/OpenROAD GUI |
| --- | --- | --- |
| File input | Caller-provided in-memory verified report bytes + host-selected artifact pin | Native GDS/DEF/OpenDB to be opened by an actual process |
| OS exposure | None beyond managed text | Full OS privileges, Qt/Tcl/plugins/macros/scripts and native parsers |
| Security controls present in EXT13 | Bounded text, report/constraints/target/tool identity checks | Consent/profile/URI checks only; **no secure handle-pinned DB-to-argv binding** |
| Production status | Scoped projection, host UI wiring absent | **Blocked even with consent**; zero approval and zero executor calls |
| Future executor | N/A | Only existing `ApprovedToolBridge` with one-use `ITrustedToolApprovalGate`, native binary SHA-256, absolute trusted paths, bounded process and permission; never a duplicate registry |

A digest string `independentlyHashedNativeInputSha256` does **not** prove the file eventually opened by a separately launched GUI is the same inode/bytes. File substitutions, native scripts, plugins and GUI process lifetime require separate trusted-host authorization. The present `PhysicalGuiHandoff.LaunchFromUserGestureAsync` validates consent and fixed-profile structure but **always returns Blocked before touching approval/executor**. Its `InvocationAttempted` is always false. This is intentional fail-closed behavior, not a working GUI integration.

The current hardened `StudioSecureArtifactReader` uses Linux x64 `openat2`; it does not provide the Windows handle-pinned secure DB broker needed here. The approved process runner also has a five-minute maximum and no qualified long-lived external GUI lifecycle. Do not weaken current strict WebView2 CSP, enable remote URLs/local networking or run a GUI when a project opens. No unsafe filesystem-path fallback.

## Test scenarios and actual status

Standalone executable smoke project (no xUnit/NUnit dependency) `tests/CircuitWeave.Studio.EXT13.Physical/` covers:

- Positive fixture: pinned OpenSTA WNS/TNS, OpenROAD area/utilization and nextpnr read-only text, with target/version on all extracted metrics.
- Negative fixtures: stale source snapshot, constraints/tool version, missing Liberty/tech/device, wrong report digest/length/time, self-consistent **forged report** that does not match independently selected host digest, cross-tool substitution, null tool version, unsupported grammar, NaN, terminal escapes, extra OpenSTA rows, duplicate OpenROAD stage area, standalone CR, oversized text.
- Native GUI: denied consent, wrong target/native DB claim, URL/URI-in-argv, nominally consented spoof and mutated argv; **all** must make zero calls to the fake gate/executor. No real EDA binary is used and no successful native GUI invocation is claimed.

Commands for qualification (these exact commands are configured in the existing EXT13 workflow on `ubuntu-latest` and `windows-latest`):

```sh
dotnet --info
dotnet restore tests/CircuitWeave.Studio.EXT13.Physical/CircuitWeave.Studio.EXT13.Physical.csproj
dotnet build tests/CircuitWeave.Studio.EXT13.Physical/CircuitWeave.Studio.EXT13.Physical.csproj --no-restore -c Release
dotnet run --project tests/CircuitWeave.Studio.EXT13.Physical/CircuitWeave.Studio.EXT13.Physical.csproj --no-build -c Release
```

`dotnet test` is not the runner for this executable test project; it was **NOT RUN at the original authoring checkpoint**. That checkpoint recorded the earlier RC2 SDK. Current `global.json` pins SDK `11.0.100` with roll-forward disabled; `net11.0` and C# 15 remain in shared props.

| Check | Result / provenance |
| --- | --- |
| Local `git --version` | `2.47.3` exit 0 |
| Local `command -v dotnet` | Absent, exit 1; `dotnet --list-sdks` unavailable, exit 127 |
| Local `command -v openroad`, `sta`, `nextpnr-ice40`, `nextpnr-ecp5`, `klayout` | Absent, each exit 1 |
| Local .NET 11 build / smoke | **NOT RUN at original authoring checkpoint** (Linux SDK absent); later Windows toolchain checks are in the 2026-11-14 checkpoint |
| Real OpenSTA/OpenROAD/nextpnr / KLayout process | **NOT RUN** (approved binaries, trusted target inputs and GUI broker unavailable) |
| Original merged #54 EXT13 workflow | [run 42912334388](https://github.com/yuriyyak23/CircuitWeave-Studio/actions/runs/42912334388): failure before steps, runner_id 0, steps []; not a C# test result |
| Audit follow-up CI | Check its **actual** GitHub Actions job logs; until jobs execute, status remains **NOT RUN / unverified** |

No tool release/version or binary SHA-256 can be truthfully pinned on an uninstalled EDA executable. Test `Digest("binary")` values are **synthetic fixtures only**, not upstream release attestations. Qualification requires actual exact argv/version/revision, executable and input/artifact SHA-256, exit codes and logs.

### Tool and OS matrix

| Tool | Linux x64 | Windows x64/ARM64 | Qualification |
| --- | --- | --- | --- |
| OpenSTA | NOT RUN | NOT RUN | Selected target Liberty/SDC and native output samples missing |
| OpenROAD | NOT RUN | NOT RUN | Native area output, LEF and GUI lifecycle not qualified |
| nextpnr | NOT RUN | NOT RUN | Device database/constraints not qualified |
| KLayout | NOT RUN | NOT RUN | Secure native DB handoff blocked |
| EXT13 C# reader | CI matrix configured; build unverified | CI matrix configured; build unverified | Synthetic smoke only; not a native GUI |

## Security, licences, NOTICE and delta SBOM

**Threats:** attacker-supplied physical PPA log with recalculated SHA; stale snapshot or tool version, mismatched Liberty/device/SDC, duplicated area stages, terminal control sequences, unsafe macro/native database, URL injection, TOCTOU between file hash and process open, unwanted launch on project open, and untrusted PASS used as proof. **Mitigations:** independently selected artifact pin, exact selected report SHA/length/UTC/tool, fail-closed constraints, bounded sanitized plain text, never Verified, and **no native launch** until a handle-bound broker is reviewed. No external networking, executor, registry, bypass, file watcher or parser engine added by this PR.

**SPDX:** new implementation C# files continue using `GPL-3.0-only` consistent with the Studio root `LICENSE`. Existing source and tooling ownership unchanged. This follow-up adds **zero third-party dependencies**. **Delta SBOM:** updated existing two C# implementation files, one standalone executable smoke source and this documentation; no added external packages or assets. No EDA binary shipped. Before any redistribution, require a complete transitive dependency SBOM, SPDX attribution/NOTICE, architecture-specific device data licence, GUI libraries and native tools packaging review.

External candidates are informational only, not installed or bundled: [OpenROAD](https://github.com/The-OpenROAD-Project/OpenROAD), [OpenSTA](https://github.com/The-OpenROAD-Project/OpenSTA), [nextpnr](https://github.com/YosysHQ/nextpnr), [KLayout](https://www.klayout.de/license.html). Licence families to verify per pinned release: OpenROAD BSD-3-Clause, OpenSTA GPL-3.0-or-later / alternative commercial terms, nextpnr ISC core + device/database dependency notices, KLayout GPL-2.0-or-later + Qt/Python/Ruby runtime notices. Do not interpret these broad descriptions as redistribution permission for an arbitrary downstream package.

### Tool Center report route — 2026-11-15

The modernized Tool Center OpenROAD and OpenSTA rows now offer an explicit
“Open published physical reports” action into the existing Physical Dashboard.
The action is a workspace navigation callback guarded by the accepted snapshot
revision; it does not create a host capability, call `PhysicalGuiHandoff`, or
start a process. UX11 projection smoke confirms both IDs map to this route and
have no host capability or executable action. UX10 synthetic model smoke passes
for empty and populated report states. Real tools remain **NOT RUN**, and the
native card-to-dashboard click-through has not yet been observed.

Normative: [Studio External Tools Roadmap](../roadmap/External_Tools_Adoption_2026-11-10.md), [provider scaffold](../../src/CircuitWeave.Studio.ToolProviders/ToolProviderRegistry.cs), [producer plan](../roadmap/CIRCUITWEAVE_COMPILER_TODO.md). Trust boundary between producer evidence, project metadata and Studio remains unchanged.

## Release blockers and future accepted path

1. Only a trusted host, not a report, can bind the selected target/tool/library/constraints to an immutable independently identified artifact.
2. WinUI/Reactor registration, secure Windows native input-handle broker, exact argv/native file binding, process lifetime and binary pin authorization require a **separately scoped PR** outside the EXT13 allowlist. No hidden extension here.
3. Real OpenSTA/OpenROAD/nextpnr target-specific fixture output, command transcript, binary/device/Liberty/SDC SHA pins and real Windows GUI regression evidence remain unavailable.
4. Fix GitHub Actions runner/scheduling environment so the independent EXT13 smoke actually executes. **Do not merge under the assumption that no steps = PASS**.
5. Full external tool packaging NOTICE/SBOM and licence review remain blocked until exact releases and dependencies are selected.

### Cross-panel file-input UI follow-up (not EXT13 qualification)

- [x] Add code-level projection coverage for blank/busy path gating and
  selection-required NotRun prompts across FuseSoC core, PeakRDL dump and
  SystemRDL source panels. Access-denied, file-I/O and picker projection now
  uses bounded generic text and does not echo the absolute selected path. UX11
  covers these rules.
- [ ] Native WinUI acceptance: blank input keeps Read disabled and announces
  the selection prompt; on a real ACL denial, the panel displays Blocked,
  clears stale observation data and restores controls. The denied-path
  projection is synthetic; no real ACL/UI interaction was run. These local
  raw-text readers do not launch generators and this follow-up does not expand
  or qualify EXT13 physical-report behavior.

### Null identity flow analysis (2026-11-14)

Annotated the existing fail-closed `Require` helper with
`DoesNotReturnIf(false)`. This lets nullable flow analysis carry the already
validated target and version identities into metric construction without
null-forgiving access or behavior changes. EXT13 Release smoke passed **45
assertions**, including new null current-target, null current-tool-version,
and null report-target negatives; each returns the existing `Blocked` error
before any metric is projected. Native EDA invocations were not run.

## Inspector wrapping correction · 2026-11-23

The Physical page's fixed-width report inspector now uses constrained label/value columns with wrapping and keeps bounded report text in its vertical scroll view. Prerequisite rows use a fixed/fixed/star grid so long recommendation text wraps in the available third column. The root launcher opened the clean-baseline MultiplyWord publication (SHA-256 `441e9fb32d358b36d353cf225b2e08c6ea82b328e9da7f7dd6443d622212581a`). At the native 1426×746 capture, the empty inspector prompts and the long Signoff evidence recommendation were fully visible after wrapping; display scale was not measured. UIv2 pure smoke passed 1048 checks; the launcher build completed with 0 errors and 83 warnings. The publication had no physical report candidates, so selected report/candidate detail wrapping, DPI, keyboard/UIA/Narrator and High Contrast remain `NotRun`. This presentation correction does not change EXT13 admission, evidence status, or the PHYS-EXT-01 execution gate.

### Consumer regression recheck · 2026-11-23

On Studio HEAD `6dc41b37c8da8bd64cc55be836bc911a641af86a` (dirty tree), UIv2 pure contract smoke passed **1,048 checks** and EXT10 ToolPanels passed **76 assertions** with fake native headers and a mocked runner. Both `dotnet run` commands used `--no-restore` and exited 0; UI smoke compilation reported existing nullable warnings. These checks do not exercise native UI acceptance or real EDA binaries. Core HEAD `23c01bf5baeb1377a1317e2523a25f96713a1c75` and HardwareBridge HEAD `2be1784125193911ea635cbf4ce0661b0b4a4bda` were rechecked read-only; the allowed HardwareBridge subtree remains dirty with existing changes and no physical stage export binding was found. PHYS-EXT-01 remains blocked on the owner-produced versioned bounded publication and reviewed authenticated input broker described above.
