# WSL bubblewrap boundary probe

These standalone Python probes investigate whether a Linux broker boundary
can be built inside WSL. They are **research only** and are not used by Studio
or connected to its approved-tool bridge. The filesystem/network probe starts
no EDA program; the separate Yosys probe runs only fixed parser commands on
synthetic HDL. Neither changes MXC, AppContainer, or source-session execution
policy.

Run from Windows after entering the WSL distribution:

```powershell
wsl -d Ubuntu -- python3 /mnt/c/Users/Yuriy/Desktop/CircuitWeave-Studio-main/tests/CircuitWeave.Studio.EXT01.WslBoundaryProbe/wsl_bubblewrap_probe.py
```

The test creates disposable files under the distro's `/tmp`, then uses
bubblewrap to expose only read-only `/usr`, `/lib`, `/lib64` and a read-only
selected stage. It asserts the process runs as UID 65534 with no effective
capabilities, the stage is readable but not writable, an outside file,
`/etc/passwd`, and `/mnt/c` are invisible, and a TCP connection to an outer
loopback listener fails. The same listener is reached before isolation as the
positive network control. `--disable-userns` and
`--assert-userns-disabled` prevent the child from creating another user
namespace, where supported by the installed bubblewrap version.

A pass covers only this host, WSL kernel, bubblewrap build, mount list, and
loopback target. The probe additionally checks an absolute symlink and a
parent-traversal symlink from inside the selected stage, verifies an outer
tool-configuration path is absent from the sandbox environment, and checks
`/root/.config` is invisible. Outer read/config controls confirm these targets
exist before isolation. It still does not establish a production boundary:
this base filesystem probe does not launch Slang/Yosys or test parser includes,
config/index/hooks, adversarial mount/path replacement, or startup cancellation.
Separate Slang probes below cover a few of those cases. A later WSL-specific
interop check is also recorded below; other Windows volume aliases and complete
interop remain open. A later process-tree check
now exercises one double-fork/setsid daemon pattern; it is not general
child-tree qualification. The existing source-session `BLOCKED` gates must
remain.

### WSL live read-only stage mount vs host writer (2026-11-14)

Run this focused feasibility probe as WSL root, with bubblewrap and Windows
interop available:

```powershell
wsl -d Ubuntu -u root -- python3 /mnt/c/Users/Yuriy/Desktop/CircuitWeave-Studio-main/tests/CircuitWeave.Studio.EXT01.WslBoundaryProbe/wsl_readonly_mount_probe.py
```

It creates only synthetic data under a disposable `/var/tmp` directory, with a
writable Windows-host positive control. It self-bind-mounts the stage read-only,
starts an unprivileged bubblewrap reader at a barrier, then tries a concurrent
Windows `Set-Content` over `\\wsl.localhost`. It requires both guest and host
writes to be denied and the reader to see identical bytes after release. The
script unmounts and removes its test directory in `finally`. It launches no
EDA binary and is not a Studio broker, project-snapshot implementation, crash
recovery test or qualification of alternate WSL aliases.

Local result (2026-11-14): positive host writer **PASS**, UNC writer
**BLOCKED**, bubblewrap guest writer **BLOCKED**, post-attempt bytes
**UNCHANGED**. Separate manual control showed Unix ownership/mode bits without
the active read-only mount did not block the Windows writer. This is synthetic
host-specific feasibility evidence; source execution remains **BLOCKED**.

## Local observation (2026-11-13)

Passed in Ubuntu 26.04.1 LTS under WSL2 kernel 6.18.58.1 with bubblewrap
0.11.1 and Python 3.14.4. The probe observed UID 65534, zero effective
capabilities, read-only stage, hidden `/mnt/c`, `/etc/passwd`, and outside-stage
file, plus `ConnectionRefusedError` from the isolated process to the host
loopback listener after its positive control had succeeded. No system packages
were installed by this probe. This is one host-side observation and not
independent security qualification of bubblewrap or any EDA program.

### WSL Windows interop visibility check (2026-11-13)

The outer WSL process first launched `/mnt/c/WINDOWS/system32/cmd.exe /c exit 0`
and confirmed its `WSL_INTEROP` socket and binfmt registration. Inside the same
bubblewrap boundary, the host interop environment variable/socket, binfmt entry,
`/init`, `/mnt/wsl`, `/run/WSL`, Windows `cmd.exe` path and Windows PATH entries
were all absent; attempting the same absolute `cmd.exe` path returned
`FileNotFoundError:2`. The probe passed with the host positive control and the
existing filesystem, network and detached-child cases. This covers one WSL
interop route on this kernel/mount list; it does not cover every Windows volume,
interop API, kernel interface or production broker integration.

The earlier run added a delayed marker experiment. An outside-host positive
control's detached child wrote its marker successfully. A detached child then
reported startup inside the PID/network/user namespace and attempted the same
write through a dedicated writable output bind after 750 ms. The bwrap command
returned and no marker appeared after a further one-second wait. At that point
grandchildren and daemonization alternatives were untested; the later,
stronger double-fork case is documented below. Startup cancellation, races and
cleanup after forced host termination remain untested.

### Double-fork daemon descendant follow-up (2026-11-13)

The generic boundary probe now uses one host-positive double-fork daemon that
calls `setsid`, ignores SIGHUP, closes stdio, writes a start marker, then tries
a delayed marker write. The host control wrote both markers. In bubblewrap the
same pattern wrote its start marker through a dedicated writable bind, then the
PID namespace exited before the delayed write; no late marker appeared after
1.5 seconds. This strengthens the prior single-child observation for one
daemonization pattern only. Other fork/clone/ptrace behavior, startup
cancellation, races and forced-host cleanup remain open.

## Yosys multi-file/include parser probe (2026-11-13)

Run the optional tool-specific probe with:

```powershell
wsl -d Ubuntu -- python3 /mnt/c/Users/Yuriy/Desktop/CircuitWeave-Studio-main/tests/CircuitWeave.Studio.EXT01.WslBoundaryProbe/wsl_yosys_include_probe.py
```

The current Ubuntu image did not have Yosys. For this experiment, Yosys 0.52
was installed from the configured Ubuntu 26.04 (`resolute`) archive with
`--no-install-recommends` (three packages, 12.9 MB download). This is a distro
research install, not the primary ExTool installation or its installation
report. The probe records the executable SHA-256 and Yosys git revision.

The outside positive control parses two staged SV files, then successfully
resolves an absolute-target symlink include and a parent-traversal symlink
include to a third file outside the stage. A further host control on 2026-11-13
resolves an absolute symlink to a uniquely created include on the separate
`/mnt/d` DrvFs volume. Under bubblewrap, the two-file hierarchy parses
successfully, while all three includes fail with tool-level `Can't open include
file` diagnostics (exit 1). This gives three observed denial forms with
matching host and in-boundary parser controls. Per-run D: files are removed
when the probe exits. It still covers only this distro Yosys build and these
path forms. It does not test Studio's pinned Windows Yosys, Slang, Yosys
plugins/configuration/hooks, arbitrary file/path attacks, WSL interop, startup
cancellation, or generated output handling. Source execution remains
**BLOCKED**.

## Alias and configuration follow-up (2026-11-13)

The probe was rerun after adding staged absolute-symlink and parent-traversal
aliases to the outside file, plus an outer-provided tool-configuration path.
Outside controls confirmed the source/config files existed. Inside bwrap both
aliases failed with `FileNotFoundError`, the environment variable was absent,
and `/root/.config` was invisible. UID 65534, zero effective capabilities,
read-only stage, hidden `/mnt/c`, outside file, blocked loopback and detached
child behavior also passed again. This remains synthetic filesystem evidence;
it does not exercise an HDL include parser, tool-specific config/indexing/hooks,
mount replacement races, other DrvFs aliases, or startup cancellation.

## ABC environment override probe

`wsl_yosys_abc_env_probe.py` checks whether this Yosys build honors an outer
`ABC` executable override by first using a benign marker stub as a host positive
control. On the current Ubuntu 0.52 binary that marker was not observed (host
Yosys exited 0), so the script prints
`ABC_override=NOT_OBSERVED_IN_THIS_DISTRO_BUILD` and skips the sandbox
comparison. This is an unsupported/inconclusive configuration for that binary,
not evidence that bubblewrap clears `ABC`. Studio's Windows runner constructs
its own minimal environment, but that remains separate implementation
evidence; no environment-hook behavior is inferred from this skipped Linux
probe.

## slang-server Linux LSP protocol probe (2026-11-13)

After downloading and extracting the official v0.3.1 Linux x64 release asset
for research, run:

```powershell
wsl -d Ubuntu -- python3 /mnt/c/Users/Yuriy/Desktop/CircuitWeave-Studio-main/tests/CircuitWeave.Studio.EXT01.WslBoundaryProbe/wsl_slang_lsp_probe.py
```

The script launches the extracted binary under bubblewrap with a read-only
synthetic source stage and basic runtime mounts. It confirms LSP initialize and
a cross-file definition from `top.sv` to `leaf.sv`. A host parser control
successfully resolves a macro defined only through an outside-stage absolute
symlink and then a relative parent-traversal symlink. The matching opened
documents inside bubblewrap receive `outside.svh: No such file or directory`
and `parent-outside.svh: No such file or directory`, plus the missing-macro
diagnostics.

A second config scenario gives `.slang/server.json` an outside-only index root
and a `builds[].command` that touches a marker. The host returns the outside
module from `workspace/symbol`; bubblewrap does not. Host and sandbox touch
controls both confirm the marker is writable and observable, but LSP
initialize and workspace-symbol query do not execute that configured command.
The server still advertises execute commands, which this probe did not invoke.
The probe also isolates each inherited config layer. With the workspace config
removed, an outside-only index in `$HOME/.slang/server.json` is found by host
Slang and not by bubblewrap with `HOME=/tmp`. A separate
`.slang/local/server.json` case uses `HOME=/tmp` on both sides; host Slang finds
the outside module through the local layer and bubblewrap does not, with logs
confirming the candidate local config was loaded.
A separate host-positive follow-up tried the documented inherited-environment
spellings `$CW_EXT01_OUTSIDE_INDEX`, `${CW_EXT01_OUTSIDE_INDEX}`, and
`$(CW_EXT01_OUTSIDE_INDEX)` against `.slang/local/server.json`; none resolved
the outside index in the pinned research binary. The earlier `env` plus
`${VAR}` attempt also did not produce a host-positive. Thus these variants are
inconclusive as sandbox denials and appear unsupported or differently handled
by this 0.3.1 build; they are not evidence that bubblewrap blocked expansion.
The [current upstream configuration docs](https://hudson-trading.github.io/slang-server/start/config/)
list all three spellings, so this
version skew itself needs qualification before relying on it. These remain
narrow observations for one WSL package and config shapes, not security
qualification. Explicit build selection, config expansion, other local-config
forms, other aliases, WSL interop, hostile descendants and cancellation remain
open; Windows source gates remain **BLOCKED**. The Linux serverInfo version
includes a trailing LF and does not match the Windows installation's version
pin.

### slang-server cancellation during indexing (2026-11-13)

Run the separate startup-cancellation experiment with:

```powershell
wsl -d Ubuntu -- python3 /mnt/c/Users/Yuriy/Desktop/CircuitWeave-Studio-main/tests/CircuitWeave.Studio.EXT01.WslBoundaryProbe/wsl_slang_cancel_probe.py
```

It creates a read-only stage with 12,000 synthetic SV files, starts the real
research Linux slang-server in bubblewrap, sends LSP initialize, and waits for
the server's active `Indexing 12000 files` log. At that point `/slang-server`
was visible in the host process tree. Sending SIGTERM to bubblewrap returned
`-15`; all host-visible descendants disappeared or became zombies within the
3-second observation window. This is one cancellation during indexing on the
WSL research setup. It does not exercise Studio's Windows AppContainer runner,
startup races before the server starts, cancellation UI/token propagation,
or every descendant/forced-host termination case; production remains
**BLOCKED**.

### D: DrvFs volume include follow-up (2026-11-13)

`wsl_slang_lsp_probe.py` now requires an available writable `/mnt/d` host
positive control, writes a temporary include containing a unique macro on that
DrvFs volume, and symlinks to it from the selected `/tmp` stage. The real
Slang 0.3.1 host parser resolved the include (no missing-file or macro error).
The same open HDL include inside bubblewrap produced a diagnostic naming
`d-drive-outside.svh` and `No such file or directory`. The per-run D: temp
directory is removed at process exit. This tests one additional mounted
Windows volume through the WSL DrvFs route, not Windows device/GUID aliases,
mount races, the Studio AppContainer broker, or production qualification.

Command: `wsl -d Ubuntu -- python3 /mnt/c/Users/Yuriy/Desktop/CircuitWeave-Studio-main/tests/CircuitWeave.Studio.EXT01.WslBoundaryProbe/wsl_slang_lsp_probe.py`.
Observed Slang version/hash: `0.3.1+` / `134f4d0b495bb271bf701b109346ee0b28a348da4388cc408e0b85c191b66459`.

### Host mutation of a read-only stage bind (2026-11-13)

`wsl_stage_mutation_probe.py` creates a read-only stage bind and a guest-side
barrier. Once the sandbox reader is live, the host changes the staged HDL file;
the guest then reads the changed bytes. Guest write is denied, but a host-side
writer can modify the stage after namespace creation and that mutation is
visible through the bind. This confirms a read-only mount alone is not an
immutable snapshot against concurrent host mutation. It is a generic WSL/bwrap
control, not the Windows AppContainer broker. Studio's source adapters remain
blocked; they need independent same-user writer/race analysis and must not infer
immutability from the sandbox's read-only view.

Command: `wsl -d Ubuntu -- python3 /mnt/c/Users/Yuriy/Desktop/CircuitWeave-Studio-main/tests/CircuitWeave.Studio.EXT01.WslBoundaryProbe/wsl_stage_mutation_probe.py`.
Result: `guest_stage_write=denied`, `host_stage_write=allowed`,
`guest_read_after_host_mutation=OBSERVED`.

### Yosys outside-stage plugin load probe (2026-11-13)

Run `wsl -d Ubuntu -- python3 /mnt/c/Users/Yuriy/Desktop/CircuitWeave-Studio-main/tests/CircuitWeave.Studio.EXT01.WslBoundaryProbe/wsl_yosys_plugin_probe.py`.
The probe compiles a tiny test-only shared library in disposable `/tmp`. Its
constructor writes a marker only when Yosys loads it. Host Yosys loaded the
plugin and created the positive-control marker. The same `plugin -i` command
inside bubblewrap named the plugin path but exited 1; the separately bound
writable output directory contained no marker. A host control also ran an
outside-stage `.ys` script that loads the plugin and observed its marker. The
same explicit `-s` script path inside bubblewrap exited nonzero without a
marker. The probe passed with Yosys 0.52, SHA-256
`30AA795BEC7533DAC08BAD56309EDB6AC70DD33F017C28082D3C1DAE1012112F`. This
checks explicit outside-stage plugin and script paths on this distro and mount
list. It does not test in-stage plugin execution, implicit plugin discovery,
automatic startup configuration, other paths, or Studio's Windows runner;
source execution remains **BLOCKED**.

The same WSL refresh reran the generic bubblewrap network/interop/alias and
double-fork child probe, Slang 0.3.1 LSP cancellation after observing active
indexing of 12,000 synthetic files, and Yosys 0.52 multi-file plus absolute,
parent-traversal, and D: DrvFs include controls. All reported their expected
positive/negative outcomes. These checks remain deliberately narrow: even a
successful Linux child-tree termination and namespace policy do not qualify
the Windows Studio runner or its AppContainer file semantics.

### Inherited file descriptor launch contract (2026-11-13)

The outer Python process opens a unique file outside the selected stage and
confirms a child can read it through the inherited descriptor. The ordinary
`subprocess.run` control (default `close_fds`) starts the same bwrap command and
the sandbox cannot read `/proc/self/fd/N`. A separate deliberate `pass_fds`
control hands that same descriptor to bwrap; the sandbox then reads the outside
file even though its path is not mounted. This is expected descriptor
inheritance behavior, not a filesystem escape in the default invocation. It
means a future launcher must explicitly prevent unapproved descriptor
inheritance. This WSL Python experiment does not inspect the Windows .NET
AppContainer runner or qualify production.

### Ubuntu WSL2 rerun (2026-11-13)

The filesystem, alias, config, interop, loopback and double-fork controls passed
again. The explicit passed-descriptor case again reported `EXPOSED`, confirming
the documented caller obligation to close unapproved descriptors. The Yosys
0.52 plugin/script probe again observed host-positive loads and bubblewrap
denials for an outside-stage plugin and explicit `.ys` hook. These remain
research-only and do not qualify Studio or Windows tool pins.
