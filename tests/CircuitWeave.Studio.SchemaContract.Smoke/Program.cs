using System.Text;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Model;

var checks = 0;
void Check(bool pass, string description)
{
    if (!pass) throw new InvalidOperationException("S01 schema smoke FAILED: " + description);
    checks++;
}

static string FindRepositoryRoot()
{
    var directory = new DirectoryInfo(AppContext.BaseDirectory);
    while (directory is not null)
    {
        if (File.Exists(Path.Combine(directory.FullName, "global.json")) &&
            Directory.Exists(Path.Combine(directory.FullName, "schemas")))
            return directory.FullName;
        directory = directory.Parent;
    }
    throw new DirectoryNotFoundException("Cannot locate repository root.");
}

var repo = FindRepositoryRoot();
var scratch = Path.Combine(Path.GetTempPath(), "cwstudio-s01-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(scratch);
var projectReader = new JsonStudioProjectReader();
var graphReader = new JsonStudioGraphReader();

const string simpleGraph = """
    {"schemaVersion":"cwstudio.graph/v1","snapshotId":"smoke","topModuleId":"top","title":"Smoke","nodes":[{"id":"top","displayName":"top","kind":"module"}],"edges":[]}
    """;
const string simpleProject = """
    {"schemaVersion":"cwstudio.project/v1","projectId":"smoke","title":"Smoke","artifacts":[{"id":"graph","kind":"hardwareIr","relativePath":"graph.json"}],"defaultGraphArtifactId":"graph"}
    """;

try
{
    async Task<StudioLoadResult<StudioGraphSnapshot>> Graph(string json)
    {
        var path = Path.Combine(scratch, "graph.json");
        await File.WriteAllTextAsync(path, json, new UTF8Encoding(false));
        return await graphReader.ReadAsync(path);
    }
    async Task<StudioLoadResult<StudioProjectManifest>> Project(string json)
    {
        var path = Path.Combine(scratch, "studio.project.json");
        await File.WriteAllTextAsync(path, json, new UTF8Encoding(false));
        return await projectReader.ReadAsync(path);
    }
    async Task RejectGraph(string json, string reason)
    {
        var result = await Graph(json);
        Check(!result.Success && result.Value is null && !string.IsNullOrWhiteSpace(result.Error),
            "reject graph " + reason);
    }
    async Task RejectProject(string json, string reason)
    {
        var result = await Project(json);
        Check(!result.Success && result.Value is null && !string.IsNullOrWhiteSpace(result.Error),
            "reject project " + reason);
    }

    var validGraph = await Graph(simpleGraph);
    Check(validGraph.Success && validGraph.Value?.TopModuleId == "top", "minimal graph");
    var validProject = await Project(simpleProject);
    Check(validProject.Success && validProject.Value?.Artifacts.Count == 1, "minimal project");

    var sampleDir = Path.Combine(repo, "samples", "HybridCPU");
    var sampleProject = await projectReader.ReadAsync(Path.Combine(sampleDir, "studio.project.json"));
    var sampleGraph = await graphReader.ReadAsync(
        Path.Combine(sampleDir, "hybridcpu.concept.graph.json"));
    Check(sampleProject.Success &&
        sampleProject.Value!.Artifacts.Any(a => a.Kind == StudioArtifactKind.SystemVerilog) &&
        sampleProject.Value.Artifacts.Any(a => a.Kind == StudioArtifactKind.CapturedSources) &&
        sampleProject.Value.Artifacts.Any(a => a.Kind == StudioArtifactKind.SourceInventory),
        "current publisher-style project includes the typed RTL and captured-source artifact kinds");
    Check(sampleGraph.Success && sampleGraph.Value!.Nodes.Count == 13, "conceptual graph sample");
    Check((await Project(JsonSerializer.Serialize(sampleProject.Value, StudioJson.Options))).Success,
        "sample project roundtrip");
    Check((await Graph(JsonSerializer.Serialize(sampleGraph.Value, StudioJson.Options))).Success,
        "sample graph roundtrip");

    // Deterministic 1,000-node fixture; no fabricated RTL, Golden, or verification evidence.
    var fixture = HybridCpuDemoSnapshot.Create();
    var nodes = fixture.Nodes.ToList();
    var edges = fixture.Edges.ToList();
    for (var index = nodes.Count; index < 1000; index++)
    {
        var id = "op-" + index.ToString("D4");
        nodes.Add(new StudioGraphNode(id, "Operation " + index,
            StudioGraphNodeKind.Operation, "hybridcpu", "32",
            Properties: new Dictionary<string, string> { ["source"] = "fixture" }));
        edges.Add(new StudioGraphEdge("data-" + id, "hybridcpu", id, StudioGraphEdgeKind.Data));
    }
    fixture = fixture with { SnapshotId = "fixture-1000", Nodes = nodes, Edges = edges };
    var fixtureLoaded = await Graph(JsonSerializer.Serialize(fixture, StudioJson.Options));
    Check(fixtureLoaded.Success && fixtureLoaded.Value?.Nodes.Count == 1000 &&
        fixtureLoaded.Value.Edges.Count == edges.Count, "1000-node DTO/JSON roundtrip");

    // Ensure JSON Schema Draft 2020-12 and typed enums agree with the wire contract.
    foreach (var (schemaName, version, sample) in new[] {
        ("project.v1.schema.json", StudioContractVersions.Project, "artifacts"),
        ("graph.v1.schema.json", StudioContractVersions.Graph, "nodes") })
    {
        using var schema = JsonDocument.Parse(
            await File.ReadAllBytesAsync(Path.Combine(repo, "schemas", schemaName)));
        var root = schema.RootElement;
        Check(root.GetProperty("$schema").GetString() ==
            "https://json-schema.org/draft/2020-12/schema", schemaName + " draft");
        Check(root.GetProperty("additionalProperties").GetBoolean() == false &&
            root.GetProperty("properties").GetProperty("schemaVersion").GetProperty("const")
                .GetString() == version, schemaName + " strict version");
        Check(root.GetProperty("required").EnumerateArray().Any(x =>
            x.GetString() == sample), schemaName + " required collection");
        var item = root.GetProperty("properties").GetProperty(sample).GetProperty("items");
        Check(!item.GetProperty("additionalProperties").GetBoolean(), schemaName + " strict items");
    }

    using (var schema = JsonDocument.Parse(await File.ReadAllBytesAsync(
        Path.Combine(repo, "schemas", "graph.v1.schema.json"))))
    {
        var root = schema.RootElement;
        var node = root.GetProperty("properties").GetProperty("nodes").GetProperty("items");
        var source = node.GetProperty("properties").GetProperty("source");
        var provenance = root.GetProperty("properties").GetProperty("provenance");
        Check(!source.GetProperty("additionalProperties").GetBoolean() &&
            !provenance.GetProperty("additionalProperties").GetBoolean(),
            "nested source and provenance are closed");
        var values = node.GetProperty("properties").GetProperty("kind")
            .GetProperty("enum").EnumerateArray().Select(x => x.GetString()).ToArray();
        Check(values.Contains("inputPort") && !values.Contains("InputPort"),
            "exact enum names in schema");
    }

    // Exhaustive DTO-vs-Draft-2020-12 field and wire-enum inventories.
    // These catch drift that the original small schema-spot-checks missed.
    static string[] WireNames(Type dto) =>
        dto.GetProperties(System.Reflection.BindingFlags.Instance |
                          System.Reflection.BindingFlags.Public)
            .Select(p => JsonNamingPolicy.CamelCase.ConvertName(p.Name))
            .OrderBy(x => x, StringComparer.Ordinal).ToArray();
    void SchemaFields(JsonElement schema, Type dto, string[] required, string name)
    {
        var actual = schema.GetProperty("properties").EnumerateObject()
            .Select(p => p.Name).OrderBy(x => x, StringComparer.Ordinal).ToArray();
        Check(actual.SequenceEqual(WireNames(dto)),
            name + " schema fields exactly match DTO fields");
        var requiredNames = schema.GetProperty("required").EnumerateArray()
            .Select(x => x.GetString()!).OrderBy(x => x, StringComparer.Ordinal).ToArray();
        Check(requiredNames.SequenceEqual(
            required.OrderBy(x => x, StringComparer.Ordinal)),
            name + " required vs optional fields");
        Check(schema.GetProperty("additionalProperties").GetBoolean() == false,
            name + " disallows unknown fields");
    }
    void SchemaEnum(JsonElement field, Type enumType, string name)
    {
        var actual = field.GetProperty("enum").EnumerateArray()
            .Select(x => x.GetString()!).OrderBy(x => x, StringComparer.Ordinal).ToArray();
        var expected = Enum.GetNames(enumType)
            .Select(JsonNamingPolicy.CamelCase.ConvertName)
            .OrderBy(x => x, StringComparer.Ordinal).ToArray();
        Check(actual.SequenceEqual(expected), name + " exactly matches enum wire casing");
        Check(field.GetProperty("type").GetString() == "string",
            name + " excludes integer enum values");
    }
    using (var projectSpec = JsonDocument.Parse(
        await File.ReadAllBytesAsync(Path.Combine(repo, "schemas", "project.v1.schema.json"))))
    {
        var project = projectSpec.RootElement;
        var artifact = project.GetProperty("properties").GetProperty("artifacts")
            .GetProperty("items");
        SchemaFields(project, typeof(StudioProjectManifest),
            ["schemaVersion", "projectId", "title", "artifacts"], "project");
        SchemaFields(artifact, typeof(StudioArtifactReference),
            ["id", "kind", "relativePath"], "artifact");
        SchemaEnum(artifact.GetProperty("properties").GetProperty("kind"),
            typeof(StudioArtifactKind), "artifact kind");
        var projectKinds = artifact.GetProperty("properties").GetProperty("kind")
            .GetProperty("enum").EnumerateArray().Select(x => x.GetString()!)
            .ToHashSet(StringComparer.Ordinal);
        Check(sampleProject.Value!.Artifacts.All(item => projectKinds.Contains(
            JsonNamingPolicy.CamelCase.ConvertName(item.Kind.ToString()))),
            "current publisher-style sample artifact kinds are all admitted by project schema");
        Check(artifact.GetProperty("properties").GetProperty("byteLength")
            .GetProperty("maximum").GetInt64() == long.MaxValue,
            "JSON Schema byteLength is bounded by .NET Int64.MaxValue");
    }
    using (var graphSpec = JsonDocument.Parse(
        await File.ReadAllBytesAsync(Path.Combine(repo, "schemas", "graph.v1.schema.json"))))
    {
        var graphSchema = graphSpec.RootElement;
        var node = graphSchema.GetProperty("properties").GetProperty("nodes")
            .GetProperty("items");
        var edge = graphSchema.GetProperty("properties").GetProperty("edges")
            .GetProperty("items");
        var source = node.GetProperty("properties").GetProperty("source");
        var provenance = graphSchema.GetProperty("properties").GetProperty("provenance");
        SchemaFields(graphSchema, typeof(StudioGraphSnapshot),
            ["schemaVersion", "snapshotId", "topModuleId", "title", "nodes", "edges"],
            "graph");
        SchemaFields(node, typeof(StudioGraphNode), ["id", "displayName", "kind"], "node");
        SchemaFields(edge, typeof(StudioGraphEdge), ["id", "fromId", "toId", "kind"], "edge");
        SchemaFields(source, typeof(StudioSourceLocation),
            ["repository", "commit", "relativePath"], "source location");
        // Provenance keys are nullable and optional in wire v1.
        var actual = provenance.GetProperty("properties").EnumerateObject()
            .Select(p => p.Name).OrderBy(x => x, StringComparer.Ordinal).ToArray();
        Check(actual.SequenceEqual(WireNames(typeof(StudioProvenance))),
            "provenance schema fields exactly match DTO");
        Check(!provenance.TryGetProperty("required", out _),
            "provenance remains optional/additive in wire v1");
        SchemaEnum(graphSchema.GetProperty("properties").GetProperty("trust"),
            typeof(StudioDocumentTrust), "graph trust");
        SchemaEnum(node.GetProperty("properties").GetProperty("kind"),
            typeof(StudioGraphNodeKind), "graph node kind");
        SchemaEnum(edge.GetProperty("properties").GetProperty("kind"),
            typeof(StudioGraphEdgeKind), "graph edge kind");
    }

    // Duplicate decoded keys are rejected at any nesting level.
    await RejectGraph(simpleGraph.Replace("\"snapshotId\":\"smoke\"",
        "\"snapshotId\":\"smoke\",\"snapshotId\":\"forged\""), "duplicate root key");
    await RejectGraph(simpleGraph.Replace("\"id\":\"top\"",
        "\"id\":\"top\",\"\\u0069d\":\"shadow\""), "escaped duplicate node key");
    await RejectGraph(simpleGraph.Replace("\"nodes\":[",
        "\"nodes\":[{"), "malformed array");
    await RejectGraph(simpleGraph.Replace("\"displayName\":\"top\"",
        "\"displayName\":\"top\",\"other\":1"), "unknown node field");
    await RejectGraph(simpleGraph.Replace("\"title\":\"Smoke\"",
        "\"title\":\"Smoke\",\"other\":1"), "unknown root field");
    await RejectGraph(simpleGraph.Replace("\"kind\":\"module\"",
        "\"kind\":\"Module\""), "incorrect enum casing");
    await RejectGraph(simpleGraph.Replace("\"kind\":\"module\"",
        "\"kind\":3"), "numeric enum");
    await RejectGraph(simpleGraph.Replace("\"kind\":\"module\"",
        "\"kind\":\"otherKind\""), "unknown enum");
    await RejectGraph(simpleGraph.Replace("\"schemaVersion\":\"cwstudio.graph/v1\"",
        "\"schemaVersion\":\"cwstudio.graph/v2\""), "unknown schemaVersion");
    await RejectGraph(simpleGraph.Replace("\"title\":\"Smoke\"",
        "\"title\":NaN"), "NaN");
    await RejectGraph(simpleGraph.Replace("\"id\":\"top\"",
        "\"id\":\"\\u0000top\""), "embedded NUL");
    await RejectGraph(simpleGraph.Replace("\"title\":\"Smoke\"",
        "\"title\":\"\\uD800\""), "invalid surrogate");
    await RejectGraph(simpleGraph.Replace("\"nodes\":[",
        "\"nodes\":[null,"), "null node");
    await RejectGraph(simpleGraph.Replace("\"topModuleId\":\"top\"",
        "\"topModuleId\":\"missing\""), "missing top module");
    await RejectGraph(simpleGraph.Replace("\"kind\":\"module\"",
        "\"kind\":\"inputPort\""), "top module must have module kind");
    await RejectGraph(simpleGraph.Replace("\"edges\":[]",
        "\"edges\":[{\"id\":\"edge\",\"fromId\":\"top\",\"toId\":\"absent\",\"kind\":\"data\"}]"),
        "dangling edge");
    await RejectGraph(simpleGraph.Replace("\"nodes\":[",
        "\"nodes\":[{\"id\":\"top\",\"displayName\":\"duplicate\",\"kind\":\"module\"},"),
        "duplicate node identifier");
    await RejectGraph(simpleGraph.Replace("\"displayName\":\"top\"",
        "\"displayName\":\"top\",\"moduleId\":\"absent\""), "invalid module ownership");
    await RejectGraph(simpleGraph.Replace("\"displayName\":\"top\"",
        "\"displayName\":\"top\",\"width\":\"0\""), "zero-width literal");
    await RejectGraph(simpleGraph.Replace("\"displayName\":\"top\"",
        "\"displayName\":\"top\",\"width\":\"-1\""), "negative-width literal");

    var forged = simpleGraph.Replace("\"edges\":[]",
        "\"edges\":[],\"trust\":\"verifiedEvidence\",\"provenance\":{\"verificationDigest\":\"" +
        new string('a', 64) + "\"}");
    await RejectGraph(forged, "self-declared VerifiedEvidence despite matching-shaped digest");
    await RejectGraph(forged.Replace("verifiedEvidence", "provenanceValidated"),
        "self-declared provenance admission");
    await RejectGraph(simpleGraph.Replace("\"edges\":[]",
        "\"edges\":[],\"trust\":\"Passed\""), "invalid trust status");
    await RejectGraph(simpleGraph.Replace("\"edges\":[]",
        "\"edges\":[],\"trust\":4"), "integer trust status");
    await RejectGraph(simpleGraph.Replace("\"edges\":[]",
        "\"edges\":[],\"provenance\":{\"verificationDigest\":\"a\",\"unknown\":\"x\"}"),
        "unknown provenance field");
    await RejectGraph(simpleGraph.Replace("\"edges\":[]",
        "\"edges\":[],\"nodes2\":[]"), "unknown graph collection");

    // One million array entries: bounded scan/shape rejects without partial graph.
    var million = simpleGraph.Replace(
        "\"nodes\":[{\"id\":\"top\",\"displayName\":\"top\",\"kind\":\"module\"}]",
        "\"nodes\":[" + string.Join(",", Enumerable.Repeat("null", 1_000_000)) + "]");
    await RejectGraph(million, "1e6 nodes");

    await RejectProject(simpleProject.Replace("\"kind\":\"hardwareIr\"",
        "\"kind\":\"HardwareIr\""), "project enum casing");
    await RejectProject(simpleProject.Replace("\"kind\":\"hardwareIr\"",
        "\"kind\":0"), "numeric project enum");
    await RejectProject(simpleProject.Replace("\"schemaVersion\":\"cwstudio.project/v1\"",
        "\"schemaVersion\":\"cwstudio.project/v2\""), "project version");
    await RejectProject(simpleProject.Replace("\"relativePath\":\"graph.json\"",
        "\"relativePath\":\"../outside.json\""), "traversal");
    await RejectProject(simpleProject.Replace("\"relativePath\":\"graph.json\"",
        "\"relativePath\":\"/etc/passwd\""), "absolute path");
    await RejectProject(simpleProject.Replace("\"id\":\"graph\"",
        "\"id\":\"graph\",\"\\u0069d\":\"other\""), "escaped duplicate artifact key");
    await RejectProject(simpleProject.Replace("\"relativePath\":\"graph.json\"",
        "\"relativePath\":\"graph.json\",\"byteLength\":9223372036854775808"),
        "int64 overflow");
    await RejectProject(simpleProject.Replace("\"relativePath\":\"graph.json\"",
        "\"relativePath\":\"snapshots/ab/graph.json\""), "immutable snapshot without digest");
    await RejectProject(simpleProject.Replace("\"defaultGraphArtifactId\":\"graph\"",
        "\"defaultGraphArtifactId\":\"missing\""), "dangling default artifact");


    await RejectGraph(simpleGraph.Replace("\"edges\":[]",
        "\"edges\":[{\"id\":\"e\",\"fromId\":\"top\",\"toId\":\"top\",\"kind\":\"instantiates\"}]"),
        "self-instantiation");
    await RejectGraph(simpleGraph.Replace("\"edges\":[]",
        "\"edges\":[{\"id\":\"e\",\"fromId\":\"top\",\"toId\":\"top\",\"kind\":\"data\"},{\"id\":\"e\",\"fromId\":\"top\",\"toId\":\"top\",\"kind\":\"data\"}]"),
        "duplicate edge identifier");
    await RejectProject(simpleProject.Replace("\"artifacts\":[",
        "\"artifacts\":[{\"id\":\"graph\",\"kind\":\"hardwareIr\",\"relativePath\":\"other.json\"},"),
        "duplicate artifact ID");
    var deep = new string('[', StudioJson.MaxDepth + 1) + "null" +
        new string(']', StudioJson.MaxDepth + 1);
    await RejectGraph(deep, "nesting depth");
    await RejectProject(simpleProject.Replace("\"relativePath\":\"graph.json\"",
        "\"relativePath\":\"graph.json\",\"extra\":\"unexpected\""), "unknown artifact member");

    // S01 follow-up audit: the reader must share S02's OS-independent lexical
    // path policy and refuse otherwise unusable paths before manifest admission.
    foreach (var (unsafePath, description) in new[]
    {
        ("CON.txt", "Windows device name"),
        ("aux/config.json", "device name directory"),
        ("data/COM1.log", "COM-port device alias"),
        ("data/report. ", "trailing dot or whitespace"),
        ("data/a?.json", "platform-dependent wildcard path"),
        ("data/" + new string('a', 256), "oversized path segment"),
        ("snapshots/ab/graph.json", "non-digest snapshot directory")
    })
        await RejectProject(simpleProject.Replace("graph.json", unsafePath),
            "unsafe path: " + description);

    // Bidirectional Unicode controls can visually spoof labels, source names,
    // or references even when the surrounding JSON is otherwise well formed.
    await RejectGraph(simpleGraph.Replace("Smoke", "\\u202Eekoms"),
        "bidirectional text override");
    await RejectProject(simpleProject.Replace("Smoke", "\\u2066hidden"),
        "bidi isolate in project title");

    // In-memory snapshots also originate in untrusted HWIR adapters, so they
    // must observe the same label and provenance hygiene as JSON readers.
    var basic = new StudioGraphSnapshot(StudioContractVersions.Graph,
        "audit", "top", "Audit",
        [new StudioGraphNode("top", "top", StudioGraphNodeKind.Module)],
        Array.Empty<StudioGraphEdge>());

    var unsafeNode = basic with { Nodes =
        [new StudioGraphNode("top", "bad\u0000label", StudioGraphNodeKind.Module)] };
    Check(StudioSnapshotValidator.Validate(unsafeNode).Count > 0,
        "reject control character in adapter-generated label");
    Check(StudioSnapshotValidator.Validate(basic with { Nodes =
        [new StudioGraphNode("top", "bad\uD800name", StudioGraphNodeKind.Module)]
    }).Count > 0, "reject unpaired surrogate in in-memory label");
    Check(StudioSnapshotValidator.Validate(basic with { Nodes =
        [new StudioGraphNode("top", "valid \U0001F680", StudioGraphNodeKind.Module)]
    }).Count == 0, "preserve valid supplementary Unicode character");
    Check(StudioSnapshotValidator.Validate(basic with { Notice = "bad\u202Enotice" }).Count > 0,
        "reject bidi control in adapter-generated notice");
    Check(StudioSnapshotValidator.Validate(basic with {
        Provenance = new StudioProvenance(null, null, null, null, null, "bad\u0000digest")
    }).Count > 0, "reject malformed in-memory provenance");
    Check(StudioSnapshotValidator.Validate(basic with { Nodes =
        [new StudioGraphNode("top", "top", StudioGraphNodeKind.Module,
            Properties: new Dictionary<string, string> { ["malicious"] = "evil\u0000property" })]
    }).Count > 0, "reject unsafe in-memory property value");
    Check(StudioSnapshotValidator.Validate(basic with { Edges =
        [new StudioGraphEdge("edge", "top", "top", StudioGraphEdgeKind.Data, "bad\u0000label")]
    }).Count > 0, "reject unsafe in-memory edge label");
    Check(StudioSnapshotValidator.Validate(basic with { Nodes =
        [new StudioGraphNode("top", "top", StudioGraphNodeKind.Module,
            Source: new StudioSourceLocation("repo", "rev", "path.cs",
                Symbol: "bad\u202Esource"))]
    }).Count > 0, "reject spoofed source metadata");

    // Top must be a root, ownership must be unambiguous and cycle-free.
    var ownedTop = basic with { Nodes =
        [new StudioGraphNode("top", "top", StudioGraphNodeKind.Module, "other"),
         new StudioGraphNode("other", "other", StudioGraphNodeKind.Module)] };
    Check(StudioSnapshotValidator.Validate(ownedTop).Count > 0,
        "top module cannot be nested");

    var cyclic = basic with { Nodes =
        [new StudioGraphNode("top", "top", StudioGraphNodeKind.Module),
         new StudioGraphNode("a", "a", StudioGraphNodeKind.Module, "b"),
         new StudioGraphNode("b", "b", StudioGraphNodeKind.Module, "a")] };
    Check(StudioSnapshotValidator.Validate(cyclic).Any(e =>
        e.Contains("Cyclic", StringComparison.Ordinal)), "cyclic module ownership");
    await RejectGraph(JsonSerializer.Serialize(cyclic, StudioJson.Options),
        "JSON cyclic module ownership must not yield a partial graph");

    var ambiguous = basic with { Nodes =
        [new StudioGraphNode("top", "top", StudioGraphNodeKind.Module),
         new StudioGraphNode("m", "m", StudioGraphNodeKind.Module),
         new StudioGraphNode("module:m", "second m", StudioGraphNodeKind.Module),
         new StudioGraphNode("leaf", "leaf", StudioGraphNodeKind.Instance, "m")] };
    Check(StudioSnapshotValidator.Validate(ambiguous).Any(e =>
        e.Contains("Ambiguous", StringComparison.Ordinal)), "ambiguous HWIR module alias");
    await RejectGraph(JsonSerializer.Serialize(ambiguous, StudioJson.Options),
        "ambiguous module alias cannot be imported as a valid graph");

    // Cancellation is effective during CPU-bound preflight and semantics, not
    // only during asynchronous file reads.
    using (var cancelled = new CancellationTokenSource())
    {
        cancelled.Cancel();
        var threw = false;
        try {
            StudioJson.DeserializeStrict<StudioGraphSnapshot>(
                Encoding.UTF8.GetBytes(simpleGraph), cancelled.Token);
        }
        catch (OperationCanceledException) { threw = true; }
        Check(threw, "pre-cancelled strict JSON admission");
        threw = false;
        try { await graphReader.ReadAsync(Path.Combine(scratch, "graph.json"), cancelled.Token); }
        catch (OperationCanceledException) { threw = true; }
        Check(threw, "cancelled graph reader propagates cancellation");
    }

    var invalidBytes = Encoding.UTF8.GetBytes(simpleGraph);
    invalidBytes[Array.IndexOf(invalidBytes, (byte)'S')] = 0xFF;
    var badBytes = Path.Combine(scratch, "bad-utf8.json");
    await File.WriteAllBytesAsync(badBytes, invalidBytes);
    var invalidUtf8 = await graphReader.ReadAsync(badBytes);
    Check(!invalidUtf8.Success && invalidUtf8.Value is null, "invalid UTF-8 bytes");
    Check(StudioSnapshotValidator.Validate(fixture with {
        Trust = StudioDocumentTrust.VerifiedEvidence,
        Provenance = new StudioProvenance(null, null, null, null, null, new string('a', 64))
    }).Count > 0, "in-memory forged hardware proof blocked");
    Check(StudioSnapshotValidator.Validate(fixture).Count == 0, "in-memory fixture admitted structurally");

    Console.WriteLine($"S01 SchemaContract smoke PASS ({checks} assertions); hardware proof NOT RUN.");
}
finally
{
    Directory.Delete(scratch, recursive: true);
}
