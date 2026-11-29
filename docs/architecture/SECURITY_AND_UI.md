# UI threading, WebView2 and threat model

See [admission and session lifetime](FILE_PUBLICATION_AND_LAUNCH.md) and [provider boundaries](PROVIDERS.md). Publication data cannot select executable paths, commands, hooks or runtime permissions. The configured AppContainer and WSL experiment boundaries have separate scopes. Production disposable-guest qualification and physical lineage remain [open owner tasks](../current/BLOCKERS.md).

## Reactor/UI threads

`ReactorApp.Run<StudioRoot>` owns the UI event loop. `Component.Render` projects view state into native WinUI elements. Keep project evaluation, provider execution, blocking parsers and other I/O in bounded operations outside Render. Dispatch the resulting state to the UI thread. Before applying an asynchronous result, verify its session, revision and action identity. Stage 08 displays progress and cancellation requests from action state. Provider cleanup and result admission remain provider responsibilities.

## Separate authorization boundaries

- Publication selection admits bounded files for inspection. The loader checks exact bytes where pins are present. A publication alone supplies neither authority to run a tool nor an independent verification result.
- Passive C# draft export uses operator-selected read roots and a separate destination. Explicit SDK capture, generator observation and producer execution are separately scoped actions. The Core request and route records bind the permitted inputs and outputs.
- A configured executable pin establishes byte identity. AppContainer, WSL staging, namespaces, cgroup isolation and output validation each cover their particular operation. Use the [provider matrix](PROVIDERS.md) to check the scope of that operation.
- External evidence can carry the same identity checks as a tracked payload when available. A reported outcome and access to its exact bytes are separate facts. See [run evidence and retention](FORMATS_AND_EVIDENCE.md#run-evidence-and-retention).

## Threat model

Untrusted inputs: hwir/project JSON, netlists, source maps, HDL source, VCD/FST, SVG/HTML and provider output. Their contents can be huge, malicious or stale. Path traversal and symlinks may point outside the workspace. Native child tools require trusted install roots, OS permissions and isolated workspaces alongside executable pins.

### Required before WebView2 enablement

- Load only bundled static HTML/JS with approved virtual-host mapping. Disable arbitrary navigation/network requests.
- Content Security Policy: disallow inline/eval, remote scripts, unsafe SVG external references; require strict message origin and schema validation.
- Use JSON-only postMessage commands with allowlist, size budget and no implicit file execution.
- Sanitize SVG (script, foreignObject, event handlers, external images/URLs) or prefer trusted rasterization where unsafe.
- Rendering is read-only; any hardware mutation is a new compiler operation with independent validation.
- No network or file path from a graph label may become navigation/action automatically.

## Build and packaging

UIv2 is unpackaged (`WindowsPackageType=None`). WinUI 3 builds on Windows only. Release acceptance includes a native launch, DPI and keyboard/accessibility checks, Windows App SDK deployment, and installer/signing checks for the selected distribution.
