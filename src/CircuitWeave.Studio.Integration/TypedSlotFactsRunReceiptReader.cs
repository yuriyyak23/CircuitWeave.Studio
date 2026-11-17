using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Integration;

/// <summary>A bounded, producer-reported typed-slot run summary; it is not verification evidence.</summary>
public sealed record StudioTypedSlotFactsRunReceipt(
    string ReceiptSha256, string Status, int ComparedVectors, int Errors, string Scope, string Qualification);

/// <summary>
/// Reads the surveyed typed-slot publication's small receipt. Path, command, source and tool-version
/// strings are deliberately ignored; output pins must match this accepted manifest snapshot.
/// </summary>
public sealed class TypedSlotFactsRunReceiptReader
{
    public const string SupportedProjectId = "hybridcpu-typed-slot-facts";
    public const string ReceiptArtifactId = "typed-slot-run-receipt";
    private const string Snapshot = "cebda90347621942b41be7aa00ebca74d6e5c4d83c92689b57afdf3269ef8ebb";
    private const string Schema = "circuitweave.typed-slot-facts-rtl-run/v1";
    private const int MaxReceiptBytes = 8 * 1024;
    private const int ComparedVectors = 12_002;
    private const string Scope = "Combinational source-bounded projection of typed slot bundle facts. Occupied/class/HardPinned facts are inputs; no lane allocation, admission, HardPinned lane-6 legality, state, clock/reset/stall/replay, scheduler, or CPU equivalence is claimed.";
    private const string Qualification = "UNQUALIFIED; StructuralOnly; Formal NotRun. Producer-reported simulation receipt only; no C#-to-HWIR/RTL or Golden equivalence or proof.";

    private sealed record Pin(StudioArtifactKind Kind, string File, long Size, string Sha256);
    private static readonly IReadOnlyDictionary<string, Pin> Profile = new Dictionary<string, Pin>(StringComparer.Ordinal)
    {
        ["captured-sources"] = new(StudioArtifactKind.CapturedSources, "captured-sources.json", 14632278, "ccdf6a0675bad8f0269f076d1ebf53111ce761c1eab898a748102974af6e1935"),
        ["dot"] = new(StudioArtifactKind.DotGraph, "graph.dot", 157619, "21868b82867884f3350ab4934ba837061e45b3476908631a6fcd337743c721c1"),
        ["hierarchy-mlir"] = new(StudioArtifactKind.Mlir, "hierarchy.mlir", 34680, "490d7e7aa2159b56f69469cd3b5ef3ece44c672b2ff9e239b29795e88402bd0e"),
        ["hwir"] = new(StudioArtifactKind.HardwareIr, "hwir-preview.json", 338102, "62cf6f46d4432a48b8749909ed20ee435576592c0bd6ed16f3c7302252d198dc"),
        ["source-dependencies"] = new(StudioArtifactKind.SourceDependencies, "source-dependencies.json", 7596695, "9d27e536529b20b8e259ed690e3be03be7a5b81470b2e435d56ff3fa7d42e967"),
        ["source-inventory"] = new(StudioArtifactKind.SourceInventory, "source-inventory.json", 32914551, "4bf80daa9562db2d40000a869130815801987b44f3c64323b8b2718d08e2b4cb"),
        ["source-map"] = new(StudioArtifactKind.SourceMap, "source-map.json", 241778, "fa463e4463b962ef87edc3148fa9e335dae0de57b3af0420b91687933d97bfa3"),
        ["typed-slot-candidate"] = new(StudioArtifactKind.CandidateRunProvenance, "typed-slot-candidate.json", 655, "31ac2739217d165c212ddacee5e51eac7587525a2089ba14b89eb3e3583c5acc"),
        ["typed-slot-oracle-vectors"] = new(StudioArtifactKind.CandidateRunProvenance, "typed-slot-oracle-vectors.txt", 999688, "0b6621e7192cd7ef535cd1b7e3b0dd7c42f14aa31276814ab529863450cac087"),
        ["typed-slot-rtl"] = new(StudioArtifactKind.SystemVerilog, "typed-slot.sv", 16805, "b1e24a0a00d5768118f739d2767f8cdd213b762ff642d9330b7accbe58ebb046"),
        [ReceiptArtifactId] = new(StudioArtifactKind.CandidateRunProvenance, "typed-slot-run-receipt.json", 5176, "2e44971c60688aa686ed4fb0f21f762e51fdfec4fe72ddf887720682fedc994c"),
        ["typed-slot-simulation-log"] = new(StudioArtifactKind.CandidateRunProvenance, "typed-slot-simulation.log", 166, "595c1e5ede694fb2248e7cef1cf73c44c88e673d60499a2515c89714294b4803"),
        ["typed-slot-testbench"] = new(StudioArtifactKind.CandidateRunProvenance, "typed-slot-testbench.sv", 12644247, "aa16195c92112f9d2f8be81fa58143f5531bf6b1eb8a26f9c2f5883f22a95aee")
    };

    private static readonly IReadOnlyDictionary<string, string> OutputArtifacts =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["typed-slot.mlir"] = "hierarchy-mlir",
            ["typed-slot.sv"] = "typed-slot-rtl",
            ["oracle-vectors.txt"] = "typed-slot-oracle-vectors",
            ["tb.sv"] = "typed-slot-testbench",
            ["simulation.log"] = "typed-slot-simulation-log"
        };

    public StudioTypedSlotFactsRunReceipt Read(StudioProjectManifest project,
        IReadOnlyList<StudioArtifactInspection> inspections, ReadOnlyMemory<byte> receiptBytes,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(inspections);
        cancellationToken.ThrowIfCancellationRequested();
        if (project.ProjectId != SupportedProjectId || project.SchemaVersion != StudioContractVersions.Project ||
            project.DefaultGraphArtifactId != "hwir" || project.Artifacts.Count != Profile.Count ||
            !project.Artifacts.Select(a => a.Id).ToHashSet(StringComparer.Ordinal).SetEquals(Profile.Keys))
            throw new InvalidDataException("Unsupported typed-slot facts manifest profile.");

        foreach (StudioArtifactReference artifact in project.Artifacts)
        {
            if (!Profile.TryGetValue(artifact.Id, out Pin? pin) || artifact.Kind != pin.Kind ||
                artifact.ByteLength != pin.Size || artifact.RelativePath.Replace('\\', '/') !=
                    "snapshots/" + Snapshot + "/" + pin.File || !Same(artifact.Sha256, pin.Sha256))
                throw new InvalidDataException("Typed-slot facts artifact profile mismatch.");
        }
        if (project.Artifacts.Count != inspections.Count ||
            inspections.Any(i => !project.Artifacts.Contains(i.Artifact)) ||
            inspections.Select(i => i.Artifact.Id).Distinct(StringComparer.Ordinal).Count() != inspections.Count)
            throw new InvalidDataException("Typed-slot facts inspections are not a unique manifest projection.");

        StudioArtifactInspection[] receiptRows = inspections.Where(i => i.Artifact.Id == ReceiptArtifactId).ToArray();
        if (receiptBytes.Length is 0 or > MaxReceiptBytes || receiptRows.Length != 1 ||
            !receiptRows[0].HasDeclaredDigest || receiptRows[0].Artifact.Kind != StudioArtifactKind.CandidateRunProvenance ||
            receiptRows[0].Artifact.ByteLength != receiptBytes.Length || receiptRows[0].ActualSize != receiptBytes.Length ||
            !Same(Hash(receiptBytes.Span), receiptRows[0].Artifact.Sha256) ||
            !Same(receiptRows[0].ActualSha256, receiptRows[0].Artifact.Sha256))
            throw new InvalidDataException("Typed-slot facts receipt is not the current manifest-bound file.");

        using JsonDocument document = JsonDocument.Parse(receiptBytes,
            new JsonDocumentOptions { MaxDepth = 12, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
        JsonElement root = document.RootElement;
        Exact(root, "schema", "status", "modelHead", "goldenCommit", "source", "generator", "oracle", "runner", "commands", "tools", "artifacts", "simulation", "scope");
        if (Text(root, "schema", 64) != Schema || Text(root, "status", 16) != "PASS" ||
            Text(root, "scope", 512) != Scope)
            throw new InvalidDataException("Typed-slot facts receipt claims are outside the surveyed profile.");

        ValidateOutputPins(project, inspections, root.GetProperty("artifacts"));
        JsonElement simulation = root.GetProperty("simulation");
        Exact(simulation, "tool", "result", "comparedVectors", "errors", "waveform");
        if (Text(simulation, "tool", 64) != "Icarus Verilog iverilog/vvp" ||
            Text(simulation, "result", 16) != "PASS" ||
            Text(simulation, "waveform", 32) != "not-generated")
            throw new InvalidDataException("Typed-slot facts simulation fields are outside the surveyed profile.");
        int vectors = Integer(simulation, "comparedVectors", ComparedVectors);
        int errors = Integer(simulation, "errors", 0);
        cancellationToken.ThrowIfCancellationRequested();
        return new(Hash(receiptBytes.Span), "PASS", vectors, errors, Scope, Qualification);
    }

    private static void ValidateOutputPins(StudioProjectManifest project,
        IReadOnlyList<StudioArtifactInspection> inspections, JsonElement artifacts)
    {
        if (artifacts.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Typed-slot output pins must be an object.");
        HashSet<string> seen = new(StringComparer.Ordinal);
        foreach (JsonProperty property in artifacts.EnumerateObject())
        {
            if (!OutputArtifacts.TryGetValue(property.Name, out string? id) || !seen.Add(property.Name))
                throw new InvalidDataException("Typed-slot output pin is unknown or duplicated.");
            StudioArtifactReference artifact = project.Artifacts.Single(a => a.Id == id);
            StudioArtifactInspection inspection = inspections.Single(i => i.Artifact.Id == id);
            JsonElement pin = property.Value;
            Exact(pin, "sha256", "byteLength");
            string digest = Text(pin, "sha256", 64);
            long length = Long(pin, "byteLength");
            if (!Same(digest, artifact.Sha256) || length != artifact.ByteLength ||
                !inspection.HasDeclaredDigest || !Same(inspection.ActualSha256, artifact.Sha256) ||
                inspection.ActualSize != artifact.ByteLength)
                throw new InvalidDataException("Typed-slot receipt output pin differs from inspected manifest bytes.");
        }
        if (!seen.SetEquals(OutputArtifacts.Keys)) throw new InvalidDataException("Typed-slot receipt output pin set is incomplete.");
    }

    private static void Exact(JsonElement obj, params string[] names)
    {
        if (obj.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Typed-slot receipt object expected.");
        HashSet<string> expected = new(names, StringComparer.Ordinal), actual = new(StringComparer.Ordinal);
        foreach (JsonProperty property in obj.EnumerateObject())
            if (!expected.Contains(property.Name) || !actual.Add(property.Name))
                throw new InvalidDataException("Typed-slot receipt has an unknown or duplicate field.");
        if (!actual.SetEquals(expected)) throw new InvalidDataException("Typed-slot receipt field set is incomplete.");
    }
    private static string Text(JsonElement obj, string name, int max) => obj.TryGetProperty(name, out JsonElement value) &&
        value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } text && text.Length <= max && !text.Any(char.IsControl)
        ? text : throw new InvalidDataException("Invalid typed-slot receipt field: " + name);
    private static int Integer(JsonElement obj, string name, int expected) => obj.TryGetProperty(name, out JsonElement value) &&
        value.TryGetInt32(out int number) && number == expected
        ? number : throw new InvalidDataException("Typed-slot receipt integer is outside bounds: " + name);
    private static long Long(JsonElement obj, string name) => obj.TryGetProperty(name, out JsonElement value) &&
        value.TryGetInt64(out long number) && number >= 0
        ? number : throw new InvalidDataException("Invalid typed-slot output length.");
    private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    private static bool Same(string? left, string? right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}
