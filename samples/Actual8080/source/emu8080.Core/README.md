# Intel 8080 C# CPU source

This local C# project contains the adapted emulator source (upstream [mizrael/8080-emulator-net](https://github.com/mizrael/8080-emulator-net)) and the clocked whole-CPU transition used by CircuitWeave. The managed model and hardware entry are deliberately separate.

- [Cpu.cs](Cpu.cs), [Ops.cs](Ops.cs), [Registers.cs](Registers.cs), [Flags.cs](Flags.cs), [Memory.cs](Memory.cs) and [Bus.cs](Bus.cs) implement the managed instruction-oriented model.
- [ClockedCpuExecute.cs](ClockedCpuExecute.cs): `ClockedCpuExecute.Tick` is the hardware root selected for whole-CPU compilation; it observes the clocked state and transfer contract.
- [ClockedCpuExecution.cs](ClockedCpuExecution.cs) and [ClockedCpuBusAdapter.cs](ClockedCpuBusAdapter.cs) run the clocked reference with a software memory/I/O adapter.
- [CPU bus contract](../../cpu-bus-contract.md) and [opcode coverage](../../cpu-opcode-coverage.md) define the behavioral boundary and record bounded evidence.

The source dispatch covers all 256 opcode byte values (244 documented encodings and 12 aliases). This static inventory is not an equivalence or cycle-conformance claim. The managed `Cpu.Step` method is a software reference, not the chosen hardware root; compiling Tick does not claim that every managed method or object graph was synthesized.

The 2026-12-25 SDK export captures 12 C# files and emits candidate HWIR and SystemVerilog for the top `actual8080_clocked_execute`. The matching RTL and external SKY130 HD mapped/routed result are in [whole8080-sky130-rtl.zip](../../../../whole8080-sky130-rtl.zip). The evidence remains `CandidateOnly / StructuralOnly`; historical semantic comparisons are scoped to their exact inputs and RTL bytes.

Use the [Whole CPU guide](../../README.md) for the latest recorded digests, the SDK and Host boundaries, workspace prerequisites, and verification/physical-design limitations. Do not infer correctness or source-to-RTL lineage from the presence of the source tree or successful synthesis.
