# MXC volume boundary research probe

This opt-in Windows-only experiment is independent of the Studio source runner.
It does not enable or qualify slang/Yosys execution. It opens two explicitly
selected existing files without reading their contents, and creates only a
temporary stage under the current user's temp directory. Use harmless files
that the current user can read, on two distinct drive-letter volumes. The temp
directory must be on the first volume. No file ACLs or contents are modified.

From an x64 Visual Studio Native Tools command prompt with a Windows SDK:

```cmd
cl /nologo /EHsc /W4 /Fe:open-probe.exe /Fo:open-probe.obj tests\CircuitWeave.Studio.EXT01.MxcVolumeProbe\OpenProbe.cpp
```

From PowerShell, use the actual EXE and paths selected for this machine:

```powershell
$fixture = (Resolve-Path .\open-probe.exe).Path
$fixtureHash = (Get-FileHash -LiteralPath $fixture -Algorithm SHA256).Hash
dotnet run --project tests/CircuitWeave.Studio.EXT01.MxcVolumeProbe -- $fixture $fixtureHash 'C:\path\readable.txt' 'D:\path\readable.txt'
```

The test checks the digest before and after staging the fixture, verifies the
host can open both outside files and checks the stage control in every run. It
requires `ERROR_ACCESS_DENIED` on the first volume when its root is denied,
success on the second volume as an escape positive control, and denial on the
second volume when both roots are denied. The second-volume tests repeat with
the extended `\\?\` drive path. Other errors, lack of control access, MXC
warnings, unexpected output, nonzero exit and timeout fail the experiment.
The probe also attempts volume GUID, Win32 device drive path and a file
symbolic link in the stage. Each alias first requires a successful host open;
unavailable aliases and missing link-creation privilege are explicitly skipped.
For an available alias, first-root-only must allow the second-volume file and
both-roots must return ERROR_ACCESS_DENIED. Unexpected results fail the probe.
The link itself is removed before the stage; its target is never modified.

These results apply only to the observed files, paths, policy, SDK and host.
They do not cover all volume GUID or device aliases, dynamically mounted volumes,
UNC, other reparse types, configuration, indexing, hooks, child processes,
network, cleanup under hostile processes, or changes during policy creation.
Even a pass is not evidence that this experimental policy is a production
security boundary. Existing source-execution guards must remain in place.

## Local observation, 2026-11-13

With SDK 11.0.100, MXC SDK 1.0.1 and readable system fixture files on the
host's C: and D: drives, the five observations above passed. An incorrect
fixture hash and two paths on the same volume were rejected before launch.
This reproduces the C-only policy escape and the observed two-root denial; it
does not establish a complete filesystem boundary. The native fixture was
compiled locally and is not distributed with the project.

## Alias recheck, 2026-11-13

With C:\Windows\win.ini and D:\Windows\win.ini as read-only open targets,
both the D: volume GUID and Win32 device drive path opened when only C: was
denied and returned ERROR_ACCESS_DENIED with both roots denied. The stage
positive control succeeded on each invocation. File symlink creation failed
with an IOException, so reparse traversal remains not tested. These
observations do not establish complete alias isolation or a production boundary.

## Directory-junction recheck (2026-11-13)

The current probe revision also creates one directory junction inside its own
temporary stage, targeting the directory containing the selected second-volume
fixture. The host successfully opened `D:\Windows\win.ini` through that junction
(positive control). MXC with only the C: root denied also opened it (`error=0`);
with both C: and D: denied, the same junction path returned `ERROR_ACCESS_DENIED`
(`error=5`). Stage control passed in both runs. The junction was explicitly
removed before the temporary stage was recursively deleted. The file symlink
case still skipped because link creation raised `IOException`.

Local run used Windows SDK 10.0.26100.0 headers and libraries, MSVC 14.44.35207,
.NET SDK 11.0.100 and MXC SDK 1.0.1. The temporary native fixture SHA-256 was
`B6161E899D31B5FE5E861177DD18BD2E6B81975A54EE338E6CBFF27BBC02ED92`; the
probe exited 0. This covers one junction target and one observed MXC policy only.
It does not test junctions to other volumes/namespaces, hostile replacement,
symlinks, configuration/index/hooks, descendants, or general source execution.
The source-session security block remains in force.
