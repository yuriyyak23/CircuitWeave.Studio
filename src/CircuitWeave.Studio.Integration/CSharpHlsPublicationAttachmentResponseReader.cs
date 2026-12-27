using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Integration;

/// <summary>Validated, candidate-only result of Core's post-publication RTL lineage attachment command.</summary>
public sealed record StudioCSharpHlsPublicationAttachmentResponse(
    string RequestSha256, string ProducerImageSha256, string ProducerSourceSnapshotSha256,
    string SnapshotSha256, string AtomicReceiptSha256, string PublicationEvidenceSha256,
    StudioCSharpHlsPublicationEvidence Evidence);

/// <summary>Reads the bounded attach command response; it does not treat it as a producer execution receipt.</summary>
public static class CSharpHlsPublicationAttachmentResponseReader
{
    public const int MaximumResponseBytes = 16 * 1024;
    public const int MaximumAtomicReceiptBytes = 64 * 1024;
    private const string AtomicSchema = "circuitweave.csharp-hls-atomic-receipt/v6";

    public static StudioCSharpHlsPublicationAttachmentResponse Read(
        StudioWorkspaceSession session, ReadOnlySpan<byte> responseBytes,
        string expectedRequestSha256, string expectedProducerImageSha256,
        string expectedProducerSourceSnapshotSha256)
    {
        try { return ReadCore(session, responseBytes, expectedRequestSha256, expectedProducerImageSha256, expectedProducerSourceSnapshotSha256); }
        catch (InvalidDataException) { throw; }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException or ArgumentException or IOException)
        { throw new InvalidDataException("Attach response or admitted publication is malformed.", ex); }
    }

    private static StudioCSharpHlsPublicationAttachmentResponse ReadCore(
        StudioWorkspaceSession session, ReadOnlySpan<byte> responseBytes,
        string expectedRequestSha256, string expectedProducerImageSha256,
        string expectedProducerSourceSnapshotSha256)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (responseBytes.Length is < 1 or > MaximumResponseBytes)
            throw new InvalidDataException("Attach response is empty or exceeds its byte bound.");
        using JsonDocument document = JsonDocument.Parse(responseBytes.ToArray(), new JsonDocumentOptions { MaxDepth = 8 });
        JsonElement root = document.RootElement;
        EnsureUniqueProperties(root, "attach response");
        string[] baseFields = ["status", "code", "publication", "studioSnapshot", "publicationEvidence", "atomicReceipt", "rtl", "verification"];
        bool hasVerifierAttestation = root.TryGetProperty("externalVerifierAttestation", out JsonElement verifierAttestation);
        if (hasVerifierAttestation) ExactFields(root, [.. baseFields, "externalVerifierAttestation"]);
        else ExactFields(root, baseFields);
        if (hasVerifierAttestation)
        {
            ExactFields(verifierAttestation, "validated", "artifactId");
            if (verifierAttestation.GetProperty("validated").ValueKind != JsonValueKind.True ||
                verifierAttestation.GetProperty("artifactId").GetString() != "csharp-hls-independent-verifier-attestation")
                throw new InvalidDataException("Attach response external verifier attestation pin is malformed.");
        }
        RequireText(root, "status", "CandidateOnly");
        RequireText(root, "code", "CWHLS0000");
        string publication = GetText(root, "publication");
        if (!Path.IsPathFullyQualified(publication) || !Path.GetFullPath(publication).Equals(Path.GetFullPath(session.ProjectPath), StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Attach response publication path does not identify the loaded Studio session.");
        string snapshot = Digest(GetText(root, "studioSnapshot"));
        JsonElement verification = root.GetProperty("verification");
        ExactFields(verification, "status", "independentlyVerified");
        RequireText(verification, "status", "NotRun");
        if (!verification.TryGetProperty("independentlyVerified", out JsonElement independent) || independent.ValueKind != JsonValueKind.False)
            throw new InvalidDataException("Attach response must preserve the NotRun verification state.");
        JsonElement rtl = root.GetProperty("rtl");
        ExactFields(rtl, "mapping");
        RequireText(rtl, "mapping", "ExactLocationCandidate");
        string evidencePin = ReadPin(root.GetProperty("publicationEvidence"), "circuitweave.csharp-hls-publication-evidence/v4", CSharpHlsPublicationEvidenceReader.ArtifactId);
        string atomicPin = ReadPin(root.GetProperty("atomicReceipt"), AtomicSchema, "csharp-hls-atomic-receipt");

        StudioArtifactInspection atomic = FindArtifact(session, "csharp-hls-atomic-receipt", StudioArtifactKind.CandidateRunProvenance);
        CheckArtifact(atomic, MaximumAtomicReceiptBytes, atomicPin, snapshot);
        byte[] atomicBytes = ReadBounded(atomic.AbsolutePath, MaximumAtomicReceiptBytes);
        if (!Sha(atomicBytes).Equals(atomicPin, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Atomic receipt bytes changed after loader admission.");
        using JsonDocument receiptDoc = JsonDocument.Parse(atomicBytes, new JsonDocumentOptions { MaxDepth = 16 });
        JsonElement receipt = receiptDoc.RootElement;
        EnsureUniqueProperties(receipt, "atomic receipt");
        ExactFields(receipt, "schema", "status", "verificationStatus", "requestSha256", "captureSha256", "producerImageSha256",
            "producerSourceSnapshotSha256", "snapshotSha256", "companionSha256", "sourceInventory", "capturedSources",
            "sourceClassification", "rootId", "canonicalHwirSha256", "hwir", "designIndex", "rtlStatus", "rtlMapping",
            "rtl", "rtlLocationMap", "backendEmission", "sourceHwirRtlEvidence");
        RequireText(receipt, "schema", AtomicSchema);
        RequireText(receipt, "status", "CandidateOnly");
        RequireText(receipt, "verificationStatus", "NotRun");
        string receiptSnapshot = Digest(GetText(receipt, "snapshotSha256"));
        string expectedSnapshotSegment = "snapshots/" + snapshot + "/";
        if (!atomic.Artifact.RelativePath.Replace('\\', '/').StartsWith(expectedSnapshotSegment, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Attach response snapshot does not identify the loaded content-addressed snapshot.");
        string request = Digest(GetText(receipt, "requestSha256"));
        string image = Digest(GetText(receipt, "producerImageSha256"));
        string source = Digest(GetText(receipt, "producerSourceSnapshotSha256"));
        CheckExpected(request, expectedRequestSha256, "request");
        CheckExpected(image, expectedProducerImageSha256, "producer image");
        CheckExpected(source, expectedProducerSourceSnapshotSha256, "producer source snapshot");
        foreach (string field in new[] { "sourceInventory", "capturedSources", "sourceClassification", "hwir", "designIndex", "rtl", "rtlLocationMap", "backendEmission", "sourceHwirRtlEvidence" })
            CheckReceiptPin(session, receipt, field, snapshot);

        StudioCSharpHlsPublicationEvidence evidence = CSharpHlsPublicationEvidenceReader.Read(
            session, request, image, source);
        if (evidence.Schema != CSharpHlsPublicationEvidenceReader.SchemaV4 ||
            evidence.SnapshotSha256 != receiptSnapshot || evidence.RtlMapping != "ExactLocationCandidate" || evidence.RtlStatus != "CandidateOnly" ||
            evidence.SourceHwirRtlEvidence is null || !evidence.SourceHwirRtlEvidence.Sha256.Equals(GetNestedSha(receipt, "sourceHwirRtlEvidence"), StringComparison.OrdinalIgnoreCase) ||
            !OptionalDigestMatches(receipt, "captureSha256", evidence.CaptureSha256) ||
            !Digest(GetText(receipt, "companionSha256")).Equals(evidence.CompanionSha256, StringComparison.OrdinalIgnoreCase) ||
            GetText(receipt, "rtlStatus") != evidence.RtlStatus || GetText(receipt, "rtlMapping") != evidence.RtlMapping ||
            GetText(receipt, "rootId") != evidence.RootId ||
            !Digest(GetText(receipt, "canonicalHwirSha256")).Equals(evidence.CanonicalHwirSha256, StringComparison.OrdinalIgnoreCase) ||
            !PinMatches(receipt, "sourceInventory", evidence.SourceInventory) || !PinMatches(receipt, "capturedSources", evidence.CapturedSources) ||
            !PinMatches(receipt, "sourceClassification", evidence.SourceClassification) || !PinMatches(receipt, "hwir", evidence.Hwir) ||
            !PinMatches(receipt, "designIndex", evidence.DesignIndex) || !PinMatches(receipt, "rtl", evidence.Rtl) ||
            !PinMatches(receipt, "rtlLocationMap", evidence.RtlLocationMap) || !PinMatches(receipt, "sourceHwirRtlEvidence", evidence.SourceHwirRtlEvidence))
            throw new InvalidDataException("Publication evidence does not establish the candidate-only v6 attachment in the loaded snapshot.");
        StudioArtifactInspection evidenceArtifact = FindArtifact(session, CSharpHlsPublicationEvidenceReader.ArtifactId, StudioArtifactKind.CandidateRunProvenance);
        CheckArtifact(evidenceArtifact, CSharpHlsPublicationEvidenceReader.MaximumBytes, evidencePin, snapshot);
        StudioArtifactInspection emissionArtifact = FindArtifact(session, "csharp-hls-backend-emission-evidence", StudioArtifactKind.CandidateRunProvenance);
        ValidateBackendEmission(emissionArtifact, evidence, GetText(receipt, "rootId"));
        return new(request, image, source, snapshot, atomicPin, evidencePin, evidence);
    }

    private static void CheckReceiptPin(StudioWorkspaceSession session, JsonElement receipt, string field, string snapshot)
    {
        if (!receipt.TryGetProperty(field, out JsonElement pin) || pin.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Atomic receipt pin is missing: " + field);
        ExactFields(pin, "artifactId", "sha256");
        string id = GetText(pin, "artifactId"); string sha = Digest(GetText(pin, "sha256"));
        StudioArtifactKind kind = field switch
        {
            "sourceInventory" => StudioArtifactKind.SourceInventory,
            "capturedSources" => StudioArtifactKind.CapturedSources,
            "hwir" => StudioArtifactKind.HardwareIr,
            "rtl" => StudioArtifactKind.SystemVerilog,
            _ => StudioArtifactKind.CandidateRunProvenance
        };
        StudioArtifactInspection artifact = FindArtifact(session, id, kind);
        CheckArtifact(artifact, 32 * 1024 * 1024, sha, snapshot);
    }

    private static StudioArtifactInspection FindArtifact(StudioWorkspaceSession session, string id, StudioArtifactKind expectedKind)
    {
        StudioArtifactInspection[] found = session.Artifacts.Where(a => a.Artifact.Id == id && a.Artifact.Kind == expectedKind).Take(2).ToArray();
        StudioArtifactReference[] manifest = session.Project.Artifacts.Where(a => a.Id == id && a.Kind == expectedKind).Take(2).ToArray();
        if (found.Length != 1 || manifest.Length != 1 || manifest[0] != found[0].Artifact)
            throw new InvalidDataException("Loaded publication must contain exactly one manifest-pinned artifact: " + id);
        return found[0];
    }

    private static void CheckArtifact(StudioArtifactInspection artifact, int maxBytes, string expectedSha, string? expectedSnapshot = null)
    {
        if (!artifact.HasDeclaredDigest || artifact.ActualSize is < 1 || artifact.ActualSize > maxBytes ||
            artifact.Artifact.ByteLength != artifact.ActualSize || !Digest(artifact.Artifact.Sha256 ?? "").Equals(expectedSha, StringComparison.OrdinalIgnoreCase) ||
            !Digest(artifact.ActualSha256).Equals(expectedSha, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Pinned publication artifact does not match its admitted bytes: " + artifact.Artifact.Id);
        if (expectedSnapshot is not null && !artifact.Artifact.RelativePath.Replace('\\', '/').StartsWith("snapshots/" + expectedSnapshot + "/", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Pinned artifact is outside the response content-addressed snapshot: " + artifact.Artifact.Id);
        byte[] current = ReadBounded(artifact.AbsolutePath, maxBytes);
        if (current.LongLength != artifact.ActualSize || !Sha(current).Equals(expectedSha, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Pinned publication artifact bytes changed after loader admission: " + artifact.Artifact.Id);
    }

    private static byte[] ReadBounded(string path, int max)
    {
        using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length is < 1 || stream.Length > max) throw new InvalidDataException("Pinned artifact exceeds its read bound.");
        long expectedLength = stream.Length;
        byte[] bytes = new byte[checked((int)expectedLength)];
        stream.ReadExactly(bytes);
        if (stream.Length != expectedLength || stream.ReadByte() != -1)
            throw new InvalidDataException("Pinned artifact changed length while being read.");
        return bytes;
    }

    private static string ReadPin(JsonElement pin, string schema, string id)
    { ExactFields(pin, "schema", "artifactId", "sha256"); RequireText(pin, "schema", schema); RequireText(pin, "artifactId", id); return Digest(GetText(pin, "sha256")); }
    private static string GetNestedSha(JsonElement receipt, string field) => Digest(GetText(receipt.GetProperty(field), "sha256"));
    private static bool PinMatches(JsonElement receipt, string field, StudioCSharpHlsPublicationArtifactPin? expected)
    {
        if (expected is null) return false;
        JsonElement pin = receipt.GetProperty(field);
        return GetText(pin, "artifactId") == expected.ArtifactId &&
            Digest(GetText(pin, "sha256")).Equals(expected.Sha256, StringComparison.OrdinalIgnoreCase);
    }
    private static void ValidateBackendEmission(StudioArtifactInspection artifact,
        StudioCSharpHlsPublicationEvidence evidence, string rootId)
    {
        CheckArtifact(artifact, MaximumAtomicReceiptBytes, artifact.ActualSha256);
        byte[] bytes = ReadBounded(artifact.AbsolutePath, MaximumAtomicReceiptBytes);
        using JsonDocument document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 8 });
        JsonElement row = document.RootElement;
        EnsureUniqueProperties(row, "backend emission evidence");
        ExactFields(row, "schema", "status", "rootId", "contractVersion", "moduleName", "hwir", "scalarAdmissionSha256",
            "mlirSha256", "firtoolVersion", "firtoolSha256", "fileListPath", "fileListSha256", "versionAuditSha256",
            "exportAuditSha256", "loweringDigest", "rtl");
        RequireText(row, "schema", "circuitweave.csharp-hls-backend-emission-evidence/v1");
        RequireText(row, "status", "CandidateOnly");
        if (GetText(row, "rootId") != rootId) throw new InvalidDataException("Backend emission evidence names a different selected root.");
        JsonElement hwir = row.GetProperty("hwir");
        ExactFields(hwir, "artifactId", "sha256");
        JsonElement rtl = row.GetProperty("rtl");
        ExactFields(rtl, "artifactId", "sha256");
        if (!PinMatches(hwir, evidence.Hwir) || !PinMatches(rtl, evidence.Rtl))
            throw new InvalidDataException("Backend emission evidence does not bind the evidence reader's HWIR and RTL artifacts.");
        foreach (string field in new[] { "scalarAdmissionSha256", "mlirSha256", "firtoolSha256", "fileListSha256", "versionAuditSha256", "exportAuditSha256", "loweringDigest" })
            _ = Digest(GetText(row, field));
    }
    private static bool PinMatches(JsonElement pin, StudioCSharpHlsPublicationArtifactPin? expected) => expected is not null &&
        GetText(pin, "artifactId") == expected.ArtifactId &&
        Digest(GetText(pin, "sha256")).Equals(expected.Sha256, StringComparison.OrdinalIgnoreCase);
    private static bool OptionalDigestMatches(JsonElement receipt, string field, string? expected)
    {
        JsonElement value = receipt.GetProperty(field);
        if (value.ValueKind == JsonValueKind.Null) return expected is null;
        return value.ValueKind == JsonValueKind.String && expected is not null &&
            Digest(value.GetString()!).Equals(expected, StringComparison.OrdinalIgnoreCase);
    }
    private static string GetText(JsonElement value, string name) => value.TryGetProperty(name, out JsonElement item) && item.ValueKind == JsonValueKind.String ? item.GetString()! : throw new InvalidDataException("Attach response field is missing or invalid: " + name);
    private static void RequireText(JsonElement value, string name, string expected) { if (!string.Equals(GetText(value, name), expected, StringComparison.Ordinal)) throw new InvalidDataException("Attach response field has an unsupported value: " + name); }
    private static string Digest(string value) { if (value.Length != 64 || !value.All(Uri.IsHexDigit)) throw new InvalidDataException("A SHA-256 pin is malformed."); return value.ToLowerInvariant(); }
    private static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    private static void CheckExpected(string actual, string expected, string label) { if (!Digest(actual).Equals(Digest(expected), StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Attachment does not match the host-pinned " + label + "."); }
    private static void ExactFields(JsonElement value, params string[] expected)
    {
        if (value.ValueKind != JsonValueKind.Object || !value.EnumerateObject().Select(p => p.Name).ToHashSet(StringComparer.Ordinal).SetEquals(expected))
            throw new InvalidDataException("Attach response object fields do not match the versioned contract.");
    }
    private static void EnsureUniqueProperties(JsonElement value, string label)
    {
        if (value.ValueKind == JsonValueKind.Object)
        {
            HashSet<string> names = new(StringComparer.Ordinal);
            foreach (JsonProperty property in value.EnumerateObject())
            {
                if (!names.Add(property.Name)) throw new InvalidDataException(label + " contains a duplicate property: " + property.Name);
                EnsureUniqueProperties(property.Value, label);
            }
        }
        else if (value.ValueKind == JsonValueKind.Array)
            foreach (JsonElement item in value.EnumerateArray()) EnsureUniqueProperties(item, label);
    }
}
