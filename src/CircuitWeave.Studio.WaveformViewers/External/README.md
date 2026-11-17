# EXT03 external waveform viewers (scoped pilot)

This directory preserves the PR #43 viewer session declarations and adds bounded,
host-only handoff discovery and typed in-process selection.

- Surfer / GTKWave: reuse WaveformViewerAdapter for VCD/FST file handoff,
  consent, native SHA-256 and launch. GTKWave also accepts uncompressed GHW
  after a header preflight; this is not waveform validation.
- WaveCrux: advertised VCD/FST/GHW capabilities; the new coordinator validates
  exact user gesture, waveform snapshot hash/version, trusted host-approved native
  tool profile hash/version and consent. It can call an **injected** bridge to the
  **existing** ApprovedToolBridge/ApprovedStudioToolExecutor only. No default
  broker, no auto-execution and no real Windows WaveCrux binary/CLI is qualified.
  Synthetic tests use the existing one-shot executor with a fake runner.
- ROHD Wave: Flutter API, not a WinUI or .NET API; missing audited Windows
  native wrapper leaves it blocked. Browser/VS Code alternatives are manual.
  VaporView is likewise an external VS Code option.
- SessionBoundViewerControl: requires an INTERNAL, single-use launch attestation,
  not a caller-forged Launched record. The trusted host must supply an immutable
  signal index with matching waveform/source-map SHA-256, snapshot version,
  timebase and bounded tick range. Every selection checks actual signal
  membership and rehashes executable/waveform before and after consent;
  forged/replayed sessions, unknown signals and stale maps are blocked. This
  package creates NO WCP/CXP port or WebView2 CSP exemption; injected transport
  implementations must be separately audited (the interface does not prove IPC safety).

All outcomes are candidate/UNQUALIFIED. Nothing accepts external PASS strings or
changes proof evidence. See docs/implementation/EXT03_Viewers.md for exact scope,
OS/tool matrix, GPLv3/SPDX/NOTICE/SBOM, negative tests, current CI blockers,
and **NOT RUN** physical GUI/fidelity checks. No external binary is bundled.
