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
