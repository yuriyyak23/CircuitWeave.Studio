namespace emu8080.Core;

/// <summary>Flat clocked 8080 front-end and execute state (15 state fields).</summary>
public struct ClockedCpuState
{
    public ulong Registers;
    public ushort ProgramCounter;
    public ushort StackPointer;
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
}

/// <summary>Flat scalar NOP/HLT/MOV and register ALU clocked slice with memory handshaking.</summary>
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

        byte a = (byte)(oldRegisters >> 56);
        byte b = (byte)(oldRegisters >> 48);
        byte c = (byte)(oldRegisters >> 40);
        byte d = (byte)(oldRegisters >> 32);
        byte e = (byte)(oldRegisters >> 24);
        byte h = (byte)(oldRegisters >> 16);
        byte l = (byte)(oldRegisters >> 8);
        byte flags = (byte)oldRegisters;

        bool redirect = loadProgramCounter & !oldInstructionActive;
        bool complete = oldInstructionActive & oldBusRequestValid & memoryReady;
        bool accept = oldOpcodeValid & !oldInstructionActive & !oldHalted & !redirect;
        bool movOpcode = (oldOpcode >= 0x40) & (oldOpcode <= 0x7f);
        bool aluOpcode = (oldOpcode >= 0x80) & (oldOpcode <= 0xbf);
        bool immediateAlu = (oldOpcode == 0xc6) | (oldOpcode == 0xce) | (oldOpcode == 0xd6) |
            (oldOpcode == 0xde) | (oldOpcode == 0xe6) | (oldOpcode == 0xee) |
            (oldOpcode == 0xf6) | (oldOpcode == 0xfe);
        bool mvi = (oldOpcode == 0x06) | (oldOpcode == 0x0e) | (oldOpcode == 0x16) |
            (oldOpcode == 0x1e) | (oldOpcode == 0x26) | (oldOpcode == 0x2e) |
            (oldOpcode == 0x36) | (oldOpcode == 0x3e);
        bool jump = (oldOpcode == 0xC3) | ((oldOpcode & 0xC7) == 0xC2);
        int pairOpcode = oldOpcode & 0xCF;
        bool loadPair = pairOpcode == 1;
        bool incPair = pairOpcode == 3;
        bool decPair = pairOpcode == 0x0B;
        bool addPair = pairOpcode == 9;
        bool immediate = immediateAlu | mvi | jump | loadPair;
        bool incDec = ((oldOpcode & 0xC6) == 0x04);
        bool decrement = (oldOpcode & 1) != 0;
        bool push = (oldOpcode & 0xCF) == 0xC5;
        bool pop = (oldOpcode & 0xCF) == 0xC1;
        bool stack = push | pop;
        bool supported = (oldOpcode == 0x00) | (oldOpcode == 0x76) | movOpcode | aluOpcode | immediate | incDec | incPair | decPair | addPair | stack;
        bool execute = accept & supported;
        byte source = (byte)(oldOpcode & 7);
        byte destination = (byte)((oldOpcode >> 3) & 7);
        bool mov = movOpcode & (oldOpcode != 0x76);
        bool memoryRead = mov & (source == 6);
        bool memoryWrite = mov & (destination == 6);
        bool aluMemory = aluOpcode & ((oldOpcode & 7) == 6);
        byte immediateTarget = (byte)((oldOpcode >> 3) & 7);
        bool incDecMemory = incDec & (destination == 6);
        bool startImmediate = execute & immediate;
        bool startBus = execute & (memoryRead | memoryWrite | aluMemory | startImmediate | incDecMemory | stack);
        bool advancePc = execute & (!mov | (!(memoryRead | memoryWrite))) & !aluMemory & !immediate & !incDecMemory & !stack;


        if (incDec) source = destination;
        int sourceShift = 48 - source * 8;
        if (source == 7) sourceShift = 56;
        byte sourceValue = unchecked((byte)(oldRegisters >> sourceShift));
        bool immediateComplete = complete & !oldBusWrite & (oldPendingRegister == 9);
        bool jumpLow = immediateComplete & (jump | loadPair);
        bool stackFirst = complete & (oldPendingRegister == 14);
        bool stackLast = complete & (oldPendingRegister == 15);
        bool jumpHigh = complete & !oldBusWrite & (oldPendingRegister == 13);
        bool mviMemoryImmediateComplete = immediateComplete & (oldOpcode == 0x36);
        bool mviMemoryWriteComplete = complete & oldBusWrite & (oldPendingRegister == 10);
        bool incDecRead = complete & !oldBusWrite & (oldPendingRegister == 11);
        bool incDecWrite = complete & oldBusWrite & (oldPendingRegister == 12);
        bool registerIncDec = execute & incDec & !incDecMemory;
        bool aluComplete = (complete & !oldBusWrite & (oldPendingRegister == 8)) |
            (immediateComplete & immediateAlu);
        byte aluValue = memoryReadData;
        if (!aluMemory & !immediateAlu) aluValue = sourceValue;
        byte aluClass = (byte)((oldOpcode >> 3) & 7);
        int carryIn = flags & 1;
        int extra = 0;
        if ((aluClass == 1) | (aluClass == 3)) extra = carryIn;
        bool subtract = (aluClass == 2) | (aluClass == 3) | (aluClass == 7);
        bool arithmetic = (aluClass < 4) | (aluClass == 7);
        int result = a + aluValue + extra;
        if (subtract) result = a - aluValue - extra;
        if (aluClass == 4) result = a & aluValue;
        if (aluClass == 5) result = a ^ aluValue;
        if (aluClass == 6) result = a | aluValue;

        bool auxCarry = ((a & 15) + (aluValue & 15) + extra) > 15;
        if (subtract) auxCarry = (a & 15) >= (aluValue & 15) + extra;
        if (aluClass == 4) auxCarry = ((a | aluValue) & 8) != 0;
        if ((aluClass == 5) | (aluClass == 6)) auxCarry = false;
        bool resultCarry = arithmetic & ((result > 255) | (result < 0));
        byte incDecOperand = sourceValue;
        if (incDecRead) incDecOperand = memoryReadData;
        int adjusted = incDecOperand + 1;
        if (decrement) adjusted = incDecOperand - 1;
        byte adjustedByte = unchecked((byte)adjusted);
        byte resultByte = unchecked((byte)result);
        if (registerIncDec) resultByte = adjustedByte;
        if (incDecWrite) resultByte = oldBusWriteData;
        if (registerIncDec | incDecWrite)
        {
            resultCarry = carryIn != 0;
            auxCarry = ((resultByte & 15) == 0) & !decrement |
                ((resultByte & 15) != 15) & decrement;
        }
        int parity = resultByte ^ (resultByte >> 4);
        parity = parity ^ (parity >> 2);
        parity = parity ^ (parity >> 1);
        int nextFlags = (resultByte & 0x80) | 2;
        if (resultByte == 0) nextFlags = nextFlags | 0x40;
        if ((parity & 1) == 0) nextFlags = nextFlags | 4;
        if (resultCarry) nextFlags = nextFlags | 1;
        if (auxCarry) nextFlags = nextFlags | 8;
        bool applyAlu = (execute & aluOpcode & !aluMemory) | aluComplete;
        if (applyAlu | registerIncDec | incDecWrite) flags = (byte)nextFlags;
        if (applyAlu & (aluClass != 7)) a = resultByte;
        bool registerMove = execute & mov & !memoryRead & !memoryWrite;
        bool immediateMove = immediateComplete & mvi & (oldOpcode != 0x36);
        bool memoryMove = complete & !oldBusWrite & (oldPendingRegister < 8);
        byte writeRegister = oldPendingRegister;
        if (immediateMove) writeRegister = immediateTarget;
        if (registerMove | registerIncDec) writeRegister = destination;
        byte writeValue = memoryReadData;
        if (registerMove) writeValue = sourceValue;
        if (registerIncDec) writeValue = adjustedByte;
        bool writeRegisterValid = registerMove | immediateMove | memoryMove | registerIncDec;

        int pairIndex = (oldOpcode >> 4) & 3;
        ushort oldHl = (ushort)((h << 8) | l);
        ushort sp = state.StackPointer;
        int pairShift = 40 - pairIndex * 16;
        ushort pair = unchecked((ushort)(oldRegisters >> pairShift));
        if (pairIndex == 3) pair = sp;
        ushort addressWord = (ushort)((memoryReadData << 8) | oldBusWriteData);
        ushort pairResult = addressWord;
        if (incPair) pairResult = unchecked((ushort)(pair + 1));
        if (decPair) pairResult = unchecked((ushort)(pair - 1));
        bool writePair = (jumpHigh & loadPair) | (execute & (incPair | decPair)) | (stackLast & pop);
        if (writePair & (pairIndex == 3) & !pop) sp = pairResult;
        if (stackLast & pop & (pairIndex == 3))
        {
            a = (byte)(addressWord >> 8);
            flags = (byte)((addressWord & 0xD5) | 2);
        }
        if (stackLast & push) sp = unchecked((ushort)(sp - 2));
        if (stackLast & pop) sp = unchecked((ushort)(sp + 2));
        ushort stackWord = pair;
        if (pairIndex == 3) stackWord = (ushort)((a << 8) | ((flags & 0xD5) | 2));
        if (execute & addPair)
        {
            int sum = oldHl + pair;
            h = unchecked((byte)(sum >> 8));
            l = unchecked((byte)sum);
            flags = (byte)((flags & 0xFE) | (sum >> 16));
        }

        ulong nextRegisters = ((ulong)a << 56) | ((ulong)b << 48) | ((ulong)c << 40) |
            ((ulong)d << 32) | ((ulong)e << 24) | ((ulong)h << 16) | ((ulong)l << 8) | flags;
        if (writePair & (pairIndex < 3))
            nextRegisters = (nextRegisters & ~(0xFFFFUL << pairShift)) | ((ulong)pairResult << pairShift);
        int writeShift = 48 - writeRegister * 8;
        if (writeRegister == 7) writeShift = 56;
        if (writeRegisterValid & (writeRegister < 8) & (writeRegister != 6))
            nextRegisters = (nextRegisters & ~(0xFFUL << writeShift)) | ((ulong)writeValue << writeShift);
        ushort nextPc = oldPc;
        if (redirect) nextPc = programCounterInput;
        else if (advancePc | (complete & !mviMemoryImmediateComplete & !incDecRead & !jumpLow & !stackFirst)) nextPc = unchecked((ushort)(oldPc + 1));
        if ((immediateComplete & !mviMemoryImmediateComplete & !jumpLow) | mviMemoryWriteComplete) nextPc = unchecked((ushort)(oldPc + 2));
        int condition = (oldOpcode >> 3) & 7;
        bool conditionSet = ((condition < 2) & ((flags & 0x40) != 0)) |
            (((condition & 6) == 2) & ((flags & 1) != 0)) |
            (((condition & 6) == 4) & ((flags & 4) != 0)) |
            (((condition & 6) == 6) & ((flags & 0x80) != 0));
        bool branchTaken = (oldOpcode == 0xC3) | (conditionSet == ((condition & 1) != 0));
        if (jumpHigh) nextPc = unchecked((ushort)(oldPc + 3));
        if (jumpHigh & jump & branchTaken) nextPc = addressWord;
        ushort nextFetchAddress = oldFetchAddress;
        byte nextOpcode = oldOpcode;
        bool fetchStart = !redirect & !oldOpcodeValid & !oldReadPending & !oldHalted & !oldInstructionActive & fetch;
        bool readComplete = oldReadPending & readReady;
        bool publishOpcode = readComplete & !oldDiscardRead & !redirect;
        if (fetchStart) nextFetchAddress = oldPc;
        if (publishOpcode) nextOpcode = readData;
        bool nextReadPending = fetchStart | (oldReadPending & !readComplete);
        bool nextOpcodeValid = publishOpcode | (oldOpcodeValid & !execute & !redirect);
        bool nextDiscardRead = oldReadPending & !readComplete & (redirect | oldDiscardRead);
        bool nextHalted = oldHalted | (execute & (oldOpcode == 0x76));
        bool continueBus = startBus | mviMemoryImmediateComplete | incDecRead | jumpLow | stackFirst;
        bool nextInstructionActive = continueBus | (oldInstructionActive & !complete);
        bool nextBusRequestValid = continueBus | (oldBusRequestValid & !complete);
        byte nextPendingRegister = oldPendingRegister;
        if (startBus & memoryRead) nextPendingRegister = destination;
        if (startBus & aluMemory) nextPendingRegister = 8;
        if (startImmediate) nextPendingRegister = 9;
        if (mviMemoryImmediateComplete) nextPendingRegister = 10;
        if (startBus & incDecMemory) nextPendingRegister = 11;
        if (incDecRead) nextPendingRegister = 12;
        if (jumpLow) nextPendingRegister = 13;
        if (startBus & stack) nextPendingRegister = 14;
        if (stackFirst) nextPendingRegister = 15;
        ushort nextBusAddress = oldBusAddress;
        if (startImmediate) nextBusAddress = unchecked((ushort)(oldPc + 1));
        else if (startBus) nextBusAddress = (ushort)((h << 8) | l);
        if (mviMemoryImmediateComplete) nextBusAddress = (ushort)((h << 8) | l);
        if (jumpLow) nextBusAddress = unchecked((ushort)(oldPc + 2));
        ushort stackAddress = sp;
        if (push) stackAddress = unchecked((ushort)(sp - 1));
        if (stackFirst & push) stackAddress = unchecked((ushort)(sp - 2));
        if (stackFirst & pop) stackAddress = unchecked((ushort)(sp + 1));
        if ((startBus & stack) | stackFirst) nextBusAddress = stackAddress;
        bool nextBusWrite = oldBusWrite;
        if (startBus) nextBusWrite = memoryWrite | push;
        if (mviMemoryImmediateComplete | incDecRead) nextBusWrite = true;
        byte nextWriteData = oldBusWriteData;
        if (startBus & memoryWrite) nextWriteData = sourceValue;
        if (mviMemoryImmediateComplete | jumpLow | (stackFirst & pop)) nextWriteData = memoryReadData;
        if (startBus & push) nextWriteData = (byte)(stackWord >> 8);
        if (stackFirst & push) nextWriteData = unchecked((byte)stackWord);
        if (incDecRead) nextWriteData = adjustedByte;

        state.Registers = nextRegisters;
        state.ProgramCounter = nextPc;
        state.StackPointer = sp;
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
    }
}
