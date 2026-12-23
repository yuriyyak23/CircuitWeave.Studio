# Local 8080 CPU source

emu8080.Core is a local C# project input for the active Actual8080 Studio solution and project containers. It contains the supplied emulator core source files and its project file under this directory. The MIT license is copied from the upstream source checkout.

The local Release C# build succeeded with `--no-restore`: 2 warnings and 0 errors. Output DLL SHA-256 EA3F7662667053B73132895B1E3A1F5D6257B0FB9650B3A32E2D415DBFC38973. The five source files other than Cpu.cs and Ops.cs remain byte-for-byte copies of the supplied upstream baseline. Cpu.cs adds four RET/CALL opcode aliases and fills the 28 missing MOV encodings. Ops.cs implements those MOVs, gives HLT persistent halted state, and corrects MOV C,B and MOV M,A timing. Current Cpu.cs SHA-256 973022A007868165419062397D0724EA8CDAE336D7D8EBA79B13CA474445235B; Ops.cs SHA-256 1E664CC8C830453830F8F60F47F117F28B7B637C61ABD86192A4AA5020E8929B.

The dispatch table maps 198 distinct opcode bytes, including all 63 MOV encodings and the separate HLT instruction. MOV register-to-register encodings consume 5 T-states; MOV with one `(HL)` operand consumes 7. MOV leaves flags unchanged. HLT advances PC to the following byte, sets the CPU halted state, and returns 7 T-states. Reset clears halted state and queued interrupts. Interrupt delivery remains incomplete: the legacy queue interprets each queued byte as a memory position, and INTE/interrupt-enable acceptance is not modeled. The table covers the twelve undocumented/reserved 8080 byte values using the available NOP/JMP/RET/CALL aliases. The 58 documented encodings with no dispatch entry are listed here.

00-3F: 0C 16 17 1B 27 2C 2D 33 34 3B
40-7F: (complete)
80-BF: 83 84 85 86 8A 8F 91 92 93 94 95 96 97 98 A1 A2 A3 A4 A5 A6 A8 A9 AB AC AD AE B1 B2 B3 B4 B5 B7 BC BD BF
C0-FF: C7 CF D4 D7 DC DE DF E0 E4 E7 F0 F7 F9

The pinned publication selected by both containers remains the historical GetLow CandidateOnly project. Its RTL describes only the GetLow helper and does not describe this CPU.

A complete whole-CPU RTL is also not established. Core RoslynAdmission admits only a source-owned static combinational hwp-scalar-v1 method with zero latency and initiation interval one. Cpu.Step(Memory) is an instance method with mutable CPU state, memory effects, an interrupt queue and delegate dispatch. The existing RTL route cannot lower this whole method and its stateful control-flow effects. Whole-CPU RTL, simulation and Source-to-RTL lineage remain unavailable.