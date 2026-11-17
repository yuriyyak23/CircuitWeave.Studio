# EXT01 — bounded slang-server LSP projection

## Availability

Slang source execution is **Blocked** by production policy. The fixed version
probe is a separate Windows x64 operation that requires explicit user
approval and exact pins. A successful version probe is an unqualified
observation and leaves the source gate closed.

AppContainer research reproduced reads outside the selected source stage.
The separate [isolation roadmap](../roadmap/external-tools-isolation-evidence/README.md)
defines the qualification gate. Probe results and limitations belong in
[boundary evidence](ST_EXT_Boundary_Evidence_2026-11-14.md).

## What is implemented

- `PinnedHdlWorkspace` makes immutable copies of an exact, ordered set of SystemVerilog source files, include directories, literal defines, top, UTF-8 text and LSP document versions. Each source has a SHA-256, plus a deterministic compilation-context digest and source-set identity marker. `ExactFileList` and `ServerConfigurationJson` are inert bytes intended for an independently approved, OS-isolated staging root; they do **not** launch a server or prove that slang-server consumed the configuration.
- `IHdlCurrentSourceProbe` is a required, host-supplied, read-only callback that rechecks **all** current pinned source bytes and document versions **before and after** navigation/diagnostic projection. Missing or stale content is refused. No source file is opened from a server URI.
- `BoundedLspWire` implements Content-Length-framed JSON-RPC 2.0 over *already supplied* stdio streams. `SlangLspClient` implements existing `IExternalHdlLanguageService` definition/reference calls, `IExternalHdlDiagnosticSource` (observed push diagnostics only), initializes restricted text-only capabilities and publishes exact `didOpen` text. Returned file URIs must exactly match canonical URI keys in the immutable snapshot, with 1-based line/column, UTF-16 ranges, version and snapshot digest retained. A server-initiated request (including applyEdit, executeCommand, configuration and message request) receives `-32601`; no server method can invoke a workspace hook from the client. Malformed/late/large results poison the session.
- `VeribleImportedDiagnostics` strictly parses previously approved Verible `FILE:LINE:COL: message` text using the same pinned source identity; it is a **separate**, single-file/unpreprocessed lint observation. It does not execute Verible, approve lint, alter source or accept exit 0 as hardware proof.

## Trust and permissions

| Surface | Bounded behavior |
|---|---|
| Immutable staging inputs | 1–128 files; <=1 MiB/file, <=8 MiB total; 32 relative include dirs; 64 safe macro definitions; safe HDL extensions; exact ordered filelist, top and per-document version |
| Frame and JSON | <=1 MiB incoming or 8 MiB outgoing message; <=512-byte header; JSON depth 32; <=256 frames for initialization/barriers, <=32 for other requests; <=4096 locations; <=500 diagnostic findings; per-operation deadline <=10 s |
| Source URI | Only exact canonical `file:` URIs previously generated from the host-selected staging root. No remote, URL schemes, traversal, aliases, unknown files, stale origin or range outside pinned UTF-16 text |
| Server requests | Read-only client; all inbound JSON-RPC requests answered with error `-32601`. No edits, auto-configure, executeCommand, workspace hooks, remote URI handlers, network, WebView2 or shell |
| Source revalidation | Host-supplied byte/version observations on every pinned file before/after each API call. A trusted probe must be bound to the approved checkout; a caller-provided fake is **not** sufficient for production |
| Evidence | LSP navigation, lint, JSON, tool exit code and SHA-256 are **UNQUALIFIED** observations. None authorizes VerifiedEvidence; independent evidence authority unchanged |

## Validation

The executable harness uses scripted protocol fixtures to cover exact
source identities, definitions/references, diagnostics, malformed and
oversized messages, stale content, timeouts and unsupported server
requests. The same project also contains opt-in native research probes.
Run the default scripted suite with:

~~~powershell
dotnet run --project tests/CircuitWeave.Studio.EXT01.Lsp -c Release
~~~

Verible is a separate route with its own tool identities and approvals.
See the [tool capability notes](EXT10_ToolPanels.md).
