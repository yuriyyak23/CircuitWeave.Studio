# CPU-02 bus and timing contract

## Evidence boundary

This audit is source inspection of the current sample-owned `ClockedCpuExecute`, `ClockedCpuBusAdapter`, `ClockedCpuExecution`, and managed `Cpu.Step`. No independent trace input was supplied for this document and no runtime bus-phase evidence is claimed. The ROM runner calls the adapter with `fetchReady`, `memoryReady`, and `ioReady` all true, has no external IRQ source, loads bytes at address zero, and reads all ports as FFh. It can observe immediate-ready execution, retirement, halt, unsupported-opcode refusal, edge count, final PC/SP/registers, and port writes. It cannot establish wait-state stability, reset during a pending transaction, external IRQ handshake, or physical 8080 waveform timing.

## Edge and request rules

`ClockedCpuExecute.Tick` is one abstract state-transition edge. The core itself has no reset or enable input. A caller that does not invoke Tick holds every field. Reset is initialization/replacement of the flat state. In the adapter, `Tick(enable:false)` returns before reading or mutating state, bus, memory, or IRQ FIFO. `Reset()` zeroes flat state, drains its software IRQ FIFO, and disables the Bus interrupt flag. A concurrent enqueue racing with the drain may remain queued, as the source comment states.

Opcode fetch begins when `fetch` is true and there is no refusal, redirect, published opcode, outstanding fetch, halt, executing instruction, or eligible IRQ capture. It exposes a read request at the current PC via `ReadPending`; fetch acceptance occurs only when the caller supplies `readReady` for the pending request. In the adapter, `readReady = state.ReadPending && fetchReady`, and memory is sampled at the pre-edge `BusAddress`. A completed non-discarded fetch publishes the opcode without changing PC. Redirect during a pending read marks that response discardable, updates PC, and prevents stale data from publishing. The externally visible `BusRequestValid`, `BusWrite`, `BusAddress`, and `BusWriteData` describe execute-side traffic. They remain unchanged while `memoryReady`/`ioReady` is low because no completion branch is taken. A request completes once on an edge where its matching ready input is high. A new phase may be emitted from the same completion edge.

The caller must hold request inputs and the associated ready/read-data response consistently until an accepting edge. The adapter applies readiness to the request visible before the edge and performs the memory or port effect before calling the state transition. Writes therefore happen once on a ready edge. Reads sample the addressed byte on that edge. Address and write data are held by state during wait. These are synchronous abstract handshake rules, not a physical 8080 T-state waveform.

Instruction dispatch starts when `OpcodeValid` is true and the CPU is neither executing, halted, redirecting, refusing, nor taking an enabled IRQ. Register-only operations execute and retire at that edge. Operations that need data or side effects set `InstructionActive` and `BusRequestValid`; they remain active until their final ready completion. `PendingBusRegister` bit 6 is a one-edge retirement marker. Its low five bits are the managed `Cpu.Step` instruction-cycle count, excluding external wait edges. The runner sums the low five bits into TStates once per retirement, separately from Edges. An incomplete transfer contributes no duration.

## Operation phases and wait behavior

| Operation | Request sequence and acceptance |
|---|---|
| Fetch | Read at PC while `ReadPending`; accept `readReady`; publish opcode unless discarded, PC stays at opcode. |
| Immediate byte | Read at PC+1; accept memory ready; capture byte and advance PC. Immediate memory destination may then issue a write. |
| MOV/ALU through M | Read or write at HL; accept memory ready. A read updates destination/ALU at acceptance. |
| INR/DCR M | Read HL, calculate and hold write data, then write HL. Each phase waits independently. |
| STAX/LDAX | Single write/read at BC or DE. |
| Direct byte/word | Fetch low and high address bytes, then one or two data transactions. Word accesses use low byte first and wrap the second address at 16 bits. |
| PUSH | Write high byte at SP-1, then low byte at SP-2. Architectural SP decreases by two on final completion. |
| POP | Read low at SP, then high at SP+1. SP increases by two on final completion. POP PSW restores A and only the managed PSW mask, forcing bit 1. |
| CALL | Read target low and high. If taken, write return high at SP-1 then low at SP-2, then install target. Conditional not-taken path retires after target fetches without stack writes. |
| RET | If taken, read low at SP and high at SP+1, then increment SP by two and install target. Conditional not-taken path has no stack accesses. |
| RST/interrupt entry | Write return high at SP-1 then low at SP-2, then decrement SP by two and transfer to vector. Interrupt entry saves the current PC. |
| XTHL | Read [SP], write old L to [SP], read [SP+1], write old H to [SP+1]. SP does not change. |
| IN/OUT | Fetch port immediate, then one I/O request. Port address is zero-extended. IN samples `ioReadData`; OUT writes A. `ioReady` gates the single side effect. |

All 16-bit arithmetic is held in `ushort`/explicit unchecked conversions and wraps modulo 65536. Stack and direct word byte order is little-endian in memory. Stack writes descend high then low, while POP/RET reads ascend low then high. PC increments and PC-relative return values wrap as 16-bit values. The code’s `InstructionScratch` and staged `BusWriteData` retain intermediate bytes during waits.

## Reset, HALT, enable, and interrupts

In C# reset is performed by the adapter. It discards in-flight state and queued software IRQs without completing an outstanding memory/port request. External bus-side effects already accepted before reset cannot be undone. In emitted SystemVerilog, posedge clk with reset high clears all 16 registers (175 bits) even if enable is low. Otherwise enable gates updates. Gate external transfers on enable and !reset, including when a request or ACK remains visible during hold. Drop pre-reset responses before accepting new requests.

HALT is entered by executing 76h. While halted, fetch and instruction dispatch stop and the candidate emits a four-cycle idle retirement marker per enabled idle edge. A valid enabled interrupt clears HALT at the interrupt boundary and begins RST-style entry. A PC redirect also takes the CPU out of the stopped fetch position by setting PC, but the code does not clear the `Halted` bit on redirect, so redirect alone does not resume a halted state. This is a source-visible behavior requiring semantic comparison before claiming broader behavior.

The RTL-facing interrupt fields implement a single offered RST opcode, not an interrupt queue. Opcode validation uses `(opcode & C7h) == C7h`. An offer can be acknowledged at a boundary and latched while interrupts are disabled; if enabled, it suppresses a pending opcode/fetch and is accepted at a later boundary. Acceptance disables interrupts, clears EI delay, exits halt, and runs an RST stack sequence. EI uses a one-retirement delay in clocked state, matching the managed delayed enable intent on ordinary instruction boundaries. `InterruptState` bit 12 is an offer acknowledgement pulse and bit 14 marks rejection. For a held external offer, producer must remove the offer after observing ACK, before the next enabled edge. ACK must be consumed once per enabled edge. A rejected offer is still acknowledged and must also be removed.

`ClockedCpuBusAdapter.AddInterrupt` is a separate software `ConcurrentQueue<byte>` convenience path. It preserves enqueue order, has no capacity bound or overflow refusal, and dequeues after the state reports ACK. External offers cannot be mixed with a nonempty internal FIFO. This FIFO is adapter software state and is not part of the flat RTL state or the external IRQ protocol. IRQ notification on `Bus.Interrupt` is a side effect of changes in the bus-visible enable flag, not a record of every managed DI instruction.

## Bounded operating envelope and open evidence

The production ROM runner uses immediately ready memory/I/O, no IRQ, and a maximum edge budget of 10,000,000. It stops on HALT, unsupported opcode, or budget exhaustion. It cannot probe request wait stability or reset/enable mid-transaction. No dedicated permitted ROM with an independent SHA and expected state trace was available in this audit. The managed CALL and stack read ordering changes are documented in the paired handoff.

Open evidence required to close CPU-02 includes an independently pinned non-game input and observed per-edge traces for fetch, immediate, memory, I/O, stack, conditional control flow, wait cycles, reset with an outstanding request, enable hold, HALT exit by IRQ, and external offer/ACK/rejection. Physical T-state and board-specific wait/IRQ waveform claims remain outside the current runner’s observable model.

## Phase codes and unsupported combinations

For an active data transfer, decode PendingBusRegister only with InstructionActive and BusRequestValid. MOV reads use the destination 0–5 or 7, MOV writes use the write pin with phase 0. ALU M uses 8. Immediate reads begin at 9. MVI M writes at 10, INR/DCR M use 11→12, jump and LXI use 9→13, stack pairs use 14→15, LDAX/STAX use 16/17. Direct instructions use 9→18→19 and optionally 20. XTHL uses 21→22→23→24. CALL uses 9→25 and, if taken, 26→27. Taken RET uses 28→29 and RST 30→31. IN/OUT use 9→32 with bit 15 of InterruptState selecting I/O only for the port phase. CALL saves PC+3, software RST saves PC+1. Compare addresses modulo 65536 at every phase, including SP=0/1/FFFFh and PC=FFFDh through FFFFh. PUSH PSW serializes A then normalized flags. Memory is a plain 64 KiB array with no separate device acknowledgement for memory-mapped side effects.

While a read or execute transfer is pending an IRQ offer waits for ACK. It cannot interrupt a partially completed stack operation. A pending fetch may complete before an enabled offer suppresses the published byte. During data execution or interrupt entry, redirect is ignored. There is no transaction ID, pipelined response, rollback of accepted writes, or support for arbitrary injected internal state. The adapter rejects mixed IRQ sources with InvalidOperationException and a non-RST queued opcode with ArgumentOutOfRangeException. The hardware latch provides backpressure while occupied. A ready signal for an inactive channel has no effect. Count only enabled, non-reset edges. Refusal FFh takes precedence over interpreting bit 6. All 256 current opcode bytes decode, so UnsupportedOpcode is defensive and cannot be reached by choosing a normal byte alone.

CPU-02 reset replay of TURNMON first CALL. At edge 29 the first stack write FBFFh=FDh is presented with memoryReady=1 and reset=1. RTL pre-edge flags show the request and all 16 state outputs are zero after the reset edge. The production adapter Reset before that transfer clears the request with RAM FBFFh unchanged. The external RTL memory controller must gate transfer acceptance with reset, since registered valid is still high before the synchronous reset edge. No external RTL memory model or broader reset scenario implied. Yosys exit 0. Evidence matched-io/reset including reset-input.json, pins, raw RTL VCD and comparison.log.


### Retained bus evidence reconciliation

The [rechecked bus inventory](<C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/TempEnv/CW-S2/whole8080-20261225-host10-workspace-copy/cpu02-retained-bus.json>) verifies 78 entries and identifies the same RTL SHA-256 as Host10. Its 15 historical RTL/adapter comparisons cover wait (including three-edge holds), disable, ready selection, reset, redirect, IRQ refusal/latch/backpressure/ACK hold/reset/call and stack wrap. All report 16 fields matched. These are retained pin-schedule comparisons, not new runs or independent electrical timing evidence. The reset case cancels the pending write; external transfer acceptance must be gated by reset and enable. Some individual older replay scripts point to older RTL; the linked host09-bus inventory binds the current bytes. CPU-02 remains partial. Discard these observations if RTL, adapter, or pins change.
