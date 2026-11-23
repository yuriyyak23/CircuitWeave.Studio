# S17 trust boundary and integration contract

This is an opt-in portable .NET 11 tool bridge, **not** a project-file plugin loader.

* Trusted host code constructs an `ApprovedToolRegistry` with absolute, canonical installation and working roots, literal executable path, version declaration, SHA-256 pin, fixed environment, action ID, permission ID and exact argument vector. The registry never loads profiles from `studio.project.json`, traces, source maps or provider metadata. No downloader or script interpreter exists.
* The host keeps `ApprovedToolBridge.ApprovalGate` inaccessible to project/snapshot readers. The UI must call `ApproveOnce(request, actionId, permission)` **only directly inside a user-confirmed action handler**; a passive load/refresh calls only the `IStudioToolExecutor` adapter and gets `Blocked`. One approval expires in 60 seconds, is bound to the exact request and is consumed once, before filesystem checks. A new explicit approval can replace an expired grant without triggering a dummy execution.
* The executor checks absolute roots, symlinks/reparse points, trusted working directory containment, binary header and SHA-256 against actual bytes, then calls an injected `IToolProcessRunner`. The production runner uses an absolute native binary, `UseShellExecute=false`, `ArgumentList`, no inherited environment, redirected stdin/stdout/stderr, bounded captured output and cancellation/timeout process-tree kill. A single execution deadline covers executable hashing, command execution and output hashing, and post-cancellation cleanup is limited to an additional 2-second best-effort grace. No subprocess is started for pin mismatch or unauthorized invocation.
* A fixed-name output file is optional; it must not already exist (including a dangling symlink), must not be a link, must not exceed the action's file size limit, and is SHA-256 hashed. A 25 ms best-effort watchdog cancels tools whose output artifact grows over the size cap; the post-run size check is still mandatory. Without an output file, the digest is over complete captured stdout. Truncated output never gets an artifact digest; nonzero exit and missing output block the result.
* A receipt states `CompletedUnqualified`, `Blocked`, `Cancelled`, `TimedOut`, `OutputLimitExceeded` or `ProcessFailed`. **No status provides Golden↔RTL equivalence, proof authority or `VerifiedEvidence`**. Execution success and byte-level output integrity are not semantic validation. Unsafe SVG/HTML must still pass a separate content-security layer.

## Explicitly open limits / integration tasks

The bridge also exposes an explicitly marked duplex action for an LSP session. Its
approval is consumed once, its paths and executable digest are checked by the same
registry, and the session receives a shared deadline and cancellation token. A host
must inject an `IConfinedDuplexToolRunner` that provides OS confinement and owns
process termination and bounded stderr. There is no default duplex runner. The
WinUI definition action explicitly supplies `WindowsSlangAppContainerRunner`.
It creates a unique capability-free AppContainer, copies and rechecks the pinned
executable, restricts the temporary stage to read-only access, restricts child
process creation and bounds stdio. The current Windows integration tests and their
limits are recorded in `docs/implementation/EXT01_Lsp.md`. A mock runner
demonstrates the contract only. `SlangDefinitionSession` connects the
approved streams to the existing snapshot-bound LSP client and publishes locations
only after a successful unqualified receipt with the expected executable digest.

For Slang, a bounded exact-manifest lease is now derived from pinned workspace
memory and held on the stage and copied server tree for both one-shot and
persistent sessions. For Yosys, one-file and multi-file structural actions use
the same lease contract, and the copied EXE/eight fixed DLL tree is held under a
separate 512 MiB cap. The real pinned Yosys `-V` action passed through the
install lease; structural source gates remain blocked and this is not a source
isolation qualification. See `docs/implementation/EXT02_Schematic.md`.

This portable library checks file paths and hashes immediately before `Process.Start`, but cannot atomically execute by already-verified filesystem handle: an attacker with **write access to trusted installation or working roots** can exploit a TOCTOU race. Roots must have ACLs excluding untrusted writers, or a future OS-specific broker must use handle-based policies.

`Process.Kill(entireProcessTree: true)` is best-effort. The Windows `ToolProviders.Smoke` now uses the production runner and approval bridge with a controlled one-level child fixture; cancellation terminated both the launched fixture and its child in that scenario. This does not prove containment of detached/breakaway processes, arbitrary descendant trees, or races with process creation. Production deployment requiring hostile native executables needs a hardened Windows Job Object / Linux sandbox broker; neither is claimed here. The output watchdog is sampling-based: a tool can transiently exceed the file size threshold between checks or write large quantities to other paths. A hard per-process disk quota requires an OS-specific broker/sandbox. Kernel operations such as blocked filesystem opens and synchronous process creation also cannot be guaranteed to obey the managed deadline.

The pinned version is trusted administrative configuration, not a separately executed `--version` probe or signed package attestation. Native shared-library dependencies are not recursively pinned. Exact literal argv templates are intentionally restrictive; parameterized input/output file policy and integration with graph/netlist workflows are deferred to integration I02/I03 after merge. Producer live progress/cancellation IPC is external dependency **CW-STUDIO-08** and is not implemented in Studio S17.

## Gates

`dotnet restore CircuitWeave.Studio.Core.slnx`

`dotnet build CircuitWeave.Studio.Core.slnx --no-restore -c Release`

`dotnet run --project tests/CircuitWeave.Studio.Smoke -c Release`

`dotnet run --project tests/CircuitWeave.Studio.ToolProviders.Smoke -c Release`

The unique S17 GitHub workflow runs these on Linux and Windows without Graphviz/Yosys/Node and without WinUI binaries. No `*.slnx`, shared contracts, shared workflow or roadmap files are modified by S17.
