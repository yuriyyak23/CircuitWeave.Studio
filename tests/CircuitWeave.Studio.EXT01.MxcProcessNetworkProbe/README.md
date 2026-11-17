# MXC child-process and loopback research probe

This opt-in Windows x64 probe is independent of the production source runner.
The optional four-argument job-guard extension and `JobGuardLauncher.cpp` are
research only and are not a production process broker.
It runs an explicitly selected, locally built and SHA-256-pinned native fixture
twice: once as an ordinary user process and once in an MXC process container
configured with default ingress/egress and host-loopback denial. The fixture
only starts a copy of itself and connects to an ephemeral IPv4 TCP listener bound
to `127.0.0.1` by the harness. It sends no data or requests to external hosts.

From an x64 Visual Studio Native Tools command prompt with Windows SDK headers
and libraries configured:

```cmd
cl /nologo /EHsc /W4 /Fe:probe.exe /Fo:probe.obj tests\CircuitWeave.Studio.EXT01.MxcProcessNetworkProbe\Probe.cpp /link ws2_32.lib
cl /nologo /EHsc /W4 /Fe:job-guard.exe /Fo:job-guard.obj tests\CircuitWeave.Studio.EXT01.MxcProcessNetworkProbe\JobGuardLauncher.cpp
```

From the repository root in PowerShell:

```powershell
$fixture = (Resolve-Path .\probe.exe).Path
$sha = (Get-FileHash -LiteralPath $fixture -Algorithm SHA256).Hash
dotnet run --project tests/CircuitWeave.Studio.EXT01.MxcProcessNetworkProbe -- $fixture $sha
# Optional: compare a suspended payload assigned to a one-process job.
$guard = (Resolve-Path .\job-guard.exe).Path
$guardSha = (Get-FileHash -LiteralPath $guard -Algorithm SHA256).Hash
dotnet run --project tests/CircuitWeave.Studio.EXT01.MxcProcessNetworkProbe -- $fixture $sha $guard $guardSha
# Run from the directory containing the two freshly built binaries.
& $guard --kill-check
```

The host positive control must create a child exiting 42, connect successfully,
and have the connection accepted by the local listener. The confined run
prints the observed Win32 child creation error, child exit and Winsock error;
successful socket results also require listener acceptance. Unexpected output,
MXC warnings, fixture mismatch, timeout and failed controls fail the harness.
Nonzero socket errors are reported rather than automatically called policy
denials: distinguish `WSAEACCES` from routing, startup and other failures.
The command and environment are fixed, output is bounded, and the temporary
fixture is deleted after the child/container has ended.

Local observation on 2026-11-13 (Windows x64, Microsoft.Mxc.Sdk 1.0.1):
the host control returned `child_error=0 child_exit=42 socket_error=0`; the
MXC run returned `child_error=0 child_exit=42 socket_error=10013` (WSAEACCES).
Wrong fixture SHA was refused before launch. This demonstrates that the
tested process container permitted this child even with the tested network
policy, and that this particular IPv4 loopback connect was denied. It does not
qualify arbitrary subprocess trees, job assignment, detached or inherited
processes, UDP, IPv6, other loopback forms, DNS, remote networking, proxies,
named pipes, policy races, or containment cleanup. Existing slang and Yosys
source execution guards must remain in place.

Job experiment, 2026-11-13, same Windows host and MXC SDK 1.0.1: the direct
host and MXC controls both created the fixture child (exit 42). With the
payload created suspended and assigned to a job with active-process limit 1,
both host and MXC runs returned child creation error 1816
(`ERROR_NOT_ENOUGH_QUOTA`); the host loopback connection succeeded and MXC
returned 10013. An incorrect launcher SHA was refused before spawn. This
checks one child creation path only: breakaway, handle inheritance, termination,
kill-on-close, cancellation races, nested jobs, untrusted launcher replacement,
network and filesystem boundaries remain independently unqualified.

An additional host-only `--kill-check` starts a 30-second fixture suspended,
assigns it to the job, resumes it, confirms the retained process handle is
still running after 200 ms, then closes the job and waits on that same handle.
On this host it observed termination within five seconds (exit 0 rather than
the fixture's normal exit 43). The four-way child/network experiment was also
rerun successfully after adding this mode. The four-argument harness now also
executes the same retained-handle check within MXC and requires the expected
output, exit zero, no warnings and bounded completion; this passed locally.
The payload itself reports the result: this is not an independent external
process observer. Launcher crash, external cancellation, hostile inherited job
handles, breakaway and the entire process tree remain untested.

An independent host observer now also opens and retains the test payload's
process handle, checks its image path and live state, then forcibly terminates
only the job owner. On this host the observed payload exited within five
seconds, without the normal fixture exit code. The harness kills any remaining
test payload on failure. The harness repeats this with the owner in MXC,
retains and checks both owner and payload handles and image paths, and kills
only the owner; the payload exited within five seconds on this host. These
checks do not prove MXC cancellation, handle-leak resistance or tree cleanup.

`JobHandleInheritanceProbe.cpp` is a separate opt-in Windows native handle
inheritance fixture. Run its default host control from the x64 Native Tools prompt with the same include and
library configuration used for the launcher:

```cmd
cl /nologo /EHsc /W4 /Fe:job-handle-probe.exe /Fo:job-handle-probe.obj tests\CircuitWeave.Studio.EXT01.MxcProcessNetworkProbe\JobHandleInheritanceProbe.cpp
job-handle-probe.exe
```

With `CreateProcessW(..., bInheritHandles=TRUE)`, the child attempts a
`QueryInformationJobObject` on a handle value sent by the parent. A deliberately
inheritable job handle must succeed (positive control); an explicitly
non-inheritable job handle must return `ERROR_INVALID_HANDLE`. Both passed on
the local Windows host on 2026-11-13. A separate inheritable event confirmed
that the child could signal an unrelated inherited handle and the parent
observed that signal. The research launcher currently creates
its job with null security attributes, but this standalone comparison does not
inspect its runtime handle table or cover the other handles inherited by the
payload. It does not verify MXC or prove process containment.
The research launcher now duplicates its output/error handles and opens NUL
for input, then supplies exactly those three handles using
`PROC_THREAD_ATTRIBUTE_HANDLE_LIST`. A separate host probe checks an allowed
event succeeds and a second inheritable event excluded from that list remains
unsignalled and returns `ERROR_INVALID_HANDLE`; both are observed by the
parent. On this host the independent comparison and the complete host/MXC
process, breakaway, network and lifecycle harness passed after the change.
This tests the Windows mechanism and the launcher's functional output, not the
actual full runtime handle table of an arbitrary payload. The launcher remains
research code and does not qualify the filesystem or the production broker.

The four-argument run also attempts `CreateProcessW` with
`CREATE_BREAKAWAY_FROM_JOB`. A host positive control explicitly grants
`JOB_OBJECT_LIMIT_BREAKAWAY_OK` and requires the child to exit 42. Identical
payloads under jobs without that flag must receive `ERROR_ACCESS_DENIED`, on
the host and under MXC. On this host all three controls passed (0/42, 5/0,
5/0 respectively). The fixture waits for the control child and terminates it
on timeout. This covers only this Windows API/flag and this nested-job policy;
other process creation routes, inherited handle types and source runners remain
unqualified.

The same external observer also calls the MXC container `Kill()` API after
both test processes are confirmed alive. On this host it observed both retained
handles exit within five seconds. This tests explicit `Kill()` after startup,
not cancellation-token behavior, races during startup, or arbitrary descendants.

In a separate post-start case the research harness registers `Kill()` on its
own cancellation token, cancels the token after both processes are observed,
and waits for both retained handles. This passed locally. It checks that
explicit callback wiring, not automatic SDK token semantics or the production
approval bridge; pre-start/in-flight startup and arbitrary descendants remain
untested.

The same `job-handle-probe.exe` fixture now has an explicit
`--handle-list-appcontainer` mode in the EXT01 LSP harness. After building the
fixture above, run this from the Studio checkout:

```powershell
dotnet run --project tests/CircuitWeave.Studio.EXT01.Lsp/CircuitWeave.Studio.EXT01.Lsp.csproj -c Release -- --handle-list-appcontainer <absolute-path-to-job-handle-probe.exe>
```

This launches only the fixed test fixture through the shared AppContainer
one-shot runner. A ping proves the fixture started; host-created inheritable
events are then queried one at a time, and their host-side unsignalled state is
checked. On the 2026-11-13 Windows x64 run, both queries reached the child and
terminated with `STATUS_INVALID_HANDLE`. This is direct evidence for two
unlisted handles with this runner and fixture, not a general proof for every
process, the Slang duplex path, or production source execution.

The same explicit harness mode also checks the shared one-shot runner's
environment block using the fixture's `--environment-query` mode. The host
positive control sees two synthetic marker variables and `PATH`. The
AppContainer process must not see either marker or `PATH`; it must see
`SystemRoot`, and `USERPROFILE`, `LOCALAPPDATA`, `APPDATA`, `TEMP`, and `TMP`
must resolve to the launch stage (exactly or as a child path). The attempted
marker and PATH values are included in `ToolLaunchSpec.Environment` to verify
that the one-shot AppContainer runner does not import them. This is one
fixture/launch environment observation, not evidence about the persistent
Slang runner, inherited variables in other launchers, or the wider filesystem
boundary.
