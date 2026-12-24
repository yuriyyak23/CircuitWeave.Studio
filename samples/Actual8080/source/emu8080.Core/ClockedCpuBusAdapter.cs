using System;
using System.Collections.Concurrent;

namespace emu8080.Core;

/// <summary>
/// Single-threaded adapter between the clocked candidate and the sample's memory and I/O.
/// Each Tick advances one abstract edge when enabled. Bus effects occur only on a ready
/// edge. Reset discards outstanding requests without performing their effects.
/// This adapter does not establish physical 8080 bus timing or semantic equivalence.
/// Tick and Reset require exclusive, non-reentrant ownership of the Bus. AddInterrupt
/// may be called by interrupt producers concurrently. Do not mix external offers with
/// concurrent internal producers. Interrupt callbacks
/// run synchronously, including during construction when an enabled Bus is supplied.
/// </summary>
public sealed class ClockedCpuBusAdapter
{
    private readonly Memory memory;
    private readonly Bus bus;
    private readonly ConcurrentQueue<byte> interrupts = new();
    private ClockedCpuState state;

    public ClockedCpuBusAdapter(Memory memory, Bus bus)
    {
        this.memory = memory ?? throw new ArgumentNullException(nameof(memory));
        this.bus = bus ?? throw new ArgumentNullException(nameof(bus));
        // The initial clocked state has interrupts disabled. Synchronize a
        // previously used bus rather than exposing a stale enabled flag.
        if (this.bus.InterruptEnabled) this.bus.Interrupt(false);
    }

    public ClockedCpuState State => state;

    public enum TransferKind { Fetch, MemoryRead, MemoryWrite, PortRead, PortWrite }
    public readonly record struct Transfer(TransferKind Kind, ushort Address, byte Data);

    /// <summary>Transfer consumed by the last Tick. Empty on waits, disable and reset.</summary>
    public Transfer? LastTransfer { get; private set; }

    /// <summary>Queue an RST interrupt in arrival order.</summary>
    public void AddInterrupt(byte opcode)
    {
        if ((opcode & 0xC7) != 0xC7)
            throw new ArgumentOutOfRangeException(nameof(opcode));
        interrupts.Enqueue(opcode);
    }

    /// <summary>
    /// Reset internal state and drain queued interrupts. Concurrent enqueues may survive
    /// once the drain observes an empty queue. External offers remain caller-owned.
    /// </summary>
    public void Reset()
    {
        state = default;
        LastTransfer = null;
        while (interrupts.TryDequeue(out _)) { }
        bus.Interrupt(false);
    }

    /// <summary>
    /// The readiness arguments apply to requests visible before this edge. The caller
    /// keeps an interrupt offer asserted until bit 12 of InterruptState acknowledges it,
    /// then removes that offer before the next enabled edge, including when bit 14
    /// reports rejection. ACK is held while disabled and must be consumed once per
    /// enabled edge, not once per call. Alternatively AddInterrupt supplies an internal
    /// FIFO. External offers and a nonempty internal FIFO cannot be used together.
    /// Disable holds all state and causes no memory or port access. IRQ notifications
    /// report changes in the bus-visible enable flag, not every managed CPU DI event.
    /// </summary>
    public void Tick(bool enable = true, bool fetch = true, bool fetchReady = true,
        bool memoryReady = true, bool ioReady = true, bool interruptValid = false,
        byte interruptOpcode = 0, bool loadProgramCounter = false, ushort programCounter = 0)
    {
        LastTransfer = null;
        if (!enable) return;
        bool queuedOffer = interrupts.TryPeek(out byte queuedOpcode);
        if (interruptValid && queuedOffer)
            throw new InvalidOperationException("External interrupt offer conflicts with the internal FIFO.");
        if (queuedOffer)
        {
            interruptValid = true;
            interruptOpcode = queuedOpcode;
        }

        byte fetchData = 0;
        byte memoryData = 0;
        byte ioData = 0;
        bool readReady = state.ReadPending && fetchReady;
        bool complete = state.InstructionActive && state.BusRequestValid;
        bool ioRequest = (state.InterruptState & 0x8000) != 0;
        if (readReady)
        {
            fetchData = memory[state.BusAddress];
            LastTransfer = new(TransferKind.Fetch, state.BusAddress, fetchData);
        }
        if (complete && ioRequest && ioReady)
        {
            byte port = unchecked((byte)state.BusAddress);
            if (state.BusWrite) bus.WritePort(port, state.BusWriteData);
            else ioData = bus.ReadPort(port);
            LastTransfer = new(state.BusWrite ? TransferKind.PortWrite : TransferKind.PortRead,
                port, state.BusWrite ? state.BusWriteData : ioData);
        }
        else if (complete && !ioRequest && memoryReady)
        {
            if (state.BusWrite) memory[state.BusAddress] = state.BusWriteData;
            else memoryData = memory[state.BusAddress];
            LastTransfer = new(state.BusWrite ? TransferKind.MemoryWrite : TransferKind.MemoryRead,
                state.BusAddress, state.BusWrite ? state.BusWriteData : memoryData);
        }

        ClockedCpuExecute.Tick(ref state, fetch, interruptValid, interruptOpcode,
            readReady, fetchData, loadProgramCounter, programCounter,
            memoryReady, memoryData, ioReady, ioData);
        // Consume only an ACK produced on this enabled edge. A disabled Tick
        // returns above, so a held ACK cannot remove a second FIFO entry.
        if (queuedOffer && (state.InterruptState & 0x1000) != 0)
            interrupts.TryDequeue(out _);
        bool interruptEnabledAfter = (state.InterruptState & 1) != 0;
        if (bus.InterruptEnabled != interruptEnabledAfter)
            bus.Interrupt(interruptEnabledAfter);
    }
}
