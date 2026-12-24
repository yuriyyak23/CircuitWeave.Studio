using System;
using System.Collections.Generic;
using System.Security.Cryptography;

namespace emu8080.Core;

/// <summary>Bounded software execution of the clocked candidate. No physical timing or equivalence claim.</summary>
public static class ClockedCpuExecution
{
    public const int MaximumEdges = 10_000_000;

    public sealed record PortWrite(byte Port, byte Value);

    public sealed record Result(string Authority, string Outcome, int Edges, int Retirements, ushort ProgramCounter,
        ushort StackPointer, ulong Registers, byte Opcode, string RomSha256,
        long PortWriteCount, IReadOnlyList<PortWrite> FirstPortWrites)
    {
        /// <summary>Sum of retired instruction durations, excluding incomplete transfers.</summary>
        public long TStates { get; init; }
    }

    /// <summary>
    /// Load a ROM at address zero and advance the candidate with immediately ready memory and I/O.
    /// Input ports read FFh. Stop at halt, unsupported opcode, or the edge budget.
    /// </summary>
    public static Result Run(byte[] rom, int maxEdges)
    {
        ArgumentNullException.ThrowIfNull(rom);
        if (rom.Length is < 1 or > 65536) throw new ArgumentOutOfRangeException(nameof(rom));
        if (maxEdges is < 1 or > MaximumEdges) throw new ArgumentOutOfRangeException(nameof(maxEdges));

        byte[] snapshot = (byte[])rom.Clone();
        string romSha256 = Convert.ToHexString(SHA256.HashData(snapshot)).ToLowerInvariant();
        var memory = Memory.Load(snapshot);
        var writes = new List<PortWrite>();
        long writeCount = 0;
        var bus = new Bus(_ => 0xff, (port, value) =>
        {
            writeCount++;
            if (writes.Count < 256) writes.Add(new PortWrite(port, value));
        });
        var adapter = new ClockedCpuBusAdapter(memory, bus);
        int edges = 0;
        int retirements = 0;
        long tStates = 0;
        string outcome = "EdgeBudget";
        while (edges < maxEdges)
        {
            adapter.Tick();
            edges++;
            ClockedCpuState state = adapter.State;
            if (state.PendingBusRegister == 0xff)
            {
                outcome = "UnsupportedOpcode";
                break;
            }
            if ((state.PendingBusRegister & 0x40) != 0 && !state.InstructionActive)
            {
                retirements++;
                tStates += state.PendingBusRegister & 0x1f;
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
            writeCount, writes.AsReadOnly()) { TStates = tStates };
    }
}
