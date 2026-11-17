// SPDX-License-Identifier: GPL-3.0-only
// Independent EXT-02 executable smoke (no test SDK/NuGet runner dependencies).
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Schematic;
using CircuitWeave.Studio.Schematic.External;

static void Check(bool condition, string reason)
{
    if (!condition) throw new Exception("EXT-02 assertion FAILED: " + reason);
}
static void Reject(Action action, string reason)
{
    try { action(); }
    catch (SchematicHandoffRejectedException) { return; }
    throw new Exception("EXT-02 failed to reject: " + reason);
}
static string Hash(byte[] bytes) =>
    Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
static string Bin(int n) => Convert.ToString(n, 2).PadLeft(32, '0');
static object Port(string direction, int id) => new { direction, bits = new[] { id } };
static object Net(int id) => new { hide_name = 0, bits = new[] { id }, attributes = new { } };
static object Invert(int input, int output) => new
{
    type = "$not",
    parameters = new { A_SIGNED = Bin(0), A_WIDTH = Bin(1), Y_WIDTH = Bin(1) },
    attributes = new { },
    port_directions = new { A = "input", Y = "output" },
    connections = new { A = new[] { input }, Y = new[] { output } }
};
static object Child() => new
{
    type = "leaf",
    parameters = new { },
    attributes = new { },
    port_directions = new { I = "input", O = "output" },
    connections = new { I = new[] { 2 }, O = new[] { 3 } }
};
static byte[] Fixture(bool unsafeName = false, bool unknownCell = false,
    bool reverse = false, bool twoInstances = false, bool dotSegment = false,
    bool longPath = false, bool unsafeCreator = false)
{
    var nets = new Dictionary<string, object>(StringComparer.Ordinal);
    var list = new (string Name, int Id)[]
    {
        ("n_in", 2), ("n_mid", 3), ("n_mid_alias", 3),
        (unsafeName ? "<svg onload=alert(1)>" : "n_out", 4), ("n_tap", 5)
    };
    foreach (var item in reverse ? list.Reverse() : list)
        nets[item.Name] = Net(item.Id);
    var cells = new Dictionary<string, object>(StringComparer.Ordinal)
    {
        [dotSegment ? ".." : longPath ? new string('x', 1050) : "u0"] = Child(),
        ["sink_a"] = Invert(3, 4),
        ["sink_b"] = Invert(3, 5)
    };
    if (twoInstances) cells["u1"] = Child();
    if (unknownCell)
        cells["sink_b"] = new
        {
            type = "$unsupported_gate",
            parameters = new { },
            attributes = new { },
            port_directions = new { A = "input", Y = "output" },
            connections = new { A = new[] { 3 }, Y = new[] { 5 } }
        };
    var modules = new Dictionary<string, object>(StringComparer.Ordinal)
    {
        ["top"] = new
        {
            attributes = new { top = Bin(1) },
            ports = new { In = Port("input", 2), Out = Port("output", 4),
                Tap = Port("output", 5) },
            cells,
            netnames = nets
        },
        ["leaf"] = new
        {
            attributes = new { },
            ports = new { I = Port("input", 2), O = Port("output", 3) },
            cells = new Dictionary<string, object> { ["inv"] = Invert(2, 3) },
            netnames = new { leaf_in = Net(2), leaf_out = Net(3) }
        }
    };
    return JsonSerializer.SerializeToUtf8Bytes(new
    {
        creator = unsafeCreator ? "<svg onload=alert(1)>" : "Yosys EXT-02 fixture",
        modules
    });
}
static byte[] LargeFixture(int count)
{
    var cells = new Dictionary<string, object>(StringComparer.Ordinal);
    for (var i = 0; i < count; ++i) cells["gate_" + i] = Invert(2, 3);
    return JsonSerializer.SerializeToUtf8Bytes(new
    {
        creator = "Yosys EXT-02 large bounded graph",
        modules = new
        {
            top = new
            {
                attributes = new { top = Bin(1) },
                ports = new { A = Port("input", 2), Y = Port("output", 3) },
                cells,
                netnames = new { a = Net(2), y = Net(3) }
            }
        }
    });
}
static byte[] IndexedVectorFixture()
{
    var vector = new[] { 2, 3 };
    return JsonSerializer.SerializeToUtf8Bytes(new
    {
        creator = "Yosys upto offset vector fixture",
        modules = new
        {
            top = new
            {
                attributes = new { top = Bin(1) },
                ports = new
                {
                    P = new { direction = "input", bits = vector, offset = 8, upto = 1, signed = 0 }
                },
                netnames = new
                {
                    wide = new { hide_name = 0, bits = vector, offset = 8, upto = 1,
                        signed = 0, attributes = new { } }
                },
                cells = new { }
            }
        }
    });
}
static byte[] ConstantPinFixture() => JsonSerializer.SerializeToUtf8Bytes(new
{
    creator = "Yosys x constant pin fixture",
    modules = new
    {
        top = new
        {
            attributes = new { top = Bin(1) },
            ports = new { Y = Port("output", 3) },
            netnames = new { y = Net(3) },
            cells = new
            {
                c = new
                {
                    type = "$not",
                    parameters = new { A_SIGNED = Bin(0), A_WIDTH = Bin(1), Y_WIDTH = Bin(1) },
                    attributes = new { },
                    port_directions = new { A = "input", Y = "output" },
                    connections = new { A = new[] { "x" }, Y = new[] { 3 } }
                }
            }
        }
    }
});
static byte[] HierarchyFanoutFixture(int childCount)
{
    var cells = new Dictionary<string, object>(StringComparer.Ordinal);
    for (var i = 0; i < childCount; ++i) cells["u" + i] = Child();
    return JsonSerializer.SerializeToUtf8Bytes(new
    {
        creator = "Yosys instance fanout fixture",
        modules = new
        {
            top = new
            {
                attributes = new { top = Bin(1) },
                ports = new { In = Port("input", 2), Out = Port("output", 3) },
                netnames = new { n_in = Net(2), n_out = Net(3) },
                cells
            },
            leaf = new
            {
                attributes = new { },
                ports = new { I = Port("input", 2), O = Port("output", 3) },
                cells = new { inv = Invert(2, 3) },
                netnames = new { leaf_in = Net(2), leaf_out = Net(3) }
            }
        }
    });
}
static byte[] RepeatedPinFixture()
{
    var twoBits = new[] { 2, 2 };
    var outputBits = new[] { 3, 3 };
    return JsonSerializer.SerializeToUtf8Bytes(new
    {
        creator = "Yosys repeated pin bit fixture",
        modules = new
        {
            top = new
            {
                attributes = new { top = Bin(1) },
                ports = new
                {
                    A = new { direction = "input", bits = twoBits },
                    Y = new { direction = "output", bits = outputBits }
                },
                netnames = new
                {
                    n_a = new { hide_name = 0, bits = twoBits, attributes = new { } },
                    n_y = new { hide_name = 0, bits = outputBits, attributes = new { } }
                },
                cells = new
                {
                    repeated = new
                    {
                        type = "$not",
                        parameters = new { A_SIGNED = Bin(0), A_WIDTH = Bin(2), Y_WIDTH = Bin(2) },
                        attributes = new { },
                        port_directions = new { A = "input", Y = "output" },
                        connections = new { A = twoBits, Y = outputBits }
                    }
                }
            }
        }
    });
}
static ExternalSchematicViewRequest Request(byte[] json,
    string selected = "top", int maximum = 12_000) =>
    new(Hash(json), "top", selected, maximum);

var adapter = new BoundedYosysSchematicHandoff();
var input = Fixture();
var original = input.ToArray();
var package = adapter.Prepare(input, Request(input));
var layoutModule = new YosysNetlistInspector().Parse(input, "top").Modules.Single(m => m.IsTop);
var connectivity = SchematicConnectivityLayout.Build(layoutModule);
var bitLookup = SchematicConnectivityLayout.FindBit(layoutModule, 3);
Check(bitLookup.Total >= 3 && bitLookup.Endpoints.Count <= 100 && bitLookup.Aliases.Names.Count <= 20,
    "bounded textual bit lookup retains module-local fan-out");
var largeLookupModule = layoutModule with { Cells = Enumerable.Repeat(layoutModule.Cells[0], 125).ToArray() };
var largeBitId = largeLookupModule.Cells[0].Pins.SelectMany(pin => pin.Bits).First(bit => bit.NumericId.HasValue).NumericId!.Value;
var largeBitLookup = SchematicConnectivityLayout.FindBit(largeLookupModule, largeBitId, 10);
Check(largeBitLookup.Total >= 125 && largeBitLookup.Endpoints.Count == 10,
    "text lookup supports large module while limiting endpoint output");
try { SchematicConnectivityLayout.Build(largeLookupModule); throw new Exception("Oversized geometric graph accepted"); }
catch (InvalidDataException) { }
var aliasBit = new SchematicBit("bit", 42, null);
var aliasVector = new SchematicVector("alias", 7, true, false, [aliasBit, aliasBit]);
var manyAliasModule = layoutModule with { Nets = Enumerable.Range(0, 30)
    .Select(i => new SchematicNet("net" + i, false, aliasVector with { Name = "n" + i })).ToArray() };
var aliasPreview = SchematicConnectivityLayout.FindAliases(manyAliasModule, 42);
Check(aliasPreview.Total == 60 && aliasPreview.Names.Count == 20 &&
    aliasPreview.Names[0] == "n0[8]" && aliasPreview.Names[1] == "n0[7]" &&
    SchematicConnectivityLayout.FindAliases(manyAliasModule, 99).Total == 0,
    "bounded alias preview counts all matches and preserves HDL indices");
var expectedEndpointCount = layoutModule.Ports.Sum(p => p.Vector.Bits.Count) +
    layoutModule.Cells.Sum(c => c.Pins.Sum(p => p.Bits.Count));
Check(connectivity.Endpoints.Count == expectedEndpointCount &&
    connectivity.Rails.Select(r => r.NetId).Order().SequenceEqual(
        connectivity.Endpoints.Where(e => e.NetId.HasValue).Select(e => e.NetId!.Value).Distinct().Order()) &&
    connectivity.Endpoints.Count(e => e.NetId == 3) >= 3,
    "geometric view retains all selected-module pin/port bits and fan-out");
try
{
    var oversizedModule = layoutModule with { Cells = Enumerable.Repeat(layoutModule.Cells[0], 25).ToArray() };
    _ = SchematicConnectivityLayout.Build(oversizedModule);
    throw new Exception("Connectivity view accepted too many cells");
}
catch (InvalidDataException) { }
using (var cancelLayout = new CancellationTokenSource())
{
    cancelLayout.Cancel();
    try { _ = SchematicConnectivityLayout.Build(layoutModule, cancelLayout.Token); throw new Exception("Layout ignored cancellation"); }
    catch (OperationCanceledException) { }
}
Check(package.Candidate.MediaType == "application/json" &&
    package.Candidate.RendererVersion is null, "JSON handoff, not a falsely executed renderer");
Check(package.Verification == StudioEvidenceStatus.NotRun &&
    package.Trust == StudioDocumentTrust.StructuralOnly &&
    !package.Notice.Contains("Verified", StringComparison.Ordinal),
    "structural only, NotRun and no proof promotion");
Check(package.NetlistDigest == Hash(original) &&
    package.Candidate.DisplayArtifactDigest == Hash(original) &&
    package.SelectionMapDigest.Length == 64, "exact artifact and selection digests");
Check(package.Identities.Any(i => i.Kind == SchematicHandoffIdentityKind.Module &&
    i.InstancePath == "top/u0" && i.YosysModuleId == "module:leaf"),
    "instantiated hierarchy resolves to real child module");
Check(package.Identities.Any(i => i.Kind == SchematicHandoffIdentityKind.Cell &&
    i.InstancePath == "top/u0/inv" && i.CellType == "$not"),
    "nested actual builtin cell identity");

var shared = package.Identities.Where(i =>
    i.Kind == SchematicHandoffIdentityKind.CellPinBit &&
    i.YosysNumericBitId == 3 && i.InstancePath.StartsWith("top/sink_", StringComparison.Ordinal) &&
    i.Direction == SchematicDirection.Input).ToArray();
Check(shared.Length == 2 && shared[0].YosysBitId == "module:top/bit:3" &&
    shared[1].YosysBitId == "module:top/bit:3",
    "real shared numeric net bit fans out to two sink input pins");
Check(package.Identities.Any(i => i.Kind == SchematicHandoffIdentityKind.CellPinBit &&
    i.InstancePath == "top/u0" && i.YosysNumericBitId == 3 &&
    i.Direction == SchematicDirection.Output), "child output drives top shared bit");
var alias = package.Identities.Where(i =>
    i.Kind == SchematicHandoffIdentityKind.NetBit && i.InstancePath == "top" &&
    i.YosysNumericBitId == 3).ToArray();
Check(alias.Length == 2 && alias[0].SelectionId != alias[1].SelectionId &&
    alias.All(i => i.YosysBitId == "module:top/bit:3"),
    "two Yosys net aliases kept separately without inventing wire identities");

var selected = package.Identities.Single(i => i.Kind == SchematicHandoffIdentityKind.NetBit &&
    i.InstancePath == "top" && i.NetName == "n_mid");
var found = await package.LookupAsync(package.NetlistDigest, selected.SelectionId, default);
Check(found?.NetName == "n_mid" && found.InstancePath == "top" &&
    found.BitRange == "[0]" && found.SourceLocationDigest is null,
    "host-generated candidate cross-probe maps real net to exact instance");
Check(await package.LookupAsync(new string('0', 64), selected.SelectionId, default) is null &&
    await package.LookupAsync(package.NetlistDigest, "<svg onload='alert(1)'>", default) is null,
    "wrong digest and untrusted SVG element IDs never resolve");
var again = adapter.Prepare(original, Request(original));
Check(package.SelectionMapDigest == again.SelectionMapDigest &&
    package.Identities.Select(x => x.SelectionId).SequenceEqual(
        again.Identities.Select(x => x.SelectionId)), "stable IDs across identical inputs");
var differentlyOrdered = Fixture(reverse: true);
var reordered = adapter.Prepare(differentlyOrdered, Request(differentlyOrdered));
Check(reordered.NetlistDigest != package.NetlistDigest &&
    reordered.Identities.Any(x => x.Kind == SchematicHandoffIdentityKind.NetBit &&
        x.NetName == "n_mid" && x.YosysNumericBitId == 3),
    "reordered JSON retains actual bit identity but changes snapshot-scoped IDs");

// Distinct instances of the same module declaration must never share selections.
var twoInstancesJson = Fixture(twoInstances: true);
var twoInstances = adapter.Prepare(twoInstancesJson, Request(twoInstancesJson));
var child0 = twoInstances.Identities.Single(i => i.Kind == SchematicHandoffIdentityKind.NetBit &&
    i.InstancePath == "top/u0" && i.NetName == "leaf_in");
var child1 = twoInstances.Identities.Single(i => i.Kind == SchematicHandoffIdentityKind.NetBit &&
    i.InstancePath == "top/u1" && i.NetName == "leaf_in");
Check(child0.YosysNumericBitId == child1.YosysNumericBitId &&
    child0.YosysBitId == child1.YosysBitId &&
    child0.SelectionId != child1.SelectionId, "reused module bits have distinct instance-scoped IDs");

// A cell pin has a pin-bit ordinal, NEVER an HDL bit index, even if both
// copies of one Yosys numeric bit occur in the same multi-bit pin.
var repeatedJson = RepeatedPinFixture();
var repeatedModule = new YosysNetlistInspector().Parse(repeatedJson, "top").Modules.Single(m => m.IsTop);
var directionPort = repeatedModule.Ports.Single(p => p.Vector.Name == "A");
var indexedModule = repeatedModule with { Ports = [directionPort with { Vector = directionPort.Vector with { Offset = 7, Upto = true } }] };
var indexedLayout = SchematicConnectivityLayout.Build(indexedModule);
Check(indexedLayout.Endpoints[0].Label == "A[8]" && indexedLayout.Endpoints[1].Label == "A[7]" &&
      indexedLayout.Endpoints.Any(e => e.Label.Contains("repeated / A · Input · pin ordinal 0")) &&
      indexedLayout.Endpoints.Any(e => e.Label.Contains("repeated / A · Input · pin ordinal 1")),
    "HDL port offset/upto and pin ordinal remain distinct, including repeated bit IDs");
var repeated = adapter.Prepare(repeatedJson, Request(repeatedJson));
var repeatedA = repeated.Identities.Where(i =>
    i.Kind == SchematicHandoffIdentityKind.CellPinBit &&
    i.InstancePath == "top/repeated" && i.Name == "A")
    .OrderBy(i => i.PinBitOrdinal).ToArray();
Check(repeatedA.Length == 2 &&
    repeatedA[0].PinBitOrdinal == 0 && repeatedA[1].PinBitOrdinal == 1 &&
    repeatedA[0].HdlBitIndex is null && repeatedA[1].HdlBitIndex is null &&
    repeatedA[0].YosysNumericBitId == 2 && repeatedA[1].YosysNumericBitId == 2 &&
    repeatedA[0].SelectionId != repeatedA[1].SelectionId,
    "repeated pin connections retain separate ordinal and same real Yosys bit");
var pinProbe = await repeated.LookupAsync(repeated.NetlistDigest,
    repeatedA[0].SelectionId, default);
Check(pinProbe is { BitRange: null, NetName: null } &&
    pinProbe.InstancePath == "top/repeated",
    "cell pin ordinal is not falsely reported as HDL [0]");
var portProbeId = repeated.Identities.Single(i =>
    i.Kind == SchematicHandoffIdentityKind.PortBit &&
    i.InstancePath == "top" && i.Name == "A" && i.HdlBitIndex == 1).SelectionId;
var portProbe = await repeated.LookupAsync(repeated.NetlistDigest, portProbeId, default);
Check(portProbe is { BitRange: "[1]" }, "real HDL port indexes remain available");

// SHA-256 input hex case is accepted and canonicalized for same-request lookup.
var uppercaseRequest = Request(original) with
    { NetlistDigest = Hash(original).ToUpperInvariant() };
var uppercase = adapter.Prepare(original, uppercaseRequest);
Check(uppercase.Request.NetlistDigest == Hash(original) &&
    await uppercase.LookupAsync(uppercase.Request.NetlistDigest,
        uppercase.Identities[0].SelectionId, default) is not null &&
    await uppercase.LookupAsync(uppercaseRequest.NetlistDigest,
        uppercase.Identities[0].SelectionId, default) is not null,
    "accepted uppercase digest is normalized and usable in either lookup spelling");
// Offsets and upto invert the displayed HDL index, not Yosys bit identity.
var indexedJson = IndexedVectorFixture();
var indexed = adapter.Prepare(indexedJson, Request(indexedJson));
var indexedBits = indexed.Identities.Where(i =>
    i.Kind == SchematicHandoffIdentityKind.NetBit && i.NetName == "wide")
    .OrderBy(i => i.HdlBitIndex).ToArray();
Check(indexedBits.Length == 2 &&
    indexedBits[0].HdlBitIndex == 8 && indexedBits[0].YosysNumericBitId == 3 &&
    indexedBits[1].HdlBitIndex == 9 && indexedBits[1].YosysNumericBitId == 2,
    "upto offset maps exact reversed HDL index to unchanged Yosys bit ID");

// 4-state constant pins must not be invented numeric wires or HDL bit ranges.
var constantJson = ConstantPinFixture();
var constants = adapter.Prepare(constantJson, Request(constantJson));
var constantPin = constants.Identities.Single(i =>
    i.Kind == SchematicHandoffIdentityKind.CellPinBit && i.Name == "A");
Check(constantPin.Constant == "x" &&
    constantPin.YosysBitId == "module:top/const:x" &&
    constantPin.YosysNumericBitId is null && constantPin.HdlBitIndex is null &&
    constantPin.PinBitOrdinal == 0, "X constant retained without a fabricated wire identity");
var constantProbe = await constants.LookupAsync(constants.NetlistDigest,
    constantPin.SelectionId, default);
Check(constantProbe is { NetName: null, BitRange: null },
    "constant cell pin has no fabricated HDL/net cross-probe");

var sub = adapter.Prepare(original, Request(original, selected: "top/u0"));
Check(sub.Identities.Any(i => i.YosysModuleId == "module:leaf") &&
    sub.Identities.All(i => i.InstancePath.StartsWith("top/u0", StringComparison.Ordinal)) &&
    sub.Identities.Any(i => i.Kind == SchematicHandoffIdentityKind.NetBit &&
        i.YosysNumericBitId == 2 && i.YosysBitId == "module:leaf/bit:2"),
    "narrow hierarchy selection preserves local Yosys numeric bit IDs");
Reject(() => adapter.Prepare(original, Request(original, "top/does_not_exist")),
    "unknown hierarchy instance");
Reject(() => adapter.Prepare(original, Request(original, "top/../leaf")),
    "path traversal not a real instance");
var dotName = Fixture(dotSegment: true);
Reject(() => adapter.Prepare(dotName, Request(dotName)),
    "dot-dot instance name is not an admissible canonical hierarchy segment");
var tooLongPath = Fixture(longPath: true);
Reject(() => adapter.Prepare(tooLongPath, Request(tooLongPath)),
    "expanded hierarchy path exceeds hard length limit");
var hierarchyFanout = HierarchyFanoutFixture(512);
Reject(() => adapter.Prepare(hierarchyFanout, Request(hierarchyFanout)),
    "root plus 512 instances breaches the explicit 512-instance expansion budget");
Reject(() => adapter.Prepare(original, Request(original, maximum: 5)),
    "selection overflow is a refusal, not silent truncation");

var mutable = package.Identities as IList<SchematicHandoffIdentity>;
Check(mutable is not null, "exposes read-only list interface");
try
{
    mutable![0] = mutable[0];
    throw new Exception("Selection index must be immutable");
}
catch (NotSupportedException) { }
input[0] = (byte)'!';
using (var output = new MemoryStream())
{
    await package.CopyToAsync(output);
    Check(output.ToArray().SequenceEqual(original) && output.Length == package.JsonByteLength,
        "copy-only handoff retains digest-pinned original snapshot after caller mutation");
}
using (var inputOnly = new MemoryStream(original, writable: false))
{
    try { await package.CopyToAsync(inputOnly); throw new Exception("Writable stream required"); }
    catch (ArgumentException) { }
}

Reject(() => adapter.Prepare(original, new ExternalSchematicViewRequest(
    new string('0', 64), "top", "top", 12_000)), "wrong SHA-256");
Reject(() => adapter.Prepare(original, new ExternalSchematicViewRequest(
    "bad", "top", "top", 12_000)), "invalid SHA-256 shape");
Reject(() => adapter.Prepare(original, Request(original, maximum: 12_001)),
    "attempt to exceed hard selection limit");
var malformed = Encoding.UTF8.GetBytes("{\"modules\":");
Reject(() => adapter.Prepare(malformed, Request(malformed)), "malformed JSON");
var huge = new byte[BoundedYosysSchematicHandoff.MaximumJsonBytes + 1];
Reject(() => adapter.Prepare(huge, Request(huge)), "hard byte limit before parse");
var unknown = Fixture(unknownCell: true);
Reject(() => adapter.Prepare(unknown, Request(unknown)), "unknown Yosys cell is NOT guessed");
var unsafeName = Fixture(unsafeName: true);
Reject(() => adapter.Prepare(unsafeName, Request(unsafeName)), "SVG/HTML injection in display name");
var injectedCreator = Fixture(unsafeCreator: true);
Check(Encoding.UTF8.GetString(injectedCreator).Contains("\\u003C", StringComparison.OrdinalIgnoreCase),
    "System.Text.Json fixture actually encodes markup in a JSON string");
Reject(() => adapter.Prepare(injectedCreator, Request(injectedCreator)),
    "JSON-escaped SVG/onload metadata must be refused before handoff");
var bidiCreator = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(original)
    .Replace("Yosys EXT-02 fixture", "spoof\\u202Estatus", StringComparison.Ordinal));
Reject(() => adapter.Prepare(bidiCreator, Request(bidiCreator)),
    "bidi format control in untrusted metadata must be refused");
var loneSurrogate = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(original)
    .Replace("Yosys EXT-02 fixture", "Yosys \\uD800 fixture", StringComparison.Ordinal));
try
{
    _ = new YosysNetlistInspector().Parse(loneSurrogate);
    throw new Exception("EXT-02 malformed UTF-16 assertion FAILED: lone surrogate was accepted");
}
catch (UnsupportedYosysNetlistException ex)
{
    Check(ex.Message.StartsWith("Invalid UTF-16 text in Yosys JSON:", StringComparison.Ordinal),
        "escaped lone surrogate becomes a controlled Yosys netlist refusal");
}
Reject(() => adapter.Prepare(loneSurrogate, Request(loneSurrogate)),
    "malformed UTF-16 metadata must not escape the schematic handoff refusal path");
var svg = Encoding.UTF8.GetBytes(
    "<svg xmlns='http://www.w3.org/2000/svg' onload='alert(1)'><script>alert(2)</script></svg>");
Reject(() => adapter.Prepare(svg, Request(svg)), "external SVG/script is not an accepted input");
var forged = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(original)
    .Replace("\"creator\":", "\"VerifiedEvidence\":true,\"creator\":", StringComparison.Ordinal));
Reject(() => adapter.Prepare(forged, Request(forged)), "forged proof metadata");
var timeout = new CancellationTokenSource();
timeout.Cancel();
try
{
    _ = adapter.Prepare(original, Request(original), timeout.Token);
    throw new Exception("Cancelled prepare must not succeed");
}
catch (OperationCanceledException) { }

// Timed representative graph below the inspector's 2048-cell hard ceiling.
// Metrics are observations, not a portable SLA or simulated EDA tool PASS.
var large = LargeFixture(1200);
var before = GC.GetTotalAllocatedBytes(true);
var watch = Stopwatch.StartNew();
var largeResult = adapter.Prepare(large, Request(large));
watch.Stop();
var allocated = GC.GetTotalAllocatedBytes(true) - before;
Check(largeResult.Identities.Count >= 6000 &&
    largeResult.JsonByteLength == large.Length &&
    largeResult.Identities.Any(i => i.YosysNumericBitId == 3),
    "1200-cell graph represented without replacing numeric net identity");
Console.WriteLine("EXT02 graph measurement: cells=1200 json_bytes=" + large.Length +
    " identities=" + largeResult.Identities.Count +
    " elapsed_ms=" + watch.Elapsed.TotalMilliseconds.ToString("F2") +
    " allocated_bytes=" + allocated);
var overCount = LargeFixture(2049);
Reject(() => adapter.Prepare(overCount, Request(overCount)),
    "2049-cell graph exceeds inspector hard cell limit");

Console.WriteLine("EXT02 PASS: repeated pin ordinals, upto HDL index, X constant, multiple module instances, 512-instance refusal, alias/fan-out, immutable selections, canonical SHA-256, safe paths, hostile encoded JSON/SVG, malformed/huge input, unknown cell, proof forgery, bounded graph benchmark.");

var inspectionRoot = Directory.CreateTempSubdirectory("cw-yosys-inspection-path-");
var inspectionPath = Path.Combine(inspectionRoot.FullName, "netlist.json");
try
{
    await File.WriteAllBytesAsync(inspectionPath, original);
    var fileInspector = new YosysFileInspection();
    var captured = await fileInspector.LoadAsync(inspectionPath, "top");
    Check(await fileInspector.IsCurrentAsync(captured), "Normal local JSON remains readable");
    if (OperatingSystem.IsWindows())
    {
        try
        {
            await fileInspector.LoadAsync(inspectionPath + ":hidden", "top");
            throw new Exception("Alternate data stream accepted");
        }
        catch (ArgumentException) { Console.WriteLine("PASS Windows alternate data stream rejected before open"); }
    }
}
finally { File.Delete(inspectionPath); inspectionRoot.Delete(); }

var monitorRoot = Directory.CreateTempSubdirectory("cw-yosys-monitor-test-");
var monitorFile = Path.Combine(monitorRoot.FullName, "selected.sv");
var unrelatedFile = Path.Combine(monitorRoot.FullName, "unrelated.txt");
try
{
    await File.WriteAllTextAsync(monitorFile, "module top; endmodule\n");
    using (var monitor = await YosysObservationMonitor.StartAsync(monitorRoot.FullName, ["selected.sv"], _ => Task.CompletedTask))
    {
        await File.WriteAllTextAsync(unrelatedFile, "unrelated");
        await Task.Delay(200);
        Check(!monitor.Completion.IsCompleted, "Unselected file does not invalidate Yosys observation");
        await File.AppendAllTextAsync(monitorFile, "// changed\n");
        var completion = await monitor.Completion.WaitAsync(TimeSpan.FromSeconds(5));
        Check(completion.Kind == YosysObservationCompletionKind.Stale, "Selected source change invalidates Yosys observation");
    }
    using (var rootMonitor = await YosysObservationMonitor.StartAsync(monitorRoot.FullName, ["selected.sv"], _ => Task.CompletedTask))
    {
        var renamedRoot = monitorRoot.FullName + "-renamed";
        Directory.Move(monitorRoot.FullName, renamedRoot);
        try
        {
            var completion = await rootMonitor.Completion.WaitAsync(TimeSpan.FromSeconds(5));
            Check(completion.Kind == YosysObservationCompletionKind.Stale, "Renamed source root invalidates Yosys observation");
        }
        finally { Directory.Move(renamedRoot, monitorRoot.FullName); }
    }
    try
    {
        using var stale = await YosysObservationMonitor.StartAsync(monitorRoot.FullName, ["selected.sv"],
            _ => throw new InvalidDataException("STALE"));
        throw new Exception("Stale source accepted during watcher startup");
    }
    catch (InvalidDataException) { Console.WriteLine("PASS stale snapshot rejected while monitoring starts"); }
    using var cancelledMonitor = new CancellationTokenSource(); cancelledMonitor.Cancel();
    try
    {
        using var cancelled = await YosysObservationMonitor.StartAsync(monitorRoot.FullName, ["selected.sv"],
            _ => Task.CompletedTask, cancelledMonitor.Token);
        throw new Exception("Cancelled monitor startup accepted");
    }
    catch (OperationCanceledException) { Console.WriteLine("PASS cancelled watcher startup"); }
}
finally { File.Delete(monitorFile); File.Delete(unrelatedFile); monitorRoot.Delete(); }

if (args.Length != 0)
{
    if (args.Length != 1) throw new ArgumentException("Expected an absolute path to a real Yosys JSON file.");
    var inspector = new YosysFileInspection();
    var observed = await inspector.LoadAsync(args[0], "top");
    Check(observed.Snapshot.TopModule == "top" &&
        observed.Snapshot.Modules.Single(m => m.IsTop).Cells.Any(c => c.Type == "$and") &&
        await inspector.IsCurrentAsync(observed), "Real Yosys output is inspectable and current");
    var realLayout = SchematicConnectivityLayout.Build(observed.Snapshot.Modules.Single(m => m.IsTop));
    Check(realLayout.Rails.Select(x => x.NetId).Order().SequenceEqual(new[] { 2, 3, 4 }) &&
          realLayout.Endpoints.Count == 6, "real AND port and pin rails");
    var folder = Directory.CreateTempSubdirectory("cw-yosys-inspection-test-");
    var copy = Path.Combine(folder.FullName, "netlist.json");
    try
    {
        File.Copy(args[0], copy);
        var captured = await inspector.LoadAsync(copy, "top");
        await File.WriteAllTextAsync(copy, "{}");
        Check(!await inspector.IsCurrentAsync(captured), "Changed JSON must be reported stale");
        try { await inspector.LoadAsync(copy); throw new Exception("Invalid JSON accepted"); }
        catch (UnsupportedYosysNetlistException) { }
        await File.WriteAllBytesAsync(copy, new byte[4 * 1024 * 1024 + 1]);
        try { await inspector.LoadAsync(copy); throw new Exception("Oversized JSON accepted"); }
        catch (InvalidDataException) { }
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        try { await inspector.LoadAsync(args[0], cancellationToken: cancelled.Token);
            throw new Exception("Cancelled load succeeded"); }
        catch (OperationCanceledException) { }
        File.Delete(copy);
        try { await inspector.LoadAsync(copy); throw new Exception("Missing file accepted"); }
        catch (FileNotFoundException) { }
        Console.WriteLine("PASS real Yosys JSON file inspection, stale/malformed/oversize/cancel/missing");
    }
    finally
    {
        File.Delete(copy);
        folder.Delete();
    }
}
