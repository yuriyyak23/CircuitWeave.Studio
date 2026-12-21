using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CircuitWeave.Studio.Integration;

public sealed record CSharpHlsProcessIsolationArtifactV1(string Id, string Kind, long ByteLength, string Sha256);

/// <summary>Independently supplied pins for structurally binding a process-isolation receipt.</summary>
public sealed record CSharpHlsProcessIsolationExpectedV1(
    string RunId, string RequestedMode, string EffectiveMode, string RequestSha256, string SnapshotSha256,
    string SessionSha256, string ProducerId, string ProducerImageSha256, string ProducerSourceSnapshotSha256,
    string HostImageSha256, string HostSourceSnapshotSha256, int ProcessId, long CreationTimeFileTimeUtc,
    string ReadGrantSetSha256, string WriteGrantSetSha256, int ActiveProcessLimit, long JobMemoryLimitBytes,
    int TimeoutMilliseconds, string ManifestSha256, string BoundedReceiptSha256, string ArtifactSetSha256,
    IReadOnlyList<CSharpHlsProcessIsolationArtifactV1> Artifacts);

public sealed record CSharpHlsProcessIsolationReceiptV1(string RunId, string RequestedMode, string EffectiveMode,
    string RequestSha256, string SnapshotSha256, string SessionSha256, string ProducerId,
    string ProducerImageSha256, string ProducerSourceSnapshotSha256, string HostImageSha256,
    string HostSourceSnapshotSha256, int ProcessId, long CreationTimeFileTimeUtc, int ArtifactCount);

public enum CSharpHlsProcessIsolationReceiptStatusV1 { StructuralBindingMatched, NotAdmitted }

public sealed record CSharpHlsProcessIsolationReceiptReadResultV1(
    CSharpHlsProcessIsolationReceiptStatusV1 Status, CSharpHlsProcessIsolationReceiptV1? Receipt, string Reason,
    bool LiveRunAuthenticated)
{
    public const string AuthenticationNotice = "JSON receipt structure and expected pins do not authenticate a live process run.";
}

/// <summary>Read-only, bounded structural reader. A matching receipt always remains CandidateOnly.</summary>
public static class CSharpHlsProcessIsolationReceiptReaderV1
{
    public const string Schema = "circuitweave.csharp-hls-process-isolation-receipt/v1";
    public const int MaximumBytes = 256 * 1024;
    public const int MaximumArtifacts = 128;
    private const long MaximumArtifactBytes = 64L * 1024 * 1024;
    private const long MaximumJobMemoryBytes = 8L * 1024 * 1024 * 1024;
    private const int MaximumTimeoutMilliseconds = 1_800_000;
    private const string ArtifactSetDomain = "CircuitWeave/CSharpHls/ProcessIsolationArtifactSet/v1\n";
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public static CSharpHlsProcessIsolationReceiptReadResultV1 Read(ReadOnlySpan<byte> bytes,
        CSharpHlsProcessIsolationExpectedV1 expected)
    {
        ArgumentNullException.ThrowIfNull(expected);
        try
        {
            if (bytes.Length is < 1 or > MaximumBytes) throw new InvalidDataException("Receipt byte length is outside bounds.");
            byte[] frozen = bytes.ToArray();
            _ = StrictUtf8.GetString(frozen);
            using JsonDocument doc = JsonDocument.Parse(frozen, new JsonDocumentOptions { MaxDepth = 12, CommentHandling = JsonCommentHandling.Disallow, AllowTrailingCommas = false });
            JsonElement root = doc.RootElement;
            Object(root, ["schemaVersion", "disposition", "runId", "requestedMode", "effectiveMode", "requestSha256", "snapshotSha256", "sessionSha256", "producerId", "producerImageSha256", "producerSourceSnapshotSha256", "hostImageSha256", "hostSourceSnapshotSha256", "process", "isolation", "execution", "publication"]);
            Eq(Text(root, "schemaVersion"), Schema); Eq(Text(root, "disposition"), "CandidateOnly");
            string runId = Text(root, "runId"), requested = Text(root, "requestedMode"), effective = Text(root, "effectiveMode");
            Eq(requested, "Prototype"); Eq(effective, requested);
            string request = Hash(root, "requestSha256"), snapshot = Hash(root, "snapshotSha256"), session = Hash(root, "sessionSha256");
            string producer = Text(root, "producerId"), producerImage = Hash(root, "producerImageSha256"), producerSource = Hash(root, "producerSourceSnapshotSha256");
            string hostImage = Hash(root, "hostImageSha256"), hostSource = Hash(root, "hostSourceSnapshotSha256");
            JsonElement process = root.GetProperty("process"); Object(process, ["processId", "creationTimeFileTimeUtc"]);
            int processId = Int(process, "processId", 1, int.MaxValue); long creation = Long(process, "creationTimeFileTimeUtc", 1, long.MaxValue);
            JsonElement isolation = root.GetProperty("isolation"); Object(isolation, ["model", "capabilityCount", "readGrantSetSha256", "writeGrantSetSha256", "activeProcessLimit", "jobMemoryLimitBytes", "timeoutMilliseconds", "appContainerProfileDeleted", "jobClosed", "aclsRestored", "externalWorkingDirectoryAliasRemoved"]);
            Eq(Text(isolation, "model"), "WindowsAppContainerCapabilityFree"); Eq(Int(isolation, "capabilityCount", 0, 0), 0);
            string readGrant = Hash(isolation, "readGrantSetSha256"), writeGrant = Hash(isolation, "writeGrantSetSha256");
            int activeLimit = Int(isolation, "activeProcessLimit", 1, 64); long memoryLimit = Long(isolation, "jobMemoryLimitBytes", 1, MaximumJobMemoryBytes); int timeout = Int(isolation, "timeoutMilliseconds", 1, MaximumTimeoutMilliseconds);
            foreach (string flag in new[] { "appContainerProfileDeleted", "jobClosed", "aclsRestored", "externalWorkingDirectoryAliasRemoved" })
                if (!Bool(isolation, flag)) throw new InvalidDataException("Isolation cleanup was not confirmed: " + flag);
            JsonElement execution = root.GetProperty("execution"); Object(execution, ["exitCode", "timedOut", "cancelled"]);
            Eq(Int(execution, "exitCode", 0, 0), 0); Eq(Bool(execution, "timedOut"), false); Eq(Bool(execution, "cancelled"), false);
            JsonElement publication = root.GetProperty("publication"); Object(publication, ["manifestSha256", "boundedReceiptSha256", "artifactSetSha256", "artifacts"]);
            string manifest = Hash(publication, "manifestSha256"), bounded = Hash(publication, "boundedReceiptSha256"), artifactSet = Hash(publication, "artifactSetSha256");
            JsonElement rows = publication.GetProperty("artifacts");
            if (rows.ValueKind != JsonValueKind.Array || rows.GetArrayLength() is < 1 or > MaximumArtifacts) throw new InvalidDataException("Artifact count is outside bounds.");
            List<CSharpHlsProcessIsolationArtifactV1> artifacts = new List<CSharpHlsProcessIsolationArtifactV1>(); string? previous = null;
            foreach (JsonElement row in rows.EnumerateArray())
            {
                Object(row, ["id", "kind", "byteLength", "sha256"]);
                string id = Text(row, "id"), kind = Text(row, "kind");
                if (id.Length is < 1 or > 128 || kind.Length is < 1 or > 64 || (previous is not null && StringComparer.Ordinal.Compare(previous, id) >= 0)) throw new InvalidDataException("Artifact rows must have bounded unique IDs in ordinal order.");
                previous = id; artifacts.Add(new(id, kind, Long(row, "byteLength", 1, MaximumArtifactBytes), Hash(row, "sha256")));
            }
            if (!string.Equals(artifactSet, ComputeArtifactSetSha256(artifacts), StringComparison.Ordinal))
                throw new InvalidDataException("Artifact-set digest does not match canonical artifact rows.");
            Match(runId, expected.RunId); Match(requested, expected.RequestedMode); Match(effective, expected.EffectiveMode);
            Match(request, expected.RequestSha256); Match(snapshot, expected.SnapshotSha256); Match(session, expected.SessionSha256);
            Match(producer, expected.ProducerId); Match(producerImage, expected.ProducerImageSha256); Match(producerSource, expected.ProducerSourceSnapshotSha256);
            Match(hostImage, expected.HostImageSha256); Match(hostSource, expected.HostSourceSnapshotSha256); Match(processId, expected.ProcessId); Match(creation, expected.CreationTimeFileTimeUtc);
            Match(readGrant, expected.ReadGrantSetSha256); Match(writeGrant, expected.WriteGrantSetSha256); Match(activeLimit, expected.ActiveProcessLimit); Match(memoryLimit, expected.JobMemoryLimitBytes); Match(timeout, expected.TimeoutMilliseconds);
            Match(manifest, expected.ManifestSha256); Match(bounded, expected.BoundedReceiptSha256); Match(artifactSet, expected.ArtifactSetSha256);
            if (!artifacts.SequenceEqual(expected.Artifacts)) throw new InvalidDataException("Artifact rows differ from independently pinned expected rows.");
            return new(CSharpHlsProcessIsolationReceiptStatusV1.StructuralBindingMatched,
                new(runId, requested, effective, request, snapshot, session, producer, producerImage, producerSource, hostImage, hostSource, processId, creation, artifacts.Count),
                CSharpHlsProcessIsolationReceiptReadResultV1.AuthenticationNotice, false);
        }
        catch (Exception ex) when (ex is InvalidDataException or JsonException or DecoderFallbackException or FormatException or OverflowException or KeyNotFoundException)
        {
            return new(CSharpHlsProcessIsolationReceiptStatusV1.NotAdmitted, null, ex.Message, false);
        }
    }

    private static void Object(JsonElement e, string[] names)
    {
        if (e.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Expected JSON object.");
        HashSet<string> allowed = new HashSet<string>(names, StringComparer.Ordinal); HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonProperty p in e.EnumerateObject()) if (!allowed.Contains(p.Name) || !seen.Add(p.Name)) throw new InvalidDataException("Unknown or duplicate JSON member: " + p.Name);
        if (seen.Count != allowed.Count) throw new InvalidDataException("Required JSON members are missing.");
    }
    public static string ComputeArtifactSetSha256(IEnumerable<CSharpHlsProcessIsolationArtifactV1> artifacts)
    {
        ArgumentNullException.ThrowIfNull(artifacts);
        CSharpHlsProcessIsolationArtifactV1[] ordered = artifacts.OrderBy(a => a.Id, StringComparer.Ordinal).ToArray();
        StringBuilder content = new StringBuilder(ArtifactSetDomain);
        string? prior = null;
        foreach (CSharpHlsProcessIsolationArtifactV1? artifact in ordered)
        {
            if (!SafeToken(artifact.Id, 128) || !SafeToken(artifact.Kind, 64) ||
                artifact.ByteLength is < 1 or > MaximumArtifactBytes || !IsLowerSha256(artifact.Sha256) ||
                (prior is not null && StringComparer.Ordinal.Compare(prior, artifact.Id) == 0))
                throw new ArgumentException("Artifact set contains invalid or duplicate rows.", nameof(artifacts));
            prior = artifact.Id;
            content.Append(artifact.Id).Append('\t').Append(artifact.Kind).Append('\t')
                .Append(artifact.ByteLength.ToString(CultureInfo.InvariantCulture)).Append('\t')
                .Append(artifact.Sha256).Append('\n');
        }
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(content.ToString())));
    }
    private static string Text(JsonElement e, string n) => e.GetProperty(n).ValueKind == JsonValueKind.String && e.GetProperty(n).GetString() is { Length: > 0 and <= 256 } s ? s : throw new InvalidDataException("Invalid text member: " + n);
    private static string Hash(JsonElement e, string n) { string h = Text(e, n); if (h.Length != 64 || h.Any(c => !(c is >= '0' and <= '9' or >= 'a' and <= 'f'))) throw new InvalidDataException("Invalid lowercase SHA-256: " + n); return h; }
    private static int Int(JsonElement e, string n, int min, int max) => e.GetProperty(n).TryGetInt32(out int x) && x >= min && x <= max ? x : throw new InvalidDataException("Invalid integer: " + n);
    private static long Long(JsonElement e, string n, long min, long max) => e.GetProperty(n).TryGetInt64(out long x) && x >= min && x <= max ? x : throw new InvalidDataException("Invalid integer: " + n);
    private static bool Bool(JsonElement e, string n) => e.GetProperty(n).ValueKind is JsonValueKind.True or JsonValueKind.False ? e.GetProperty(n).GetBoolean() : throw new InvalidDataException("Invalid boolean: " + n);
    private static bool IsLowerSha256(string value) => value.Length == 64 && value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
    private static bool SafeToken(string value, int max) => value.Length is > 0 && value.Length <= max && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or ':' or '-');
    private static void Eq<T>(T actual, T expected) where T : notnull { if (!EqualityComparer<T>.Default.Equals(actual, expected)) throw new InvalidDataException("Receipt invariant mismatch."); }
    private static void Match<T>(T actual, T expected) where T : notnull { if (!EqualityComparer<T>.Default.Equals(actual, expected)) throw new InvalidDataException("Receipt differs from externally pinned context."); }
}
