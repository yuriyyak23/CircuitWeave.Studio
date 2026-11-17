# EXT14 — bounded static digital logic illustration

WaveJSON rendering produces candidate illustrations of supplied values with
simulation and equivalence evidence flags set to false.

## Implemented scoped capability

WaveJsonTimingIllustrator.TryRender takes an untrusted string plus cancellation token, validates a restrictive WaveJSON subset, writes only built-in SVG primitives with XmlWriter, then **requires existing SvgSanitizer.TrySanitize to accept the output**. Only SanitizedSvg from that sanitizer is returned. On any failure no partial SVG is returned. No files, network, tools, external processes, remote scripts, runtime JavaScript or user-supplied SVG are involved.

Accepted example: {"signal":[{"name":"A","wave":"0011"},{"name":"B","wave":"0101"},{"name":"Y = A & B","wave":"0001"}]}

Supported symbols are 0 (low), 1 (high), x (unknown), z (high impedance), and . (hold the immediately previous symbol, not valid as the first symbol). Strings are displayed, **never computed**. Each label is written with XML escaping; geometry, paints and dimensions are fixed by compiled C# code. SupportedDialect is wavedrom-wavejson-flat-static-subset/v1, not the unrestricted upstream grammar.

Budgets: 16 KiB input UTF-8, max 16 flat signals, max 64 symbols per signal, max 48 UTF-16 code units per name, max 256 KiB SVG UTF-8, 7000 sanitizer XML nodes, SVG depth 8, 16 attributes/element, 8192 SVG text characters, 3-second sanitizer budget, cancellation on entry and for every row/cell. Strict JSON: no comments, trailing commas, unknown/duplicate fields, nonobject signals, malformed inputs, nested groups or arbitrary recursion.

The return type exposes IsSimulationEvidence=false and IsLogicEquivalenceEvidence=false, always, including for intentionally incorrect signal data. No selectable graph node IDs are introduced. The existing WebContentIsolationPolicy.CreateRenderMessage(SanitizedSvg) can construct the bounded outbound packet, but **there is no new host wiring and no WebView2 UI integration**. Current exact origin, CSP and asset allowlist are unchanged.

## Explicit unsupported/refused cases

- Graph nesting/recursion, WaveJSON edge/node/assign/reg/config, arbitrary WaveDrom skins or script expressions, data buses, clocks p/n, unsupported symbols, >16 signals, >64 ticks, >16 KiB WaveJSON, maliciously large names, nonflat input. Such input is **refused** rather than guessed.
- Whole DigitalJS circuits, yosys2digitaljs conversion, large combinatorial/sequential designs, automatic simulation, HDL execution, logic equivalence, formal results, verification of any status string. Illustrating an inconsistent truth table is allowed, but it stays candidate illustration and cannot become Verified.
- Full WaveDrom 3.8.0 execution is **BLOCKED**. Its normal generated SVG uses defs/style/use and XLink constructs rejected by the existing current strict SvgSanitizer. WebContentIsolationPolicy permits only three audited bundled assets; full WaveDrom integration requires a separately qualified offline runtime and output policy.
- No Windows WebView2 host runtime run, no UI tab, no binary distribution, no manual approval popup, no EDA tool execution. These must be implemented in separately approved work, not silently inferred from the data-only adapter.

For full WaveDrom later: review and package a reproducible, SHA-256 pinned offline JS build and its transitive assets, keep the existing CSP, add bounded SVG flattening with negative tests without weakening sanitizer, and obtain approval for a separate fixed host bridge.

## Threat model, permissions, trust boundary

Attacker controls all WaveJSON bytes, labels, duplicate object properties, fake PASS/verified/equivalent fields, graph recursion and attempted SVG/JS injection. Root accepts only exactly one signal array. Signal objects accept exactly two unique string fields (name and wave). JSON MaxDepth=5; size/count limits precede drawing. XmlWriter.WriteString escapes labels like <script>alert(1)</script> into inert text; no arbitrary attributes, CSS, defs, hyperlinks, events, URI references, CDATA, scripts or foreignObject are produced. Existing SvgSanitizer independently reserializes all output and fails closed. Cancellation never returns a partial graphic.

Permitted operations are in-process read-only parse and bounded deterministic illustration. Not permitted: PATH resolution, native launch, shell, network, project-triggered autoexecution, host navigation, cross-origin WebMessage acceptance, proof elevation, or mutation of a snapshot. A future host must still use immutable snapshots, explicit user intention for tooling, exact origin https://cwstudio-assets.example/index.html and original CSP with connect-src 'none'. There is no new registry, executor, RTL parser, waveform engine or logic semantics engine; this code draws declared static values only.

## Pinned upstream audit, license, NOTICE / SBOM

| Candidate | Inspected version | Inspected upstream Git commit | SPDX license | Runtime/distribution in EXT14 |
|---|---|---|---|---|
| [WaveDrom](https://github.com/wavedrom/wavedrom) | 3.8.0 | 5f44f7d836c550fa1f0fff2ea23cc95a5c0695e3 | MIT (Aliaksei Chapyzhenka, 2011-2026) | None; WaveJSON dialect reference |
| [DigitalJS](https://github.com/tilk/digitaljs) | 0.14.2 | a77a6b3a916996e215e6c33c75ffe05dc6f55e3d | BSD-2-Clause | None; evaluated and blocked |
| [yosys2digitaljs](https://github.com/tilk/yosys2digitaljs) | 0.10.3 | 1cb9ab90207a72eb9786ace8cd562baeca1262bc | BSD-2-Clause | None; evaluated and blocked |
| EXT14 code and tests | Studio source | repository | GPL-3.0-only (Studio repository) | Source-only .NET compiled code |
| System.Text.Json / System.Xml | .NET 11 shared framework | Current Studio `global.json`: SDK 11.0.100, roll-forward disabled | supplied by .NET runtime | Yes; no third-party NuGet added |

**Distribution SBOM:** 0 WaveDrom JS bundles; 0 DigitalJS/yosys2digitaljs JS/native bundles; 0 external or EDA binaries; 0 NuGet additions; 0 remote assets. Therefore **there is no shipping external binary to hash**: SHA-256 for each optional upstream runtime is N/A (not packaged), rather than an invented checksum. The Git commit hashes above are inspection anchors, not substitute binary digests. A future bundle requires pinned source/package versions, SHA-256 for exact files, transitive SBOM, license/NOTICE file inclusion, and an audited offline deployment path. DigitalJS and yosys2digitaljs are BSD-2-Clause, and their npm dependency trees (JointJS, ELK, 3vl, others) need independent redistribution/security review. MIT WaveDrom license/NOTICE is not a blanket grant for all dependencies.

## Acceptance / negative matrix

| Fixture | Expected behavior |
|---|---|
| 3-signal AND input truth table | accepted; valid sanitized static SVG, candidate illustration |
| x/z/hold marks | accepted, displayed as supplied without inference |
| Incorrect AND output Y=1111 | accepted only as illustration; simulation/equivalence flags false |
| Label containing script markup | escaped to text, no executable element or unsanitized output |
| Fake verified/PASS/equivalent fields | rejected by root policy |
| Duplicate properties, malformed JSON, trailing commas/comments, nested graph/recursive array, edge, config, assign, node | rejected |
| Huge inputs/signals/ticks/name | rejected by budgets |
| Full WaveDrom, big DigitalJS logic and arbitrary Yosys netlist | explicitly unsupported/refused |
| Pre-cancelled input | OperationCanceledException; no artifact |
| Browser-rendered WebView2, cycle-accurate semantics, real EDA tools | NOT RUN / NOT IMPLEMENTED |

The test executable contains the positive fixture and all above scoped negative cases. It uses the **existing** Studio production sanitizer and isolation policy; no independent alternative to them is introduced.

## Validation

~~~powershell
dotnet run --project tests/CircuitWeave.Studio.EXT14.DigitalLogic -c Release
~~~

The console suite exercises the validation matrix above. Browser rendering
and native EDA execution require separate qualification.
