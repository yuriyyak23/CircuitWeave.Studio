# UI threading, WebView2 and threat model

See [admission and session lifetime](FILE_PUBLICATION_AND_LAUNCH.md) and [provider boundaries](PROVIDERS.md). Publication data cannot select executable paths, commands, hooks or runtime permissions. The configured AppContainer and WSL experiment boundaries have separate scopes. Production disposable-guest qualification and physical lineage remain [open owner tasks](../current/BLOCKERS.md).

## Reactor/UI threads

`ReactorApp.Run<StudioRoot>` owns the UI event loop. `Component.Render` reads view state and returns native WinUI elements. Never call CircuitWeave's `HwComponent.Describe`, Roslyn compilation, external tool execution, blocking VCD parsing or Golden CPU stepping inside Render. Future background tasks must expose immutable snapshots and dispatch UI changes safely to the UI thread.

## Threat model

Untrusted inputs: hwir/project JSON, netlists, source maps, HDL source, VCD/FST, SVG/HTML and provider output. Their contents can be huge, malicious or stale. Path traversal and symlinks may point outside the workspace. Native child tools are **not** made safe by process SHA pin alone: use immutable trusted install roots, OS permissions and isolated workspaces.

### Required before WebView2 enablement

- Load only bundled static HTML/JS with approved virtual-host mapping. Disable arbitrary navigation/network requests.
- Content Security Policy: disallow inline/eval, remote scripts, unsafe SVG external references; require strict message origin and schema validation.
- Use JSON-only postMessage commands with allowlist, size budget and no implicit file execution.
- Sanitize SVG (script, foreignObject, event handlers, external images/URLs) or prefer trusted rasterization where unsafe.
- Rendering is read-only; any hardware mutation is a new compiler operation with independent validation.
- No network or file path from a graph label may become navigation/action automatically.

## Build and packaging

UIv2 is unpackaged (`WindowsPackageType=None`). WinUI 3 builds on Windows only. Runtime launch, DPI/keyboard/accessibility, Windows App SDK deployment, installer signing and MSIX remain release gates; compiling a WinUI project is not a launch test.
