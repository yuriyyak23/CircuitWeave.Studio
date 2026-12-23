using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Microsoft.Extensions.Logging;

namespace emu8080.Core
{
    public class Cpu
    {
        private static readonly Dictionary<byte, Func<Memory, Cpu, int>> _ops;

        private readonly ILogger<Cpu> _logger;
        private readonly ConcurrentQueue<byte> _interrupts;

        static Cpu()
        {
            _ops = new Dictionary<byte, Func<Memory, Cpu, int>>()
            {
                { 0x00, Ops.NOP },
                { 0x01, Ops.LXI_B },
                { 0x02, Ops.STAX_B },
                { 0x03, Ops.INX_B },
                { 0x04, Ops.INR_B },
                { 0x05, Ops.DCR_B },
                { 0x06, Ops.MVI_B },
                { 0x07, Ops.RLC },
                { 0x08, Ops.NOP },
                { 0x09, Ops.DAD_B },
                { 0x0a, Ops.LDAX_B },
                { 0x0b, Ops.DCX_B },
                { 0x0d, Ops.DCR_C },
                { 0x0e, Ops.MVI_C },
                { 0x0f, Ops.RRC },
                { 0x10, Ops.NOP },
                { 0x11, Ops.LXI_D },
                { 0x12, Ops.STAX_D },
                { 0x13, Ops.INX_D },
                { 0x14, Ops.INR_D },
                { 0x15, Ops.DCR_D},
                { 0x18, Ops.NOP },
                { 0x19, Ops.DAD_D},
                { 0x1a, Ops.LDAX_D},
                { 0x1c, Ops.INR_E },
                { 0x1d, Ops.DCR_E },
                { 0x1e, Ops.MVI_E },
                { 0x1f, Ops.RAR },
                { 0x20, Ops.NOP },
                { 0x21, Ops.LXI_H },
                { 0x22, Ops.SHLD },
                { 0x23, Ops.INX_H },
                { 0x24, Ops.INR_H },
                { 0x25, Ops.DCR_H },
                { 0x26, Ops.MVI_H },
                { 0x28, Ops.NOP },
                { 0x29, Ops.DAD_H },
                { 0x2a, Ops.LHLD },
                { 0x2b, Ops.DCX_HL },
                { 0x2e, Ops.MVI_L },
                { 0x2f, Ops.CMA },
                { 0x30, Ops.NOP },
                { 0x31, Ops.LXI_SP },
                { 0x32, Ops.STA },
                { 0x35, Ops.DCR_M },
                { 0x36, Ops.MVI_M },
                { 0x37, Ops.STC },
                { 0x38, Ops.NOP },
                { 0x39, Ops.DAD_SP },
                { 0x3a, Ops.LDA },
                { 0x3c, Ops.INR_A },
                { 0x3d, Ops.DCR_A },
                { 0x3e, Ops.MVI_A },
                { 0x3f, Ops.CMC },
                { 0x40, Ops.MOV_B_B },
                { 0x41, Ops.MOV_B_C },
                { 0x42, Ops.MOV_B_D },
                { 0x43, Ops.MOV_B_E },
                { 0x44, Ops.MOV_B_H },
                { 0x45, Ops.MOV_B_L },
                { 0x46, Ops.MOV_B_M },
                { 0x47, Ops.MOV_B_A },
                { 0x48, Ops.MOV_C_B },
                { 0x49, Ops.MOV_C_C },
                { 0x4a, Ops.MOV_C_D },
                { 0x4b, Ops.MOV_C_E },
                { 0x4c, Ops.MOV_C_H },
                { 0x4d, Ops.MOV_C_L },
                { 0x4e, Ops.MOV_C_M },
                { 0x4f, Ops.MOV_C_A },
                { 0x54, Ops.MOV_D_H },
                { 0x50, Ops.MOV_D_B },
                { 0x51, Ops.MOV_D_C },
                { 0x52, Ops.MOV_D_D },
                { 0x53, Ops.MOV_D_E },
                { 0x55, Ops.MOV_D_L },
                { 0x56, Ops.MOV_D_M },
                { 0x57, Ops.MOV_D_A },
                { 0x58, Ops.MOV_E_B },
                { 0x59, Ops.MOV_E_C },
                { 0x5a, Ops.MOV_E_D },
                { 0x5b, Ops.MOV_E_E },
                { 0x5c, Ops.MOV_E_H },
                { 0x5d, Ops.MOV_E_L },
                { 0x5f, Ops.MOV_E_A },
                { 0x5e, Ops.MOV_E_M },
                { 0x60, Ops.MOV_H_B },
                { 0x61, Ops.MOV_H_C },
                { 0x62, Ops.MOV_H_D },
                { 0x63, Ops.MOV_H_E },
                { 0x64, Ops.MOV_H_H },
                { 0x66, Ops.MOV_H_M },
                { 0x67, Ops.MOV_H_A },
                { 0x65, Ops.MOV_H_L },
                { 0x69, Ops.MOV_L_C },
                { 0x68, Ops.MOV_L_B },
                { 0x6a, Ops.MOV_L_D },
                { 0x6b, Ops.MOV_L_E },
                { 0x6c, Ops.MOV_L_H },
                { 0x6d, Ops.MOV_L_L },
                { 0x6f, Ops.MOV_L_A },
                { 0x6e, Ops.MOV_L_M },
                { 0x76, Ops.HLT },
                { 0x77, Ops.MOV_M_A },
                { 0x70, Ops.MOV_M_B },
                { 0x71, Ops.MOV_M_C },
                { 0x72, Ops.MOV_M_D },
                { 0x73, Ops.MOV_M_E },
                { 0x74, Ops.MOV_M_H },
                { 0x75, Ops.MOV_M_L },
                { 0x78, Ops.MOV_A_B },
                { 0x79, Ops.MOV_A_C },
                { 0x7a, Ops.MOV_A_D },
                { 0x7b, Ops.MOV_A_E },
                { 0x7c, Ops.MOV_A_H },
                { 0x7d, Ops.MOV_A_L },
                { 0x7e, Ops.MOV_A_M },
                { 0x7f, Ops.MOV_A_A },
                { 0x80, Ops.ADD_B },
                { 0x81, Ops.ADD_C },
                { 0x82, Ops.ADD_D },
                { 0x83, Ops.ADD_E },
                { 0x84, Ops.ADD_H },
                { 0x85, Ops.ADD_L },
                { 0x86, Ops.ADD_M },
                { 0x87, Ops.ADD_A },
                { 0x88, Ops.ADC_B },
                { 0x89, Ops.ADC_C },
                { 0x8a, Ops.ADC_D },
                { 0x8b, Ops.ADC_E },
                { 0x8c, Ops.ADC_H },
                { 0x8d, Ops.ADC_L },
                { 0x8e, Ops.ADC_M },
                { 0x8f, Ops.ADC_A },
                { 0x90, Ops.SUB_B },
                { 0x91, Ops.SUB_C },
                { 0x92, Ops.SUB_D },
                { 0x93, Ops.SUB_E },
                { 0x94, Ops.SUB_H },
                { 0x95, Ops.SUB_L },
                { 0x96, Ops.SUB_M },
                { 0x97, Ops.SUB_A },
                { 0x98, Ops.SBB_B },
                { 0xa1, Ops.ANA_C },
                { 0xa2, Ops.ANA_D },
                { 0xa3, Ops.ANA_E },
                { 0xa4, Ops.ANA_H },
                { 0xa5, Ops.ANA_L },
                { 0xa6, Ops.ANA_M },
                { 0xa8, Ops.XRA_B },
                { 0xa9, Ops.XRA_C },
                { 0xab, Ops.XRA_E },
                { 0xac, Ops.XRA_H },
                { 0xad, Ops.XRA_L },
                { 0xae, Ops.XRA_M },
                { 0xb1, Ops.ORA_C },
                { 0xb2, Ops.ORA_D },
                { 0xb3, Ops.ORA_E },
                { 0xb4, Ops.ORA_H },
                { 0xb5, Ops.ORA_L },
                { 0xb7, Ops.ORA_A },
                { 0xbc, Ops.CMP_H },
                { 0xbd, Ops.CMP_L },
                { 0xbf, Ops.CMP_A },
                { 0x99, Ops.SBB_C },
                { 0x9a, Ops.SBB_D },
                { 0x9b, Ops.SBB_E },
                { 0x9c, Ops.SBB_H },
                { 0x9d, Ops.SBB_L },
                { 0x9e, Ops.SBB_M },
                { 0x9f, Ops.SBB_A },
                { 0xa0, Ops.ANA_B },
                { 0xa7, Ops.ANA_A },
                { 0xaa, Ops.XRA_D },
                { 0xaf, Ops.XRA_A },
                { 0xb0, Ops.ORA_B },
                { 0xb6, Ops.ORA_M },
                { 0xb8, Ops.CMP_B },
                { 0xb9, Ops.CMP_C },
                { 0xba, Ops.CMP_D },
                { 0xbb, Ops.CMP_E },
                { 0xbe, Ops.CMP_M },
                { 0xc0, Ops.RNZ },
                { 0xc1, Ops.POP_BC },
                { 0xc2, Ops.JNZ },
                { 0xc3, Ops.JMP },
                { 0xc4, Ops.CNZ },
                { 0xc5, Ops.PUSH_B },
                { 0xc6, Ops.ADI },
                { 0xc8, Ops.RZ },
                { 0xc9, Ops.RET },
                { 0xd9, Ops.RET },
                { 0xca, Ops.JZ },
                { 0xcb, Ops.JMP },
                { 0xcc, Ops.CZ },
                { 0xcd, Ops.CALL },
                { 0xdc, Ops.CC },
                { 0xdd, Ops.CALL },
                { 0xce, Ops.ACI },
                { 0xed, Ops.CALL },
                { 0xd0, Ops.RNC },
                { 0xd1, Ops.POP_DE },
                { 0xd2, Ops.JNC },
                { 0xd3, Ops.OUT },
                { 0xd4, Ops.CNC },
                { 0xd5, Ops.PUSH_DE },
                { 0xd6, Ops.SUI },
                { 0xd8, Ops.RC },
                { 0xda, Ops.JC },
                { 0xdb, Ops.IN_D8 },
                { 0xe0, Ops.RPO },
                { 0xe1, Ops.POP_HL },
                { 0xe2, Ops.JPO },
                { 0xe3, Ops.XTHL },
                { 0xe4, Ops.CPO },
                { 0xe5, Ops.PUSH_HL },
                { 0xe6, Ops.ANI },
                { 0xe8, Ops.RPE },
                { 0xe9, Ops.PCHL },
                { 0xea, Ops.JPE },
                { 0xeb, Ops.XCHG },
                { 0xec, Ops.CPE },
                { 0xee, Ops.XRI },
                { 0xc7, Ops.RST_0 },
                { 0xcf, Ops.RST_1 },
                { 0xd7, Ops.RST_2 },
                { 0xdf, Ops.RST_3 },
                { 0xe7, Ops.RST_4 },
                { 0xf7, Ops.RST_6 },
                { 0xef, Ops.RST_5 },
                { 0xf0, Ops.RP },
                { 0xf1, Ops.POP_PSW },
                { 0xf2, Ops.JP },
                { 0xf3, Ops.DI },
                { 0xf4, Ops.CP },
                { 0xf5, Ops.PUSH_PSW },
                { 0xf6, Ops.ORI_D },
                { 0xf8, Ops.RM },
                { 0xfa, Ops.JM },
                { 0xfb, Ops.EI },
                { 0xfc, Ops.CM },
                { 0xfe, Ops.CPI },
                { 0xfd, Ops.CALL },
                { 0x0c, Ops.INR_C },
                { 0x16, Ops.MVI_D },
                { 0x17, Ops.RAL },
                { 0x1b, Ops.DCX_D },
                { 0x27, Ops.DAA },
                { 0x2c, Ops.INR_L },
                { 0x2d, Ops.DCR_L },
                { 0x33, Ops.INX_SP },
                { 0x34, Ops.INR_M },
                { 0x3b, Ops.DCX_SP },
                { 0xde, Ops.SBI },
                { 0xf9, Ops.SPHL },
                { 0xff, Ops.RST_7 }
            };
        }

        public Registers Registers { get; }
        public Bus Bus { get; }
        public bool IsHalted { get; internal set; }
        private int interruptEnableDelay;

        public Cpu(Registers registers, Bus bus, ILogger<Cpu> logger)
        {
            Registers = registers;
            Bus = bus;

            _logger = logger;
            _interrupts = new ConcurrentQueue<byte>();
        }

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

        private int ProcessOp(Memory memory, ushort loc)
        {
            var op = memory[loc];
            if (_ops.TryGetValue(op, out var operation))
            {
                return operation(memory, this);
            }
            else
            {
                _logger.LogError($"not implemented: {op:X} \n");
            }

            return 4;
        }
    }
}
