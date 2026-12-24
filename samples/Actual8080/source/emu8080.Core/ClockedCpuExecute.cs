namespace emu8080.Core;

/// <summary>Flat clocked 8080 front-end and execute state (15 state fields).</summary>
public struct ClockedCpuState
{
    public ulong Registers;
    public ushort ProgramCounter;
    public ushort FetchAddress;
    public byte Opcode;
    public byte PendingBusRegister;
    public byte BusWriteData;
    public ushort BusAddress;
    public bool ReadPending;
    public bool OpcodeValid;
    public bool DiscardRead;
    public bool Halted;
    public bool InstructionActive;
    public bool BusRequestValid;
    public bool BusWrite;
    public bool Reserved;
}

/// <summary>Flat scalar NOP/HLT/MOV clocked slice with explicit memory handshaking.</summary>
public static class ClockedCpuExecute
{
    /// <summary>Perform one edge. Register packing is A,B,C,D,E,H,L in descending bytes of Registers.</summary>
    public static void Tick(ref ClockedCpuState state, bool fetch, bool readReady,
        byte readData, bool loadProgramCounter, ushort programCounterInput,
        bool memoryReady, byte memoryReadData)
    {
        ulong oldRegisters = state.Registers;
        ushort oldPc = state.ProgramCounter;
        ushort oldFetchAddress = state.FetchAddress;
        byte oldOpcode = state.Opcode;
        byte oldPendingRegister = state.PendingBusRegister;
        byte oldBusWriteData = state.BusWriteData;
        ushort oldBusAddress = state.BusAddress;
        bool oldReadPending = state.ReadPending;
        bool oldOpcodeValid = state.OpcodeValid;
        bool oldDiscardRead = state.DiscardRead;
        bool oldHalted = state.Halted;
        bool oldInstructionActive = state.InstructionActive;
        bool oldBusRequestValid = state.BusRequestValid;
        bool oldBusWrite = state.BusWrite;

        byte a = (byte)(oldRegisters >> 48);
        byte b = (byte)(oldRegisters >> 40);
        byte c = (byte)(oldRegisters >> 32);
        byte d = (byte)(oldRegisters >> 24);
        byte e = (byte)(oldRegisters >> 16);
        byte h = (byte)(oldRegisters >> 8);
        byte l = (byte)oldRegisters;

        bool redirect = loadProgramCounter & !oldInstructionActive;
        bool complete = oldInstructionActive & oldBusRequestValid & memoryReady;
        bool accept = oldOpcodeValid & !oldInstructionActive & !oldHalted & !redirect;
        bool supported = (oldOpcode == 0x00) | (oldOpcode == 0x76) |
            ((oldOpcode >= 0x40) & (oldOpcode <= 0x7f));
        bool execute = accept & supported;
        byte source = (byte)(oldOpcode & 7);
        byte destination = (byte)((oldOpcode >> 3) & 7);
        bool mov = (oldOpcode >= 0x40) & (oldOpcode <= 0x7f) & (oldOpcode != 0x76);
        bool memoryRead = mov & (source == 6);
        bool memoryWrite = mov & (destination == 6);
        bool startBus = execute & (memoryRead | memoryWrite);
        bool advancePc = execute & (!mov | (!(memoryRead | memoryWrite)));
        if (complete) advancePc = true;

        byte sourceValue = 0;
        if (source == 0) sourceValue = b;
        if (source == 1) sourceValue = c;
        if (source == 2) sourceValue = d;
        if (source == 3) sourceValue = e;
        if (source == 4) sourceValue = h;
        if (source == 5) sourceValue = l;
        if (source == 7) sourceValue = a;
        if (memoryWrite) sourceValue = 0;
        if (memoryWrite)
        {
            if (source == 0) sourceValue = b;
            if (source == 1) sourceValue = c;
            if (source == 2) sourceValue = d;
            if (source == 3) sourceValue = e;
            if (source == 4) sourceValue = h;
            if (source == 5) sourceValue = l;
            if (source == 7) sourceValue = a;
        }

        if (execute & mov & !memoryRead & !memoryWrite)
        {
            if (destination == 0) b = sourceValue;
            if (destination == 1) c = sourceValue;
            if (destination == 2) d = sourceValue;
            if (destination == 3) e = sourceValue;
            if (destination == 4) h = sourceValue;
            if (destination == 5) l = sourceValue;
            if (destination == 7) a = sourceValue;
        }
        if (complete & !oldBusWrite)
        {
            if (oldPendingRegister == 0) b = memoryReadData;
            if (oldPendingRegister == 1) c = memoryReadData;
            if (oldPendingRegister == 2) d = memoryReadData;
            if (oldPendingRegister == 3) e = memoryReadData;
            if (oldPendingRegister == 4) h = memoryReadData;
            if (oldPendingRegister == 5) l = memoryReadData;
            if (oldPendingRegister == 7) a = memoryReadData;
        }

        ulong nextRegisters = ((ulong)a << 48) | ((ulong)b << 40) | ((ulong)c << 32) |
            ((ulong)d << 24) | ((ulong)e << 16) | ((ulong)h << 8) | l;
        ushort nextPc = oldPc;
        if (redirect) nextPc = programCounterInput;
        else if (advancePc) nextPc = unchecked((ushort)(oldPc + 1));
        ushort nextFetchAddress = oldFetchAddress;
        byte nextOpcode = oldOpcode;
        bool nextReadPending = false;
        bool nextOpcodeValid = false;
        bool nextDiscardRead = false;
        bool fetchStart = !redirect & !oldOpcodeValid & !oldReadPending & !oldHalted & !oldInstructionActive & fetch;
        bool readComplete = oldReadPending & readReady;
        bool publishOpcode = readComplete & !oldDiscardRead & !redirect;
        if (fetchStart) nextFetchAddress = oldPc;
        if (publishOpcode) nextOpcode = readData;
        if (fetchStart) nextReadPending = true;
        if (oldReadPending & !readComplete) nextReadPending = true;
        if (publishOpcode) nextOpcodeValid = true;
        if (oldOpcodeValid & !execute) nextOpcodeValid = true;
        if (oldReadPending & !readComplete & (redirect | oldDiscardRead)) nextDiscardRead = true;
        bool nextHalted = oldHalted;
        if (execute & (oldOpcode == 0x76)) nextHalted = true;
        bool nextInstructionActive = oldInstructionActive;
        bool nextBusRequestValid = oldBusRequestValid;
        if (startBus)
        {
            nextInstructionActive = true;
            nextBusRequestValid = true;
        }
        if (complete)
        {
            nextInstructionActive = false;
            nextBusRequestValid = false;
        }
        byte nextPendingRegister = oldPendingRegister;
        if (startBus & memoryRead) nextPendingRegister = destination;
        byte nextWriteData = oldBusWriteData;
        if (startBus & memoryWrite) nextWriteData = sourceValue;
        ushort nextBusAddress = oldBusAddress;
        if (startBus) nextBusAddress = (ushort)((h << 8) | l);
        bool nextBusWrite = oldBusWrite;
        if (startBus) nextBusWrite = memoryWrite;

        state.Registers = nextRegisters;
        state.ProgramCounter = nextPc;
        state.FetchAddress = nextFetchAddress;
        state.Opcode = nextOpcode;
        state.PendingBusRegister = nextPendingRegister;
        state.BusWriteData = nextWriteData;
        state.BusAddress = nextBusAddress;
        state.ReadPending = nextReadPending;
        state.OpcodeValid = nextOpcodeValid;
        state.DiscardRead = nextDiscardRead;
        state.Halted = nextHalted;
        state.InstructionActive = nextInstructionActive;
        state.BusRequestValid = nextBusRequestValid;
        state.BusWrite = nextBusWrite;
        state.Reserved = false;
    }
}
