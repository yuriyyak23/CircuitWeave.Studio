namespace emu8080.Core;

/// <summary>Explicit architectural PC and opcode-fetch state for one clocked front-end tick.</summary>
public struct CpuFetchState
{
    public ushort ProgramCounter;
    public ushort FetchAddress;
    public byte Opcode;
    public bool ReadPending;
    public bool OpcodeValid;
    public bool DiscardRead;
}

/// <summary>
/// Clocked front-end boundary: an accepted decoded instruction advances PC by one;
/// callers may explicitly load an architectural branch/interrupt target. This does not
/// execute instructions or replace Cpu.Step.
/// </summary>
public static class CpuFetchTick
{
    /// <summary>Advance PC and opcode-fetch handshake by one rising edge.</summary>
    public static void Tick(ref CpuFetchState state, bool loadProgramCounter,
        ushort programCounterInput, bool fetch, bool readReady, byte readData,
        bool decoderAcceptsOpcode)
    {
        bool consume = state.OpcodeValid & decoderAcceptsOpcode;
        bool complete = state.ReadPending & readReady;
        bool publish = complete & !state.DiscardRead & !loadProgramCounter;
        bool start = !loadProgramCounter & !state.OpcodeValid & !state.ReadPending & fetch;
        ushort nextPc = state.ProgramCounter;
        if (loadProgramCounter)
            nextPc = programCounterInput;
        else if (consume)
            nextPc = unchecked((ushort)(nextPc + 1));
        ushort nextAddress = state.FetchAddress;
        if (start)
            nextAddress = state.ProgramCounter;
        byte nextOpcode = state.Opcode;
        if (publish)
            nextOpcode = readData;
        bool nextPending = start | (state.ReadPending & !complete);
        bool nextValid = !loadProgramCounter & (publish | (state.OpcodeValid & !consume));
        bool nextDiscard = state.ReadPending & !complete & (loadProgramCounter | state.DiscardRead);

        state.ProgramCounter = nextPc;
        state.FetchAddress = nextAddress;
        state.Opcode = nextOpcode;
        state.ReadPending = nextPending;
        state.OpcodeValid = nextValid;
        state.DiscardRead = nextDiscard;
    }
}
