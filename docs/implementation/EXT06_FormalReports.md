# EXT06 — bounded native formal report and witness reader

> **Current reading guide (2026-11-17):** Native report intake and manifest-bound candidate handoff are read-only. Producer status and report contents remain unqualified and do not establish formal proof.
> Current adoption and pending acceptance: [roadmap](../roadmap/External_Tools_Adoption_2026-11-10.md) and [integration queue](../roadmap/External_Tools_Integration_Queue.md). Dated entries below retain their historical scope.

## 2026-11-17 picker state regression coverage

The UX11 projection smoke now covers successful formal-file selection as well
as cancellation. It verifies nested in-root files become normalized relative
paths, a new selection clears the prior captured bytes/report, the status says
no tool ran, and a file outside the validated report root is rejected. The
existing cancel case confirms the current selection and observation remain
unchanged. These deterministic helper checks do not exercise the native
Windows picker, filesystem ACL denial, Narrator or keyboard acceptance; those
remain open. No report file outside the temporary fixture was read and no EDA
tool ran.

## 2026-11-15 manifest-bound report handoff

The Verification dashboard now offers an explicit per-candidate “Inspect linked
report” action. `StudioFormalReportArtifactSelection` captures the active
project ID/revision, candidate and unique `VerificationReport` artifact ID,
absolute path, SHA-256, byte length and tool ID. The Formal Report panel hides
the tool/file pickers for this route and rechecks the current workspace, report
path, exact byte length and digest immediately before reading. A stale revision,
ambiguous manifest ID, missing/changed file or workspace warning refuses the
handoff. No executable or hook is involved.

The raw preview accepts a selected JSON report under the existing strict UTF-8,
size and display-sanitization limits. A JSON document alone is not a native SBY,
EQY or MCY run directory: arbitrary file sets produce `Blocked` with
`UnsupportedNativeReportFileSet`, while an empty snapshot remains `NotRun`.
This bounds preview and prevents a producer summary from masquerading as native
tool output. Release EXT06 passed 65 fixture/capture cases; the EXT08 formal
candidate self-test passed valid binding, stale revision, workspace warning,
duplicate report ID, changed report/receipt bytes and unknown trust-raising
field cases. WinUI3v2 Release build passed with 0 errors (146 warnings).
Producer EXT14 publication smoke passed, then a fresh synthetic producer bundle
was exported and opened by Studio's EXT08 probe end to end; the linked report
was found with matching manifest hash and length, and the candidate stayed
UNQUALIFIED / StructuralOnly / Formal NotRun. Native UIA/Narrator remains open.
No EDA tool ran and no proof was performed.

## 2026-11-15 producer-bound candidate handoff

The producer EXT14 projection now has an optional `cwstudio.formal-run-candidate/v1`
receipt for SBY/EQY/MCY. Studio imports at most eight such manifest-indexed
receipts as inert data, checks the receipt bytes and its exact report, waveform
witness and RTL artifact links against the same captured project snapshot, and
requires the raw report to repeat the same tool and `proofScopeId`. Unknown or
duplicate receipt fields, stale bytes, unsupported tool IDs and mismatched
links are rejected from the candidate view. This does not independently attest
producer build/source/tool identity or prove that the report is genuine:
candidate status remains UNQUALIFIED, workspace trust remains StructuralOnly,
and Formal remains NotRun. No SBY/EQY/MCY executable was run.

The Studio EXT08 reader self-test passed valid binding plus stale receipt,
report-byte mismatch and trust-raising unknown-field negatives. Producer EXT14
now publishes a synthetic receipt through its real snapshot publisher; Studio
EXT08 opens that same temporary manifest and verifies the indexed report and
candidate summary. This fixture confirms contract interoperability, not an
actual EDA run. The Verification dashboard projects captured formal summaries
with tool, scope and
status, and suppresses them for stale workspaces; UX11 covers both states. Native
picker/UIA acceptance and independently qualified formal scope remain open.

## Terminal record follow-up (2026-11-14)

The DONE recognizer previously accepted a truncated `DONE (PASS,` prefix.
It now requires the complete supported `DONE (STATUS, rc=<digits>)` record at
line end and blocks malformed additional DONE markers as well. Release EXT06
passed 64 fixture cases plus file capture, including truncated and mixed valid/
malformed records; no EDA tool ran. Other SBY formats remain fail-closed until
supported by independently captured fixtures. PASS remains unqualified.

## Reader refresh (2026-11-13)

The current EXT06 executable suite was rebuilt with artifacts in
`%TEMP%\cw-ext06-formal-audit` and passed all 58 fixture/capture cases. It
launched no SBY/EQY/MCY executable; native PASS remains unqualified and absent
scope remains Blocked. The run also rebuilt the shared bindings explorer after
annotating its always-throwing refusal helper with `[DoesNotReturn]`, removing
the nullable warning from `BindingsManifestInspector.CheckedText` without
changing reader behavior. Actual producer formal bundles and independent RTL,
target, manifest, tool, property and assumption anchors remain outstanding.

## Report text display hardening (2026-11-13)

Captured untrusted report text preview rejects Unicode Control, Format,
LineSeparator and ParagraphSeparator characters, except ordinary tab and line
breaks. This includes bidi controls and U+2028/U+2029, and the entire captured
text is checked before returning any page, including characters beyond the
first page. Ordinary Unicode remains supported. This affects preview only: it
does not convert or elevate formal results, and absent scope remains Blocked.
`dotnet run --project tests/CircuitWeave.Studio.EXT06.FormalReports -c Release`
passed 58 fixture cases and file capture on the local host; no EDA tool ran.

## Windows unscoped file inspection checkpoint

The WinUI **Formal report** panel can read an explicitly entered local root and
semicolon-separated relative report paths for SBY, EQY or MCY. For example,
SBY can use `status;logfile.txt`; only selected files are read. The capture
rejects path traversal, links, case aliases, network paths and the existing
snapshot size limits, copies the bytes, shows per-file and capture SHA-256, and
rechecks the files before display and on **Recheck files**. It never launches
the tools. Path checks are not handle-relative and do not eliminate races with
a hostile concurrent writer.

This UI deliberately supplies no fabricated producer scope: every result is
**Blocked**, even when the parsed raw native verdict is PASS. The panel shows
missing scope and property IDs as reasons and does not authorize witness
navigation. A digest identifies captured bytes only. The existing scoped reader
remains available to a future independently anchored CircuitWeave producer.

On Windows, `dotnet run --project tests/CircuitWeave.Studio.EXT06.FormalReports`
passed 52 existing fixture cases plus explicit local capture, unscoped PASS,
stale file, traversal, alias and cancellation checks. The WinUI panel displayed
raw `PASS`, `Blocked` and missing-anchor diagnostics for a generated test
fixture. That fixture was not produced by SBY and is not proof of hardware.
Real SBY/EQY/MCY producer bundles and independent scope pins were not available
for this check.

**Status:** candidate-only scoped result; never verification authority. Baseline reviewed: Studio main at 0cd294196861c8ca58afab57adacd3f81d2e3956; Studio PR #42/#43 merged. Existing EvidenceMetadataExplorer and formal scaffold contracts were reviewed before modifications.

### Require a complete SBY terminal record (2026-11-14)

Independent reader review found that an SBY capture with `status=PASS`, complete indexes, and a present but truncated `logfile.txt` containing no `DONE` line was returned as `Unqualified`. The parser now requires exactly one `DONE` terminal record and continues to require that its status matches the root status. Missing or duplicate terminal records are `Blocked` (`MissingSbyDone` / `DuplicateSbyDone`); a matching native PASS remains only `Unqualified`.

Added negative fixtures for a truncated PASS log and duplicate matching DONE records. The first full EXT06 run exposed a stale string-based assertion against the now-typed `YosysObservationCompletion`; updated it to assert `Kind == Stale`. The Release smoke then passed all 62 native-format fixture/capture cases, with no EDA executable launched. The authoritative `src/CircuitWeave.Studio.WinUI` Release x64 build passed with 0 warnings and 0 errors.

```powershell
dotnet run --project tests\CircuitWeave.Studio.EXT06.FormalReports\CircuitWeave.Studio.EXT06.FormalReports.csproj -c Release --no-restore
dotnet build src\CircuitWeave.Studio.WinUI\CircuitWeave.Studio.WinUI.csproj -c Release --no-restore -p:Platform=x64
```

This closes only the missing/ambiguous SBY terminal-record case. It does not provide producer-authenticated RTL/target/property/assumption scope, qualify a native PASS, or authorize witness promotion.

## Trust boundary

**CircuitWeave.Verification** alone owns the independent proof policy and evidence authority. This adapter only projects untrusted native SBY/EQY/MCY observations. It cannot produce VerifiedEvidence, change StudioDocumentTrust, accept RTL, validate mathematical proof or convert a raw PASS/exit code into a trusted result. Externally reported PASS and a fully observed MCY campaign are **Unqualified**; observable raw FAIL with a present witness can be **Failed**; missing reports are **NotRun**; malformed, stale, ambiguous, inconclusive, incomplete or unverifiable reports are **Blocked**.

The caller selects FormalReportScope **independently of report content**: RTL, source, target, producer manifest, binary SHA-256 and version, property-set digest and property/assumption/coverage/mutation IDs. ExternalFormalReportRequest repeats artifact, RTL and property-set anchors. Missing/malformed/inconsistent request pins are blocked. Snapshot digest is a deterministic content hash, **not a signature or proof**. The selected source/RTL/target/manifest/tool digests are carried as independent pins but their corresponding external bytes are **not** included in this package: matching them to CircuitWeave producer outputs remains an explicit upstream prerequisite. This component never claims those anchors were independently attested.

NativeFormalSnapshot deep-copies bytes from a previously approved immutable snapshot. Digest algorithm: SHA-256 of UTF-8 entries sorted by ordinal relative path; each entry is path + U+0000 + lowercase SHA-256(file bytes) + LF. The requested digest must equal the computed one. Never use native-report JSON, tool output or self-declared PASS as the expected digest. No snapshot filesystem scanning or automatic tool execution is implemented.

## Supported observed formats and rejected scenarios

| Tool | Supported input | Behavior | Not supported |
|---|---|---|---|
| SBY | native status, logfile.txt, referenced VCD bytes | PASS / FAIL / TIMEOUT / UNKNOWN / ERROR; failed assertion property ID, reached cover ID, relative counterexample VCD path and verified file digest | No proof semantics, no waveform decoding, no assumption inference from native log, no built-in SV parser |
| EQY | root PASS or FAIL marker; strategies/<partition>/<strategy>/status | Typed per-partition raw status, exact selected partition-set comparison and inconsistent marker rejection | No full partition.list semantics, no gold/gate equivalence verification, no strategy execution |
| MCY | captured stdout of unfiltered mcy status and mcy list | Mutation ID plus COVERED/UNCOVERED tags, cached-statistics requirement, queued/non-tagged/duplicate/incomplete campaign refusal | No SQLite database access, custom report code, MCY invocation, equivalence inference |

The optional files properties.ids, assumptions.ids, coverage.ids are **producer-side ID index files, not native SBY/EQY/MCY output formats**. If provided they must equal independently selected IDs; mismatched or duplicate IDs are blocked. If absent, IDs are explicitly **unobserved**; raw PASS does not establish a complete property set. SBY failed assertions and cover events are partial observations. EQY requires all selected partition IDs represented in strategy paths. MCY requires all selected mutation IDs and no pending tests.

Counterexample navigation uses BoundFormalWitnessNavigator with the exact witness content SHA-256, property ID, RTL digest and snapshot digest. It returns **identity-only** ExternalWitnessSelection for the existing waveform handoff. It does not launch a viewer, parse a VCD or invent a time tick/signal/source mapping. Wrong digest/property, blocked report, and absent witness yield no navigation.

## Security / permission model

Threats: forged PASS, tampered or stale native report, missing witness, inconsistent strategy status, hostile/path-traversal input, duplicate identifiers, malformed UTF-8, unbounded memory, incomplete mutations, misdeclared tool version, auto-execution request embedded in a file.

Defenses: strict format name native-v1; deep-copy at ingress; <=128 files, <=256 KiB per file, <=2 MiB total; safe case-sensitive relative paths only (no absolute/drive/backslash/dot segments); strict UTF-8; bounded regex operations (100 ms timeout); independently selected property and scope pins; native verdict never trusted. File count and byte limits are enforced before decoding, no arbitrary JSON/parser-script execution. This implementation has **no filesystem access, network access, shell, PATH discovery, native process launch, tool registry, authorization mutation, WebView2 bridge or CSP modifications**. Any external viewer must use the existing consent-approved provider and its transport gates, not this reader.

Important limitation: an external producer must independently attest scope and tool digests, including *actual* native binary and artifact sha256. A self-constructed snapshot and matching hashes are still unqualified. Parsing native output is not independent verification.

## Independent smoke tests

Own project: tests/CircuitWeave.Studio.EXT06.FormalReports. Native-*format* samples are deliberately **unqualified fixtures**, not tool-generated proof. Scenarios: SBY pass/fail/timeout/unknown/missing status, forged PASS, stale digest, wrong RTL, mismatched property index, missing witness, missing property, identity-only witness navigation, EQY pass/fail/contradictory root/partition omission, MCY complete/queued/duplicate/missing mutation, malformed UTF-8, oversized snapshots, path traversal, byte cloning, cancellation, and the pre-existing IExternalFormalReportReader adapter.

Exact reproduction commands:

~~~sh
dotnet --info
dotnet restore tests/CircuitWeave.Studio.EXT06.FormalReports/CircuitWeave.Studio.EXT06.FormalReports.csproj
dotnet build tests/CircuitWeave.Studio.EXT06.FormalReports/CircuitWeave.Studio.EXT06.FormalReports.csproj --no-restore -c Release
dotnet run --project tests/CircuitWeave.Studio.EXT06.FormalReports -c Release --no-build
~~~

This is an **executable smoke project**, matching Studio's existing smoke convention. A plain dotnet test would not execute its assertions without a test runner; only the explicit dotnet run result counts as executed assertions. Current `global.json` SDK pin: 11.0.100 (`rollForward: disable`); repository TargetFramework is net11.0 and LangVersion 15.0. Dedicated CI `.github/workflows/ext-st06-formal.yml` builds and executes on ubuntu-latest and windows-latest. No changes to common `.slnx` or `Directory.Build.props`. Historical CI observations below retain their original dates and do not describe a fresh run.

Local environment on 2026-11-11: dotnet --info -> bash: dotnet: command not found (exit 127). git ls-remote https://github.com/yuriyyak23/CircuitWeave-Studio.git HEAD -> DNS unavailable (exit 128). Therefore local restore/build/run/test and all real SBY/EQY/MCY invocations are **NOT RUN**, not PASS. GitHub Actions PR #47 was checked: ext-st06-formal runs 42911189588 and 42911521727 report failure on both OS jobs, but GitHub supplied zero job steps and no downloadable logs (BlobNotFound), so no parser build/test result can be claimed. Existing Studio main commit 0cd2941 also has failed workflow runs. CI remains an infrastructure/runner blocker, not a recorded compiler-error diagnosis. No EDA tool version or SHA-256 could be established locally.

| Tool | Linux local | Windows local | GitHub CI | Native version / digest |
|---|---|---|---|---|
| SBY | NOT RUN | NOT RUN | not executed | NOT PINNED; no binary available |
| EQY | NOT RUN | NOT RUN | not executed | NOT PINNED; no binary available |
| MCY | NOT RUN | NOT RUN | not executed | NOT PINNED; no binary available |
| .NET 11 EXT06 executable tests | NOT RUN at original authoring checkpoint (SDK absent) | NOT RUN at that checkpoint | Historical run failed before reported steps; no test execution evidence | Current global.json SDK constraint |

Release blockers: attach real independently qualified CircuitWeave producer evidence; pin exact SBY/EQY/MCY source release/commit and native binary SHA-256; prove target/source/RTL/manifest/tool scope match; record real native commands, inputs, exits, statuses and Windows compatibility; and separately review producer-owned verification authority. This PR provides **read-only candidate observations only**.

## License / SPDX / NOTICE / SBOM

Studio LICENSE is GPLv3; new C# files carry SPDX-License-Identifier: GPL-3.0-only. No new NuGet package reference, native library, EDA executable, JS, asset or third-party copied source is introduced. Component dependency delta / mini-SBOM: existing Studio EvidenceExplorer and net11 framework only. Complete repository SBOM and release NOTICE are not produced by this scoped change and are release blockers if redistribution requires them.

Upstream SBY/EQY/MCY programs are not bundled or redistributed. Their repository COPYING files provide permissive-license attribution text; for any later tool binary bundling, pin exact revisions and include corresponding notices/license texts and SBOM. This adapter needs no additional runtime EDA license permission because it never executes or redistributes their code.

## Traceable upstream references

- Studio roadmap: https://github.com/yuriyyak23/CircuitWeave-Studio/blob/main/docs/roadmap/External_Tools_Adoption_2026-11-10.md
- Studio scaffold: https://github.com/yuriyyak23/CircuitWeave-Studio/blob/main/docs/architecture/external-tools/README.md
- Producer plan (read-only): https://github.com/yuriyyak23/CircuitWeave/blob/main/docs/roadmap/09_External_Tool_Adoption_2026-11-10.md
- Native SBY trace example: https://yosyshq.readthedocs.io/projects/sby/en/stable/quickstart.html
- EQY output directory: https://yosyshq.readthedocs.io/projects/eqy/en/latest/outdir.html
- MCY commands: https://yosyshq.readthedocs.io/projects/mcy/en/stable/cmds.html
- MCY stdout format implementation: https://github.com/YosysHQ/mcy/blob/main/mcy.py

## Post-merge audit hardening — 2026-11-11

Baseline: merged [Studio PR #47](https://github.com/yuriyyak23/CircuitWeave-Studio/pull/47) and main bfdee9cb56144db1c0d786f54dcd88991a8eaf49 at audit start. Merged PR #47 had **no demonstrated successful .NET build or executed smoke assertions**; this follow-up does not claim proof authority.

### Confirmed defects and fixes

1. **SBY witness ambiguity:** previously all VCD traces were attached to the *first* failed property even when multiple failed properties were present. Such cases are now Blocked (AmbiguousWitnessProperty), without a guessed property-to-witness mapping. Root status contradicting an SBY DONE verdict now blocks (SbyLogStatusMismatch).
2. **Legacy witness leakage:** AsObservation previously returned a witness SHA-256 even when the inspection was Blocked by stale artifact expectations. Only a Failed inspection with exactly one known witness can now return that digest; navigation remains identity-only and requires the same digest and property.
3. **Partial capture mislabeled NotRun:** SBY log without status, EQY strategy files without root marker, and MCY list without status (or vice versa) now block as partial inputs. Truly empty snapshots remain NotRun.
4. **MCY campaign integrity:** reader now validates all reserved Database contains, Tagged and Queued stdout lines, numeric overflow, duplicate totals, impossible/nonzero running or queued jobs, detailed cached-result subtotals, lower-bound cached results, matching covered/uncovered tag totals, unsupported extra mutation tags, and missing/duplicate mutation IDs. Custom report lines outside these reserved prefixes remain untrusted and uninterpreted. A consistent campaign view remains Unqualified. Aggregate counts do **not** independently certify mutation-test provenance.
5. **Resource and portability bounds:** selected ID lists capped at 512 before copying; snapshots reject case-folded path collisions across Windows/Linux.

Original 34 smoke cases are extended to **52 executable assertions** in the isolated EXT06 project, including all defects above. No second executor, tool launcher, source parser, waveform engine, CSP exception or evidence authority was added.

### Reproduction and honest verification

~~~sh
dotnet --info
dotnet restore tests/CircuitWeave.Studio.EXT06.FormalReports/CircuitWeave.Studio.EXT06.FormalReports.csproj
dotnet build tests/CircuitWeave.Studio.EXT06.FormalReports/CircuitWeave.Studio.EXT06.FormalReports.csproj --no-restore -c Release
dotnet run --project tests/CircuitWeave.Studio.EXT06.FormalReports -c Release --no-build
~~~

This executable smoke suite is not run by dotnet test alone. Local dotnet --info returns **exit code 127 (command not found)**: restore/build/smoke and real SBY/EQY/MCY invocations are **NOT RUN**. Existing GitHub Actions showed failures with no accessible job steps/logs; new PR CI results must also be inspected, not assumed. None of the inline native-format fixtures are independent real producer evidence.

**Remaining blockers:** successful .NET 11 build + smoke results; real SBY/EQY/MCY tool invocations and exact binary version/digest/inputs/exit codes on supported OS; independent CircuitWeave.Verification source/RTL/manifest/target/tool qualification; validated waveform ticks/signals beyond identity-only handoff; full release SBOM and upstream notice review for any future bundled binaries. No changed third-party dependencies or new permissions are introduced.

Native format anchors: [EQY output directory](https://github.com/YosysHQ/eqy/blob/main/docs/source/outdir.rst), [MCY command reference](https://yosyshq.readthedocs.io/projects/mcy/en/latest/cmds.html), [MCY stdout implementation](https://github.com/YosysHQ/mcy/blob/main/mcy.py).

### Real Windows SBY report check (2026-11-12)

A locally generated trivial `assert(1)` fixture was run using the installed OSS
CAD Suite's `lib/python3.exe` and `bin/sby-script.py` (SBY v0.70-9-g79fc9ed),
with a short PATH containing suite bin/lib and Windows system directories.
The `abc pdr` engine produced `status` containing `PASS 0 0` and a matching
`logfile.txt`. The suite's `sby.exe --version` wrapper still failed with
`failed to create process`; this probe invoked the Python entry point directly.
The first attempt with the inherited long PATH could not locate Yosys; the
short-PATH run completed. This was a controlled throwaway fixture, not a
CircuitWeave producer proof or a Studio-launched job.

The reader now accepts the observed SBY verdict plus two nonnegative integer
timing fields, as well as the previous verdict-only format; arbitrary suffixes
remain malformed. The EXT06 console suite passed 53 cases and explicit capture.
`--real-sby-report <directory>` also captured the actual status/log and
confirmed its raw PASS remains **Blocked** without independent producer scope.
No verified status or proof authority is inferred. The generated files remain
in the temporary probe directory for local inspection.

### Real SBY FAIL and witness check (2026-11-12)

A second throwaway fixture used `assert(0)`, `smtbmc z3` and the same short
suite PATH. The bundled `yosys-smtbmc.exe` wrapper failed to create a process,
so the controlled SBY probe explicitly selected the suite Python interpreter
and `yosys-smtbmc-script.py` via `SMTBMC`. SBY produced FAIL, a native log and
`engine_0/trace.vcd`. Its summary supplies a fully qualified failed assertion;
the earlier engine message contains a source location and a parenthesized
identifier. Studio now reads the summary identifier instead of treating that
source location as a property ID. A selected mismatching property is blocked.

The EXT06 suite passed 54 cases. The optional `--real-sby-fail <directory> <expected-property-id>`
check captured the real report and VCD, mapped the exact ID and witness under
**synthetic test anchors**, and verified that the unscoped result remains
Blocked. This does not qualify the generated VCD, establish producer authority,
or enable SBY execution from Studio.

### Unscoped observations in the Windows panel (2026-11-12)

The formal report panel now shows up to 100 parsed native observations with
kind, identifier and raw status, explicitly labeled unqualified. The total
count is shown. This is display-only: absent independent scope still yields
Blocked and does not authorize witness navigation. The actual Windows UI was
checked with the local real SBY FAIL report; it displayed the failing property
ID, FAIL and Blocked. WinUI built with three pre-existing Reactor key warnings
in `WorkbenchContent.cs`.

### Real partial EQY run on Windows (2026-11-12)

The installed suite Python entry point reports EQY v0.70-2-g3301516. An
explicit throwaway equal-combinational-design probe reached partitioning via
Yosys. The original suite path contains spaces, which EQY inserted unquoted
into a Yosys plugin command; an isolated temporary junction without spaces
allowed partitioning to proceed. Strategy execution then stopped because
`make` was not found in the tested installation/PATH. No completed EQY
comparison is claimed, and Studio did not execute this job.

Real output included `partition.list`, `summary_targets.list` and
`logfile.txt` but no result marker. The reader now treats these captured files
without a PASS/FAIL marker as `PartialEqyCapture`, Blocked, rather than an
unremarkable empty result. The EXT06 suite passed 55 cases plus file capture;
`--real-eqy-partial <directory>` also checked the actual partial output. This
is not independent producer evidence or equivalence verification.

### Real MCY initialization output (2026-11-12)

Using the installed suite Python and MCY entry point, a throwaway four-mutation
fixture was initialized with a deliberately trivial tag rule and no tests.
Explicit `status` and `list -o` exports produced four `UNCOVERED` entries and
zero cached results. The EXT06 `--real-mcy-incomplete <directory>` check read
those actual files, displayed four mutation observations under synthetic test
anchors and retained Blocked with `InsufficientMcyResults`; absent producer
scope also remained Blocked. The 55 existing EXT06 cases passed. This is not a
completed mutation campaign or a CircuitWeave verification result. MCY
`--version` is unsupported in this installation; Studio did not execute MCY.

### Formal report freshness monitoring (2026-11-12)

The WinUI formal panel now attaches the existing bounded filesystem monitor to
all explicitly selected report files (up to 128), then rechecks captured
hashes before displaying them. Changes to selected files or containing
folders, or a monitoring error, clear the displayed candidate. An unrelated
file does not invalidate it. Manual byte recheck remains necessary because OS
notifications are best effort and do not prevent hostile races.

The EXT06 console suite passed 55 cases plus capture and tested selected and
unselected file notifications. A real local SBY status/log was also captured and
remained Blocked without independent producer scope. WinUI built with three
existing Reactor warnings. UI invalidation was not interactively tested in
this update; no formal tool was run by the panel and no proof authority gained.

### Explicit file selection (2026-11-12)

The formal panel can now open a multi-file picker at the validated report root.
Returned paths are mapped to distinct bounded relative paths under that root;
links, paths outside it and unsafe names are refused. Selection itself neither
reads a report nor runs a tool. Capture and freshness checks still repeat their
own path and byte validation, and absent independent producer scope remains
Blocked. Mapping tests covered ordering, duplicate and outside-root refusal;
the picker integration was subsequently checked in WinUI with a local real
SBY PASS report. Selecting `status` and `logfile.txt` returned two files;
reading them displayed raw PASS while the inspection remained Blocked because
independent producer scope and proof authority were unavailable. Selection and
reading did not launch SBY. This does not qualify the report as RTL proof.

### Portable report-path admission (2026-11-12)

Formal snapshot and file-capture paths now refuse Windows device stems such as
`CON`, `NUL.txt`, `COM1` and `LPT9`, and components ending in a dot. The rule
is applied on every OS so a snapshot cannot acquire different path identities
when moved to Windows. Normal names such as `console.log` and `COM0.txt` remain
accepted. The EXT06 suite passed 56 cases and file capture; an existing real
SBY PASS report was captured again and remained Blocked without independent
scope. No formal tool was launched by these checks.

### Captured text preview (2026-11-12)

The captured report text preview supports successive bounded 16,384 UTF-16
character pages. It does not split surrogate pairs; each page revalidates all
selected report files before and after projection. A changed sibling refuses
the page. The panel shows one page at a time and the unscoped report remains
Blocked. The EXT06 smoke covers page boundaries, an invalid offset and stale
sibling; a previously generated real SBY PASS capture also passed the existing
unscoped check. The new paging control has not been tested interactively.

The formal panel can display up to 16,384 characters of an explicitly captured
status, `.txt`, `.log`, `.list` or `.ids` file. It reads only the existing
in-memory capture, refuses invalid UTF-8, control characters, unselected files
and witness formats, and marks truncation. The selected-file monitor clears the
preview on invalidation; notification remains best effort. This raw text is
untrusted and does not authorize proof or witness navigation. The 57-case EXT06
suite and an existing real SBY report capture passed; no tool was launched.
The new preview control has not been interactively tested.

Before and after presenting captured text, the panel now rechecks all selected
report files against their captured hashes; a stale or inaccessible sibling
file clears the candidate. The EXT06 test checks a current preview and refusal
after another selected file changes. File watchers and before/after reads do not
provide an atomic filesystem snapshot; the new UI path was not interactively
verified.

Explicit report capture now copies the selected path list before validation
and asynchronous reads. A test mutated the caller's list after capture started
and confirmed the original two-file selection was retained. Mutation during
the initial copy and concurrent filesystem changes are not atomic snapshots.
The EXT06 suite and an existing local SBY report capture passed; no tool was run.

### Bidirectional bounded paging (2026-11-13)

The captured-text preview now retains the actual visited page offsets and offers
both Previous and Next controls. It does not infer a prior offset by subtracting
16,384, because a page boundary can move by one UTF-16 code unit to avoid
splitting a surrogate pair. Page history and displayed text are cleared when
the selection changes or any selected file becomes stale/inaccessible. The
EXT06 smoke passed 58 cases plus file capture; no native EDA tool ran. WinUI
Debug compiled successfully to a temporary output directory with 14 warnings
in existing components. The interactive paging/stale UI check remains
unverified: the desktop automation bridge returned `foreground window did not
report a process id` before it could click the Studio control. The raw verdict
remains unqualified/blocked without independent producer scope.

### Report paging accessibility names (2026-11-14)

Static review found that the visible Previous/Next report text buttons had no
stable UI Automation names. Added `Previous formal report text page` and
`Next formal report text page`. This addresses discoverability for assistive
technology; it does not verify the interactive page-history or stale-reset
behavior. That UI check remains outstanding, and no second UI inspection was
performed. The reader-level tests cover bounded pages, surrogate boundaries,
and stale sibling rejection.

### Main ExTool report inventory recheck (2026-11-13)

The primary `CircuitWeave ExTool` tree (excluding the separate `final` copy)
contains no native formal report markers (`status`, `logfile.txt`, EQY root
markers/partition indexes, or MCY status/list). It does contain 27 VCD witness
traces under the separately vendored WaveCrux test corpus. That corpus's own
`PROVENANCE.md` attributes the traces to SimCrux fixtures generated by
`yosys-smtbmc` under SBY/EQY on 2026-10-21, with Yosys 0.70+186, SBY
v0.70-9-g79fc9ed and EQY v0.70-1-gfb8b211. These are genuine copied witness
traces, but not complete report bundles or CircuitWeave producer scope; their
presence does not enable formal report qualification. No tool was run during
this inventory. ST-EXT-05 remains **partial** until a producer-owned bundle
provides independently anchored RTL/source/target/manifest/tool identity,
property/assumption scope and report/witness linkage.

### Native SBY fail/witness parsing checkpoint (2026-11-13)

Executed the installed OSS CAD Suite SBY 0.70 against the existing small adder
fixture in Temp. One bounded BMC run produced PASS at depth 8; a separate
assertion-negative run produced FAIL (rc=2) and `engine_0/trace.vcd`. The
Studio capture harness read the real FAIL report and bound the native property
ID to the captured VCD using a synthetic property scope. No producer-owned RTL
or property authority was supplied, so both unscoped observations remain
Blocked and this is parser interoperability evidence, not a hardware proof.

The real Windows SBY summary omits the `step N` suffix accepted by the old
parser, and reports its trace with a run-directory prefix and backslashes. The
reader now handles the summary form and strips only the selected report
root's basename before validating the captured relative path. Added fixtures
for the no-step summary and Windows path. EXT06 passed 60 cases plus explicit
real-run capture. WinUI Release build succeeded with 0 errors and 3 existing
warnings; interactive UI was not exercised.

### Windows handle-bound formal file capture (2026-11-14)

On Windows, report capture now opens each selected file with
FILE_FLAG_OPEN_REPARSE_POINT and read-only sharing, then checks the opened
handle's type, single-hardlink count, and resolved DOS path against the exact
selected path. The resolved handle path is checked again after the bounded
read. This closes the tested final-file and parent-junction replacement window
between path preflight and open, and prevents a new writer/deleter open while a
read handle is held (a competing writer-open negative was exercised while the
read handle was live). A Debug-only internal barrier injected two deterministic
post-preflight attacks: replace the selected parent directory with a verified
outside junction, and replace the selected file with a same-volume outside
hardlink. Both were refused; a normal selected in-root file remained the
positive control. The race seam is omitted from Release and reflection-checked.

The EXT06 Debug suite passed 65 cases plus file capture; Release passed its 62
portable cases and confirmed both Debug-only hook properties are absent. WinUI
Release win-x64 built successfully to an isolated Temp output (two existing
nullable warnings in PhysicalReportProjection.cs). The ordinary WinUI output build was blocked by
the already-running Studio process holding its copied EvidenceExplorer DLL;
the app was left open. No EDA executable ran.

This is not a complete hostile-filesystem snapshot: Linux retains path-based
open semantics, and Windows does not keep every ancestor directory handle
pinned. The checks are defense in depth for report inspection only; they do
not authenticate producer scope, qualify a native PASS, or change the formal
trust state.

### WSL Linux portable rerun (2026-11-14)

With .NET SDK `11.0.100` on Ubuntu 26.04, the console suite passed **62 cases
plus explicit file capture**:

```sh
dotnet run --project tests/CircuitWeave.Studio.EXT06.FormalReports/CircuitWeave.Studio.EXT06.FormalReports.csproj -c Release --artifacts-path /tmp/cw-ext06-linux-artifacts
```

The MSBuild server did not respond within its startup window; the SDK fell
back to an in-process build, after which all assertions passed. No native
formal tool ran. Linux path checks do not prove Windows handle-race safety or
producer-authenticated proof scope; native PASS remains unqualified.

### Formal panel accessibility follow-up (2026-11-14)

Per-file `Preview captured text` buttons previously shared the same UI
Automation name, so assistive-technology users could not distinguish which
selected report file each button opened. Each button now includes its bounded,
validated relative report path in its Automation name. The visible label and
read-only preview behavior are unchanged. WinUI build validation is recorded
in the current checkpoint; this source-level fix has not been click-through
tested with Narrator or another accessibility client.
### Tool Center EQY / MCY routes (2026-11-15)

The modernized Tool Center now lists SBY, EQY and MCY separately. The EQY and
MCY cards open the existing bounded formal report reader with the matching
reader profile preselected; all inputs remain explicit selected report files.
The cards have no host capability, executable arguments or launch path. A
native report `PASS` remains unqualified and cannot establish formal proof.
UX11 projection smoke covers the distinct routes and capability absence. The
format switches are disabled during an active operation so only the explicit
Cancel action interrupts a read. Interactive picker behavior remains open.

### Historical producer-scope audit (2026-11-15; superseded by the handoff below)

At the time of this audit, CircuitWeave EXT14 projected SBY/EQY/MCY declarations
with producer-supplied `ProofScopeId`, tool/source/RTL pins and raw report
metadata, but Studio had no consumer for an unindexed projection. The audit
correctly required an optional formal-run candidate receipt and manifest-indexed
report/witness artifacts, while warning that a scope token is not proof. Its
statement that the consumer still needed to be implemented is superseded by the
current implementation below. No formal tool or proof ran in that historical
audit.

### Producer-bound candidate handoff (2026-11-15)

EXT14 now optionally publishes indexed `CandidateRunProvenance` and linked raw
`VerificationReport` artifacts. Studio's exact-project EXT08 reader loads the
candidate only from the captured manifest and verifies report, RTL and waveform
witness bytes, lengths, property IDs, tool ID and scope. The producer snapshot
writer and Studio loader were exercised together with a synthetic candidate;
stale receipt, wrong report bytes and unknown trust-raising property negatives
pass. The Verification dashboard suppresses stale candidates. FormalReportPanel
now distinguishes explicitly selected unbound files, the current manifest-bound
producer declaration and a stale candidate. Manifest binding establishes byte
identity and declared scope only: it does not authenticate tool execution or
qualify producer PASS. Status remains UNQUALIFIED, StructuralOnly / Formal
NotRun. UX11 covers the disclosure states. No formal tool, EDA process or proof
was run for this integration.

### EQY partial root marker consistency

The EQY reader recognizes the `PARTIAL` marker as a supported report artifact.
It now treats `PASS` or `FAIL` alongside `PARTIAL` as conflicting root status,
and a lone `PARTIAL` marker as an incomplete capture. Both remain Blocked;
synthetic EXT06 cases cover these combinations. No EQY process was run.
