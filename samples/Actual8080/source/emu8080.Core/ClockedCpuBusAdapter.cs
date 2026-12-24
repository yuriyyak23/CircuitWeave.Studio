using System;

namespace emu8080.Core;

/// <summary>
/// Single-threaded adapter between the clocked candidate and the sample's memory and I/O.
/// Each Tick advances one abstract edge when enabled. Bus effects occur only on a ready
/// edge. Reset discards outstanding requests without performing their effects.
/// This adapter does not establish physical 8080 bus timing or semantic equivalence.
/// </summary>
public sealed class ClockedCpuBusAdapter
{
    private readonly Memory memory;
    private readonly Bus bus;
    private ClockedCpuState state;

    public ClockedCpuBusAdapter(Memory memory, Bus bus)
    {
        this.memory = memory ?? throw new ArgumentNullException(nameof(memory));
        this.bus = bus ?? throw new ArgumentNullException(nameof(bus));
    }

    public ClockedCpuState State => state;

    public void Reset() => state = default;

    /// <summary>
    /// The readiness arguments apply to requests visible before this edge. The caller
    /// keeps an interrupt offer asserted until bit 12 of InterruptState acknowledges it.
    /// Invalid interrupt vectors are rejected by the core. Disable holds all state and
    /// causes no memory or port access.
    /// </summary>
    public void Tick(bool enable = true, bool fetch = true, bool fetchReady = true,
        bool memoryReady = true, bool ioReady = true, bool interruptValid = false,
        byte interruptOpcode = 0, bool loadProgramCounter = false, ushort programCounter = 0)
    {
        if (!enable) return;

        byte fetchData = 0;
        byte memoryData = 0;
        byte ioData = 0;
        bool readReady = state.ReadPending && fetchReady;
        bool complete = state.InstructionActive && state.BusRequestValid;
        bool ioRequest = (state.InterruptState & 0x8000) != 0;
        if (readReady) fetchData = memory[state.BusAddress];
        if (complete && ioRequest && ioReady)
        {
            byte port = unchecked((byte)state.BusAddress);
            if (state.BusWrite) bus.WritePort(port, state.BusWriteData);
            else ioData = bus.ReadPort(port);
        }
        else if (complete && !ioRequest && memoryReady)
        {
            if (state.BusWrite) memory[state.BusAddress] = state.BusWriteData;
            else memoryData = memory[state.BusAddress];
        }

        ClockedCpuExecute.Tick(ref state, fetch, interruptValid, interruptOpcode,
            readReady, fetchData, loadProgramCounter, programCounter,
            memoryReady, memoryData, ioReady, ioData);
    }
}
