using System.Security.Cryptography;
using System.Text.Json.Nodes;
using CircuitWeave.Studio.Integration;

if (args.Length is < 1 or > 3 || args.Any(p => !Path.IsPathFullyQualified(p))) throw new ArgumentException("Expected a sharded semantic manifest, optional legacy AddWord manifest, and optional compact semantic manifest.");
var original = Path.GetFullPath(args[0]); var originalRoot = Path.GetDirectoryName(original)!;
var temporary = Path.Combine(Path.GetTempPath(), "cwstudio-semantic-test-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(temporary);
var pointer = Path.Combine(temporary, "studio.project.json");
var manifestBytes = await File.ReadAllBytesAsync(original);
var manifest = JsonNode.Parse(manifestBytes)!.AsObject();
var artifacts = manifest["artifacts"]!.AsArray();
foreach (var item in artifacts)
{
    var relative = item!["relativePath"]!.GetValue<string>();
    if (Path.IsPathFullyQualified(relative) || relative.Split('/', '\\').Any(x => x is "" or "." or "..")) throw new InvalidDataException("Invalid fixture source path.");
    var source = Path.GetFullPath(Path.Combine(originalRoot, relative)); var target = Path.GetFullPath(Path.Combine(temporary, relative));
    if (!source.StartsWith(originalRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || !target.StartsWith(temporary + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Fixture path escaped root.");
    Directory.CreateDirectory(Path.GetDirectoryName(target)!); File.Copy(source, target);
}
await File.WriteAllBytesAsync(pointer, manifestBytes);
JsonNode Artifact(string id) => artifacts.Single(x => x!["id"]!.GetValue<string>() == id)!;
string ArtifactPath(JsonNode item) => Path.Combine(temporary, item["relativePath"]!.GetValue<string>());
static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
async Task Update(JsonNode item, byte[] bytes)
{
    await File.WriteAllBytesAsync(ArtifactPath(item), bytes);
    item["sha256"] = Hash(bytes); item["byteLength"] = bytes.Length;
}
async Task WritePointer() => await File.WriteAllTextAsync(pointer, manifest.ToJsonString());
static void Check(bool value, string message) { if (!value) throw new InvalidOperationException(message); }

var loader = new StudioWorkspaceLoader();
if (args.Length >= 2)
{
    var legacy = await loader.OpenAsync(args[1]);
    Check(legacy.Success && legacy.Value is { SemanticReplay: null } && legacy.Value.Graph.TopModuleId == "module:scalar_addw",
        "Legacy AddWord publication did not load without semantic replay.");
}
var valid = await loader.OpenAsync(pointer);
Check(valid.Success && valid.Value?.SemanticReplay is { Types: 2353, Members: 40818, Dependencies: 88824, ProvidesDependencies: true } && valid.Value.SourceDependencies is not null,
    "Complete semantic replay was not imported.");
if (args.Length == 3)
{
    var compact = await loader.OpenAsync(args[2]);
    Check(compact.Success && compact.Value?.SemanticReplay is { Types: 2353, Members: 40818, Dependencies: 88824, ProvidesDependencies: true } &&
          compact.Value.CapturedSourceTexts is not null && compact.Value.SourceDependencies is not null,
        "Compact replay and captured source texts did not load together.");
    var a = valid.Value!.SourceDependencies!; var b = compact.Value!.SourceDependencies!;
    Check(a.Count == b.Count && a.All(row => b.TryGetValue(row.Key, out var edges) && row.Value.SequenceEqual(edges)),
        "Compact replay changed an observed dependency identity or its ordering.");
    var origin = compact.Value.SourceMap!.Mappings.Single(m => m.GraphNodeId == "module:smt_two_candidate_projection").Source;
    Check(CapturedNodeSource.Excerpt(compact.Value, origin)?.Contains("PackBundleIntraCoreSmt", StringComparison.Ordinal) == true,
        "Captured source excerpt is unavailable in compact replay snapshot.");

    var compactOriginalRoot = Path.GetDirectoryName(Path.GetFullPath(args[2]))!;
    var compactFixture = Path.Combine(Path.GetTempPath(), "cwstudio-compact-test-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(compactFixture);
    var compactManifest = JsonNode.Parse(await File.ReadAllBytesAsync(args[2]))!.AsObject();
    foreach (var item in compactManifest["artifacts"]!.AsArray())
    {
        var relative = item!["relativePath"]!.GetValue<string>();
        if (Path.IsPathFullyQualified(relative) || relative.Split('/', '\\').Any(x => x is "" or "." or "..")) throw new InvalidDataException("Invalid compact fixture path.");
        var source = Path.GetFullPath(Path.Combine(compactOriginalRoot, relative)); var target = Path.GetFullPath(Path.Combine(compactFixture, relative));
        if (!source.StartsWith(compactOriginalRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || !target.StartsWith(compactFixture + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Compact fixture path escaped root.");
        Directory.CreateDirectory(Path.GetDirectoryName(target)!); File.Copy(source, target);
    }
    var compactArtifact = compactManifest["artifacts"]!.AsArray().Single(x => x!["id"]!.GetValue<string>() == "csc-compact-dependencies")!;
    var compactPath = Path.Combine(compactFixture, compactArtifact["relativePath"]!.GetValue<string>());
    var compactIndex = JsonNode.Parse(await File.ReadAllBytesAsync(compactPath))!.AsObject();
    var firstEdge = compactIndex["members"]![0]![3]![0]!.AsArray();
    firstEdge[0] = firstEdge[1]!.GetValue<int>(); // Valid string index, but not a supported edge kind.
    var invalidBytes = System.Text.Encoding.UTF8.GetBytes(compactIndex.ToJsonString());
    await File.WriteAllBytesAsync(compactPath, invalidBytes); compactArtifact["sha256"] = Hash(invalidBytes); compactArtifact["byteLength"] = invalidBytes.Length;
    var compactPointer = Path.Combine(compactFixture, "studio.project.json"); await File.WriteAllTextAsync(compactPointer, compactManifest.ToJsonString());
    var invalidCompact = await loader.OpenAsync(compactPointer);
    Check(!invalidCompact.Success && invalidCompact.Error!.Contains("Unknown compact replay edge kind", StringComparison.Ordinal),
        "Compact replay accepted a malformed edge after its artifact digest was updated.");
}

var indexArtifact = Artifact("csc-semantic-index"); var indexPath = ArtifactPath(indexArtifact);
var originalIndexBytes = await File.ReadAllBytesAsync(indexPath);
var index = JsonNode.Parse(originalIndexBytes)!.AsObject();
index["reportSha256"] = new string('0', 64);
await Update(indexArtifact, System.Text.Encoding.UTF8.GetBytes(index.ToJsonString())); await WritePointer();
var wrongReport = await loader.OpenAsync(pointer);
Check(!wrongReport.Success && wrongReport.Error!.Contains("identities differ", StringComparison.OrdinalIgnoreCase), "Mismatched semantic report was accepted.");

index = JsonNode.Parse(originalIndexBytes)!.AsObject();
JsonNode? selectedShard = null; JsonObject? shardDocument = null;
foreach (var entry in index["shards"]!.AsArray())
{
    var id = "csc-" + Path.GetFileNameWithoutExtension(entry!["file"]!.GetValue<string>());
    var candidate = JsonNode.Parse(await File.ReadAllBytesAsync(ArtifactPath(Artifact(id))))!.AsObject();
    if (candidate["types"]!.AsArray().Any(t => t!["members"]!.AsArray().Count > 0)) { selectedShard = entry; shardDocument = candidate; break; }
}
Check(selectedShard is not null && shardDocument is not null, "No semantic member available for negative test.");
var type = shardDocument!["types"]!.AsArray().First(t => t!["members"]!.AsArray().Count > 0)!;
type["members"]![0]!["id"] = "M:Invalid.Unrelated.Member";
var shardBytes = System.Text.Encoding.UTF8.GetBytes(shardDocument.ToJsonString());
var shardArtifact = Artifact("csc-" + Path.GetFileNameWithoutExtension(selectedShard!["file"]!.GetValue<string>()));
await Update(shardArtifact, shardBytes); selectedShard["sha256"] = Hash(shardBytes); selectedShard["length"] = shardBytes.Length;
await Update(indexArtifact, System.Text.Encoding.UTF8.GetBytes(index.ToJsonString())); await WritePointer();
var wrongMember = await loader.OpenAsync(pointer);
Check(!wrongMember.Success && wrongMember.Error!.Contains("Semantic member differs", StringComparison.OrdinalIgnoreCase), "Unrecognized semantic member was accepted.");
Console.WriteLine("PASS: semantic replay imported; mismatched report identity and unknown member refused.");
