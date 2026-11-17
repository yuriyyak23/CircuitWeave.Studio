# EXT09 — Offline WebView2 security host (ST-EXT-07)

> **Current reading guide (2026-11-16):** Offline web security work is scoped; production WinUI web-viewer launch remains Blocked. Do not infer current CI or package qualification from historical local runs.
> Current adoption and pending acceptance: [roadmap](../roadmap/External_Tools_Adoption_2026-11-10.md) and [integration queue](../roadmap/External_Tools_Integration_Queue.md). Dated entries below retain their historical scope.

**Status: scoped security implementation; WinUI/ROHD production launch BLOCKED.**
**Original EXT09 base:** Studio `main` `0cd294196861c8ca58afab57adacd3f81d2e3956` (merged PRs #42 and #43). **Post-merge audit base:** `bfdee9cb56144db1c0d786f54dcd88991a8eaf49`.
**Current SDK:** `11.0.100` (`global.json`, `rollForward: disable`), `net11.0`, C# 15. The original implementation checkpoint used RC2; see the dated history below.
**Ownership:** Studio only. Producer `CircuitWeave` was read only.

## What exists

- `EmbeddedViewerContracts.cs` retains its existing positional selection contract and adds *optional* session and asset digests; the EXT09 verifier **requires** both, so older/unsigned messages fail closed.
- `OfflineHost/OfflineViewerAssets.cs` provides the **only** supported offline HTML/CSS/JS bundle, all authored inside the Studio source assembly as UTF-8 strings (no loose files, CDN, symlink, `file://`, virtual-folder mapping, `<base>` or project paths). The content is a read-only **sanitized SVG** viewer, not ROHD/netlistsvg/ELK.js. Its deterministic `BundleSha256` is calculated from the exact template/script/style content at runtime; `ArtifactDigest` hashes the sanitized SVG UTF-8 bytes. No foreign binaries are vendored.
- `OfflineHost/OfflineViewerPolicy.cs` creates a per-snapshot, explicit-user-approved capability with a random session ID. Every request uses exact method `GET`, URL and immutable resource bytes; all other resources return HTTP 403. HTML has `default-src 'none'`, `connect-src 'none'`, `script-src 'self'`, `style-src 'self'`, `frame-ancestors 'none'`, no inline/eval/frame/worker/remote resources, `nosniff`, no-store and no-referrer. Only `SvgSanitizer` may construct a `SanitizedSvg`.
- `OfflineHost/OfflineWebView2Host.cs` is a late-bound **CoreWebView2 adapter** so the current portable library can compile without changing a prohibited `.csproj`. It accepts only the Microsoft SDK CoreWebView2 runtime type, verifies the deployed SDK assembly SHA-256 and exact browser-version string supplied by the **trusted WinUI deployment**, requires prior user approval, a **session-specific InPrivate profile**, and an un-navigated control, applies restrictive WebView2 settings, installs resource/nav/subframe/popup/download/permission/message/process-failure handlers **before navigation**, then exposes `NavigateApproved()`. No shell, network, plugin, TCP or WCP launcher is introduced.
- `TryReceiveSelection()` consumes the **actual** `WebMessageReceived.Source`, rejects >1024 UTF-8 bytes/unknown or duplicate fields, and requires precisely seven strings: `schemaVersion`, `viewerId`, `snapshotDigest`, `artifactDigest`, `assetDigest`, `sessionId`, `elementId`. Allowed IDs are exactly the immutable `SanitizedSvg.GraphNodeIds`; the current Studio snapshot digest must match the session. `Close()` invalidates even cached selection requests. No status/report/PASS is interpreted.
- Separate `tests/CircuitWeave.Studio.EXT09.WebViewer` console negative security smoke and Node mock-DOM script smoke. The scoped workflow builds/tests those files without touching the shared solution.

The default `WebContentIsolationPolicy`, `connect-src 'none'`, original assets, tool executor/registry, source parser, waveform/schematic renderer, `.slnx`, `Directory.Build.props`, CI and WinUI composition root are unchanged.

## Runtime trust / permissions

| Boundary | Trusted input | Explicit refusal |
|---|---|---|
| Studio snapshot → session | Trusted current SHA-256 snapshot digest, `SanitizedSvg` from existing streaming sanitizer; explicit current UI approval | unqualified/project-provided approval, arbitrary SVG/HTML, bad/mixed-case SHA, stale snapshot |
| Static bundle → WebView2 | Exactly three in-memory URLs on `https://cwstudio-offline.example`, own JS/CSS and sanitized inline SVG; CSP HTTP header | everything else, percent-escaped alias/query/fragment, `file:`, `data:`, remote domain, any POST, virtual folder, downloads |
| WebView2 event → Studio | Native event's full `Source == https://cwstudio-offline.example/index.html`; current live digest; per-session token and asset/artifact digests; allowlisted node ID | origin-only claims, unknown/duplicate JSON keys, old session, arbitrary mapped RTL/trace/proof status |
| Browser process → host | Only user-approved Windows CoreWebView2, trusted deploy-time SDK DLL SHA, exact Runtime version, deny-all hooks installed before navigation | unpinned runtime or host, unexpected existing URL, frames, popups, permission requests, process failure |
| External tools → Studio | **NONE in this patch.** Existing approved executor/reader only | automatic CLI/EDA launch, WCP/TCP/localhost, remote Flutter web app, project files as scripts |

**Threats addressed at the policy boundary:** XSS/SVG `<script>`/`foreignObject`/`onload`/`href` and DTD/XXE via `SvgSanitizer`; unknown external resources; CSP injection via fixed headers; arbitrary workspace assets; foreign origin/source spoofing; postMessage oversize/duplicate/malformed/type-confusion; stale snapshot replay; unauthorized launch/permissions. `OnWebResourceRequested` assigns 403 *before* deciding whether to replace it with the exact approved response. No producer JSON status, RTL signal, assertion or VCD event is granted verification authority.

**Not established by the portable smoke:** Chromium's actual interception ordering, event-delegate binding, cache/service-worker and navigation corner cases, WinUI user approval UX, runtime/SDK packaging, renderer crash containment and x64/ARM64 startup. WinUI owner must call `Dispose()` and destroy the control on project switch, runtime failure or failed attach. A real, pinned desktop harness and independent threat review are needed before surfacing a button. **Do not enable a user-accessible browser launch from this PR alone.**

## Alternative evaluation / decision

| Path | Current security/completeness | Decision |
|---|---|---|
| Existing `SvgSanitizer` + first-party offline static SVG | Narrow format and selection; portable host-policy negative tests exist; no Chromium E2E | **Selected scoped fallback**, UI activation still blocked |
| External standalone ROHD viewer (explicit approved file handoff) | Keeps Flutter/JS/native resources out of Studio's WebView2 origin; distinct OS/window/process and licensing risks | Potentially safer than embedding, **no launch implemented here** |
| ROHD Schematic Viewer Flutter/web | Yosys JSON viewer, Flutter widget embedded API; no audited self-contained offline web artifact pinned for Studio | **BLOCKED**, no copied remote/site assets |
| ROHD Wave Viewer Flutter/web | Browser/Flutter waveform reader (VCD/FST/GHW), often native/Rust/Flutter dependencies | **BLOCKED**, no offline build, FFI/OS/UX/E2E qualification |
| netlistsvg + ELK.js in browser | JS dependency tree/layout worker / CSP + license obligations beyond minimal SVG | **BLOCKED**, use already-sanitized SVG produced by qualified existing route |

Upstream references: [ROHD Schematic Viewer](https://github.com/intel/rohd-schematic-viewer), [ROHD Wave Viewer](https://github.com/intel/rohd-wave-viewer), [netlistsvg](https://github.com/nturley/netlistsvg), [ELK.js](https://github.com/kieler/elkjs). The Flutter builds may load package-owned ELK assets at first layout: a hosted demo does **not** constitute an audited offline bundle. No repository/version is silently resolved from `PATH`.

## Pin, NOTICE and minimal SPDX/SBOM ledger

| Item | Distribution/source | Version / digest / license | Status |
|---|---|---|---|
| EXT09 static HTML/JS/CSS | First-party literals in `OfflineViewerAssets.cs` | `BundleSha256` computed from exact strings; Studio source license GPL-3.0-only; no third-party NOTICE | Included source-only, no runtime download |
| Studio WebContentSecurity | Existing source project | Current SDK `11.0.100`; existing repository `LICENSE` GPLv3 | Historical initial build was not run; built as a dependency in the 2026-11-14 WPF harness, and portable policy smoke passed (see fresh verification below) |
| WebView2 Core SDK DLL | Host-deployed Microsoft SDK | Required `approvedSdkAssemblySha256` exact lower hex; **no approved hash supplied** | BLOCKED pending verified install manifest + redistribution terms |
| Microsoft Edge WebView2 Runtime | installed Windows runtime | Required exact `BrowserVersionString`; executable digest **not independently attested** | BLOCKED pending Windows binary provenance/E2E |
| ROHD Schematic Viewer | upstream BSD-3-Clause | Version/commit, asset hashes, NOTICE, Flutter/Dart lock and Windows distributability **not pinned** | NOT bundled, blocked |
| ROHD Wave Viewer | upstream BSD-3-Clause | Version/commit, asset hashes, Dart/FFI lock and Windows distributability **not pinned** | NOT bundled, blocked |
| netlistsvg | upstream MIT (npm `1.0.2` is **informational**, not an approved pin) | No installed artifact digest, transitive SBOM or license file copied | NOT bundled, blocked |
| ELK.js | upstream `EPL-2.0 OR GPL-3.0-or-later` | No approved dependency version, embedded worker digest or NOTICE | NOT bundled, blocked |

No third-party EDA binary or npm/Dart/Flutter artifact is delivered, downloaded or executed; the **runtime SBOM for this PR adds no third-party component** to Studio. SPDX headers on new code reflect the repository GPL-3.0-only policy; upstream licenses are not reinterpreted as a blanket right to repackage. Before any redistribution, obtain upstream `LICENSE`/`NOTICE`, complete transitive SPDX/SBOM (including fonts/workers/FFI), pin exact versions and SHA-256 of every shipped byte, audit network/clipboard permissions and test a clean Windows image.

## Verification / reproducible commands

Run from the Studio root after checkout (does not need a global `.slnx` modification):

```sh
dotnet --info
dotnet restore tests/CircuitWeave.Studio.EXT09.WebViewer/CircuitWeave.Studio.EXT09.WebViewer.csproj
dotnet build tests/CircuitWeave.Studio.EXT09.WebViewer/CircuitWeave.Studio.EXT09.WebViewer.csproj -c Release --no-restore
dotnet run --project tests/CircuitWeave.Studio.EXT09.WebViewer/CircuitWeave.Studio.EXT09.WebViewer.csproj -c Release --no-build --no-restore
dotnet test tests/CircuitWeave.Studio.EXT09.WebViewer/CircuitWeave.Studio.EXT09.WebViewer.csproj -c Release
node tests/CircuitWeave.Studio.EXT09.WebViewer/ViewerAssets.smoke.cjs
```

The EXT09 C# test executable is a **console security smoke**, like the existing Studio tests, rather than a VSTest/XUnit project: `dotnet run` is the test that executes assertions. `dotnet test` alone does not prove assertion execution for this console project.

**Local execution environment (2026-11-11, Linux):**
- `dotnet --info` → exit **127**, SDK unavailable; `dotnet build ... -c Release` → exit **127**; `dotnet test ... -c Release` → exit **127**. The compiled negative tests are **NOT RUN**, not PASS.
- `node --version` → exit **0**, `v22.16.0`. The committed Node harness itself is **NOT RUN locally** until the checked-out source files exist in the execution container. An independent V8 code-mode check extracted the committed viewer JS directly from the GitHub blob and executed a 3-assertion mocked selection/invalid-selection smoke: **PASS (3 checks; not Node harness or Chromium)**.
- `command -v yosys/flutter/dart/netlistsvg/verilator/wcp` → not installed; no EDA invokes, inputs, runtime measurements or fabricated PASS. Fixture input is the 2-node `GoodSvg` literal and six malicious SVG fixtures; no producer proof or waveform accepted.
- `git ls-remote https://github.com/yuriyyak23/CircuitWeave-Studio.git` → DNS unavailable in execution container; repository metadata/code read and commit performed through authenticated GitHub connector.
- Workflow `ext-st09-webviewer.yml` is configured for .NET 11 restore/build/negative console smoke and Node static/mock-DOM smoke on Linux and Windows. **GitHub run [42911939905](https://github.com/yuriyyak23/CircuitWeave-Studio/actions/runs/42911939905) completed FAILURE for both jobs.** The GitHub connector returned an empty step list and the job log download returned HTTP 404 `BlobNotFound`: the failing step and whether the tests started are **UNDETERMINED**. Treat target assertions as **NOT VERIFIED**, not a PASS. Other triggered baseline `studio-net11` run [42911939818](https://github.com/yuriyyak23/CircuitWeave-Studio/actions/runs/42911939818) and S16 run [42911939780](https://github.com/yuriyyak23/CircuitWeave-Studio/actions/runs/42911939780) also report FAILURE without available step logs; do not attribute these to EXT09 without logs. No Windows native WebView2 E2E ran.

## Remaining release blockers

1. Dependency gate ST-EXT-02 visual PoC and ST-EXT-03 waveform pilot are not supplied as merged, qualified offline bundles. Keep ROHD/Flutter/netlistsvg/ELK launches blocked.
2. The portable adapter is not wired into the production WinUI composition root. The native harness below exercises CoreWebView2 through WPF, not the Studio WinUI control, consent UI, project-switch lifecycle, or x64/ARM64 package matrix. Keep production launch blocked until the WinUI owner contract is integrated and reviewed.
3. The local WPF SDK DLL and one installed Runtime executable now have exact SHA-256 pins and valid Microsoft Authenticode signatures, but the Studio WinUI output contains a different Core SDK DLL hash. No deployment-owned pin source, complete Runtime binary closure, clean-image manifest/SBOM, or CI/ARM64 attestation is established.
4. Negative tests must pass on CI and a clean Windows image; static and external viewer qualification remains separate. No candidate/NotRun/Unqualified evidence may be promoted to Verified.

## Post-merge EXT09 security audit and hardening (2026-11-11)

**Starting point:** PR [#61](https://github.com/yuriyyak23/CircuitWeave-Studio/pull/61) merged at `09da647435788f787c7c9acd4e4ffe07491e0270`. Latest main at audit: `bfdee9cb56144db1c0d786f54dcd88991a8eaf49`. The original PR did **not** have a verified native or portable .NET PASS; GitHub Actions jobs reported failure, with no retrievable per-step logs. This audit does **not** reinterpret those runs as success.

### Confirmed defects and exact mitigations

| Finding in merged PR #61 | Changed location | Observable negative gate |
|---|---|---|
| A WebView2 could be admitted on the default persistent/shared profile, exposing the static origin to stored service-worker/cookie/cache state from other sessions | `OfflineWebView2Host.Attach` requires `CoreWebView2.Profile.IsInPrivateModeEnabled == true` and exact `ProfileName == session.RequiredProfileName` (`cwstudio-offline-` + random 32-hex session ID) | Null/missing profile, non-private profile and wrong private profile refused; correctly named InPrivate profile accepted by **portable predicate only** |
| `Close()` and resource/message selection verification were not serialized; a direct call to `DocumentBytes()` remained possible after closure | `OfflineViewerSession` serializes `Respond`, `TryReceiveSelection`, `IsAllowedEnvelope`, `Close` on the same gate; the direct document accessor throws for closed sessions | Closed session refuses HTTP resources, selections and direct document byte request; queued responses already returned must be discarded by the WinUI owner |
| Unexpected navigation or native callback errors could leave a session active; initial creation of a deny-response was outside the failure catch | `OfflineWebView2Host` revokes and stops on unexpected navigation, permission denial errors and any response-building error; a best-effort second 403 response is attempted | Policy tests cover foreign URL, popup/download/frame/permission veto; **native callback error simulation on a real WinUI control NOT RUN** |
| No explicit embedding prohibition via CSP `frame-ancestors` | Offline-host CSP adds `frame-ancestors 'none'`, without modifying the global `WebContentIsolationPolicy` or `connect-src 'none'` | String and HTTP-header assertions |
| Separate Node smoke was after .NET restore/build, so failed SDK setup prevented it from running | Own `ext-st09-webviewer.yml` executes Node mock-DOM smoke immediately after checkout, before setup-dotnet | Actual runner outcome must be read from CI; no local .NET 11 validation available |

**Windows UI owner contract:** Construct `CoreWebView2ControllerOptions` before initializing the control with `ProfileName = session.RequiredProfileName` and `IsInPrivateModeEnabled = true`, using the same generated session object. Never create or reuse a generic profile or an already navigated CoreWebView2. The policy predicate **alone is not an attestation**; `Attach` additionally verifies SDK type + deployed DLL SHA-256 + approved runtime version + explicit approval. The approved SDK hash and Runtime binary digest remain unprovided: leave real launch blocked. InPrivate does not create a process sandbox or eliminate host-side networking by itself.

**Residual risk not solved inside the allowlist:** Browser origin isolation depends on native WebView2 interception and event ordering; if the native 403 assignment fails, a best-effort Stop cannot be claimed to guarantee no network request. A clean Windows x64/ARM64 E2E harness must prove `file:`/`http:`/data/blob denial, browser caching/service-worker behavior, CSP header application, profile isolation, closed-process cleanup, popups, downloads, redirects, permissions and process crashes. The host still is **not registered in WinUI**. A successful portable smoke never enables a ROHD/Flutter viewer or a verification badge.

### Post-merge audit test commands / status

```sh
node --version
node tests/CircuitWeave.Studio.EXT09.WebViewer/ViewerAssets.smoke.cjs
dotnet --info
dotnet restore tests/CircuitWeave.Studio.EXT09.WebViewer/CircuitWeave.Studio.EXT09.WebViewer.csproj
dotnet build tests/CircuitWeave.Studio.EXT09.WebViewer/CircuitWeave.Studio.EXT09.WebViewer.csproj -c Release --no-restore
dotnet run --project tests/CircuitWeave.Studio.EXT09.WebViewer/CircuitWeave.Studio.EXT09.WebViewer.csproj -c Release --no-build --no-restore
```

- In the available execution container: `node --version` = `v22.16.0` (exit 0); `dotnet --info` = command not found (exit 127), hence `restore/build/run` **NOT RUN** (SDK prerequisite absent).
- The Node mock-DOM test and `.NET` console negative tests are committed but **not claimed passing** until the GitHub Actions checks run on the remediation head. JavaScript may be independently checked by a JS runtime; that is not a WebView2 E2E.
- Baseline latest main `studio-net11` run [42921895749](https://github.com/yuriyyak23/CircuitWeave-Studio/actions/runs/42921895749) = **FAILURE**, per-step logs not retrievable through GitHub connector. Do not assign a root cause without logs.
- No real EDA binary, Flutter, netlistsvg or ELK worker is bundled/invoked. OS matrix: portable source policy targets Linux + Windows via CI (pending), real WebView2 Windows x64/ARM64 **NOT RUN**, ROHD Windows/Flutter **BLOCKED**.

### Licensing / supply chain delta

The remediation adds no executable, browser binary, npm package, asset archive or license-bearing dependency. All modified first-party source remains `SPDX-License-Identifier: GPL-3.0-only`. `BundleSha256` will change because the CSP literal changed; its digest is computed from exact packaged asset strings. External binary pins and full third-party NOTICE/SBOM remain blockers, not supplied by a caller echoing a version string.

## Fresh local verification (2026-11-14, Windows)

- `dotnet --info` resolves the repository-pinned SDK exactly: .NET SDK `11.0.100`, MSBuild `18.12.2`, Windows x64; `global.json` has `rollForward: disable`. This is a local toolchain fact, not a committed CI result.
- `dotnet run --project tests\CircuitWeave.Studio.EXT09.WebViewer -c Release` → **PASS, 91 assertions**; output explicitly says real WinUI WebView2 integration **NOT RUN**.
- `dotnet run --project tests\CircuitWeave.Studio.WebContentSecurity.Smoke -c Release` → **PASS, 197 assertions**; sanitizer microbenchmark is not a renderer benchmark.
- `node tests\CircuitWeave.Studio.EXT09.WebViewer\ViewerAssets.smoke.cjs` → **PASS**, static/mock-DOM only, not Chromium.
- A `CircuitWeave Studio` WinUI process was present, but its window was minimized during the interactive check; no native view or WebView2 host was activated. Installed Evergreen runtime directories included `157.0.4341.46` and `157.0.4341.57`; visible WebView2 processes belonged to several applications, and the process inventory did not establish a runtime process attributable to this Studio window. These installed files remain environment observations, not a trusted Studio runtime pin or executable attestation.

This fresh run verifies the portable policy and asset checks only. The later native WPF CoreWebView2 follow-up below supersedes the earlier “native WebView2 NOT RUN” observation, but does not qualify the production WinUI integration or close the release blockers.

## Native CoreWebView2 E2E follow-up (2026-11-14, Windows)

Added `tests/CircuitWeave.Studio.EXT09.WebView2.E2E`, a standalone WPF test host that references the existing offline host and the locally cached, pinned `Microsoft.Web.WebView2` NuGet package `1.0.3719.77`. It is not in the Studio solution, changes no production composition root, and does not alter global `WebContentIsolationPolicy` or CSP. Before creating a browser, it checks the test-loaded Core SDK hash/version and the exact installed Runtime executable version/hash. Runtime test pin: `157.0.4341.57`, SHA-256 `9D3646E6BBCB4F41546179BD47C08A928F2C942B0BE46F5F528F72DAA056739C`. WPF test SDK pin: `1.0.3719.77`, SHA-256 `7C2E9C1E2089705B55E82A3D2CD2F57C4D72774E5C9ED5EEF33D6616FA8184B4`. Both binaries returned a valid Microsoft Authenticode signature on this host. The Studio WinUI output contains another signed `1.0.3719.77` Core DLL with SHA-256 `17CCD9141C486D7A3689ED38D72D3BD8BB0E216B7990FCC76C132DC9102C6320`; the WPF harness did not load that exact assembly.

The harness creates a random temporary user-data directory and session-named InPrivate profile, attaches `OfflineWebView2Host` before navigation, and uses only the reserved local viewer origin. Its browser-process arguments disable background networking and apply `--host-resolver-rules=MAP * ~NOTFOUND`; Chromium documents this rule as failing host resolution rather than sending DNS queries. [Chromium host resolution documentation](https://chromium.googlesource.com/chromium/src/%2B/d4afc97b7/net/dns/README.md). No public domain or port was probed. The E2E passed 18 assertions: native navigation and 200 responses for exactly the approved HTML/JS/CSS resources, SVG rendering, Chromium enforcement of `connect-src 'none'`, actual `WebMessageReceived` selection binding, foreign navigation cancellation/session revocation, and private profile cleanup after browser-process exit. A follow-up process/filesystem check found zero WebView2 processes using the harness profile and zero `cw-ext09-webview2-*` directories.

Reproducible local-only command (the package source is the already populated NuGet package folder, so restore does not contact a network source):

```powershell
$packageSource = Join-Path $env:USERPROFILE '.nuget\packages\microsoft.web.webview2\1.0.3719.77'
dotnet restore tests\CircuitWeave.Studio.EXT09.WebView2.E2E\CircuitWeave.Studio.EXT09.WebView2.E2E.csproj --source $packageSource --ignore-failed-sources
dotnet build tests\CircuitWeave.Studio.EXT09.WebView2.E2E\CircuitWeave.Studio.EXT09.WebView2.E2E.csproj -c Release --no-restore
dotnet run --project tests\CircuitWeave.Studio.EXT09.WebView2.E2E\CircuitWeave.Studio.EXT09.WebView2.E2E.csproj -c Release --no-build --no-restore
```

This is native WPF/CoreWebView2 evidence on one Windows x64 host. It does not verify WinUI control composition, production consent, every redirect/frame/popup/download/permission/process-failure case, full runtime closure, clean-image behavior, CI, or ARM64. The browser-process guard and explicit local runtime pins are test-only; production viewer activation stays **BLOCKED**.

### Pinned native rerun (2026-11-15)

Re-ran the existing WPF/CoreWebView2 harness on the current Windows x64 host
with the pinned .NET SDK `11.0.100`, WebView2 SDK `1.0.3719.77`, and Runtime
`157.0.4341.57`. All 18 assertions passed: runtime/SDK hashes, session-named
InPrivate profile, attach-before-navigation, the three approved local assets,
sanitized SVG rendering, `connect-src 'none'`, exact selection message binding,
foreign top-level navigation cancellation/session revocation, and private
profile-directory cleanup. No non-allowlisted resource response was observed.

This rerun does not extend coverage to iframe, popup, download, permission,
redirect, callback-failure, or process-crash triggers; it also remains WPF-only
and does not qualify production WinUI integration. Keep those cases, WinUI
mounting/consent, full Runtime closure, clean-image, ARM64, and CI as open gates.

### WSL Linux portable recheck (2026-11-14)

With pinned .NET SDK `11.0.100` installed under the WSL user's local data
directory, the EXT09 portable console smoke passed **91 assertions** on Ubuntu
26.04 using `dotnet run --project
tests/CircuitWeave.Studio.EXT09.WebViewer/CircuitWeave.Studio.EXT09.WebViewer.csproj
-c Release --artifacts-path /tmp/cw-ext09-linux-artifacts`. This did not run
the production WinUI/WebView2 integration. The separate WebContentSecurity
smoke passed **197 assertions** on Linux after adding explicit null guards for
the actual WebView source and current snapshot digest; missing values fail
closed. Node is absent in WSL, so the Node asset harness was not run. GitHub CI
remains unqualified because job execution logs are unavailable.
