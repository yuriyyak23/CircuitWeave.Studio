# Current whole-CPU workspace

Production SDK export performed at `2026-12-24T23:21:51+03:00`, after concurrent sample-owner changes to the software adapter/runner. All 12 source files were captured as immutable bytes under `ExplicitFilesOnly`. The selected hardware compilation entry remains `ClockedCpuExecute.Tick`; this does not assert hardware lowering of every managed method.

- Request: `5c0b2341f105dff6f4f984e34cb4dea53bc8f89ee2e02cfaa67318f4c3819d97`.
- Manifest: `89fa010baa092ae1e2f3e49ebf8faf034e35cca5132f70b653345d66844465f2`.
- Canonical HWIR artifact: `9e9a62c823a8f0eb279d571bc337a87a70c10f9f25a870aff6f9716f7e56ddf6`.
- RTL: `0ce2b24a099bec7d59a2515140e2efa55ad032c75a0f75602dec90c5567b91ae`.

The 11 manifest-member artifacts are exact producer bytes. Production compile, structural HWIR validation, Yosys synthesis/check and pinned workspace loader returned success. The source/HWIR and source/RTL mapping remains `Unmapped`, with omitted mapping counts recorded by the producer. No mapping is invented from names.

Open with `samples/Actual8080/Open-Actual8080.cmd` or `Actual8080-WholeCpu.cwsolution`. The launcher verifies pinned artifacts and current source closure, then passes the independently reviewed manifest SHA to Release UIv2. If the working sources change again, refresh the export and review new pins; do not silently reuse the old workspace as current.

This is CandidateOnly structural evidence. Producer image/source SHA measurements are diagnostic, not trusted provenance. Host capture/callback delivery uses a separate attempt and cannot borrow this SDK lineage. Optimization execution, simulation, independent semantic verification, physical qualification, Local admission and applied-run publication remain `NotRun` until their own pinned evidence exists. Original SDK and GetLow snapshots are retained separately.

Exact commands, raw outputs and inventory: `artifacts/whole-cpu-studio-20261224-2317/sdk-fresh` from the Studio root.
