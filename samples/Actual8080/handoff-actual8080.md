# Actual8080 handoff

## 2026-12-24 — clocked slice refresh

- Owner and scope: `samples/Actual8080`, sample-owned C# source only. `CircuitWeave.Studio.WinUI` was excluded.
- Repository HEAD: `f5020e930d874162e438ca421ce15ed768fd198a`.
- Entry point: `Actual8080.cwsolution` → `candidate-projects/GetLowPostB107/studio.project.json`; publication remains `CandidateOnly`.
- Changed source observed: `source/emu8080.Core/ClockedCpuExecute.cs`, 14,774 bytes, SHA-256 `808B0199A1707698834E779F933C1AE1C589262062DA72155DD52579F176301D`. The slice now carries explicit stack pointer state and packed flags, and includes bounded clocked dispatch for register ALU, immediate ALU, MVI, INR/DCR, jumps, register-pair operations and PUSH/POP while preserving explicit bus request/response state.
- Companion source inventory is pinned by SHA in the working tree. Core project file is 258 bytes, SHA-256 `88CA3E5AC5D4B53B55305E3D1A368E32B5A0F55A0AA42BE834419351470B31E6`.
- Build command: `dotnet build source\\emu8080.Core\\emu8080.Core.csproj -c Release --no-restore`.
- Build result: succeeded, 0 errors, 1 existing NU1510 warning. Output `source/emu8080.Core/bin/Release/net11.0/emu8080.Core.dll`, SHA-256 `3BA07A910D3B7BEB55423295612D5D29705C6228BDF11C6917C6685E48AA2DB8`.
- Runtime outcome: no emulator run, RTL emission, Yosys check, physical qualification or independent semantic verification was performed in this step. Whole CPU RTL and Source→RTL lineage remain unavailable. Existing candidate publication remains `CandidateOnly`.
- Refusal boundary: unsupported opcodes and unproven whole-CPU lowering remain bounded refusal. This evidence does not promote the sample to Integrated or whole-CPU qualification.

## 2026-12-24 · next opcode assessment

The next remaining managed clocked group is CALL/RET and interrupt return sequencing. `ClockedCpuExecute.Tick` currently admits fetch, MOV, ALU, immediate ALU, MVI, INR/DCR, jumps, register pairs and PUSH/POP. CALL/RET needs a distinct multi-transaction return-address state and interrupt priority inputs that are absent from the current clocked state and bus contract. No partial opcode path was added. The existing managed CPU remains the source of truth, and the clocked slice remains CandidateOnly. This assessment is blocked pending an approved state and bus contract for returns and interrupts.

Build command for the current sample: `dotnet build source\\emu8080.Core\\emu8080.Core.csproj -c Release --no-restore`. No tests were created, changed or run.

## 2026-12-24 Actual8080 rotate register slice

- Scope: added clocked register-only support for Intel 8080 RLC (`07`), RRC (`0F`), RAL (`17`) and RAR (`1F`) in `source/emu8080.Core/ClockedCpuExecute.cs`. Each opcode uses the existing explicit execute edge with PC advance, updates A and carry only, and leaves S/Z/P/AC unchanged. Unsupported opcodes continue the existing bounded no-op/refusal path. Managed `Cpu.Step` was not changed.
- Repository HEAD: `d331adb2d40120fbd5cd5a546eeeb0741da842c3`.
- SHA256: `ClockedCpuExecute.cs` `43E789C7CA4E331F3CC75085E445F522830222D2CA511D4AEC841B7F79CFD7BC`; `emu8080.Core.csproj` `88CA3E5AC5D4B53B55305E3D1A368E32B5A0F55A0AA42BE834419351470B31E6`; Release DLL `433326B86C6247670AA6035DEFAA4ED9DA027A8BA48869FA53A7769FAB3D8874`.
- Build: `dotnet build source/emu8080.Core/emu8080.Core.csproj -c Release --no-restore` succeeded with one existing NU1510 warning and zero errors. No tests were created or run. WinUI was not inspected or touched.
- Evidence boundary: this is CandidateOnly opcode-slice evidence. It does not claim whole-CPU dispatch, complete bus/stack timing, semantic equivalence, or Integrated status.

## 2026-12-24 — Register flag slice CMA/STC/CMC

- Scope: `ClockedCpuExecute.Tick` now admits register-only 8080 opcodes `0x2F` CMA, `0x37` STC, and `0x3F` CMC. Each executes on the existing explicit clock/reset/enable edge, advances PC by one, issues no bus transaction, and preserves bounded refusal for unsupported opcodes. CMA complements A while preserving flags; STC sets CY; CMC toggles CY while preserving the other condition flags. Managed `Cpu.Step` remains unchanged.
- Build: `dotnet build source\\emu8080.Core\\emu8080.Core.csproj -c Release --no-restore` (0 errors, NU1510 warning only).
- SHA256: `source/emu8080.Core/ClockedCpuExecute.cs` = `944B709E537B339F06BE765054B33E3962EA5B61D08F68EF8A4734B2B4582A28`; `source/emu8080.Core/emu8080.Core.csproj` = `88CA3E5AC5D4B53B55305E3D1A368E32B5A0F55A0AA42BE834419351470B31E6`; Release DLL = `02D5336F03CC5B8D1C64898B48B98044FBB05F1F00D0DA23FC49196ACFEF2B92`.
- Evidence boundary: this is a CandidateOnly clocked opcode slice. No whole-CPU RTL, semantic equivalence, physical qualification, or Integrated publication claim is made. No tests were created or run; WinUI was not inspected or touched.

## 2026-12-24 — XCHG / SPHL register-only clocked slice

- Scope: `ClockedCpuExecute.Tick` now admits Intel 8080 `XCHG` (`0xEB`) and `SPHL` (`0xF9`) through the existing explicit clock/reset/enable state machine. XCHG swaps DE↔HL, SPHL copies HL→SP; both advance PC by one, preserve all flags, issue no bus request, and remain bounded by the existing unsupported-opcode refusal path.
- Source SHA-256: `CEFDB67604A6B3BC67AB4C8FFF503CE439E464F694AD2704228BF711A035D294` (`source/emu8080.Core/ClockedCpuExecute.cs`).
- Project SHA-256: `88CA3E5AC5D4B53B55305E3D1A368E32B5A0F55A0AA42BE834419351470B31E6` (`source/emu8080.Core/emu8080.Core.csproj`).
- Release artifact SHA-256: `4D87048FA9068D77436744D93C91D26A0376CCDAB07F9AE221C74ED1419656A0` (`source/emu8080.Core/bin/Release/net11.0/emu8080.Core.dll`).
- Command: `dotnet build source/emu8080.Core/emu8080.Core.csproj -c Release --no-restore` — succeeded, 0 errors, 1 existing NU1510 warning.
- Runtime/evidence status: CandidateOnly packed RTL slice; no tests created or run. Whole-CPU RTL, independent semantic verification, and physical qualification remain separate gates. WinUI excluded.

## 2026-12-24 — DAA 0x27 clocked register slice

- Scope: `ClockedCpuExecute.Tick` now admits Intel 8080 `DAA` (`0x27`) through the existing register-only execute edge. The implementation snapshots the incoming A, AC and CY, applies the managed `Ops.DAA` adjustment rules, computes the adjusted A, S/Z/P, AC and CY, advances PC by one, and issues no bus request. Existing flags are not taken from producer payload. Unsupported opcodes remain bounded refusal.
- Source SHA-256: `A72D0648E8A473FB23F69E434574E92551349D670A387F6DB031040F229476D4` (`source/emu8080.Core/ClockedCpuExecute.cs`). Project SHA-256 remains `88CA3E5AC5D4B53B55305E3D1A368E32B5A0F55A0AA42BE834419351470B31E6`.
- Release artifact SHA-256: `A32E053B70ECF64CBC9A1CEE32176310966ED5E06A72F7C290C028B2E878EF95` (`source/emu8080.Core/bin/Release/net11.0/emu8080.Core.dll`). Repository HEAD at inspection: `d331adb2d40120fbd5cd5a546eeeb0741da842c3`.
- Build: `dotnet build source/emu8080.Core/emu8080.Core.csproj -c Release --no-restore` succeeded with 0 errors and the existing NU1510 warning. No tests were created or run. WinUI was excluded.
- Evidence boundary: CandidateOnly register opcode evidence. No raw RTL emission, whole-CPU dispatch proof, independent semantic verification, physical qualification, or Integrated publication claim is made. The managed `Cpu.Step` remains the source of truth.

## 2026-12-24 — STAX / LDAX bus slice resume

- Scope: resumed the existing sample-owned `ClockedCpuExecute.Tick` work for STAX (`02`, `12`) and LDAX (`0A`, `1A`). STAX selects BC or DE from the opcode and presents A as a write transaction; LDAX presents a read transaction and captures returned data into A. Each instruction has one data bus transaction. Fixed PC sequencing so STAX/LDAX advance exactly once on transaction completion rather than once at issue and once again at completion. Existing managed `Cpu.Step` and opcode dispatch were not modified.
- Build: `dotnet build samples/Actual8080/source/emu8080.Core/emu8080.Core.csproj -c Release --no-restore` succeeded, 0 errors, 1 existing NU1510 warning.
- HEAD: `d331adb2d40120fbd5cd5a546eeeb0741da842c3`.
- SHA-256: `source/emu8080.Core/ClockedCpuExecute.cs` `3D24472706A03C7585E84A22B5D7C17C4358DECD1B9BB414DBFBDD84B8BCAC58`; project `88CA3E5AC5D4B53B55305E3D1A368E32B5A0F55A0AA42BE834419351470B31E6`; Release DLL `190E02238087D3CB74948B7C967373BE201B28055382E10FA2D275174EF1AC51`.
- Raw RTL and manifest inventory: none emitted in this step. Runtime execution and independent semantic checks were not run. This remains CandidateOnly clocked opcode work; it does not establish full bus/stack timing, whole-CPU dispatch, semantic equivalence, or Integrated status. No tests were created, changed, or run. WinUI was not inspected or touched.

## 2026-12-24 · Packed execution RTL attempt (CandidateOnly; refused)

- ID: `actual8080-packed-execute-20261224-01`; status remains `CandidateOnly` / `NotRun` for RTL checks. No promotion to whole CPU or Integrated.
- Scope: current `ClockedCpuExecute.Tick` (15 flat state fields, 159 packed bits), including opcode dispatch through STAX/LDAX. Current source SHA is recorded below. No source was changed in this attempt.
- Request lineage: previous artifact `C:\Users\Yuriy\Desktop\CW-S2\v1-ram-candidate\cpu-execute\stack-packed-request.json` and generator `New-PackedExecuteRequest.ps1`; current production request generated using same generator and existing explicit-CFG request template. The request embeds current source bytes and a packed-transition/v2 companion with field offsets, reset values, state ref selection, clock/reset/enable pins.
- Schema/bounds: request `circuitweave.csharp-hls-request/v2`; companion `circuitweave.packed-transition/v2`; packed width 159; single state ref; explicit files only; one-cycle latency; `clocked-rtl CandidateOnly`.
- Exact emission command:
  `dotnet "C:\Users\Yuriy\Desktop\CircuitWeave-main\src\CircuitWeave.Cli\bin\Release\net11.0\CircuitWeave.Cli.dll" csharp-hls produce --request "C:\Users\Yuriy\Desktop\CW-S2\v1-ram-candidate\cpu-execute\actual8080-current-execute-request.json" --request-sha256 0b338c430fa16f3359efc89b96d28054b9d44ca45e6f9aa0b48fae1ffc95e93b --workspace "C:\Users\Yuriy\Desktop\CW-S2\v1-ram-candidate\cpu-execute\actual8080-current-execute-output" --producer-image-sha256 728ff4389df85d7c3a57850ec8436cfc4b9f6e4f359300314272499c5f3a6921 --producer-source-snapshot-sha256 ff8e6acc05df49b226a929fc8833237175de6613af18ac7aec1604dd8ca09db8 --clocked-rtl CandidateOnly --result-format compilation-v1`
- CLI result: exit 2, raw refusal `CWHLS2018`, diagnostic `HWI0304`: “Indirect assignments, references and nested executable bodies are unsupported.” `publication=NotRun`, `verification=NotRun`, no `hwirSha256`, no `checkpointSha256`; no RTL emitted. Exact raw refusal is `actual8080-current-execute-output/cli-output.txt`.
- A separate policy-preflight invocation with `applied-run/v2`, Engineering, Standard refused `AppliedRunAuthorityUnavailable` (exit 2) because no Host invocation authority was provided. This request is evidence-only; no admission/Integrated status is implied.
- Yosys hierarchy/synth/check were not run because no RTL artifact was produced. Existing historical `execute-synth.log` is not evidence for this current request.
- Build command: `dotnet build "C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\samples\Actual8080\source\emu8080.Core\emu8080.Core.csproj" -c Release --no-restore`; exit 0, 0 errors, NU1510 warning on existing `Microsoft.Extensions.Logging.Abstractions` PackageReference.
- Evidence hashes (SHA-256):
- C:\Users\Yuriy\Desktop\CW-S2\v1-ram-candidate\cpu-execute\actual8080-current-execute-request.json: 0b338c430fa16f3359efc89b96d28054b9d44ca45e6f9aa0b48fae1ffc95e93b (8699779 bytes)
- C:\Users\Yuriy\Desktop\CW-S2\v1-ram-candidate\cpu-execute\actual8080-current-execute-output\cli-output.txt: 81d35bc026f1183fe63a74f435a02bf53b55de2f5995c1b1f9ecb2652a98a035 (577 bytes)
- C:\Users\Yuriy\Desktop\CW-S2\v1-ram-candidate\cpu-execute\actual8080-current-execute-output\command.txt: 8f3777355377f4d7b8d4dd00f3fa04aa1e835326445a4e0f2235c2c14c8bb124 (673 bytes)
- C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\samples\Actual8080\source\emu8080.Core\ClockedCpuExecute.cs: 3d24472706a03c7585e84a22b5d7c17c4358decd1b9bb414dbfbdd84b8bcac58 (17684 bytes)
- C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\samples\Actual8080\source\emu8080.Core\emu8080.Core.csproj: 88ca3e5ac5d4b53b55305e3d1a368e32b5a0f55a0aa42be834419351470b31e6 (258 bytes)
- C:\Users\Yuriy\Desktop\CircuitWeave-main\src\CircuitWeave.Cli\bin\Release\net11.0\CircuitWeave.Cli.dll: 728ff4389df85d7c3a57850ec8436cfc4b9f6e4f359300314272499c5f3a6921 (3477504 bytes)
- C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\samples\Actual8080\source\emu8080.Core\bin\Release\net11.0\emu8080.Core.dll: 190e02238087d3cb74948b7c967373be201b28055382e10fa2d275174ef1ac51 (43520 bytes)
- Git HEAD observed: `d331adb2d40120fbd5cd5a546eeeb0741da842c3`; scoped git status: ` M handoff-actual8080.md  M source/emu8080.Core/ClockedCpuExecute.cs`.
- Exact command and result are retained in `C:\Users\Yuriy\Desktop\CW-S2\v1-ram-candidate\cpu-execute\actual8080-current-execute-output`; request and raw refusal remain CandidateOnly evidence.


## 2026-12-24 · Packed execute lowering retry (HWI0304; CandidateOnly)

- ID: `actual8080-packed-execute-lowering-retry-20261224-01`. Result remains refused; no CandidateOnly RTL/manifest was produced and no Integrated status is claimed.
- HEAD: `d331adb2d40120fbd5cd5a546eeeb0741da842c3`. Scoped local changes: `samples/Actual8080/source/emu8080.Core/ClockedCpuExecute.cs` and this handoff. No tests were created, changed, or run; WinUI was not inspected or touched.
- Source change: in `ClockedCpuExecute.Tick`, replaced tuple/deconstruction swaps in the XCHG path with explicit scalar temporary assignments. This preserves the D↔H and E↔L exchange semantics and removes an unsupported indirect assignment form suspected from the original HWI0304.
- Source schema/shape: `ClockedCpuState` remains 15 flat fields; `Tick(ref ClockedCpuState, bool, bool, byte, bool, ushort, bool, byte)`; packed transition v2 companion, 159-bit layout, one-cycle latency, II=1. The updated request embeds the raw source and updates the companion selection source SHA.
- Bounds/flags: unchanged packed width 159; `CandidateOnly`, `compilation-v1`, generic/CIRCT target. No bounds expansion.
- Build: `dotnet build "C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\samples\Actual8080\source\emu8080.Core\emu8080.Core.csproj" -c Release --no-restore` succeeded, 0 errors, 1 NU1510 warning. Release DLL SHA-256 `55f411539d1ff5c08154fa124860aa8eda14baea26cdc5e61da404c0a7be243e`.
- Emission request: `C:\Users\Yuriy\Desktop\CW-S2\v1-ram-candidate\cpu-execute\actual8080-current-execute-request-revised.json`; request SHA-256 `533fc80d77e78ba0ffef34df3e06b158bce9c6841cd009ca1a83ab741c0705d9`; source SHA-256 `d65357845ca934114ee5ec644b0340b4f44604a0548eb1661ec2de9dab1ce9b6`; companion SHA-256 `9dbe5f357e30353a60c920e665ae54764aa771ecc9608753aba2d78b9a0ccab0`.
- Exact production command and output are retained under `C:\Users\Yuriy\Desktop\CW-S2\v1-ram-candidate\cpu-execute\actual8080-current-execute-output-revised`. Runtime invocation `90397989-7db2-4742-ac6f-16167cf2dfe4` returned typed refusal `CWHLS2018`, diagnostic `HWI0304`: `Packed state projection refused malformed Roslyn input: Only explicit state updates are permitted as packed statements.` Publication and verification are absent/NotRun. No raw RTL or manifest exists.
- Retry evidence SHA-256: request `533fc80d77e78ba0ffef34df3e06b158bce9c6841cd009ca1a83ab741c0705d9` (8,699,895 bytes); `cli-output.txt` `0ef0654e57fa4827ec801866ac55f6cc1ec215a6eb6d4d9bfb31693016ef3c38` (616 bytes); `command.txt` `1d95a617b5e23a2cf87f8719754de14be368e2000a682d00eb5b50aace3b4dc9` (687 bytes); source `d65357845ca934114ee5ec644b0340b4f44604a0548eb1661ec2de9dab1ce9b6` (17,771 bytes).
- Yosys hierarchy/synthesis/check were not run because no RTL artifact was emitted. Runtime semantic checks were not run. The tuple assignment removal alone did not resolve HWI0304; the remaining exact diagnostic points to another packed-statement lowering restriction. Keep this slice CandidateOnly and refused until the source form or production lowering supports the whole Tick body.
## 2026-12-24 — correction to unsupported-opcode claims

The earlier entries describe an unsupported opcode as a bounded refusal. Source review found that `ClockedCpuExecute.Tick` instead leaves `OpcodeValid` asserted when `supported` is false and exposes no explicit unsupported/refusal output. This is a hold, and can prevent forward progress. It does not satisfy the requested bounded refusal contract. `Tick` is an abstract transition method and does not itself accept clock, reset or enable inputs. Their presence and behavior in a future admitted companion/RTL must be verified separately. Explicit refusal, admitted clock/reset/enable and behavioral evidence remain open. No earlier RTL evidence establishes these properties for current source bytes.

## 2026-12-24 — bounded unsupported opcode refusal update

- ID: `actual8080-bounded-opcode-refusal-20261224-01`. Owner scope: sample-owned `source/emu8080.Core/ClockedCpuExecute.cs` and this handoff only. HEAD observed: `d331adb2d40120fbd5cd5a546eeeb0741da842c3`; scoped local changes include this source and handoff. No tests created, changed, or run; WinUI was not inspected or touched.
- Change: unsupported opcode accepted while idle now consumes exactly one Tick edge, clears `OpcodeValid`, and sets `PendingBusRegister=0xff`; the rejected opcode remains in `Opcode`. A subsequent supported accepted opcode clears the marker to zero. This uses the existing 15-field state and preserves the 159-bit packed width. The refusal signal is bounded and externally observable in state; it does not start a bus transaction or advance PC. Existing supported instruction branches are unchanged.
- Clock/cycle contract: each invocation of `Tick` applies one abstract transition from the old state and current sampled inputs. Not invoking it holds state. State reset is external initialization/replacement; this method has no explicit reset or enable arguments/pins. Therefore explicit admitted RTL clock/reset/enable behavior remains unproven and open.
- Release build: `dotnet build "C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\samples\Actual8080\source\emu8080.Core\emu8080.Core.csproj" -c Release --no-restore` succeeded, 0 errors, 1 existing NU1510 warning. Project SHA-256 `88ca3e5ac5d4b53b55305e3d1a368e32b5a0f55a0aa42be834419351470b31e6`; Release DLL SHA-256 `62ea6658f932cc5375b6d98bd2f55fc9d5a5cfbeae0b12ccc4d68c3dc57742b7`.
- Source SHA-256 `ad77a93c24e865115fb9b610bb58bda6e1ebc5b09899675c30c123a60e805e4b` (18,431 bytes). Schema: `circuitweave.csharp-hls-request/v2` with `circuitweave.packed-transition/v2` companion; 15 fields / 159 packed bits, 1-cycle latency, II=1, `CandidateOnly`, unchanged bounds. Request SHA-256 `ce952b4ac8486e6dad26516077b77d8f954c9e2fcb4117c7358903456b289835` (8,700,775 bytes; canonical no-space value: `ce952b4ac8486e6dad26516077b77d8f954c9e2fcb4117c7358903456b289835`). Producer CLI SHA-256 `728ff4389df85d7c3a57850ec8436cfc4b9f6e4f359300314272499c5f3a6921`; producer-source snapshot pin `ff8e6acc05df49b226a929fc8833237175de6613af18ac7aec1604dd8ca09db8`.
- Exact production command:
  `dotnet "C:\Users\Yuriy\Desktop\CircuitWeave-main\src\CircuitWeave.Cli\bin\Release\net11.0\CircuitWeave.Cli.dll" csharp-hls produce --request "C:\Users\Yuriy\Desktop\CW-S2\v1-ram-candidate\cpu-execute\actual8080-refusal-request.json" --request-sha256 ce952b4ac8486e6dad26516077b77d8f954c9e2fcb4117c7358903456b289835 --workspace "C:\Users\Yuriy\Desktop\CW-S2\v1-ram-candidate\cpu-execute\actual8080-refusal-output" --producer-image-sha256 728ff4389df85d7c3a57850ec8436cfc4b9f6e4f359300314272499c5f3a6921 --producer-source-snapshot-sha256 ff8e6acc05df49b226a929fc8833237175de6613af18ac7aec1604dd8ca09db8 --clocked-rtl CandidateOnly --result-format compilation-v1`
- Runtime invocation `6cfec451-5086-4b9a-972d-a8371f60bce1` refused with `CWHLS2018` / `HWI0304`: `Packed state projection refused malformed Roslyn input: Only explicit state updates are permitted as packed statements.` Publication and verification are NotRun. No `hwirSha256` or checkpoint SHA; no RTL or manifest emitted. Yosys hierarchy/synth/check not run. Raw CLI output SHA-256 `d7f8a59b3679b4d6d5258ac855ea104cfded41b1d599dd6072900ccbf476a98d`; exact command file SHA-256 `e64f7b55235ddc286f329c8e19392716d2ef09dca2bd97b182abb21fbdb4e574`. Files retained under `C:\Users\Yuriy\Desktop\CW-S2\v1-ram-candidate\cpu-execute\actual8080-refusal-output`.
- Outcome boundary: this source-level refusal improvement is CandidateOnly. Production packed emission remains refused by HWI0304; no RTL or whole-CPU claim, independent semantic verification, or Integrated status is made.

## 2026-12-24 — refusal marker binding fix (CandidateOnly)

- ID: `actual8080-refusal-binding-20261224-01`. Owner scope: `source/emu8080.Core/ClockedCpuExecute.cs` and this handoff. HEAD observed: `d331adb2d40120fbd5cd5a546eeeb0741da842c3`; scoped local changes: both files listed here. No tests created, changed, or run; WinUI was not inspected or touched.
- Change: `PendingBusRegister=0xff` now latches refusal to the retained `Opcode`. While latched, `Tick` blocks new opcode acceptance, fetch start, and opcode publication, so later input/fetch edges cannot overwrite the refused opcode or silently clear the marker. The marker clears only when the caller initializes/replaces the state (external reset); there is no in-band acknowledge input. Program-counter redirect does not clear refusal. No bus transaction is created by refusal; existing bus fields remain held. Supported opcode semantics and the 15-field/159-bit layout are unchanged.
- Schema/bounds: packed-transition/v2 candidate shape, 15 flat state fields, 159 packed bits; no bounds expansion. Source SHA-256 `B4F43D09714A1908EB3C7482A223608757367DB453A6EB10A688CAA50053FCDD`; project SHA-256 `88CA3E5AC5D4B53B55305E3D1A368E32B5A0F55A0AA42BE834419351470B31E6`.
- Build: `dotnet build "C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\samples\Actual8080\source\emu8080.Core\emu8080.Core.csproj" -c Release --no-restore` succeeded, 0 errors, 1 existing NU1510 warning. Release DLL SHA-256 `23B76C703DB52F465F7BABF7F342DDDAE8AD6EA2987B8727439FEAF07393246E`.
- Runtime and packed RTL generation were not run for these source bytes. No raw RTL, manifest, Yosys result, or independent semantic evidence was produced. Existing production lowering refusal HWI0304 remains applicable only to the earlier source/request pins; current source requires a newly pinned request before any claim. Status remains CandidateOnly / NotRun; this is not whole-CPU evidence.

## 2026-12-24 — current ClockedCpuExecute packed emission (HWI0304; CandidateOnly)

- ID: `actual8080-clocked-execute-emission-20261224-01`. Result: production packed emission refused; no RTL or manifest; status remains CandidateOnly / NotRun. This does not establish a bounded opcode implementation or whole CPU.
- HEAD: `d331adb2d40120fbd5cd5a546eeeb0741da842c3`. At capture, scoped source and handoff were locally modified; concurrent Studio handoff and generated Release build outputs were also modified. No local changes were reverted.
- Symbols and schema: `emu8080.Core.ClockedCpuExecute.Tick(ref ClockedCpuState, bool, bool, byte, bool, ushort, bool, byte)`; 15 flat state fields, `circuitweave.packed-transition/v2`, 159 bits, one-cycle latency, II=1, `CandidateOnly`, `compilation-v1`. Companion SHA-256 `38dfb2d97f8eaafa04b4058d0ce93515f7813393e473ef9c5b303df7e2f340f0`.
- Exact pins: source `ClockedCpuExecute.cs` SHA-256 `b4f43d09714a1908eb3c7482a223608757367db453a6eb10a688caa50053fcdd`; project SHA-256 `88ca3e5ac5d4b53b55305e3d1a368e32b5a0f55a0aa42be834419351470b31e6`; Release DLL SHA-256 `59cb3d9e04fc772e1ec4b0cd42d3890b20c14404d4b8661096478ef8e2df1635`; request `C:\Users\Yuriy\Desktop\CW-S2\v1-ram-candidate\cpu-execute\actual8080-clocked-execute-current-request.json` SHA-256 `72196f2239c204c6d2a129c92b63532f3a72aea668c4dad82650786e8c099e69`; CLI SHA-256 `728ff4389df85d7c3a57850ec8436cfc4b9f6e4f359300314272499c5f3a6921`; producer-source snapshot pin `ff8e6acc05df49b226a929fc8833237175de6613af18ac7aec1604dd8ca09db8`.
- Release build command: `dotnet build "C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\samples\Actual8080\source\emu8080.Core\emu8080.Core.csproj" -c Release --no-restore`; exit 0, 0 errors, 1 NU1510 warning. Full build log retained at `C:\Users\Yuriy\Desktop\CW-S2\v1-ram-candidate\cpu-execute\actual8080-clocked-execute-current-build.log`, SHA-256 `fe1036844335080d40001b3b9ec9a7c90ba359efa014a27383789339b66e50fb`.
- Exact production command: `dotnet "C:\Users\Yuriy\Desktop\CircuitWeave-main\src\CircuitWeave.Cli\bin\Release\net11.0\CircuitWeave.Cli.dll" csharp-hls produce --request "C:\Users\Yuriy\Desktop\CW-S2\v1-ram-candidate\cpu-execute\actual8080-clocked-execute-current-request.json" --request-sha256 72196f2239c204c6d2a129c92b63532f3a72aea668c4dad82650786e8c099e69 --workspace "C:\Users\Yuriy\Desktop\CW-S2\v1-ram-candidate\cpu-execute\actual8080-clocked-execute-current-output" --producer-image-sha256 728ff4389df85d7c3a57850ec8436cfc4b9f6e4f359300314272499c5f3a6921 --producer-source-snapshot-sha256 ff8e6acc05df49b226a929fc8833237175de6613af18ac7aec1604dd8ca09db8 --clocked-rtl CandidateOnly --result-format compilation-v1`.
- Runtime invocation `1d78f7fb-66f6-4586-8f87-cb2572941e7b` returned exit 2, `CWHLS2018` / `HWI0304`: `Packed state projection refused malformed Roslyn input: Only explicit state updates are permitted as packed statements.` Publication and verification are `NotRun`; `hwirSha256` and checkpoint SHA are null. Raw CLI output SHA-256 `be7fb20d7a2a87075838f25a1e25c400d1a27bbd2cdc84f852eacfaf7de57c49`; command file SHA-256 `9718609a1ae80e1b108d16182aa5cff7f9da8a7c7cc5afab25b3a93bc92b4ec9`. Files retained under the output directory above. No RTL/manifest was produced, so Yosys hierarchy/synth/check was not run. No semantic tests were run or created.
- Refusal and rollback boundary: keep `ClockedCpuExecute` CandidateOnly and refuse packed emission until production lowering accepts the pinned body. Previous reader/refusal remains the applicable path; do not treat successful Release build as emission or integration evidence.

## 2026-12-24 — Roslyn CFG first-pass refusal localization (diagnostic only)

- ID: `actual8080-cfg-whitelist-20261224-01`. Owner scope: diagnostic evidence for current `source/emu8080.Core/ClockedCpuExecute.cs`; no production source changed. Current source SHA-256: `B4F43D09714A1908EB3C7482A223608757367DB453A6EB10A688CAA50053FCDD`.
- Method: Roslyn 11.0.101 `CSharpCompilation` + `ControlFlowGraph.Create(IMethodBodyOperation)` over the current source bytes. Temporary diagnostic console is under `%TEMP%\Actual8080CfgDiag`; no tests were created or run. CFG contains 210 blocks.
- `ValidateBlock` first unwraps `IExpressionStatementOperation`, then permits only `ISimpleAssignmentOperation`, `ICompoundAssignmentOperation`, `IIncrementOrDecrementOperation`, or a bound state `IInvocationOperation`. The first top-level operation outside that whitelist is block 43 `FlowCapture`, source span line 169, column 68, syntax `6`. All top-level non-whitelisted operations in the current CFG are FlowCapture:
  - block 43: 169:68 `6`; 169:72 `0`
  - block 47: 171:9 `daaValue`; 171:20 `a + daaLowAdjust`
  - block 48: 171:51 `0x60`
  - block 49: 171:58 `0`
  - block 66: 187:95 `a`; 187:117 `a << 1`
  - block 67: 187:136 `1`
  - block 68: 187:140 `0`
  - block 72: 188:92 `a`; 188:114 `a >> 1`
  - block 73: 188:133 `0x80`
  - block 74: 188:140 `0`
  - block 76: 189:13 `flags`; 189:29 `flags & 0xfe`
  - block 77: 189:60 `1`
  - block 78: 189:64 `0`
  - block 174: 307:13 `nextBusAddress`
  - block 175: 307:56 `(ushort)((b << 8) | c)`
  - block 176: 307:81 `(ushort)((d << 8) | e)`
- This confirms the first-pass `Only explicit state updates are permitted as packed statements.` refusal starts at block 43, FlowCapture `6` (169:68). Field-read validation is later and is not the cause of this refusal. No production build or runtime was performed by this diagnostic task; no RTL, manifest, or Yosys evidence was produced. Emission remains refused / CandidateOnly; rollback remains to the prior reader/refusal path.

- ID: `actual8080-cfg-whitelist-flowcapture-20261224-01`. Owner scope: scalar rewrites in `source/emu8080.Core/ClockedCpuExecute.cs` for the FlowCapture nodes enumerated by `actual8080-cfg-whitelist-20261224-01`; no Core bounds changed. Date: 2026-12-24 05:11 +03:00.
  - Replaced DAA low-adjust and carry ternaries, RAL/RAR carry ternaries, rotate flags carry selection, and STAX/LDAX address selection with explicit scalar assignments and branches. Existing managed fields and operation ordering are retained.
  - Pins: source SHA-256 `af4308f87f70a2cf6bcb4edf262dd8e1f563e36f6e33b121a12b2e94623f386c`; project SHA-256 `88ca3e5ac5d4b53b55305e3d1a368e32b5a0f55a0aa42be834419351470b31e6`; Release DLL SHA-256 `59cb3d9e04fc772e1ec4b0cd42d3890b20c14404d4b8661096478ef8e2df1635` (build output pinned by hash immediately after successful build); request `actual8080-clocked-execute-flowcapture-request.json` SHA-256 `d60463190a64a2f3cf5a7a8ee8bc23ec8c5da9e1ddf56d50f10f8453dc3e33da`; companion SHA-256 `b19ca3e785736411eefc8128e9b51649ad96621aa0ccae4e22c5bf00af870278`; producer CLI SHA-256 `728ff4389df85d7c3a57850ec8436cfc4b9f6e4f359300314272499c5f3a6921`.
  - Build: `dotnet build source\emu8080.Core\emu8080.Core.csproj -c Release --no-restore`; succeeded, zero errors, NU1510 warning only. No tests were run.
  - Exact production command is retained at `C:\Users\Yuriy\Desktop\CW-S2\v1-ram-candidate\cpu-execute\actual8080-clocked-execute-flowcapture-output\command.txt`. Invocation completed exit 0 with `CWHLS0000`; `SourceAdmission`, `HardwareIrValidation`, and `RtlEmission` completed. It is still `CandidateOnly`, `policy=NotEstablished`, independent verification `NotRun`, publication status `CandidateOnly`.
  - Raw output inventory: CLI result `cli-output.txt` SHA-256 `c4570f9bd15a94ab7dccd012eebb988e7a7540906e898a5ecaa78550458d93fe`; root `studio.project.json` SHA-256 `be12cb3250fc2236caac257f1f63229b7d0e41f4134afeb959b0c86f80bdfd77`; emitted `transition.sv` SHA-256 `387ae1fe3c137b0fc5365f50eab4e868412f88c89bee5b03cef8a4d23ba5505f` (190690 bytes); manifest SHA-256 `be12cb3250fc2236caac257f1f63229b7d0e41f4134afeb959b0c86f80bdfd77`; design artifact SHA-256 `8203f90ffedd75171101c4b08f271251dcd6324ff13538fb0af7b71ce4ef5d5c`.
  - Yosys check was not run because `yosys` is not present on PATH in this environment. No claim of independent semantic verification or whole-CPU RTL is made. Rollback remains to the prior reader/refusal path; this one method emission is CandidateOnly.
