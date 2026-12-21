namespace CircuitWeave.Studio.Schematic;

/// <summary>Bounded geometric bit-connectivity view of one parsed Yosys module.</summary>
public sealed record ConnectivityHeader(string Id, string Label, double Y, bool IsCell);
public sealed record ConnectivityEndpoint(string Id, string Label, int? NetId, string? Constant, double Y);
public sealed record ConnectivityRail(int NetId, double X, double FirstY, double LastY);
public sealed record ConnectivityLayout(double Width, double Height, IReadOnlyList<ConnectivityHeader> Headers,
    IReadOnlyList<ConnectivityEndpoint> Endpoints, IReadOnlyList<ConnectivityRail> Rails);
public sealed record ConnectivityAliases(int Total, IReadOnlyList<string> Names);
public sealed record ConnectivityBitMatches(int Total, IReadOnlyList<string> Endpoints, ConnectivityAliases Aliases);

/// <summary>Produces layout only; numeric bit IDs remain scoped to the selected module.</summary>
public static class SchematicConnectivityLayout
{
    public const int MaxCells = 24;
    public const int MaxPorts = 32;
    public const int MaxEndpoints = 384;
    public const int MaxRails = 64;

    /// <summary>Bounded textual lookup for a bit scoped to one module, including large modules.</summary>
    public static ConnectivityBitMatches FindBit(SchematicModule module, int netId, int limit = 100)
    {
        ArgumentNullException.ThrowIfNull(module);
        if (netId < 0 || limit is < 0 or > 100) throw new ArgumentOutOfRangeException(nameof(netId));
        List<string> names = new List<string>(limit);
        int total = 0;
        foreach (SchematicPort port in module.Ports)
            for (int ordinal = 0; ordinal < port.Vector.Bits.Count; ordinal++)
                if (port.Vector.Bits[ordinal].NumericId == netId)
                {
                    total++;
                    if (names.Count < limit)
                        names.Add($"Port {port.Vector.Name}[{(long)port.Vector.Offset + (port.Vector.Upto ? port.Vector.Width - 1 - ordinal : ordinal)}] · {port.Direction}");
                }
        foreach (SchematicCell cell in module.Cells)
            foreach (SchematicPin pin in cell.Pins)
                for (int ordinal = 0; ordinal < pin.Bits.Count; ordinal++)
                    if (pin.Bits[ordinal].NumericId == netId)
                    {
                        total++;
                        if (names.Count < limit)
                            names.Add($"Cell {cell.Name} / {pin.Name} · pin ordinal {ordinal} · {pin.Direction}");
                    }
        return new(total, names.AsReadOnly(), FindAliases(module, netId));
    }

    /// <summary>Count all labels while materializing only a bounded preview.</summary>
    public static ConnectivityAliases FindAliases(SchematicModule module, int netId, int limit = 20)
    {
        ArgumentNullException.ThrowIfNull(module);
        if (limit is < 0 or > 100) throw new ArgumentOutOfRangeException(nameof(limit));
        List<string> names = new List<string>(limit);
        int total = 0;
        foreach (SchematicNet net in module.Nets)
            for (int ordinal = 0; ordinal < net.Vector.Bits.Count; ordinal++)
                if (net.Vector.Bits[ordinal].NumericId == netId)
                {
                    total++;
                    if (names.Count < limit)
                        names.Add(net.Vector.Name + "[" + ((long)net.Vector.Offset +
                            (net.Vector.Upto ? net.Vector.Width - 1 - ordinal : ordinal)) + "]");
                }
        return new(total, names.AsReadOnly());
    }

    public static ConnectivityLayout Build(SchematicModule module, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(module);
        token.ThrowIfCancellationRequested();
        if (module.Cells.Count > MaxCells || module.Ports.Count > MaxPorts)
            throw new InvalidDataException("Connectivity view supports at most 24 cells and 32 ports.");
        List<ConnectivityHeader> headers = new List<ConnectivityHeader>();
        List<ConnectivityEndpoint> endpoints = new List<ConnectivityEndpoint>();
        double y = 38;
        void AddBits(string prefix, string label, IReadOnlyList<SchematicBit> bits, SchematicVector? vector = null)
        {
            foreach ((SchematicBit? bit, int ordinal) in bits.Select((value, index) => (value, index)))
            {
                token.ThrowIfCancellationRequested();
                if (endpoints.Count >= MaxEndpoints) throw new InvalidDataException("Connectivity view exceeds 384 bit endpoints.");
                if ((bit.NumericId is null) == (bit.Constant is null)) throw new InvalidDataException("Invalid bit identity.");
                // Cell pin positions are ordinals, not source HDL indices. Port
                // vectors carry Yosys offset/upto metadata and can name HDL indices.
                string bitLabel = vector is null ? label + " · pin ordinal " + ordinal :
                    label + "[" + ((long)vector.Offset + (vector.Upto ? vector.Width - 1 - ordinal : ordinal)) + "]";
                endpoints.Add(new ConnectivityEndpoint(prefix + ":" + ordinal, bitLabel,
                    bit.NumericId, bit.Constant, y));
                y += 20;
            }
        }
        foreach (SchematicPort port in module.Ports)
        {
            token.ThrowIfCancellationRequested();
            headers.Add(new ConnectivityHeader(port.Id, "Port " + port.Vector.Name + " · " + port.Direction, y, false));
            y += 25;
            AddBits(port.Id, port.Vector.Name, port.Vector.Bits, port.Vector);
            y += 10;
        }
        foreach (SchematicCell cell in module.Cells)
        {
            token.ThrowIfCancellationRequested();
            headers.Add(new ConnectivityHeader(cell.Id, "Cell " + cell.Name + " · " + cell.Type, y, true));
            y += 36;
            foreach (SchematicPin pin in cell.Pins)
                AddBits(pin.Id, cell.Name + " / " + pin.Name + " · " + pin.Direction, pin.Bits);
            y += 10;
        }
        IGrouping<int, ConnectivityEndpoint>[] nets = endpoints.Where(e => e.NetId.HasValue).GroupBy(e => e.NetId!.Value)
            .OrderBy(g => g.Key).ToArray();
        if (nets.Length > MaxRails) throw new InvalidDataException("Connectivity view exceeds 64 numeric bit rails.");
        ConnectivityRail[] rails = nets.Select((g, i) => new ConnectivityRail(g.Key, 410 + i * 10,
            g.Min(e => e.Y + 9), g.Max(e => e.Y + 9))).ToArray();
        return new ConnectivityLayout(Math.Max(750, 440 + nets.Length * 10), Math.Max(100, y + 15),
            headers.AsReadOnly(), endpoints.AsReadOnly(), Array.AsReadOnly(rails));
    }
}
