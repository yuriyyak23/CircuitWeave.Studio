# External-tools setup

Studio does not infer launch permission from a project or from an installation
report.  The scripts below only make local setup less repetitive.

From the Studio checkout on Windows:

```powershell
# Plan only (no network or writes to the tool destination).
.\eng\external-tools\Install-ExternalTools.ps1 -Profile core

# Explicit download and extraction into the sibling Desktop\CircuitWeave ExTool.
.\eng\external-tools\Install-ExternalTools.ps1 -Profile core -Install

# Verify receipts and discovered files; -Probe explicitly runs tool probes.
.\CircuitWeave_External_Tools_Install\scripts\Verify-Windows.ps1

# Hash discovered native executables plus the GTKWave direct runtime DLL set.
.\eng\external-tools\New-ExternalToolProfile.ps1

# Exercise PE and report fixtures without launching EDA tools.
.\eng\external-tools\Test-ExternalToolProfile.ps1
```

For the first-run AppData profile created by Studio, direct profile generation
there explicitly (the script hashes executable bytes but does not launch them):

```powershell
.\eng\external-tools\New-ExternalToolProfile.ps1 -OutputPath "$env:LOCALAPPDATA\CircuitWeaveStudio\external-tools.local.json"
```

If the machine's PowerShell execution policy blocks repository scripts, invoke
the same explicit command with `powershell -NoProfile -ExecutionPolicy Bypass
-File <script>`; this is a per-process policy choice, not a system-policy
change.

`config/external-tools.local.json` is intentionally ignored by Git because it
contains machine-local absolute paths.  Its committed shape is documented in
[`config/external-tools.example.json`](../../config/external-tools.example.json).
The profile contains executable hashes (not archive hashes), and is an input
for setup/inspection only: Studio re-checks a selected binary, keeps explicit
per-action approval, timeout and output bounds, and can block unavailable or
changed tools. Source-only entries remain source-only.

Loading a local profile rejects duplicate JSON fields. Inspecting a configured
program compares the observed executable SHA-256 with that profile's pin; a
mismatch blocks forwarding that observation for setup. A match is byte identity
only and does not approve execution or authenticate the publisher. Replacing
or failing to load a profile clears the earlier displayed profile entries.
After a matching profile executable is inspected, its setup panel can be opened
without first loading the installation report; the observed ID, path and hash
must match the profile. GTKWave is a separate suite candidate and still requires
its own explicit inspection.

The inventory panel prefers `%LOCALAPPDATA%\CircuitWeaveStudio\external-tools.local.json`;
if absent, it searches for a checkout-local profile and sibling ExTool report
from the application directory, not the process working directory. These are
convenience hints: an installation elsewhere must be selected explicitly, and
neither path grants permission to run a tool. The demonstration VCD is copied
with the application and is also located relative to that directory. It is
sample data, not a simulation result; if absent, the convenience button is
disabled and a waveform can still be selected explicitly.

At Studio startup, the bounded profile JSON and its referenced installation
report JSON are loaded before the workbench opens. When the profile does not
exist, Studio creates `%LOCALAPPDATA%\CircuitWeaveStudio\external-tools.local.json`
with the schema, a conventional report path, and an empty `tools` array. It
never guesses executable paths or hashes. If either JSON is missing or invalid,
a Windows message offers to open Tool inventory and shows the explicit install
script command. Selecting Yes opens the inventory; selecting No leaves the
workbench available with the inventory button. No download, install, probe, or
EDA program is started automatically. Action arguments and execution ceilings
remain fixed in code and approval-gated; profile JSON cannot supply commands,
hooks, environment variables, or relaxed time/output limits.

Normal valid application startup performs stale AppContainer run recovery in
`Program.Main` before loading this profile. The settings loader does not perform
recovery. Diagnostic inventory validation uses its read-only inspection path,
which neither recovers private runs nor creates a missing profile scaffold.

The adjacent downloader report is optional, untrusted metadata. When a local
operator profile loads, Studio looks beside that profile's selected installation
report; before a profile is available, app-directory discovery is only a
first-run hint. Tool inventory startup distinguishes a report that was not
found, one that loaded (including a valid empty inventory), and one that could
not be read. A missing or malformed downloader report does not block the
primary profile or imply that zero tools are installed; neither its records nor
reported hashes authorize execution.

This profile is the single supported machine-local JSON settings source for
external tools. It stores executable paths, version and SHA-256 pins, plus the
typed GTKWave, Yosys, CIRCT, firtool, Graphviz, vvp, Verilator and Icarus
runtime identities where those providers need them. The installation report
is separately read as untrusted discovery metadata. Startup now checks that
every `binary-archive` declaration with an executable has a profile entry whose
ID, path and version match; an incomplete or stale set triggers setup guidance.
When OSS CAD Suite is declared, configured suite providers require their own
runtime sections and expected conventional layout. Startup passively checks
configured paths and, for providers with typed snapshots, re-captures and
compares the pinned runtime identity. Missing or changed files trigger setup
guidance while leaving Studio available; startup never launches a tool. Some
executable-only pins still require an explicit Inspect gesture to compare their
bytes. Other provider arguments,
timeouts, output/input ceilings, environment, and capability rules are fixed
in code and are not loaded from per-tool JSON; there are no supported per-tool
settings files beyond this profile. Read/initialization failures, including
security access exceptions, are reported at startup and leave launch policy
unchanged.

When the Verible installation report declares the lint executable, the profile
generator also pins a present sibling `verible-verilog-format.exe` as the
distinct `verible-format` identity. Startup requires that formatter pin to use
the exact sibling path and package version; a missing formatter does not block
lint. The formatter entry has its own executable SHA-256, while the bridge
continues to apply the shared Verible execution ceiling. This is setup identity,
not publisher authentication or runtime closure evidence.

The first-run message checks for both setup scripts in the application directory
and its nearby parents. When it finds both files, it shows commands with their
absolute paths and the actual profile output path. When Studio is a
standalone publish without the source checkout, it says the scripts are not
bundled instead of offering a repository-relative command that may not resolve.
The message only displays commands; it never launches PowerShell or a setup
script.

An optional `gtkWaveRuntime` profile section stores the selected GTKWave
library directory and the SHA-256 map/identity for `gtkwave.exe` and direct
DLLs in `bin` and `lib`. The profile also stores GTKWave's expected version in
its `tools` pin. Studio pre-fills these settings and blocks the runtime check
when any saved file differs. Regenerate the profile explicitly with
`New-ExternalToolProfile.ps1`; its `-GtkWaveVersion` defaults to the version
bundled by the pinned core installation and can be overridden for another
installation. Nested plugins and system DLLs are outside this identity.

The optional `yosysRuntime` section records the selected OSS CAD Suite library
directory, the expected Yosys version, and the executable plus eight fixed
Windows runtime DLL hashes. When the report declares OSS CAD Suite, a missing
expected Yosys version is now treated as incomplete setup and shown in startup
guidance. Studio pre-fills the directory and version, then
compares the observed executable, directory, aggregate identity, and each
declared file before it shows a matching setup result. The profile generator
defaults `-YosysVersion` to `0.70+368` for the primary package and accepts an
override; it records the pin without executing Yosys. This match does not
authorize Yosys execution; source sessions remain separately gated and
currently Blocked.

The optional `iverilogRuntime` section binds `bin/iverilog.exe`, the bounded
`lib/ivl` helper/configuration/target tree, and three GNU runtime DLLs to an
aggregate identity. The Tool Center exposes only fixed `-V` after separate
Inspect and one-use approval; the exact CLI line remains an unqualified version
observation. Compile and simulation remain Blocked. The default Icarus limit is
20 seconds, 128 KiB per output stream, 1 KiB input and 1 MiB artifact. The
committed example is a template, not a usable pin set: replace its placeholders
from the generated profile for the selected local installation.

The optional `verilatorRuntime` section pins the distinct locked-suite
`bin/verilator_bin.exe`, its sibling `lib` directory, and every direct DLL in
suite `bin` and `lib`, with deterministic aggregate identity and a candidate
CLI version label. Startup and `--validate-profile` re-hash this inventory
without launching Verilator. Tool Center registers only the fixed `--version`
action after a profile pin; a one-use explicit approval is still required and
the receipt remains unqualified. The Windows runner stages hash-checked copies
into a private AppContainer home and applies the Verilator time/output limits.
This direct-DLL inventory is not complete loader closure or source isolation;
compilation and simulation remain Blocked. The default profile limit is 15 s,
64 KiB per output stream, 1 KiB input and 1 MiB artifact.

When the profile declares `circt`, its `circtRuntime` section records `circt-opt.exe` and every direct
DLL in its selected `bin` directory, with a deterministic SHA-256 identity.
The profile generator rejects linked files, malformed/non-AMD64 PE images,
more than 32 DLLs, more than 512 MiB total, or an inventory traversal above
4096 entries. Startup reports missing runtime files; `--validate-profile`
re-hashes the current inventory without launching CIRCT. This direct-bin map
is an observation, not full plugin/dependency closure, publisher identity or
permission to execute. CIRCT profile ID is fixed to `circt-opt.exe`; other
tools such as `firtool.exe` need separate IDs. Its persisted default execution
limits are 10 seconds, 64 KiB per output stream, 1 KiB input and 1 MiB artifact.

The Windows x64 fixture smoke for the profile generator uses system PE files
as inert inputs. It covers a partial installation report, generated GTKWave,
Yosys and CIRCT identity maps, malformed and wrong-architecture executables/DLLs,
misnamed PE files, a missing pinned Yosys DLL, wrong-architecture Graphviz executable and missing Graphviz config index. Every rejected regeneration
must preserve the previous profile bytes. Run it explicitly with
`eng/external-tools/Test-ExternalToolProfile.ps1`; it does not execute EDA
programs or qualify the surrounding AppContainer boundary.

Neither bootstrap script is invoked when a Studio project is opened. Pass a
different `-Destination` or `-ExToolRoot` for a nonstandard layout.

The optional `CircuitWeave_External_Tools_Downloader\downloaded` tree is a
staging/download location, not an installation inventory. It may contain
archives, extracted tools, source trees, and stale or partial files. Studio does
not recursively import it or turn its `download-report.json` into launch pins.
Install tools into the selected ExTool destination, inspect the generated
`installation-report.json`, then explicitly generate and inspect the local
profile before enabling a supported action. Downloads alone do not become
provider registrations or approvals.

The current checked-in downloader report lists OSS CAD Suite 2026-11-12,
CIRCT firtool-1.163.0, and slang-server v0.3.1 as upstream-checksummed
archives, with Verible download error `WinError 10054`. The main ExTool
installation report still declares OSS CAD Suite 2026-11-10. The newer bundle
is not installed or registered in Studio; inspect and install it explicitly if
that version is desired, then regenerate and inspect the user-local pins.

The optional `graphvizRuntime` section binds `dot.exe`, direct DLLs in its `bin`, and every bounded file under the explicitly pinned `pluginDirectory` (the trusted `GVBINDIR`). Startup and `--validate-profile` compare the current inventory and aggregate identity; the shared host does not register Graphviz without this map, and supplies `GVBINDIR` from this trusted profile only. `New-ExternalToolProfile.ps1` emits this section only when the installation report declares Graphviz; it never infers a tool from downloader metadata or source files. Current primary and `final` reports have no Graphviz declaration, so the Graphviz-positive generator branch and real runtime remain unverified. This bounded identity is not complete Windows loader closure, publisher authentication, or process isolation; source execution safety and host UI consent remain separate requirements.

Graphviz's compiled limits are 30 seconds, 1 MiB per output stream, 4 MiB input and 4 MiB artifact. The host rechecks the selected inventory before and after each fixed version/render action; this narrows stale-runtime windows but does not remove the process-start TOCTOU or establish an execution boundary.
