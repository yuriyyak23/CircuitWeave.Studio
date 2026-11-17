using System.Text;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Schematic;

static void Check(bool condition, string reason)
{
    if (!condition) throw new Exception("S10 schematic smoke failure: " + reason);
}

static void Reject(string json, string reason, SchematicReadLimits? limits = null)
{
    try
    {
        _ = new YosysNetlistInspector(limits).Parse(Encoding.UTF8.GetBytes(json));
        throw new Exception("S10 failed to reject " + reason);
    }
    catch (UnsupportedYosysNetlistException) { }
}

static void CannotMutate(Action mutation, string reason)
{
    try
    {
        mutation();
        throw new Exception("Expected immutable schematic data: " + reason);
    }
    catch (NotSupportedException) { }
}

static string Bin(int n) => Convert.ToString(n, 2).PadLeft(32, '0');
static int[] Range(int start, int count) => Enumerable.Range(start, count).ToArray();
static object Vec(int[] bits, string direction, int offset = 0, int upto = 0, int signed = 0) =>
    new { direction, bits, offset, upto, signed };
static object Net(int[] bits, int offset = 0, int upto = 0, int signed = 0) =>
    new { hide_name = 0, bits, offset, upto, signed, attributes = new { } };

static string Fixture(bool reverse = false, int cellCount = 1)
{
    var cells = new Dictionary<string, object>();
    for (int i = 0; i < cellCount; i++)
    {
        cells["ext" + i] = new
        {
            hide_name = 0,
            type = "$pos",
            parameters = new Dictionary<string, string>
            {
                ["A_SIGNED"] = Bin(1), ["A_WIDTH"] = Bin(32), ["Y_WIDTH"] = Bin(64)
            },
            attributes = new { },
            port_directions = new { A = "input", Y = "output" },
            connections = new { A = Range(2, 32), Y = Range(34, 64) }
        };
    }
    var netNames = new Dictionary<string, object>();
    var nets = new[]
    {
        ("in", Net(Range(2, 32), signed: 1)),
        ("out", Net(Range(34, 64), offset: 8, upto: 1, signed: 1)),
        ("out_alias", Net(Range(34, 4)))
    };
    foreach (var (name, item) in reverse ? nets.Reverse() : nets) netNames[name] = item;
    var module = new
    {
        attributes = new { top = Bin(1) },
        ports = new
        {
            A = Vec(Range(2, 32), "input", signed: 1),
            Y = Vec(Range(34, 64), "output", offset: 8, upto: 1, signed: 1)
        },
        cells,
        netnames = netNames
    };
    return JsonSerializer.Serialize(new { creator = "Yosys fixture", modules = new { top = module } });
}

var inspector = new YosysNetlistInspector();
var json = Fixture();
static void RejectUnsafeIdentifier(string candidate, string description)
{
    try { _ = new YosysNetlistInspector().Parse(Encoding.UTF8.GetBytes(candidate)); }
    catch (UnsupportedYosysNetlistException ex) when (ex.Message.Contains("schematic identifier", StringComparison.Ordinal))
    { return; }
    throw new Exception("Unsafe " + description + " was not rejected as an identifier");
}
Check(json.Contains("\"out_alias\":", StringComparison.Ordinal) &&
      json.Contains("\"ext0\":", StringComparison.Ordinal) &&
      json.Contains("\"modules\":{\"top\":", StringComparison.Ordinal),
    "unsafe identifier fixture anchors exist");
RejectUnsafeIdentifier(json.Replace("\"out_alias\":", "\"out\\u202Ealias\":", StringComparison.Ordinal), "bidi net name");
RejectUnsafeIdentifier(json.Replace("\"ext0\":", "\"ext\\u000A0\":", StringComparison.Ordinal), "newline cell name");
RejectUnsafeIdentifier(json.Replace("\"modules\":{\"top\":", "\"modules\":{\"\\u2066top\":", StringComparison.Ordinal), "direction-isolate module name");
RejectUnsafeIdentifier(json.Replace("\"out_alias\":", "\"out\\uD83C\\uDFF4\\uDB40\\uDC61\":", StringComparison.Ordinal), "supplementary format character");
var unicodeName = "сигнал𐐀";
var unicodeJson = json.Replace("\"out_alias\":", JsonSerializer.Serialize(unicodeName) + ":", StringComparison.Ordinal);
var unicodeSnapshot = inspector.Parse(Encoding.UTF8.GetBytes(unicodeJson));
Check(unicodeSnapshot.Modules[0].Nets.Any(n => n.Vector.Name == unicodeName) &&
      SchematicConnectivityLayout.FindAliases(unicodeSnapshot.Modules[0], 34).Names.Any(n => n.StartsWith(unicodeName, StringComparison.Ordinal)),
    "ordinary non-ASCII and supplementary identifiers remain available in native lookup");
var snapshot = inspector.Parse(Encoding.UTF8.GetBytes(json));
Check(snapshot.SchemaVersion == "cwstudio.schematic-yosys/v1" && snapshot.TopModule == "top",
    "versioned, deterministic top resolution");
Check(snapshot.Modules.Count == 1 && snapshot.Modules[0].Ports.Count == 2 &&
    snapshot.Modules[0].Nets.Count == 3 && snapshot.Modules[0].Cells.Count == 1,
    "module/net/port/cell counts");
var top = snapshot.Modules[0];
Check(top.IsTop && top.Ports.Single(p => p.Vector.Name == "A").Vector.Width == 32 &&
    top.Ports.Single(p => p.Vector.Name == "Y").Vector.Width == 64, "32->64 port widths");
Check(top.Ports.Single(p => p.Vector.Name == "Y").Vector.Upto &&
    top.Nets.Single(n => n.Vector.Name == "out").Vector.Offset == 8 &&
    top.Nets.Single(n => n.Vector.Name == "out").Vector.Signed, "original HDL indexing and signedness");
Check(top.Cells.Single().Type == "$pos" && top.Cells.Single().IsSignedExtension &&
    top.Cells.Single().Parameters["A_WIDTH"] == 32 &&
    top.Cells.Single().Parameters["Y_WIDTH"] == 64, "declared signed extend not simulated");
Check(top.Nets.Single(n => n.Vector.Name == "out").Vector.Bits[0].NumericId == 34 &&
    top.Nets.Single(n => n.Vector.Name == "out").Vector.Bits[^1].NumericId == 97,
    "Yosys LSB-first bit ordering preserved");
Check(top.Nets.Single(n => n.Vector.Name == "out").Vector.Bits[0].Id == "module:top/bit:34",
    "stable module-scoped net bit IDs");
Check(snapshot.Edges.Count(e => e.Kind == SchematicEdgeKind.Alias) == 4,
    "explicit shared bit alias edges");
Check(snapshot.Edges.Count(e => e.Kind == SchematicEdgeKind.CellPinBit) == 96 &&
    snapshot.Edges.Count(e => e.Kind == SchematicEdgeKind.PortBit) == 96,
    "per-bit net/cell/port connectivity");
Check(snapshot.Trust == StudioDocumentTrust.StructuralOnly &&
    snapshot.Verification == StudioEvidenceStatus.NotRun &&
    snapshot.Notice.Contains("UNQUALIFIED", StringComparison.Ordinal), "candidate-only trust");
Check(snapshot.Edges.SequenceEqual(inspector.Parse(Encoding.UTF8.GetBytes(Fixture(reverse: true))).Edges),
    "deterministic IDs and connections independent of object order");
Check(typeof(SchematicSnapshot).GetProperty(nameof(SchematicSnapshot.Trust))?.SetMethod is null &&
    typeof(SchematicSnapshot).GetProperty(nameof(SchematicSnapshot.Verification))?.SetMethod is null,
    "candidate-only status has no public or init setter");
CannotMutate(() => ((IList<SchematicModule>)snapshot.Modules)[0] = top, "module table");
CannotMutate(() => ((IList<SchematicEdge>)snapshot.Edges).Clear(), "connectivity edges");
CannotMutate(() => ((IList<SchematicNet>)top.Nets).Clear(), "module nets");
CannotMutate(() => ((IList<SchematicBit>)top.Nets[0].Vector.Bits).Clear(), "net bits");
CannotMutate(() => ((IList<SchematicPin>)top.Cells[0].Pins).Clear(), "cell pins");
CannotMutate(() => ((IDictionary<string, long>)top.Cells[0].Parameters)["A_WIDTH"] = 999,
    "cell parameters");
Check(top.Cells[0].Parameters["A_WIDTH"] == 32 && snapshot.Modules.Count == 1,
    "mutation attempts cannot corrupt snapshot data");
Check(json.Contains("\"offset\":8", StringComparison.Ordinal), "offset test anchor");
var negativeOffset = inspector.Parse(Encoding.UTF8.GetBytes(
    json.Replace("\"offset\":8", "\"offset\":-32", StringComparison.Ordinal)));
Check(negativeOffset.Modules[0].Nets.Single(n => n.Vector.Name == "out").Vector.Offset == -32,
    "signed negative HDL index offsets remain supported");
Reject(json.Replace("\"offset\":8", "\"offset\":2147483647", StringComparison.Ordinal),
    "HDL bit index overflow is rejected before rendering");

await using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(json)))
{
    var streamed = await inspector.ReadAsync(stream);
    Check(streamed.Edges.SequenceEqual(snapshot.Edges), "bounded async stream produces same topology");
}

var withConstants = JsonSerializer.Serialize(new
{
    modules = new
    {
        top = new
        {
            ports = new { Y = new { direction = "output", bits = new[] { 2, 3, 4, 5 } } },
            netnames = new { Y = new { bits = new[] { 2, 3, 4, 5 } } },
            cells = new Dictionary<string, object>
            {
                ["c"] = new
                {
                    type = "$pos", parameters = new { A_SIGNED = Bin(0), A_WIDTH = Bin(4), Y_WIDTH = Bin(4) },
                    port_directions = new { A = "input", Y = "output" },
                    connections = new { A = new[] { "0", "1", "x", "z" }, Y = new[] { 2, 3, 4, 5 } }
                }
            }
        }
    }
});
var constantSnapshot = inspector.Parse(Encoding.UTF8.GetBytes(withConstants));
Check(constantSnapshot.Modules[0].Cells[0].Pins[0].Bits.Select(b => b.Constant)
    .SequenceEqual(new[] { "0", "1", "x", "z" }), "0/1/x/z preserved as constant bit references");
Check(constantSnapshot.Modules[0].Cells[0].Pins[0].Bits[2].Id == "module:top/const:x",
    "unknown constant is not fabricated as numeric net");

var child = JsonSerializer.Serialize(new
{
    modules = new Dictionary<string, object>
    {
        ["child"] = new
        {
            ports = new { A = new { direction = "input", bits = new[] { 2 } },
                          Y = new { direction = "output", bits = new[] { 3 } } },
            netnames = new { A = new { bits = new[] { 2 } }, Y = new { bits = new[] { 3 } } },
            cells = new { }
        },
        ["top"] = new
        {
            attributes = new { top = Bin(1) },
            ports = new { A = new { direction = "input", bits = new[] { 2 } },
                          Y = new { direction = "output", bits = new[] { 3 } } },
            netnames = new { A = new { bits = new[] { 2 } }, Y = new { bits = new[] { 3 } } },
            cells = new Dictionary<string, object>
            {
                ["u1"] = new
                {
                    type = "child", parameters = new { },
                    port_directions = new { A = "input", Y = "output" },
                    connections = new { A = new[] { 2 }, Y = new[] { 3 } }
                }
            }
        }
    }
});
var hierarchy = inspector.Parse(Encoding.UTF8.GetBytes(child));
Check(hierarchy.Modules.Count == 2 && hierarchy.Edges.Count(e => e.Kind == SchematicEdgeKind.InstancePort) == 2 &&
    hierarchy.Edges.Any(e => e.Kind == SchematicEdgeKind.InstancePort &&
        e.FromId == "module:top/cell:u1/pin:A" && e.ToId == "module:child/port:A"),
    "hierarchical instance-port edges retained explicitly");

// Yosys write_json explicitly permits cells with no port_directions.
// Resolve a hierarchy's interface from the corresponding module's declared ports.
const string explicitDirections = "\"port_directions\":{\"A\":\"input\",\"Y\":\"output\"},";
Check(child.Contains(explicitDirections, StringComparison.Ordinal),
    "hierarchy fixture contains direction metadata before removal");
var noDirections = child.Replace(explicitDirections, "", StringComparison.Ordinal);
var derivedHierarchy = inspector.Parse(Encoding.UTF8.GetBytes(noDirections));
Check(derivedHierarchy.Modules.Single(m => m.IsTop).Cells.Single().Pins
        .Select(p => p.Direction).SequenceEqual(new[] { SchematicDirection.Input, SchematicDirection.Output }) &&
    derivedHierarchy.Edges.Count(e => e.Kind == SchematicEdgeKind.InstancePort) == 2,
    "missing optional Yosys directions derived from child module declaration");
var derivedBuiltin = inspector.Parse(Encoding.UTF8.GetBytes(json.Replace(
    explicitDirections, "", StringComparison.Ordinal)));
Check(derivedBuiltin.Modules[0].Cells[0].Pins[0].Direction == SchematicDirection.Input &&
    derivedBuiltin.Modules[0].Cells[0].Pins[1].Direction == SchematicDirection.Output,
    "missing builtin directions derived from strictly supported cell signature");
Reject(child.Replace(explicitDirections,
    "\"port_directions\":{\"A\":\"output\",\"Y\":\"input\"},", StringComparison.Ordinal),
    "contradictory supplied hierarchy port directions");
Reject(child.Replace("\"connections\":{\"A\":[2],\"Y\":[3]}",
    "\"connections\":{\"A\":[2]}", StringComparison.Ordinal),
    "incomplete hierarchical instance pin map");
Check(child.Contains("\"child\":{\"ports\":", StringComparison.Ordinal),
    "blackbox injection fixture anchors valid");
Reject(child.Replace("\"child\":{\"ports\":",
    "\"child\":{\"attributes\":{\"blackbox\":\"" + Bin(1) + "\"},\"ports\":",
    StringComparison.Ordinal), "unresolved blackbox child module");
Reject(child.Replace("\"child\":{\"ports\":",
    "\"child\":{\"attributes\":{\"whitebox\":\"" + Bin(1) + "\"},\"ports\":",
    StringComparison.Ordinal), "opaque whitebox child module");
Check(json.Contains("\"attributes\":{\"top\":\"" + Bin(1) + "\"}", StringComparison.Ordinal),
    "unprocessed-module attribute injection anchor");
Reject(json.Replace("\"attributes\":{\"top\":\"" + Bin(1) + "\"}",
    "\"attributes\":{\"top\":\"" + Bin(1) + "\",\"cells_not_processed\":\"" + Bin(1) + "\"}",
    StringComparison.Ordinal), "unprocessed hierarchy declaration");

// Negative / security: new or malformed syntax must not silently produce a schematic.
Reject(json.Replace("\"creator\":\"Yosys fixture\"", "\"creator\":\"https://host.invalid/a.json\""),
    "remote resources in metadata");
Reject(json.Replace("\"creator\":\"Yosys fixture\"", "\"creator\":\"Yosys fixture\",\"models\":{}"),
    "unsupported AIG JSON models");
Reject(json.Replace("\"creator\":\"Yosys fixture\"", "\"creator\":\"Yosys fixture\",\"VerifiedEvidence\":true"),
    "forged verification claim");
Reject(json.Replace("\"A_SIGNED\":\"" + Bin(1) + "\"", "\"A_SIGNED\":\"" + Bin(1) + "\",\"EXTRA\":\"1\""),
    "unsupported cell parameter");
Reject(json.Replace("\"A_SIGNED\":\"" + Bin(1) + "\"", "\"A_SIGNED\":\"" + Bin(1).Replace('1','x') + "\""),
    "unsupported parameter X bit");
Reject(json.Replace("\"A\":[2,3", "\"A\":[999999,3"), "unresolved numeric net bit");
Reject(json.Replace("\"type\":\"$pos\"", "\"type\":\"$future_cell\""),
    "unknown builtin cell type");
Reject(json.Replace("\"netnames\":", "\"memories\":{\"ram\":{}},\"netnames\":"),
    "unsupported unlowered Yosys memory");
Reject(json.Replace("\"A_WIDTH\":\"" + Bin(32) + "\"", "\"A_WIDTH\":\"" + Bin(31) + "\""),
    "parameter connection width mismatch");
Reject(json.Replace("\"A_SIGNED\":\"" + Bin(1) + "\"", "\"A_SIGNED\":\"" + Bin(1) + "\",\"A_SIGNED\":\"" + Bin(1) + "\""),
    "duplicate parameter property");
using (var root = JsonDocument.Parse(json))
{
    var topObject = root.RootElement.GetProperty("modules").GetProperty("top").GetRawText();
    Reject("{\"modules\":{\"top\":" + topObject + ",\"top\":" + topObject + "}}",
        "duplicate module name");
}
Reject(Fixture(cellCount: 3), "limited cell budget", new SchematicReadLimits(MaxCells: 2));
Reject(Fixture(cellCount: 2049), "hard giant cell count budget");
Reject(json, "bounded byte size", new SchematicReadLimits(MaxBytes: 100));
Reject(child.Replace("\"type\":\"child\"", "\"type\":\"missing_child\""),
    "unresolved hierarchy reference");
Reject(child.Replace("\"type\":\"child\"", "\"type\":\"top\""),
    "recursive self-instance");

using (var cancelled = new CancellationTokenSource())
{
    cancelled.Cancel();
    try
    {
        _ = inspector.Parse(Encoding.UTF8.GetBytes(json), cancellationToken: cancelled.Token);
        throw new Exception("Cancellation was not respected");
    }
    catch (OperationCanceledException) { }
}

Console.WriteLine("S10 schematic smoke PASS: candidate topology, signed 32->64, constants, hierarchy, deterministic IDs, budgets and fail-closed negatives.");
