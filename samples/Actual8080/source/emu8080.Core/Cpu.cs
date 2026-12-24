using System;
using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace emu8080.Core
{
    public class Cpu
    {
        private readonly ConcurrentQueue<byte> _interrupts = new();

        public Registers Registers { get; }
        public Bus Bus { get; }
        public bool IsHalted { get; internal set; }
        private int interruptEnableDelay;

        public Cpu(Registers registers, Bus bus)
        {
            Registers = registers;
            Bus = bus;
        }

        // Compatibility for existing managed callers. Dispatch covers every byte.
        public Cpu(Registers registers, Bus bus, ILogger<Cpu> logger) : this(registers, bus) { }

        public void Reset()
        {
            Registers.Reset();
            IsHalted = false;
            while (_interrupts.TryDequeue(out _)) { }
            DisableInterrupts();
        }

        internal void ScheduleInterruptEnable()
        {
            if (!Bus.InterruptEnabled && interruptEnableDelay == 0)
                interruptEnableDelay = 2;
        }

        internal void DisableInterrupts()
        {
            interruptEnableDelay = 0;
            Bus.Interrupt(false);
        }

        /// <summary>Queues a single-byte RST opcode supplied by the interrupting device.</summary>
        public void AddInterrupt(byte op_code)
        {
            if ((op_code & 0xC7) != 0xC7)
                throw new ArgumentOutOfRangeException(nameof(op_code), "Interrupt delivery requires an RST opcode.");
            _interrupts.Enqueue(op_code);
        }

        public int Step(Memory memory)
        {
            if (Bus.InterruptEnabled && _interrupts.TryDequeue(out byte opcode))
            {
                IsHalted = false;
                DisableInterrupts();
                return Ops.RestartAt(memory, this, (opcode >> 3) & 7, Registers.ProgramCounter);
            }

            if (IsHalted) return 4;

            int cycles = ProcessOp(memory, Registers.ProgramCounter);
            if (interruptEnableDelay > 0 && --interruptEnableDelay == 0)
                Bus.Interrupt(true);
            return cycles;
        }

        private int ProcessOp(Memory memory, ushort loc) =>
            memory[loc] switch
            {
                0x00 => Ops.NOP(memory, this),
                0x01 => Ops.LXI_B(memory, this),
                0x02 => Ops.STAX_B(memory, this),
                0x03 => Ops.INX_B(memory, this),
                0x04 => Ops.INR_B(memory, this),
                0x05 => Ops.DCR_B(memory, this),
                0x06 => Ops.MVI_B(memory, this),
                0x07 => Ops.RLC(memory, this),
                0x08 => Ops.NOP(memory, this),
                0x09 => Ops.DAD_B(memory, this),
                0x0A => Ops.LDAX_B(memory, this),
                0x0B => Ops.DCX_B(memory, this),
                0x0C => Ops.INR_C(memory, this),
                0x0D => Ops.DCR_C(memory, this),
                0x0E => Ops.MVI_C(memory, this),
                0x0F => Ops.RRC(memory, this),
                0x10 => Ops.NOP(memory, this),
                0x11 => Ops.LXI_D(memory, this),
                0x12 => Ops.STAX_D(memory, this),
                0x13 => Ops.INX_D(memory, this),
                0x14 => Ops.INR_D(memory, this),
                0x15 => Ops.DCR_D(memory, this),
                0x16 => Ops.MVI_D(memory, this),
                0x17 => Ops.RAL(memory, this),
                0x18 => Ops.NOP(memory, this),
                0x19 => Ops.DAD_D(memory, this),
                0x1A => Ops.LDAX_D(memory, this),
                0x1B => Ops.DCX_D(memory, this),
                0x1C => Ops.INR_E(memory, this),
                0x1D => Ops.DCR_E(memory, this),
                0x1E => Ops.MVI_E(memory, this),
                0x1F => Ops.RAR(memory, this),
                0x20 => Ops.NOP(memory, this),
                0x21 => Ops.LXI_H(memory, this),
                0x22 => Ops.SHLD(memory, this),
                0x23 => Ops.INX_H(memory, this),
                0x24 => Ops.INR_H(memory, this),
                0x25 => Ops.DCR_H(memory, this),
                0x26 => Ops.MVI_H(memory, this),
                0x27 => Ops.DAA(memory, this),
                0x28 => Ops.NOP(memory, this),
                0x29 => Ops.DAD_H(memory, this),
                0x2A => Ops.LHLD(memory, this),
                0x2B => Ops.DCX_HL(memory, this),
                0x2C => Ops.INR_L(memory, this),
                0x2D => Ops.DCR_L(memory, this),
                0x2E => Ops.MVI_L(memory, this),
                0x2F => Ops.CMA(memory, this),
                0x30 => Ops.NOP(memory, this),
                0x31 => Ops.LXI_SP(memory, this),
                0x32 => Ops.STA(memory, this),
                0x33 => Ops.INX_SP(memory, this),
                0x34 => Ops.INR_M(memory, this),
                0x35 => Ops.DCR_M(memory, this),
                0x36 => Ops.MVI_M(memory, this),
                0x37 => Ops.STC(memory, this),
                0x38 => Ops.NOP(memory, this),
                0x39 => Ops.DAD_SP(memory, this),
                0x3A => Ops.LDA(memory, this),
                0x3B => Ops.DCX_SP(memory, this),
                0x3C => Ops.INR_A(memory, this),
                0x3D => Ops.DCR_A(memory, this),
                0x3E => Ops.MVI_A(memory, this),
                0x3F => Ops.CMC(memory, this),
                0x40 => Ops.MOV_B_B(memory, this),
                0x41 => Ops.MOV_B_C(memory, this),
                0x42 => Ops.MOV_B_D(memory, this),
                0x43 => Ops.MOV_B_E(memory, this),
                0x44 => Ops.MOV_B_H(memory, this),
                0x45 => Ops.MOV_B_L(memory, this),
                0x46 => Ops.MOV_B_M(memory, this),
                0x47 => Ops.MOV_B_A(memory, this),
                0x48 => Ops.MOV_C_B(memory, this),
                0x49 => Ops.MOV_C_C(memory, this),
                0x4A => Ops.MOV_C_D(memory, this),
                0x4B => Ops.MOV_C_E(memory, this),
                0x4C => Ops.MOV_C_H(memory, this),
                0x4D => Ops.MOV_C_L(memory, this),
                0x4E => Ops.MOV_C_M(memory, this),
                0x4F => Ops.MOV_C_A(memory, this),
                0x50 => Ops.MOV_D_B(memory, this),
                0x51 => Ops.MOV_D_C(memory, this),
                0x52 => Ops.MOV_D_D(memory, this),
                0x53 => Ops.MOV_D_E(memory, this),
                0x54 => Ops.MOV_D_H(memory, this),
                0x55 => Ops.MOV_D_L(memory, this),
                0x56 => Ops.MOV_D_M(memory, this),
                0x57 => Ops.MOV_D_A(memory, this),
                0x58 => Ops.MOV_E_B(memory, this),
                0x59 => Ops.MOV_E_C(memory, this),
                0x5A => Ops.MOV_E_D(memory, this),
                0x5B => Ops.MOV_E_E(memory, this),
                0x5C => Ops.MOV_E_H(memory, this),
                0x5D => Ops.MOV_E_L(memory, this),
                0x5E => Ops.MOV_E_M(memory, this),
                0x5F => Ops.MOV_E_A(memory, this),
                0x60 => Ops.MOV_H_B(memory, this),
                0x61 => Ops.MOV_H_C(memory, this),
                0x62 => Ops.MOV_H_D(memory, this),
                0x63 => Ops.MOV_H_E(memory, this),
                0x64 => Ops.MOV_H_H(memory, this),
                0x65 => Ops.MOV_H_L(memory, this),
                0x66 => Ops.MOV_H_M(memory, this),
                0x67 => Ops.MOV_H_A(memory, this),
                0x68 => Ops.MOV_L_B(memory, this),
                0x69 => Ops.MOV_L_C(memory, this),
                0x6A => Ops.MOV_L_D(memory, this),
                0x6B => Ops.MOV_L_E(memory, this),
                0x6C => Ops.MOV_L_H(memory, this),
                0x6D => Ops.MOV_L_L(memory, this),
                0x6E => Ops.MOV_L_M(memory, this),
                0x6F => Ops.MOV_L_A(memory, this),
                0x70 => Ops.MOV_M_B(memory, this),
                0x71 => Ops.MOV_M_C(memory, this),
                0x72 => Ops.MOV_M_D(memory, this),
                0x73 => Ops.MOV_M_E(memory, this),
                0x74 => Ops.MOV_M_H(memory, this),
                0x75 => Ops.MOV_M_L(memory, this),
                0x76 => Ops.HLT(memory, this),
                0x77 => Ops.MOV_M_A(memory, this),
                0x78 => Ops.MOV_A_B(memory, this),
                0x79 => Ops.MOV_A_C(memory, this),
                0x7A => Ops.MOV_A_D(memory, this),
                0x7B => Ops.MOV_A_E(memory, this),
                0x7C => Ops.MOV_A_H(memory, this),
                0x7D => Ops.MOV_A_L(memory, this),
                0x7E => Ops.MOV_A_M(memory, this),
                0x7F => Ops.MOV_A_A(memory, this),
                0x80 => Ops.ADD_B(memory, this),
                0x81 => Ops.ADD_C(memory, this),
                0x82 => Ops.ADD_D(memory, this),
                0x83 => Ops.ADD_E(memory, this),
                0x84 => Ops.ADD_H(memory, this),
                0x85 => Ops.ADD_L(memory, this),
                0x86 => Ops.ADD_M(memory, this),
                0x87 => Ops.ADD_A(memory, this),
                0x88 => Ops.ADC_B(memory, this),
                0x89 => Ops.ADC_C(memory, this),
                0x8A => Ops.ADC_D(memory, this),
                0x8B => Ops.ADC_E(memory, this),
                0x8C => Ops.ADC_H(memory, this),
                0x8D => Ops.ADC_L(memory, this),
                0x8E => Ops.ADC_M(memory, this),
                0x8F => Ops.ADC_A(memory, this),
                0x90 => Ops.SUB_B(memory, this),
                0x91 => Ops.SUB_C(memory, this),
                0x92 => Ops.SUB_D(memory, this),
                0x93 => Ops.SUB_E(memory, this),
                0x94 => Ops.SUB_H(memory, this),
                0x95 => Ops.SUB_L(memory, this),
                0x96 => Ops.SUB_M(memory, this),
                0x97 => Ops.SUB_A(memory, this),
                0x98 => Ops.SBB_B(memory, this),
                0x99 => Ops.SBB_C(memory, this),
                0x9A => Ops.SBB_D(memory, this),
                0x9B => Ops.SBB_E(memory, this),
                0x9C => Ops.SBB_H(memory, this),
                0x9D => Ops.SBB_L(memory, this),
                0x9E => Ops.SBB_M(memory, this),
                0x9F => Ops.SBB_A(memory, this),
                0xA0 => Ops.ANA_B(memory, this),
                0xA1 => Ops.ANA_C(memory, this),
                0xA2 => Ops.ANA_D(memory, this),
                0xA3 => Ops.ANA_E(memory, this),
                0xA4 => Ops.ANA_H(memory, this),
                0xA5 => Ops.ANA_L(memory, this),
                0xA6 => Ops.ANA_M(memory, this),
                0xA7 => Ops.ANA_A(memory, this),
                0xA8 => Ops.XRA_B(memory, this),
                0xA9 => Ops.XRA_C(memory, this),
                0xAA => Ops.XRA_D(memory, this),
                0xAB => Ops.XRA_E(memory, this),
                0xAC => Ops.XRA_H(memory, this),
                0xAD => Ops.XRA_L(memory, this),
                0xAE => Ops.XRA_M(memory, this),
                0xAF => Ops.XRA_A(memory, this),
                0xB0 => Ops.ORA_B(memory, this),
                0xB1 => Ops.ORA_C(memory, this),
                0xB2 => Ops.ORA_D(memory, this),
                0xB3 => Ops.ORA_E(memory, this),
                0xB4 => Ops.ORA_H(memory, this),
                0xB5 => Ops.ORA_L(memory, this),
                0xB6 => Ops.ORA_M(memory, this),
                0xB7 => Ops.ORA_A(memory, this),
                0xB8 => Ops.CMP_B(memory, this),
                0xB9 => Ops.CMP_C(memory, this),
                0xBA => Ops.CMP_D(memory, this),
                0xBB => Ops.CMP_E(memory, this),
                0xBC => Ops.CMP_H(memory, this),
                0xBD => Ops.CMP_L(memory, this),
                0xBE => Ops.CMP_M(memory, this),
                0xBF => Ops.CMP_A(memory, this),
                0xC0 => Ops.RNZ(memory, this),
                0xC1 => Ops.POP_BC(memory, this),
                0xC2 => Ops.JNZ(memory, this),
                0xC3 => Ops.JMP(memory, this),
                0xC4 => Ops.CNZ(memory, this),
                0xC5 => Ops.PUSH_B(memory, this),
                0xC6 => Ops.ADI(memory, this),
                0xC7 => Ops.RST_0(memory, this),
                0xC8 => Ops.RZ(memory, this),
                0xC9 => Ops.RET(memory, this),
                0xCA => Ops.JZ(memory, this),
                0xCB => Ops.JMP(memory, this),
                0xCC => Ops.CZ(memory, this),
                0xCD => Ops.CALL(memory, this),
                0xCE => Ops.ACI(memory, this),
                0xCF => Ops.RST_1(memory, this),
                0xD0 => Ops.RNC(memory, this),
                0xD1 => Ops.POP_DE(memory, this),
                0xD2 => Ops.JNC(memory, this),
                0xD3 => Ops.OUT(memory, this),
                0xD4 => Ops.CNC(memory, this),
                0xD5 => Ops.PUSH_DE(memory, this),
                0xD6 => Ops.SUI(memory, this),
                0xD7 => Ops.RST_2(memory, this),
                0xD8 => Ops.RC(memory, this),
                0xD9 => Ops.RET(memory, this),
                0xDA => Ops.JC(memory, this),
                0xDB => Ops.IN_D8(memory, this),
                0xDC => Ops.CC(memory, this),
                0xDD => Ops.CALL(memory, this),
                0xDE => Ops.SBI(memory, this),
                0xDF => Ops.RST_3(memory, this),
                0xE0 => Ops.RPO(memory, this),
                0xE1 => Ops.POP_HL(memory, this),
                0xE2 => Ops.JPO(memory, this),
                0xE3 => Ops.XTHL(memory, this),
                0xE4 => Ops.CPO(memory, this),
                0xE5 => Ops.PUSH_HL(memory, this),
                0xE6 => Ops.ANI(memory, this),
                0xE7 => Ops.RST_4(memory, this),
                0xE8 => Ops.RPE(memory, this),
                0xE9 => Ops.PCHL(memory, this),
                0xEA => Ops.JPE(memory, this),
                0xEB => Ops.XCHG(memory, this),
                0xEC => Ops.CPE(memory, this),
                0xED => Ops.CALL(memory, this),
                0xEE => Ops.XRI(memory, this),
                0xEF => Ops.RST_5(memory, this),
                0xF0 => Ops.RP(memory, this),
                0xF1 => Ops.POP_PSW(memory, this),
                0xF2 => Ops.JP(memory, this),
                0xF3 => Ops.DI(memory, this),
                0xF4 => Ops.CP(memory, this),
                0xF5 => Ops.PUSH_PSW(memory, this),
                0xF6 => Ops.ORI_D(memory, this),
                0xF7 => Ops.RST_6(memory, this),
                0xF8 => Ops.RM(memory, this),
                0xF9 => Ops.SPHL(memory, this),
                0xFA => Ops.JM(memory, this),
                0xFB => Ops.EI(memory, this),
                0xFC => Ops.CM(memory, this),
                0xFD => Ops.CALL(memory, this),
                0xFE => Ops.CPI(memory, this),
                0xFF => Ops.RST_7(memory, this),
            };
    }
}
