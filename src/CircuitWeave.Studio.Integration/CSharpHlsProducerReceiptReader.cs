using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Integration;

public sealed record StudioCSharpHlsProducerReceipt(string RequestSha256, string? CaptureSha256, string SnapshotSha256,
    string ManifestSha256, string StudioSnapshotSha256, string ProfileId, string Configuration,
    string TargetFramework, string ProducerVersion, string? ProducerImageSha256,
    string? ProducerSourceSnapshotSha256, string DefaultRootId, bool RtlCandidatePublished,
    IReadOnlyList<string> RtlArtifactIds,
    StudioCSharpHlsPublicationEvidence? PublicationEvidence = null);

/// <summary>Admits Core receipt v1 only when it binds to the exact already-loaded Studio snapshot.</summary>
public static class CSharpHlsProducerReceiptReader
{
    public const string Schema = "circuitweave.csharp-hls-receipt/v1";
    public const int MaximumBytes = 512 * 1024;
    private static readonly HashSet<string> TopLevel = new(StringComparer.Ordinal)
    {
        "schema", "status", "requestSha256", "captureSha256", "snapshotSha256", "companionSha256", "profileId",
        "configuration", "targetFramework", "producerVersion", "producerImageSha256", "producerSourceSnapshotSha256",
        "toolchain", "root", "sourceIdentity",
        "generatedSources", "generatorObservations", "rootResolution", "designIndex", "sourceClassification",
        "hwir", "sourceMap", "rtl", "verification", "manifestSha256", "studioSnapshotSha256"
    };

    public static StudioCSharpHlsProducerReceipt Read(ReadOnlyMemory<byte> bytes,
        string expectedRequestSha256, StudioWorkspaceSession session,
        string? expectedProducerImageSha256 = null, string? expectedProducerSourceSnapshotSha256 = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (bytes.Length is < 1 or > MaximumBytes) throw new InvalidDataException("Core C# HLS receipt exceeds 512 KiB.");
        if (!Digest(expectedRequestSha256)) throw new InvalidDataException("Expected C# HLS request SHA-256 is invalid.");
        using JsonDocument document = JsonDocument.Parse(bytes, new JsonDocumentOptions
        { AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow, MaxDepth = 32 });
        JsonElement root = document.RootElement;
        CheckUniqueObjects(root, 0);
        RequireObject(root, TopLevel, ["schema", "status", "requestSha256", "snapshotSha256", "companionSha256",
            "profileId", "configuration", "targetFramework", "producerVersion", "toolchain", "root",
            "sourceIdentity", "rootResolution", "designIndex", "sourceClassification", "hwir", "sourceMap",
            "rtl", "verification", "manifestSha256", "studioSnapshotSha256"]);

        string schema = String(root, "schema", 96);
        string status = String(root, "status", 64);
        string requestSha = DigestString(root, "requestSha256");
        string? captureSha = root.TryGetProperty("captureSha256", out _)
            ? NullableDigest(root, "captureSha256") : null;
        string snapshotSha = DigestString(root, "snapshotSha256");
        string companionSha = DigestString(root, "companionSha256");
        string manifestSha = DigestString(root, "manifestSha256");
        string studioSnapshotSha = DigestString(root, "studioSnapshotSha256");
        bool imageShaPresent = root.TryGetProperty("producerImageSha256", out _);
        bool sourceSnapshotShaPresent = root.TryGetProperty("producerSourceSnapshotSha256", out _);
        if (imageShaPresent != sourceSnapshotShaPresent)
            throw new InvalidDataException("Core receipt producer image and source snapshot identities must be supplied together.");
        string? producerImageSha256 = imageShaPresent ? NullableDigest(root, "producerImageSha256") : null;
        string? producerSourceSnapshotSha256 = sourceSnapshotShaPresent ? NullableDigest(root, "producerSourceSnapshotSha256") : null;
        if ((producerImageSha256 is null) != (producerSourceSnapshotSha256 is null))
            throw new InvalidDataException("Core receipt producer image and source snapshot identities must both be null or valid digests.");
        if ((expectedProducerImageSha256 is null) != (expectedProducerSourceSnapshotSha256 is null) ||
            (expectedProducerImageSha256 is not null &&
                (!Digest(expectedProducerImageSha256) || !Digest(expectedProducerSourceSnapshotSha256) ||
                 !EqualDigest(producerImageSha256 ?? "", expectedProducerImageSha256) ||
                 !EqualDigest(producerSourceSnapshotSha256 ?? "", expectedProducerSourceSnapshotSha256!))))
            throw new InvalidDataException("Core receipt producer image/source snapshot differs from the isolated host runtime identity.");
        if (schema != Schema || status != "CandidateOnly" || !EqualDigest(requestSha, expectedRequestSha256))
            throw new InvalidDataException("Core receipt schema, status, or exact request digest does not match.");

        string profile = String(root, "profileId", 128);
        string configuration = String(root, "configuration", 32);
        string targetFramework = String(root, "targetFramework", 64);
        string producerVersion = String(root, "producerVersion", 64);
        if (profile != "hwp-scalar-v1" || configuration is not ("ExplicitFilesOnly" or "Debug" or "Release") ||
            targetFramework is not ("unspecified" or "net10.0" or "net11.0") || producerVersion.Length == 0)
            throw new InvalidDataException("Core receipt profile or toolchain selection is unsupported.");

        CheckArrayBound(root, "rootResolution", 60);
        CheckArrayBound(root, "generatedSources", 2048, required: false);
        CheckArrayBound(root, "generatorObservations", 64, required: false);

        JsonElement designIndex = Object(root, "designIndex");
        string indexSchema = String(designIndex, "schema", 96);
        string indexId = String(designIndex, "artifactId", 128);
        string indexSha = DigestString(designIndex, "sha256");
        string defaultRoot = String(designIndex, "defaultRootId", 128);
        JsonElement receiptRoots = Property(designIndex, "roots");
        if (indexSchema is not (CSharpHlsDesignIndexReader.SchemaV2 or CSharpHlsDesignIndexReader.SchemaV3) ||
            indexId != CSharpHlsDesignIndexReader.ArtifactId ||
            receiptRoots.ValueKind != JsonValueKind.Array || receiptRoots.GetArrayLength() is < 1 or > 60)
            throw new InvalidDataException("Core receipt design-index identity is invalid.");

        StudioArtifactInspection indexArtifact = ExactArtifact(session, indexId, StudioArtifactKind.CandidateRunProvenance,
            indexSha, studioSnapshotSha);
        StudioCSharpHlsDesignIndex loadedIndex = session.CSharpHlsDesignIndex ??
            throw new InvalidDataException("Loaded publication has no admitted C# HLS design index.");
        if (!EqualDigest(snapshotSha, loadedIndex.SnapshotSha256) || defaultRoot != loadedIndex.DefaultRootId ||
            !EqualDigest(manifestSha, session.ProjectManifestSha256))
            throw new InvalidDataException("Core receipt does not identify this loaded request snapshot, root index, or manifest bytes.");

        JsonElement hwir = Object(root, "hwir");
        string hwirId = String(hwir, "artifactId", 128);
        string hwirSha = DigestString(hwir, "previewSha256");
        _ = ExactArtifact(session, hwirId, StudioArtifactKind.HardwareIr, hwirSha, studioSnapshotSha);
        JsonElement sourceMap = Object(root, "sourceMap");
        _ = ExactArtifact(session, String(sourceMap, "artifactId", 128), StudioArtifactKind.SourceMap,
            DigestString(sourceMap, "previewSha256"), studioSnapshotSha);
        JsonElement classification = Object(root, "sourceClassification");
        _ = ExactArtifact(session, String(classification, "artifactId", 128), StudioArtifactKind.CandidateRunProvenance,
            DigestString(classification, "sha256"), studioSnapshotSha);

        JsonElement rtl = Object(root, "rtl");
        string rtlStatus = String(rtl, "status", 64);
        string rtlMapping = String(rtl, "mapping", 64);
        string? defaultRtlId = NullableString(rtl, "artifactId", 128);
        string? defaultRtlSha = NullableDigest(rtl, "sha256");
        StudioCSharpHlsRoot admittedDefaultRoot = loadedIndex.Roots.SingleOrDefault(item => item.RootId == defaultRoot) ??
            throw new InvalidDataException("Core receipt default root is absent from the loaded design index.");
        if (rtlStatus is not ("CandidateOnly" or "NotRun" or "Refused") ||
            rtlMapping is not ("Unmapped" or "ExactLocationCandidate") || rtlMapping != admittedDefaultRoot.RtlMapping ||
            (defaultRtlId is null) != (defaultRtlSha is null))
            throw new InvalidDataException("Core receipt RTL status or artifact identity is invalid.");
        if (defaultRtlId is not null)
            _ = ExactArtifact(session, defaultRtlId, StudioArtifactKind.SystemVerilog, defaultRtlSha!, studioSnapshotSha);

        JsonElement verification = Object(root, "verification");
        if (String(verification, "status", 64) != "NotRun" ||
            verification.GetProperty("independentlyVerified").ValueKind != JsonValueKind.False)
            throw new InvalidDataException("Core receipt cannot promote independent verification.");

        List<string> rtlIds = new();
        HashSet<string> seenRoots = new(StringComparer.Ordinal);
        foreach (JsonElement receiptRoot in receiptRoots.EnumerateArray())
        {
            string rootId = String(receiptRoot, "rootId", 128);
            if (!seenRoots.Add(rootId)) throw new InvalidDataException("Core receipt repeats a design root.");
            StudioCSharpHlsRoot admittedRoot = loadedIndex.Roots.SingleOrDefault(item => item.RootId == rootId) ??
                throw new InvalidDataException("Core receipt design root is absent from the loaded design index.");
            string rootStatus = String(receiptRoot, "status", 64);
            string? rootHwirId = NullableString(receiptRoot, "designArtifactId", 128);
            string? rootHwirSha = NullableDigest(receiptRoot, "designArtifactSha256");
            string rootRtlStatus = String(receiptRoot, "rtlStatus", 64);
            string? rootRtlMapping = null;
            if (receiptRoot.TryGetProperty("rtlMapping", out JsonElement rootMappingValue))
            {
                if (rootMappingValue.ValueKind != JsonValueKind.String)
                    throw new InvalidDataException("Core receipt root RTL mapping is malformed.");
                rootRtlMapping = rootMappingValue.GetString();
            }
            string? rootRtlId = NullableString(receiptRoot, "rtlArtifactId", 128);
            string? rootRtlSha = NullableDigest(receiptRoot, "rtlArtifactSha256");
            if (rootStatus != admittedRoot.Status || rootHwirId != admittedRoot.HwirArtifactId ||
                !OptionalDigestEquals(rootHwirSha, admittedRoot.HwirSha256) || rootRtlStatus != admittedRoot.RtlStatus ||
                (rootRtlMapping is not null && rootRtlMapping != admittedRoot.RtlMapping) ||
                (loadedIndex.Schema == CSharpHlsDesignIndexReader.SchemaV3 && rootRtlMapping is null) ||
                rootRtlId != admittedRoot.RtlArtifactId || !OptionalDigestEquals(rootRtlSha, admittedRoot.RtlSha256))
                throw new InvalidDataException("Core receipt root artifact links differ from the loaded design index.");
            if (rootRtlId is not null)
            {
                _ = ExactArtifact(session, rootRtlId, StudioArtifactKind.SystemVerilog, rootRtlSha!, studioSnapshotSha);
                rtlIds.Add(rootRtlId);
            }
        }
        if (seenRoots.Count != loadedIndex.Roots.Count || !seenRoots.Contains(defaultRoot))
            throw new InvalidDataException("Core receipt root inventory is incomplete or has no default root.");

        StudioCSharpHlsPublicationEvidence? publicationEvidence = null;
        if (session.Artifacts.Any(item => item.Artifact.Id == CSharpHlsPublicationEvidenceReader.ArtifactId &&
                                          item.Artifact.Kind == StudioArtifactKind.CandidateRunProvenance))
        {
            if (producerImageSha256 is null || producerSourceSnapshotSha256 is null ||
                expectedProducerImageSha256 is null || expectedProducerSourceSnapshotSha256 is null)
                throw new InvalidDataException("Atomic C# HLS publication evidence requires externally expected producer image/source pins.");
            publicationEvidence = CSharpHlsPublicationEvidenceReader.Read(session, requestSha,
                expectedProducerImageSha256, expectedProducerSourceSnapshotSha256);
            if (!OptionalDigestEquals(publicationEvidence.CaptureSha256, captureSha) ||
                !EqualDigest(publicationEvidence.SnapshotSha256, snapshotSha) ||
                !EqualDigest(publicationEvidence.CompanionSha256, companionSha) ||
                publicationEvidence.RootId != defaultRoot)
                throw new InvalidDataException("Atomic C# HLS publication evidence differs from the post-publication receipt snapshot, companion, capture, or root.");
        }
        _ = indexArtifact;
        return new(requestSha, captureSha, snapshotSha, manifestSha, studioSnapshotSha, profile, configuration,
            targetFramework, producerVersion, producerImageSha256, producerSourceSnapshotSha256,
            defaultRoot, rtlIds.Count > 0 || defaultRtlId is not null,
            Array.AsReadOnly(rtlIds.Distinct(StringComparer.Ordinal).ToArray()), publicationEvidence);
    }

    private static StudioArtifactInspection ExactArtifact(StudioWorkspaceSession session, string id,
        StudioArtifactKind kind, string sha, string snapshotSha)
    {
        StudioArtifactInspection[] rows = session.Artifacts.Where(item => item.Artifact.Id == id && item.Artifact.Kind == kind).Take(2).ToArray();
        if (rows.Length != 1 || !EqualDigest(rows[0].ActualSha256, sha) || !rows[0].HasDeclaredDigest ||
            rows[0].Artifact.ByteLength != rows[0].ActualSize ||
            !rows[0].Artifact.RelativePath.StartsWith("snapshots/" + snapshotSha + "/", StringComparison.Ordinal))
            throw new InvalidDataException("Core receipt artifact does not link to exactly one inspected artifact in the loaded snapshot: " + id);
        StudioArtifactReference[] manifestRows = session.Project.Artifacts.Where(item => item.Id == id && item.Kind == kind).Take(2).ToArray();
        if (manifestRows.Length != 1 || manifestRows[0].ByteLength != rows[0].ActualSize ||
            !EqualDigest(manifestRows[0].Sha256, sha) || manifestRows[0].RelativePath != rows[0].Artifact.RelativePath)
            throw new InvalidDataException("Core receipt artifact is not an exact member of the loaded manifest: " + id);
        return rows[0];
    }

    private static void CheckArrayBound(JsonElement parent, string name, int maximum, bool required = true)
    {
        if (!parent.TryGetProperty(name, out JsonElement value))
        {
            if (required) throw new InvalidDataException("Core receipt is missing " + name + ".");
            return;
        }
        if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() > maximum)
            throw new InvalidDataException("Core receipt array exceeds its bound: " + name);
    }

    private static void RequireObject(JsonElement value, HashSet<string> allowed, IReadOnlyList<string> required)
    {
        if (value.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Core receipt root must be an object.");
        foreach (JsonProperty property in value.EnumerateObject())
            if (!allowed.Contains(property.Name)) throw new InvalidDataException("Core receipt contains an unsupported field: " + property.Name);
        foreach (string name in required)
            if (!value.TryGetProperty(name, out _)) throw new InvalidDataException("Core receipt is missing " + name + ".");
    }

    private static void CheckUniqueObjects(JsonElement value, int depth)
    {
        if (depth > 32) throw new InvalidDataException("Core receipt nesting exceeds its bound.");
        if (value.ValueKind == JsonValueKind.Object)
        {
            HashSet<string> names = new(StringComparer.Ordinal);
            foreach (JsonProperty property in value.EnumerateObject())
            {
                if (!names.Add(property.Name)) throw new InvalidDataException("Core receipt contains a duplicate JSON member.");
                CheckUniqueObjects(property.Value, depth + 1);
            }
        }
        else if (value.ValueKind == JsonValueKind.Array)
            foreach (JsonElement item in value.EnumerateArray()) CheckUniqueObjects(item, depth + 1);
    }

    private static JsonElement Object(JsonElement parent, string name)
    {
        JsonElement value = Property(parent, name);
        return value.ValueKind == JsonValueKind.Object ? value : throw new InvalidDataException("Core receipt field is not an object: " + name);
    }
    private static JsonElement Property(JsonElement parent, string name) => parent.TryGetProperty(name, out JsonElement value)
        ? value : throw new InvalidDataException("Core receipt is missing " + name + ".");
    private static string String(JsonElement parent, string name, int max) =>
        Property(parent, name).ValueKind == JsonValueKind.String && Property(parent, name).GetString() is { } value && value.Length <= max
            ? value : throw new InvalidDataException("Core receipt string is invalid: " + name);
    private static string? NullableString(JsonElement parent, string name, int max)
    {
        JsonElement value = Property(parent, name);
        if (value.ValueKind == JsonValueKind.Null) return null;
        return value.ValueKind == JsonValueKind.String && value.GetString() is { } text && text.Length <= max
            ? text : throw new InvalidDataException("Core receipt nullable string is invalid: " + name);
    }
    private static string DigestString(JsonElement parent, string name)
    {
        string value = String(parent, name, 64);
        if (!Digest(value)) throw new InvalidDataException("Core receipt digest is invalid: " + name);
        return value;
    }
    private static string? NullableDigest(JsonElement parent, string name)
    {
        string? value = NullableString(parent, name, 64);
        if (value is not null && !Digest(value)) throw new InvalidDataException("Core receipt digest is invalid: " + name);
        return value;
    }
    private static bool Digest(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
    private static bool EqualDigest(string? left, string? right) => Digest(left) && Digest(right) &&
        CryptographicOperations.FixedTimeEquals(Convert.FromHexString(left!), Convert.FromHexString(right!));
    private static bool OptionalDigestEquals(string? left, string? right) => left is null || right is null
        ? left is null && right is null : EqualDigest(left, right);
}
