using System.Collections.ObjectModel;
using System.Globalization;
using CircuitWeave.Studio.Schematic;

namespace CircuitWeave.Studio.UIv2.Rtl;

/// <summary>
/// Numeric Yosys bit ID scoped ONLY to one admitted netlist module. Counts
/// are structurally observed references, not RTL signals or equivalence.
/// Constants 0/1/x/z intentionally have no numeric bit identity.
/// </summary>
public sealed record RtlNetBitRow(int Id, int PortReferences, int PinReferences, int AliasReferences)
{
    public int Endpoints => PortReferences + PinReferences;
}

public sealed record RtlNetBitDetail(
    RtlNetBitRow Bit, int EndpointCount, IReadOnlyList<string> Endpoints,
    int AliasCount, IReadOnlyList<string> Aliases)
{
    public bool EndpointPreviewPartial => EndpointCount > Endpoints.Count;
    public bool AliasPreviewPartial => AliasCount > Aliases.Count;
}

/// <summary>
/// Built off-dispatcher after explicit SHA/size-checked Yosys JSON inspection.
/// No file I/O, parser, HDL source mapping, layout, tool launch, or proof.
/// A page holds at most 32 rows regardless of module size.
/// </summary>
public sealed class RtlModuleBitIndex
{
    public const int MaxNumericBits = 100_000;
    public const int MaxBitReferences = 100_000;
    public const int PageSize = 32;

    private readonly SchematicModule _module;
    private readonly RtlNetBitRow[] _bits;
    private readonly int[] _ids;

    private RtlModuleBitIndex(SchematicModule module, RtlNetBitRow[] bits)
    {
        _module = module;
        _bits = bits;
        _ids = bits.Select(x => x.Id).ToArray();
    }

    public string ModuleId => _module.Id;
    public string ModuleName => _module.Name;
    public int BitCount => _bits.Length;
    public int Pages => Math.Max(1, (_bits.Length + PageSize - 1) / PageSize);

    public IReadOnlyList<RtlNetBitRow> Page(int page) =>
        Array.AsReadOnly(_bits.Skip(Math.Clamp(page, 0, Pages - 1) * PageSize)
            .Take(PageSize).ToArray());

    public int PageOf(int id)
    {
        int index = Array.BinarySearch(_ids, id);
        return index < 0 ? -1 : index / PageSize;
    }

    public bool TryFind(int id, out RtlNetBitRow? bit)
    {
        int index = Array.BinarySearch(_ids, id);
        bit = index < 0 ? null : _bits[index];
        return bit is not null;
    }

    public bool TryFind(string? value, out RtlNetBitRow? bit)
    {
        bit = null;
        return !string.IsNullOrWhiteSpace(value) &&
            int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int id) &&
            TryFind(id, out bit);
    }

    /// <summary>
    /// Explicit selection only: delegate exact endpoint/alias resolution to
    /// existing SchematicConnectivityLayout.FindBit. No string-name join.
    /// </summary>
    public RtlNetBitDetail Inspect(int bitId, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (!TryFind(bitId, out RtlNetBitRow? row) || row is null)
            throw new InvalidDataException("Numeric bit is absent in this exact netlist module.");
        ConnectivityBitMatches match = SchematicConnectivityLayout.FindBit(_module, bitId, 40);
        token.ThrowIfCancellationRequested();
        // Guard inconsistencies: the index and the existing consumer must agree.
        if (match.Total != row.Endpoints || match.Aliases.Total != row.AliasReferences)
            throw new InvalidDataException("Netlist connectivity index disagrees with inspected Yosys module.");
        return new(row, match.Total, match.Endpoints, match.Aliases.Total, match.Aliases.Names);
    }

    public static RtlModuleBitIndex Build(SchematicModule module, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(module);
        token.ThrowIfCancellationRequested();
        Dictionary<int, int[]> counts = new Dictionary<int, int[]>();
        int references = 0;

        void Add(IReadOnlyList<SchematicBit> bits, int kind)
        {
            foreach (SchematicBit bit in bits)
            {
                token.ThrowIfCancellationRequested();
                if (++references > MaxBitReferences)
                    throw new InvalidDataException("Netlist module bit reference budget exceeded.");
                if (bit.NumericId is not int id)
                    continue; // Yosys constants have no module-local numeric rail.
                if (id < 2)
                    throw new InvalidDataException("Invalid numeric Yosys bit identity.");
                if (!counts.TryGetValue(id, out int[]? c))
                {
                    if (counts.Count == MaxNumericBits)
                        throw new InvalidDataException("Netlist numeric bit index budget exceeded.");
                    counts.Add(id, c = new int[3]);
                }
                c[kind]++;
            }
        }

        foreach (SchematicPort p in module.Ports) Add(p.Vector.Bits, 0);
        foreach (SchematicCell c in module.Cells)
            foreach (SchematicPin pin in c.Pins)
                Add(pin.Bits, 1);
        foreach (SchematicNet n in module.Nets) Add(n.Vector.Bits, 2);

        RtlNetBitRow[] rows = counts
            .OrderBy(entry => entry.Key)
            .Select(entry => new RtlNetBitRow(entry.Key,
                entry.Value[0], entry.Value[1], entry.Value[2]))
            .ToArray();
        return new(module, rows);
    }
}

/// <summary>All admitted netlist modules, indexed only by exact structural module ID.</summary>
public sealed class RtlNetlistConnectivityIndex
{
    private readonly IReadOnlyDictionary<string, RtlModuleBitIndex> _modules;

    private RtlNetlistConnectivityIndex(IReadOnlyDictionary<string, RtlModuleBitIndex> modules)
        => _modules = modules;

    public int ModuleCount => _modules.Count;
    public RtlModuleBitIndex? Find(string? moduleId) =>
        moduleId is not null && _modules.TryGetValue(moduleId, out RtlModuleBitIndex? module) ? module : null;

    public static RtlNetlistConnectivityIndex Build(SchematicSnapshot snapshot,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (snapshot.Modules.Count is < 1 or > 32)
            throw new InvalidDataException("Netlist module count exceeds index budget.");
        Dictionary<string, RtlModuleBitIndex> result = new Dictionary<string, RtlModuleBitIndex>(StringComparer.Ordinal);
        int totalReferences = 0;
        foreach (SchematicModule module in snapshot.Modules)
        {
            token.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(module.Id) || result.ContainsKey(module.Id))
                throw new InvalidDataException("Ambiguous or invalid netlist module identity.");
            // YosysNetlistInspector already enforces a global 100k-bit budget.
            // Also refuse excess when a caller supplies a synthetic DTO directly.
            int references = module.Ports.Sum(p => p.Vector.Bits.Count) +
                module.Cells.Sum(c => c.Pins.Sum(p => p.Bits.Count)) +
                module.Nets.Sum(n => n.Vector.Bits.Count);
            totalReferences = checked(totalReferences + references);
            if (totalReferences > RtlModuleBitIndex.MaxBitReferences)
                throw new InvalidDataException("Netlist-wide bit reference budget exceeded.");
            result.Add(module.Id, RtlModuleBitIndex.Build(module, token));
        }
        return new(new ReadOnlyDictionary<string, RtlModuleBitIndex>(result));
    }
}
