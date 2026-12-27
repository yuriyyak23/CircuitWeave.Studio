# Retained historical Whole CPU SDK workspace

Open this retained snapshot by selecting its [studio.project.json](studio.project.json) in the normal Studio publication picker. It is not the current default opener target. See the [current Whole CPU guide](../../README.md) for the latest reviewed export and archive.

- Manifest: `d56068b3186c5a2da953a2b7c8d8c8f58331379e0c911b792e8ad2811dfbb13c`.
- Request: `4e9150858fe97e0dcbd72060f6bbbe0f7bf09573840a2c5aefdd4c96b000f3b2`.
- Canonical HWIR: `9e9a62c823a8f0eb279d571bc337a87a70c10f9f25a870aff6f9716f7e56ddf6`.
- RTL: `0ce2b24a099bec7d59a2515140e2efa55ad032c75a0f75602dec90c5567b91ae`.

Coverage is `ExplicitFilesOnly`, CandidateOnly, with `ClockedCpuExecute.Tick` as the selected compilation entry. This does not claim hardware lowering of every managed method.

The historical reviewed launch supplied the canonical root ID and independent manifest SHA; HWIR initially selected `transition-design`. When opening this manifest through an ordinary unpinned picker, choose **Select root in workspace** in Overview to make that selection explicitly. The producer-published preview remains unchanged. **Open this root HWIR** opens the raw artifact inspector, which has its own bounded text-preview limit.

The canonical graph displays 16 registers / 175 declared state bits, exact next-value/clock/enable/reset references and available connections. ProgramCounter is 16 bits. Unknown non-register nodes retain their actual classification. Source/HWIR/RTL mapping remains `Unmapped` where no admitted relation was supplied. No name-based mapping is inferred.

Production SDK export, HWIR validation, Yosys check, pinned workspace loader and Release UIv2 root selection were observed. UI navigation HWIR → RTL → HWIR preserved the selected root and snapshot. Exact commands, raw outputs, binaries and accessibility observations are under `artifacts/studio-hwir-state` from the repository root.

Optimization pass history, manifest-bound simulation, independent verification, physical qualification and applied-run publication remain unavailable. External TURNMON comparison files have matching RTL bytes, but no receipt linking the selected compilation attempt, ROM/input, tools and outputs; they are not attached as this workspace's stage results. Host CandidateOnly callback delivery has its own separate attempt under `artifacts/st08-current-audit`. Neither route issues Local authority or trusted producer provenance.

Earlier snapshots and refusals are preserved. Do not use the historical snapshot to claim current-source equivalence; capture a new snapshot and review new pins rather than editing old evidence.
