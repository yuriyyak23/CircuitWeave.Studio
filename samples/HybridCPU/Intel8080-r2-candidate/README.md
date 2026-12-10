# Intel 8080 current r2 — CandidateOnly

This separate bundle projects the fresh Core run
`20261210T173645206Z-b45dc39d2a104d29bce6efd348369ccd` into the ordinary Studio
workspace loader. `studio.project.json` selected `get_low_u16`; the resulting
graph trust is `StructuralOnly`.

## Exact inputs and output

- Studio manifest: 7,946 bytes, SHA-256
  `a099c1fb6fcc1a6950784b2a92e57e424b678525293f371c1d215924d098f034`.
- Prototype candidate payload (`hwir/v0.1`): 5,010 bytes, SHA-256
  `eddf7d648792c759ca676c9e0e0248a641e43280d96a0df7b84903135094d2f8`.
- Emitted RTL: 263 bytes, SHA-256
  `04d821940c7e5cdcdd17ba62e62a2d8305c82b2f248daab5e9a3369601217b4e`.
- All nine Csc Compile source rows are byte-pinned. Seven authored files keep
  their source names; the two generated rows use short packaged filenames,
  while the inventory and receipt preserve their original Csc paths and mark
  them run-bound only.
- Independent RTL verification passed all 65,536 inputs and refused the
  `[7:0]` to `[6:0]` mutant.

## Structural-only loader projection

The ordinary `StudioWorkspaceLoader` returned `StructuralOnly` and selected
`get_low_u16`. Its supplemental [read-only preview digest receipt](../../../artifacts/csharp-hls/studio-loader-rechecks/rtl-preview-digest-r2-short.json)
is 1,370 bytes / SHA-256
`0494ebfb79dc57294f86ad474c37bccc8d3e71de3bec1c9d609ad8929630f305`.
It records a 263-byte ephemeral text view whose SHA-256 equals the manifest-pinned
RTL (`04d821940c7e5cdcdd17ba62e62a2d8305c82b2f248daab5e9a3369601217b4e`);
`persisted=false`. There is no persisted preview artifact or separate preview
file SHA in the manifest. The receipt is a read-only observation and does not
change the 24-artifact CandidateOnly bundle.

Canonical HWIR is `NotRun` with no canonical bytes; validator digest is
`NotEstablished`, persisted preview is `NotPresent`, source revision is
`NotEstablished`, and Source-to-RTL is `Unmapped`. Core requested/effective
mode pair is `NotEstablished`. ToolBridge `Prototype` describes only its
emitter stage. Core producer admission and Core atomic receipt are not claimed.

The dedicated non-WinUI smoke used `StudioWorkspaceLoader` and verified
source/RTL mutation refusal, cancellation before pointer commit with the
last-good workspace retained, and loader refusal of corrupted published
artifacts. The operator's complete smoke evidence remains in `TempEnv`; the
byte-identical supplemental preview digest receipt is also retained in
Studio `artifacts/csharp-hls/studio-loader-rechecks/`. Native GUI remains
`NotRun`.
