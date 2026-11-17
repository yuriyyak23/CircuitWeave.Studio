# EXT-02 — bounded Yosys JSON schematic handoff (candidate only)

> **Current reading guide (2026-11-16):** Yosys JSON remains a bounded read-only schematic input. Yosys source execution is **Blocked** pending the separate isolation evidence gate; fixed version inspection does not change that gate.
> Current adoption and pending acceptance: [roadmap](../roadmap/External_Tools_Adoption_2026-11-10.md) and [integration queue](../roadmap/External_Tools_Integration_Queue.md). Dated entries below retain their historical scope.

## Security regression: source execution blocked (2026-11-12)

The prior AppContainer source-stage boundary was too strong a claim. In the
opt-in fixed probe, an HDL `include` of `C:/Windows/win.ini` caused both the
installed built-in `read_verilog` and the `read_slang` plugin to report syntax
errors attributed to that external file. The parsers therefore read at least
this system file outside the selected stage. An error exit is not evidence of
read denial. This observation does not enumerate every accessible file or
establish the behavior of other tool runners.

Studio now fails closed for both single- and multi-file Yosys source actions;
the lower-level Yosys runner independently refuses the structural action even
with an approval. The UI explains the block and can still inspect a separately
selected Yosys JSON. Version-only execution and existing offline readers are
unchanged. The `--blocked` test exercises the real installation through both
services and the approved runner. Earlier successful Yosys source-run records
below are historical and do not describe current availability.

The same test-only probe found that plugin stdin produced `$not` and `$and`
netlists for fixed single-file examples, including a package/packed struct.
It is not enabled in Studio: the outside-read problem, plugin dependency pinning,
resource controls and multi-file/include semantics need a sound solution.
The full `--plugin-probe` remains intentionally failing because staged file
input still fails; this must not be reported as a successful integration.

**LPAC experiment:** Microsoft documents an additional process attribute for
[less privileged AppContainers](https://learn.microsoft.com/en-us/windows/win32/secauthz/implementing-an-appcontainer).
In a test-only launch requesting that attribute, staged `read_verilog` and
plugin stdin succeeded, but an outside `C:/Windows/win.ini` include still
produced a syntax diagnostic naming that system file. The test had not then
verified the child token, so this alone does not prove LPAC behavior. A follow-up
attempt to verify `TokenIsLessPrivilegedAppContainer` before resume returned
Windows error 87 and terminated the test process; LPAC identity is therefore
not established by that query. A later test duplicated each suspended child
token and used Windows `AccessCheck` against a synthetic **in-memory** security
descriptor: the ordinary AppContainer was granted mask `0x6`, and the process
created with opt-out was granted `0x4`. The two bits were respectively granted
to All Application Packages and All Restricted Application Packages; both
descriptors also granted the normal-user check. This differential is consistent
with the opt-out taking effect for the tested descriptor, but is not a documented
general-purpose LPAC identity API or proof about other objects. On the same
opt-out run the selected source was read and an external `win.ini` produced a
syntax diagnostic. Neither token-group list contained either package SID in this
test. No filesystem ACL was modified, and no production launch opts into this
experimental flag. Source actions remain blocked; the opt-out alone is not a
validated filesystem isolation solution.

### Malformed UTF-16 JSON refusal (2026-11-13)

An escaped lone surrogate such as `\uD800` is accepted by
`JsonDocument.Parse`, but `JsonElement.GetString()` throws
`InvalidOperationException` when the recursive Yosys JSON validator decodes it.
The reader now converts that malformed text into
`UnsupportedYosysNetlistException`, which the selected-file UI already handles
as a bounded **Blocked** result. EXT02 regression checks both the direct reader
and schematic handoff paths. The executable smoke passed; this is parser
hardening only and does not enable the blocked RTL source action.

Historical pre-activation state (2026-11-12): `wsl.exe --list --quiet` reported
that WSL was not installed; no Docker, Podman or Windows Sandbox executable was
found by the corresponding command lookup. A read-only DISM feature query
returned error 740 (elevation required), so the optional Windows Sandbox
feature state was **unknown**, not confirmed absent. No operating-system
component or setting was installed or changed. This state was superseded by the
post-reboot WSL research checkpoints below; any WSL/VM production boundary still
needs explicit filesystem, network, process and toolchain isolation evidence.

## Explicit multi-file picker (2026-11-12)

The Yosys panel now reuses Studio's HDL multi-file picker and path validation.
Enter an absolute source root, choose files explicitly and review the editable
order returned by the picker before allowing the structural action. The picker
does not execute a project, script or tool, and rejects outside-root files,
links, aliases and unsafe paths. Yosys's existing action still accepts only
lowercase `.v`, `.sv`, `.vh` and `.svh`; those are checked at selection time.
The shared source cap is 128 and 8 MiB, but the existing fixed-command length,
time, output and frontend restrictions still apply. File selection does not
grant execution permission or imply RTL verification.

The shared path-selection smoke and WinUI build passed locally; the new Yosys
picker button itself was not interactively tested. The existing Yosys structural
reader and `read_verilog` fallback were not replaced.

## Native bit-connectivity map

The map supports selection of a module-local numeric bit. Studio highlights
its rail and lists its port/pin endpoints and matching declared net labels;
aliases beyond the first 20 are counted. Port labels use Yosys vector
`offset`/`upto` to show HDL indices, while cell-pin labels explicitly say
`pin ordinal` and include the cell name. The ordinal is not an HDL source bit
index. A hierarchical cell can open the referenced **module declaration**;
this is not an instance-specific bit mapping, and changing modules clears the
selected bit. A local real two-module Yosys netlist was checked in WinUI: bit
#2 showed two endpoints and one net label, and selecting instance `u` opened the
`leaf` declaration. Tests cover reversed port indexing and repeated pin bits.

The Yosys panel now draws a native WinUI bit-connectivity map for the selected
module, in addition to the existing module/port/net/cell lists. It places each
port bit and cell-pin bit on a labelled row and draws rails for matching numeric
Yosys bit IDs. Constants are shown as text without an invented rail. Crossings
of a row line with another rail are not junctions: only the row's labelled bit
number identifies its rail. Selecting a cell opens its existing pin details.
The layout is not a conventional logic-symbol schematic, does not route or
infer drivers, and does not map bits to HWIR or source identity.

The map refuses more than 24 cells, 32 ports, 384 bit endpoints or 64 numeric
rails rather than silently dropping links. The existing lists remain available
when this limit is exceeded. StructuralOnly / verification NotRun is unchanged.
The EXT02 executable test checks endpoint coverage, fan-out, limits and
cancellation, and checked bit IDs 2/3/4 on real locally generated Yosys AND
JSON. In the Windows UI the map showed all three rails, port/pin labels and
the `$and` cell; selecting the cell showed pins A=2, B=3 and Y=4. This example
is a structural smoke test, not an RTL equivalence check.

## Windows multi-file checkpoint

The panel also accepts a source root, semicolon-separated ordered relative file
list, include directories and literal `NAME=VALUE` defines. A nonempty file list
selects multi-file mode; include headers must be explicitly listed so their
bytes are staged and revalidated. Compilation accepts lowercase `.sv`/`.v`;
`.svh`/`.vh` entries are staged headers. Paths and define values use a
conservative ASCII subset. The shared pinned HDL stage limits the set to 64
files, 1 MiB per file and 8 MiB total; it rejects links, path aliases and
unexpected staging entries. All selected originals and staged bytes are checked
before and after the run; **Recheck source** checks every original again.
The displayed source-context digest includes the ordered files, their hashes,
top, include directories and defines. This is an observation of the selected
context, not a proof of equivalence or an authenticated producer publication.

The real Windows Yosys test exercised two compilation files and an explicitly
selected header in an include directory, a command-line define, parsing the
resulting two-module hierarchy using the existing inspector, rejecting a
changed header and rejecting an unsafe relative path. The Windows UI was also
exercised with the same multi-file, include and define scenario: it displayed
`top` and `leaf`, and **Recheck source** reported STALE after the selected
header changed. More SystemVerilog
constructs, macro formats and project-specific include conventions may be
unsupported; no project-supplied Yosys script or command hook is executed.

## Windows approved one-file Yosys execution

The **Yosys netlist** panel can now check a local installation, then run the
fixed structural action after **Allow once and inspect RTL**. Enter the EXE,
suite `lib` directory, expected version (the checked local version is
`0.70+368`), a standalone `.sv` or `.v` source and a simple top module name.
The click approves a version probe and one structural invocation. Both use the
existing one-use approval bridge and a Windows x64 AppContainer without network
capabilities or child processes. EXE and eight DLL copies are checked against
the captured installation identity. The source is staged read-only and checked
against the original before and after the fixed action; captured stdout is at
most 1 MiB and each action has a 20-second deadline. The bounded existing Yosys
JSON inspector displays the result with source and JSON hashes. Use **Recheck
source** to detect later source changes. This is STRUCTURAL ONLY / NotRun.

The AppData external-tools profile may also carry `yosysRuntime.expectedVersion`.
Studio loads that value into the expected-version field at startup; the local
profile generator defaults it to the primary package's `0.70+368` and accepts
`-YosysVersion` for a different distribution. This is a configuration pin, not
a fresh version probe or launch approval. Older v1 profiles without that field
remain parseable, but startup marks the Suite configuration incomplete and
offers setup guidance; the panel leaves the expected-version field empty.

The original single-file slice accepts a single selected file and fixed `read_verilog`,
`hierarchy`, `proc`, `opt`, `write_json` commands; user scripts and project
configuration are not accepted. Includes outside the stage are not supplied.
Only the DLL set observed in the local distribution is supported. The digest
captures locally selected files rather than authenticating their publisher.
Checks are not handle-relative against a hostile concurrent writer. As with
the slang broker, a crash may leave a temporary directory or profile. The
AppContainer probe is focused evidence, not a complete Windows security audit.

On the real local Yosys, the EXT02 installation harness with `--run` passed
an approved AND netlist, refusal without approval, one-use approval, invalid
HDL, wrong version, cancellation before launch, real-process stdout quota,
and cancellation and timeout after observing a running Yosys process. The
last two checks were repeated after correcting a termination race and confirmed
that the observed process exited. Cleanup can take up to ten seconds after
cancellation. The Windows UI was exercised with the local installation and
displayed the AND module's three ports, three nets and `$and` cell.
It also checks DLL changes, missing files and wrong PE types. Hostile concurrent
source changes were not tested in this checkpoint. The prior notes below describe
earlier checkpoints and are historical where they say Studio cannot run Yosys.

## Windows structural inspection checkpoint

The WinUI **Yosys netlist** panel opens an explicitly selected local
`write_json` file. The user may provide a top module when the JSON does not
identify one. Studio reads at most 4 MiB, checks path components for links,
uses the existing `YosysNetlistInspector`, captures a SHA-256 and rechecks the
file before displaying the result. The panel shows modules, ports, net names,
Yosys bit IDs, cells and the selected cell's pins. Its display is bounded to
100 ports, 100 nets, 200 cells and 32 bits per displayed vector. The user can
recheck the captured source and discard it if it changed. The file is not watched
after the read. The displayed SHA-256 identifies the captured bytes and is not an
independent provenance attestation.

This local reader follows the existing Windows path-checking model and is meant
for a trusted local directory. It does not provide handle-relative protection
against a hostile writer racing the path checks. The existing bounded Yosys JSON
subset and its refusal of unsupported cells, unprocessed logic and oversized
graphs remain in force. The native view carries STRUCTURAL ONLY / NotRun status.
It is a structural browser, without geometric schematic layout or an inferred
mapping to HWIR.

On the local Windows installation, Yosys 0.70+368 generated a JSON netlist from
a small two-input AND module. Its `$and` cell, three ports, net IDs and pin
connections were displayed in Studio. A source change was detected by the
recheck action. The optional command
`dotnet run --project tests/CircuitWeave.Studio.EXT02.Schematic -- <absolute-json-path>`
checks a real generated AND netlist and exercises stale, malformed, oversized,
cancelled and missing input. Yosys itself was run separately in a temporary
directory with the OSS CAD Suite `bin` and `lib` directories in its local
process environment. That was before the approved confined provider described above.

An additional standalone Windows feasibility probe copied the installed Yosys
executable and eight required DLLs into a temporary AppContainer, denied child
processes and network capabilities, and ran a fixed `read_verilog -sv` / `proc`
and `write_json` command against a generated two-input AND source. It exited 0
and produced JSON on stdout. This was a separate prototype, not a Studio tool
provider or a security qualification. A production integration still needs an
explicit approval binding the executable and DLL identities, bounded capture,
cancellation, source staging and negative tests. No project-provided Yosys
script is authorized by this probe.

The **Yosys netlist** panel also offers **Check installation identity**. Enter
absolute paths to `yosys.exe` and the OSS CAD Suite `lib` directory. The check
reads the executable and the eight DLLs observed in the local probe, validates
that they are Windows x64 PE files of the expected EXE/DLL type, and displays
individual SHA-256 hashes and a deterministic set identity. It does not run
Yosys, check its version, authenticate the files, or grant permission. The list
describes this particular observed distribution and is not a guarantee that
other Yosys versions have no additional runtime dependencies. Path checks do
not prevent a malicious concurrent writer from racing the check. No execution
may rely on the snapshot until a confined runner binds approved hashes to the
actual copies it launches.

On the local installation, `dotnet run --project
tests/CircuitWeave.Studio.EXT02.YosysInstallation -- <yosys.exe> <lib-dir>`
passed real-PE capture, repeated comparison, copied-file identity, changed and
missing DLL rejection, wrong PE type/name and cancellation. This checks local
bytes and policy, not tool provenance or RTL correctness.
The updated Windows panel was opened interactively and its identity fields,
check button and NotRun message were observed; entering paths and triggering
the check through the window was not repeated for this checkpoint.

**Status (2026-11-11, post-merge audit):** scoped **offline, read-only JSON handoff + immutable host selection sidecar**. This revision fixes semantic identity, input canonicalization and metadata safety defects observed in merged PR #48. Compilation and test execution remain unqualified wherever .NET runner/SDK is unavailable. No native EDA renderer was run or qualified in this package. Independent smoke/negative CI results must be read from the PR checks; do **not** interpret a green .NET smoke as ROHD/netlistsvg qualification.

**Base:** CircuitWeave-Studio `main` at `0cd294196861c8ca58afab57adacd3f81d2e3956` (merged #42, #43).
**Normative references:** [Studio external-tools roadmap](../roadmap/External_Tools_Adoption_2026-11-10.md), [viewer/security gates](../architecture/external-tools/SECURITY_GATES.md), [external scaffold](../architecture/external-tools/README.md), [CircuitWeave producer plan (READ ONLY)](https://github.com/yuriyyak23/CircuitWeave/blob/main/docs/roadmap/09_External_Tool_Adoption_2026-11-10.md).

## Post-merge correctness/security audit of PR #48

- Audited merged [PR #48](https://github.com/yuriyyak23/CircuitWeave-Studio/pull/48), merge commit `10dfd2294d2d181d4b2e373d737e3debdf1a2f33`, against `main` `bfdee9cb56144db1c0d786f54dcd88991a8eaf49`. Correctness was **NOT proven** by the original PR: GitHub checks failed before runner allocation and no local .NET 11 SDK was available.
- **EXT02-F1 — false HDL bit index (corrected):** `CellPinBit` previously put a pin ordinal into `HdlBitIndex`, so `LookupAsync` could report a fabricated HDL `[0]` on a cell pin. A new `PinBitOrdinal` field preserves the pin ordinal and `HdlBitIndex` is now populated *only* for declared net/port bits. Cell pin lookup returns `BitRange=null`. Repeated pins tied to the same Yosys wire remain separate IDs.
- **EXT02-F2 — SHA case mismatch (corrected):** uppercase 64-hex SHA-256 was accepted during `Prepare` but `package.Request.NetlistDigest` then disagreed with its own lookup digest. The returned request now uses the canonical lowercase SHA-256, and lookup on it is tested.
- **EXT02-F3 — ambiguous/unbounded paths (corrected):** dot and dot-dot instance path components are rejected even when they exist in hostile JSON; all constructed instance paths are limited to 1,024 chars. Empty/whitespace-only path segment names are refused. Exact match against the actual hierarchy is still required.
- **EXT02-F4 — markup/bidi in unindexed JSON (corrected):** creator/attributes could contain JSON-escaped `<svg onload=...>` that was not represented in the candidate selection index but was copied to the downstream viewer. A second **narrow** `Utf8JsonReader` pass over inspector-accepted JSON refuses markup delimiters, control/bidi/surrogate characters in any JSON name/value string, including encoded `\\u003c` forms. No HTML/SVG parser, network transport or second schematic validator has been introduced.
- **EXT02-F5 — missing regression coverage (corrected in source, pending execution):** added reused-module instances, repeated pin-bit connections, true `offset/upto` HDL indices, constant X pins without invented wire IDs, 512-instance expansion overflow, same-request uppercase digest lookup, canonical path refusals, encoded creator SVG injection and bidi metadata.

The namespace salt for `SelectionId` and `SelectionMapDigest` is deliberately advanced from `v1` to `v2`. A `v1` selection-map digest is **not** interchangeable with a `v2` digest; all IDs are ephemeral candidate snapshot identities and must be regenerated, never used as evidence or cached by name.

## The single selected integration mode

**External file handoff**, NOT an embedded SVG renderer or WebView2. The trusted host:
1. Reads an already-approved, snapshot-bound Yosys `write_json` artifact as bytes from its existing secure reader (no new filesystem discovery or workspace shell).
2. Supplies `ExternalSchematicViewRequest` with the expected SHA-256, explicit top, canonical selected instance path (`top/u0`), and a visible-item budget.
3. Calls `BoundedYosysSchematicHandoff.Prepare(bytes, request)`. This copies bytes, checks SHA-256 in fixed time, delegates format admission to the unchanged `YosysNetlistInspector` and constructs immutable selection entries from parsed modules, instantiated cells, nets and bit IDs.
4. On an **actual user export gesture only**, the host provides an approved writable stream and calls `package.CopyToAsync(stream)`, resulting in the **exact original JSON bytes**, suitable for a user's own ROHD Schematic Viewer file picker. The API itself cannot prove the UI gesture; that requirement is enforced by the hosting application. There is deliberately **no** `Process.Start`, implicit PATH lookup, shell, network request, temp file, clipboard export, registered executor, native renderer, or automatic launch.
5. The host can browse `package.Identities` as read-only candidate navigation data and use `LookupAsync` for **host-generated `ext02:...` IDs only**. This is not a ROHD DOM-element map. Returning a ROHD DOM ID from an unaudited web view must **not** be accepted for cross-probing.

There is **no new WinUI panel/command** in the strict allowlist. A user-visible host export action cannot be wired into the workbench from these paths. Until a separately approved host integration is provided, use the API in isolation; do not describe the Studio desktop as having a shipped "Open in ROHD" button.

### Identity contract / trust boundary

- SHA-256 is over the exact original JSON bytes; the immutable sidecar digest additionally binds the selected instance subtree and deterministic selection IDs. Accepted uppercase expected SHA-256 is normalized to lowercase in the returned request; lookup accepts equivalent upper-/lowercase hex without changing the digest identity. Different JSON bytes (even merely reordered properties) intentionally change the snapshot-bound IDs.
- Yosys numeric wire IDs are **module-local**. `YosysBitId` is the inspector's `module:<escaped-name>/bit:<number>`; `YosysNumericBitId` retains the real numeric ID, and `Constant` retains `0/1/x/z`. Net aliases share a numeric bit identity but have distinct netname/selection entries. Reused module declarations expand under distinct instance paths.
- `PortBit` and `NetBit` expose original HDL indexes, respecting `offset` and `upto`; `CellPinBit` retains the inspector's pin direction and exact connected bit **with an independent `PinBitOrdinal` (no fabricated HDL bit index)**. The test fixture observes one real net bit feeding two sinks.
- `SelectionId` = `ext02:` + SHA-256 of the `v2` versioned namespace, exact input digest, identity kind, canonical instance path, pin bit ordinal (where applicable) and Yosys identity tuple. Keys are not evidence, are not renderer-generated, and are not a security token.
- `IExternalSchematicSelectionMap.LookupAsync` checks the exact package digest and only IDs generated by that package. No name-only inference, no automatic source↔HWIR association or external viewer↔Studio event transport.
- Every package reports `StructuralOnly`, `NotRun`, `RendererVersion = null`; `ExternalSchematicViewCandidate` is **candidate artifact metadata only**. A matching name, tool PASS, process exit zero or source attribute never yields Verified.

### Boundaries and fail-closed behavior

| Ingress/operation | Hard bound / refusal |
|---|---|
| Yosys JSON bytes | 1–4 MiB, copied before hashing; bad SHA-256 or malformed JSON refused |
| Yosys structure | existing inspector ceilings: 32 modules, 2048 cells, 4096 nets, 100,000 bit references, 200,000 edges, JSON depth 32, declared cell signatures, no black boxes/unknown cells/recursive hierarchy |
| Visible host-sidecar entries | requested 1–12,000, no silent truncation |
| Hierarchy expansion | at most 512 instantiated modules; selected `top/child` path must resolve exactly; each generated path at most 1024 chars; no `.`/`..` segments or empty names |
| JSON strings and names | after structural admission, a `Utf8JsonReader` token scan refuses `<`, `>`, `&`, control/bidi-format/line-separator and surrogate code units **in all strings including metadata**; generated hierarchy names must be nonblank; these limits conservatively reject some otherwise-legal non-BMP names |
| SVG and arbitrary HTML | **never accepted**. The byte entry point admits only the constrained Yosys JSON format. `<svg onload=...>`, SVG scripts and SVG element IDs are refused/no-op |
| User file/device | only the already-approved destination `Stream` from the trusted host; no paths, shells or downloads are accepted |
| Cancellation | checked before processing and per instantiated module; no renderer runs |

**No sanitized SVG is produced**. SVG injection regression checks prove this mode refuses an SVG payload; they do **not** prove the safety of future netlistsvg output or WebView2 sanitization. Existing [Graphviz SVG sanitizer](../../src/CircuitWeave.Studio.Export/GraphLayouts/SvgDisplaySanitizer.cs) remains owned by Export and unchanged. Embedded viewer work belongs to ST-09; keep current strict `connect-src 'none'` CSP.

## Upstream comparison (decision, not tool qualification)

| Candidate | What exists upstream | Benefits | Security/portability constraints | Decision in EXT-02 |
|---|---|---|---|---|
| [ROHD Schematic Viewer](https://github.com/intel/rohd-schematic-viewer) | Flutter widget/web/VS Code, reads plain Yosys JSON, local browser file picker, hierarchy and net highlighting | Real interactive large hierarchy exploration with on-demand module connectivity; can accept handoff JSON | **Not a .NET/WinUI control**; hosted web is a separately trusted application, ROHD DOM events do not establish Studio identity; audited offline assets/IPC would be required for embedding | **Chosen downstream manual viewer for external file handoff**. No subprocess or browser opened by Studio |
| [netlistsvg](https://github.com/nturley/netlistsvg) + [ELK.js](https://github.com/kieler/elkjs) | `netlistsvg` 1.0.2 CLI emits SVG from Yosys JSON; ELK computes layout | Static file view suitable for a future stringent SVG-only adapter | npm/Node dependency graph, skins/styles/scripts/links/DOCTYPE need dedicated sanitizer and element identity map; SVG can be malicious; no evaluated Windows tool pin | Deferred; NO SVG ingress and NO layout engine implemented |
| [Graphviz](https://graphviz.org/) | Existing Studio `PinnedGraphvizLayoutProvider` handles its own bounded SVG pipeline | Reuses independent verified policy implementation | Graphviz graph is **HWIR graph**, not an automatic Yosys cell graph; source/semantic identities differ | Keep existing component untouched; no second adapter/executor |

ROHD's September 2026 announcement explicitly describes Flutter/web/VS Code and in-browser local Yosys JSON support. Do not represent a hosted web app as a fully isolated Studio WebView2 integration.

## Tool/OS matrix and pinning

| Tool | Local availability / invocation | Linux CI | Windows CI | Version / digest policy |
|---|---|---|---|---|
| .NET SDK | Historical authoring container: not installed; `dotnet --info` unavailable | Historical workflow intent | Historical workflow intent | Historical pin was `11.0.100-rc.2.26504.105`; the current authoritative pin is `global.json` (`11.0.100`, roll-forward disabled). CI execution is not implied. |
| Pure EXT-02 adapter | source-only, no EDA binaries | `dotnet run` smoke | `dotnet run` smoke | source pinned to PR commit; input and map each have SHA-256 |
| Yosys | Historical authoring container: executable absent; **NOT RUN** there | **NOT RUN** at that checkpoint | **NOT RUN** at that checkpoint | See the roadmap and later local checkpoints for the installed version, pin and source-execution gate. |
| ROHD Schematic Viewer (Flutter) | **NOT RUN** | **NOT RUN** | **NOT RUN** | no downloadable/build artifact bundled or approved; native/window/browser qualification is separate |
| netlistsvg / ELK.js | **NOT RUN** | **NOT RUN** | **NOT RUN** | reference only: netlistsvg npm 1.0.2; not installed, hash not pinned, no supply-chain import |
| Graphviz | local `/usr/bin/dot` present, `dot -V` exit 0: `2.42.4 (0)`; SHA-256 `ce7aacafe81c76281b4ba22020b09fd1906b5b286d89f8acd5cc9d3725ece2ba`; **no rendering** | **NOT RUN for EXT-02** | **NOT RUN for EXT-02** | only local discovery/version query; existing pinned Graphviz exporter untouched |

**Historical initial adapter checkpoint:** no third-party binary was executed, packaged or downloaded in that initial implementation. The later Windows provider and its limits are recorded at the top of this document. Artifact SHA-256 is supplied and verified at every `Prepare` invocation, not taken from a `creator` field.

## Tests and reproducible commands

This is an **independent .NET 11 executable regression** (like existing Studio smoke projects), deliberately avoiding a new test SDK package and shared .slnx changes:

```sh
dotnet --info
dotnet restore tests/CircuitWeave.Studio.EXT02.Schematic/CircuitWeave.Studio.EXT02.Schematic.csproj
dotnet build tests/CircuitWeave.Studio.EXT02.Schematic/CircuitWeave.Studio.EXT02.Schematic.csproj --no-restore -c Release
dotnet run --project tests/CircuitWeave.Studio.EXT02.Schematic -c Release --no-build --no-restore
```

`dotnet run` is the actual assertion runner (nonzero exit on an assertion failure), **not `dotnet test`**. The project is not VSTest/xUnit/NUnit; `dotnet test` must not be reported as a successful test count. All C# assertions including negative paths are exercised by `Program.cs`.

Fixtures in source: two-level hierarchy (including **two reused instances**), internal invert, child output, two sink input pins sharing bit #3, aliased nets, multi-bit repeated pin connections (pin ordinal ≠ HDL bit index), `upto/offset` directionality, constant `x` pin, 512-child hierarchy overflow, selected child subtree, stable IDs, uppercase SHA canonical lookup, copied artifact immutability, malformed JSON, forged `VerifiedEvidence`, unknown builtin, encoded `creator` SVG/onload injection, bidi metadata, HTML display name and SVG script rejection, 1024-char hierarchy path and dot-segment refusals, huge JSON, 2049-cell overflow, visible element overflow, noncanonical/wrong selection, stale SHA-256 and cancellation. A 1200-cell shared-net graph records wall clock milliseconds and allocated bytes via `Stopwatch` / `GC.GetTotalAllocatedBytes` without imposing machine-dependent performance thresholds.

**Execution ledger (2026-11-11):** local `command -v dotnet`: exit **1** (SDK missing), `dotnet --info`: exit **127**; `command -v yosys`, `netlistsvg`, `flutter`: each exit **1**. `command -v dot`: exit **0**, `dot -V`: exit **0**, `sha256sum /usr/bin/dot`: exit **0** (above). Local `dotnet restore/build/run/test`: **NOT RUN**, no SDK. **CI attempted but blocked before execution:** [EXT-02 run 42911194689](https://github.com/yuriyyak23/CircuitWeave-Studio/actions/runs/42911194689) `failure` on both ubuntu-latest and windows-latest, each `runner_id=0`, no steps/no logs; [existing S10 run 42911195658](https://github.com/yuriyyak23/CircuitWeave-Studio/actions/runs/42911195658) `failure` before steps; [existing studio-net11 run 42911196998](https://github.com/yuriyyak23/CircuitWeave-Studio/actions/runs/42911196998) `failure` before steps. Exact cause of runner allocation failure **not established**; not a compiler diagnostic, and not PASS. The 1200-cell performance harness exists but **no timing/allocation result was obtained**. No Yosys/ROHD/netlistsvg invocation was made. No claim of visual EDA layout performance.

**2026-11-11 post-merge follow-up note:** current execution container has no `dotnet` (`command -v dotnet` exit **1**; `dotnet --info` exit **127**). `yosys`, `netlistsvg`, `flutter` also have `command -v` exit **1**; `dot -V` exit **0** (2.42.4). Updated tests are **written but NOT RUN** locally; any new PR CI result must be inspected separately. No measured 1200-cell timings or allocations can be claimed without the smoke runner. The inherited draft workflow preserves Linux/Windows attempt coverage and never substitutes `dotnet test` for the executable assertions.

## Threat model / permissions

- **Threats:** hostile `write_json` claiming proof, stale/wrong digest or hierarchy, recursive/huge topology, malicious HTML/SVG/UI labels, alias collapse, forged DOM selection events, non-consented viewer launch, supply-chain script fetch or arbitrary shell.
- **Mitigations:** original bounded inspector, fixed digest check, copied immutable JSON, strict identity scope, hard visible/instance limits, conservative name validation, **JSON-only** output stream, no arbitrary path argument, zero dynamic executables/plugins, no embedded WebView2 origin, unchanged CSP and `NotRun` trust.
- **Remaining risks / blockers:** caller must supply an approved artifact stream and enforce actual export gesture; original Yosys semantics are not independently proven; handoff opens through the *user's* external app and inherits that app's security risks; no live ROHD-to-Studio selection roundtrip; no safe SVG ingestion; actual EDA tool + Windows interactive UI qualification not done.

## Licensing / SPDX / NOTICE / minimal SBOM

- **Own added source:** `SPDX-License-Identifier: GPL-3.0-only` (matches Studio root `LICENSE`); no embedded upstream code or copied assets.
- **Compiled dependencies:** existing `CircuitWeave.Studio.Schematic` → `CircuitWeave.Studio.Contracts`, .NET 11 platform framework. No new NuGet or npm dependencies.
- **Upstream referenced, NOT shipped:** Yosys (ISC, [COPYING](https://github.com/YosysHQ/yosys/blob/main/COPYING)); netlistsvg 1.0.2 (MIT, [package.json](https://github.com/nturley/netlistsvg/blob/master/package.json)); ELK.js (EPL-2.0, [LICENSE.md](https://github.com/kieler/elkjs/blob/master/LICENSE.md)); Graphviz (EPL-2.0, [license](https://graphviz.org/license/)); ROHD Schematic Viewer (license and NOTICE must be checked against an **exact pinned release** before any redistribution).
- **NOTICE:** no third-party implementation code, web assets, executable or npm package is included, so no third-party redistributable notice is incorporated in this scoped PR. A future bundled viewer must attach its full transitive SBOM, notices and exact release artifact digests; do not infer compatibility from a repository name.

## File / scope inventory

Only `src/CircuitWeave.Studio.Schematic/External/BoundedYosysSchematicHandoff.cs`, `tests/CircuitWeave.Studio.EXT02.Schematic/{CircuitWeave.Studio.EXT02.Schematic.csproj,Program.cs}`, `.github/workflows/ext-st02-schematic.yml`, and this document. No existing inspector/Graphviz/provider/WebView2 file changed; no new schema, package, shell runner, renderer, registry, shared solution edit or compiler repository write.

### Inventory-to-Yosys setup (2026-11-12)

After explicit inspection of the OSS CAD Suite `yosys.exe`, the inventory can
transfer its path into the Yosys panel. The library directory and expected
version remain user-entered; no executable hash from this preliminary
observation substitutes for `YosysWindowsInstallation`'s EXE plus eight-DLL
snapshot. Transfer does not execute or approve Yosys. The user must check the
complete installation identity and explicitly authorize the structural run.

WinUI built successfully. The actual Windows Yosys installation harness
passed its confined AND netlist and multi-file/include cases, plus refusals for
missing or changed DLLs, wrong PE/name, missing approval, invalid HDL, stale
header, cancellation, timeout and output quota. The new transfer button was
not interactively exercised in this update; output remains structural-only,
verification NotRun.

### Source change invalidation (2026-11-12)

The Yosys panel now watches the explicitly selected JSON, standalone HDL or
multi-file source set after capture. It installs monitoring before re-reading
the selected bytes, closing the startup gap; selected-file or containing-folder
changes clear the displayed structural snapshot. A watcher error also clears it.
Unrelated file events do not. Monitoring is best-effort OS notification, not a
cryptographic guarantee against hostile concurrent writers: **Recheck source**
remains available and source bytes are still checked around external runs.

The EXT02 schematic checks exercised selected/unrelated changes, stale startup
and cancellation. The real Windows AppContainer Yosys multi-file test produced
a netlist, then changed its selected include and observed automatic
invalidation; the remaining installation/approval/timeout checks also passed.
WinUI built with three existing Reactor warnings; the new UI behaviour was not
interactively exercised in this update. The output remains structural-only.

### Windows UI and root-directory rename (2026-11-12)

The Windows UI loaded a real Yosys-generated JSON netlist; after that selected
file was changed, the panel cleared the snapshot, disabled recheck and showed
STALE. Monitoring now also watches the selected root's parent so a rename or
removal of the watched root itself invalidates the observation. The EXT02
schematic console checks passed with a real directory rename, unrelated file
changes, selected file changes, stale startup and cancellation. OS filesystem
notifications remain best effort; rechecking selected bytes remains necessary.

### Real PULP frontend limitation and error reporting (2026-11-12)

An explicit confined run selected the installed PULP common_cells `cc_pkg.sv`,
`cc_heaviside.sv` and `cc_boxcar.sv`. Yosys 0.70+368 returned exit 1 at
`src/cc_pkg.sv:37`, reporting `syntax error, unexpected TOK_ID`; a separate
controlled invocation on temporary copies produced the same error. Thus this
example was not elaborated and no structural netlist was produced. The same
source set was navigable with slang-server; navigation does not imply Yosys
frontend support. No installed sources were modified.

The approved executor now retains bounded stderr for a nonzero process result;
it does not produce an artifact digest or success status. The Yosys adapter
shows a control-character-sanitized 400-character excerpt and exit code, so
the panel can explain frontend failures without running project-supplied
commands. The ToolProviders smoke verified nonzero stderr preservation with
no artifact success; the real confined PULP probe reported the error above.
The WinUI project built with existing Reactor warnings. UI error display was
not interactively verified in this update.

### Yosys slang plugin feasibility probe (2026-11-12)

The root OSS CAD Suite contains `share/yosys/plugins/slang.so`. In a controlled
local invocation outside AppContainer, `yosys -m slang` and a fixed
`read_slang --top cc_boxcar` script successfully produced JSON for temporary
copies of the three PULP common_cells files. A minimal private binary layout
also needed an empty `share/yosys` directory to initialize the plugin.

A temporary AppContainer prototype captured the EXE, eight DLLs and plugin,
copied and hash-checked them into a restricted directory, and admitted only a
fixed `read_slang` command. It initialized with the minimal share directory,
but reported `Unknown error` opening each selected staged source; the same
relative paths worked outside AppContainer. The underlying access/path cause
is not yet established. The prototype was removed: the production runner
continues to refuse dynamic plugins, and no isolation policy was relaxed.
Real confined baseline Yosys tests passed after restoring the existing runner.
A future implementation must resolve file access within the sandbox, bind all
plugin/runtime dependencies and test malicious inputs, cancellation, stale
files and resource limits before exposing the frontend in Studio. No PULP IP
qualification or equivalence claim is made.

### Slang plugin identity and file-access hypothesis (2026-11-12)

The installed `slang.so` SHA-256 is
`2B1C4FB05B75A964F8C5D2E64405CBF5FF64B89165E0A2B9BBEFFD454BDDCF19`.
An explicit local `yosys -m slang -p slang_version` reports sv-elab revision
`2cfcfbe388b1d8b32e4d31da3449db5bf747c00c` and slang revision
`12.1.0+42710c788`. These are observations, not authorization or publisher
attestation. The upstream [SourceManager at that slang revision](https://github.com/MikePopoloski/slang/blob/42710c788ce76cd08ce2080773e0b8286c428a05/source/text/SourceManager.cpp)
uses `std::filesystem::weakly_canonical` before reading a source file. This
suggests a testable hypothesis: the failing confined frontend may be denied a
path-canonicalization operation even though the stage itself has read ACLs.
That is **not established as the cause** of `Unknown error`; the installed
binary's provenance and precise system-call failure remain unverified.

Next investigation should instrument a purpose-built confined read-only probe
that separately reports canonicalization and direct file read errors for the
same staged paths, while confirming that outside reads and writes remain denied.
Do not add a broad parent-directory ACL or enable the plugin merely on this
hypothesis. Studio's fixed `read_verilog` fallback remains active.

**Nested path probe.** A native MSVC-built fixture, using the slang AppContainer
broker and the same stage restriction helper, successfully opened a selected
`src/probe.sv` via both `CreateFileW` and `std::ifstream`; MSVC
`weakly_canonical` also succeeded. Outside read and staged write were denied,
child creation was blocked and loopback did not connect within one second.
This narrows the hypothesis for that fixture, but the probe uses the MSVC
runtime and slang broker rather than the actual GNU-built Yosys plugin and its
runner. It therefore does not identify or resolve the plugin's failure.
The fixture additionally reproduced the Win32 open flags, file-information
query and read sequence used by [slang's pinned OS::readFile](https://github.com/MikePopoloski/slang/blob/42710c788/source/util/OS.cpp):
all three succeeded for 24 staged bytes. This remains a separate MSVC probe,
not instrumentation of the actual plugin or proof about its path conversion.

**Same-stage Yosys comparison.** An opt-in test-only harness copies and
hash-checks the selected Yosys executable and eight captured DLLs, records the
plugin hash, and launches two fixed scripts in the same capability-free
AppContainer against the same `src/probe.sv`. The built-in `read_verilog`
returned a `$not` netlist; `read_slang` returned `Unknown error` and exit 1.
Using an absolute forward-slash path to the same selected file also failed
with `Unknown error`; this spelling change alone does not fix the fixture.
An additional fixed `src/*.sv` experiment returned `no input files` although
the built-in frontend read `src/probe.sv`. The pinned slang
[glob implementation](https://github.com/MikePopoloski/slang/blob/42710c788/source/text/Glob.cpp)
uses filesystem directory iteration and canonicalization, either of which
could contribute; this observation does not distinguish them or justify
accepting user-provided wildcard patterns in the production runner.
The harness uses internal confinement primitives and is not registered as a
Studio action. This reproducer currently fails intentionally:

```powershell
dotnet run --project tests/CircuitWeave.Studio.EXT02.YosysInstallation -- <yosys.exe> <library-directory> --plugin-probe <slang.so>
```

The result rules out a missing staged file as a sufficient explanation for
this fixture, but does not reveal the GNU plugin's failing system call. The
plugin remains disabled in production.

**Verbose frontend probe (2026-11-12).** The opt-in same-stage harness also
runs the fixed `read_slang` command without Yosys quiet mode. The local run
reported `Executing SLANG frontend` followed by the same `Unknown error`; it
did not expose an OS error code or identify the failing operation. Built-in
`read_verilog` still succeeded. The harness exited 1 as designed for the
unresolved plugin case; no sandbox permissions were broadened.

**Standalone slang comparison (2026-11-12).** The fixed test-only probe also
copies the suite's adjacent `slang.exe` into the same restricted runtime and
runs it in the same AppContainer and working directory. Its `--version`
returned `slang version 12.1.0+42710c788` (exit 0), but processing the same
`src/probe.sv` returned `Unknown error` (exit 1), while Yosys `read_verilog`
still succeeded. This shows the symptom also occurs without Yosys plugin
loading in this fixture; it does not identify the failing operation or prove
the binaries share identical implementation. The optional probe still exits
1 until the plugin works; production configuration is unchanged.

**Confined stdin comparison (2026-11-12).** In the same fixed test harness,
standalone slang received the same small HDL text through stdin with `--top top
-` and completed with exit 0, zero reported errors and warnings. Reading the
staged file by name still failed, as did the plugin; built-in Yosys succeeded.
This narrows the observed failure to the file-input path or its environment,
but does not identify a specific OS call. The probe's optional stdin is limited
to 1024 bytes and is not registered as a Studio action. The normal confined
Yosys positive, negative, cancellation and timeout tests and the scripted
slang-server contract suite passed after this change. No plugin was enabled.

The probe also copied the same HDL directly into the confined working
directory and invoked standalone slang with `probe.sv`. It failed with the same
`Unknown error` (exit 1), while stdin still passed. Thus the `src` nesting
alone does not explain the failure. The exact operation and error remain
unknown; the test exits 1 and the production plugin remains disabled.

The stdin fixture was extended with a staged `probe.svh` and an explicit
`-I .`. In AppContainer, standalone slang reported the include directory as
`Is a directory`, then failed to find the header and its macro (exit 1). The
header was created in the working directory before isolation. This indicates
that stdin alone does not provide a viable include-based multi-file workaround;
the message still does not reveal the underlying failing system call. The
probe uses fixed test inputs only and does not alter production permissions.

An explicit control run outside AppContainer used the installed `slang.exe`,
the same `--top top -I . -` arguments and equivalent temporary stdin/header
contents. It completed with exit 0 and no errors or warnings. The AppContainer
run failed, so the include command and fixture are valid in that control
environment. This comparison does not isolate which difference in confinement
or process environment causes the failure, and is not a security test.

### Netlist name filter (2026-11-12)

The WinUI structural netlist view now filters nets by name and cells by name
or type, case-insensitively, before applying the existing 100-net/200-cell
display limits. Matching counts are shown. This changes only presentation;
the bit-connectivity view and unqualified structural status are unchanged.
WinUI built and the EXT02 schematic suite passed; the filter has not yet been
interactively exercised against a large netlist.

### Explicit ordered HDL list (2026-11-12)

The Yosys panel can import the same user-selected plain UTF-8 path list as the
slang panel: one relative HDL file per nonempty line, preserving order. The
shared bounded reader refuses paths outside the source root, links, aliases,
flags, nested lists, comments and variable expansion. The Yosys action also
requires lowercase HDL extensions. Import only fills the editable selection;
it does not launch a process or infer includes, defines or the top module.
The normal approved run captures and rechecks the source set independently.
Results remain structural-only and unqualified. The new panel action has not
been interactively verified. The installed Yosys passed a confined multi-file
run using an imported list, selected include and define; changing the selected
header invalidated the observation. The same run checked refusal of missing
approval, invalid HDL and unsafe source paths, plus cancellation and deadline.

For a completed multi-file observation, the panel also displays the captured
top, include directories and literal defines next to the ordered per-file hashes
and source-context identity. A real Yosys run using the imported list produced
the same snapshot identity as an independently staged slang context with the
same files and settings; changing the order or a define changed that identity.
Identity covers the captured selection and configuration only: it does not
establish equivalent parsing, elaboration, netlists or hardware behavior. The
new context display has not been interactively verified.

The multi-file Yosys action now copies the caller's file list, include list and
defines before validation and before asynchronous work. An integration test
mutated all three caller-owned collections after starting an approved run; the
installed confined Yosys completed against the original captured context. This
prevents later caller mutation from changing the command after validation; it
does not make concurrent mutation during the initial copy an atomic operation.
The existing source-byte checks and one-use approval remain required.

The selected-bit connectivity panel now counts all matching net aliases while
allocating only the first 20 labels for display. A synthetic 60-alias check
covered total count, bounded preview and offset/upto bit naming; the existing
EXT02 schematic suite passed. This does not expand the geometric layout limits
or qualify a structural result; the changed display was not interactively tested.

The netlist panel now offers a module-local numeric bit lookup independent of
the geometric layout limits. It counts matching port and cell-pin occurrences
and net aliases, showing at most 100 endpoints and 20 labels. Cell pin indexes
are ordinals, port and net indexes use the stored offset/upto metadata; bit IDs
must not be interpreted across modules. A schematic fixture fan-out check and
the EXT02 suite passed. This UI lookup has not been interactively verified and
remains structural-only, not an equivalence result.
The lookup was also exercised on real multi-file Yosys output, identifying a
top-level port and its cell-pin connection. A synthetic 125-cell module verified
that textual lookup works when the geometry cap rejects the layout and that
only the requested endpoint preview is materialized. Neither is an interactive
WinUI check or an RTL equivalence test.
The text bit lookup is now cleared when switching modules, selecting a module
declaration, changing the selected input or invalidating a netlist, so the same
numeric ID is not silently reused in a different module. This UI behavior has
not been interactively verified.

## Windows path hardening (2026-11-13)

The explicit Yosys JSON file reader rejects Windows alternate-data-stream paths
before opening them. The shared approved-tool path validator likewise refuses
stream syntax for executable and working paths. The EXT02 and ToolProviders
tests exercise refusal and retain a positive normal-file read. This does not
make the reader handle-based or eliminate concurrent path replacement races.

The direct Yosys inspector also rejects control, formatting and line-separator
characters in schematic identifiers before native display and lookup. Tests
cover directional controls, newline and a supplementary format character,
and retain ordinary Unicode names. This is display-identity hardening, not a
claim about tool output provenance or HTML rendering.

The Yosys panel's installation hint now states that inspecting the installation
does not enable source execution, and points to loading an existing JSON
netlist. A successful passive identity inspection reports source execution as
Blocked and version as NotRun. WinUI compiled locally; this wording change has
not been interactively checked.

### Post-reboot Yosys source-action refusal (2026-11-13)

The local installation harness was rerun with the primary ExTool Yosys and
library directory using `--blocked`. Its executable/eight-DLL identity matched
`5FE1B81D9D17E88223D2B23CFC9791471717B23B6C1D0D063428999B49DCBEA8`; an
explicitly approved source action returned Blocked before HDL execution.
Changed/missing DLL, wrong PE type, wrong executable name and cancellation
negative checks passed. No Yosys source compilation ran and the source-action
gate remains blocked pending an independently qualified boundary.

Separate Linux research probe: Ubuntu WSL Yosys 0.52 parsed a staged two-file
SystemVerilog hierarchy inside bubblewrap and rejected an include symlink to an
outside-stage header. The Ubuntu binary is not the pinned Windows tool, was not
added to the primary installation report, and was not run by Studio. This
single positive/negative pair does not qualify the Yosys source boundary; see
[EXT01 WSL probe record](EXT01_Lsp.md#wsl-yosys-include-denial-control-2026-11-13).

The Windows `--blocked` harness now also submits explicitly approved `-s`,
`-m`, `-c`, `-y` and inline `plugin` command variants through the production
runner. All five were refused before process launch, alongside the normal
direct source-action refusal. The runner accepts only its bounded structural
`-p` command shape, so project scripts/plugins are not part of this action.
This does not audit every Yosys plugin ABI or prove process containment; the
source gate remains blocked.

### AppContainer input-tree lease wiring (2026-11-13)

Both `YosysStructuralRun` and `YosysMultiFileRun` now pass a stage manifest
through the shared approved executor. The one-file manifest pins the bytes
read into the stage; the multifile manifest comes from `SlangSourceStage`'s
selected workspace text and generated stage configuration. The Yosys broker
requires this host-created manifest for **both** `-V` and structural actions,
leases the stage while the child runs, and also leases its copied executable
and eight fixed runtime DLLs. Source/structural execution remains blocked before
launch while `YosysExecutionPolicy` is false.

The local `--blocked` harness passed with the current primary installation.
The approved real `yosys -V` version action ran through the install and stage
leases and reported `0.70+368`; all nine copied/pinned install files total
68,427,547 bytes (65.26 MiB), so the executable/dependency tree uses its
separate 512 MiB ceiling while HDL input trees retain the 16 MiB ceiling. The
same harness confirmed the approved source action and injected script/plugin/
Tcl/Python/inline-hook actions are blocked. This run did not read/compile HDL
or exercise the structural stage lease with Yosys; the generic synthetic
AppContainer probe separately verifies stage lease behavior. The direct
approved structural refusal now carries a correct source manifest, proving the
manifest reaches the production Yosys runner before its source gate refuses
execution. No source gate is lifted by this result.

Reproduction (paths are read from the current per-user profile):

```powershell
$profilePath = Join-Path $env:LOCALAPPDATA 'CircuitWeaveStudio\external-tools.local.json'
$profile = Get-Content -Raw $profilePath | ConvertFrom-Json
$yosys = $profile.tools | Where-Object id -eq 'oss-cad-suite'
dotnet run --project tests\CircuitWeave.Studio.EXT02.YosysInstallation -c Release --no-restore -- `
  $yosys.executable $profile.yosysRuntime.libraryDirectory --blocked
```

The command passed installation identity, changed/missing DLL, PE/name,
cancellation and source-action refusal checks, plus the leased real version
launch. Build emitted one existing CA1416 warning. No project HDL was run.

**Fresh profile/pin verification (2026-11-14).** The current startup profile loaded with 5 pins, four execution-limit entries, 12 installation declarations and four downloader metadata records. `ToolProviders.Smoke --validate-profile` confirmed the configured Yosys executable and all eight required DLL hashes match the profile. The exact profile executable then passed the `--blocked` matrix and two pinned `-V` launches (`0.70+368`) through fresh install-tree and invocation-private source leases; source and hook actions remained blocked. This rechecks local identity/version only; it does not close the ambient outside-read boundary or establish Yosys source isolation.

### Pinned Yosys ambient ACL counterexample (2026-11-14)

Added an opt-in `--outside-include-probe` that copies the exact profile-pinned Yosys executable and eight fixed DLLs into a private research tree, verifies every copied SHA-256, then runs only a fixed `read_verilog -sv ...; hierarchy; proc; opt; write_json` action. A separate synthetic header directory/file grants `ALL APPLICATION PACKAGES` (`S-1-15-2-1`) `ReadAndExecute`, and the probe verifies the directory and file ACEs. The real Yosys AppContainer first consumed an in-stage include and emitted the expected `$not` cell. The profile-pinned host control consumed the exact outside include and emitted the same marker; the pinned AppContainer Yosys then did likewise with exit 0. This confirms an outside-source read by the real consumer under an ambient AAP grant.

The probe reports `CONFIRMED BOUNDARY FAILURE` and exits 2 for this observation. The explicit outside fixture is a unique sibling Temp tree, independent of the private stage; the AppContainer process remains under the shared bounded Job Object. Post-run inspection found no matching probe directories or Yosys process. This probe does not enable the production runner: `YosysExecutionPolicy.IsSourceExecutionEnabled` remains false, direct source sessions refuse before launch, and `--blocked` remains required for production behavior. AppContainer and selected-stage ACL leases do not deny all external includes. Source execution remains **Blocked** until a stronger boundary and a complete independent matrix exist. Paired pinned Slang reproduction: [EXT01](EXT01_Lsp.md).

Reproduction against the profile-pinned Yosys executable and its eight DLLs (exit code 2 is the expected confirmed-boundary-failure signal):

```powershell
$profile = Get-Content -Raw (Join-Path $env:LOCALAPPDATA 'CircuitWeaveStudio\external-tools.local.json') | ConvertFrom-Json
$yosys = $profile.tools | Where-Object id -eq 'oss-cad-suite'
dotnet run --project tests\CircuitWeave.Studio.EXT02.YosysInstallation\CircuitWeave.Studio.EXT02.YosysInstallation.csproj -c Release --no-restore -- $yosys.executable $profile.yosysRuntime.libraryDirectory --outside-include-probe
```

# WSL Linux portable rerun (2026-11-14)

Using the locally installed pinned .NET SDK `11.0.100` on Ubuntu 26.04:

```sh
dotnet run --project tests/CircuitWeave.Studio.EXT02.Schematic/CircuitWeave.Studio.EXT02.Schematic.csproj -c Release --artifacts-path /tmp/cw-ext02-linux-artifacts
```

The portable smoke passed, including bounded graph geometry/selection,
multi-instance and fan-out handling, hostile JSON/SVG, stale snapshot and
cancelled watcher startup. The 1,200-cell benchmark reported 325,614 JSON
bytes and 230.43 ms in this WSL run; this is a single measurement, not a
performance qualification. No EDA program ran; native WinUI rendering and
production proof status are not established by this test.

## WinUI path and denial UX follow-up (2026-11-14)

Static review of `YosysNetlistPanel` found blank-path calls could reach
`Trim()` in installation identity, path-list import, and JSON load actions.
Those operations now reject missing paths before starting and the associated
buttons reflect their input requirements. Permission-denial `SecurityException`
failures now produce blocked status text in the relevant read/inspection
handlers. The source execution button remains disabled. These changes were
compile-verified in the active WinUI Release build; no interactive WinUI
click-through was performed. Track click-through of blank and denied path
states, including picker-denial feedback, as UX debt.

## Fixed Yosys script-hook sentinel controls (2026-11-14)

The `--blocked` harness now pairs the `-s` hook refusal with bounded controls
against the exact current profile-pinned Yosys installation. It first
revalidates the captured executable+eight-DLL identity, copies only those nine
pinned files into a new harness-owned Temp directory, and verifies each copied
SHA-256. The copy reports actual version `0.70+368`. In that Temp directory,
the host positive control runs only this fixed harness-owned source and script:

```systemverilog
module top(input a, output y); assign y = ~a; endmodule
```

```yosys
read_verilog -sv input.sv
hierarchy -top top
proc
write_json hook-marker.json
```

Exact positive-control argv is `yosys.exe -Q -T -q -s hook.ys`; the tool must
create a bounded JSON marker containing the synthetic `top` module. The
one-use-approved registered runner then receives the identical `-s hook.ys`
operation and stage manifest. It must return `Blocked` before child launch,
with no captured process output. Two separate negative assertions cover both
marker creation (file remains absent) and marker overwrite (a sentinel remains
byte-for-byte identical). The host probe uses a 10-second version deadline,
20-second script deadline, 64 KiB stdout/stderr caps, and a 1 MiB marker cap.
Cleanup accepts only the exact fixture file names, refuses reparse/unknown
entries, and deletes only those verified files and the nonrecursive owned
Temp root.

Focused Windows command (SDK `11.0.100`):

```powershell
$profile = Get-Content -Raw (Join-Path $env:LOCALAPPDATA 'CircuitWeaveStudio\external-tools.local.json') | ConvertFrom-Json
$yosys = $profile.tools | Where-Object id -eq 'oss-cad-suite'
dotnet run --project tests\CircuitWeave.Studio.EXT02.YosysInstallation\CircuitWeave.Studio.EXT02.YosysInstallation.csproj -c Release --no-restore -- $yosys.executable $profile.yosysRuntime.libraryDirectory --blocked
```

Exit **0**. New output:

```text
PASS exact pinned Yosys 0.70+368 executed the fixed Temp .ys control and created hook-marker.json
PASS identical approved -s argv refused prelaunch: marker creation and sentinel overwrite both absent
```

The same run passed the existing pinned version lease, source refusal,
script/plugin/Tcl/Python injection refusals, installation identity, changed or
missing DLL, PE/name, and cancellation cases. Build retained one existing
CA1416 warning at `Program.cs`; no Studio source gate was changed. This tests
the direct script-hook admission control only. It does not qualify source
filesystem isolation, startup config/index/plugin discovery, or enable any
project-provided script or HDL execution.
