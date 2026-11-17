# EXT01 — bounded slang-server LSP projection

> **Current reading guide (2026-11-16):** Slang source execution is **Blocked** pending the separate isolation evidence gate. Fixed pinned version inspection is available through Tool Center; dated experiments below are not a production boundary.
> Current adoption and pending acceptance: [roadmap](../roadmap/External_Tools_Adoption_2026-11-10.md) and [integration queue](../roadmap/External_Tools_Integration_Queue.md). Dated entries below retain their historical scope.

## Current multi-file checkpoint (2026-11-12)

**Restricted-token investigation.** The explicitly invoked test
`dotnet run --project tests/CircuitWeave.Studio.EXT01.Lsp -- --restricted-token-probe`
creates a fresh restricting SID, grants it read access to one temporary file,
and uses `WindowsIdentity.RunImpersonated` with `CreateRestrictedToken`. On this
machine the granted file was readable; a second ordinary temporary file,
`Windows\\win.ini` and `System32\\ntdll.dll` were not. No existing file ACL
was changed. This confirms only those impersonated file-access observations;
it does not test process creation, AppContainer composition, desktop,
network, or LSP. In particular, the ntdll denial makes loader access a material
open question. The next experiment must establish a minimally sufficient
runtime access policy without granting arbitrary readable files, and test the
actual launched server and its children before considering any production change.
See Microsoft's [restricted token access-check model](https://learn.microsoft.com/en-us/windows/win32/secauthz/restricted-tokens).
Production source sessions remain blocked.

An additional explicitly invoked process probe uses a SHA-256-checked copy of
the selected `slang-server.exe` in its temporary directory and grants the fresh
restricting SID read/execute access to that copy only. On this machine
`CreateProcessAsUser` succeeded but `slang-server --version` exited with
`0xC0000022` (access denied). The probe does not identify the denied object;
the impersonation observation about `ntdll.dll` alone is not proof of the cause.
It does not combine the token with AppContainer or test server functionality.
The installed executable and system ACLs are unchanged. Reproduce by supplying
the explicit executable and its independently obtained SHA-256:
`dotnet run --project tests/CircuitWeave.Studio.EXT01.Lsp -- --restricted-token-process-probe <slang-server.exe> <sha256>`.
Success of process creation or a zero exit code would still not prove isolation.

The same probe now also calls `NtOpenSection` for the Windows object
`\\KnownDlls\\ntdll.dll`, requesting section read and execute. On this machine
the normal token returned `0x00000000`, while the restricted token returned
`0xC0000022`. This identifies a concrete runtime object inaccessible to that
experimental token, without changing its ACL. It does not prove which object
caused the child process to exit or establish a supported way to grant access;
`NtOpenSection` and the object namespace are implementation-specific diagnostic
details, not a production API contract. A future design must address runtime
objects without globally modifying their ACLs or relaxing arbitrary file access.

On this machine the section DACL includes `S-1-5-12` (`RESTRICTED`), while the
inspected `win.ini` DACL does not. An opt-in variant adds that SID alongside
the fresh stage SID to the restricting list:
`dotnet run --project tests/CircuitWeave.Studio.EXT01.Lsp -- --restricted-token-code-probe <slang-server.exe> <sha256>`.
The restricted token then opened the KnownDll section, while the ordinary
temporary file, `win.ini` and the on-disk `ntdll.dll` remained unreadable in
the impersonation test. The copied server still failed at startup with
`0xC0000142` (DLL initialization failure). The failed initialization was not
traced to a specific object. This single-machine observation does not establish
that `S-1-5-12` excludes other sensitive files or provides a safe policy.
No production launch behavior changed.

The process probe additionally records Windows debug image events. With the
`RESTRICTED` SID on this machine it observed the process image event followed
by exit `0xC0000142`, without a separate DLL-load event or debug exception.
This narrows the observed sequence but does not prove why initialization failed
or that no DLL was mapped before debug notifications. The diagnostic waits for
process termination before cleaning up the copied executable. Debugging is
test-only and does not change the production isolation boundary.

As a control, `--restricted-token-control-probe <slang-server.exe> <sha256>`
uses the ordinary process token with the same copied executable and debugger:
the server exited zero and emitted separate DLL-load events, including ntdll,
kernel32 and user32. In the restricted-SID variant, individual impersonated
opens of the KnownDll sections for ntdll, kernel32, kernelbase, user32,
advapi32 and ucrtbase all succeeded, yet startup still failed before any
separate load event was observed. Thus the checked section opens alone are not
sufficient for initialization; no particular failing dependency is identified.
The control is a version invocation, not a source-analysis or isolation test.

The follow-up access probe grants the experimental SID listing/traversal on its
own temporary root (no inheritance to the ordinary test file). Listing that
root succeeds while listing Windows and System32 fails. Under impersonation,
opening three inspected HKLM keys — Session Manager, KnownDLLs, and the Windows
current-version configuration key — also failed, although ordinary-token opens
succeeded. The child still exited `0xC0000142` after the temporary directory
grant. These observations identify additional inaccessible resources, not the
cause of the initialization failure or an exhaustive registry assessment. No
system directory or registry ACL was modified.

An additional opt-in `--restricted-token-privileges-probe <slang-server.exe>
<sha256>` creates the same restricting SID list without the
`DISABLE_MAX_PRIVILEGE` flag. On this machine the checked outside-file and
registry accesses remained denied, and the child still exited `0xC0000142`.
This comparison does not enumerate effective privileges, establish their
safety, or prove the startup failure is unrelated to privilege handling. It is
not a proposed production configuration.

The opt-in `--restricted-token-interactive-probe <slang-server.exe> <sha256>`
also adds `S-1-5-4` (`INTERACTIVE`) to the restricting SID list. On this machine
the checked outside files and registry keys remained inaccessible and the copied
server still exited `0xC0000142`. This does not establish the desktop or window
station access actually granted to the child, nor does it demonstrate safety of
that SID across other resources. It is not used by the production broker.

The standard `--restricted-token-code-probe` now attempts to open `WinSta0`
with enumerate/read-attributes rights and the current station's `Default`
desktop with read-objects/create-window/write-objects rights while impersonating
the restricted token. Both opens succeeded on this machine, as did their
ordinary-token controls; the child still exited `0xC0000142`. This checks only
those requested access masks on those named objects; it does not prove all GUI
or CSRSS operations needed by a new process will succeed. No object ACL or
process window station was changed.

For a negative control, `--restricted-token-users-probe <slang-server.exe>
<sha256>` additionally places `BUILTIN\\Users` (`S-1-5-32-545`) in the
restricting list. On this machine this restored impersonated reads of `win.ini`
and `ntdll.dll`, listings of Windows/System32 and opens of the three checked
registry keys. The child emitted debug load events for ntdll, kernel32 and
KernelBase, but still exited `0xC0000142`. This variant demonstrably breaks the
required outside-file boundary even though it advances the observed startup
sequence; it is a diagnostic negative control and must not enable production.

The separate `--restricted-token-system-control <where.exe> <sha256>` check
copies the explicitly supplied Windows `where.exe`, grants the same stage SID
read/execute, and invokes its help option under the stage-plus-RESTRICTED token.
On this machine it also exited `0xC0000142` before a separate DLL-load event.
This shows the failure is not unique to slang-server in this setup; it does not
identify the shared failing resource or establish anything about every Windows
binary. The test uses a hash-checked temporary copy and changes no system ACL.

## Experimental Windows sandbox API assessment

Microsoft documents an [experimental Create Process in Sandbox API](https://learn.microsoft.com/en-us/windows/win32/secauthz/createprocessinsandbox)
with AppContainer, Bound File System read-only paths and optional Win32k
restrictions. On this machine `System32\\processmodel.dll` version
`10.0.26100.9818` exists and exports `Experimental_CreateProcessInSandbox`;
this was checked by loading the system DLL and querying the export, without
calling it or launching a child. Export presence alone says nothing about
policy enforcement, compatibility or availability on other Windows versions.

The documented API is experimental, requires a compiled `SandboxSpec.fbs`
FlatBuffer, has no publicly available API header, and explicitly rejects
inherited handles. The existing LSP bridge needs two-way stdio handles, so this
API cannot be substituted directly without a separately designed, bounded IPC
mechanism. Its AppContainer-based filesystem claims also need the same real
outside-file adversarial test as the current broker; they must not be assumed
to close the observed `win.ini` gap. It remains a research candidate, not an
enabled backend or a reason to remove the production block.

**MXC SDK candidate.** Microsoft's [MXC repository](https://github.com/microsoft/mxc)
and [Microsoft.Mxc.Sdk 1.0.1](https://www.nuget.org/packages/Microsoft.Mxc.Sdk/1.0.1)
describe a .NET API exposing separate stdin/stdout/stderr streams and multiple
containment backends. An isolated temporary .NET 11 project restored the package
and called discovery only; on this machine it reported supported, with
`ProcessContainer` tier `BaseContainer` and `IsolationSession` available.
This is advisory discovery, not a successful sandbox launch, LSP test, security
assessment, package approval or integration. MXC is not referenced by Studio.
Next: build an explicit opt-in test outside production, pin package/native
identity, verify exact backend and reject fallback/warnings, then test actual
duplex LSP, system and user outside-file reads, network, hooks, cancellation,
output limits and child termination. A zero exit code or API availability alone
cannot unblock slang-server.

**Upstream status correction (13 Nov 2026).** The schema behind the former
MXC SBOX implementation is available in the tagged [MXC v0.8.0 source](https://raw.githubusercontent.com/microsoft/mxc/v0.8.0/external/windows-sdk/BaseContainerSpecification.fbs),
including its historical `least_privilege` field. It is not the current MXC
contract: [upstream PR #1182](https://github.com/microsoft/mxc/pull/1182)
removed SBOX in favor of PSEC and deleted the SBOX schema/bindings. Accordingly,
the SDK 1.0.1 discovery and launch observations below are historical observations
of that installed package/runtime combination; they do not establish what a
current PSEC backend enforces. The host's `processmodel.dll` export observation
above is separate and was discovery-only. Neither result supersedes the observed
outside-file read or unblocks the source-session gate. Any future probe must pin
the exact SDK/native runtime and discovered backend, then repeat independent
outside-file, alias, hook, process-tree and network negatives before it can be
considered for production.

An explicit temporary-project launch then selected `Containment.ProcessContainer`,
copied the installed `slang-server.exe` into a fresh temporary directory,
supplied that directory as read-only, requested network ingress/egress denial,
and invoked `--version` with a 10-second timeout and an explicit environment.
MXC first rejected an empty environment because `SYSTEMROOT` and `LOCALAPPDATA`
were absent. After supplying them, `SpawnAsync` returned no warnings but the
child exited `0xC0000142`, with empty stdout/stderr and no timeout. The temporary
copy was removed. This did not reach LSP, verify filesystem or network denial,
or establish which backend was actually enforced. No Studio package reference or
production launch policy was changed. Further work must diagnose startup and
verify enforcement, not silently fall back to an unconfined process.

The next temporary experiment set `Ui.Disable = false` and requested
`ProcessContainerUiIsolation.Desktop`, retaining the requested network denial
and read-only temporary directory. The copied server then returned version
`0.3.1+2ad996f` with exit zero and no reported warnings. In a separate test its
stdio stream returned an LSP initialize response after a staged HDL source
included `C:/Windows/win.ini`; no `win.ini` URI appeared in the bounded observed
output before the process ended or was stopped. A clean-source control also
returned initialize. Both runs reported `0xC0000005` after the harness called
Kill; the experiment does not distinguish termination effects from an earlier
failure, nor does absence of a URI prove that the file was inaccessible or
indexing completed. The raw ad hoc harness did not validate a complete LSP
dialogue or actual backend isolation, and its temporary files are not a
production adapter. The relaxed UI setting itself requires a security review.
Source sessions remain blocked pending a controlled positive include, direct
outside-read checks, lifecycle attribution and full LSP/navigation tests.

**MXC outside-read negative result.** An explicitly built local copy of the
existing `AppContainerProbe.cpp`, instrumented in a temporary directory to
report the actual `CreateFileA` error, ran with the same requested
ProcessContainer/read-only/network-deny/desktop policy. It reported
`outside_open_error=0` for `C:\\Windows\\win.ini`: the file opened successfully.
The selected staged source also opened, stage write returned access denied,
and the loopback attempt did not establish a connection. `child=0` does not
prove child creation was blocked; the fixture only reports success for one
specific blocking error. The process exited zero and MXC reported no warnings.
This is a decisive failure of the desired outside-file boundary for this tested
configuration, not a conclusion about every MXC backend or possible policy.
The binary was built from a temporary instrumented copy using local MSVC; no
external installation or system ACL was changed. Do not use this configuration
to enable LSP in Studio.

**Explicit deny-path follow-up.** On this host the same MXC test, with an
additional `DeniedPaths` entry, denied `win.ini` both when the entry named that
file and when it named `C:\\` (Win32 error 5), while the explicitly allowed
staged source remained readable. With `C:\\` denied, another explicitly
created outside temporary file was denied while the host could read it; that
file was also denied without this extra rule, so it is not evidence of the
rule's effect. Under the same root-deny policy the copied real server returned
its version with exit zero and no MXC warnings. This is an experiment on one
volume, not a complete allowlist: other drives, UNC/device paths, aliases,
reparse points, changes to volumes and actual LSP includes remain untested.
In the root-deny fixture `network=0` is inconclusive because its current code
does not distinguish WSA initialization failure from a successful connection;
`child=0` remains inconclusive. Network denial, process-tree confinement and
UI isolation must be independently checked. No production configuration was
enabled.

**Other-volume escape, 2026-11-13.** This machine has fixed `C:\\` and `D:\\`
volumes. With only `C:\\` in MXC `DeniedPaths`, the native fixture successfully
opened the pre-existing `D:\\Windows\\win.ini` (`outside_open_error=0`); only
the open result was observed, not file contents in the sandbox. With both
volume roots denied, the same open returned access denied (5), while the
explicitly selected stage remained readable. The existing C-only research
runner is therefore demonstrably **not** a full filesystem boundary on this
host, despite successful navigation and a blocked C: include. The test did not
change the pre-existing file or its ACL. A failed preliminary attempt to create
a temporary marker at the D: root returned access denied and created no file.
Dynamically mounted volumes, UNC/device paths, aliases and race-free policy
construction remain unaddressed; do not enable production execution.

With both local drive roots denied, the same Win32 fixture also received access
denied for `D:\\Windows\\win.ini` through `\\?\\D:\\...` and through this
host's `\\?\\Volume{...}\\...` name. As a control, the volume-GUID path opened
successfully when only `C:\\` was denied. These tests did not expose file
contents and support path-alias enforcement for those two names on this host
only; they do not cover alternate namespaces, UNC, reparse traversal, dynamic
mounts or policy races.

**Winsock fixture clarification.** A temporary instrumented fixture separated
`WSAStartup` and socket creation. With the experimental `C:\\` root deny
(with or without `D:\\`), `WSAStartup` returned 0 but socket creation failed
with Winsock error 10106; the old `network=0` was therefore not evidence of a
successful connection. With no root deny, socket creation returned success and
the fixture reported that its loopback connection did not complete. These
observations do not prove enforcement of a network policy: the root-deny case
may fail because a provider cannot initialize, and the fixture does not provide
complete transport/error attribution. No network permission is enabled by the
production code.

**Child-process negative result.** A locally instrumented temporary copy of
`AppContainerProbe.cpp` attempted `CreateProcessA` on a preselected copy of
`slang-server.exe --version` inside the same explicitly read-only stage. With
the tested MXC root-deny and desktop policy, `CreateProcessA` succeeded
(`child_started=1`, error 0); the fixture immediately terminated that child.
No server process remained in the subsequent local process listing. This shows
the tested policy does not prevent child creation. It does not establish what
permissions the child inherited or whether tree termination is reliable. The
temporary fixture used only synthetic inputs; the installed binary and system
ACLs were unchanged. Project-controlled hooks must remain disabled and this
runner cannot be promoted to production without a validated child-process gate.

An experimental native launcher fixture now starts a fixed `payload.exe` with
Windows `PROC_THREAD_ATTRIBUTE_CHILD_PROCESS_POLICY` set to
`PROCESS_CREATION_CHILD_PROCESS_RESTRICTED`, then waits for it. Inside the tested
MXC ProcessContainer, launcher and child creation succeeded, but the payload
exited `0xC0000142` before reporting its checks. The same result occurred with
and without the additional root-deny path. A separately compiled temporary
control with policy value zero ran the same payload to completion, and that
payload successfully created its own child. This suggests the restriction affects
startup in this configuration, but does not establish the cause or prove that
the child-creation gate works when a payload initializes. The launcher is an
opt-in test fixture, not integrated or approved for production; it does not
solve output bounds, process-tree lifetime or policy attestation. Microsoft's
[attribute documentation](https://learn.microsoft.com/en-us/windows/win32/api/processthreadsapi/nf-processthreadsapi-updateprocthreadattribute)
also notes that this mitigation depends on the surrounding sandbox preventing
access to powerful process handles.

The launcher fixture was then run with a temporary copy of the actual
`slang-server.exe` as `payload.exe --version`. With the child-process policy
set, the launcher reported that the payload was created, but it exited
`0xC0000142` with no version output. A separately compiled control with policy
zero returned `slang-server version 0.3.1+2ad996f` and exit zero. This was
under the tested ProcessContainer configuration without the additional
`C:\\` deny, so it does not rely on that deny rule as the explanation. It is
a version-only comparison and does not establish the internal failing API or
prove behavior under other MXC backends/Windows versions.

**Nested Job Object experiment.** A separate `JobPolicyLauncher.cpp` fixture
creates a payload suspended, sets a Job Object to one active process with
kill-on-close, assigns the suspended payload and only then resumes it. Under
the tested MXC ProcessContainer with `C:\\` denied, a real copied
`slang-server --version` returned version and exit zero. An instrumented native
payload then attempted to start an explicitly staged executable; creation
failed with Win32 error 1816 and the payload exited zero. The same fixture had
previously started the child without the nested job. This is a useful local
control for one process limit; it does not establish escape resistance against
job breakaway, handle abuse, arbitrary descendants, launcher failure, concurrent
volume changes, output quotas or LSP session lifecycle. The launcher is a test
fixture, not a production component; source sessions remain blocked pending a
full threat review and tests.

The Job Object fixture now accepts only fixed `--version` or `--lsp` modes and
locates `payload.exe` next to its own executable, allowing the source stage to
remain separate. With `--lsp`, a temporary MXC runner, Studio's approved bridge
and the real server, the synthetic two-file query returned `leaf.sv:1:8` as
`CompletedUnqualified`. In a separate watchdog experiment, the harness observed
one `payload.exe`, killed the launcher and then observed that PID no longer
running. This supports the tested kill-on-close path, but does not establish
all descendant/handle cases, protect against PID reuse, verify hostile inputs,
or test every cancellation phase. The launcher and MXC runner remain research
only; no production source execution is enabled.

The opt-in MXC probe also accepts an explicitly supplied, hash-pinned compiled
`JobPolicyLauncher.exe` and its SHA-256 as third and fourth arguments. Its
research runner copies and rehashes both launcher and server before starting
the launcher in `--lsp` mode. Both include/navigation cases, approval refusal,
and cancellation of the observed MXC root PID passed on this machine. In this
mode the root PID belongs to the launcher; that assertion by itself does not
observe the payload PID or prove job-tree cleanup. The earlier separate manual
watchdog observation above remains narrower evidence. This mode is still not a
production runner and has no release packaging or native binary provenance.

The cancellation case now also reads a test-only payload PID marker from the
launcher, opens a process handle before cancellation and checks that the same
payload process has exited after the runner stops. The real-server probe passed
for both launcher and observed payload on this machine. This removes PID reuse
ambiguity for the observed payload, but does not prove every descendant, crash,
timeout or breakaway case; the marker and runner remain test-only.

The research runner now counts cumulative stdout bytes against the approved
action's per-stream output limit and uses that same limit for stderr. A scripted
memory-stream test covers the exact stdout boundary, overflow and refusal of
further reads after overflow; the real server navigation cases still pass. This
does not yet exercise a real flooding child, concurrent reads, or prove process
cleanup after a quota violation. It is not production resource containment.

An optional six-argument invocation of the MXC probe now also accepts an
explicitly compiled and hash-pinned `OutputFlood.cpp` fixture. With a 4096-byte
stdout limit, the real child exceeded the cumulative quota; the approved
executor returned `Blocked`, and a handle opened before the overflow confirmed
that the observed payload had exited after cleanup. This passed with the nested
job launcher on the local machine. It does not test concurrent reads, stderr
flooding, every descendant or all cancellation races. This remains test-only.

The real-tool probe now also changes a selected source after a successful
navigation, grants a new one-use approval and retries against the old snapshot.
It observed `Blocked`, no location and no additional MXC runner invocation.
This verifies that specific stale-source case, not atomic filesystem snapshots
or protection against every race. The C:-only research policy remains known
to permit access on D: as described below.

The real MXC + job harness also passes a deliberately invalid selected
`top.sv` and requires a server error mapped to that file, explicitly marked as
not having a confirmed document version; cross-file definition still returns
the selected `leaf.sv`. This is an observed diagnostic on one synthetic input,
not complete diagnostics, semantic equivalence or RTL verification.
The same real-server harness deliberately configures an incorrect LSP server
version and verifies that, after the approved runner starts, the session returns
`Blocked` without navigation locations. The executable SHA-256 is checked
separately before launch; neither check attests semantic correctness.
The MXC + job harness also explicitly requests references from the selected
`leaf.sv` declaration and verifies a mapped reference in `top.sv`; the real
server returned that cross-file reference on this machine. This remains a
synthetic, unqualified observation within the known-incomplete C-only policy.

A temporary variant of the native fixture requested
`CREATE_BREAKAWAY_FROM_JOB` when starting the explicitly staged child. On this
machine `CreateProcessA` failed with Win32 error 5 both with the nested job
launcher and in the otherwise identical direct MXC run. Thus this particular
breakaway attempt did not succeed, but the control shows the result cannot be
attributed specifically to the nested job. Other escape mechanisms, job
hierarchy behavior and inherited handles remain unqualified. No production
launch was enabled.

**Real multifile client under root deny.** A temporary .NET test used Studio's
`SlangSourceStage`, `SlangDefinitionSession`, approval bridge and LSP client,
with a test-only MXC duplex runner and two synthetic files. Both the staged
sources and the copied server directory were explicitly read-only allowed;
`C:\\` was denied. The real server rejected `initialize` with
`current_path(const path&): unknown error` for the staged directory, and the
bridge returned `Blocked` with no locations. Adding MXC `EnumeratePaths` for
the stage's ancestor directories did not change this result. Thus the prior
successful `--version` plus fixture reads do **not** establish usable LSP
under this policy. The precise failing filesystem operation is not yet known;
no security or functionality claim is made for the test runner. MXC was not
added to Studio and the source-session block stays in place.

An instrumented MSVC fixture under the same `C:\\` deny policy successfully
got and set its current directory without a trailing separator, but setting the
same directory with one trailing backslash returned Win32 error 5. This is
consistent with the path shown in the server's initialization error, but it
does not prove the server uses the same implementation. A temporary experiment
removing the trailing slash from the LSP wire `rootUri` did not produce a
navigation result: the test harness remained live beyond its expected deadline
and was interrupted; no `slang-server.exe` remained afterwards. The temporary
production-source edit was reverted. The cause of the hang and cancellation
behavior must be fixed before interpreting another test, and the production
session remains blocked.

A follow-up test temporarily removed the trailing slash from only the LSP wire
`rootUri` and added an independent seven-second watchdog to the ad hoc MXC
runner. The real server then returned a successful `initialize` response and a
response to a later synchronization request, but the navigation session did
not finish before the watchdog. The runner killed the child and reported timeout;
no definition was returned. This suggests the separator affects initialization
in this particular policy, but does not establish why a later step stalls or
that cancellation and child cleanup are production-safe. The wire change was
again reverted; the temporary harness is not a production runner.

The follow-up runner drained stderr concurrently; the prior test had left that
pipe unread, causing backpressure from the server's diagnostic logging. With
that drain and a separator-free wire `rootUri`, the real server indexed the two
synthetic files and the existing `SlangDefinitionSession` returned
`leaf.sv:1:8` as `CompletedUnqualified`. This was an explicit temporary test
with MXC root deny, not hardware verification or proof of confinement. Studio's
LSP initialize request now omits the trailing slash on the wire while retaining
the original pinned `RootUri` for approved-root identity checks. A scripted
bridge regression checks that wire representation. Source launches remain
blocked: other paths, hooks, network, child processes, cancellation, MXC native
identity and backend enforcement have not been qualified. The ad hoc runner's
unbounded logging drain is not suitable for production.

Two further real-server tests used the same experimental root-deny policy and
Studio navigation service. With an absolute `include` of `C:/Windows/win.ini`,
the observed versionless diagnostic was `'C:/Windows/win.ini': unknown error`;
navigation still returned the separately selected `leaf.sv:1:8`. In the
positive control, an explicitly staged `defs.svh` was included instead: no
diagnostics were observed and the same cross-file definition was returned.
Both sessions were `CompletedUnqualified`. This supports refusal of that one
outside include while selected files work; it does not establish complete
diagnostics, prove other paths denied, or qualify the MXC runner. The observed
message is not a Windows access code and should not be generalized to all
outside reads. Production remains blocked.

The two synthetic cases are now reproducible in the separate opt-in
`tests/CircuitWeave.Studio.EXT01.MxcProbe` project. Run
`dotnet run --project tests/CircuitWeave.Studio.EXT01.MxcProbe -- <slang-server.exe> <sha256>`
on Windows with MXC 1.0.1 available. It verifies the supplied binary hash,
uses the existing approval bridge and confines its fixed synthetic inputs to a
temporary stage. Both cases passed on this machine; an incorrect hash was
refused before launch. Its bounded stderr drain and watchdog are research code,
not an approved production runner; timeout, cancellation, output quota, backend
identity, child and alternate-path isolation still need dedicated negative tests.
The project is not a Studio runtime dependency and production remains blocked.
The opt-in harness now explicitly checks that missing approval returns Blocked
without invoking its MXC runner before each synthetic case. A proposed in-flight
cancellation test was not retained: its initial async callback form caused the
local C# compiler to stop making observable progress, so that build was
interrupted and the test removed. A clean build and both existing real-tool
cases then passed. This is not a cancellation test; process-tree cleanup under
cancellation remains unverified.

The cancellation test was subsequently rewritten in a separate class with a
non-async callback, avoiding the observed compiler stall. The opt-in harness
waited until an approved real-server callback began, cancelled the request,
received `Cancelled`, and observed that the launched server PID was no longer
running. The project built with zero warnings and the real-tool harness passed.
This tests that one process in one cancellation scenario, not descendant cleanup,
PID reuse handling or cancellation during every phase. Those remain open.

The scripted multifile staging regression now places a project-controlled
`.slang/server.json` with a command hook and an outside index directory beside
two selected HDL files. The generated stage uses its own empty command hook,
empty builds and `.` index, and refuses selection of the project configuration.
This is a staging and configuration test only: it does not launch slang-server,
test all of its configuration discovery, or establish filesystem confinement.
The production source-session block below remains in force.

**Security block — outside-file investigation.** Following the Yosys AppContainer finding, an
opt-in real-server probe selected one synthetic source with an absolute
`include` outside its stage. With `C:/Windows/win.ini`, session startup was
refused because the server sent an unpinned URI; the client did not expose a
location. A subsequent test-only tap of the real LSP byte stream established
that the server published nonempty diagnostics whose URI was exactly
`C:/Windows/win.ini`. Thus the server processed an outside-stage system file
before Studio refused its response; the tap did not print file contents.
Both persistent and one-shot production slang-server sessions are now blocked
at the confined runner, including after approval. The persistent service and
panel also surface the reason. Version-only probes, snapshot preparation and
offline fallback remain available. `--slang-blocked` checks the real configured
binary and both entry points without launching the server. The prior
`--slang-uri-probe` observation was made before this block; it now hits the
production guard and must not be reported as a current successful probe.
With a temporary marker header under `C:/Users/Public` using its default ACL,
the probe did not observe the conditional definition; this cannot distinguish
read denial from incomplete indexing. No ACL was changed. The old native
outside-read test applied only to its particular protected test path and is not
proof that all system or otherwise accessible files are denied. Explicit
approval, immutable selected files and rejection of unpinned URIs do not prove
filesystem confinement; broader investigation remains open. Earlier successful
live sessions in this document are historical, not current availability.

Changing the query file or position now clears the old navigation result and
excerpt without discarding observed diagnostics for the same source snapshot.
The session still revalidates the snapshot before queries; diagnostics can be
incomplete or unversioned. Session buttons are split into shorter rows. The
WinUI project builds and the existing LSP harness and real confined selected-
include smoke pass. In a Windows UI check with two temporary source files and
the installed server, Refresh all selected files showed a syntax error marked
as having no document version; editing the query column retained that finding,
and Session definition returned `leaf.sv:1:8`. The session was then stopped.
This focused check does not establish complete diagnostics or RTL correctness.

The Verible format preview now indicates whether formatter output exactly
matches the captured source text. The real formatter test covered both changed
input and a second already-formatted input; no original source is rewritten by
the adapter. Equality is a text observation, not semantic equivalence or RTL
verification. The new UI indicator has not been interactively tested.
The common text-preview truncation now avoids splitting UTF-16 surrogate pairs;
the workbench smoke covered a pair crossing the truncation boundary. This does
not increase formatter output limits or change captured bytes.
The formatter panel also offers **Recheck formatting source** without running
the tool again. It compares the selected source with the captured digest and
clears the preview on mismatch or access failure. The real formatter smoke
checks the underlying current/stale comparison; this UI action has not been
interactively verified and watcher notifications remain best effort.

The Verible lint panel can show a bounded source excerpt for an observed
diagnostic. It rechecks the selected file against the lint source hash and
validates UTF-16 line/column before display; a changed file invalidates the
result. The installed Verible returned a diagnostic on a UTF-8 source and the
excerpt check passed; a wrong hash and an invalid coordinate were refused.
The button has not been interactively tested. This remains an unqualified
single-file diagnostic, not RTL verification or a producer source map.
The real-tool smoke now also checks a focused position in a long source line,
refusal of a coordinate inside a UTF-16 surrogate pair, cancellation and refusal
after source mutation. These tests do not exercise the WinUI button itself.
The lint panel also provides **Recheck lint source**, which compares the
selected file with the captured lint digest and clears findings and excerpt on
failure. Watcher events remain best effort; this button does not run Verible.
The source revalidation was exercised by the real-tool smoke, while this UI
control has not been interactively tested.

The common source staging code now freezes caller-owned file, include and
define collections before validation and asynchronous reads. A regression
mutates all three collections after staging starts and verifies the staged
context remains the original selection; the real confined slang include test
also passed. Concurrent mutation during the initial copy is not an atomic
filesystem or collection snapshot. The existing byte revalidation remains in
force, and this does not grant permission to execute a tool.

Persistent diagnostic observations now carry a monotonically increasing
session-local sequence. The panel applies both push updates and query results
only if their sequence is newer than the last displayed one; a delayed older
callback therefore cannot replace newer observations. The sequence resets for a
new session and does not represent an LSP document version, completeness or a
proof of correctness. Existing snapshot revalidation still applies. The WinUI
ordering path has not been interactively tested.
The session-local ordering gate also has a scripted regression for delayed,
duplicate and invalid sequence numbers and a fresh session reset. A subsequent
attempt to exercise the panel in a separate test window could not confirm the
UI path: its captured surface remained black and the panel did not appear after
the attempted click. This does not establish the cause or prove a UI pass.

In an active session, a diagnostic with a mapped location offers **Use as
query position**. Studio revalidates the snapshot and reads a bounded source
excerpt before filling the query fields; the subsequent navigation request
revalidates again. A real confined-server test mapped a diagnostic in the
second selected file to its pinned source excerpt. The button itself has not
been interactively tested; diagnostics without server document versions remain
explicitly marked and all observations remain unqualified.

An active snapshot session now offers **Refresh all selected files**, without
requiring a query position. It requests document symbols sequentially for every
selected file and returns diagnostics observed by the time those responses are
processed. Existing per-message deadlines, session lifetime, cumulative output
bounds, cancellation and snapshot checks remain in force; a large set can hit
those bounds. Further push diagnostics may arrive afterwards, so this is not
proof of complete analysis or clean HDL. In a real Windows AppContainer session,
the installed server reported diagnostics in two separately invalid selected
files. The new button has not been interactively tested.

The panel can import an explicitly selected local UTF-8 plain path list. Each
nonempty line must be a literal portable HDL path relative to the chosen source
root; list order is preserved. The list is limited to 64 KiB and 128 files.
Flags, comments, nested filelists, variable expansion, absolute or escaping
paths, duplicates and unavailable files are refused. This intentionally is not
an implementation of the slang or FuseSoC filelist formats. Import does not
run a tool, copy include directories or grant execution; the list is only a
selection and the normal stage checks the source bytes again on launch.
Concurrent filesystem mutation is not an atomic snapshot. The import control
has not been interactively checked. A real confined-server test imported the
list, resolved a conditional cross-file definition using a selected header,
and observed session invalidation when that header changed.

**Check selected snapshot without launching** validates the selected files,
include directory names, top and defines using the same staging rules as a
session and shows the ordered snapshot digest and file count. It creates and
removes a temporary stage but does not execute a tool or grant permission.
The check does not resolve include dependencies or prove that every required
header was selected. The stage is recreated and sources rechecked when a
session is explicitly started; the earlier digest is an observation, not a
launch authorization or an atomic filesystem guarantee. The button has not
yet been checked interactively.

The existing Windows AppContainer session already provides explicitly approved,
bounded multi-file definition and reference requests, observed diagnostics,
selected headers and immutable snapshot revalidation. After selecting files,
the picker now fills an empty query-file field with the first selected `.sv` or
`.v` file; an existing query-file choice is preserved. Picker order still needs
manual review and no process is launched by selection. This small UI change
has not been interactively verified.

The installed 0.3.1+2ad996f server passed the confined persistent-session smoke
and the selected-include regression, including changed-source invalidation.
This is not complete diagnostics, an editing session, or RTL verification.

## Verible lint confinement (2026-11-12)

The installed lint and formatter were each run on a temporary file containing
an absolute `include` of `C:/Windows/win.ini`, then on an otherwise identical
file naming a missing `C:/Windows/zzz.ini`. Lint produced the same diagnostic
signatures (zero in this fixture); formatter previews matched after substituting
the path. The unmodified source files remained the selected inputs. These are
observed outputs, **not proof that no external file was opened**. Upstream
[Verible lint documentation](https://github.com/chipsalliance/verible/blob/master/verible/verilog/tools/lint/README.md)
describes isolated, unpreprocessed single-file analysis, but does not attest the
local executable or establish a filesystem security boundary. The real lint
and format smokes passed; no claim is made about arbitrary HDL or all tool I/O.

The one-file lint action now uses a Windows x64 capability-free AppContainer
instead of the prior non-sandboxed process runner. The existing approval bridge
allows only the fixed version and lint arguments; the private executable copy is
checked against the approved SHA-256 and the selected stage is read-only. No
fallback runs an unsandboxed lint process if confinement is unavailable.
The locally installed lint binary passed syntax, Unicode location, style and
clean-input checks. A native probe through this runner was denied outside read,
stage write and child creation, and did not establish loopback within a second;
an explicitly granted autofix action was refused. Scripted cancellation,
deadline and stale-source checks passed. These checks are focused evidence,
not a full security audit or RTL verification. The lint panel has not been
interactively retested after this change. Lint results are now monitored for
selected-source changes and rechecked when monitoring starts; watcher events
remain best effort rather than a defense against hostile races. The isolated lint and formatter share
the same confinement helper, but each retains its own fixed action allowlist.

## Verible formatting preview (2026-11-12)

The **HDL diagnostics** panel now also offers an explicit formatting preview.
Enter an absolute `verible-verilog-format.exe` path and its executable SHA-256,
the expected Verible version and the selected local UTF-8 `.sv` source. The
optional **Inspect formatter next to lint** action reads the conventional
sibling executable, computes its SHA-256 and fills these two fields. It does
not run the executable, check its version, authenticate its publisher or grant
permission. Missing or invalid paths produce a blocked diagnostic; the user
may still enter a different formatter path and pin manually. The
**Allow once and preview formatting** button authorizes a version check and a
fixed formatter invocation (`--inplace=false --failsafe_success=false`) on a
temporary copy. The panel displays at most 16,384 characters of the result and
the captured source digest; the source itself is never rewritten. Source size is
limited to 256 KiB, stdout/stderr to 1 MiB each and each process to ten seconds.
The existing bounded process executor launches a verified private executable
copy in a capability-free Windows x64 AppContainer with a read-only stage and
blocked child creation; failure to establish confinement blocks the run.
Source and staged bytes are rechecked before returning a result;
the panel uses the existing best-effort file monitor to clear a stale preview.
No project JSON can start the process, and a hash is not publisher attestation.

On this Windows x64 installation, the selected formatter reported
`v0.0-4298-g085eef05`, executable SHA-256
`D8A01A12969DD75ADEFD7302430466C829BDE055878A6C3A0ADCB1941FDD8613`.
These are local observations, not embedded defaults or permission to run it.
The real formatter smoke passed formatting with unchanged input, invalid HDL,
missing binary, wrong digest/version and no consent. Scripted runner checks
covered cancellation, timeout and source mutation; no UI interaction was
verified for this new button. Formatting is unqualified and is not RTL proof.
The local sibling inspection matched the actual formatter path and digest;
relative and missing candidates were refused. The new inspect button has not
been interactively verified.

A native opt-in probe through the formatter runner received access denied for
outside reads and stage writes, child creation was blocked, and loopback did
not connect within one second. A separately granted `--inplace=true` action was
also refused by the runner; the executor reports its invalid-data rejection as
Blocked. This is focused evidence, not a full Windows
security audit. Binary copies and AppContainer profiles are temporary; an
abrupt application or system crash may leave cleanup work.
The same native fixture was exercised through the formatter runner with a
waiting process and a 32 KiB output flood: the bridge returned TimedOut,
Cancelled and OutputLimitExceeded for the corresponding requests. These are
controlled fixture observations; the test does not independently trace the
exact instant the process was terminated.

```powershell
dotnet run --project tests/CircuitWeave.Studio.EXT01.Lsp -- --verible-format <formatter.exe> <version> <exe-sha256>
```

## Confined multi-query snapshot session

While the approved snapshot session is active, a `FileSystemWatcher` observes
the selected source paths and their containing directories. A change, deletion
or rename of a selected source (or a watcher error) invalidates the session,
terminates the server and clears displayed locations and diagnostics; a new
session requires another explicit approval. Events for unrelated files do not
invalidate it. The watcher is installed before a fresh full source/stage check,
and every navigation request still checks bytes before and after the LSP call.
Notifications are best-effort operating-system signals, not a race-free
filesystem snapshot: missed events, hard links and hostile concurrent writers
remain reasons to recheck; **Recheck snapshot** stays available.

On Windows, the real-server test exercised automatic invalidation after source
change and rename, ignored an unrelated file, and checked that queries after
invalidation are refused. In the Studio window, changing the selected `leaf.sv`
after a successful query automatically displayed STALE, cleared the location
and closed the server without pressing Recheck. A watcher buffer-overflow/error
was not induced in this test; the error handler is designed to fail closed.

**HDL definitions** now also offers **Allow and start session**. This explicit
action checks the pinned executable/version, stages the selected ordered source
set and starts one capability-free Windows x64 AppContainer session through the
existing one-use bridge. **Session definition** and **Session references** reuse
that process; each operation checks all original and staged source bytes before
and after the LSP call. **Recheck snapshot** checks them without navigation;
**Stop session** terminates the process and releases the stage. The session has
a two-minute maximum lifetime, a 10-second per-wire deadline and cumulative
112 MiB stdin, 8 MiB stdout and 1 MiB stderr limits. Cancellation, source mismatch or a protocol error
ends the session; reopening requires a new user action.

The separate explicit version check now also runs in a fresh capability-free
AppContainer using a hash-checked private executable copy and read-only stage;
there is no unsandboxed version fallback. A native fixture through this runner
was denied outside read, stage write and child creation, and did not establish
loopback within one second; other arguments were rejected. These are focused
checks, not a complete security audit. The actual installed server passed this
check and the 86-file PULP navigation test after the change.

This is a persistent *immutable snapshot*, not an editing session: change a
file and start a fresh session. Watcher notifications reduce the time that an
already displayed observation remains visible after a change, but **Recheck
snapshot** and per-query byte checks remain necessary. Validated push diagnostics
can also reach the persistent panel while idle through a bounded channel;
**Refresh observed diagnostics** can prompt further observations.
unversioned findings are marked and an empty list does not certify clean HDL.
Version/identity, containment and results remain UNQUALIFIED / verification
NotRun. The slang AppContainer runner now terminates the process before
disposing pending synchronous pipe reads when a callback fails, avoiding a
shutdown hang observed in the first stale-source regression.

The real-server EXT01 test reused one process for definition and references,
then changed a source and observed a blocked, terminated session. It also
checked refusal without consent, explicit stop and a short real-process session
deadline. In the Windows UI the two queries returned `leaf.sv:1:8` and the
cross-file reference; rechecking after changing `leaf.sv` showed STALE and
closed the server. This is not RTL verification or complete diagnostic delivery.

**Windows AppContainer checkpoint.** The WinUI **HDL definitions** action now
performs a one-shot cross-file definition or reference query with an explicitly selected
slang-server executable, version, SHA-256, source root, file list, top and
source position. A click authorizes the version probe and one LSP session.
The version probe uses the existing bounded one-shot executor with a dedicated
Windows AppContainer runner. The LSP process
uses a fresh Windows AppContainer identity without network capabilities, a
restricted child-process policy, a private copy of the pinned executable,
read-only staged input and bounded stdio. The process token and package SID are
checked before the suspended process resumes. The stage and original source bytes
are checked before and after the query. Results are unqualified.

On this Windows x64 machine, the installed slang-server 0.3.1+2ad996f returned
`leaf.sv:1:8` for a query in a separate `top.sv`, and returned a reference in
`top.sv`, both in the integration harness and in the Studio window. A syntax
error and warnings were displayed with an explicit missing document version marker.
A compiled native probe received access denied
when reading a private file outside the stage and writing into the stage.
Creating a child returned `ERROR_CHILD_PROCESS_BLOCKED`. A connection to a
listening loopback socket did not establish within one second. Cancellation and
timeout were exercised with the real broker. These focused checks do not certify
all possible Windows isolation paths or third-party DLLs. AppContainer still has
the system resources Windows grants to app packages. The executable copy, stage
and AppContainer profile are temporary. An abrupt application or system crash
can leave temporary files or an AppContainer profile for later cleanup.

The panel accepts up to 128 relative HDL paths separated by semicolons, optional
relative include directories in the same format, literal `NAME=VALUE` defines,
a top module and a one-based line/UTF-16 column. Selected files are limited to
1 MiB each and 8 MiB total. The persistent panel presents validated diagnostics
observed during requests or delivered while idle. The server may send more diagnostics later, so an
empty list is not a clean-analysis result. Versionless observations are marked
`document version absent` and are accepted only in this fresh staged session.
The original source and staged files are checked before and after the request.
Persistent editing and complete diagnostic delivery remain open. The confirmed local executable
version is `0.3.1+2ad996f`, with executable SHA-256
`B257EFD3177ADF7360B942179FB8083E5ED1A37186304F23595F20CA2E73B9F3`.
This hash is host-specific configuration and does not authorize a launch.

Run the real-server probe with
`dotnet run --project tests/CircuitWeave.Studio.EXT01.Lsp -- --slang-container <exe> <sha256>`.
Historical `--sandbox-probe` runs used a native `AppContainerProbe.cpp`
fixture. They were once recorded as denying outside reads, but later real HDL
include tests demonstrated reads outside the stage. That old smoke is not
current containment evidence. The `--sandbox-probe` spelling is retained only
as a compatibility alias for `--slang-blocked <exe> <sha256>`; it verifies the
fail-closed gate and does not start an EDA process. Current direct AppContainer
file evidence and the test-only LPAC differential are recorded in the dated
checkpoint at the end of this file.

**2026-11-12 update.** The approved one-shot Verible action is wired into WinUI and tested with the installed Windows x64 executable. This uses bounded stdout, including empty stdout for a clean report. The earlier implementation notes below are retained as history. See [the Windows checkpoint](ST_EXT00_01_Windows_Checkpoint.md).

**Earlier local LSP probe.** A temporary, manually created two-file workspace and the installed slang-server 0.3.1+2ad996f returned the definition of `leaf` in `leaf.sv` when its staging root was indexed. An empty index returned no definition, so the generated configuration indexes `.` inside the required isolated staging root. The server also emitted diagnostics with no document version. The default LSP client discards these and invalidates prior findings for that file. The fresh, confined Studio session now opts in to displaying them with their missing-version marker, as described in the current checkpoint above. The earlier Python driver ran without OS sandboxing.

**Duplex bridge checkpoint.** `ApprovedStudioToolExecutor.RunDuplexAsync` consumes
the existing one-use grant for an explicitly marked duplex action and checks the
trusted roots and executable SHA-256 before passing streams to the existing LSP
client through `SlangDefinitionSession`. A host-supplied
`IConfinedDuplexToolRunner` must implement the isolation and process lifecycle.
The caller supplies the Windows broker. When no broker is supplied, the operation
is blocked. A scripted two-file definition test exercises approval through the
bridge and LSP framing. Approval refusal, mode mismatch, wrong executable digest,
cancellation and deadline are tested with a mock broker. These tests do not launch
slang-server or establish Windows isolation. The current checkpoint above records
later live UI and real-server checks. Complete diagnostic delivery and persistent
multi-file editing remain open.

**Staging and real-server check.** `SlangSourceStage` reads a user-selected ordered
source set with no reparse-point traversal, enforces the existing snapshot limits,
writes the generated file list and server configuration into a new temporary
directory, and rechecks both the original bytes and the complete staged tree.
`SlangDefinitionSession` requires this stage, checks it before launch and after
the result, and revokes the pending approval if preflight fails. These checks do
not protect against a concurrently malicious writer or confine the child process.

The optional EXT01 test command below ran the installed Windows x64
`slang-server 0.3.1+2ad996f` with two generated source files and returned the
definition in `leaf.sv` through the Studio stage, approval gate, duplex bridge,
framing and LSP client. The test-only process runner is not confined and is used
only with self-created fixtures. It is not registered by the application. No
The separate Windows AppContainer checkpoint above records the later confined
test and Studio UI integration.

```powershell
dotnet run --project tests/CircuitWeave.Studio.EXT01.Lsp -- --slang-live <absolute-exe-path> <exe-sha256>
```

**Historical status at initial implementation:** scoped protocol/snapshot/report code submitted for CI. Base Studio main: `0cd294196861c8ca58afab57adacd3f81d2e3956` after merged PRs [#42](https://github.com/yuriyyak23/CircuitWeave-Studio/pull/42) and [#43](https://github.com/yuriyyak23/CircuitWeave-Studio/pull/43). No proof/equivalence/Verified state is produced by EXT01.

## What is implemented

- `PinnedHdlWorkspace` makes immutable copies of an exact, ordered set of SystemVerilog source files, include directories, literal defines, top, UTF-8 text and LSP document versions. Each source has a SHA-256, plus a deterministic compilation-context digest and source-set identity marker. `ExactFileList` and `ServerConfigurationJson` are inert bytes intended for an independently approved, OS-isolated staging root; they do **not** launch a server or prove that slang-server consumed the configuration.
- `IHdlCurrentSourceProbe` is a required, host-supplied, read-only callback that rechecks **all** current pinned source bytes and document versions **before and after** navigation/diagnostic projection. Missing or stale content is refused. No source file is opened from a server URI.
- `BoundedLspWire` implements Content-Length-framed JSON-RPC 2.0 over *already supplied* stdio streams. `SlangLspClient` implements existing `IExternalHdlLanguageService` definition/reference calls, `IExternalHdlDiagnosticSource` (observed push diagnostics only), initializes restricted text-only capabilities and publishes exact `didOpen` text. Returned file URIs must exactly match canonical URI keys in the immutable snapshot, with 1-based line/column, UTF-16 ranges, version and snapshot digest retained. A server-initiated request (including applyEdit, executeCommand, configuration and message request) receives `-32601`; no server method can invoke a workspace hook from the client. Malformed/late/large results poison the session.
- `VeribleImportedDiagnostics` strictly parses previously approved Verible `FILE:LINE:COL: message` text using the same pinned source identity; it is a **separate**, single-file/unpreprocessed lint observation. It does not execute Verible, approve lint, alter source or accept exit 0 as hardware proof.
- Existing `RtlSyntaxLexer`, source explorer, approved tool registry/executor, WebView2 CSP, producer schemas, UI, .slnx and generic workflows are untouched.

## Historical blocking prerequisites

1. The standard `BoundedProcessRunner` closes stdin. The later Windows checkpoint adds a separate explicitly approved duplex broker.
2. slang-server can index the workspace, merge user/local config, reload .f files, and use command-backed build sources. The later checkpoint stages an explicit file set and provides Windows AppContainer isolation. The user profile and config paths are redirected to the stage. Hostile concurrent writers, complete OS-policy coverage and other platforms remain open.
3. The later Verible action uses explicitly configured nonfatal lint/syntax findings and captures bounded output.
4. The later checkpoint records the locally installed binaries and actual version probes. Native cross-file macro/generate correctness and real diagnostics remain release work.

## Trust and permissions

| Surface | Bounded behavior |
|---|---|
| Immutable staging inputs | 1–128 files; <=1 MiB/file, <=8 MiB total; 32 relative include dirs; 64 safe macro definitions; safe HDL extensions; exact ordered filelist, top and per-document version |
| Frame and JSON | <=1 MiB incoming or 8 MiB outgoing message; <=512-byte header; JSON depth 32; <=256 frames for initialization/barriers, <=32 for other requests; <=4096 locations; <=500 diagnostic findings; per-operation deadline <=10 s |
| Source URI | Only exact canonical `file:` URIs previously generated from the host-selected staging root. No remote, URL schemes, traversal, aliases, unknown files, stale origin or range outside pinned UTF-16 text |
| Server requests | Read-only client; all inbound JSON-RPC requests answered with error `-32601`. No edits, auto-configure, executeCommand, workspace hooks, remote URI handlers, network, WebView2 or shell |
| Source revalidation | Host-supplied byte/version observations on every pinned file before/after each API call. A trusted probe must be bound to the approved checkout; a caller-provided fake is **not** sufficient for production |
| Evidence | LSP navigation, lint, JSON, tool exit code and SHA-256 are **UNQUALIFIED** observations. None authorizes VerifiedEvidence; independent evidence authority unchanged |

The Windows broker supplies the observed containment described in the checkpoint. The path checks do not eliminate TOCTOU against a hostile process with write access to trusted directories.

## Isolated tests and CI

Tests live only in `tests/CircuitWeave.Studio.EXT01.Lsp/`. The project is an executable assertion harness (matching Studio's existing smoke test convention, **not** a VSTest test assembly). Hermetic scripted LSP responses cover: multifile SV with macro and generate text, go-to-definition/reference, an invalid-token diagnostic and UTF-16 range, source/version/context staleness, remote URI refusal, oversized message, timeout and poisoned session, malicious server applyEdit refusal, and separately captured Verible lint/unknown file/stale report refusal; plus server UTF-8 negotiation refusal and malformed response session poisoning. **These tests are protocol fixtures, not actual EDA qualification.**

Dedicated `.github/workflows/ext-st01-lsp.yml` builds/runs this test harness on `ubuntu-latest` and `windows-latest`, and leaves WinUI projects, shared solution files and workflows intact. The current `global.json` pins .NET SDK `11.0.100` with `rollForward: disable`; the original workflow authoring note referenced an earlier RC pin. Local Windows build and test results are recorded in the dated follow-up below; this statement does not claim a fresh CI run.

| Exact command or invocation | Environment | Observed result during authoring |
|---|---|---|
| `git --version` | Linux container | `git version 2.47.3`, exit 0 |
| `dotnet --info` | Linux container | shell: `dotnet: command not found`, exit 127 |
| `dotnet build tests/CircuitWeave.Studio.EXT01.Lsp/CircuitWeave.Studio.EXT01.Lsp.csproj -c Release` | local | **NOT RUN**; dotnet missing |
| `dotnet run -c Release --project tests/CircuitWeave.Studio.EXT01.Lsp/CircuitWeave.Studio.EXT01.Lsp.csproj` | local | **NOT RUN**; dotnet missing; scheduled by isolated PR workflow |
| `dotnet test` | local | **NOT RUN**; smoke harness uses `dotnet run`, not a VSTest project |
| `slang-server --version`, full multifile LSP | Linux/Windows | **NOT RUN**; binary/approved duplex transport absent |
| `slang --version`, compilation/elaboration | Linux/Windows | **NOT RUN**; binary unavailable |
| `verible-verilog-lint --version`, native lint | Linux/Windows | **NOT RUN**; binary/approved capture absent |

**Input** for scripted tests: `rtl/defs.svh` (`W` macro), `rtl/leaf.sv` (parameterized leaf), `rtl/top.sv` (generate loop and intentionally invalid token), version pins 1/2/3, source-set digest `aaaa…` fixture only. **Native tool inputs/exits:** none; NOT RUN, no invented PASS. The executable writes its own positive/negative assertions to stdout once actually run.

## SPDX / NOTICE / SBOM / platform matrix

Native payloads bundled with this PR: **none**. The new library code uses only .NET base-class libraries and ProjectReference to the existing RtlSource project. Do not interpret this as a complete Studio dependency SBOM.

| Upstream | Upstream declared license | Installed version / binary SHA-256 | Run on Windows x64 / Linux |
|---|---|---|---|
| [slang-server](https://github.com/hudson-trading/slang-server) | `MIT` | **UNSET / NOT PINNED** | **NOT RUN / NOT RUN** |
| [slang](https://github.com/MikePopoloski/slang) | `MIT` | **UNSET / NOT PINNED** | **NOT RUN / NOT RUN** |
| [Verible](https://github.com/chipsalliance/verible) | `Apache-2.0`, third-party exceptions | **UNSET / NOT PINNED** | **NOT RUN / NOT RUN** |

No redistribution of native tools is performed. Before shipping: record exact source commits/release tags and SHA-256 digests for every binary and archive *per OS/architecture*, verify supported API and pinned invocation, provide third-party licenses/NOTICE attribution, produce a full transitive SPDX/CycloneDX SBOM and check obligations of the selected distribution. No implied license approval for future bundling.

## Upstream / technical references

- [slang-server LSP and configuration](https://hudson-trading.github.io/slang-server/start/config/): `flags`, `incdirs`, `build`, user/local merging, workspace indexing, `builds[].command`, `wcpCommand`. These are precisely why config files alone do not grant launch permission.
- [slang compiler](https://github.com/MikePopoloski/slang) and [Verible lint limitations/output](https://github.com/chipsalliance/verible/blob/master/verible/verilog/tools/lint/README.md).
- [Studio external tools roadmap](https://github.com/yuriyyak23/CircuitWeave-Studio/blob/main/docs/roadmap/External_Tools_Adoption_2026-11-10.md) and [Studio security gates](https://github.com/yuriyyak23/CircuitWeave-Studio/blob/main/docs/architecture/external-tools/SECURITY_GATES.md).

**Release decision:** draft until the isolated .NET 11 CI is green and a separately reviewed approved duplex/sandbox provider enables **real tool-backed** tests. Do not conflate scripted unit success with a live EDA PASS.


### Observed GitHub Actions outcome after opening draft PR #55

- [EXT01 workflow run 42911573242](https://github.com/yuriyyak23/CircuitWeave-Studio/actions/runs/42911573242): **failure**; `ubuntu-latest` and `windows-latest` jobs both completed with `steps=[]` and no assigned runner. No restore, build, executable smoke harness, or native test started.
- [EXT01 workflow run 42911886026](https://github.com/yuriyyak23/CircuitWeave-Studio/actions/runs/42911886026) (after first fix): **failure** with the same `runner_name=""`, `steps=[]` for both jobs. GitHub per-job logs returned `BlobNotFound (404)`. Cause not established; do not imply compilation failed.
- Existing unrelated `studio-net11` also failed in this window before steps. This is **CI execution blocked**, not a PASS or assertion failure. Real test completion is a release gate.
- Snapshot-tied Verible receipts and portable Windows device-alias refusal were corrected after initial PR creation in follow-up commit `28b4e5d8dcc7b085be66c5fc5843a91e3c529f45`.


### Additional regression hardening

Follow-up changes in the same draft branch enforce **fail closed for every malformed LSP exception** (rather than a selected exception subset) and verify the server's negotiated `initialize.result.capabilities.positionEncoding` is either absent (LSP default UTF-16) or exactly `utf-16`. Dedicated scripted negative tests include `utf-8` and a wrong JSON type, both permanently poisoning the session. Test count: **11 scripted groups**; **none executed locally**. These are not actual EDA results.


## 2026-11-11 post-merge audit and repair PR

Original [EXT01 PR #55](https://github.com/yuriyyak23/CircuitWeave-Studio/pull/55) was merged without executable .NET validation; post-merge `main` baseline was `bfdee9cb56144db1c0d786f54dcd88991a8eaf49`. The merged `PinnedHdlWorkspace.cs` had a **CRITICAL compile-breaking `SafeRelative` tail**: unterminated character pattern, premature closing braces and duplicated method fragments. A source-review assertion cannot substitute for `dotnet build`.

### Corrections inside the EXT01 allowlist

1. Restored the single valid `SafeRelative` method and Windows device-name validation. Reject case-folded filelist aliases across OSes; unsafe dot-prefixed and option-like paths; and `$` in top, filelist and include directories so slang-server's documented `${VAR}` expansion cannot apply to user-supplied compilation flags. This limited subset intentionally rejects some otherwise legal SystemVerilog identifiers.
2. Require `diagnosticRulesetSha256` at `SlangLspClient` construction and refuse a different ruleset digest during `InspectAsync`. No production instantiations existed on reviewed `main`; dedicated fixtures are updated.
3. Validate the complete LSP source range (start and end; in bounds, ordered); for `LocationLink`, also require `targetSelectionRange` to be contained inside `targetRange`. Return only pinned candidate locations, never a URI handler or proof authority.
4. Reject non-ASCII or NUL LSP headers, malformed UTF-8 bytes and invalid JSON-RPC version types; parse a frame once and dispose rejected documents. Cap frames per synchronous request at 32, each <=1 MiB.
5. Extend the dedicated scripted smoke harness from 11 to **17 regression groups** covering new wire, ruleset, ranges, path aliases, Windows reserved names, oversized source, filelist injection and post-response stale-source refusal. All existing negative cases remain.

### Verification record — no claimed test PASS

| Exact command / observation | Result |
|---|---|
| `git --version` | exit 0: `git version 2.47.3` |
| `dotnet --info` | exit 127: `dotnet: command not found` |
| `command -v dotnet` / `slang-server` / `slang` / `verible-verilog-lint` | each exit 1; binaries not on local PATH |
| `dotnet restore tests/CircuitWeave.Studio.EXT01.Lsp/CircuitWeave.Studio.EXT01.Lsp.csproj` | **NOT RUN** locally; SDK missing |
| `dotnet build tests/CircuitWeave.Studio.EXT01.Lsp/CircuitWeave.Studio.EXT01.Lsp.csproj --no-restore -c Release` | **NOT RUN** locally; SDK missing |
| `dotnet run --no-restore -c Release --project tests/CircuitWeave.Studio.EXT01.Lsp/CircuitWeave.Studio.EXT01.Lsp.csproj` | **NOT RUN** locally; SDK missing |
| `dotnet test` | **NOT RUN**; EXT01 is a scripted executable smoke harness, not VSTest |
| Native slang-server / slang / Verible invocations | **NOT RUN / BLOCKED**; no approved binary, digest or duplex launch capability |

The existing `.github/workflows/ext-st01-lsp.yml` is configured to restore/build/run the harness on Linux and Windows for this PR. Results must be inspected after execution. Previous #55 workflows failed before any job steps, so those earlier runs do **not** constitute tests. Even green scripted tests cannot qualify real EDA behavior.

The [slang-server upstream configuration reference](https://hudson-trading.github.io/slang-server/start/config/) documents variable expansion in nested filelists and config inheritance. Server-side containment, denied subprocesses, link traversal, network and inherited configuration remain **BLOCKED** outside this allowlist. Upstream binary version/digest, redistributed NOTICE/SPDX and full dependency SBOM remain NOT AVAILABLE; no payloads are bundled. Existing `RtlSyntaxLexer` remains the bounded candidate-only local fallback.


### GitHub Actions observed on repair PR #68

[EXT01 workflow run 43030842004](https://github.com/yuriyyak23/CircuitWeave-Studio/actions/runs/43030842004) ended **failure** for both `ubuntu-latest` and `windows-latest`. GitHub's job records report `runner_name=""`, `steps=[]`; neither restore, compilation nor scripted tests executed. At the same PR revision, `studio-net11` [run 43030842018](https://github.com/yuriyyak23/CircuitWeave-Studio/actions/runs/43030842018) also failed. The exact cause of the pre-step failures remains **UNKNOWN** (do not attribute this conclusively to SDK, code, account billing or runner allocation). The scripted test matrix is **NOT RUN**, not PASS or FAIL at the test-assertion level.

### Navigation panel update (2026-11-12)

Each returned location now has **Use as query position**, which fills the
selected file and UTF-16 coordinates for a subsequent definition or reference
query. The next query still rechecks the source snapshot; this button does not
open a source editor or establish an equivalence result. Session setup and
query timeouts are reported as blocked instead of escaping the UI callback.
On Windows, the WinUI project built successfully and the EXT01 console checks
passed with the installed slang-server, including cross-file references. The
new button itself was not interactively verified in this update. Full push
diagnostic delivery and live editing remain open.

### Explicit diagnostic refresh (2026-11-12)

While an approved persistent session is active, **Refresh observed diagnostics**
issues a bounded `textDocument/documentSymbol` request for the selected source
and processes push notifications received before its response. It rechecks the
pinned snapshot before and after the request. The symbol response is discarded;
notifications arriving later require another request. This is not a completion
barrier or proof that no diagnostic exists. Server errors, timeouts, stale
sources and cancellation retain the existing fail-closed session behaviour.
On Windows, a real AppContainer test observed a syntax diagnostic from a
selected invalid SystemVerilog file through this action. Interactive WinUI
operation of the new button was not tested in this update.

### Persistent-session root rename (2026-11-12)

The confined live session additionally watches the source root's parent for a
rename or deletion of the root itself. A matching event or watcher error
aborts the session, clears its results in the panel and requires new approval.
The existing post-start byte recheck still closes the capture/watch startup gap.
The real Windows AppContainer test renamed the selected source root and observed
session cancellation; cross-file definition/reference, versionless diagnostic
refresh, no consent and the session deadline also passed. File-system change
notifications remain best effort and every query still rechecks selected bytes.
Complete asynchronous diagnostic delivery and editable sessions remain open.

### Persistent idle push delivery (2026-11-12)

The approved persistent session now initializes the LSP connection before
reporting ready and maintains exactly one pending framed stdio read while idle.
The actor consumes that same read when a query arrives; unsolicited server
requests are rejected, and diagnostics are validated against the staged URI and
snapshot before delivery. A bounded latest-value channel updates the WinUI
panel during the session; it does not buffer an unbounded notification history.
Selected source changes, malformed/foreign notifications, transport quota,
cancellation and session deadlines retain fail-closed behaviour. The existing
bounded stdio budgets and two-minute session deadline still apply.

A scripted test checked an idle push, rejection of a server command and foreign
URI, and a query consuming the shared pending read. Real Windows AppContainer
checks passed definitions, references, explicit diagnostic refresh, diagnostic
channel delivery, source-root invalidation and session deadline. The installed
slang-server did not emit an error within eight seconds after `didOpen` alone;
explicit refresh remains available. An empty list does not prove a clean design,
messages without document versions remain marked, and complete diagnostic
delivery is not claimed. The WinUI update has not yet been interactively
verified. WinUI build retained three existing WorkbenchContent warnings.

### Suppression of queued stale diagnostics (2026-11-12)

Diagnostics waiting in the bounded session channel are now revalidated against
the stage and selected source bytes before delivery. If the session has ended,
been disposed, or the snapshot cannot be revalidated, queued observations are
not delivered; invalidation stops the session. The panel also checks the live
session state before displaying an update. Cancellation racing session disposal
no longer raises an `ObjectDisposedException` from the stop token.

A Windows AppContainer test queued a diagnostic, changed the selected source,
waited for session shutdown, and confirmed that a later reader received none.
The real cross-file navigation, diagnostic refresh, root rename and deadline
checks passed as well. WinUI built with three existing warnings. File-system
notifications remain best effort, and no full diagnostic completeness or
hardware verification is implied.

### Read-only source excerpt navigation (2026-11-12)

During an active approved slang-server session, **Show source** on a definition,
reference or diagnostic displays up to seven bounded lines from the selected
immutable snapshot. The source location must match the session snapshot,
selected file, document version and UTF-16 coordinates. Studio revalidates
selected source and staged bytes before and after producing the excerpt;
invalidation or session closure clears the panel. Versionless server
diagnostics remain marked as such. This is a read-only candidate excerpt, not
an editor, a producer source map or hardware proof.

The actual Windows AppContainer slang-server test resolved a definition across
files and retrieved the pinned excerpt, and rejected a foreign path, stale
snapshot, invalid coordinate and an invalidated source. The existing real
navigation, diagnostic refresh, change monitoring and deadline checks passed.
WinUI built with three existing WorkbenchContent warnings. The new UI buttons
were not interactively checked in this update.

### Long-line source excerpts (2026-11-12)

For a focused source line longer than 512 UTF-16 units, the bounded excerpt now
centres its window around the selected position instead of always showing the
start of the line. Ellipses indicate omitted text and window boundaries avoid
splitting surrogate pairs. The original file/line/column and snapshot digest
remain unchanged; neighbouring long lines are still truncated from the start.
The real AppContainer slang session test covered a focus beyond column 800,
cancellation, invalid/stale coordinates and source invalidation. Interactive
WinUI verification of the long-line display was not performed.

### Revalidation failure closes live session (2026-11-12)

An I/O, access or integrity error while revalidating the source or staged
snapshot now invalidates and aborts the live session immediately, rather than
waiting for a filesystem event. Cancellation still propagates separately.
The full Studio solution built locally (three existing Reactor warnings), and
the real slang-server AppContainer smoke passed cross-file navigation, source
excerpt, changed-source invalidation, diagnostics and session deadline. The
specific case of stage corruption without an accompanying watcher event was not
independently injected in this update; filesystem notifications remain best effort.

### Real PULP common_cells source navigation (2026-11-12)

An opt-in Windows smoke test uses the installed `pulp-common-cells` tree as a
read-only source root and selects `src/cc_pkg.sv`, `src/cc_heaviside.sv` and
`src/cc_boxcar.sv`. The approved slang-server AppContainer resolved a
`cc_heaviside` instance in `cc_boxcar` to its declaration in the other file,
then found the instance from that declaration using the same session;
the session revalidated the selected bytes and returned a bounded source
excerpt. A second approved session selects `src/cc_fifo.sv` and the PULP
`assertions.svh` and `registers.svh` headers with `include` as the search
directory. It resolves the `FFARNC` use in `cc_fifo.sv` to its definition in
`registers.svh` and reads the pinned excerpt. No files in the installed source
tree were changed.

```powershell
dotnet run --project tests/CircuitWeave.Studio.EXT01.Lsp -- --pulp-common-cells <slang-server.exe> <exe-sha256> <pulp-common-cells-root>
```

This exercises real third-party multi-file navigation, not qualification,
licensing approval, compilation completeness or C#↔RTL verification. The
test pins the locally observed server version `0.3.1+2ad996f`; another version
requires an explicit test update and separate verification.

### Selected include limitation (2026-11-12)

Include directories do not copy their contents: every required header must be
explicitly selected alongside source files. A real AppContainer test using a
selected `include/config.svh`, `leaf.sv`, `top.sv` and include directory did
initially did not resolve a module enabled by a macro in that header, even after bounded
retries. Omitting `.svh` from the generated compilation list was also tried
and did not fix the test; that experimental change was reverted. The cause is
not established at that point. The opt-in regression test is:

```powershell
dotnet run --project tests/CircuitWeave.Studio.EXT01.Lsp -- --slang-include <slang-server.exe> <exe-sha256>
```

The UI states the explicit selection requirement and the incompleteness limit.
The reproducer does not establish general SystemVerilog preprocessor behavior.

The reproducer also requests diagnostics on `leaf.sv` before navigation, so
failure reports include diagnostics observed for both requests. In local
experiments, using only `flags` produced an `unknown module 'leaf'` diagnostic;
using only `build` with `ENABLE_LEAF` also supplied as an explicit define
produced a `duplicate definition of 'leaf'` diagnostic. These are observations
of different configurations, not proof of a particular cause. Neither
experimental configuration fixed navigation, so the original generated
configuration was restored. Current upstream configuration documentation may
describe features newer than the installed 0.3.1 server.

**Follow-up:** the v0.3.1 indexer initially parses indexed files with include
depth zero. After opening the already written and verified immutable stage,
Studio now sends a synthetic `didSave` notification for each staged document
if the server advertises save support, including text when requested. This
does not write source files. In a real Windows AppContainer run the previously
failing selected-header fixture resolved the conditional module, then changing
the original header invalidated the session. This confirms that fixture, not
all preprocessors or SystemVerilog projects. The original generated server
configuration remains in place and diagnostics remain unqualified.
Scripted protocol tests separately cover absent or disabled save capability,
boolean save support, `includeText`, and a host that has not opted in; they
verify the notification count, selected URI, and exact snapshot text.

The duplex bridge now has a separate bounded stdin quota: 112 MiB for this
action accommodates JSON escaping and the initial `didOpen`/`didSave` copies
of the selected 8 MiB snapshot. Server stdout is limited to 8 MiB per session
and stderr to 1 MiB. A Windows AppContainer run with a 550,000-character source
exercised more than 1 MiB of outbound traffic and resolved the conditional
include fixture; this is not a maximum-size or performance benchmark.
The opt-in `--slang-medium` (four approximately 1 MiB files) and `--slang-large`
(eight) fixtures initially timed out during startup. Interleaving each `didOpen`
and `didSave` with a bounded request, preferring `hover` and falling back to
`documentSymbol` when advertised by the
server, allowed the client to consume server messages before sending the next
document; both fixtures then passed on the local Windows AppContainer. This is
consistent with pipe backpressure, but does not establish its precise cause.
The startup error now exposes the bridge diagnostic. The fixtures contain short
comment lines, not a representative performance benchmark; the 8 MiB staging
limit is not a promise that every snapshot below it meets the session deadlines.

### Larger selected PULP snapshot (2026-11-12)

The file-count cap is now 128 while all byte, time and OS confinement limits
remain in force. A real Windows AppContainer session selected 86 files from the
local PULP common_cells tree and resolved `cc_heaviside` across files. The
opt-in test extracts simple path lines from this known fixture only; it is not
a FuseSoC YAML parser, dependency resolver or qualification. Initialization
accepts at most 256 server frames per response and the session stdout cap is
8 MiB; ordinary requests retain their 32-frame bound. A scripted test checks
the file-count and initialization-frame boundaries. A larger cap does not
guarantee that every 128-file design meets those limits or that diagnostics
are complete. No PULP source files were modified.

```powershell
dotnet run --project tests/CircuitWeave.Studio.EXT01.Lsp -- --pulp-common-cells-many <slang-server.exe> <exe-sha256> <pulp-common-cells-root>
```

The **HDL definitions** panel now also offers **Choose HDL files under source
directory**. Enter the absolute source directory first, then explicitly select
`.sv`, `.svh`, `.v` or `.vh` files. The picker result replaces the editable
semicolon-separated list; its order is not guaranteed to be the intended HDL
compilation order, so review and edit it before starting a session. The mapping
rejects paths outside the root, links, duplicate/case aliases, unsupported names
and selections over 128. No process or project hook is run by the picker;
staging still performs its own byte and path checks after a separate approval.
Scripted tests covered ordering and unsafe selections; WinUI built locally, but
the native multi-file picker itself was not interactively verified.

The common execution bridge reports AppContainer COM and unsupported-platform
failures as `Blocked` for both duplex and one-shot actions. The one-use approval
is consumed and there is no unconfined fallback. Smoke tests inject these
exceptions into the runners; they do not reproduce an actual Windows profile
creation failure.

Navigation delivery revalidates the selected snapshot once more after the
session query and refuses results from a completed or invalidated session. The
file watcher and revalidation reduce stale-result races but cannot provide an
atomic snapshot of files that another process may change concurrently.

On 2026-11-12 the local WinUI window and HDL definitions panel were opened
interactively; starting a session with empty configuration displayed `Blocked`
and requested `slang-server.exe`. This check did not exercise the picker or a
successful session through the window; those UI paths were subsequently checked
as described below.

In a later local WinUI check, the native multi-file picker opened but returned
COM error `0x80004005` after the two filenames were entered in its filename
field. The cause is unknown and a normal pointer-based multi-selection was not
verified. Entering `leaf.sv;top.sv` manually allowed the approved session to
start; a definition query from `top.sv:1:14` returned `leaf.sv:1:8`, and
**Show source** displayed the read-only snapshot. These observations are not
hardware verification. The multi-file picker was then changed to the Windows
App SDK desktop picker (`Microsoft.Windows.Storage.Pickers`). On the same
machine, entering the same two quoted filenames in its dialog returned both
paths and the panel displayed `Selected 2 files`; no tool was launched by that
selection. The cause of the former COM failure is not established, and normal
pointer-based multi-selection and the Yosys panel were not separately tested.
A picker COM failure gives its HRESULT and suggests manual relative paths.
The HDL picker now receives the validated source directory as its suggested
folder. The dialog can still navigate elsewhere, and every returned path is
independently checked against the source root before use. Missing, relative or
unsafe roots are refused before opening the picker. A local interactive check
opened the picker at the specified root, then changed the root to a new nested
directory and observed the picker open there as well. This did not retest a
successful multi-file session or the separate Yosys panel.

### MXC directory-junction observation (2026-11-13)

The opt-in [volume probe](../../tests/CircuitWeave.Studio.EXT01.MxcVolumeProbe/README.md)
was rebuilt and run against `C:\Windows\win.ini` and `D:\Windows\win.ini`.
The native fixture's host open was the positive control; stage access also
passed. MXC allowed the D: target through one stage directory junction with
only C: denied, then returned `ERROR_ACCESS_DENIED` when both C: and D: roots
were denied. A file symlink could not be created and was skipped. This adds one
reparse-path observation for this host and MXC version; it does not prove a
general filesystem boundary. Known outside-stage include access, path-based
TOCTOU, incomplete alias coverage, and untested process/configuration/network
paths keep source sessions blocked. No production runner policy changed.

### Post-reboot fail-closed regression (2026-11-13)

The Windows EXT01 scripted suite was rerun after WSL activation: all 27 named
contract groups passed, including multifile snapshot staging, generated
configuration exclusion, stale/change refusal, malformed/oversized LSP frames,
remote URI rejection and bounded navigation. The suite reports real EDA as NOT
RUN. It does not exercise the newly explored Linux boundary or turn on the
Windows source runner.

The same Windows EXT01 and EXT02 scripted suites were rerun after the later WSL
probe extension. EXT01 again passed its 27 contract groups (real EDA NOT RUN);
EXT02 passed its bounded graph, malformed/hostile JSON, path, stale watcher and
cancellation checks. These are regression results for the existing consumers;
they neither qualify bwrap nor lift either source-execution block.

### WSL namespace-exit child check (2026-11-13)

The [standalone bubblewrap probe](../../tests/CircuitWeave.Studio.EXT01.WslBoundaryProbe/README.md)
now checks one detached-child case. An outside-host delayed-write control
succeeded; an identical delayed marker write through a dedicated output bind
did not occur after the bwrap process returned and the PID namespace exited.
The process reported that it had started, and the stage/network/mount checks
also passed in the same run. This is one observed namespace-exit behavior, not
a cancellation-during-startup, arbitrary descendants, untrusted daemonization,
or real slang/Yosys qualification. Source execution remains blocked and no
production policy changed.

### WSL alias and configuration follow-up (2026-11-13)

The research-only bubblewrap probe now adds absolute-symlink and parent-
traversal aliases from the selected stage to an outside file, plus a host
configuration path supplied through the outer environment. Outer positive
controls confirmed that both the outside file and config existed. The sandbox
could not resolve either alias, the host config variable was absent after
`--clearenv`, and `/root/.config` was not visible. The read-only stage, UID
65534, zero effective capabilities, hidden `/mnt/c`, loopback denial and
detached-child exit checks passed again in Ubuntu 26.04.1 / WSL2 kernel
6.18.58.1 with bubblewrap 0.11.1. This does not test tool-specific config,
indexing, hooks, actual HDL include resolution, mount replacement, other
DrvFs aliases, or cancellation during startup; production Slang/Yosys remain
Blocked and no runner was changed.

### WSL Yosys include denial control (2026-11-13)

Ubuntu WSL lacked a Linux Yosys, so Yosys 0.52 was installed from the
configured Ubuntu 26.04 archive for a research-only parser probe (not added to
the primary ExTool installation report). The probe records the actual tool
version and executable hash. Host controls successfully parsed a two-file
SystemVerilog hierarchy and an include symlink to a file outside the selected
stage. In bubblewrap, the same multi-file hierarchy parsed, while the include
failed with `Can't open include file 'outside-constants.svh'!` (exit 1).
This adds one real Yosys include-denial observation with positive controls; it
is not a Studio launch, a Windows pinned-build result, or broad path/alias
qualification. Slang/Yosys source execution remains **BLOCKED** pending
independent adversarial cases and a production-quality broker.

After the Linux probes, the pinned Windows `slang-server.exe` was rechecked
through the harness's direct and persistent approved-session entry points;
both returned Blocked before execution. The installed Windows Yosys plus eight
DLL identity was revalidated, and an explicitly approved source action returned
Blocked before HDL execution. Changed/missing DLL, wrong PE/name, and
cancellation checks passed. These confirm fail-closed behavior on the Windows
production path while the Linux research path remains unintegrated.

### Yosys script/plugin and environment boundary review (2026-11-13)

Reviewed the Ubuntu Yosys 0.52 driver source and the Studio runner. Yosys' own
`-s`, `-m`, `-c`, and `-y` options load scripts/plugins only when passed
explicitly; in that driver the plugin loader iterates the list populated by
`-m` ([upstream v0.52 driver](https://github.com/YosysHQ/yosys/blob/v0.52/kernel/driver.cc)).
Studio constructs only a fixed bounded `-p` structural command, and its
Windows AppContainer runner builds a small environment containing SystemRoot
and stage-scoped profile/temp paths rather than inheriting the caller's
environment. EXT02's real runner harness tried five explicitly approved
script, plugin, Tcl, Python and inline-plugin injection variants; all returned
Blocked before process launch.

The Ubuntu build's `ABC` override could not be validated: an outer positive
control with a marker stub did not observe the stub, so the follow-up sandbox
check was skipped. This does not demonstrate that `--clearenv` blocks that
hook. Yosys startup configuration/plugin autoload and Windows environment
behavior are not claimed qualified beyond the code review and the tested fixed
runner arguments. Slang/Yosys source execution remains **BLOCKED**.

### Upstream Linux slang-server protocol probe (2026-11-13)

For a research-only Linux protocol run, the official slang-server v0.3.1
`slang-server-linux-x64.tar.gz` release asset was downloaded to the main
`CircuitWeave ExTool` package research folder. Its archive SHA-256 matched the
GitHub release API value
`5162701E675E5B2CC8B43EAB1B98A2AF8BC2081667FC80D07AA971866BC9B867`; the
extracted executable SHA-256 was
`134f4d0b495bb271bf701b109346ee0b28a348da4388cc408e0b85c191b66459`, and
reported version `0.3.1+`. A standalone probe launched it only inside a
bubblewrap mount/user/PID/network namespace with a read-only synthetic stage.
LSP initialize reported name `slang-server` and version string `0.3.1+\n`
(including a trailing LF); `--version` printed `0.3.1+`. The version string
does **not** match the Windows installation's `0.3.1+2ad996f` pin, so this
Linux package is not a drop-in pinned production executable. The server's
default workspace crawl reported two files indexed, and definition navigation
from `top.sv` resolved `leaf` in the second staged file. It advertised an
execute-command provider with commands, though the probe did not invoke any;
the production client has no command invocation path and rejects server
requests. This is evidence of one actual Linux server protocol run and
cross-file navigation; it is not a Studio broker run or independent sandbox
qualification.

An initial version of this probe had an inadequate host positive control and
was corrected before relying on its result. The rerun placed a macro only in
the outside target and tested both an absolute symlink and a relative
parent-traversal symlink. Outside bubblewrap, real Slang LSP produced no
severity-1 diagnostic for either include (separate host parser controls).
Inside bubblewrap, the same session reported `outside.svh: No such file or
directory` for the absolute alias and `parent-outside.svh: No such file or
directory` for the relative parent alias, plus the consequent unknown macro.
These are actual tool-level include denials with matching parser controls,
stronger than filesystem visibility alone, but only for this WSL package,
kernel, mount layout and these path forms.

A second config experiment used the [upstream config contract](https://hudson-trading.github.io/slang-server/start/config/) and wrote a synthetic `.slang/server.json` containing an
index root outside the stage and a `builds[].command` that would touch a marker.
The host LSP indexed an outside-only module through that config (positive
control); the bubblewrap LSP loaded the same candidate config but could not
return that module. Host and sandbox touch positive controls both wrote the
marker path; neither host nor sandbox LSP ran the configured build command during ordinary initialize and
`workspace/symbol`. This checks non-automatic execution for those LSP requests;
it does not cover explicit build selection, editor wrappers, other hooks,
config inheritance/variable expansion, changes while running, other user-config
aliases, or hostile descendants. The separate user/local config shapes are
covered by the follow-up below. Slang-server still advertised 24 execute
commands, none invoked by the probe; Studio's client has no outbound command
path and refuses server-originated requests. The separate package also reports
`0.3.1+\n`, which differs from the Windows binary pin `0.3.1+2ad996f`.
Source sessions remain **BLOCKED** pending broader independent security
qualification and a production-quality broker.

### WSL inherited config boundary follow-up (2026-11-13)

Extended `wsl_slang_lsp_probe.py` with separate user and local config cases.
After removing the workspace config, the host-positive server loaded an
outside `$HOME/.slang/server.json` and returned an outside-only indexed module.
The same real Slang LSP request under bubblewrap returned no such module with
`HOME=/tmp`; the outer home and config were not mounted. In a separate local
case with `HOME=/tmp` on both sides, the host resolved the outside module using
`/stage/.slang/local/server.json`, while bubblewrap did not; sandbox logs
confirmed it loaded the local config. This covers two inherited config layers
for the WSL v0.3.1+ research binary and this mount layout only. A preceding
`env` plus `${VAR}` variant did not produce the host-positive index even though
the server logged that it layered the user config; it is inconclusive for this
binary and is not counted as a sandbox denial. A follow-up tested a local
config index root `${CW_EXT01_OUTSIDE_INDEX}` with the outside-only module and
absolute-path controls. The server logged that it loaded the local config, but
returned zero symbols and indexed zero files for the variable path; the
absolute-path positive control still found the module. A separate local
`env`-override attempt also lacked a host-positive result. The paired sandbox
variable test was therefore skipped, with no denial inferred. Variable
expansion and other local-config forms remain open. The current upstream [config contract](https://hudson-trading.github.io/slang-server/start/config/)
describes workspace, user, and local layers plus environment expansion, but it
does not pin behavior for the research binary's trailing-LF `0.3.1+` version.
The complete WSL LSP probe passed on rerun with the variable case explicitly
inconclusive. This remains research evidence; the Windows source-session gate
stays **BLOCKED**.

### WSL double-fork daemon descendant follow-up (2026-11-13)

The standalone boundary probe now compares a host-positive detached daemon
with the same pattern inside bwrap: double-fork, `setsid`, ignore SIGHUP, close
stdio, write a start marker, delay, then write a second marker. The host control
wrote both markers. The sandbox grandchild's start marker was observed through
a dedicated writable bind, but its late write did not appear after the PID
namespace exited and a 1.5-second observation window elapsed. This is one
daemonization pattern on this WSL kernel/bubblewrap setup, not broad process
tree or cancellation qualification. WSL Windows interop denial for one
`cmd.exe` route is recorded below; source sessions remain **BLOCKED**.

### WSL Windows interop visibility follow-up (2026-11-13)

Extended the generic bwrap boundary probe with a host positive control that
launched `/mnt/c/WINDOWS/system32/cmd.exe /c exit 0` and confirmed the WSL
interop socket. Inside the same sandbox, `WSL_INTEROP`, its socket,
`/proc/sys/fs/binfmt_misc/WSLInterop`, `/init`, `/mnt/wsl`, `/run/WSL`, the
Windows executable path, and Windows PATH entries were absent. Attempting that
same Windows executable returned `FileNotFoundError:2`; the host launch control
passed. Existing stage, alias, network, UID/capability and namespace-exit child
checks also passed. This demonstrates denial for one WSL interop route under
this mount layout only; other volumes/APIs, races, startup cancellation, and
production broker lifecycle remain unqualified. Source sessions remain
**BLOCKED**.
Do not infer safety from this run; source sessions remain **BLOCKED**.

### WSL slang-server cancellation during indexing (2026-11-13)

Added `wsl_slang_cancel_probe.py` to build a disposable read-only stage with
12,000 synthetic SV modules, launch the actual research Linux slang-server in
bubblewrap, send `initialize`, and wait for the server to log active indexing.
The host `/proc` tree showed both bwrap and `/slang-server` at the barrier.
SIGTERM to the bwrap process returned `-15`; every host-visible descendant was
gone or zombie within three seconds. The probe passed repeatedly. This gives
one actual process-cancellation observation during workspace indexing; it is
not Studio's approved Windows runner or UI-token propagation, and does not
cover startup races, every descendant pattern, or forced host termination.
Source sessions remain **BLOCKED**.

### Windows source hardlink staging regression (2026-11-13)

The Windows EXT01 scripted contract suite now creates a real same-volume
hardlink from a selected HDL path to an outside path, confirms the host positive
control, stages the selected file through `SlangSourceStage`, then overwrites
the outside name. The selected source observes the inode mutation while the
staged bytes remain unchanged, and `RequireCurrentAsync` rejects the stale
source. This verifies that current stage materialization produces independent
bytes for this case. It does not test a malicious writer replacing files in the
stage, general TOCTOU behavior, or process containment; source execution remains
**BLOCKED**. `dotnet run --project tests/CircuitWeave.Studio.EXT01.Lsp/CircuitWeave.Studio.EXT01.Lsp.csproj -c Release`
passed all 28 scripted contract groups; real EDA was not run. Existing CA1416
platform analyzer warnings remain.

### Yosys include alias rerun (2026-11-13)

After WSL2 became available again, reran the research-only Ubuntu Yosys 0.52
probe (`30AA795BEC7533DAC08BAD56309EDB6AC70DD33F017C28082D3C1DAE1012112F`)
and extended it with a second path form. Host Yosys successfully parsed the
multi-file design and resolved both an absolute-target symlink include and a
parent-traversal symlink include to the outside header. In bubblewrap the
multi-file control still parsed, while both include variants were rejected with
`Can't open include file` (exit 1). `python3 -m py_compile` passed for the probe.
This is narrow Linux parser evidence with host-positive controls; it does not
qualify the pinned Windows binary, Studio runner, all aliases, hooks, or races.
The source-session gate remains **BLOCKED**.

### Stage mutation during an approved-query window (2026-11-13)

The scripted Windows EXT01 harness now mutates a staged HDL file immediately
after the session runner is entered, keeps it changed through the fake LSP
response callback, and restores its original bytes in the runner's `finally`.
The consumer's in-session integrity check refuses the result and returns no
navigation locations; the final stage is confirmed restored. This checks the
fail-closed result path when a host stage mutation overlaps an approved query.
It is a deterministic fake-runner race, not a live concurrent Windows
AppContainer mutation or proof against a mutate-and-restore race between
integrity checks. The pinned real Slang blocked-entry harness also passed,
confirming persistent and direct one-use-approved source sessions still stop
before execution. `dotnet run --project
tests/CircuitWeave.Studio.EXT01.Lsp/CircuitWeave.Studio.EXT01.Lsp.csproj -c
Release --no-restore -- --slang-blocked <pinned-exe> <pinned-sha>` passed all
scripted contract groups plus the real-binary block gate; native Slang was not
launched.

### WSL containment checkpoint after host reboot (2026-11-13)

After virtualization was activated and the host rebooted, Ubuntu WSL2 was
available again (kernel 6.18.58.1, bubblewrap 0.11.1, Python 3.14.4, Yosys
0.52). The existing research probes were rerun from the Studio checkout:
`wsl_bubblewrap_probe.py`, `wsl_stage_mutation_probe.py`,
`wsl_slang_lsp_probe.py`, `wsl_slang_cancel_probe.py`, and
`wsl_yosys_include_probe.py`. The generic bwrap probe passed expected
filesystem, alias, config, network, WSL interop, and double-fork descendant
negative cases with host positive controls. The stage mutation probe again
observed a host write after guest start through a guest read-only bind. Slang
again passed staged multi-file navigation and rejected outside includes via
absolute, parent-traversal, and D: DrvFs aliases; host-positive config-variable
expansion cases remained unsupported, so no denial is inferred. Cancellation
during observed 12,000-file indexing again left zero live descendants. Yosys
again parsed the staged multi-file design and rejected the three outside
include forms while host controls resolved them. All probes exited with their
expected outcomes. This is research-only and does not qualify the Studio
Windows/AppContainer broker; Slang and Yosys source sessions remain
**BLOCKED**.

### WSL inherited file descriptor probe (2026-11-13)

`wsl_bubblewrap_probe.py` now opens a unique outside-stage file before starting
bubblewrap and uses a child positive control to prove it is readable through
that inherited descriptor. With Python's normal `close_fds` setting the guest
cannot read `/proc/self/fd/N`. With an explicit `pass_fds` control, bubblewrap
preserves the handle and the guest reads the outside file despite its path
being absent from the mount namespace. The probe passed with this expected
contrast. This makes descriptor inheritance an explicit future broker launch
requirement; it does not qualify the Windows AppContainer runner.

### Windows AppContainer handle allowlist runtime probe (2026-11-13)

Added an explicit `--handle-list-appcontainer` test-only mode to the EXT01 LSP
harness. It launches only the locally built `job-handle-probe.exe` fixture
through `WindowsPinnedToolAppContainer`, which calls the shared
`WindowsSlangAppContainerRunner.RunOneShotAsync` implementation. The fixture
first returned its expected ping code inside AppContainer. Two inheritable
event handles remained open only in the host and were not included in the
runner's stdio handle list. Separate child probes reached their marker and then
terminated with `STATUS_INVALID_HANDLE`; the parent also observed both events
still unsignalled. A host positive control first proved that the same fixture
can observe an inherited event via `GetHandleInformation`; the existing native
control also verified broad inheritance and explicit allowlist behavior.

The x64 MSVC fixture build, native host control, the full scripted EXT01 suite,
and the explicit AppContainer mode passed on this Windows host. This verifies
the current shared one-shot launcher’s handle list for two handles and this
fixture; it does not test every process type, Slang duplex startup, handle races,
or arbitrary inheritance patterns. No EDA executable ran. Source execution
remains **BLOCKED** for the separate outside-stage include issue.

### WSL Yosys explicit plugin path (2026-11-13)

Added and ran `wsl_yosys_plugin_probe.py` in Ubuntu WSL2. It builds a small
test-only shared library in disposable `/tmp`; the constructor writes a marker
when loaded. Host Yosys 0.52 loaded it and produced the marker. Under the
existing bubblewrap mount policy, `plugin -i` against the same outside-stage
path exited 1 and did not write the marker into a separately bound writable
output directory. The Yosys executable SHA-256 was
`30AA795BEC7533DAC08BAD56309EDB6AC70DD33F017C28082D3C1DAE1012112F`.
The same probe also confirmed that a host-side explicit `-s` script executed a
plugin-load command and wrote its marker, while the identical script path
inside bubblewrap was unavailable and produced no marker. These are explicit
outside-stage paths only; they do not test in-stage plugin execution, implicit
plugin discovery, automatic startup configuration, other hooks or a Studio
broker. Windows Slang/Yosys source execution remains **BLOCKED**.

### Direct AppContainer LPAC file-access differential (2026-11-13)

Added `--lpac-file-probe <appcontainer-probe.exe>` to the EXT01 test harness.
With the fixture compiled for x64 (MSVC 19.44, Windows SDK 10.0.26100.0), run
`dotnet run --project tests/CircuitWeave.Studio.EXT01.Lsp/CircuitWeave.Studio.EXT01.Lsp.csproj -c Release -- --lpac-file-probe <absolute-path-to-appcontainer-probe.exe>`.
The fixture was freshly built with MSVC 19.44.35229 and Windows SDK 10.0.26100.0.
It reports only access booleans, Win32 error codes and stage byte counts; it
reads at most one byte from the outside file and never prints file contents.
The probe creates a disposable outside directory whose protected ACL grants
the current user FullControl and `ALL_APPLICATION_PACKAGES` read/execute, but
does not grant `ALL_RESTRICTED_APPLICATION_PACKAGES`. The host read succeeded;
the ordinary AppContainer read succeeded; the test-only LPAC launch denied that
file while still reading the selected stage file. Its synthetic ACL check
reported granted mask `0x4`, consistent with the opt-out principal used by the
test. No system ACL was changed.

A second LPAC direct-file control used `C:\Windows\win.ini`. That file still
opened successfully. Its DACL on this machine explicitly grants both All
Application Packages and All Restricted Application Packages read/execute, so
the LPAC result is expected for this object. This is a concrete counterexample
to treating LPAC as a complete outside-stage filesystem boundary; the source
gate stays **BLOCKED**. The test-only flag is not enabled in Studio. The probe
and its limits are in the EXT01 harness; the complete scripted contract suite
also ran in the same command.

### Experimental Windows BFS API probe (2026-11-13)

Added a research-only `--bfs-sandbox-probe <bfs-file-read-probe.exe>` path and
native fixture. The fixture checks host access to `win.ini`, a synthetic
outside file readable by `ALL_APPLICATION_PACKAGES`, and a selected stage file;
it records only open/read Win32 error codes and reads at most one byte. The
probe loads the API from System32 `processmodel.dll` using
`LOAD_LIBRARY_SEARCH_SYSTEM32`, supplies an explicit Unicode environment and
does not inherit handles. A pinned copy of the MXC v0.8.0 SBOX FlatBuffer schema
is test-only; FlatBuffers `flatc` in Ubuntu WSL was used to validate the
schema and compare its canonical field layout.

On Windows 11 build 26100 (`processmodel.dll` 10.0.26100.9818), host controls
passed. The API rejected version `0.2.0` before child creation with Win32 50
and a wrong `SBOX` identifier with Win32 13. A valid minimal AppContainer spec
created a child and denied reads to the protected user-only stage file. With
`fs_read_write` alone and then `fs_read_only` alone, the native fixture ran
under each policy. Each policy granted access to its selected test file under
a protected user-only DACL, whereas the no-BFS AppContainer control could not
read the same stage file. The test therefore observes a differential
consistent with each BFS grant. A separate report directory grants AAP Modify
so the fixture can save its error-code-only report without broadening the
selected stage paths. In each policy run the fixture also opened and read both
`C:\Windows\win.ini` and a synthetic file outside the policy paths; the
latter's protected DACL explicitly grants `ALL_APPLICATION_PACKAGES` read
access. The outside-file DACL grants the current user FullControl and AAP
read/execute. Host controls opened and read all three inputs. Thus on this
host, neither individual BFS policy overrode the ambient ACL grants used by
the outside controls. This is a concrete negative result, not a containment
pass. ACL changes affect disposable temp directories only.

The first failed `ERROR_INVALID_PARAMETER` result was a harness argument-order
bug (`reportPath` and `identity` were reversed); it was corrected before these
child runs. These tests cover one path per policy and do not cover combined
read-only/write policies, path aliases, nested paths, descendants, hooks,
network, or a real EDA tool. Windows Slang/Yosys source sessions remain
**BLOCKED**. The API is experimental and does not support inherited handles,
so a future persistent LSP design would also need separately qualified IPC.

### One-shot AppContainer environment allowlist (2026-11-13)

The existing `--handle-list-appcontainer <job-handle-probe.exe>` harness now
also launches the fixture in a host environment with two synthetic marker
variables and `PATH`, and supplies those same marker keys through
`ToolLaunchSpec.Environment`. The host fixture observes its positive-control
values. The shared one-shot AppContainer child observes neither marker nor
`PATH`; it has `SystemRoot`, `USERPROFILE` and `APPDATA` equal to the temporary
stage, while `LOCALAPPDATA`, `TEMP` and `TMP` are present under that stage.
Both unrelated inheritable
handle checks still pass in the same run. The entire EXT01 scripted suite,
native fixture build and AppContainer mode passed on this host.

This verifies the fixed one-shot launcher's generated environment block for
this fixture only. It does not test the persistent Slang duplex launcher's
environment or generalize to other runners, and it does not reduce the known
outside-file ACL gap. Slang and Yosys source sessions remain **BLOCKED**.

### BFS write-open differential follow-up (2026-11-13)

Rebuilt `BfsFileReadProbe.cpp` with MSVC 19.44 / Windows SDK 10.0.26100.0 and
reran `--bfs-sandbox-probe`. The fixture now additionally requests a
`GENERIC_WRITE` handle to the selected stage file with `OPEN_EXISTING`; it
closes the handle without writing or truncating bytes. The no-BFS AppContainer
control cannot open the user-only stage file for either read or write.
`fs_read_write` can open its selected file for write, while `fs_read_only`
cannot; both still read their selected file. This is a differential consistent
with the individual BFS grants. Both BFS children also continue to read
`win.ini` and the outside file whose ACL grants AAP read access. Therefore the
write check adds no containment guarantee and confirms the ambient-ACL gap.
The full EXT01 scripted contract suite and this native probe passed; real EDA
was not run. Source sessions remain **BLOCKED**.

### Shared AppContainer Job Object resource ceiling (2026-11-13)

The shared Windows AppContainer launcher now creates a Job Object while the
child is still suspended, applies both per-process and job memory ceilings
(compiled hard ceiling: 2 GiB), limits active processes to one, enables
`KILL_ON_JOB_CLOSE`, and assigns the child before resuming it. Failure to
create/configure/assign the job fails closed. Both the duplex source-session
path and one-shot Yosys path use this launcher. A test-only override may lower
the memory ceiling, never raise it above the compiled limit.

On this host, the native allocation fixture passed a host positive control by
committing 128 MiB. Through the production-shared AppContainer runner, the
same 128 MiB commit was refused under a test-only 64 MiB Job Object ceiling.
The EXT01 scripted contract suite and ToolProviders smoke passed after this
change. This demonstrates memory-limit enforcement for this Windows x64 Job
Object configuration, not CPU or wall-clock enforcement, child process tree
behavior, a no-network guarantee, or complete filesystem containment. A native
fixture waited for 30 seconds; caller cancellation after 500 ms terminated the
AppContainer Job Object and returned control in under five seconds. This
verifies one active-process cancellation path, not arbitrary descendant or
launch-race behavior.
Ambient AppContainer ACL access and source include escape evidence are
unchanged, so slang source sessions remain **BLOCKED**.

The test-only lower-memory override also has explicit invalid-value negatives:
zero and one byte above the 2 GiB hard ceiling both raise
`ArgumentOutOfRangeException`. Validation now runs before process creation in
both duplex and one-shot launch paths. The first version validated only while
constructing the Job Object, after creating a suspended process; its cleanup
could then report that the process had not terminated. The ordering was fixed,
and the native AppContainer harness reran successfully with both invalid
values, confirming the fixture reached neither `ResumeThread` nor allocation.
The native fixture was rebuilt with the installed MSVC toolchain and Windows
SDK headers/libraries into Temp; it is test-only and is not registered.

### WSL Slang cancellation and mutable-stage negative (2026-11-13)

Ran the research-only WSL probes against the currently extracted Linux
slang-server v0.3.1. While the actual server reported active indexing of 12,000
synthetic SystemVerilog files, the harness sent SIGTERM to the bubblewrap
process. It observed the server in the host process tree and zero live sandbox
descendants after exit. This checks one cancellation point during indexing;
it does not qualify the Studio broker, startup races, forced host termination,
or Windows AppContainer behavior.

Ran `wsl_stage_mutation_probe.py` with a barrier: after the sandbox started,
the host changed `source.sv`, then released the sandbox reader. The read-only
bind denied guest writes but the reader observed the host's new bytes. This is
a concrete TOCTOU/snapshot limitation: a read-only mount does not make the
host-owned stage immutable. A future broker must use a host-protected immutable
snapshot or equivalent handle-bound inputs before source sessions can be
considered. Both are research observations, and slang/Yosys source execution
remains **BLOCKED**.

### Windows AppContainer same-user stage mutation (2026-11-13)

Added opt-in `--stage-mutation-appcontainer <job-handle-probe.exe>` to the EXT01
research harness and extended its native test fixture with a bounded
`--read-file` mode. The probe creates a temporary stage and binary directory,
then applies the production `WindowsSlangAppContainerRunner.RestrictTree`
policy to both. A same-user host writer successfully replaced `source.sv`
after ACL setup; the shared production `RunOneShotAsync` AppContainer runner
then read the replacement through the stage ACL. The fixture had no EDA
behavior and opened only that temporary text file.

The existing scripted LSP race correctly suppresses navigation after a detected
mutation, but this native observation proves that the ACL itself does not make
the stage immutable while a tool is running. A post-run digest check can block
returned evidence, but it cannot make the tool's consumed input match the
pre-run snapshot. Source sessions remain **BLOCKED**. The next security change
must prevent or detect writes at the OS handle/ACL boundary before child
creation, then repeat this same-user writer positive control and confirm it is
denied; the source gate must not be enabled before that and the outside-include
boundary are independently resolved.

Build/run command:

```powershell
# Built JobHandleInheritanceProbe.cpp with MSVC 14.39.33519 and Windows SDK 10.0.26100.0 into $env:TEMP.
dotnet run --project tests/CircuitWeave.Studio.EXT01.Lsp -c Release --no-restore -- `
  --stage-mutation-appcontainer "$env:TEMP\cw-ext01-stage-race-20261113\job-handle-probe.exe"
```

The EXT01 scripted contract suite passed before the opt-in native probe. Four
existing CA1416 warnings remained. No slang-server or Yosys source was run.

The same probe then held a read-only `FileStream` with `FileShare.Read` on the
staged source. A new host `File.WriteAllText` attempt failed with a sharing
violation, while the AppContainer fixture still opened and read the file. This
is a promising file-content guard for the launch boundary, not an integrated
fix: it does not prevent new files in mutable directories, was not tested with
a writer handle opened before the guard, and did not protect the copied tool
tree. Do not infer full stage immutability from this candidate check.

The opt-in native fixture was rebuilt with MSVC 14.39.33519 (`/EHsc /W4
/std:c++17 /MT`) and Windows SDK 10.0.26100.0 into Temp. Fixture SHA-256:
`31EEEC2D9881D134FE17D9B5D98BECEF8B8C88A83550DD4B8DEC241BF88D1CF0`.

The same-user writer could also add a new `.sv` file after `RestrictTree`; the
AppContainer inherited the stage directory's read grant and opened that new
file. Therefore file read locks alone would not seal the workspace tree. The
candidate `FileShare.Read` experiment only denied a fresh writer open to one
already-locked file; when a writer handle existed first, acquiring the read
seal failed with a sharing violation, which is fail-closed behavior for that
file. Directory entry creation remains an observed bypass of a file-only lock.

### ACL immutability prototype cleanup failure (2026-11-13)

A test-only `OWNER RIGHTS` read-only DACL experiment was removed from the
repeatable harness after `Directory.Delete` failed with `UnauthorizedAccess`
under the same medium-integrity user token. The sample directory became
non-writable and Studio could not clean it up, so this ACL design is not
integrated and must not be applied to production stages without a tested
cleanup mechanism. The experiment left one synthetic text-only directory at
`%TEMP%\cw-stage-race-mbgo22tv.s5g`; it contains only `cw-slang-stage\injected-after-acl.sv`.
It needs cleanup from an elevated shell. No real project source or EDA binary
was placed there.

A separate native directory-handle experiment opened the stage root with
`FILE_LIST_DIRECTORY | FILE_READ_ATTRIBUTES` and `FILE_SHARE_READ`; a same-user
writer could still create a new stage entry. Directory read-share handles are
therefore not a namespace seal on this Windows/NTFS configuration. The normal
repeatable harness now contains this negative case and cleans its own stage.

### Bounded AppContainer input-tree lease candidate (2026-11-13)

Added `WindowsAppContainerReadOnlyTreeLease` in ToolProviders. It accepts a
caller-pinned exact file/directory manifest, rejects links and out-of-bound
trees (1024 entries / 16 MiB), applies owner/AppContainer read ACLs, then holds
read-share file handles and read-share directory handles for the lease
lifetime. It hashes each opened file against its supplied SHA-256 and checks
the exact tree again before returning the lease. The host user retains
directory `DELETE_CHILD` for cleanup. It is integrated into
`WindowsSlangAppContainerRunner`, with the Slang source-session gate still
**BLOCKED**.

Repeated on 2026-11-13 with the locally built `job-handle-probe.exe`. The
candidate lease denied same-user file replacement, new entry creation, file
deletion, DACL changes, and stage-root rename while the AppContainer could
still read the pinned file. A pre-existing writer prevented acquiring the
read-share guard. Stale SHA-256 and an undeclared extra file were refused.
Positive controls before sealing confirmed the legacy
`RestrictTree` ACL lets the same user replace and add files, and the AppContainer
can read those changes. A directory handle by itself did not prevent entry
creation. Barrier tests then attempted a subdirectory swap after file hashing
and before directory locking; Windows denied the same-user rename under the
new read ACL. A second barrier grew one file after initial enumeration; the
lease rejected the aggregate size before hashing beyond the 16 MiB cap. It
rehashes path-resolved content after directory locking. The run exited 0 and
removed its fresh temporary root. These tests do not cover every reparse/path
race, elevated actors, filesystem filters or arbitrary handle attacks.

The lease is now passed from `SlangSourceStage` through an internal
`ApprovedToolExecutor` launch field into `WindowsSlangAppContainerRunner` for
both one-shot definition/reference navigation and persistent LSP sessions.
Manifest hashes are computed from the already-pinned workspace text and
generated `ext01.f`/`.slang/server.json`, not discovered from the stage after
the fact. A scripted approved launch asserts that these pins reach the runner.
The broker applies the lease to both the stage and copied `slang-server.exe`
installation tree and holds both leases through child exit.
The normal runner still checks `SlangExecutionPolicy` first and that gate
remains **BLOCKED**, so this integration has compiled but has not been exercised
with a real slang-server child. Do not interpret it as resolving outside-stage
include access.

### Downloader inventory and WSL broker checkpoint (2026-11-13)

The user identified `CircuitWeave_External_Tools_Downloader\downloaded` as the
location of the additional software. A fresh read-only inventory found 293
loose `.exe` files and multiple archive/source subdirectories. The adjacent
`download-report.json` has four tool results: three downloaded artifacts
(OSS CAD Suite 2026-11-12, CIRCT firtool-1.163.0, slang-server v0.3.1) and a
Verible connection error (`WinError 10054`). These downloader outputs are not
installations or launch approvals. The primary `C:\Users\Yuriy\Desktop\CircuitWeave ExTool\installation-report.json`
continues to identify the older OSS CAD Suite 2026-11-10 install. No files in
the downloader's `downloaded` directory were executed, installed, or pinned.

Startup validation (`dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke -- --validate-startup`)
passed for the current per-user profile and primary install report: 12
declarations, all configured execution limits, GTKWave runtime pins and Yosys
runtime settings loaded; no EDA process launched. The downloader report is
artifact provenance metadata, not the Studio runtime settings JSON. Startup
does not merge it into the approved registry. First-run scaffolding and the
message-box setup guidance remain active; download/install scripts are shown as
explicit commands and are never invoked automatically.

Independent WSL feasibility review (read-only) concluded the current WSL2 plus
bubblewrap probes cannot replace the blocked Windows source broker. A host can
mutate a read-only-bound stage while the guest runs, and an explicitly passed
file descriptor exposes an outside file. The Studio approval/cancellation
bridge, matching pinned Linux executable identities, startup/termination race
coverage and complete alias coverage are absent. Linux source actions remain
research-only; ST-EXT-01/02 source gates stay **BLOCKED**. A production design
must first use a private Linux-native snapshot checked against pins, fixed
argument-vector launch, closed inherited descriptors, bounded resource use and
independent cancellation/alias/hook/config negatives.

The earlier independent review of the Windows tree lease was repeated against
the current candidate and synchronization probe. No concrete ordinary
same-user path-replacement bypass was found: after directory handles are held,
the implementation rehashes paths and verifies the exact entry set. This does
not qualify the production boundary because the source gate is still off and
the candidate has not been exercised by an actual source action. The explicit
same-leaf replacement and mid-sequential-directory-lock barriers are recorded
below as candidate-level controls.

Those two barriers are now in `StageMutationAppContainerProbe`. On Windows
x64, the same-leaf `File.Replace` attempt after pinning was denied while file
handles were held. After the first directory handle was acquired, creating a
new entry in the not-yet-locked sibling directory was denied by its ACL. Both
cases accept only denial or detection before lease return; an unnoticed change
fails the probe. The complete scripted EXT01 contract and opt-in native probe
passed (real EDA not run). The native fixture was rebuilt locally with MSVC
14.44 and Windows SDK 10.0.26100.0. EXT01 build retained four existing CA1416
warnings. This narrows the lease-candidate race gap but does not lift source
execution: the AppContainer cannot deny outside files whose ambient ACL grants
access, and no real slang-server action used the candidate lease.

The changed shared ToolProviders project was also revalidated by the EXT02
`--blocked` run against the current pinned Windows Yosys install. The real
leased `-V` action and install negatives passed; structural HDL execution
remained blocked. One existing CA1416 warning remained.

Build and repeat command:

```powershell
dotnet run --project tests\CircuitWeave.Studio.EXT01.Lsp -c Release --no-restore -- `
  --stage-mutation-appcontainer "$env:TEMP\cw-stage-race-20261113\job-handle-probe.exe"
```

Build succeeded with 0 errors and 4 existing CA1416 platform warnings. The
scripted EXT01 suite and native synthetic probe passed; no slang-server,
Yosys, or project HDL was run. The earlier failed ACL prototype's leftover
synthetic directory `%TEMP%\cw-stage-race-mbgo22tv.s5g` remains and still needs
elevated cleanup. The new task-specific native fixture remains at
`%TEMP%\cw-stage-race-20261113\job-handle-probe.exe`; an automated cleanup
command was refused by the shell policy, so it was left untouched.

### WSL live read-only mount vs Windows host writer (2026-11-14)

Investigated whether a WSL ext4 copy can resist mutation through the Windows
`\\wsl.localhost` share. A root-owned `0444` file in a `0555` directory was
still replaced by the same Windows user through UNC, so Unix mode bits alone
are **not** an immutable-stage boundary for this threat model. With a test file
held on an active read-only bind mount in the WSL namespace, a concurrent
Windows `Set-Content` through UNC failed (`IOException`); a bubblewrap child
also failed its stage write with `Read-only file system` and read the original
bytes again after a delay. The mount was shared with a separate WSL process
while its owner process remained alive; after that process exited, the
task-owned test mount and directory were cleaned up. `/root` was restored to
mode `0700` after a temporary setup mistake.

This narrows one host-mutation design question. It is now recorded as the
repeatable synthetic probe
`tests/CircuitWeave.Studio.EXT01.WslBoundaryProbe/wsl_readonly_mount_probe.py`,
which passed with a host-writer positive control and both denial assertions. It
did not stage a project snapshot, run Slang/Yosys, prove
mount-lifetime behavior across cancellation/crash, or exercise Studio's
approval bridge. The Windows writer is blocked only while the read-only mount
is held; therefore mount ownership, teardown, stale mount recovery and
independent negative tests are mandatory before any source-session gate can
change. ST-EXT-01/02 remain **BLOCKED**.

Repeat command:

```powershell
wsl -d Ubuntu -u root -- python3 /mnt/c/Users/Yuriy/Desktop/CircuitWeave-Studio-main/tests/CircuitWeave.Studio.EXT01.WslBoundaryProbe/wsl_readonly_mount_probe.py
```
### Fresh AppContainer stage/barrier probe (2026-11-14)

Repeated the native synthetic probe using the existing local helper fixture:

```powershell
dotnet run --project tests\CircuitWeave.Studio.EXT01.Lsp -c Release --no-restore -- `
  --stage-mutation-appcontainer "$env:TEMP\cw-stage-race-20261113\job-handle-probe.exe"
```

The scripted suite passed. The native probe reproduced post-ACL file replacement
and new-entry visibility. A directory `FileShare.Read` guard did not prevent a
new entry; a held per-file `FileShare.Read` denied a new same-user host writer
while allowing the AppContainer reader. The new hardlink race check created a
same-volume hardlink to an outside sentinel, attempted lease acquisition, and
observed lease refusal; however, the sentinel ACL had already changed while its
bytes remained intact. The run therefore failed closed with
`Hardlink race was unsafe: refused=True, ACL changed=True, bytes preserved=True`.
This exposed a path-based ACL side effect despite later rejection. The lease
implementation was then changed to open, hash, and pin every file first; reject
files whose handle reports more than one hardlink; recheck link counts after the
barrier; and only then apply any file or directory ACL. Repeating the same
native probe passed: `PASS: hardlink race refused and external sentinel
ACL/bytes preserved.` The probe also passed stale hash, undeclared entry,
same-leaf replacement, size-limit, write-handle, directory, and AppContainer
read controls. A second barrier now creates an outside alias after the staged
file handle is pinned but before ACL changes; it also passed, rejecting the
lease while preserving the outside alias ACL. This closes these two tested
hardlink windows; it does not establish resistance to every possible concurrent
filesystem race or qualify the Slang process boundary. EXT01 source execution
remains **Blocked**.
Only the temporary probe fixture/tree was involved; no EDA or user project was
executed.

**2026-11-14 repeated-run follow-up.** The shared pinned-tool runner now copies the exact host-manifest tree into a fresh invocation-private temp stage, hashes each copied file, and leases that copy for the child lifetime. A fresh three-launch AppContainer handle-list smoke against one persistent source stage passed; its undeclared-entry control was refused before launch. The AppContainer received only allowlisted stdio handles and the reduced environment. The native stage/barrier probe and pinned Yosys `--blocked` suite also passed; Yosys `-V` completed twice through fresh private source stages while source execution remained blocked. This addresses the repeated-run ACL failure for the shared pinned-tool runner, but does not establish source-tree race freedom or qualify the Slang/Verible confinement boundary. The native probe was subsequently rebuilt with explicit Windows SDK include/lib paths; its current production-runner ACL differential remains negative, as recorded below. Keep ST-EXT-01/02 gates **Blocked**.

### Fresh native probe and pinned Verible (2026-11-14)

The earlier failed Slang smoke used the wrong native helper and then rejected the correct helper's extended output line. The helper was rebuilt from the repository's `AppContainerProbe.cpp` with the installed MSVC 14.39 toolchain and Windows SDK 10.0.26100 headers/libraries; no source file was altered for the build. Its one-shot version-mode AppContainer run passed: `read=1 write=1 child=1 network=1 outside_open_error=5 outside_read_error=0`. The harness now checks the extended fields instead of requiring an exact shorter string. This is synthetic confinement evidence only. The real pinned `slang-server.exe` was checked by the fail-closed `--slang-blocked` command and no LSP child was started.

The actual installed Verible lint pin (`v0.0-4298-g085eef05`, SHA-256 `ECC0944BF9E16D5037C8B4A26CC025685092BDB724A8846F35E392B19C874586`) passed the live approved lint smoke through the invocation-private stage and AppContainer: syntax and style findings, clean empty stdout, existing/missing absolute-include equivalence, consent, stale pin/version/path, invalid UTF-8, cancellation, deadline, and source-mutation controls. The actual formatter pin with SHA-256 `D8A01A12969DD75ADEFD7302430466C829BDE055878A6C3A0ADCB1941FDD8613` passed the live formatter preview/no-rewrite, invalid input, cancellation, deadline and stale-source suite. The include equivalence is not a filesystem-read denial proof.

The synthetic native probe also passed the dedicated lint and formatter AppContainer smoke: outside file open returned error 5, stage write and child were denied, and the formatter test's timeout, cancellation and output-quota controls passed. The `AppContainerProbe.cpp` fixture copy was temporary and removed after these runs. These checks strengthen the process-boundary evidence for the tested runner configuration; real Slang LSP and source execution remain **Blocked**, and this does not qualify every filesystem race, hooks, crash cleanup or elevated actor.

**Actual pinned slang-server version action (2026-11-14).** Added `--slang-pinned-version <exe> <sha256>` to the EXT01 harness. The currently pinned `slang-server.exe` (`0.3.1+2ad996f`, SHA-256 `B257EFD3177ADF7360B942179FB8083E5ED1A37186304F23595F20CA2E73B9F3`) returned its expected version twice through `WindowsSlangVersionAppContainerRunner` on the same source stage; the unsafe `--help` action was refused. This confirms the exact pinned binary can start for its approved version query with the invocation-private stage/installation leases. It does not start the duplex LSP server or qualify source include isolation; source sessions stay **Blocked**.

### Current production-runner ACL differential: outside-stage read remains possible (2026-11-14)

Added `--appcontainer-file-acl-probe <native-fixture.exe>` to the EXT01 harness. It first reads one byte of `%WINDIR%\win.ini` from the host as a positive control, then passes the same path only as inert fixture input to the actual `WindowsSlangVersionAppContainerRunner` using its normal one-shot AppContainer launch and invocation-private stage. The native fixture prints no file contents; it reports access booleans/error codes only. On this machine it reported `outside_open_error=0 outside_read_error=0` in the AppContainer, while its controls still reported stage write, child creation and loopback denied. `Get-Acl $env:WINDIR\win.ini` independently showed inherited ReadAndExecute grants to both `ALL_APPLICATION_PACKAGES` and `ALL_RESTRICTED_APPLICATION_PACKAGES`. Thus the invocation-private copy and stage ACL protect the selected input tree but do not create a complete filesystem boundary around the process: ambient ACL grants allow outside reads. This reproduces the known concern through the current production-shared one-shot AppContainer policy, but it does not show that a real slang-server include consumed the file. Do not enable source sessions based on this probe. ST-EXT-01 source execution remains **BLOCKED** until a boundary denies these ambient reads and independent real-tool tests cover includes/index/config/hooks, races and lifecycle.

### Handle-bound DACL follow-up (2026-11-14)

`WindowsAppContainerReadOnlyTreeLease` now opens the directory tree root-first and pins each file with `GENERIC_READ | READ_CONTROL | WRITE_DAC`, `FILE_SHARE_READ`, and `OPEN_EXISTING`. The final path component is opened with `FILE_FLAG_OPEN_REPARSE_POINT`, then its handle attributes are checked to reject a reparse point. It constructs the same restricted DACLs, rejects a null DACL, and applies each ACL using `SetSecurityInfo(SE_FILE_OBJECT, DACL_SECURITY_INFORMATION | PROTECTED_DACL_SECURITY_INFORMATION)` on that pinned handle. No ACL update re-resolves a stage pathname. Directory and file DACLs are set individually while their handles are held; this avoids relying on parent inheritance propagation while child handles deny write/delete sharing.

The stage-mutation probe gained a barrier immediately before the first ACL update. At that point it attempts to delete the pinned staged leaf and replace it with a hardlink to a separate external sentinel. NTFS denied the substitution; the legitimate lease succeeded and independent checks found the sentinel DACL and bytes unchanged. Existing before-pin and after-pin hardlink positives/refusals, stale/missing/extra entries, path replacement, size bounds, AppContainer read, and cleanup controls also passed. A junction-capable final-component reparse-point race now has a positive control: the test created a directory junction to an outside sentinel directory, verified it could read the matching fixture through the junction, then replaced the validated stage root at the barrier. The no-follow pinned-root open rejected the reparse handle; the lease refused and independent checks found the outside file/directory DACLs and bytes unchanged. The junction was explicitly removed and the stage restored. The hardlink and root-junction controls passed on two consecutive full native stage-mutation runs. A pre-ACL cancellation barrier also canceled after all pins were acquired; the lease aborted and the pinned file's DACL and bytes remained unchanged in the subsequent run. This closes the tested hardlink and root-junction ACL retarget windows; it does not qualify every filesystem race or create a filesystem boundary around the process.

After the change, the actual pinned Slang `--version` action passed twice and its unsafe/source action remained blocked. The actual pinned Yosys `-V` action and `--blocked` matrix passed, including changed/missing DLL, wrong PE/name, cancellation and script/plugin/Tcl/Python hook refusals. Actual pinned Verible lint and format live suites passed through the same shared lease, including include fixtures, stale identity/source, cancellation, timeout, and no-source-rewrite controls. A freshly built synthetic `AppContainerProbe.cpp` fixture was run through the production-shared Slang version runner: the host positive control and AppContainer both read `%WINDIR%\win.ini` (`outside_open_error=0`, `outside_read_error=0`); write, child and loopback controls remained denied. Therefore ambient outside reads remain the primary filesystem blocker and ST-EXT-01/02 source execution remains **BLOCKED**.

Implementation used the documented handle-based `SetSecurityInfo` API and non-null DACL; see [Microsoft SetSecurityInfo](https://learn.microsoft.com/en-us/windows/win32/api/aclapi/nf-aclapi-setsecurityinfo) and [security descriptor operations](https://learn.microsoft.com/en-us/windows/win32/secauthz/security-descriptor-operations). These API guarantees do not establish the broader containment claim.

The synthetic fixture was compiled from the repository's `AppContainerProbe.cpp` with local MSVC 14.52.37025 / Windows SDK 10.0.26100.0 under `%TEMP%\cw-ext01-handle-acl-20261114`; it was used only as the ACL differential fixture, not as an EDA. No process remains loaded from that directory. Cleanup was rechecked on 2026-11-14: the directory contains only `appcontainer-probe.exe` and the copied helper named `slang-server.exe`, both 331,264 bytes. The explicit recursive removal was again rejected by automatic policy review as `blocked by policy`; no alternate deletion path was attempted, so the copies remain.

### Directory-handle type confusion regression (2026-11-14)

Independent review noticed that `FILE_LIST_DIRECTORY` overlaps `FILE_READ_DATA` for ordinary files. The lease rejected reparse-point handles but did not verify that a handle opened as a directory actually had `FILE_ATTRIBUTE_DIRECTORY`; a raced directory-to-hardlink replacement could therefore reach the later directory DACL update. `RequireHandleType` now rejects both directory handles without the directory attribute and file handles with it, before any ACL mutation.

Added a deterministic Temp-only barrier case: after exact tree enumeration, replace an expected empty child directory with a hardlink to an outside sentinel file. The test first verifies hardlink support and reads through a positive-control alias. It requires the specific wrong-filesystem-object-type refusal and asserts that the barrier immediately before ACL application was never reached; independent sentinel DACL SDDL and bytes were identical before and after. The full `--stage-mutation-appcontainer` run also passed its prior file/hardlink/junction, cancellation, size, stale, and AppContainer read controls, as well as the EXT01 scripted contract suite; no EDA executable was run by that probe.

The EXT01 Release build passed with zero errors and four existing CA1416 warnings. The exact current profile-pinned Yosys executable (`D97C400B77E048B1EC4578FAFFED4C6D40C33BEFB2AAE30AD82AF85F635ADF41`) also passed its `-V` version-only path through the shared lease twice; the harness's source, script/plugin/Tcl/Python hook, changed/missing DLL, PE/name, and cancellation refusals passed. This strengthens only the tested handle type and lease cases. Ambient AppContainer ACLs still allow reads such as `%WINDIR%\win.ini`; ST-EXT-01/02 source execution remains **BLOCKED**.

```powershell
dotnet build tests\CircuitWeave.Studio.EXT01.Lsp\CircuitWeave.Studio.EXT01.Lsp.csproj -c Release --no-restore
dotnet run --project tests\CircuitWeave.Studio.EXT01.Lsp\CircuitWeave.Studio.EXT01.Lsp.csproj -c Release --no-build --no-restore -- --stage-mutation-appcontainer "$env:TEMP\cw-stage-race-20261113\job-handle-probe.exe"
$profile = Get-Content -Raw "$env:LOCALAPPDATA\CircuitWeaveStudio\external-tools.local.json" | ConvertFrom-Json
$yosys = $profile.tools | Where-Object id -eq 'oss-cad-suite'
dotnet run --project tests\CircuitWeave.Studio.EXT02.YosysInstallation\CircuitWeave.Studio.EXT02.YosysInstallation.csproj -c Release --no-restore -- $yosys.executable $profile.yosysRuntime.libraryDirectory --blocked
```

The Studio directory has no `.git` metadata, so this local change could not be associated with a remote head or a fresh GitHub Actions run. The Release project build and local Windows native/pinned-tool checks above are not CI evidence.

### Partial-DACL cancellation cleanup follow-up (2026-11-14)

Extended the test-only lease barrier so `StageMutationAppContainerProbe` can cancel immediately after the first pinned file's DACL has been applied. The Windows x64 probe passed: cancellation was observed before directory ACL application, the pinned source bytes remained readable, and the host removed the partially restricted temporary tree. This closes only that injected cancellation/temporary-tree cleanup case; it does not test forced process termination, runner crash cleanup or a real Slang LSP workload. The same rerun confirmed the hardlink/junction sentinel controls and existing positive controls still pass. AppContainer still reads `%WINDIR%\win.ini` through ambient system ACLs, so source/LSP stays **Blocked**.

Fresh verification commands:

```powershell
dotnet build tests\CircuitWeave.Studio.EXT01.Lsp -c Release --no-restore
dotnet run --project tests\CircuitWeave.Studio.EXT01.Lsp -c Release --no-build --no-restore
dotnet run --project tests\CircuitWeave.Studio.EXT01.Lsp -c Release --no-build --no-restore -- --stage-mutation-appcontainer "$env:TEMP\cw-stage-race-20261113\job-handle-probe.exe"
```

The build had four existing CA1416 warnings and no errors. The appended probe output is a test fixture result, not evidence that an EDA source action ran.

### Test-only LPAC token effective-access observation (2026-11-14)

`--lpac-file-probe` now opts into the shared runner's test-only token
observation for ordinary AppContainer and requested-LPAC fixture processes.
Before resuming the helper, the runner reads that exact child process token,
duplicates it for `AccessCheck`, and tests a memory-only descriptor with
separate access bits for AAP and ARP. The fixture requires ordinary
AppContainer effective grants `0x6` and LPAC grants `0x4`. Its fresh Release
run observed those exact values: ordinary AppContainer receives both
synthetic SID grants; LPAC opts out of AAP but keeps effective ARP access. The
native process controls independently showed ordinary AppContainer reading an
AAP-only scratch sentinel, LPAC denying it with error 5 while reading the
staged source, and LPAC opening `%WINDIR%\win.ini` through its retained ARP
ACE. `GetTokenInformation(TokenGroups/TokenRestrictedSids)` did not enumerate
the AAP/ARP entries, so the effective `AccessCheck` is the meaningful
observation; it does not establish where Windows internally composes those
effective grants. No EDA executable ran. This rules out treating LPAC's AAP
opt-out as denial of ARP-only ACLs; source gates remain **Blocked**.

The next test-only candidate is an additional restricting-SID composition that
preserves access to the invocation-private AppContainer package tree while
denying files accessible only through ambient system ARP grants. It must be
created from/for the actual child identity, inspected, and verified with real
file-open controls before further boundary claims. Microsoft documents LPAC
creation using the AAP opt-out process attribute and documents that restricted
tokens perform a second SID access check; neither document establishes this
proposed composition as a supported process boundary:
[LPAC launch guidance](https://learn.microsoft.com/en-us/windows/win32/secauthz/implementing-an-appcontainer),
[restricted tokens](https://learn.microsoft.com/en-us/windows/win32/secauthz/restricted-tokens).

### Restricted-SID composition follow-up (2026-11-14)

The next explicit probe derived a token from the actual suspended LPAC child
token and attempted `CreateRestrictedToken` with the AppContainer package SID
as its only restricting SID. Windows returned `ERROR_INVALID_PARAMETER` (87).
The same request against the host process token also returned 87. A second
test-only derivation used `SidsToDisable` for
`ALL_RESTRICTED_APPLICATION_PACKAGES`; the API returned a token, but effective
file opens remained AAP-only=denied (5), ARP-only=allowed (0), dual-grant
`win.ini`=allowed (0), staged=allowed (0). Therefore it did not close the
outside-read path. Ordinary AppContainer positive controls read both scratch
files; host controls read both scratch files and `win.ini`.

An existing host restricted-token positive control with a synthetic ordinary
restricting SID also passed: the explicitly granted scratch file was readable,
while an ordinary file, `win.ini`, `ntdll.dll`, system-directory enumeration,
registry, and KnownDll section opens were denied. This supports the generic
restricted-SID model but shows that a narrowly restricted token cannot load
normal Windows runtime files without additional grants. Adding broad `Everyone`
grants to the restricting set would need a new adversarial file matrix and does
not constitute outside-read denial. None of these probes created a restricted
child process or invoked EDA; they are effective-access diagnostics only.

The new test-only callback executes after the actual child is suspended and
assigned to its kill-on-close job, then closes the derived-token experiment
before the helper resumes. The `ERROR_INVALID_PARAMETER` branch is recorded as
a rejected candidate and the ordinary LPAC controls still run to completion.
Production source gates remain **Blocked**. Microsoft documents that unknown
SIDs in `SidsToDisable` are ignored and that restricting SIDs use a second
access check; the local matrix confirms the ARP-disable request did not remove
effective ARP access on this host:
[CreateRestrictedToken](https://learn.microsoft.com/en-us/windows/win32/api/securitybaseapi/nf-securitybaseapi-createrestrictedtoken).

### Recheck of ambient outside-read differential (2026-11-14)

Re-ran `--appcontainer-file-acl-probe` through the production-shared one-shot Slang version runner with the previously recorded synthetic native helper copy named `slang-server.exe`. The host positive control and AppContainer both opened/read one byte from `%WINDIR%\win.ini`; output contains only access/error codes. Stage write, child-process creation and loopback remained denied. The same fixture passed its identity check and ran under the expected allowlisted version action. A first attempt with the source basename `appcontainer-probe.exe` failed closed before launch on the runner's exact executable-name check. This probe confirms the known ambient ACL gap, not a real Slang include/index action; source sessions remain **Blocked**.

```powershell
dotnet run --project tests\CircuitWeave.Studio.EXT01.Lsp -c Release --no-build --no-restore -- --appcontainer-file-acl-probe "$env:TEMP\cw-ext01-handle-acl-20261114\slang-server.exe"
```

### Pinned Slang under ordinary restricted tokens (2026-11-14)

The host token experiment was extended to a process-level version-only control using the current profile-pinned `slang-server.exe` (its SHA-256 was verified before both runs). With the normal token, the process loaded the copied pinned image and Windows runtime DLLs and exited 0. With a generic random-SID-only restricted token, Windows reported only the executable image event and exited `0xC0000022` before any DLL load event. Adding the `RESTRICTED_CODE` SID kept `win.ini` denied and allowed the KnownDll section access probes, but the Slang process exited `0xC0000142` before DLL load events. Adding `INTERACTIVE` did not change that exit. Adding `BUILTIN\Users` restored reads of `win.ini`, Windows/system directories and registry keys, yet the Slang process still exited `0xC0000142`; this broader token therefore both reopens ambient reads and fails to initialize the pinned program.

These are test harness `CreateProcessAsUser` experiments with `--version`, not AppContainer launches or approved production actions. Each probe has a 10-second process deadline; the full-token control and token variants all terminated, their temporary copies were removed, and no Slang process remained. The results show that the tested generic restricted-token variants cannot yet provide both runtime startup and the required outside-read denial. They do not prove a production boundary or permit source sessions.

### Pre-job suspended-child cleanup regression (2026-11-14)

A fresh temp audit found two `cw-tool-bin-*` trees from Nov 13, each containing the same `job-memory-limit-probe.exe` SHA-256 (`5CB360...3297ABF`). Restart Manager associated them with PIDs 6112 and 28592; command lines were the synthetic `--allocate 134217728` fixture, parent processes were gone, and each only thread was suspended. This matched an early-failure gap: `RunOneShotAsync` creates the process suspended before token verification and job assignment, but cleanup previously only attempted `TerminateJobObject` when a job handle existed. If verification/job setup failed, the child could survive suspended while its runner temp tree was left behind.

`EnsureProcessTerminated` now handles both cases: terminate the job where assigned, otherwise terminate the suspended process handle directly; wait for exit and retry direct termination if needed. A test-only post-create/pre-verification failure hook now confirms cleanup after an injected error while the child is already job-assigned. Fresh EXT01 Release `--job-memory-appcontainer` passed: 128 MiB host positive, 64 MiB AppContainer job limit negative, invalid ceilings refused before resume, injected failure killed the suspended child and removed its exact runner install directory, and cancellation killed the job. The two verified old helper processes were terminated and their exact temp trees removed only after checking owner, one-file contents, matching test-fixture SHA, exclusive-open, and no matching live process. No helper/Slang/Yosys processes or `cw-tool-bin-*`/`cw-slang-bin-*` trees remained afterward.

The process-creation gap is now closed through atomic Job Object membership, and a supervised process-kill control is recorded below. Production recovery after host/system termination is still absent: the test-only reaper is not startup recovery, and broad stale-resource scanning remains unsafe without durable ownership metadata. Slang/Yosys source execution remains **Blocked** due ambient ARP reads and unqualified filesystem boundary.

### Atomic Job Object assignment and owner-crash probe (2026-11-14)

The runner now creates/configures the kill-on-close Job Object before process creation, passes its non-inheritable handle in `PROC_THREAD_ATTRIBUTE_JOB_LIST` (`0x2000d`), and verifies `IsProcessInJob` immediately after `CreateProcessW` returns—before AppContainer token checks and before `ResumeThread`. The existing inherited-handle allowlist still contains only the three redirected pipes. The job attribute list and handle stay alive through process creation. Windows documents the attribute as assigning jobs at process creation; see [UpdateProcThreadAttribute](https://learn.microsoft.com/en-us/windows/win32/api/processthreadsapi/nf-processthreadsapi-updateprocthreadattribute), [Job Objects](https://learn.microsoft.com/en-us/windows/win32/procthread/job-objects) and Microsoft's [direct job creation guidance](https://devblogs.microsoft.com/oldnewthing/20230209-00/?p=107812).

EXT01 `--job-memory-appcontainer` now launches a dedicated child host that opens an inert `job-memory-limit-probe.exe --wait` only inside the production-shared AppContainer runner. A test-only record captures the exact install/private-stage/profile paths; after the callback proves the child is still suspended, the supervisor kills only the runner host (`Kill(entireProcessTree: false)`). The child exited after the host's last job handle closed. The test-only supervisor then deleted only the recorded profile and temp paths, refused cleanup while the child PID was alive or paths/profile/content did not match, and confirmed an unrelated temp sentinel survived. The command passed along with host-positive allocation, AppContainer memory-limit, invalid-limit, injected post-create failure, and cancellation controls. The same release rerun of `--lpac-file-probe` passed its full matrix and still read `%WINDIR%\\win.ini`; pinned Slang `--version` and Yosys `-V`/blocked injection suites passed under the new process attribute list.

This proves the tested host creates the suspended process already in the kill-on-close job and that forced runner-host death terminates its child. It **does not** implement production journaled recovery: a real crash still skips `finally` and leaves the exact install/stage/profile artifacts until a user/OS cleanup. The test harness's manual reaper is not product behavior. No independent source filesystem boundary exists, so Slang/Yosys source actions remain **Blocked**.

### Production one-shot run journal and crash recovery (2026-11-14)

This is the current recovery status and supersedes the earlier checkpoint above,
which correctly recorded the then-manual test reaper as non-production behavior.

The shared one-shot AppContainer runner used by Slang version checks, Verible
lint/format and Yosys now journals only runner-owned resources. It creates a
per-user journal under `%LOCALAPPDATA%\CircuitWeaveStudio\appcontainer-runs`,
with a protected current-SID DACL. Network-backed LocalAppData is refused. Each
run holds `active.lock` with `FileShare.None`; a bounded `run.json` is replaced
atomically and flushed before resource side effects. The record contains the
run ID, current SID, owner PID and process creation time, optional child PID and
creation time, exact generated profile name, and exact `install`/`stage` paths
plus expected file/directory sets and pins. Executable/runtime and private
input copies now live under that isolated per-user run directory, not the
caller source stage.

The sequence records the intended install directory before creating it,
records the exact profile name before `CreateAppContainerProfile`, and records
the private-stage manifest and destination before copying. After process
creation, the runner records PID/start identity after `IsProcessInJob` and
before `ResumeThread`; atomic job assignment still covers a host death before
that callback. Recovery runs at Studio startup and again before each one-shot
run. A locked row is active and skipped. An unlocked row is cleaned only after
schema/SID/path validation, child-liveness check, direct journal-entry type and
name validation, no-reparse traversal, manifest-subset validation (for a crash
during copy), and per-tree byte limits. Missing resources and profiles are
idempotent; unexpected names, types, links, malformed records or a live child
retain the row for retry/inspection. The caller-owned
`launch.WorkingDirectory` is never a recovery target. This per-user DACL does
not claim protection from malicious code running as the same SID.

Fresh verification:

Build the inert `JobMemoryLimitProbe.cpp` fixture with the local Visual Studio
x64 C++ toolchain and installed Windows SDK into the shown temporary path. It
implements only bounded memory allocation and a timed wait; it is not an EDA
program.

```powershell
dotnet build tests\CircuitWeave.Studio.EXT01.Lsp\CircuitWeave.Studio.EXT01.Lsp.csproj -c Release --no-restore --nologo -v minimal
$fixture = Join-Path $env:TEMP 'cw-job-memory-journal-retest\job-memory-limit-probe.exe'
dotnet run --project tests\CircuitWeave.Studio.EXT01.Lsp\CircuitWeave.Studio.EXT01.Lsp.csproj -c Release --no-build --no-restore -- --job-memory-appcontainer $fixture
$profile = Get-Content -Raw (Join-Path $env:LOCALAPPDATA 'CircuitWeaveStudio\external-tools.local.json') | ConvertFrom-Json
$yosys = $profile.tools | Where-Object id -eq 'oss-cad-suite'
dotnet run --project tests\CircuitWeave.Studio.EXT02.YosysInstallation\CircuitWeave.Studio.EXT02.YosysInstallation.csproj -c Release --no-restore -- $yosys.executable $profile.yosysRuntime.libraryDirectory --blocked
$verible = $profile.tools | Where-Object id -eq 'verible'
dotnet run --project tests\CircuitWeave.Studio.EXT01.Lsp\CircuitWeave.Studio.EXT01.Lsp.csproj -c Release --no-build --no-restore -- $verible.executable $verible.version $verible.sha256
dotnet run --project tests\CircuitWeave.Studio.ToolProviders.Smoke\CircuitWeave.Studio.ToolProviders.Smoke.csproj -c Release --no-build --no-restore
dotnet build src\CircuitWeave.Studio.WinUI\CircuitWeave.Studio.WinUI.csproj -c Release --no-restore -p:Platform=x64 --nologo -v quiet
```

All listed commands passed on this Windows host (EXT01 build had four existing
CA1416 test-source warnings; WinUI build had 0 warnings/errors; ToolProviders
smoke passed 118 assertions). The native fixture was a locally built inert
`--wait`/memory helper, not EDA. Crash controls proved active-lock refusal,
fail-closed normal cleanup with retry in the same live process, retention of
null and negative-owner-PID records and unknown sentinels, owner death after a
fully materialized suspended child, and owner death after only the first of two
private-stage files was copied. Recovery removed the exact profile and private
trees, preserved the caller source stage and unrelated temp sentinel, and
passed idempotent retry. Pinned Yosys `-V` passed twice through the journaled
nine-file lease; source/hook injection remained blocked. Verible passed current
real lint scenarios. This closes one-shot resource recovery for the tested
current-user lifecycle only; it does not qualify a filesystem boundary or
enable source sessions. AppContainer/LPAC can still read `%WINDIR%\win.ini`, so
Slang/Yosys source gates remain **Blocked**.

### Correctly quoted device-namespace include control (2026-11-14)

The Debug outside-read probe now escapes backslashes in generated SystemVerilog string literals. This corrects the previous `\\?\` test, whose source spelling was decoded as a different path. For the corrected exact `\\?\C:\...\outside.svh` path, a host file-read control succeeded, confirming the fixture exists and the device namespace is valid to Windows. The profile-pinned Slang server nevertheless reported `no such file or directory` for the include both through a test-only unconfined local runner and through the AppContainer boundary runner. This shows the pinned server cannot parse/resolve this alias and means the path is not a usable positive control for proving sandbox denial. The exact device-path case remains **Inconclusive**, not a boundary pass. The same rerun kept explicit `Access is denied` for the selected external direct path, same-volume hardlink, available 8.3 alias and verified directory junction; selected in-stage include remained the positive control. The `C:/Windows/win.ini` case remains inconclusive because the LSP client refused the unpinned returned URI before exposing server diagnostics.

The probe used only a synthetic caller tree and the exact executable/hash from the local profile. Debug EXT01 built with six existing CA1416 warnings and passed the complete scripted contract plus live probe. Release built with four existing CA1416 warnings and `--slang-blocked` confirmed the test seam is absent and production sessions refuse before execution. The run left no `cw-slang-*` fixtures or `slang-server` process. Slang/Yosys source actions remain **Blocked** pending a genuine boundary and independent negative matrix.

### Pinned Slang ambient ACL counterexample (2026-11-14)

The Debug-only outside-read probe now creates a separate synthetic header whose directory and file explicitly grant `ALL APPLICATION PACKAGES` (`S-1-15-2-1`) `ReadAndExecute`, verifies both DACLs, and includes a unique macro that makes a `leaf` definition appear in staged `top.sv`. Two positive controls succeeded: the selected in-stage include through the real AppContainer runner, and the exact same outside include consumed by the profile-pinned Slang host control. The pinned Slang AppContainer then consumed that same outside file: its LSP response contained the marker-dependent `leaf` definition and no diagnostic. This is a confirmed multi-file filesystem boundary failure for ambient ACL-readable files, not an inferred result from a path error.

The ordinary user-only outside header, same-volume hardlink, available 8.3 alias and verified directory junction continued to return explicit `Access is denied`; those negatives do not cover all ACLs. The corrected device namespace alias remains inconclusive, and `C:/Windows/win.ini` remains inconclusive because the client blocks the returned URI. The research command now exits with code 2 when the AAP-readable escape is confirmed. It uses unique Temp fixtures, a 20-second tool session bound, and exact cleanup; post-run inspection found no matching probe directories or Slang process. Production source sessions remain fail-closed and Release still omits the bypass seam. This result means AppContainer plus the current stage ACL lease is not a complete source boundary; do not enable Slang source sessions on this evidence. See also the paired Yosys result in [EXT02](EXT02_Schematic.md).

Reproduction against the profile-pinned local executable (exit code 2 is the expected confirmed-boundary-failure signal):

```powershell
$profile = Get-Content -Raw (Join-Path $env:LOCALAPPDATA 'CircuitWeaveStudio\external-tools.local.json') | ConvertFrom-Json
$slang = $profile.tools | Where-Object id -eq 'slang-server'
dotnet run --project tests\CircuitWeave.Studio.EXT01.Lsp\CircuitWeave.Studio.EXT01.Lsp.csproj -c Debug --no-restore -- --slang-outside-probe $slang.executable $slang.sha256
```

### WinUI input-state follow-up (2026-11-14)

`SlangDefinitionPanel` now guards missing source root, top module, path-list,
and HDL selection values before read-only filesystem work; buttons reflect
required input availability and access denial is reported as Blocked. Slang
server launch and live definition lookup remain disabled. **UI TODO:** perform
interactive click-through for blank, stale/missing, and denied-permission
states. The current-source Release build passed, but no UI click-through was
performed.


## WinUI path and denial UX follow-up (2026-11-14)

Static review of `VeribleLintPanel` found that nullable/blank paths could reach
`Trim()` in asynchronous format, lint, source-preview, or recheck actions, and
permission-denial exceptions needed to surface as a blocked status. Those
handlers now reject blank inputs before starting work and render
`SecurityException` as a bounded blocked message. Buttons for pin check, lint,
formatter discovery, formatting preview and source recheck reflect the required
inputs. This was compile-verified in the active WinUI Release build; no
interactive WinUI click-through was performed. Track that click-through and
verify the disabled/enabled states plus denied-path messaging on Windows as UX
debt.

### Raw entry cap in private AppContainer staging (2026-11-14)

Independent review found that input-tree staging bounded `HashSet` cardinality
instead of raw filesystem entries and silently collapsed case-only aliases.
`CopyInputTreeAsync` now increments the raw entry counter before metadata work,
rejects entry 1025, and fails on any case-insensitive duplicate file or
directory path. A local NTFS positive control enabled case-sensitive directory
semantics and proved `CaseOnly.sv` and `caseonly.sv` resolve to different bytes;
the staging helper then rejected that manifest alias. A 1025-file overflow
fixture also failed at the raw cap. EXT01 Debug scripted smoke passed; Release
build passed with four pre-existing CA1416 test-source warnings, and the
profile-pinned `--slang-blocked` guard confirmed Release omits the Debug bypass
seam and source sessions remain blocked. No EDA source action ran. This closes
the private staging enumeration cap gap only; it does not address the ambient
ACL filesystem-boundary failure.
