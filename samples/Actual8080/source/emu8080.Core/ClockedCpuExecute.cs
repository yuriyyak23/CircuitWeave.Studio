namespace emu8080.Core;

/// <summary>Flat clocked 8080 front-end, execute, and interrupt state (16 state fields).</summary>
public struct ClockedCpuState
{
    public ushort InstructionScratch;
    public ulong Registers;
    public ushort ProgramCounter;
    public ushort StackPointer;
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
    // bit 0 enable; bits 1..2 EI delay; bit 3 latched request; bits 4..11 RST opcode;
    // bit 12 one-edge acknowledge; bit 13 interrupt entry in progress; bit 14 one-edge rejection;
    // bit 15 identifies an I/O bus request, with the port zero-extended in BusAddress.
    public ushort InterruptState;
}

/// <summary>Flat scalar NOP/HLT/MOV and register ALU clocked slice with memory handshaking.</summary>
public static class ClockedCpuExecute
{
    /// <summary>
    /// Apply one abstract state-transition edge. The caller supplies one input sample per invocation;
    /// calling Tick advances exactly one cycle, while not calling it holds state. Reset is performed
    /// by initializing/replacing the state outside this method; this slice has no reset or enable pin.
    /// Unsupported accepted opcodes are consumed in one edge and reported by PendingBusRegister=0xff
    /// while Opcode retains the rejected byte. Refusal remains latched until the caller resets or
    /// replaces the state; fetch and execute are blocked while the marker is present.
    /// Register packing is A,B,C,D,E,H,L in descending bytes of Registers.
    /// On retirement PendingBusRegister has bit 6 set and its low five bits hold the managed
    /// Step T-state count. The marker lasts one edge. Halted idle reports four T-states in the
    /// same way. These are instruction durations, excluding bus wait time, and do not model
    /// physical T-state waveforms. InstructionScratch remains available to multibyte operations.
    /// </summary>
    public static void Tick(ref ClockedCpuState state, bool fetch, bool interruptRequestValid,
        byte interruptRequestOpcode, bool readReady,
        byte readData, bool loadProgramCounter, ushort programCounterInput,
        bool memoryReady, byte memoryReadData, bool ioReady, byte ioReadData)
    {
        ulong oldRegisters = state.Registers;
        ushort oldPc = state.ProgramCounter;
        ushort oldScratch = state.InstructionScratch;
        ushort nextInterruptState = 0;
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
        ushort oldInterruptState = state.InterruptState;
        bool oldInterruptEnabled = (oldInterruptState & 1) != 0;
        byte oldInterruptEnableDelay = (byte)((oldInterruptState >> 1) & 3);
        bool oldInterruptLatched = (oldInterruptState & 8) != 0;
        byte oldInterruptOpcode = (byte)(oldInterruptState >> 4);
        bool oldInterruptEntry = (oldInterruptState & 0x2000) != 0;

        byte a = (byte)(oldRegisters >> 56);
        byte b = (byte)(oldRegisters >> 48);
        byte c = (byte)(oldRegisters >> 40);
        byte d = (byte)(oldRegisters >> 32);
        byte e = (byte)(oldRegisters >> 24);
        byte h = (byte)(oldRegisters >> 16);
        byte l = (byte)(oldRegisters >> 8);
        byte flags = (byte)oldRegisters;

        bool redirect = loadProgramCounter & !oldInstructionActive & !oldInterruptEntry;
        bool oldIoRequest = (oldInterruptState & 0x8000) != 0;
        bool complete = oldInstructionActive & oldBusRequestValid & ((oldIoRequest & ioReady) | (!oldIoRequest & memoryReady));
        bool refusalLatched = oldPendingRegister == 0xff;
        bool irqOffer = interruptRequestValid & !oldInterruptLatched & !oldInstructionActive & !oldReadPending & !redirect & !refusalLatched;
        bool irqValid = (interruptRequestOpcode & 0xc7) == 0xc7;
        bool irqCapture = irqOffer & irqValid;
        bool accept = oldOpcodeValid & !oldInstructionActive & !oldHalted & !redirect & !refusalLatched & !(irqCapture & oldInterruptEnabled);
        bool movOpcode = (oldOpcode >= 0x40) & (oldOpcode <= 0x7f);
        bool aluOpcode = (oldOpcode >= 0x80) & (oldOpcode <= 0xbf);
        bool immediateAlu = (oldOpcode == 0xc6) | (oldOpcode == 0xce) | (oldOpcode == 0xd6) |
            (oldOpcode == 0xde) | (oldOpcode == 0xe6) | (oldOpcode == 0xee) |
            (oldOpcode == 0xf6) | (oldOpcode == 0xfe);
        bool mvi = (oldOpcode == 0x06) | (oldOpcode == 0x0e) | (oldOpcode == 0x16) |
            (oldOpcode == 0x1e) | (oldOpcode == 0x26) | (oldOpcode == 0x2e) |
            (oldOpcode == 0x36) | (oldOpcode == 0x3e);
        bool jump = (oldOpcode == 0xC3) | (oldOpcode == 0xCB) | ((oldOpcode & 0xC7) == 0xC2);
        int pairOpcode = oldOpcode & 0xCF;
        bool loadPair = pairOpcode == 1;
        bool incPair = pairOpcode == 3;
        bool decPair = pairOpcode == 0x0B;
        bool addPair = pairOpcode == 9;
        bool incDec = ((oldOpcode & 0xC6) == 0x04);
        bool decrement = (oldOpcode & 1) != 0;
        bool push = (oldOpcode & 0xCF) == 0xC5;
        bool pop = (oldOpcode & 0xCF) == 0xC1;
        bool stack = push | pop;
        bool rotate = (oldOpcode == 0x07) | (oldOpcode == 0x0f) | (oldOpcode == 0x17) | (oldOpcode == 0x1f);
        bool registerFlags = (oldOpcode == 0x2f) | (oldOpcode == 0x37) | (oldOpcode == 0x3f);
        bool daa = oldOpcode == 0x27;
        bool xchg = oldOpcode == 0xeb;
        bool sphl = oldOpcode == 0xf9;
        bool pchl = oldOpcode == 0xe9;
        bool portIn = oldOpcode == 0xdb;
        bool portOut = oldOpcode == 0xd3;
        bool portIo = portIn | portOut;
        bool xthl = oldOpcode == 0xe3;
        bool call = (oldOpcode == 0xcd) | ((oldOpcode & 0xc7) == 0xc4) | (oldOpcode == 0xdd) | (oldOpcode == 0xed) | (oldOpcode == 0xfd);
        bool ret = (oldOpcode == 0xc9) | ((oldOpcode & 0xc7) == 0xc0) | (oldOpcode == 0xd9);
        bool rst = (oldOpcode & 0xc7) == 0xc7;
        int branchCondition = (oldOpcode >> 3) & 7;
        bool branchConditionSet = ((branchCondition < 2) & ((flags & 0x40) != 0)) | (((branchCondition & 6) == 2) & ((flags & 1) != 0)) | (((branchCondition & 6) == 4) & ((flags & 4) != 0)) | (((branchCondition & 6) == 6) & ((flags & 0x80) != 0));
        bool callTaken = (oldOpcode == 0xcd) | (oldOpcode == 0xdd) | (oldOpcode == 0xed) | (oldOpcode == 0xfd) | (branchConditionSet == ((branchCondition & 1) != 0));
        bool retTaken = (oldOpcode == 0xc9) | (oldOpcode == 0xd9) | (branchConditionSet == ((branchCondition & 1) != 0));
        bool stax = (oldOpcode == 0x02) | (oldOpcode == 0x12);
        bool ldax = (oldOpcode == 0x0a) | (oldOpcode == 0x1a);
        bool directStore = oldOpcode == 0x32;
        bool directLoad = oldOpcode == 0x3a;
        bool directStorePair = oldOpcode == 0x22;
        bool directLoadPair = oldOpcode == 0x2a;
        bool directMemory = directStore | directLoad | directStorePair | directLoadPair;
        bool immediate = immediateAlu | mvi | jump | loadPair | call | portIo | directMemory;
        bool enableInterrupts = oldOpcode == 0xfb;
        bool disableInterrupts = oldOpcode == 0xf3;
        bool nop = (oldOpcode == 0x00) | (oldOpcode == 0x08) | (oldOpcode == 0x10) |
            (oldOpcode == 0x18) | (oldOpcode == 0x20) | (oldOpcode == 0x28) |
            (oldOpcode == 0x30) | (oldOpcode == 0x38);
        bool supported = nop | (oldOpcode == 0x76) | movOpcode | aluOpcode | immediate | incDec | incPair | decPair | addPair | stack | rotate | registerFlags | daa | xchg | sphl | pchl | xthl | stax | ldax | directMemory | call | ret | rst | enableInterrupts | disableInterrupts;
        bool execute = accept & supported;
        bool refuse = accept & !supported;
        byte source = (byte)(oldOpcode & 7);
        byte destination = (byte)((oldOpcode >> 3) & 7);
        bool mov = movOpcode & (oldOpcode != 0x76);
        bool memoryRead = mov & (source == 6);
        bool memoryWrite = mov & (destination == 6);
        bool aluMemory = aluOpcode & ((oldOpcode & 7) == 6);
        byte immediateTarget = (byte)((oldOpcode >> 3) & 7);
        bool incDecMemory = incDec & (destination == 6);
        bool startImmediate = execute & immediate;
        bool startBus = execute & (memoryRead | memoryWrite | aluMemory | startImmediate | incDecMemory | stack | stax | ldax | directMemory | xthl | rst | (ret & retTaken));
        bool advancePc = execute & (!mov | (!(memoryRead | memoryWrite))) & !aluMemory & !immediate & !directMemory & !incDecMemory & !stack & !(stax | ldax) & !xthl & !call & !rst & !(ret & retTaken);


        if (incDec) source = destination;
        int sourceShift = 48 - source * 8;
        if (source == 7) sourceShift = 56;
        byte sourceValue = unchecked((byte)(oldRegisters >> sourceShift));
        bool immediateComplete = complete & !oldBusWrite & (oldPendingRegister == 9);
        bool portAddressComplete = immediateComplete & portIo;
        bool portComplete = complete & oldIoRequest & (oldPendingRegister == 32);
        bool addressLowComplete = immediateComplete & (jump | loadPair | directMemory | call);
        bool jumpLow = addressLowComplete & !directMemory & !call;
        bool directLowComplete = addressLowComplete & directMemory;
        bool callLow = immediateComplete & call;
        bool callHigh = complete & !oldBusWrite & (oldPendingRegister == 25);
        bool callWriteHigh = complete & oldBusWrite & (oldPendingRegister == 26);
        bool callWriteLow = complete & oldBusWrite & (oldPendingRegister == 27);
        bool retReadLow = complete & !oldBusWrite & (oldPendingRegister == 28);
        bool retReadHigh = complete & !oldBusWrite & (oldPendingRegister == 29);
        bool rstWriteHigh = complete & oldBusWrite & (oldPendingRegister == 30);
        bool rstWriteLow = complete & oldBusWrite & (oldPendingRegister == 31);
        bool directHighComplete = complete & !oldBusWrite & (oldPendingRegister == 18);
        bool directDataComplete = complete & (oldPendingRegister == 19);
        bool directSecondComplete = complete & (oldPendingRegister == 20);
        bool xthlReadLow = complete & (oldPendingRegister == 21);
        bool xthlWriteLow = complete & oldBusWrite & (oldPendingRegister == 22);
        bool xthlReadHigh = complete & (oldPendingRegister == 23);
        bool xthlWriteHigh = complete & oldBusWrite & (oldPendingRegister == 24);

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
        // Managed ADI updates SZPC and leaves the auxiliary carry unchanged.
        if (oldOpcode == 0xc6) auxCarry = (flags & 0x10) != 0;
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
        int daaValue = a;
        bool daaCarry = (flags & 1) != 0 | (a > 0x99);
        int daaLowAdjust = 0;
        if (((a & 0x0f) > 9) | ((flags & 0x10) != 0)) daaLowAdjust = 6;
        bool daaAuxCarry = ((a & 0x0f) + daaLowAdjust) > 0x0f;
        daaValue = a + daaLowAdjust;
        if (daaCarry) daaValue = daaValue + 0x60;
        byte daaResult = unchecked((byte)daaValue);
        bool daaExecute = execute & daa;
        byte flagValue = resultByte;
        if (daaExecute) flagValue = daaResult;
        bool flagCarry = resultCarry;
        bool flagAuxCarry = auxCarry;
        if (daaExecute) flagCarry = daaCarry;
        if (daaExecute) flagAuxCarry = daaAuxCarry;
        int parity = flagValue ^ (flagValue >> 4);
        parity = parity ^ (parity >> 2);
        parity = parity ^ (parity >> 1);
        int nextFlags = (flagValue & 0x80) | 2;
        if (flagValue == 0) nextFlags = nextFlags | 0x40;
        if ((parity & 1) == 0) nextFlags = nextFlags | 4;
        if (flagCarry) nextFlags = nextFlags | 1;
        if (flagAuxCarry) nextFlags = nextFlags | 0x10;
        bool applyAlu = (execute & aluOpcode & !aluMemory) | aluComplete;
        if (execute & rotate)
        {
            bool rotateCarry = (flags & 1) != 0;
            if (oldOpcode == 0x07) { rotateCarry = (a & 0x80) != 0; a = unchecked((byte)((a << 1) | (a >> 7))); }
            if (oldOpcode == 0x0f) { rotateCarry = (a & 1) != 0; a = unchecked((byte)((a >> 1) | (a << 7))); }
            if (oldOpcode == 0x17) { bool carry = rotateCarry; rotateCarry = (a & 0x80) != 0; int rotated = a << 1; if (carry) rotated = rotated | 1; a = unchecked((byte)rotated); }
            if (oldOpcode == 0x1f) { bool carry = rotateCarry; rotateCarry = (a & 1) != 0; int rotated = a >> 1; if (carry) rotated = rotated | 0x80; a = unchecked((byte)rotated); }
            int rotateFlags = flags & 0xfe;
            if (rotateCarry) rotateFlags = rotateFlags | 1;
            flags = (byte)rotateFlags;
        }
        if (execute & registerFlags)
        {
            if (oldOpcode == 0x2f) a = unchecked((byte)~a);
            if (oldOpcode == 0x37) flags = (byte)(flags | 1);
            if (oldOpcode == 0x3f) flags = (byte)(flags ^ 1);
        }
        if (applyAlu | registerIncDec | incDecWrite) flags = (byte)nextFlags;
        if (execute & daa)
        {
            a = daaResult;
            flags = (byte)nextFlags;
        }
        if (applyAlu & (aluClass != 7)) a = resultByte;
        bool registerMove = execute & mov & !memoryRead & !memoryWrite;
        bool immediateMove = immediateComplete & mvi & (oldOpcode != 0x36);
        bool memoryMove = complete & !oldBusWrite & (oldPendingRegister < 8);
        bool ldaxComplete = complete & !oldBusWrite & (oldPendingRegister == 16);
        byte writeRegister = oldPendingRegister;
        if (immediateMove) writeRegister = immediateTarget;
        if (registerMove | registerIncDec) writeRegister = destination;
        byte writeValue = memoryReadData;
        if (registerMove) writeValue = sourceValue;
        if (registerIncDec) writeValue = adjustedByte;
        bool writeRegisterValid = registerMove | immediateMove | memoryMove | registerIncDec;
        if (ldaxComplete) a = memoryReadData;
        if (portComplete & portIn) a = ioReadData;
        if (directDataComplete & directLoad) a = memoryReadData;
        if (directDataComplete & directLoadPair) l = memoryReadData;
        if (directSecondComplete & directLoadPair) h = memoryReadData;
        if (xthlReadLow) l = memoryReadData;
        if (xthlReadHigh) h = memoryReadData;

        int pairIndex = (oldOpcode >> 4) & 3;
        ushort oldHl = (ushort)((h << 8) | l);
        ushort sp = state.StackPointer;
        if (execute & xchg)
        {
            byte exchange = d;
            d = h;
            h = exchange;
            exchange = e;
            e = l;
            l = exchange;
        }
        if (execute & sphl) sp = oldHl;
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
        if (retReadHigh) sp = unchecked((ushort)(sp + 2));
        if (callWriteLow) sp = unchecked((ushort)(sp - 2));
        if (rstWriteLow) sp = unchecked((ushort)(sp - 2));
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
        else if (advancePc | (complete & !mviMemoryImmediateComplete & !incDecRead & !addressLowComplete & !portAddressComplete & !stackFirst & !directHighComplete & !directDataComplete & !xthlReadLow & !xthlWriteLow & !xthlReadHigh & !callHigh & !callWriteHigh & !callWriteLow & !retReadLow & !retReadHigh & !rstWriteHigh)) nextPc = unchecked((ushort)(oldPc + 1));
        if ((immediateComplete & !mviMemoryImmediateComplete & !jumpLow & !directLowComplete & !portAddressComplete & !call) | mviMemoryWriteComplete) nextPc = unchecked((ushort)(oldPc + 2));
        if ((directDataComplete & !(directStorePair | directLoadPair)) | directSecondComplete) nextPc = unchecked((ushort)(oldPc + 3));
        if (xthlWriteHigh) nextPc = unchecked((ushort)(oldPc + 1));
        if (portComplete) nextPc = unchecked((ushort)(oldPc + 2));
        if (execute & pchl) nextPc = oldHl;
        if (callHigh & !callTaken) nextPc = unchecked((ushort)(oldPc + 3));
        if (callWriteLow) nextPc = oldScratch;
        if (rstWriteLow) nextPc = (ushort)(oldOpcode & 0x38);
        if (retReadHigh) nextPc = (ushort)((memoryReadData << 8) | oldScratch);
        int condition = (oldOpcode >> 3) & 7;
        bool conditionSet = ((condition < 2) & ((flags & 0x40) != 0)) |
            (((condition & 6) == 2) & ((flags & 1) != 0)) |
            (((condition & 6) == 4) & ((flags & 4) != 0)) |
            (((condition & 6) == 6) & ((flags & 0x80) != 0));
        bool branchTaken = (oldOpcode == 0xC3) | (oldOpcode == 0xCB) | (conditionSet == ((condition & 1) != 0));
        if (jumpHigh) nextPc = unchecked((ushort)(oldPc + 3));
        if (jumpHigh & jump & branchTaken) nextPc = addressWord;
        byte nextOpcode = oldOpcode;
        bool fetchStart = !refusalLatched & !redirect & !oldOpcodeValid & !oldReadPending & !oldHalted & !oldInstructionActive & fetch & !irqCapture & !(oldInterruptLatched & oldInterruptEnabled);
        bool readComplete = oldReadPending & readReady;
        bool publishOpcode = readComplete & !oldDiscardRead & !redirect & !refusalLatched;
        if (publishOpcode) nextOpcode = readData;
        bool nextReadPending = fetchStart | (oldReadPending & !readComplete);
        bool nextOpcodeValid = publishOpcode | (oldOpcodeValid & !execute & !refuse & !redirect);
        if (irqCapture & oldInterruptEnabled) nextOpcodeValid = false;
        bool nextDiscardRead = oldReadPending & !readComplete & (redirect | oldDiscardRead);
        bool nextHalted = oldHalted | (execute & (oldOpcode == 0x76));
        bool continueBus = startBus | mviMemoryImmediateComplete | incDecRead | jumpLow | stackFirst | directLowComplete | directHighComplete | (directDataComplete & (directStorePair | directLoadPair)) | xthlReadLow | xthlWriteLow | xthlReadHigh | callLow | (callHigh & callTaken) | callWriteHigh | retReadLow | rstWriteHigh | portAddressComplete;
        bool nextInstructionActive = continueBus | (oldInstructionActive & !complete);
        bool nextBusRequestValid = continueBus | (oldBusRequestValid & !complete);
        bool instructionDone = (execute & !startBus) | (complete & !continueBus);
        bool nextInterruptEnabled = oldInterruptEnabled;
        byte nextInterruptEnableDelay = oldInterruptEnableDelay;
        if (execute & disableInterrupts) { nextInterruptEnabled = false; nextInterruptEnableDelay = 0; }
        else if (execute & enableInterrupts & !oldInterruptEnabled & (oldInterruptEnableDelay == 0))
        {
            nextInterruptEnableDelay = 1;
        }
        else if (instructionDone & (oldInterruptEnableDelay != 0))
        {
            nextInterruptEnableDelay = (byte)(oldInterruptEnableDelay - 1);
            if (oldInterruptEnableDelay == 1) nextInterruptEnabled = true;
        }
        bool irqBoundary = !oldInstructionActive & !oldOpcodeValid & !oldReadPending & !redirect & !refusalLatched;
        bool acceptInterrupt = oldInterruptLatched & oldInterruptEnabled & irqBoundary;
        bool nextInterruptLatched = (oldInterruptLatched & !acceptInterrupt) | irqCapture;
        byte nextInterruptVector = oldInterruptOpcode;
        if (irqCapture) nextInterruptVector = interruptRequestOpcode;
        bool nextInterruptAcknowledge = irqOffer;
        bool nextInterruptRejected = irqOffer & !irqValid;
        bool nextInterruptEntry = oldInterruptEntry;
        if (acceptInterrupt)
        {
            nextInterruptEnabled = false;
            nextInterruptEnableDelay = 0;
            nextHalted = false;
            nextPc = oldPc;
            nextInterruptLatched = false;
            if ((oldInterruptOpcode & 0xc7) == 0xc7)
            {
                nextOpcode = oldInterruptOpcode;
                nextOpcodeValid = true;
                nextInterruptEntry = true;
            }
        }
        byte nextPendingRegister = oldPendingRegister;
        if ((oldPendingRegister & 0x40) != 0 && !oldInstructionActive && !refusalLatched)
            nextPendingRegister = 0;
        if (execute) nextPendingRegister = 0;
        if (refuse) nextPendingRegister = 0xff;
        if (startBus & memoryRead) nextPendingRegister = destination;
        if (startBus & aluMemory) nextPendingRegister = 8;
        if (startImmediate) nextPendingRegister = 9;
        if (mviMemoryImmediateComplete) nextPendingRegister = 10;
        if (startBus & incDecMemory) nextPendingRegister = 11;
        if (incDecRead) nextPendingRegister = 12;
        if (jumpLow) nextPendingRegister = 13;
        if (directLowComplete) nextPendingRegister = 18;
        if (directHighComplete) nextPendingRegister = 19;
        if (directDataComplete & (directStorePair | directLoadPair)) nextPendingRegister = 20;
        if (startBus & stack) nextPendingRegister = 14;
        if (startBus & ldax) nextPendingRegister = 16;
        if (startBus & stax) nextPendingRegister = 17;
        if (stackFirst) nextPendingRegister = 15;
        if (execute & xthl) nextPendingRegister = 21;
        if (xthlReadLow) nextPendingRegister = 22;
        if (xthlWriteLow) nextPendingRegister = 23;
        if (xthlReadHigh) nextPendingRegister = 24;
        if (callLow) nextPendingRegister = 25;
        if (callHigh & callTaken) nextPendingRegister = 26;
        if (callWriteHigh) nextPendingRegister = 27;
        if (startBus & ret & retTaken) nextPendingRegister = 28;
        if (retReadLow) nextPendingRegister = 29;
        if (startBus & rst) nextPendingRegister = 30;
        if (rstWriteHigh) nextPendingRegister = 31;
        if (portAddressComplete) nextPendingRegister = 32;
        if (acceptInterrupt & ((oldInterruptOpcode & 0xc7) != 0xc7)) nextPendingRegister = 0xff;
        // A retirement marker is emitted once, after all scratch and bus phases have completed.
        // The values match Cpu.Step's reported instruction durations, including conditional paths.
        byte instructionCycles = 4;
        if (mov & !memoryRead & !memoryWrite) instructionCycles = 5;
        if (registerIncDec | incPair | decPair | pchl | sphl) instructionCycles = 5;
        if (oldOpcode == 0x76) instructionCycles = 7;
        if ((mov & (memoryRead | memoryWrite)) | aluMemory | mvi | immediateAlu) instructionCycles = 7;
        if (incDecMemory | (oldOpcode == 0x36)) instructionCycles = 10;
        if (loadPair | addPair | jump | ret | pop | portIo) instructionCycles = 10;
        if (ret & ((oldOpcode != 0xc9) & (oldOpcode != 0xd9)))
        {
            instructionCycles = 5;
            if (retTaken) instructionCycles = 11;
        }
        if (stax | ldax) instructionCycles = 7;
        if (push | rst) instructionCycles = 11;
        if (directStore | directLoad) instructionCycles = 13;
        if (directStorePair | directLoadPair) instructionCycles = 16;
        if (xthl) instructionCycles = 18;
        if (call)
        {
            instructionCycles = 11;
            if (callTaken) instructionCycles = 17;
        }
        bool haltedIdle = oldHalted & !oldInstructionActive & !oldReadPending & !oldOpcodeValid &
            !redirect & !refusalLatched & !(oldInterruptEnabled & (oldInterruptLatched | irqCapture));
        if (instructionDone) nextPendingRegister = (byte)(0x40 | instructionCycles);
        if (haltedIdle) nextPendingRegister = 0x44;
        ushort nextBusAddress = oldBusAddress;
        if (execute & xthl) nextBusAddress = sp;
        else if (startBus & (stax | ldax))
        {
            if ((oldOpcode & 0x10) == 0) nextBusAddress = (ushort)((b << 8) | c);
            else nextBusAddress = (ushort)((d << 8) | e);
        }
        else if (startBus) nextBusAddress = (ushort)((h << 8) | l);
        if (startImmediate) nextBusAddress = unchecked((ushort)(oldPc + 1));
        if (mviMemoryImmediateComplete) nextBusAddress = (ushort)((h << 8) | l);
        if (jumpLow | directLowComplete) nextBusAddress = unchecked((ushort)(oldPc + 2));
        if (callLow) nextBusAddress = unchecked((ushort)(oldPc + 2));
        if (callHigh & callTaken) nextBusAddress = unchecked((ushort)(sp - 1));
        if (callWriteHigh) nextBusAddress = unchecked((ushort)(sp - 2));
        if ((startBus & ret & retTaken) | retReadLow) nextBusAddress = sp;
        if (retReadLow) nextBusAddress = unchecked((ushort)(sp + 1));
        if (startBus & rst) nextBusAddress = unchecked((ushort)(sp - 1));
        if (rstWriteHigh) nextBusAddress = unchecked((ushort)(sp - 2));
        if (directHighComplete) nextBusAddress = (ushort)((memoryReadData << 8) | oldBusWriteData);
        if (directDataComplete & (directStorePair | directLoadPair)) nextBusAddress = unchecked((ushort)(oldBusAddress + 1));
        if (xthlWriteLow) nextBusAddress = unchecked((ushort)(sp + 1));
        if (portAddressComplete) nextBusAddress = memoryReadData;
        // ReadPending uses BusAddress for the fetch request until readReady, even across a redirect.
        if (fetchStart) nextBusAddress = oldPc;
        ushort stackAddress = sp;
        if (push) stackAddress = unchecked((ushort)(sp - 1));
        if (stackFirst & push) stackAddress = unchecked((ushort)(sp - 2));
        if (stackFirst & pop) stackAddress = unchecked((ushort)(sp + 1));
        if ((startBus & stack) | stackFirst) nextBusAddress = stackAddress;
        bool nextBusWrite = oldBusWrite;
        if (startBus | mviMemoryImmediateComplete | incDecRead)
            nextBusWrite = (startBus & (memoryWrite | push | stax)) | mviMemoryImmediateComplete | incDecRead;
        if (directHighComplete) nextBusWrite = directStore | directStorePair;
        if (directDataComplete & (directStorePair | directLoadPair)) nextBusWrite = directStorePair;
        if ((execute & xthl) | xthlReadLow | xthlWriteLow | xthlReadHigh | xthlWriteHigh)
            nextBusWrite = xthlReadLow | xthlReadHigh;
        if (callHigh) nextBusWrite = callTaken;
        if (callWriteHigh) nextBusWrite = true;
        if (callWriteLow | retReadLow | retReadHigh) nextBusWrite = false;
        if (startBus & rst) nextBusWrite = true;
        if (rstWriteHigh) nextBusWrite = true;
        if (portAddressComplete) nextBusWrite = portOut;
        byte nextWriteData = oldBusWriteData;
        if (startBus & memoryWrite) nextWriteData = sourceValue;
        if ((startBus & stax) | (directHighComplete & directStore)) nextWriteData = a;
        if (directHighComplete & directStorePair) nextWriteData = l;
        if (directDataComplete & directStorePair) nextWriteData = h;
        if (mviMemoryImmediateComplete | jumpLow | (stackFirst & pop) | directLowComplete) nextWriteData = memoryReadData;
        if (startBus & push) nextWriteData = (byte)(stackWord >> 8);
        if (stackFirst & push) nextWriteData = unchecked((byte)stackWord);
        if (incDecRead) nextWriteData = adjustedByte;
        if (execute & xthl) nextWriteData = l;
        if (xthlReadLow) nextWriteData = (byte)(oldRegisters >> 8);
        if (xthlWriteLow) nextWriteData = h;
        if (xthlReadHigh) nextWriteData = (byte)(oldRegisters >> 16);
        if (callLow) nextWriteData = memoryReadData;
        if (callHigh & callTaken) nextWriteData = unchecked((byte)((oldPc + 3) >> 8));
        if (callWriteHigh) nextWriteData = unchecked((byte)(oldPc + 3));
        if (startBus & rst & oldInterruptEntry) nextWriteData = unchecked((byte)(oldPc >> 8));
        if (startBus & rst & !oldInterruptEntry) nextWriteData = unchecked((byte)((oldPc + 1) >> 8));
        if (rstWriteHigh & oldInterruptEntry) nextWriteData = unchecked((byte)oldPc);
        if (rstWriteHigh & !oldInterruptEntry) nextWriteData = unchecked((byte)(oldPc + 1));
        if (portAddressComplete & portOut) nextWriteData = a;

        ushort nextScratch = oldScratch;
        if (callLow) nextScratch = memoryReadData;
        if (callHigh) nextScratch = (ushort)((memoryReadData << 8) | oldScratch);
        if (retReadLow) nextScratch = memoryReadData;

        state.Registers = nextRegisters;
        state.ProgramCounter = nextPc;
        state.StackPointer = sp;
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
        state.InstructionScratch = nextScratch;
        nextInterruptState = (ushort)(((nextInterruptEnableDelay & 3) << 1) | (nextInterruptVector << 4));
        if (nextInterruptEnabled) nextInterruptState = (ushort)(nextInterruptState | 1);
        if (nextInterruptLatched) nextInterruptState = (ushort)(nextInterruptState | 8);
        if (nextInterruptAcknowledge) nextInterruptState = (ushort)(nextInterruptState | 0x1000);
        if (nextInterruptEntry & !rstWriteLow) nextInterruptState = (ushort)(nextInterruptState | 0x2000);
        if (nextInterruptRejected) nextInterruptState = (ushort)(nextInterruptState | 0x4000);
        if ((oldIoRequest & !portComplete) | portAddressComplete) nextInterruptState = (ushort)(nextInterruptState | 0x8000);
        state.InterruptState = nextInterruptState;
    }
}


