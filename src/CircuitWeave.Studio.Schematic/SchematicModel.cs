using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Schematic;

/// <summary>Immutable, read-only inspection data; never an RTL or Golden equivalence assertion.</summary>
public sealed record SchematicSnapshot(
    string SchemaVersion,
    string TopModule,
    IReadOnlyList<SchematicModule> Modules,
    IReadOnlyList<SchematicEdge> Edges)
{
    // An inspection DTO must never expose caller-settable proof or verification status.
    // Qualifying independent evidence, if ever supported, belongs to a separate authority/contract.
    public StudioDocumentTrust Trust => StudioDocumentTrust.StructuralOnly;
    public StudioEvidenceStatus Verification => StudioEvidenceStatus.NotRun;
    public string Notice => "Candidate Yosys JSON topology only; RTL equivalence UNQUALIFIED / NOT RUN.";
}

public enum SchematicDirection { Input, Output, Inout }
public enum SchematicEdgeKind { PortBit, NetBit, CellPinBit, Alias, InstancePort }

/// <summary>
/// Bits are in the original Yosys order (LSB first). Numeric ID is scoped to the owning module;
/// constants are retained as 0/1/x/z instead of converted into invented wires.
/// </summary>
public sealed record SchematicBit(string Id, int? NumericId, string? Constant);
public sealed record SchematicVector(
    string Name, int Offset, bool Upto, bool Signed, IReadOnlyList<SchematicBit> Bits)
{
    public int Width => Bits.Count;
}
public sealed record SchematicPort(string Id, SchematicDirection Direction, SchematicVector Vector);
public sealed record SchematicNet(string Id, bool HideName, SchematicVector Vector);
public sealed record SchematicPin(string Id, string Name, SchematicDirection Direction,
    IReadOnlyList<SchematicBit> Bits);
public sealed record SchematicCell(string Id, string Name, string Type,
    string? ModuleReference, IReadOnlyList<SchematicPin> Pins,
    IReadOnlyDictionary<string, long> Parameters, bool IsSignedExtension);
public sealed record SchematicModule(string Id, string Name, bool IsTop,
    IReadOnlyList<SchematicPort> Ports,
    IReadOnlyList<SchematicNet> Nets,
    IReadOnlyList<SchematicCell> Cells);
public sealed record SchematicEdge(string Id, SchematicEdgeKind Kind, string FromId,
    string ToId, string? Label = null);

/// <summary>Hard ceilings apply regardless of per-instance limits supplied by the caller.</summary>
public sealed record SchematicReadLimits(
    int MaxBytes = 4 * 1024 * 1024,
    int MaxModules = 32,
    int MaxCells = 2048,
    int MaxNets = 4096,
    int MaxBits = 100_000,
    int MaxEdges = 200_000)
{
    public void Validate()
    {
        if (MaxBytes is < 1 or > 4 * 1024 * 1024 ||
            MaxModules is < 1 or > 32 || MaxCells is < 1 or > 2048 ||
            MaxNets is < 1 or > 4096 || MaxBits is < 1 or > 100_000 ||
            MaxEdges is < 1 or > 200_000)
            throw new ArgumentOutOfRangeException(nameof(SchematicReadLimits),
                "Inspection limits must not exceed the hard safety ceilings.");
    }
}

public sealed class UnsupportedYosysNetlistException(string message) : Exception(message);
