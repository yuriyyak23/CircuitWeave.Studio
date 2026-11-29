# General C# HLS import through Studio

> Dated implementation record. The root-only and `CWHLS4001` observations describe the runtime used below. Later local ToolProviders runs covered the child-first graph route and the HardwareBridge capture. Native project-button acceptance remains open. See [current status](../current/STATUS.md) and the [refactoring roadmap](../roadmap/STUDIO_CORE_REFACTORING_ROADMAP.md).

Status as of 2026-11-29. Studio HEAD: `00727928a28ff0a4c3c86ac0cb3ac3ff6ee0f5bc`; Core HEAD: `02b6d7e56e58eca81ca04b133ce9059ddadc7a8b`. Both working trees contain uncommitted work. Core is maintained concurrently; its working tree and installed runtime are distinct inputs.

## User route and scope

In UIv2, **Import / Export Hardware Sources** offers a passive draft export and an explicit Core build route. The draft records inventory and captured source bytes. Its scope is `ExplicitFilesOnly`; it is not an evaluated project closure. Project capture uses Core's pinned SDK and reports `ProjectEvaluated` only for supported inputs. Unsupported project graph features are refused with a reason; analyzer-bearing ProjectReference nodes are not supported by the root-only generator route.

The build coordinator captures the selected project or consumes a versioned request, invokes the pinned Core producer after one-use approvals, validates bounded receipts and opens the publication through `StudioRoot` → `ReadOnlyProjectGateway` → `StudioWorkspaceLoader`. Capture, request, producer image, publication ID, manifest and snapshot hashes are checked at their respective handoffs. Cancellation, stale input and refusal must preserve the last accepted session. The fixed Intel 8080 ADD sum9 route remains a separate HWIR-only candidate.

For a publication with multiple roots, Project Overview displays published candidates and refusal reasons, and allows selection of an admitted root. Exact mapping endpoints, when supplied and validated by the design index, open the captured source span, HWIR node and RTL location. HWIR is structural and RTL is candidate output; independent verification is `NotRun`. Stage 8 requires the exact RTL artifact and top together with a publication-bound target, constraints and library.

## Evidence and remaining acceptance

A retained Core prepared-capture publication was opened through the standard loader and current UIv2. One snapshot displayed captured C# sources, HWIR and SystemVerilog; exact source → HWIR → RTL location-candidate endpoints opened in that snapshot. A separate retained multi-root publication was used to switch roots and to confirm refusal of an unknown root while preserving the accepted session. These results establish the publication reader and UI path; they do not establish a fresh end-to-end `.csproj` wizard publication.

The latest project path with spaces passed the out-of-root refusal before approval and completed pinned Core `capture-project`. Studio stages capture output on WSL ext4, retrieves bounded bytes and checks the capture digest. The subsequent live generator route failed with `CWHLS4001` before observation or production. Local route runtime v2 contains a reversed runtime-root ancestry check. Core HEAD still has that defect; the concurrent Core working tree contains the corrected check and a negative fixture. Publish a new locked route runtime containing the reviewed fix, update the machine-local route profile and lock SHA, then repeat the live wizard path and verify its receipt and the resulting Sources, HWIR and RTL in one loader snapshot. Also verify one meaningful refusal or cancellation retains the prior accepted session.

ToolProviders Smoke built with zero warnings and errors. The root route fake-runner probe passed its approved invocation and path refusal checks. The live run above stopped at `CWHLS4001`; no new generator observation, producer receipt or publication was admitted. Earlier UIv2 Release build completed with 34 nullable warnings and no errors.

## Local runtime

`samples/HybridCPU/csharp-hls-producer.local.json` and its referenced generator route profile are ignored, machine-local configuration. They pin the producer and capture SDK, composed route runtime, FIRTool closure, public key, host pins, and the WSL paths needed by the root-only coordinator. The route runtime lock covers the complete runtime tree and executable mode plan. The generator route executes in a bounded cgroup, uses one-use approval and validates the route receipt before producing. The private signing key stays in its root-owned WSL location. Paths and SHA values in local profiles are specific to this machine and must be refreshed together when a runtime is republished.

Relevant implementation: `CSharpHlsProjectCaptureHost`, `CSharpHlsGeneratorRouteHost`, `CSharpHlsProducerHost`, `WslCgroupProcessRunner` and `WslPrivateOutputStage` under `src/CircuitWeave.Studio.ToolProviders/External`; UI coordination is in `src/CircuitWeave.Studio.UIv2`; loader admission is in `src/CircuitWeave.Studio.Integration/WorkspaceReload`.
