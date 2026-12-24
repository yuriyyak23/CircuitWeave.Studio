namespace emu8080.Core;

/// <summary>State and bus handshake for fetching one opcode.</summary>
public struct OpcodeFetchState
{
    public ushort Address;
    public byte Opcode;
    public bool ReadPending;
    public bool OpcodeValid;
}

public static class OpcodeFetch
{
    /// <summary>Advance one edge. The bus supplies data when a pending read completes.
    /// A valid opcode remains available until the decoder accepts it.</summary>
    public static void Tick(ref OpcodeFetchState state, ushort programCounter, bool fetch,
        bool readReady, byte readData, bool opcodeAccepted)
    {
        if (state.OpcodeValid)
        {
            if (opcodeAccepted)
                state.OpcodeValid = false;
        }
        else if (state.ReadPending)
        {
            if (readReady)
            {
                state.Opcode = readData;
                state.ReadPending = false;
                state.OpcodeValid = true;
            }
        }
        else if (fetch)
        {
            state.Address = programCounter;
            state.ReadPending = true;
        }
    }
}
