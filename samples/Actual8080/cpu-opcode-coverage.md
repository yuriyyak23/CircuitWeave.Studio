# Actual8080 opcode and retirement coverage

All 256 bytes map in the exhaustive managed Cpu.ProcessOp switch. This is static source evidence. Clocked decode acceptance does not establish semantic equivalence.

## Retirement comparison

Cpu.Step prioritizes a queued software RST when enabled. HALT returns four T-states without execution. Normal operations return their own T-state count. Compare A/B/C/D/E/H/L, PC, SP, PSW (reserved bits masked, bit 1 reads one), memory/I/O effects and ordering, interrupt enable and EI delay, HALT/RESET, and T-states. Clocked retirement is marked after last bus phase. Interface edge count includes fetch/wait. The ROM runner supplies immediate ready, FFh input ports and no IRQ/wait controls. The TURNMON comparison used the production bus adapter with ordered MAME input bytes. See matched-io/four-way.json in the CPU handoff.

## How to read the rows

The 244 official encodings and 12 managed aliases use the same dispatch for both source models. Decoded means reachable by inspection of the Tick predicates. The pinned TURNMON and Altair disk runs cover 81/256 opcode bytes, including 0/12 aliases. A source-delta audit against the Host08 snapshot confirms DCR C already had the CY-preserving implementation used now; the only later CPU-semantic change is ADI C6h, absent from the 81-byte histogram. The historical 81-byte evidence is source-compatible for its exact scenarios and remains pinned to Host08 RTL bytes. Fresh current managed `Cpu.Step` now matches all 1,600 MAME retirement rows for the pinned Altair disk ROM, covering 17 opcode bytes; those managed states also match the 1,600 retained Host08 RTL rows under the source-delta boundary. Current clocked C# matches the first 512 states and the full-run opcode histogram, T-states and final state; its output history omitted 1,088 individual snapshots. These runs add no unique opcode bytes to the existing 81/256 aggregate. Full pins are in the [disk managed inventory](<C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/TempEnv/CW-S2/whole8080-20261225-disk-managed-01/run-inventory.json>). Each redirected entry is identified separately. No divergence occurred on matching port responses in the stated input scope. Remaining bytes and changed-opcode cases require independent execution evidence. Include both sides of each condition and both input carry values where consumed. Use the [phase contract](cpu-bus-contract.md) for all rows, including waits and boundary crossings. A separate Radio-86RK MAME/clocked prefix shows 32h, 36h, 7Eh and E5h before a mismatch at the memory-mapped PPI read, but has no managed Cpu.Step or RTL result and does not increase the fully compared count. See the [prefix comparison](<C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/TempEnv/CW-S2/whole8080-20261225-radio86/radio86-clocked-prefix-comparison.json>).

M means the byte at HL. d8 and nn are the next byte and little-endian word. All address and data arithmetic wraps to the destination width. push(w) writes high then low at original SP−1 and SP−2 and subtracts two from SP. pop() reads low then high at SP and SP+1 and adds two to SP. All unmentioned flags and registers remain unchanged. SZP refers to sign, zero and even parity of the low byte. Compare the packed flags as (raw AND D5h) OR 02h. The reset vector of the RTL itself is all zero. For AND, x3 and A3 denote operand bit 3 and pre-operation accumulator bit 3.

For DAA add 06h if the low digit exceeds nine or AC is set. Compute AC from that low addition. Add 60h if old CY or old A > 99h, using the same condition for new CY. For INR set AC on low nibble overflow and for DCR on no low borrow. ADI computes AC from the low-nibble addition. This corrects the former managed and clocked behavior, which preserved AC. The Intel reference defines AC as carry from bit 3 and specifies ADI accordingly ([1977 Intel programming manual](https://deramp.com/downloads/mfe_archive/050-Component%20Specifications/Intel/Microprocessors%20and%20Support/8080%20Family/Intel%208080-8085%20Assembly%20Language%20Programming%201977%20Intel.pdf#page=23)).

CpuFetchTick advances on decoder acceptance and OpcodeFetch holds one valid byte. They are separate helpers. The whole top retains opcode PC until the instruction transition, including through operand fetches. Compare HALT idle separately from instruction retirement. EI schedules enable after the next completed instruction if disabled and no delay is pending. Repeated EI does not restart the delay. DI clears it. Compare IRQ entry as a distinct RST saving current PC and costing 11 T-states.

| Byte | Mnemonic | Managed entry | Kind | Retirement effect | Flag effects | T-states | Clocked source | Runtime |
|---|---|---|---|---|---|---|---|---|
| `00` | NOP | `NOP` | official | PC += 1 | preserved | 4 | Decoded | Disk ROM boundary ×3, TURNMON FD5Eh ×229 |
| `01` | LXI B | `LXI_B` | official | load immediate BC, PC += 3 | preserved | 10 | Decoded | disk stack ×1; disk-alu ×1; disk-flags ×1 |
| `02` | STAX B | `STAX_B` | official | [BC] = A, PC += 1 | preserved | 7 | Decoded | NotRun |
| `03` | INX B | `INX_B` | official | increment BC, PC += 1 | preserved | 5 | Decoded | inx-b ×1 |
| `04` | INR B | `INR_B` | official | B + 1 modulo 256, PC += 1 | S,Z,P,AC updated, CY preserved | 5 | Decoded | disk-alu ×1 |
| `05` | DCR B | `DCR_B` | official | B - 1 modulo 256, PC += 1 | S,Z,P,AC updated, CY preserved | 5 | Decoded | TURNMON print ×1, TURNMON FD69h ×1, TURNMON FD8Eh ×1, TURNMON FD31h ×1 |
| `06` | MVI B | `MVI_B` | official | immediate byte to B, PC += 2 | preserved | 7 | Decoded | TURNMON print ×1, TURNMON FD31h ×1; inx-b ×1 |
| `07` | RLC | `RLC` | official | A rol 1, CY ← old A7, PC += 1 | CY updated, other flags preserved | 4 | Decoded | NotRun |
| `08` | NOP | `NOP` | managed alias | PC += 1 | preserved | 4 | Decoded | NotRun |
| `09` | DAD B | `DAD_B` | official | HL += BC modulo 16 bits, PC += 1 | CY updated | 10 | Decoded | NotRun |
| `0A` | LDAX B | `LDAX_B` | official | A = [BC], PC += 1 | preserved | 7 | Decoded | NotRun |
| `0B` | DCX B | `DCX_B` | official | decrement BC, PC += 1 | preserved | 5 | Decoded | NotRun |
| `0C` | INR C | `INR_C` | official | C + 1 modulo 256, PC += 1 | S,Z,P,AC updated, CY preserved | 5 | Decoded | NotRun |
| `0D` | DCR C | `DCR_C` | official | C - 1 modulo 256, PC += 1 | S,Z,P,AC updated, CY preserved | 5 | Decoded | Disk ROM current Cpu.Step/MAME ×230 with CY=0; one injected managed Cpu.Step/MAME row with CY=1 at FF0Ch gives C=FFh, AF=0087h, PC=FF0Dh, 5T. Clocked C# and current RTL NotRun for CY=1; prior Host08 RTL rows cover CY=0 only |
| `0E` | MVI C | `MVI_C` | official | immediate byte to C, PC += 2 | preserved | 7 | Decoded | Disk loader ×1, TURNMON FD69h ×1 |
| `0F` | RRC | `RRC` | official | A ror 1, CY ← old A0, PC += 1 | CY updated, other flags preserved | 4 | Decoded | TURNMON ×215, TURNMON print ×2, TURNMON FD69h ×73, TURNMON FD31h ×17; TURNMON MAME port path ×135 |
| `10` | NOP | `NOP` | managed alias | PC += 1 | preserved | 4 | Decoded | NotRun |
| `11` | LXI D | `LXI_D` | official | load immediate DE, PC += 3 | preserved | 10 | Decoded | Disk loader ×1, TURNMON FD31h nonzero ×1, TURNMON XCHG nonzero ×1, TURNMON SUB/SBB nonzero ×1; disk stack ×1; disk-alu ×1; disk-flags ×1 |
| `12` | STAX D | `STAX_D` | official | [DE] = A, PC += 1 | preserved | 7 | Decoded | NotRun |
| `13` | INX D | `INX_D` | official | increment DE, PC += 1 | preserved | 5 | Decoded | Disk loader ×230, TURNMON FD8Eh ×1 |
| `14` | INR D | `INR_D` | official | D + 1 modulo 256, PC += 1 | S,Z,P,AC updated, CY preserved | 5 | Decoded | NotRun |
| `15` | DCR D | `DCR_D` | official | D - 1 modulo 256, PC += 1 | S,Z,P,AC updated, CY preserved | 5 | Decoded | NotRun |
| `16` | MVI D | `MVI_D` | official | immediate byte to D, PC += 2 | preserved | 7 | Decoded | disk-flags ×1 |
| `17` | RAL | `RAL` | official | shift A left through CY, PC += 1 | CY updated, other flags preserved | 4 | Decoded | TURNMON print ×3, TURNMON FD31h ×4 |
| `18` | NOP | `NOP` | managed alias | PC += 1 | preserved | 4 | Decoded | NotRun |
| `19` | DAD D | `DAD_D` | official | HL += DE modulo 16 bits, PC += 1 | CY updated | 10 | Decoded | NotRun |
| `1A` | LDAX D | `LDAX_D` | official | A = [DE], PC += 1 | preserved | 7 | Decoded | Disk loader ×230 |
| `1B` | DCX D | `DCX_D` | official | decrement DE, PC += 1 | preserved | 5 | Decoded | NotRun |
| `1C` | INR E | `INR_E` | official | E + 1 modulo 256, PC += 1 | S,Z,P,AC updated, CY preserved | 5 | Decoded | NotRun |
| `1D` | DCR E | `DCR_E` | official | E - 1 modulo 256, PC += 1 | S,Z,P,AC updated, CY preserved | 5 | Decoded | disk-alu ×1 |
| `1E` | MVI E | `MVI_E` | official | immediate byte to E, PC += 2 | preserved | 7 | Decoded | NotRun |
| `1F` | RAR | `RAR` | official | shift A right through CY, PC += 1 | CY updated, other flags preserved | 4 | Decoded | disk-alu ×1 |
| `20` | NOP | `NOP` | managed alias | PC += 1 | preserved | 4 | Decoded | NotRun |
| `21` | LXI H | `LXI_H` | official | load immediate HL, PC += 3 | preserved | 10 | Decoded | Disk loader ×1, TURNMON FD31h nonzero ×1, TURNMON XCHG nonzero ×1, TURNMON SUB/SBB nonzero ×1; inx-b ×1; disk stack ×1; disk-alu ×1; disk-flags ×1 |
| `22` | SHLD | `SHLD` | official | [nn] ← L, [nn+1] ← H, PC += 3 | preserved | 16 | Decoded | NotRun |
| `23` | INX H | `INX_H` | official | increment HL, PC += 1 | preserved | 5 | Decoded | Disk loader ×230, TURNMON FD69h ×1 |
| `24` | INR H | `INR_H` | official | H + 1 modulo 256, PC += 1 | S,Z,P,AC updated, CY preserved | 5 | Decoded | disk-flags ×1 |
| `25` | DCR H | `DCR_H` | official | H - 1 modulo 256, PC += 1 | S,Z,P,AC updated, CY preserved | 5 | Decoded | NotRun |
| `26` | MVI H | `MVI_H` | official | immediate byte to H, PC += 2 | preserved | 7 | Decoded | NotRun |
| `27` | DAA | `DAA` | official | decimal adjust A, PC += 1 | S,Z,P,AC,CY updated | 4 | Decoded | NotRun |
| `28` | NOP | `NOP` | managed alias | PC += 1 | preserved | 4 | Decoded | NotRun |
| `29` | DAD H | `DAD_H` | official | HL += HL modulo 16 bits, PC += 1 | CY updated | 10 | Decoded | TURNMON print ×2, TURNMON FD31h ×4 |
| `2A` | LHLD | `LHLD` | official | L ← [nn], H ← [nn+1], PC += 3 | preserved | 16 | Decoded | NotRun |
| `2B` | DCX H | `DCX_HL` | official | decrement HL, PC += 1 | preserved | 5 | Decoded | TURNMON FD8Eh ×1 |
| `2C` | INR L | `INR_L` | official | L + 1 modulo 256, PC += 1 | S,Z,P,AC updated, CY preserved | 5 | Decoded | NotRun |
| `2D` | DCR L | `DCR_L` | official | L - 1 modulo 256, PC += 1 | S,Z,P,AC updated, CY preserved | 5 | Decoded | NotRun |
| `2E` | MVI L | `MVI_L` | official | immediate byte to L, PC += 2 | preserved | 7 | Decoded | NotRun |
| `2F` | CMA | `CMA` | official | complement A, PC += 1 | preserved | 4 | Decoded | NotRun |
| `30` | NOP | `NOP` | managed alias | PC += 1 | preserved | 4 | Decoded | NotRun |
| `31` | LXI SP | `LXI_SP` | official | load immediate SP, PC += 3 | preserved | 10 | Decoded | TURNMON ×1, Disk loader ×1, TURNMON print ×1, TURNMON FD5Eh ×1, TURNMON FD69h ×1, TURNMON FD16h ×1, TURNMON FD3Eh ×1, TURNMON FD8Eh ×1, TURNMON FD31h ×1, TURNMON RZ taken ×1; TURNMON MAME port path ×2; TURNMON RZ not taken ×1; cz-taken ×1; cz-not-taken ×1; inx-b ×1; cnc-taken ×1; cnc-not-taken ×1; alu-moves ×1; pchl ×1; disk stack ×1; disk-alu ×1; disk-flags ×1 |
| `32` | STA | `STA` | official | [nn] ← A, PC += 3 | preserved | 13 | Decoded | NotRun |
| `33` | INX SP | `INX_SP` | official | increment SP, PC += 1 | preserved | 5 | Decoded | NotRun |
| `34` | INR M | `INR_M` | official | M + 1 modulo 256, PC += 1 | S,Z,P,AC updated, CY preserved | 10 | Decoded | NotRun |
| `35` | DCR M | `DCR_M` | official | M - 1 modulo 256, PC += 1 | S,Z,P,AC updated, CY preserved | 10 | Decoded | NotRun |
| `36` | MVI M | `MVI_M` | official | immediate byte to M, PC += 2 | preserved | 10 | Decoded | NotRun |
| `37` | STC | `STC` | official | set CY, PC += 1 | CY updated | 4 | Decoded | TURNMON RZ taken ×1; TURNMON MAME port path ×1; TURNMON RZ not taken ×1; cnc-not-taken ×1; disk-alu ×1 |
| `38` | NOP | `NOP` | managed alias | PC += 1 | preserved | 4 | Decoded | NotRun |
| `39` | DAD SP | `DAD_SP` | official | HL += SP modulo 16 bits, PC += 1 | CY updated | 10 | Decoded | NotRun |
| `3A` | LDA | `LDA` | official | A ← [nn], PC += 3 | preserved | 13 | Decoded | NotRun |
| `3B` | DCX SP | `DCX_SP` | official | decrement SP, PC += 1 | preserved | 5 | Decoded | NotRun |
| `3C` | INR A | `INR_A` | official | A + 1 modulo 256, PC += 1 | S,Z,P,AC updated, CY preserved | 5 | Decoded | NotRun |
| `3D` | DCR A | `DCR_A` | official | A - 1 modulo 256, PC += 1 | S,Z,P,AC updated, CY preserved | 5 | Decoded | disk-flags ×1 |
| `3E` | MVI A | `MVI_A` | official | immediate byte to A, PC += 2 | preserved | 7 | Decoded | TURNMON ×5, Disk loader ×1, TURNMON print ×2, TURNMON FD5Eh ×2, TURNMON FD69h ×3, TURNMON FD16h ×2, TURNMON FD3Eh ×2, TURNMON FD8Eh ×2, TURNMON FD31h ×2, TURNMON RZ taken ×3; TURNMON MAME port path ×5; TURNMON RZ not taken ×2; cz-taken ×2; cz-not-taken ×2; inx-b ×2; cnc-taken ×3; cnc-not-taken ×2; alu-moves ×3; pchl ×3; disk stack ×2; disk-alu ×3; disk-flags ×3 |
| `3F` | CMC | `CMC` | official | complement CY, PC += 1 | CY updated | 4 | Decoded | NotRun |
| `40` | MOV B,B | `MOV_B_B` | official | B ← B, PC += 1 | preserved | 5 | Decoded | NotRun |
| `41` | MOV B,C | `MOV_B_C` | official | B ← C, PC += 1 | preserved | 5 | Decoded | NotRun |
| `42` | MOV B,D | `MOV_B_D` | official | B ← D, PC += 1 | preserved | 5 | Decoded | NotRun |
| `43` | MOV B,E | `MOV_B_E` | official | B ← E, PC += 1 | preserved | 5 | Decoded | NotRun |
| `44` | MOV B,H | `MOV_B_H` | official | B ← H, PC += 1 | preserved | 5 | Decoded | NotRun |
| `45` | MOV B,L | `MOV_B_L` | official | B ← L, PC += 1 | preserved | 5 | Decoded | TURNMON FD69h ×1 |
| `46` | MOV B,M | `MOV_B_M` | official | B ← M, PC += 1 | preserved | 7 | Decoded | NotRun |
| `47` | MOV B,A | `MOV_B_A` | official | B ← A, PC += 1 | preserved | 5 | Decoded | disk-flags ×1 |
| `48` | MOV C,B | `MOV_C_B` | official | C ← B, PC += 1 | preserved | 5 | Decoded | NotRun |
| `49` | MOV C,C | `MOV_C_C` | official | C ← C, PC += 1 | preserved | 5 | Decoded | NotRun |
| `4A` | MOV C,D | `MOV_C_D` | official | C ← D, PC += 1 | preserved | 5 | Decoded | NotRun |
| `4B` | MOV C,E | `MOV_C_E` | official | C ← E, PC += 1 | preserved | 5 | Decoded | NotRun |
| `4C` | MOV C,H | `MOV_C_H` | official | C ← H, PC += 1 | preserved | 5 | Decoded | disk-flags ×1 |
| `4D` | MOV C,L | `MOV_C_L` | official | C ← L, PC += 1 | preserved | 5 | Decoded | NotRun |
| `4E` | MOV C,M | `MOV_C_M` | official | C ← M, PC += 1 | preserved | 7 | Decoded | NotRun |
| `4F` | MOV C,A | `MOV_C_A` | official | C ← A, PC += 1 | preserved | 5 | Decoded | TURNMON ×3, TURNMON print ×1, TURNMON FD69h ×3, TURNMON FD31h ×2; TURNMON MAME port path ×3; alu-moves ×1 |
| `50` | MOV D,B | `MOV_D_B` | official | D ← B, PC += 1 | preserved | 5 | Decoded | NotRun |
| `51` | MOV D,C | `MOV_D_C` | official | D ← C, PC += 1 | preserved | 5 | Decoded | NotRun |
| `52` | MOV D,D | `MOV_D_D` | official | D ← D, PC += 1 | preserved | 5 | Decoded | NotRun |
| `53` | MOV D,E | `MOV_D_E` | official | D ← E, PC += 1 | preserved | 5 | Decoded | NotRun |
| `54` | MOV D,H | `MOV_D_H` | official | D ← H, PC += 1 | preserved | 5 | Decoded | TURNMON FD31h ×1, TURNMON FD31h nonzero ×1; alu-moves ×1 |
| `55` | MOV D,L | `MOV_D_L` | official | D ← L, PC += 1 | preserved | 5 | Decoded | NotRun |
| `56` | MOV D,M | `MOV_D_M` | official | D ← M, PC += 1 | preserved | 7 | Decoded | NotRun |
| `57` | MOV D,A | `MOV_D_A` | official | D ← A, PC += 1 | preserved | 5 | Decoded | NotRun |
| `58` | MOV E,B | `MOV_E_B` | official | E ← B, PC += 1 | preserved | 5 | Decoded | NotRun |
| `59` | MOV E,C | `MOV_E_C` | official | E ← C, PC += 1 | preserved | 5 | Decoded | NotRun |
| `5A` | MOV E,D | `MOV_E_D` | official | E ← D, PC += 1 | preserved | 5 | Decoded | NotRun |
| `5B` | MOV E,E | `MOV_E_E` | official | E ← E, PC += 1 | preserved | 5 | Decoded | NotRun |
| `5C` | MOV E,H | `MOV_E_H` | official | E ← H, PC += 1 | preserved | 5 | Decoded | NotRun |
| `5D` | MOV E,L | `MOV_E_L` | official | E ← L, PC += 1 | preserved | 5 | Decoded | TURNMON FD31h ×1, TURNMON FD31h nonzero ×1 |
| `5E` | MOV E,M | `MOV_E_M` | official | E ← M, PC += 1 | preserved | 7 | Decoded | NotRun |
| `5F` | MOV E,A | `MOV_E_A` | official | E ← A, PC += 1 | preserved | 5 | Decoded | NotRun |
| `60` | MOV H,B | `MOV_H_B` | official | H ← B, PC += 1 | preserved | 5 | Decoded | NotRun |
| `61` | MOV H,C | `MOV_H_C` | official | H ← C, PC += 1 | preserved | 5 | Decoded | NotRun |
| `62` | MOV H,D | `MOV_H_D` | official | H ← D, PC += 1 | preserved | 5 | Decoded | NotRun |
| `63` | MOV H,E | `MOV_H_E` | official | H ← E, PC += 1 | preserved | 5 | Decoded | NotRun |
| `64` | MOV H,H | `MOV_H_H` | official | H ← H, PC += 1 | preserved | 5 | Decoded | NotRun |
| `65` | MOV H,L | `MOV_H_L` | official | H ← L, PC += 1 | preserved | 5 | Decoded | NotRun |
| `66` | MOV H,M | `MOV_H_M` | official | H ← M, PC += 1 | preserved | 7 | Decoded | NotRun |
| `67` | MOV H,A | `MOV_H_A` | official | H ← A, PC += 1 | preserved | 5 | Decoded | TURNMON FD69h ×1, TURNMON SUB/SBB nonzero ×1; alu-moves ×1; pchl ×1 |
| `68` | MOV L,B | `MOV_L_B` | official | L ← B, PC += 1 | preserved | 5 | Decoded | NotRun |
| `69` | MOV L,C | `MOV_L_C` | official | L ← C, PC += 1 | preserved | 5 | Decoded | NotRun |
| `6A` | MOV L,D | `MOV_L_D` | official | L ← D, PC += 1 | preserved | 5 | Decoded | NotRun |
| `6B` | MOV L,E | `MOV_L_E` | official | L ← E, PC += 1 | preserved | 5 | Decoded | NotRun |
| `6C` | MOV L,H | `MOV_L_H` | official | L ← H, PC += 1 | preserved | 5 | Decoded | NotRun |
| `6D` | MOV L,L | `MOV_L_L` | official | L ← L, PC += 1 | preserved | 5 | Decoded | NotRun |
| `6E` | MOV L,M | `MOV_L_M` | official | L ← M, PC += 1 | preserved | 7 | Decoded | NotRun |
| `6F` | MOV L,A | `MOV_L_A` | official | L ← A, PC += 1 | preserved | 5 | Decoded | TURNMON FD69h ×1, TURNMON SUB/SBB nonzero ×1 |
| `70` | MOV M,B | `MOV_M_B` | official | M ← B, PC += 1 | preserved | 7 | Decoded | NotRun |
| `71` | MOV M,C | `MOV_M_C` | official | M ← C, PC += 1 | preserved | 7 | Decoded | NotRun |
| `72` | MOV M,D | `MOV_M_D` | official | M ← D, PC += 1 | preserved | 7 | Decoded | NotRun |
| `73` | MOV M,E | `MOV_M_E` | official | M ← E, PC += 1 | preserved | 7 | Decoded | NotRun |
| `74` | MOV M,H | `MOV_M_H` | official | M ← H, PC += 1 | preserved | 7 | Decoded | NotRun |
| `75` | MOV M,L | `MOV_M_L` | official | M ← L, PC += 1 | preserved | 7 | Decoded | NotRun |
| `76` | HLT | `HLT` | official | PC += 1, halt | preserved | 7 | Decoded | NotRun |
| `77` | MOV M,A | `MOV_M_A` | official | M ← A, PC += 1 | preserved | 7 | Decoded | Disk loader ×230, TURNMON FD3Eh ×1 |
| `78` | MOV A,B | `MOV_A_B` | official | A ← B, PC += 1 | preserved | 5 | Decoded | TURNMON FD69h ×1 |
| `79` | MOV A,C | `MOV_A_C` | official | A ← C, PC += 1 | preserved | 5 | Decoded | alu-moves ×1 |
| `7A` | MOV A,D | `MOV_A_D` | official | A ← D, PC += 1 | preserved | 5 | Decoded | alu-moves ×1 |
| `7B` | MOV A,E | `MOV_A_E` | official | A ← E, PC += 1 | preserved | 5 | Decoded | TURNMON FD69h ×1 |
| `7C` | MOV A,H | `MOV_A_H` | official | A ← H, PC += 1 | preserved | 5 | Decoded | TURNMON FD69h ×2, TURNMON SUB/SBB nonzero ×1 |
| `7D` | MOV A,L | `MOV_A_L` | official | A ← L, PC += 1 | preserved | 5 | Decoded | TURNMON FD69h ×1, TURNMON SUB/SBB nonzero ×1 |
| `7E` | MOV A,M | `MOV_A_M` | official | A ← M, PC += 1 | preserved | 7 | Decoded | NotRun |
| `7F` | MOV A,A | `MOV_A_A` | official | A ← A, PC += 1 | preserved | 5 | Decoded | NotRun |
| `80` | ADD B | `ADD_B` | official | A ← A + B, PC += 1 | SZP, CY and AC from sum | 4 | Decoded | disk-alu ×1 |
| `81` | ADD C | `ADD_C` | official | A ← A + C, PC += 1 | SZP, CY and AC from sum | 4 | Decoded | TURNMON ×3, TURNMON print ×1, TURNMON FD69h ×3, TURNMON FD31h ×2; TURNMON MAME port path ×3 |
| `82` | ADD D | `ADD_D` | official | A ← A + D, PC += 1 | SZP, CY and AC from sum | 4 | Decoded | NotRun |
| `83` | ADD E | `ADD_E` | official | A ← A + E, PC += 1 | SZP, CY and AC from sum | 4 | Decoded | NotRun |
| `84` | ADD H | `ADD_H` | official | A ← A + H, PC += 1 | SZP, CY and AC from sum | 4 | Decoded | disk-flags ×1 |
| `85` | ADD L | `ADD_L` | official | A ← A + L, PC += 1 | SZP, CY and AC from sum | 4 | Decoded | alu-moves ×1 |
| `86` | ADD M | `ADD_M` | official | A ← A + M, PC += 1 | SZP, CY and AC from sum | 7 | Decoded | NotRun |
| `87` | ADD A | `ADD_A` | official | A ← A + A, PC += 1 | SZP, CY and AC from sum | 4 | Decoded | NotRun |
| `88` | ADC B | `ADC_B` | official | A ← A + B + CY, PC += 1 | SZP, CY and AC from sum | 4 | Decoded | NotRun |
| `89` | ADC C | `ADC_C` | official | A ← A + C + CY, PC += 1 | SZP, CY and AC from sum | 4 | Decoded | NotRun |
| `8A` | ADC D | `ADC_D` | official | A ← A + D + CY, PC += 1 | SZP, CY and AC from sum | 4 | Decoded | NotRun |
| `8B` | ADC E | `ADC_E` | official | A ← A + E + CY, PC += 1 | SZP, CY and AC from sum | 4 | Decoded | NotRun |
| `8C` | ADC H | `ADC_H` | official | A ← A + H + CY, PC += 1 | SZP, CY and AC from sum | 4 | Decoded | NotRun |
| `8D` | ADC L | `ADC_L` | official | A ← A + L + CY, PC += 1 | SZP, CY and AC from sum | 4 | Decoded | NotRun |
| `8E` | ADC M | `ADC_M` | official | A ← A + M + CY, PC += 1 | SZP, CY and AC from sum | 7 | Decoded | NotRun |
| `8F` | ADC A | `ADC_A` | official | A ← A + A + CY, PC += 1 | SZP, CY and AC from sum | 4 | Decoded | NotRun |
| `90` | SUB B | `SUB_B` | official | A ← A − B, PC += 1 | SZP, CY=borrow, AC=no low borrow | 4 | Decoded | NotRun |
| `91` | SUB C | `SUB_C` | official | A ← A − C, PC += 1 | SZP, CY=borrow, AC=no low borrow | 4 | Decoded | NotRun |
| `92` | SUB D | `SUB_D` | official | A ← A − D, PC += 1 | SZP, CY=borrow, AC=no low borrow | 4 | Decoded | NotRun |
| `93` | SUB E | `SUB_E` | official | A ← A − E, PC += 1 | SZP, CY=borrow, AC=no low borrow | 4 | Decoded | TURNMON FD69h ×1, TURNMON SUB/SBB nonzero ×1 |
| `94` | SUB H | `SUB_H` | official | A ← A − H, PC += 1 | SZP, CY=borrow, AC=no low borrow | 4 | Decoded | NotRun |
| `95` | SUB L | `SUB_L` | official | A ← A − L, PC += 1 | SZP, CY=borrow, AC=no low borrow | 4 | Decoded | NotRun |
| `96` | SUB M | `SUB_M` | official | A ← A − M, PC += 1 | SZP, CY=borrow, AC=no low borrow | 7 | Decoded | NotRun |
| `97` | SUB A | `SUB_A` | official | A ← A − A, PC += 1 | SZP, CY=borrow, AC=no low borrow | 4 | Decoded | NotRun |
| `98` | SBB B | `SBB_B` | official | A ← A − B − CY, PC += 1 | SZP, CY=borrow, AC=no low borrow | 4 | Decoded | NotRun |
| `99` | SBB C | `SBB_C` | official | A ← A − C − CY, PC += 1 | SZP, CY=borrow, AC=no low borrow | 4 | Decoded | NotRun |
| `9A` | SBB D | `SBB_D` | official | A ← A − D − CY, PC += 1 | SZP, CY=borrow, AC=no low borrow | 4 | Decoded | TURNMON FD69h ×1, TURNMON SUB/SBB nonzero ×1 |
| `9B` | SBB E | `SBB_E` | official | A ← A − E − CY, PC += 1 | SZP, CY=borrow, AC=no low borrow | 4 | Decoded | NotRun |
| `9C` | SBB H | `SBB_H` | official | A ← A − H − CY, PC += 1 | SZP, CY=borrow, AC=no low borrow | 4 | Decoded | NotRun |
| `9D` | SBB L | `SBB_L` | official | A ← A − L − CY, PC += 1 | SZP, CY=borrow, AC=no low borrow | 4 | Decoded | NotRun |
| `9E` | SBB M | `SBB_M` | official | A ← A − M − CY, PC += 1 | SZP, CY=borrow, AC=no low borrow | 7 | Decoded | NotRun |
| `9F` | SBB A | `SBB_A` | official | A ← A − A − CY, PC += 1 | SZP, CY=borrow, AC=no low borrow | 4 | Decoded | NotRun |
| `A0` | ANA B | `ANA_B` | official | A ← A AND B, PC += 1 | SZP, CY=0, AC=(A3 OR x3) | 4 | Decoded | NotRun |
| `A1` | ANA C | `ANA_C` | official | A ← A AND C, PC += 1 | SZP, CY=0, AC=(A3 OR x3) | 4 | Decoded | NotRun |
| `A2` | ANA D | `ANA_D` | official | A ← A AND D, PC += 1 | SZP, CY=0, AC=(A3 OR x3) | 4 | Decoded | NotRun |
| `A3` | ANA E | `ANA_E` | official | A ← A AND E, PC += 1 | SZP, CY=0, AC=(A3 OR x3) | 4 | Decoded | NotRun |
| `A4` | ANA H | `ANA_H` | official | A ← A AND H, PC += 1 | SZP, CY=0, AC=(A3 OR x3) | 4 | Decoded | NotRun |
| `A5` | ANA L | `ANA_L` | official | A ← A AND L, PC += 1 | SZP, CY=0, AC=(A3 OR x3) | 4 | Decoded | NotRun |
| `A6` | ANA M | `ANA_M` | official | A ← A AND M, PC += 1 | SZP, CY=0, AC=(A3 OR x3) | 7 | Decoded | NotRun |
| `A7` | ANA A | `ANA_A` | official | A ← A AND A, PC += 1 | SZP, CY=0, AC=(A3 OR x3) | 4 | Decoded | NotRun |
| `A8` | XRA B | `XRA_B` | official | A ← A XOR B, PC += 1 | SZP, CY=AC=0 | 4 | Decoded | NotRun |
| `A9` | XRA C | `XRA_C` | official | A ← A XOR C, PC += 1 | SZP, CY=AC=0 | 4 | Decoded | NotRun |
| `AA` | XRA D | `XRA_D` | official | A ← A XOR D, PC += 1 | SZP, CY=AC=0 | 4 | Decoded | NotRun |
| `AB` | XRA E | `XRA_E` | official | A ← A XOR E, PC += 1 | SZP, CY=AC=0 | 4 | Decoded | NotRun |
| `AC` | XRA H | `XRA_H` | official | A ← A XOR H, PC += 1 | SZP, CY=AC=0 | 4 | Decoded | NotRun |
| `AD` | XRA L | `XRA_L` | official | A ← A XOR L, PC += 1 | SZP, CY=AC=0 | 4 | Decoded | NotRun |
| `AE` | XRA M | `XRA_M` | official | A ← A XOR M, PC += 1 | SZP, CY=AC=0 | 7 | Decoded | NotRun |
| `AF` | XRA A | `XRA_A` | official | A ← A XOR A, PC += 1 | SZP, CY=AC=0 | 4 | Decoded | Disk loader ×1, TURNMON FD31h ×1; cz-taken ×1; disk-flags ×1 |
| `B0` | ORA B | `ORA_B` | official | A ← A OR B, PC += 1 | SZP, CY=AC=0 | 4 | Decoded | NotRun |
| `B1` | ORA C | `ORA_C` | official | A ← A OR C, PC += 1 | SZP, CY=AC=0 | 4 | Decoded | NotRun |
| `B2` | ORA D | `ORA_D` | official | A ← A OR D, PC += 1 | SZP, CY=AC=0 | 4 | Decoded | NotRun |
| `B3` | ORA E | `ORA_E` | official | A ← A OR E, PC += 1 | SZP, CY=AC=0 | 4 | Decoded | NotRun |
| `B4` | ORA H | `ORA_H` | official | A ← A OR H, PC += 1 | SZP, CY=AC=0 | 4 | Decoded | NotRun |
| `B5` | ORA L | `ORA_L` | official | A ← A OR L, PC += 1 | SZP, CY=AC=0 | 4 | Decoded | alu-moves ×1 |
| `B6` | ORA M | `ORA_M` | official | A ← A OR M, PC += 1 | SZP, CY=AC=0 | 7 | Decoded | NotRun |
| `B7` | ORA A | `ORA_A` | official | A ← A OR A, PC += 1 | SZP, CY=AC=0 | 4 | Decoded | TURNMON FD69h ×1 |
| `B8` | CMP B | `CMP_B` | official | compare A − B, retain A, PC += 1 | SZP, CY=borrow, AC=no low borrow | 4 | Decoded | alu-moves ×1 |
| `B9` | CMP C | `CMP_C` | official | compare A − C, retain A, PC += 1 | SZP, CY=borrow, AC=no low borrow | 4 | Decoded | NotRun |
| `BA` | CMP D | `CMP_D` | official | compare A − D, retain A, PC += 1 | SZP, CY=borrow, AC=no low borrow | 4 | Decoded | NotRun |
| `BB` | CMP E | `CMP_E` | official | compare A − E, retain A, PC += 1 | SZP, CY=borrow, AC=no low borrow | 4 | Decoded | NotRun |
| `BC` | CMP H | `CMP_H` | official | compare A − H, retain A, PC += 1 | SZP, CY=borrow, AC=no low borrow | 4 | Decoded | disk-alu ×1 |
| `BD` | CMP L | `CMP_L` | official | compare A − L, retain A, PC += 1 | SZP, CY=borrow, AC=no low borrow | 4 | Decoded | disk-flags ×1 |
| `BE` | CMP M | `CMP_M` | official | compare A − M, retain A, PC += 1 | SZP, CY=borrow, AC=no low borrow | 7 | Decoded | TURNMON FD3Eh ×1 |
| `BF` | CMP A | `CMP_A` | official | compare A − A, retain A, PC += 1 | SZP, CY=borrow, AC=no low borrow | 4 | Decoded | NotRun |
| `C0` | RNZ | `RNZ` | official | Z=0 → PC ← pop(), else PC += 1 | preserved | 11 taken / 5 not taken | Decoded | disk-flags ×2 |
| `C1` | POP B | `POP_BC` | official | BC ← pop(), PC += 1 | preserved | 10 | Decoded | disk stack ×1 |
| `C2` | JNZ | `JNZ` | official | Z=0 → PC ← nn, else PC += 3 | preserved | 10 | Decoded | Disk loader ×299, TURNMON FD69h ×1, TURNMON FD16h ×1, TURNMON FD8Eh ×1, TURNMON FD31h ×1; TURNMON MAME port path ×1 |
| `C3` | JMP | `JMP` | official | PC ← nn | preserved | 10 | Decoded | TURNMON ×1, Disk loader ×2, TURNMON FD31h ×1; TURNMON MAME port path ×2 |
| `C4` | CNZ | `CNZ` | official | Z=0 → push(PC+3), PC ← nn, else PC += 3 | preserved | 17 taken / 11 not taken | Decoded | NotRun |
| `C5` | PUSH B | `PUSH_B` | official | push(BC), PC += 1 | preserved | 11 | Decoded | disk stack ×1 |
| `C6` | ADI | `ADI` | official | A ← A + d8, PC += 2 | SZP,AC,CY updated | 7 | Decoded | NotRun (source correction; independent retirement pending) |
| `C7` | RST 0 | `RST_0` | official | push(PC+1), PC ← 00h | preserved | 11 | Decoded | NotRun |
| `C8` | RZ | `RZ` | official | Z=1 → PC ← pop(), else PC += 1 | preserved | 11 taken / 5 not taken | Decoded | TURNMON RZ taken ×1; TURNMON MAME port path ×1; TURNMON RZ not taken ×1 |
| `C9` | RET | `RET` | official | PC ← pop() | preserved | 10 | Decoded | TURNMON ×3, TURNMON print ×1, TURNMON FD69h ×2, TURNMON FD31h ×1; TURNMON MAME port path ×2 |
| `CA` | JZ | `JZ` | official | Z=1 → PC ← nn, else PC += 3 | preserved | 10 | Decoded | TURNMON FD16h ×1, TURNMON FD3Eh ×1 |
| `CB` | JMP | `JMP` | managed alias | PC ← nn | preserved | 10 | Decoded | NotRun |
| `CC` | CZ | `CZ` | official | Z=1 → push(PC+3), PC ← nn, else PC += 3 | preserved | 17 taken / 11 not taken | Decoded | TURNMON FD16h ×1; cz-taken ×1; cz-not-taken ×1 |
| `CD` | CALL | `CALL` | official | push(PC+3), PC ← nn | preserved | 17 | Decoded | TURNMON ×4, TURNMON print ×2, TURNMON FD69h ×3, TURNMON FD31h ×3; TURNMON MAME port path ×3; cz-taken ×1; inx-b ×1 |
| `CE` | ACI | `ACI` | official | A ← A + d8 + CY, PC += 2 | SZP, CY and AC from sum | 7 | Decoded | NotRun |
| `CF` | RST 1 | `RST_1` | official | push(PC+1), PC ← 08h | preserved | 11 | Decoded | NotRun |
| `D0` | RNC | `RNC` | official | CY=0 → PC ← pop(), else PC += 1 | preserved | 11 taken / 5 not taken | Decoded | NotRun |
| `D1` | POP D | `POP_DE` | official | DE ← pop(), PC += 1 | preserved | 10 | Decoded | disk stack ×1 |
| `D2` | JNC | `JNC` | official | CY=0 → PC ← nn, else PC += 3 | preserved | 10 | Decoded | TURNMON ×133, TURNMON print ×1, TURNMON FD69h ×36, TURNMON FD31h ×8; TURNMON MAME port path ×67 |
| `D3` | OUT | `OUT` | official | port[d8] ← A, PC += 2 | preserved | 10 | Decoded | TURNMON ×5, Disk loader ×2, TURNMON print ×3, TURNMON FD5Eh ×2, TURNMON FD69h ×4, TURNMON FD16h ×2, TURNMON FD3Eh ×2, TURNMON FD8Eh ×2, TURNMON FD31h ×3, TURNMON RZ taken ×2; TURNMON MAME port path ×4; TURNMON RZ not taken ×2; cz-taken ×2; cz-not-taken ×2; inx-b ×2; cnc-taken ×2; cnc-not-taken ×2; alu-moves ×2; pchl ×2; disk stack ×2; disk-alu ×2; disk-flags ×2 |
| `D4` | CNC | `CNC` | official | CY=0 → push(PC+3), PC ← nn, else PC += 3 | preserved | 17 taken / 11 not taken | Decoded | cnc-taken ×1; cnc-not-taken ×1 |
| `D5` | PUSH D | `PUSH_DE` | official | push(DE), PC += 1 | preserved | 11 | Decoded | disk stack ×2; disk-flags ×1 |
| `D6` | SUI | `SUI` | official | A ← A − d8, PC += 2 | SZP, CY=borrow, AC=no low borrow | 7 | Decoded | NotRun |
| `D7` | RST 2 | `RST_2` | official | push(PC+1), PC ← 10h | preserved | 11 | Decoded | NotRun |
| `D8` | RC | `RC` | official | CY=1 → PC ← pop(), else PC += 1 | preserved | 11 taken / 5 not taken | Decoded | NotRun |
| `D9` | RET | `RET` | managed alias | PC ← pop() | preserved | 10 | Decoded | NotRun |
| `DA` | JC | `JC` | official | CY=1 → PC ← nn, else PC += 3 | preserved | 10 | Decoded | TURNMON FD3Eh ×1, TURNMON XCHG nonzero ×1 |
| `DB` | IN | `IN_D8` | official | A ← port[d8], PC += 2 | preserved | 10 | Decoded | TURNMON ×133, Disk loader ×70, TURNMON print ×1, TURNMON FD69h ×37, TURNMON FD31h ×9; TURNMON MAME port path ×68; inx-b ×1 |
| `DC` | CC | `CC` | official | CY=1 → push(PC+3), PC ← nn, else PC += 3 | preserved | 17 taken / 11 not taken | Decoded | NotRun |
| `DD` | CALL | `CALL` | managed alias | push(PC+3), PC ← nn | preserved | 17 | Decoded | NotRun |
| `DE` | SBI | `SBI` | official | A ← A − d8 − CY, PC += 2 | SZP, CY=borrow, AC=no low borrow | 7 | Decoded | NotRun |
| `DF` | RST 3 | `RST_3` | official | push(PC+1), PC ← 18h | preserved | 11 | Decoded | NotRun |
| `E0` | RPO | `RPO` | official | P=0 → PC ← pop(), else PC += 1 | preserved | 11 taken / 5 not taken | Decoded | NotRun |
| `E1` | POP H | `POP_HL` | official | HL ← pop(), PC += 1 | preserved | 10 | Decoded | disk stack ×1 |
| `E2` | JPO | `JPO` | official | P=0 → PC ← nn, else PC += 3 | preserved | 10 | Decoded | NotRun |
| `E3` | XTHL | `XTHL` | official | L ↔ [SP], H ↔ [SP+1], PC += 1 | preserved | 18 | Decoded | NotRun |
| `E4` | CPO | `CPO` | official | P=0 → push(PC+3), PC ← nn, else PC += 3 | preserved | 17 taken / 11 not taken | Decoded | NotRun |
| `E5` | PUSH H | `PUSH_HL` | official | push(HL), PC += 1 | preserved | 11 | Decoded | NotRun |
| `E6` | ANI | `ANI` | official | A ← A AND d8, PC += 2 | SZP, CY=0, AC=(A3 OR x3) | 7 | Decoded | Disk loader ×70, TURNMON print ×2, TURNMON FD31h ×2; TURNMON MAME port path ×1 |
| `E7` | RST 4 | `RST_4` | official | push(PC+1), PC ← 20h | preserved | 11 | Decoded | NotRun |
| `E8` | RPE | `RPE` | official | P=1 → PC ← pop(), else PC += 1 | preserved | 11 taken / 5 not taken | Decoded | NotRun |
| `E9` | PCHL | `PCHL` | official | PC = HL | preserved | 5 | Decoded | pchl ×1 |
| `EA` | JPE | `JPE` | official | P=1 → PC ← nn, else PC += 3 | preserved | 10 | Decoded | NotRun |
| `EB` | XCHG | `XCHG` | official | exchange DE and HL, PC += 1 | preserved | 4 | Decoded | TURNMON FD3Eh ×1, TURNMON XCHG nonzero ×1 |
| `EC` | CPE | `CPE` | official | P=1 → push(PC+3), PC ← nn, else PC += 3 | preserved | 17 taken / 11 not taken | Decoded | NotRun |
| `ED` | CALL | `CALL` | managed alias | push(PC+3), PC ← nn | preserved | 17 | Decoded | NotRun |
| `EE` | XRI | `XRI` | official | A ← A XOR d8, PC += 2 | SZP, CY=AC=0 | 7 | Decoded | NotRun; TURNMON MAME port path ×1 |
| `EF` | RST 5 | `RST_5` | official | push(PC+1), PC ← 28h | preserved | 11 | Decoded | NotRun |
| `F0` | RP | `RP` | official | S=0 → PC ← pop(), else PC += 1 | preserved | 11 taken / 5 not taken | Decoded | NotRun |
| `F1` | POP PSW | `POP_PSW` | official | A:PSW ← pop(), PC += 1 | restore S,Z,AC,P,CY | 10 | Decoded | TURNMON ×3, TURNMON print ×1, TURNMON FD69h ×2, TURNMON FD31h ×1; TURNMON MAME port path ×2 |
| `F2` | JP | `JP` | official | S=0 → PC ← nn, else PC += 3 | preserved | 10 | Decoded | TURNMON FD5Eh ×1 |
| `F3` | DI | `DI` | official | disable interrupts, clear delay, PC += 1 | preserved | 4 | Decoded | Disk loader ×1 |
| `F4` | CP | `CP` | official | S=0 → push(PC+3), PC ← nn, else PC += 3 | preserved | 17 taken / 11 not taken | Decoded | NotRun |
| `F5` | PUSH PSW | `PUSH_PSW` | official | push(A:PSW), PC += 1 | preserved | 11 | Decoded | TURNMON ×3, TURNMON print ×1, TURNMON FD69h ×3, TURNMON FD31h ×2; TURNMON MAME port path ×3 |
| `F6` | ORI | `ORI_D` | official | A ← A OR d8, PC += 2 | SZP, CY=AC=0 | 7 | Decoded | TURNMON print ×1, TURNMON FD31h ×2 |
| `F7` | RST 6 | `RST_6` | official | push(PC+1), PC ← 30h | preserved | 11 | Decoded | NotRun |
| `F8` | RM | `RM` | official | S=1 → PC ← pop(), else PC += 1 | preserved | 11 taken / 5 not taken | Decoded | NotRun |
| `F9` | SPHL | `SPHL` | official | SP = HL, PC += 1 | preserved | 5 | Decoded | NotRun |
| `FA` | JM | `JM` | official | S=1 → PC ← nn, else PC += 3 | preserved | 10 | Decoded | NotRun |
| `FB` | EI | `EI` | official | schedule enable after next instruction, PC += 1 | preserved | 4 | Decoded | NotRun |
| `FC` | CM | `CM` | official | S=1 → push(PC+3), PC ← nn, else PC += 3 | preserved | 17 taken / 11 not taken | Decoded | NotRun |
| `FD` | CALL | `CALL` | managed alias | push(PC+3), PC ← nn | preserved | 17 | Decoded | NotRun |
| `FE` | CPI | `CPI` | official | compare A − d8, retain A, PC += 2 | SZP, CY=borrow, AC=no low borrow | 7 | Decoded | TURNMON FD16h ×3, TURNMON RZ taken ×1; TURNMON MAME port path ×1; TURNMON RZ not taken ×1; cz-not-taken ×1 |
| `FF` | RST 7 | `RST_7` | official | push(PC+1), PC ← 38h | preserved | 11 | Decoded | NotRun |
