using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Integration;

/// <summary>Producer-reported scheduler counter observations; never an execution or equivalence result.</summary>
public sealed record StudioSchedulerCycleCounterReceipt(
    string ReceiptSha256,
    string ProducerStatus,
    string SchedulerSourceSha256,
    string SchedulerMethodSha256,
    string SelectedHead,
    int SmtWays,
    int TdmPeriod,
    string CanonicalHwirDigest,
    string RtlSha256,
    string SimulationTool,
    string TestbenchSha256,
    string SimulationLogSha256,
    int SimulationAttempts,
    int AcceptedCalls,
    int TdmHits,
    int FinalCount,
    int SourceVectorCount,
    string SourceVectorSha256,
    IReadOnlyList<string> UnqualifiedDeclarations,
    string Qualification);

/// <summary>Reads the single surveyed scheduler-cycle-counter receipt as inert, manifest-bounded data.</summary>
public sealed class SchedulerCycleCounterReceiptReader
{
    public const string SupportedProjectId = "hybridcpu-scheduler-cycle-counter";
    public const string ReceiptArtifactId = "scheduler-cycle-counter-receipt";
    private const int MaximumBytes = 16 * 1024;
    private const string Schema = "circuitweave.hybridcpu-scheduler-cycle-counter-evidence/v1";

    public StudioSchedulerCycleCounterReceipt Read(StudioProjectManifest project,
        IReadOnlyList<StudioArtifactInspection> inspections, ReadOnlyMemory<byte> bytes,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(inspections);
        cancellationToken.ThrowIfCancellationRequested();
        if (project.ProjectId != SupportedProjectId || project.SchemaVersion != StudioContractVersions.Project ||
            project.DefaultGraphArtifactId != "hwir")
            throw new InvalidDataException("Unsupported scheduler-cycle-counter project.");
        if (bytes.Length is 0 or > MaximumBytes)
            throw new InvalidDataException("Scheduler-cycle-counter receipt is outside its 16 KiB limit.");
        if (project.Artifacts.Count != inspections.Count ||
            inspections.Any(item => !project.Artifacts.Contains(item.Artifact)) ||
            inspections.Select(item => item.Artifact.Id).Distinct(StringComparer.Ordinal).Count() != inspections.Count)
            throw new InvalidDataException("Scheduler-cycle-counter artifacts are not a unique projection of the loaded manifest.");

        StudioArtifactInspection receipt = One(inspections, ReceiptArtifactId, StudioArtifactKind.CandidateRunProvenance);
        if (!receipt.HasDeclaredDigest || receipt.ActualSize != bytes.Length || receipt.Artifact.ByteLength != receipt.ActualSize ||
            !Same(receipt.Artifact.Sha256, receipt.ActualSha256) ||
            !Same(Convert.ToHexString(SHA256.HashData(bytes.Span)), receipt.ActualSha256))
            throw new InvalidDataException("Scheduler-cycle-counter receipt bytes do not match the imported artifact pin.");

        using JsonDocument document = JsonDocument.Parse(bytes,
            new JsonDocumentOptions { AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow, MaxDepth = 8 });
        JsonElement root = document.RootElement;
        Exact(root, "schema", "status", "source", "hwir", "simulation", "sourceProjection", "unqualified", "reproduction");
        if (Text(root, "schema", 128) != Schema || Text(root, "status", 64) != "candidate-structural-only")
            throw new InvalidDataException("Unsupported scheduler-cycle-counter receipt schema or status.");

        JsonElement source = root.GetProperty("source");
        Exact(source, "schedulerSha256", "methodSha256", "selectedHead", "smtWays", "tdmPeriod", "advance", "initializer", "runtimeReset");
        string schedulerHash = Hash(source, "schedulerSha256"); // Producer-declared source identity; not authenticated by this receipt reader.
        string methodHash = Hash(source, "methodSha256");
        string selectedHead = Text(source, "selectedHead", 40);
        if (selectedHead.Length != 40 || !IsHex(selectedHead))
            throw new InvalidDataException("Invalid scheduler-cycle-counter source revision.");
        int smtWays = Count(source, "smtWays", 1, 64);
        int tdmPeriod = Count(source, "tdmPeriod", 1, 4096);
        if (Text(source, "advance", 256) != "one invocation edge iff bundle is non-null and count is 8" ||
            Text(source, "initializer", 64) != "0" || Boolean(source, "runtimeReset", expected: false))
            throw new InvalidDataException("Unsupported scheduler-cycle-counter source contract declaration.");

        JsonElement hwir = root.GetProperty("hwir");
        Exact(hwir, "profile", "canonicalSha256", "rtlSha256");
        if (Text(hwir, "profile", 128) != "hwp-clocked-init-enable-v1")
            throw new InvalidDataException("Unsupported scheduler-cycle-counter HWIR profile.");
        string canonicalHwirDigest = Hash(hwir, "canonicalSha256"); // Canonical serialization digest is not a manifest file SHA.
        string rtlHash = Hash(hwir, "rtlSha256");
        RequireArtifact(inspections, "scheduler-cycle-counter-rtl", StudioArtifactKind.SystemVerilog, rtlHash);

        JsonElement simulation = root.GetProperty("simulation");
        Exact(simulation, "tool", "testbenchSha256", "logSha256", "attempts", "acceptedCalls", "tdmHits", "finalCount", "result");
        string simulationTool = Text(simulation, "tool", 128);
        if (simulationTool != "Icarus Verilog 12.0" || Text(simulation, "result", 32) != "PASS")
            throw new InvalidDataException("Unsupported scheduler-cycle-counter simulation declaration.");
        string testbenchHash = Hash(simulation, "testbenchSha256");
        RequireArtifact(inspections, "scheduler-cycle-counter-testbench", StudioArtifactKind.CandidateRunProvenance, testbenchHash);
        string logHash = Hash(simulation, "logSha256");
        RequireArtifact(inspections, "scheduler-cycle-counter-simulation-log", StudioArtifactKind.CandidateRunProvenance, logHash);
        int attempts = Count(simulation, "attempts", 1, 100_000);
        int acceptedCalls = Count(simulation, "acceptedCalls", 0, attempts);
        int tdmHits = Count(simulation, "tdmHits", 0, acceptedCalls);
        int finalCount = Count(simulation, "finalCount", 0, 100_000);
        if (finalCount != acceptedCalls)
            throw new InvalidDataException("Scheduler-cycle-counter final count disagrees with accepted calls.");

        JsonElement projection = root.GetProperty("sourceProjection");
        Exact(projection, "mode", "vectorCount", "vectorSha256", "wraparound", "invalidShapeHolds");
        if (Text(projection, "mode", 64) != "--scheduler-counter-vectors" ||
            Text(projection, "wraparound", 32) != "PASS" || Text(projection, "invalidShapeHolds", 32) != "PASS")
            throw new InvalidDataException("Unsupported scheduler-cycle-counter source-projection declaration.");
        int vectorCount = Count(projection, "vectorCount", 1, 1_000_000);
        string vectorHash = Hash(projection, "vectorSha256");
        RequireArtifact(inspections, "scheduler-cycle-counter-vectors", StudioArtifactKind.CandidateRunProvenance, vectorHash);

        JsonElement caveats = root.GetProperty("unqualified");
        if (caveats.ValueKind != JsonValueKind.Array || caveats.GetArrayLength() is < 1 or > 8)
            throw new InvalidDataException("Invalid scheduler-cycle-counter qualification declarations.");
        string[] caveatTexts = caveats.EnumerateArray().Select(value => BoundedString(value, "unqualified", 512)).ToArray();
        _ = Text(root, "reproduction", 512); // Read and bound, but do not expose or follow the producer link.

        return new(receipt.ActualSha256.ToLowerInvariant(), "candidate-structural-only (producer-reported)",
            schedulerHash, methodHash, selectedHead, smtWays, tdmPeriod, canonicalHwirDigest, rtlHash,
            simulationTool, testbenchHash, logHash, attempts, acceptedCalls, tdmHits, finalCount,
            vectorCount, vectorHash, Array.AsReadOnly(caveatTexts),
            "UNQUALIFIED; StructuralOnly; Formal NotRun; no full scheduler, equivalence, or hardware proof claim");
    }

    private static StudioArtifactInspection One(IReadOnlyList<StudioArtifactInspection> inspections, string id, StudioArtifactKind kind)
    {
        StudioArtifactInspection[] matches = inspections.Where(item => item.Artifact.Id == id).ToArray();
        if (matches.Length != 1 || matches[0].Artifact.Kind != kind)
            throw new InvalidDataException("Missing or incorrectly typed scheduler-cycle-counter artifact: " + id);
        return matches[0];
    }

    private static void RequireArtifact(IReadOnlyList<StudioArtifactInspection> inspections, string id,
        StudioArtifactKind kind, string hash)
    {
        StudioArtifactInspection item = One(inspections, id, kind);
        if (!item.HasDeclaredDigest || item.ActualSize <= 0 || item.Artifact.ByteLength != item.ActualSize ||
            !Same(item.Artifact.Sha256, item.ActualSha256) || !Same(item.ActualSha256, hash))
            throw new InvalidDataException("Scheduler-cycle-counter receipt link does not match pinned artifact: " + id);
    }

    private static void Exact(JsonElement element, params string[] names)
    {
        if (element.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Expected scheduler-cycle-counter receipt object.");
        HashSet<string> seen = new(StringComparer.Ordinal);
        foreach (JsonProperty property in element.EnumerateObject())
            if (!seen.Add(property.Name) || !names.Contains(property.Name, StringComparer.Ordinal))
                throw new InvalidDataException("Unknown or duplicate scheduler-cycle-counter receipt property.");
        if (seen.Count != names.Length || names.Any(name => !seen.Contains(name)))
            throw new InvalidDataException("Scheduler-cycle-counter receipt property set is incomplete.");
    }

    private static string Text(JsonElement parent, string name, int maximum) =>
        parent.TryGetProperty(name, out JsonElement value) ? BoundedString(value, name, maximum) :
            throw new InvalidDataException("Missing scheduler-cycle-counter receipt property: " + name);

    private static string BoundedString(JsonElement value, string name, int maximum)
    {
        if (value.ValueKind != JsonValueKind.String || value.GetString() is not { Length: > 0 } text || text.Length > maximum ||
            text.Any(char.IsControl))
            throw new InvalidDataException("Invalid scheduler-cycle-counter text: " + name);
        return text;
    }

    private static string Hash(JsonElement parent, string name)
    {
        string value = Text(parent, name, 64);
        if (value.Length != 64 || !IsHex(value)) throw new InvalidDataException("Invalid scheduler-cycle-counter digest: " + name);
        return value;
    }

    private static int Count(JsonElement parent, string name, int minimum, int maximum)
    {
        if (!parent.TryGetProperty(name, out JsonElement value) || !value.TryGetInt32(out int count) || count < minimum || count > maximum)
            throw new InvalidDataException("Invalid scheduler-cycle-counter count: " + name);
        return count;
    }

    private static bool Boolean(JsonElement parent, string name, bool expected)
    {
        if (!parent.TryGetProperty(name, out JsonElement value) || value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            throw new InvalidDataException("Unsupported scheduler-cycle-counter flag: " + name);
        bool observed = value.GetBoolean();
        if (observed != expected) throw new InvalidDataException("Unsupported scheduler-cycle-counter flag: " + name);
        return observed;
    }

    private static bool IsHex(string text) => text.All(Uri.IsHexDigit);
    private static bool Same(string? left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}
