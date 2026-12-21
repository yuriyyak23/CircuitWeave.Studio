using System.Buffers;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace CircuitWeave.Studio.Schematic;

/// <summary>
/// Pure, bounded Yosys write_json subset adapter. No tool invocations, dynamic assemblies,
/// remote fetches, simulation, SVG parsing or verification authority.
/// Caller owns stream provenance, artifact hash and safe handle-based path access.
/// </summary>
public sealed class YosysNetlistInspector
{
    private readonly SchematicReadLimits _limits;

    public YosysNetlistInspector(SchematicReadLimits? limits = null)
    {
        _limits = limits ?? new SchematicReadLimits();
        _limits.Validate();
    }

    public async Task<SchematicSnapshot> ReadAsync(Stream source,
        string? topModule = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!source.CanRead) throw new ArgumentException("Readable stream required", nameof(source));
        using MemoryStream buffer = new MemoryStream();
        byte[] chunk = ArrayPool<byte>.Shared.Rent(16 * 1024);
        try
        {
            int count;
            while ((count = await source.ReadAsync(chunk.AsMemory(0, Math.Min(chunk.Length,
                _limits.MaxBytes + 1 - (int)buffer.Length)), cancellationToken)) != 0)
            {
                if (buffer.Length + count > _limits.MaxBytes) Reject("JSON exceeds byte budget");
                buffer.Write(chunk, 0, count);
            }
            cancellationToken.ThrowIfCancellationRequested();
            return Parse(buffer.ToArray(), topModule, cancellationToken);
        }
        finally { ArrayPool<byte>.Shared.Return(chunk); }
    }

    public SchematicSnapshot Parse(ReadOnlyMemory<byte> json,
        string? topModule = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (json.Length == 0 || json.Length > _limits.MaxBytes)
            Reject("Invalid JSON size");
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow,
                MaxDepth = 32
            });
        }
        catch (JsonException e) { throw new UnsupportedYosysNetlistException("Invalid Yosys JSON: " + e.Message); }
        using (doc)
        {
            try { ValidateJsonTree(doc.RootElement, cancellationToken); }
            catch (InvalidOperationException ex)
            {
                // JsonDocument.Parse accepts an escaped lone UTF-16 surrogate, but
                // GetString throws when the tree validator decodes it. Normalize
                // malformed text into the same controlled refusal used by the UI.
                throw new UnsupportedYosysNetlistException(
                    "Invalid UTF-16 text in Yosys JSON: " + ex.Message);
            }
            JsonElement root = Object(doc.RootElement, "$", "creator", "modules");
            if (root.TryGetProperty("creator", out JsonElement creator)) String(creator, "creator");
            JsonElement declarations = Object(Required(root, "modules"), "modules");
            int count = declarations.EnumerateObject().Count();
            if (count is 0 or > 32 || count > _limits.MaxModules)
                Reject("Module count out of bounds");

            string[] names = declarations.EnumerateObject().Select(p => p.Name)
                .OrderBy(x => x, StringComparer.Ordinal).ToArray();
            HashSet<string> moduleNames = new HashSet<string>(names, StringComparer.Ordinal);
            List<SchematicModule> parsed = new List<SchematicModule>(names.Length);
            List<string> topFlags = new List<string>();
            Budget budget = new Budget(_limits);
            Dictionary<string, IReadOnlyDictionary<string, SchematicDirection>> interfaces = new Dictionary<string, IReadOnlyDictionary<string, SchematicDirection>>(
                StringComparer.Ordinal);
            foreach (string? name in names)
            {
                cancellationToken.ThrowIfCancellationRequested();
                JsonElement element = declarations.GetProperty(name);
                parsed.Add(ReadModule(name, element, declarations, interfaces, budget,
                    out bool isDeclaredTop, cancellationToken));
                if (isDeclaredTop) topFlags.Add(name);
            }
            if (topFlags.Count > 1) Reject("Multiple top module attributes");
            if (topModule is not null && !moduleNames.Contains(topModule)) Reject("Unknown requested top module");
            if (topModule is not null && topFlags.Count == 1 && topFlags[0] != topModule)
                Reject("Requested top conflicts with netlist top attribute");
            string? chosenTop = topModule ?? (topFlags.Count == 1 ? topFlags[0] :
                names.Length == 1 ? names[0] : null);
            if (chosenTop is null) Reject("Ambiguous top module");

            CheckHierarchy(parsed, cancellationToken);
            IReadOnlyList<SchematicEdge> edges = BuildEdges(parsed, budget, cancellationToken);
            return new SchematicSnapshot("cwstudio.schematic-yosys/v1", chosenTop,
                Array.AsReadOnly(parsed.Select(m => m with { IsTop = m.Name == chosenTop }).ToArray()), edges);
        }
    }

    private SchematicModule ReadModule(string name, JsonElement value,
        JsonElement declarations,
        Dictionary<string, IReadOnlyDictionary<string, SchematicDirection>> interfaces,
        Budget budget, out bool top, CancellationToken ct)
    {
        CheckIdentifier(name);
        JsonElement obj = Object(value, "module " + name, "attributes", "parameter_default_values",
            "ports", "cells", "netnames", "memories");
        string prefix = ModuleId(name);
        top = false;
        if (obj.TryGetProperty("attributes", out JsonElement attrs))
        {
            JsonElement a = Metadata(attrs, "module attributes");
            if (a.TryGetProperty("top", out JsonElement flag)) top = Flag(flag, "top");
            foreach (string? marker in new[] { "blackbox", "whitebox", "lib_whitebox", "cells_not_processed" })
                if (a.TryGetProperty(marker, out JsonElement mark) && BinaryInteger(mark, marker) != 0)
                    Reject("Opaque or unprocessed module is not schematic-qualified: " + marker);
        }
        if (obj.TryGetProperty("parameter_default_values", out JsonElement defaults) &&
            Object(defaults, "parameter_default_values").EnumerateObject().Any())
            Reject("Parameterized module defaults are not supported");
        if (obj.TryGetProperty("memories", out JsonElement memories) &&
            Object(memories, "memories").EnumerateObject().Any())
            Reject("Yosys memories are not supported");

        List<SchematicPort> ports = new List<SchematicPort>();
        HashSet<int> declaredBits = new HashSet<int>();
        foreach (JsonProperty field in Sorted(Required(obj, "ports"), "ports"))
        {
            ct.ThrowIfCancellationRequested();
            CheckIdentifier(field.Name);
            JsonElement p = Object(field.Value, "port " + field.Name, "direction", "bits", "offset", "upto", "signed");
            SchematicDirection direction = Direction(Required(p, "direction"));
            SchematicVector vector = Vector(prefix, field.Name, p, budget);
            ports.Add(new SchematicPort(prefix + "/port:" + Escape(field.Name), direction, vector));
            Register(vector.Bits, declaredBits);
        }
        if (ports.Count > 512) Reject("Port count exceeded");

        List<SchematicNet> nets = new List<SchematicNet>();
        foreach (JsonProperty field in Sorted(Required(obj, "netnames"), "netnames"))
        {
            ct.ThrowIfCancellationRequested();
            CheckIdentifier(field.Name);
            budget.AddNet();
            JsonElement n = Object(field.Value, "net " + field.Name, "hide_name", "bits",
                "offset", "upto", "signed", "attributes");
            if (n.TryGetProperty("attributes", out JsonElement na)) Metadata(na, "net attributes");
            SchematicVector vec = Vector(prefix, field.Name, n, budget);
            nets.Add(new SchematicNet(prefix + "/net:" + Escape(field.Name),
                n.TryGetProperty("hide_name", out JsonElement hide) && Flag(hide, "hide_name"), vec));
            Register(vec.Bits, declaredBits);
        }

        List<SchematicCell> cells = new List<SchematicCell>();
        foreach (JsonProperty field in Sorted(Required(obj, "cells"), "cells"))
        {
            ct.ThrowIfCancellationRequested();
            CheckIdentifier(field.Name);
            budget.AddCell();
            JsonElement cell = Object(field.Value, "cell " + field.Name,
                "hide_name", "type", "parameters", "attributes", "port_directions", "connections");
            if (cell.TryGetProperty("hide_name", out JsonElement hidden)) Flag(hidden, "hide_name");
            if (cell.TryGetProperty("attributes", out JsonElement ca)) Metadata(ca, "cell attributes");
            string type = String(Required(cell, "type"), "cell type");
            bool hierarchy = declarations.TryGetProperty(type, out _);
            Builtin? builtin = Builtins.TryGetValue(type, out Builtin? specification) ? specification : null;
            if (hierarchy && builtin is not null)
                Reject("Module name collides with reserved builtin cell type " + type);
            if (!hierarchy && builtin is null) Reject("Unsupported or unresolved cell type " + type);
            // Yosys omits port_directions when a cell interface is unknown to the writer.
            // Resolve *only* from the matching local module declaration or a known builtin,
            // then cross-check supplied directions rather than trusting their assertions.
            IReadOnlyDictionary<string, SchematicDirection> signature = hierarchy
                ? ResolveModulePorts(type, declarations, interfaces)
                : builtin!.Pins;
            IReadOnlyDictionary<string, long> parameters = ReadParameters(cell, builtin, hierarchy);
            JsonElement conns = Object(Required(cell, "connections"), "cell connections");
            JsonElement? dirs = cell.TryGetProperty("port_directions", out JsonElement declaredDirections)
                ? Object(declaredDirections, "cell port_directions")
                : null;
            JsonProperty[] connectionNames = Sorted(conns, "cell connections");
            if (connectionNames.Length > 32) Reject("Too many cell pins");
            if (connectionNames.Length != signature.Count) Reject("Incomplete cell interface");
            if (dirs is JsonElement directions && connectionNames.Length != directions.EnumerateObject().Count())
                Reject("Cell port direction count mismatch");
            List<SchematicPin> pins = new List<SchematicPin>();
            foreach (JsonProperty conn in connectionNames)
            {
                CheckIdentifier(conn.Name);
                if (!signature.TryGetValue(conn.Name, out SchematicDirection pinDirection))
                    Reject("Unknown pin in cell interface: " + conn.Name);
                if (dirs is JsonElement directionsForPin &&
                    Direction(Required(directionsForPin, conn.Name)) != pinDirection)
                    Reject("Cell pin direction contradicts module/builtin declaration: " + conn.Name);
                IReadOnlyList<SchematicBit> pinBits = Bits(prefix, conn.Value, budget);
                if (pinBits.Count == 0) Reject("Empty cell pin");
                foreach (SchematicBit bit in pinBits)
                    if (bit.NumericId is int id && !declaredBits.Contains(id))
                        Reject("Unresolved net bit " + id.ToString(CultureInfo.InvariantCulture));
                pins.Add(new SchematicPin(prefix + "/cell:" + Escape(field.Name) + "/pin:" + Escape(conn.Name),
                    conn.Name, pinDirection, pinBits));
            }
            if (builtin is not null)
            {
                if (pins.Count != builtin.Pins.Count) Reject("Incomplete builtin cell interface");
                foreach (SchematicPin pin in pins)
                {
                    string parameterName = pin.Name + "_WIDTH";
                    if (parameters.TryGetValue(parameterName, out long width) && width != pin.Bits.Count)
                        Reject("Cell width parameter mismatches pin " + pin.Name);
                }
            }
            bool signExt = type == "$pos" && parameters.GetValueOrDefault("A_SIGNED") == 1 &&
                parameters.GetValueOrDefault("Y_WIDTH") > parameters.GetValueOrDefault("A_WIDTH");
            cells.Add(new SchematicCell(prefix + "/cell:" + Escape(field.Name), field.Name, type,
                hierarchy ? type : null, pins.AsReadOnly(), parameters, signExt));
        }
        return new SchematicModule(prefix, name, false,
            ports.AsReadOnly(), nets.AsReadOnly(), cells.AsReadOnly());
    }

    private static IReadOnlyDictionary<string, SchematicDirection> ResolveModulePorts(
        string moduleName, JsonElement declarations,
        Dictionary<string, IReadOnlyDictionary<string, SchematicDirection>> cache)
    {
        if (cache.TryGetValue(moduleName, out IReadOnlyDictionary<string, SchematicDirection>? cached)) return cached;
        JsonElement module = Object(declarations.GetProperty(moduleName), "referenced module " + moduleName,
            "attributes", "parameter_default_values", "ports", "cells", "netnames", "memories");
        JsonProperty[] ports = Sorted(Required(module, "ports"), "referenced module ports");
        if (ports.Length > 512) Reject("Referenced module port count exceeded");
        Dictionary<string, SchematicDirection> map = new Dictionary<string, SchematicDirection>(StringComparer.Ordinal);
        foreach (JsonProperty port in ports)
        {
            CheckIdentifier(port.Name);
            JsonElement declaration = Object(port.Value, "referenced port", "direction", "bits", "offset", "upto", "signed");
            map.Add(port.Name, Direction(Required(declaration, "direction")));
        }
        ReadOnlyDictionary<string, SchematicDirection> result = new ReadOnlyDictionary<string, SchematicDirection>(map);
        cache.Add(moduleName, result);
        return result;
    }

    private static readonly IReadOnlyDictionary<string, Builtin> Builtins = NewBuiltins();
    private sealed record Builtin(IReadOnlyDictionary<string, SchematicDirection> Pins,
        IReadOnlySet<string> Parameters);

    private static IReadOnlyDictionary<string, Builtin> NewBuiltins()
    {
        static Builtin Unary() => new(new Dictionary<string, SchematicDirection>(StringComparer.Ordinal)
        { ["A"] = SchematicDirection.Input, ["Y"] = SchematicDirection.Output },
        new HashSet<string>(["A_WIDTH", "A_SIGNED", "Y_WIDTH"], StringComparer.Ordinal));
        static Builtin Binary() => new(new Dictionary<string, SchematicDirection>(StringComparer.Ordinal)
        { ["A"] = SchematicDirection.Input, ["B"] = SchematicDirection.Input,
          ["Y"] = SchematicDirection.Output },
        new HashSet<string>(["A_WIDTH", "B_WIDTH", "A_SIGNED", "B_SIGNED", "Y_WIDTH"],
            StringComparer.Ordinal));
        return new Dictionary<string, Builtin>(StringComparer.Ordinal)
        {
            ["$pos"] = Unary(), ["$not"] = Unary(),
            ["$add"] = Binary(), ["$sub"] = Binary(),
            ["$and"] = Binary(), ["$or"] = Binary(), ["$xor"] = Binary()
        };
    }

    private static IReadOnlyDictionary<string, long> ReadParameters(JsonElement cell,
        Builtin? builtin, bool hierarchy)
    {
        SortedDictionary<string, long> result = new SortedDictionary<string, long>(StringComparer.Ordinal);
        JsonElement p = Object(Required(cell, "parameters"), "cell parameters");
        foreach (JsonProperty field in p.EnumerateObject())
        {
            if (hierarchy || builtin is null || !builtin.Parameters.Contains(field.Name))
                Reject("Unsupported cell parameter " + field.Name);
            long number = BinaryInteger(field.Value, "parameter " + field.Name);
            if (number < 0 || (field.Name.EndsWith("_SIGNED", StringComparison.Ordinal) && number > 1) ||
                (field.Name.EndsWith("_WIDTH", StringComparison.Ordinal) && number is < 1 or > 100_000))
                Reject("Invalid cell parameter value " + field.Name);
            result.Add(field.Name, number);
        }
        if (builtin is not null && !hierarchy)
        {
            foreach (string required in builtin.Parameters)
                if (!result.ContainsKey(required)) Reject("Missing cell parameter " + required);
        }
        return new ReadOnlyDictionary<string, long>(result);
    }

    private static void CheckHierarchy(IReadOnlyList<SchematicModule> modules, CancellationToken ct)
    {
        Dictionary<string, SchematicModule> byName = modules.ToDictionary(x => x.Name, StringComparer.Ordinal);
        foreach (SchematicModule module in modules)
            foreach (SchematicCell? cell in module.Cells.Where(c => c.ModuleReference is not null))
            {
                ct.ThrowIfCancellationRequested();
                SchematicModule referenced = byName[cell.ModuleReference!];
                if (cell.Pins.Count != referenced.Ports.Count) Reject("Hierarchy port count mismatch");
                foreach (SchematicPin pin in cell.Pins)
                {
                    SchematicPort? matching = referenced.Ports.SingleOrDefault(p => p.Vector.Name == pin.Name);
                    if (matching is null || matching.Direction != pin.Direction ||
                        matching.Vector.Width != pin.Bits.Count)
                        Reject("Hierarchy pin signature mismatch");
                }
            }
        Dictionary<string, int> colors = new Dictionary<string, int>(StringComparer.Ordinal);
        void Visit(string name)
        {
            ct.ThrowIfCancellationRequested();
            if (colors.GetValueOrDefault(name) == 1) Reject("Recursive hierarchy not supported");
            if (colors.GetValueOrDefault(name) == 2) return;
            colors[name] = 1;
            foreach (SchematicCell c in byName[name].Cells)
                if (c.ModuleReference is not null) Visit(c.ModuleReference);
            colors[name] = 2;
        }
        foreach (SchematicModule m in modules) Visit(m.Name);
    }

    private static IReadOnlyList<SchematicEdge> BuildEdges(IReadOnlyList<SchematicModule> modules,
        Budget budget, CancellationToken ct)
    {
        List<SchematicEdge> result = new List<SchematicEdge>();
        void Add(SchematicEdgeKind kind, string from, string to, string label)
        {
            budget.AddEdge();
            result.Add(new SchematicEdge("edge:" + result.Count.ToString("D7", CultureInfo.InvariantCulture),
                kind, from, to, label));
        }
        foreach (SchematicModule m in modules)
        {
            ct.ThrowIfCancellationRequested();
            SortedDictionary<int, SortedSet<string>> aliases = new SortedDictionary<int, SortedSet<string>>();
            foreach (SchematicPort p in m.Ports)
                for (int i = 0; i < p.Vector.Width; i++)
                    Add(SchematicEdgeKind.PortBit, p.Id, p.Vector.Bits[i].Id, i.ToString(CultureInfo.InvariantCulture));
            foreach (SchematicNet net in m.Nets)
                for (int i = 0; i < net.Vector.Width; i++)
                {
                    SchematicBit bit = net.Vector.Bits[i];
                    Add(SchematicEdgeKind.NetBit, net.Id, bit.Id, i.ToString(CultureInfo.InvariantCulture));
                    if (bit.NumericId is int id)
                    {
                        if (!aliases.TryGetValue(id, out SortedSet<string>? items)) aliases[id] = items = new(StringComparer.Ordinal);
                        items.Add(net.Id);
                    }
                }
            foreach (KeyValuePair<int, SortedSet<string>> pair in aliases)
            {
                string? canonical = pair.Value.FirstOrDefault();
                if (canonical is null) continue;
                foreach (string? other in pair.Value.Skip(1))
                    Add(SchematicEdgeKind.Alias, canonical, other,
                        pair.Key.ToString(CultureInfo.InvariantCulture));
            }
            foreach (SchematicCell c in m.Cells)
            {
                foreach (SchematicPin pin in c.Pins)
                    for (int i = 0; i < pin.Bits.Count; i++)
                        Add(SchematicEdgeKind.CellPinBit, pin.Id, pin.Bits[i].Id,
                            i.ToString(CultureInfo.InvariantCulture));
                if (c.ModuleReference is not null)
                    foreach (SchematicPin pin in c.Pins)
                        Add(SchematicEdgeKind.InstancePort, pin.Id,
                            ModuleId(c.ModuleReference) + "/port:" + Escape(pin.Name), c.Id);
            }
        }
        return result.AsReadOnly();
    }

    private sealed class Budget(SchematicReadLimits limits)
    {
        private int _cells, _nets, _bits, _edges;
        public void AddCell() { if (++_cells > limits.MaxCells) Reject("Cell count exceeded"); }
        public void AddNet() { if (++_nets > limits.MaxNets) Reject("Net count exceeded"); }
        public void AddBit() { if (++_bits > limits.MaxBits) Reject("Bit references exceeded"); }
        public void AddEdge() { if (++_edges > limits.MaxEdges) Reject("Edge budget exceeded"); }
    }

    private static SchematicVector Vector(string owner, string name, JsonElement obj, Budget budget)
    {
        int offset = obj.TryGetProperty("offset", out JsonElement off) ? Integer(off, "offset") : 0;
        bool upto = obj.TryGetProperty("upto", out JsonElement up) && Flag(up, "upto");
        bool signed = obj.TryGetProperty("signed", out JsonElement sg) && Flag(sg, "signed");
        IReadOnlyList<SchematicBit> bits = Bits(owner, Required(obj, "bits"), budget);
        // Offset is the lowest HDL index even for "upto" vectors. A renderer must
        // never be handed an index range that overflows signed 32-bit coordinates.
        if ((long)offset + bits.Count - 1 > int.MaxValue)
            Reject("HDL bit-index range overflow for " + name);
        return new SchematicVector(name, offset, upto, signed, bits);
    }

    private static IReadOnlyList<SchematicBit> Bits(string owner, JsonElement value, Budget budget)
    {
        if (value.ValueKind != JsonValueKind.Array) Reject("Bit vector must be an array");
        List<SchematicBit> result = new List<SchematicBit>();
        foreach (JsonElement bit in value.EnumerateArray())
        {
            budget.AddBit();
            if (bit.ValueKind == JsonValueKind.Number && bit.TryGetInt32(out int id) && id >= 2)
                result.Add(new SchematicBit(owner + "/bit:" + id.ToString(CultureInfo.InvariantCulture), id, null));
            else if (bit.ValueKind == JsonValueKind.String && bit.GetString() is string c &&
                     c is "0" or "1" or "x" or "z")
                result.Add(new SchematicBit(owner + "/const:" + c, null, c));
            else Reject("Unsupported bit literal (Yosys uses numeric bits >=2 or string 0/1/x/z)");
        }
        if (result.Count == 0) Reject("Empty bit vector");
        return result.AsReadOnly();
    }

    private static void Register(IEnumerable<SchematicBit> bits, HashSet<int> declared)
    {
        foreach (SchematicBit b in bits) if (b.NumericId is int id) declared.Add(id);
    }

    private static int Integer(JsonElement value, string where)
    {
        if (value.ValueKind != JsonValueKind.Number)
            Reject(where + " must be an integer");
        if (!value.TryGetInt32(out int n))
            Reject(where + " must fit signed 32-bit");
        return n;
    }

    private static bool Flag(JsonElement value, string where)
    {
        long n = BinaryInteger(value, where);
        if (n is not (0 or 1)) Reject(where + " must be 0 or 1");
        return n == 1;
    }

    private static long BinaryInteger(JsonElement value, string where)
    {
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out long n)) return n;
        if (value.ValueKind != JsonValueKind.String) Reject(where + " must be binary string or integer");
        string input = value.GetString()!;
        if (input.Length is 0 or > 64) Reject(where + " binary width unsupported");
        ulong v = 0;
        foreach (char c in input)
        {
            if (c is not ('0' or '1')) Reject(where + " contains unsupported parameter bits");
            v = (v << 1) | (uint)(c - '0');
        }
        if (v > long.MaxValue) Reject(where + " exceeds signed 64 bit bound");
        return (long)v;
    }

    private static SchematicDirection Direction(JsonElement e) => String(e, "direction") switch
    {
        "input" => SchematicDirection.Input,
        "output" => SchematicDirection.Output,
        "inout" => SchematicDirection.Inout,
        _ => throw new UnsupportedYosysNetlistException("Unsupported direction")
    };

    private static JsonProperty[] Sorted(JsonElement objectValue, string where) =>
        Object(objectValue, where).EnumerateObject().OrderBy(p => p.Name, StringComparer.Ordinal).ToArray();

    private static JsonElement Object(JsonElement value, string where, params string[] allowed)
    {
        if (value.ValueKind != JsonValueKind.Object) Reject(where + " must be an object");
        if (allowed.Length > 0)
            foreach (JsonProperty p in value.EnumerateObject())
                if (!allowed.Contains(p.Name, StringComparer.Ordinal))
                    Reject("Unsupported " + where + " property " + p.Name);
        return value;
    }

    private static JsonElement Metadata(JsonElement element, string where)
    {
        JsonElement metadata = Object(element, where);
        foreach (JsonProperty p in metadata.EnumerateObject())
        {
            if (p.Value.ValueKind is not (JsonValueKind.String or JsonValueKind.Number))
                Reject("Unsupported metadata type");
        }
        return metadata;
    }

    private static JsonElement Required(JsonElement obj, string name)
    {
        if (!obj.TryGetProperty(name, out JsonElement result)) Reject("Missing required field " + name);
        return result;
    }

    private static string String(JsonElement value, string where)
    {
        if (value.ValueKind != JsonValueKind.String)
            Reject(where + " must be a nonempty string");
        string? s = value.GetString();
        if (string.IsNullOrEmpty(s))
            Reject(where + " must be a nonempty string");
        return s!;
    }

    private static string ModuleId(string name) => "module:" + Escape(name);
    private static string Escape(string s) => Uri.EscapeDataString(s);

    // These names appear directly in the native schematic UI and bit lookup.
    // Reject invisible direction/line/control characters that can reorder or
    // impersonate displayed identities, while retaining ordinary Unicode names.
    private static void CheckIdentifier(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) Reject("Empty schematic identifier");
        foreach (Rune rune in name.EnumerateRunes())
            if (Rune.GetUnicodeCategory(rune) is UnicodeCategory.Control or UnicodeCategory.Format or
                UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)
                Reject("Control or formatting character in schematic identifier");
    }

    private static void ValidateJsonTree(JsonElement root, CancellationToken ct)
    {
        int properties = 0;
        int nodes = 0;
        void Walk(JsonElement value, int depth)
        {
            ct.ThrowIfCancellationRequested();
            if (++nodes > 300_000) Reject("JSON node budget exceeded");
            if (depth > 32) Reject("JSON depth exceeded");
            if (value.ValueKind == JsonValueKind.Object)
            {
                HashSet<string> names = new HashSet<string>(StringComparer.Ordinal);
                foreach (JsonProperty p in value.EnumerateObject())
                {
                    if (++properties > 100_000) Reject("JSON object property budget exceeded");
                    if (!names.Add(p.Name)) Reject("Duplicate JSON property " + p.Name);
                    CheckText(p.Name);
                    if (p.Name.Contains("verified", StringComparison.OrdinalIgnoreCase) ||
                        p.Name.Contains("verification", StringComparison.OrdinalIgnoreCase) ||
                        p.Name.Contains("evidence", StringComparison.OrdinalIgnoreCase) ||
                        p.Name.Contains("equivalence", StringComparison.OrdinalIgnoreCase) ||
                        p.Name.Contains("proof", StringComparison.OrdinalIgnoreCase) ||
                        p.Name.Equals("trust", StringComparison.OrdinalIgnoreCase) ||
                        p.Name.Equals("passed", StringComparison.OrdinalIgnoreCase))
                        Reject("Untrusted verification claim in netlist metadata");
                    Walk(p.Value, depth + 1);
                }
            }
            else if (value.ValueKind == JsonValueKind.Array)
                foreach (JsonElement item in value.EnumerateArray()) Walk(item, depth + 1);
            else if (value.ValueKind == JsonValueKind.String)
            {
                string s = value.GetString()!;
                CheckText(s);
                if (s.Equals("VerifiedEvidence", StringComparison.OrdinalIgnoreCase))
                    Reject("Forged evidence value");
            }
        }
        Walk(root, 0);
    }

    private static void CheckText(string value)
    {
        if (value.Length > 2048 || value.IndexOf('\0') >= 0)
            Reject("Excessive or invalid string");
        if (value.Contains("://", StringComparison.Ordinal) ||
            value.StartsWith("//", StringComparison.Ordinal) ||
            value.StartsWith("data:", StringComparison.OrdinalIgnoreCase) ||
            value.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase))
            Reject("Remote/resource URI is not accepted from netlist metadata");
    }

    [DoesNotReturn]
    private static void Reject(string reason) => throw new UnsupportedYosysNetlistException(reason);
}
