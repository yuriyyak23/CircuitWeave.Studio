using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;

namespace emu8080.Core;

/// <summary>Bounded software execution of the clocked candidate. No physical timing or equivalence claim.</summary>
public static class ClockedCpuExecution
{
    public const int MaximumEdges = 10_000_000;
    public const int MaximumRecordedRetirements = 512;
    public const int MaximumRecordedTransfers = 2048;

    public sealed record PortWrite(byte Port, byte Value);
    public readonly record struct PortRead(byte Port, byte Value);

    public readonly record struct Boundary(ushort ProgramCounter, ushort StackPointer, ulong Registers,
        bool InterruptEnabled, int EiDelay, bool Halted)
    {
        public ushort Psw => (ushort)(((Registers >> 48) & 0xff00) | (Registers & 0xd5) | 2);

        internal static Boundary From(ClockedCpuState state) => new(state.ProgramCounter, state.StackPointer,
            state.Registers, (state.InterruptState & 1) != 0, (state.InterruptState >> 1) & 3, state.Halted);
    }

    public readonly record struct Retirement(int Edge, byte Opcode, Boundary Before, Boundary After,
        int Duration, long TotalTStates);
    public readonly record struct BusEvent(int Edge, ClockedCpuBusAdapter.Transfer Transfer);

    public sealed record Result(string Authority, string Outcome, int Edges, int Retirements, ushort ProgramCounter,
        ushort StackPointer, ulong Registers, byte Opcode, string RomSha256,
        long PortWriteCount, IReadOnlyList<PortWrite> FirstPortWrites)
    {
        /// <summary>Sum of retired instruction durations, excluding incomplete transfers.</summary>
        public long TStates { get; init; }
        public IReadOnlyList<int> RetiredByOpcode { get; init; } = Array.Empty<int>();
        public IReadOnlyList<Retirement> FirstRetirements { get; init; } = Array.Empty<Retirement>();
        public Retirement? LastRetirement { get; init; }
        public IReadOnlyList<BusEvent> FirstTransfers { get; init; } = Array.Empty<BusEvent>();
        public int TransferCount { get; init; }
        public bool PortReadReplayEnabled { get; init; }
        public long PortReadCount { get; init; }
        public int PortReadsConsumed { get; init; }
        public int PortReadsRemaining { get; init; }
        public IReadOnlyList<PortRead> FirstPortReads { get; init; } = Array.Empty<PortRead>();
    }

    /// <summary>
    /// Load a ROM at address zero and advance the candidate with immediately ready memory and I/O.
    /// Input ports read FFh. Stop at halt, unsupported opcode, or the edge budget.
    /// </summary>
    public static Result Run(byte[] rom, int maxEdges) => Run(rom, maxEdges, 0, 0, null);

    public static Result Run(byte[] rom, int maxEdges, ushort loadAddress, ushort initialPc) =>
        Run(rom, maxEdges, loadAddress, initialPc, null);

    /// <summary>
    /// Load a ROM at the requested address and advance with immediately ready memory and I/O.
    /// Without a response trace, input ports read FFh. With a trace, a supplied response must
    /// match the next requested port; exhausted or out-of-order traces refuse instead of substituting FFh.
    /// </summary>
    public static Result Run(byte[] rom, int maxEdges, ushort loadAddress, ushort initialPc,
        IReadOnlyList<PortRead>? inputPortReads)
    {
        ArgumentNullException.ThrowIfNull(rom);
        if (rom.Length < 1 || rom.Length > 65536 - loadAddress) throw new ArgumentOutOfRangeException(nameof(rom));
        if (maxEdges is < 1 or > MaximumEdges) throw new ArgumentOutOfRangeException(nameof(maxEdges));

        PortRead[] inputReadSnapshot = Array.Empty<PortRead>();
        if (inputPortReads is not null)
        {
            if (inputPortReads.Count > maxEdges) throw new ArgumentOutOfRangeException(nameof(inputPortReads));
            inputReadSnapshot = new PortRead[inputPortReads.Count];
            for (int i = 0; i < inputReadSnapshot.Length; i++) inputReadSnapshot[i] = inputPortReads[i];
        }

        byte[] snapshot = (byte[])rom.Clone();
        string romSha256 = Convert.ToHexString(SHA256.HashData(snapshot)).ToLowerInvariant();
        var memory = Memory.Load(snapshot, loadAddress);
        var writes = new List<PortWrite>();
        var reads = new List<PortRead>();
        long writeCount = 0;
        long readCount = 0;
        int readsConsumed = 0;
        var bus = new Bus(port =>
        {
            byte value = 0xff;
            if (inputPortReads is not null)
            {
                if (readsConsumed >= inputReadSnapshot.Length)
                    throw new InvalidDataException("Input port response trace is exhausted.");
                PortRead response = inputReadSnapshot[readsConsumed];
                if (response.Port != port)
                    throw new InvalidDataException("Input port response trace does not match the requested port.");
                value = response.Value;
                readsConsumed++;
            }
            readCount++;
            if (reads.Count < 1024) reads.Add(new PortRead(port, value));
            return value;
        }, (port, value) =>
        {
            writeCount++;
            if (writes.Count < 256) writes.Add(new PortWrite(port, value));
        });
        var adapter = new ClockedCpuBusAdapter(memory, bus);
        // Configure the entry PC before the execution edge budget starts.
        if (initialPc != 0) adapter.Tick(fetch: false, loadProgramCounter: true, programCounter: initialPc);
        var counts = new int[256];
        var history = new List<Retirement>();
        var transfers = new List<BusEvent>();
        int transferCount = 0;
        Retirement? last = null;
        Boundary before = Boundary.From(adapter.State);
        int edges = 0;
        int retirements = 0;
        long tStates = 0;
        string outcome = "EdgeBudget";
        while (edges < maxEdges)
        {
            adapter.Tick();
            edges++;
            if (adapter.LastTransfer is { } transfer)
            {
                transferCount++;
                if (transfers.Count < MaximumRecordedTransfers) transfers.Add(new(edges, transfer));
            }
            ClockedCpuState state = adapter.State;
            if (state.PendingBusRegister == 0xff)
            {
                outcome = "UnsupportedOpcode";
                break;
            }
            if ((state.PendingBusRegister & 0x40) != 0 && !state.InstructionActive)
            {
                retirements++;
                int duration = state.PendingBusRegister & 0x1f;
                tStates += duration;
                counts[state.Opcode]++;
                Boundary after = Boundary.From(state);
                last = new Retirement(edges, state.Opcode, before, after, duration, tStates);
                if (history.Count < MaximumRecordedRetirements) history.Add(last.Value);
                before = after;
            }
            if (state.Halted)
            {
                outcome = "Halted";
                break;
            }
        }
        ClockedCpuState final = adapter.State;
        return new Result("CandidateOnly", outcome, edges, retirements, final.ProgramCounter, final.StackPointer,
            final.Registers, final.Opcode, romSha256,
            writeCount, writes.AsReadOnly())
        {
            TStates = tStates, RetiredByOpcode = Array.AsReadOnly(counts),
            FirstRetirements = history.AsReadOnly(), LastRetirement = last,
            FirstTransfers = transfers.AsReadOnly(), TransferCount = transferCount,
            PortReadReplayEnabled = inputPortReads is not null, PortReadCount = readCount,
            PortReadsConsumed = readsConsumed,
            PortReadsRemaining = inputPortReads is null ? 0 : inputReadSnapshot.Length - readsConsumed,
            FirstPortReads = reads.AsReadOnly()
        };
    }
}
