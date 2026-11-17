using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Integration;

/// <summary>Producer-reported CSR storage-event software cross-check counts; not an RTL/formal result.</summary>
public sealed record StudioCsrStorageEventCrosscheck(
    string ArtifactSha256,
    string ProducerStatus,
    string Comparison,
    int VectorCount,
    int RegisteredAddressCount,
    int AddressInputCount,
    int PrivilegeValueCount,
    int OperationCount,
    int StateVariantCount,
    int IntegratedCallEventVectorCount,
    string IntegratedCallEventResult,
    string Scope,
    string Qualification);

/// <summary>
/// Reads the one supported CSR storage-event cross-check as bounded inert data.
/// Digest binding proves only that the captured bytes match the manifest declaration;
/// the producer's semantic claims remain unqualified.
/// </summary>
public sealed class CsrStorageEventCrosscheckReader
{
    public const string SupportedProjectId = "hybridcpu-csr-storage-event";
    public const string ArtifactId = "csr-semantic-crosscheck";

    private const int MaximumBytes = 4 * 1024;
    private const string Schema = "circuitweave.csr-hwir-software-semantics-crosscheck/v1";
    private const string ExpectedComparison = "independent HWIR interpreter vs separately coded CsrFile dictionary/policy oracle";
    private const string ExpectedIntegratedCallEventResult =
        "passed for body gate, pipeline enable, abstract reservation success/failure and ulong wrap boundary";
    private const string ExpectedScope =
        "combinational one-event outputs and next-value muxes; no reservation timing, exception runtime, physical memory, clock, reset, RTL or Golden equivalence";

    public StudioCsrStorageEventCrosscheck Read(
        StudioProjectManifest project,
        IReadOnlyList<StudioArtifactInspection> inspections,
        ReadOnlyMemory<byte> bytes,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(inspections);
        cancellationToken.ThrowIfCancellationRequested();

        if (project.ProjectId != SupportedProjectId ||
            project.SchemaVersion != StudioContractVersions.Project ||
            project.DefaultGraphArtifactId != "hwir")
            throw new InvalidDataException("Unsupported CSR storage-event project.");

        if (project.Artifacts.Count != inspections.Count ||
            inspections.Any(item => !project.Artifacts.Contains(item.Artifact)) ||
            inspections.Select(item => item.Artifact.Id).Distinct(StringComparer.Ordinal).Count() != inspections.Count)
            throw new InvalidDataException("CSR storage-event artifacts are not a unique projection of the loaded manifest.");

        StudioArtifactInspection artifact = One(inspections, ArtifactId, StudioArtifactKind.CandidateRunProvenance);
        CheckBytes(artifact, bytes);
        cancellationToken.ThrowIfCancellationRequested();

        using JsonDocument document = JsonDocument.Parse(bytes,
            new JsonDocumentOptions
            {
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow,
                MaxDepth = 3
            });
        JsonElement root = document.RootElement;
        Exact(root, "schema", "status", "comparison", "vectors", "registeredAddresses", "addressInputs",
            "privilegeValues", "operations", "stateVariants", "integratedCallEventVectors",
            "integratedCallEventResult", "scope");

        if (Text(root, "schema", 128) != Schema ||
            Text(root, "status", 32) != "passed" ||
            Text(root, "comparison", 256) != ExpectedComparison ||
            Text(root, "integratedCallEventResult", 256) != ExpectedIntegratedCallEventResult ||
            Text(root, "scope", 512) != ExpectedScope)
            throw new InvalidDataException("Unsupported or trust-raising CSR storage-event cross-check profile.");

        int vectors = Count(root, "vectors", 1, 100_000);
        int registeredAddresses = Count(root, "registeredAddresses", 1, 4096);
        int addressInputs = Count(root, "addressInputs", registeredAddresses, 8192);
        int privilegeValues = Count(root, "privilegeValues", 1, 256);
        int operations = Count(root, "operations", 1, 64);
        int stateVariants = Count(root, "stateVariants", 1, 64);
        int integratedCallEventVectors = Count(root, "integratedCallEventVectors", 1, vectors);

        cancellationToken.ThrowIfCancellationRequested();
        return new(
            artifact.ActualSha256.ToLowerInvariant(),
            "passed (producer-reported)",
            ExpectedComparison,
            vectors,
            registeredAddresses,
            addressInputs,
            privilegeValues,
            operations,
            stateVariants,
            integratedCallEventVectors,
            ExpectedIntegratedCallEventResult,
            ExpectedScope,
            "UNQUALIFIED; StructuralOnly; Formal NotRun; no RTL, clock, reset, Golden or hardware equivalence claim");
    }

    private static StudioArtifactInspection One(
        IReadOnlyList<StudioArtifactInspection> inspections,
        string id,
        StudioArtifactKind kind)
    {
        StudioArtifactInspection[] matches = inspections.Where(item => item.Artifact.Id == id).ToArray();
        if (matches.Length != 1 || matches[0].Artifact.Kind != kind)
            throw new InvalidDataException("Missing or incorrectly typed CSR storage-event artifact: " + id);
        return matches[0];
    }

    private static void CheckBytes(StudioArtifactInspection artifact, ReadOnlyMemory<byte> bytes)
    {
        if (bytes.Length is 0 or > MaximumBytes ||
            !artifact.HasDeclaredDigest ||
            artifact.ActualSize != bytes.Length ||
            artifact.Artifact.ByteLength != artifact.ActualSize ||
            !Same(artifact.Artifact.Sha256, artifact.ActualSha256) ||
            !Same(Convert.ToHexString(SHA256.HashData(bytes.Span)), artifact.ActualSha256))
            throw new InvalidDataException("CSR storage-event bytes do not match their bounded manifest pin.");
    }

    private static void Exact(JsonElement value, params string[] names)
    {
        if (value.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Expected CSR storage-event cross-check object.");
        HashSet<string> seen = new(StringComparer.Ordinal);
        foreach (JsonProperty property in value.EnumerateObject())
            if (!seen.Add(property.Name) || !names.Contains(property.Name, StringComparer.Ordinal))
                throw new InvalidDataException("Unknown or duplicate CSR storage-event cross-check property.");
        if (seen.Count != names.Length || names.Any(name => !seen.Contains(name)))
            throw new InvalidDataException("CSR storage-event cross-check property set is incomplete.");
    }

    private static string Text(JsonElement parent, string name, int maximum)
    {
        if (!parent.TryGetProperty(name, out JsonElement value) ||
            value.ValueKind != JsonValueKind.String ||
            value.GetString() is not { Length: > 0 } text ||
            text.Length > maximum || text.Any(char.IsControl))
            throw new InvalidDataException("Invalid CSR storage-event text: " + name);
        return text;
    }

    private static int Count(JsonElement parent, string name, int minimum, int maximum)
    {
        if (!parent.TryGetProperty(name, out JsonElement value) ||
            !value.TryGetInt32(out int count) || count < minimum || count > maximum)
            throw new InvalidDataException("Invalid CSR storage-event count: " + name);
        return count;
    }

    private static bool Same(string? left, string? right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}
