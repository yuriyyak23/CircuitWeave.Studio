using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Integration;

public sealed record StudioCSharpHlsPublicationArtifactPin(string ArtifactId, string Sha256);

public sealed record StudioCSharpHlsPublicationEvidence(
    string RequestSha256,
    string? CaptureSha256,
    string ProducerImageSha256,
    string ProducerSourceSnapshotSha256,
    string SnapshotSha256,
    string CompanionSha256,
    StudioCSharpHlsPublicationArtifactPin SourceInventory,
    StudioCSharpHlsPublicationArtifactPin CapturedSources,
    StudioCSharpHlsPublicationArtifactPin SourceClassification,
    string RootId,
    string CanonicalHwirSha256,
    StudioCSharpHlsPublicationArtifactPin Hwir,
    StudioCSharpHlsPublicationArtifactPin DesignIndex,
    string RtlStatus,
    string RtlMapping,
    StudioCSharpHlsPublicationArtifactPin? Rtl,
    StudioCSharpHlsPublicationArtifactPin? RtlLocationMap = null);

/// <summary>Reads Core's bounded v1/v2 publication evidence against one admitted Studio session and host pins.</summary>
public static class CSharpHlsPublicationEvidenceReader
{
    public const string Schema = "circuitweave.csharp-hls-publication-evidence/v1";
    public const string SchemaV2 = "circuitweave.csharp-hls-publication-evidence/v2";
    public const string SchemaV3 = "circuitweave.csharp-hls-publication-evidence/v3";
    public const string ArtifactId = "csharp-hls-publication-evidence";
    public const int MaximumBytes = 64 * 1024;
    private const int MaximumSourceArtifactsBytes = 32 * 1024 * 1024;

    private static readonly HashSet<string> Fields = new(StringComparer.Ordinal)
    {
        "schema", "status", "verificationStatus", "requestSha256", "captureSha256",
        "producerImageSha256", "producerSourceSnapshotSha256", "snapshotSha256", "companionSha256",
        "sourceInventory", "capturedSources", "sourceClassification", "rootId", "canonicalHwirSha256",
        "hwir", "designIndex", "rtlStatus", "rtlMapping", "rtl"
    };
    private static readonly HashSet<string> FieldsV3 = new(Fields, StringComparer.Ordinal)
    {
        "rtlLocationMap"
    };

    public static StudioCSharpHlsPublicationEvidence Read(StudioWorkspaceSession session,
        string expectedRequestSha256, string expectedProducerImageSha256,
        string expectedProducerSourceSnapshotSha256)
    {
        ArgumentNullException.ThrowIfNull(session);
        RequireDigest(expectedRequestSha256, "expected request SHA-256");
        RequireDigest(expectedProducerImageSha256, "expected producer image SHA-256");
        RequireDigest(expectedProducerSourceSnapshotSha256, "expected producer source snapshot SHA-256");

        StudioArtifactInspection[] candidates = session.Artifacts.Where(item =>
            item.Artifact.Id == ArtifactId && item.Artifact.Kind == StudioArtifactKind.CandidateRunProvenance).Take(2).ToArray();
        if (candidates.Length != 1)
            throw new InvalidDataException("Loaded publication must contain exactly one C# HLS publication-evidence artifact.");

        StudioArtifactInspection evidenceArtifact = candidates[0];
        if (!evidenceArtifact.HasDeclaredDigest || evidenceArtifact.ActualSize is < 1 or > MaximumBytes ||
            evidenceArtifact.Artifact.ByteLength != evidenceArtifact.ActualSize ||
            !DigestEquals(evidenceArtifact.Artifact.Sha256, evidenceArtifact.ActualSha256))
            throw new InvalidDataException("C# HLS publication-evidence artifact is not bounded and hash-pinned in the loaded session.");
        StudioArtifactReference[] manifestEvidence = session.Project.Artifacts.Where(item =>
            item.Id == ArtifactId && item.Kind == StudioArtifactKind.CandidateRunProvenance).Take(2).ToArray();
        if (manifestEvidence.Length != 1 || manifestEvidence[0] != evidenceArtifact.Artifact)
            throw new InvalidDataException("C# HLS publication-evidence artifact is not an exact member of the loaded manifest.");

        byte[] bytes;
        using (FileStream stream = new(evidenceArtifact.AbsolutePath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            if (stream.Length is < 1 or > MaximumBytes || stream.Length != evidenceArtifact.ActualSize)
                throw new InvalidDataException("C# HLS publication-evidence bytes changed or exceed their bound.");
            bytes = new byte[checked((int)stream.Length)];
            stream.ReadExactly(bytes);
        }
        string actualEvidenceSha = Convert.ToHexString(SHA256.HashData(bytes));
        if (!DigestEquals(actualEvidenceSha, evidenceArtifact.ActualSha256))
            throw new InvalidDataException("C# HLS publication-evidence bytes changed after the Studio loader admitted them.");

        using JsonDocument document = JsonDocument.Parse(bytes, new JsonDocumentOptions
        { AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow, MaxDepth = 8 });
        JsonElement root = document.RootElement;
        CheckUnique(root);
        if (root.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("C# HLS publication-evidence root must be an object.");
        string schema = Text(root, "schema", 96);
        HashSet<string> expectedFields = schema == SchemaV3 ? FieldsV3 : Fields;
        if (root.EnumerateObject().Any(property => !expectedFields.Contains(property.Name)) ||
            expectedFields.Any(name => !root.TryGetProperty(name, out _)))
            throw new InvalidDataException("C# HLS publication-evidence fields are incomplete or unsupported.");
        if (schema is not (Schema or SchemaV2 or SchemaV3) || Text(root, "status", 64) != "CandidateOnly" ||
            Text(root, "verificationStatus", 64) != "NotRun")
            throw new InvalidDataException("C# HLS publication-evidence schema or status is not candidate-only v1/v3.");

        string requestSha = DigestField(root, "requestSha256");
        string? captureSha = root.GetProperty("captureSha256").ValueKind == JsonValueKind.Null
            ? null : DigestField(root, "captureSha256");
        string producerImageSha = DigestField(root, "producerImageSha256");
        string producerSourceSha = DigestField(root, "producerSourceSnapshotSha256");
        string snapshotSha = DigestField(root, "snapshotSha256");
        string companionSha = DigestField(root, "companionSha256");
        string canonicalHwirSha = DigestField(root, "canonicalHwirSha256");
        if (!DigestEquals(requestSha, expectedRequestSha256) ||
            !DigestEquals(producerImageSha, expectedProducerImageSha256) ||
            !DigestEquals(producerSourceSha, expectedProducerSourceSnapshotSha256))
            throw new InvalidDataException("C# HLS publication evidence differs from the host's expected request or producer identity.");

        StudioCSharpHlsPublicationArtifactPin sourceInventory = Pin(root, "sourceInventory");
        StudioCSharpHlsPublicationArtifactPin capturedSources = Pin(root, "capturedSources");
        StudioCSharpHlsPublicationArtifactPin sourceClassification = Pin(root, "sourceClassification");
        StudioCSharpHlsPublicationArtifactPin hwir = Pin(root, "hwir");
        StudioCSharpHlsPublicationArtifactPin designIndex = Pin(root, "designIndex");
        StudioCSharpHlsPublicationArtifactPin? rtl = root.GetProperty("rtl").ValueKind == JsonValueKind.Null
            ? null : Pin(root, "rtl");
        StudioCSharpHlsPublicationArtifactPin? rtlLocationMap = schema == SchemaV3 ? Pin(root, "rtlLocationMap") : null;
        string rootId = Text(root, "rootId", 128);
        string rtlStatus = Text(root, "rtlStatus", 64);
        string rtlMapping = Text(root, "rtlMapping", 64);
        if (rtlStatus is not ("CandidateOnly" or "NotRun" or "Refused") ||
            rtlMapping != "Unmapped" ||
            (rtlStatus == "CandidateOnly") != (rtl is not null))
            throw new InvalidDataException("C# HLS publication evidence mapping/version or verification status is invalid.");

        StudioCSharpHlsDesignIndex index = session.CSharpHlsDesignIndex ??
            throw new InvalidDataException("Loaded publication has no admitted C# HLS design index.");
        if (!DigestEquals(index.SnapshotSha256, snapshotSha) || !DigestEquals(index.CompanionSha256, companionSha))
            throw new InvalidDataException("C# HLS publication evidence snapshot or companion digest differs from the admitted design index.");
        StudioCSharpHlsRoot[] roots = index.Roots.Where(item => item.RootId == rootId).Take(2).ToArray();
        if (roots.Length != 1) throw new InvalidDataException("C# HLS publication evidence root is absent or ambiguous in the admitted design index.");
        StudioCSharpHlsRoot selected = roots[0];
        if (selected.Status != "CandidateHwirPublished" || selected.HwirArtifactId != hwir.ArtifactId ||
            !DigestEquals(selected.HwirSha256, hwir.Sha256) || !DigestEquals(selected.CanonicalHwirSha256, canonicalHwirSha) ||
            selected.RtlStatus != rtlStatus || selected.RtlMapping != rtlMapping ||
            selected.RtlArtifactId != rtl?.ArtifactId || !OptionalDigestEquals(selected.RtlSha256, rtl?.Sha256))
            throw new InvalidDataException("C# HLS publication evidence root and design-index artifact pins disagree.");

        if (sourceInventory.ArtifactId != "csharp-hls-source-inventory" ||
            capturedSources.ArtifactId != "csharp-hls-captured-sources" ||
            sourceClassification.ArtifactId != "csharp-hls-source-classification" ||
            designIndex.ArtifactId != CSharpHlsDesignIndexReader.ArtifactId)
            throw new InvalidDataException("C# HLS publication evidence uses an unsupported artifact identity.");

        string? snapshotDirectory = SnapshotDirectory(evidenceArtifact.Artifact.RelativePath);
        CheckArtifact(session, sourceInventory, StudioArtifactKind.SourceInventory, ref snapshotDirectory);
        CheckArtifact(session, capturedSources, StudioArtifactKind.CapturedSources, ref snapshotDirectory);
        ValidateSourceArtifactBindings(ReadArtifactBytes(session, sourceInventory, StudioArtifactKind.SourceInventory),
            ReadArtifactBytes(session, capturedSources, StudioArtifactKind.CapturedSources),
            sourceInventory.Sha256, captureSha);
        CheckArtifact(session, sourceClassification, StudioArtifactKind.CandidateRunProvenance, ref snapshotDirectory);
        CheckArtifact(session, hwir, StudioArtifactKind.HardwareIr, ref snapshotDirectory);
        CheckArtifact(session, designIndex, StudioArtifactKind.CandidateRunProvenance, ref snapshotDirectory);
        if (rtl is not null) CheckArtifact(session, rtl, StudioArtifactKind.SystemVerilog, ref snapshotDirectory);
        if (rtlLocationMap is not null)
        {
            CheckArtifact(session, rtlLocationMap, StudioArtifactKind.CandidateRunProvenance, ref snapshotDirectory);
            ValidateRtlLocationMap(session, rtlLocationMap, snapshotSha, companionSha, rootId,
                rtlStatus, rtlMapping, index, designIndex);
        }
        return new(requestSha, captureSha, producerImageSha, producerSourceSha, snapshotSha, companionSha,
            sourceInventory, capturedSources, sourceClassification, rootId, canonicalHwirSha,
            hwir, designIndex, rtlStatus, rtlMapping, rtl, rtlLocationMap);
    }

    private static void ValidateRtlLocationMap(StudioWorkspaceSession session,
        StudioCSharpHlsPublicationArtifactPin pin, string snapshotSha, string companionSha, string rootId,
        string rtlStatus, string rtlMapping, StudioCSharpHlsDesignIndex admittedIndex,
        StudioCSharpHlsPublicationArtifactPin designIndexPin)
    {
        if (pin.ArtifactId != CSharpHlsDesignIndexReader.LocationMapArtifactId)
            throw new InvalidDataException("C# HLS publication evidence uses an unsupported RTL location-map artifact identity.");
        byte[] mapBytes = ReadArtifactBytes(session, pin, StudioArtifactKind.CandidateRunProvenance);
        if (mapBytes.Length > 2 * 1024 * 1024)
            throw new InvalidDataException("C# HLS RTL location map exceeds its 2 MiB bound.");
        using JsonDocument document = JsonDocument.Parse(mapBytes, new JsonDocumentOptions
        { AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow, MaxDepth = 12 });
        JsonElement map = document.RootElement;
        CheckUnique(map);
        HashSet<string> fields = new(["schema", "snapshotSha256", "companionSha256", "roots"], StringComparer.Ordinal);
        if (map.ValueKind != JsonValueKind.Object || map.EnumerateObject().Any(property => !fields.Contains(property.Name)) ||
            fields.Any(name => !map.TryGetProperty(name, out _)) ||
            Text(map, "schema", 96) != CSharpHlsDesignIndexReader.LocationMapSchema ||
            !DigestEquals(DigestField(map, "snapshotSha256"), snapshotSha) ||
            !DigestEquals(DigestField(map, "companionSha256"), companionSha) ||
            !DigestEquals(snapshotSha, admittedIndex.SnapshotSha256) ||
            !DigestEquals(companionSha, admittedIndex.CompanionSha256))
            throw new InvalidDataException("C# HLS RTL location-map identity differs from publication evidence or the admitted design index.");
        JsonElement roots = map.GetProperty("roots");
        if (roots.ValueKind != JsonValueKind.Array || roots.GetArrayLength() is < 1 or > 60 ||
            roots.GetArrayLength() != admittedIndex.Roots.Count)
            throw new InvalidDataException("C# HLS RTL location-map root inventory differs from the admitted design index.");
        JsonElement[] selectedRows = roots.EnumerateArray().Where(row =>
            row.ValueKind == JsonValueKind.Object && row.TryGetProperty("rootId", out JsonElement id) &&
            id.ValueKind == JsonValueKind.String && id.GetString() == rootId).Take(2).ToArray();
        if (selectedRows.Length != 1 || Text(selectedRows[0], "status", 64) != rtlMapping)
            throw new InvalidDataException("C# HLS RTL location map selected root is absent, ambiguous, or has a different mapping.");
        StudioCSharpHlsRoot[] selectedRoots = admittedIndex.Roots.Where(item => item.RootId == rootId).Take(2).ToArray();
        if (selectedRoots.Length != 1 || selectedRoots[0].RtlStatus != rtlStatus ||
            selectedRoots[0].RtlMapping != rtlMapping ||
            (rtlMapping == "ExactLocationCandidate" &&
                (rtlStatus != "CandidateOnly" || selectedRoots[0].RtlArtifactId is null ||
                 selectedRoots[0].RtlSha256 is null || selectedRoots[0].ExactRtlLocation is null)))
            throw new InvalidDataException("C# HLS RTL location map selected root differs from its design-index row or lacks candidate RTL.");

        StudioArtifactInspection[] indexArtifacts = session.Artifacts.Where(item =>
            item.Artifact.Id == designIndexPin.ArtifactId && item.Artifact.Kind == StudioArtifactKind.CandidateRunProvenance).Take(2).ToArray();
        if (indexArtifacts.Length != 1)
            throw new InvalidDataException("C# HLS publication evidence cannot revalidate its design-index artifact.");
        byte[] indexBytes = ReadArtifactBytes(session, designIndexPin, StudioArtifactKind.CandidateRunProvenance);
        StudioCSharpHlsDesignIndex revalidated = CSharpHlsDesignIndexReader.Read(indexBytes,
            session.Artifacts, mapBytes, session.CapturedSourceTexts, session.RtlPreviews, session.SourceInventory);
        if (revalidated.Schema != admittedIndex.Schema || !DigestEquals(revalidated.SnapshotSha256, admittedIndex.SnapshotSha256) ||
            !DigestEquals(revalidated.CompanionSha256, admittedIndex.CompanionSha256) ||
            revalidated.DefaultRootId != admittedIndex.DefaultRootId ||
            revalidated.Roots.Count != admittedIndex.Roots.Count ||
            revalidated.Roots.Zip(admittedIndex.Roots).Any(pair => pair.First.RootId != pair.Second.RootId ||
                pair.First.RtlStatus != pair.Second.RtlStatus || pair.First.RtlMapping != pair.Second.RtlMapping ||
                pair.First.RtlArtifactId != pair.Second.RtlArtifactId ||
                !OptionalDigestEquals(pair.First.RtlSha256, pair.Second.RtlSha256)))
            throw new InvalidDataException("C# HLS RTL location map does not match the fully validated design-index rows.");
    }

    private static void CheckArtifact(StudioWorkspaceSession session, StudioCSharpHlsPublicationArtifactPin pin,
        StudioArtifactKind kind, ref string? snapshotDirectory)
    {
        StudioArtifactInspection[] inspected = session.Artifacts.Where(item =>
            item.Artifact.Id == pin.ArtifactId && item.Artifact.Kind == kind).Take(2).ToArray();
        StudioArtifactReference[] manifest = session.Project.Artifacts.Where(item =>
            item.Id == pin.ArtifactId && item.Kind == kind).Take(2).ToArray();
        if (inspected.Length != 1 || manifest.Length != 1 || !inspected[0].HasDeclaredDigest ||
            !DigestEquals(inspected[0].ActualSha256, pin.Sha256) ||
            !DigestEquals(inspected[0].Artifact.Sha256, pin.Sha256) ||
            inspected[0].Artifact.ByteLength != inspected[0].ActualSize ||
            manifest[0] != inspected[0].Artifact)
            throw new InvalidDataException("C# HLS publication evidence does not identify one exact loaded artifact: " + pin.ArtifactId);
        string relative = inspected[0].Artifact.RelativePath;
        string directory = SnapshotDirectory(relative);
        if (!string.Equals(snapshotDirectory, directory, StringComparison.Ordinal))
            throw new InvalidDataException("C# HLS evidence artifact links cross immutable Studio snapshots.");
    }

    private static byte[] ReadArtifactBytes(StudioWorkspaceSession session,
        StudioCSharpHlsPublicationArtifactPin pin, StudioArtifactKind kind)
    {
        StudioArtifactInspection inspected = session.Artifacts.Single(item =>
            item.Artifact.Id == pin.ArtifactId && item.Artifact.Kind == kind);
        using FileStream stream = new(inspected.AbsolutePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length is < 1 or > MaximumSourceArtifactsBytes || stream.Length != inspected.ActualSize)
            throw new InvalidDataException("C# HLS source evidence artifact changed or exceeds its bound: " + pin.ArtifactId);
        byte[] bytes = new byte[checked((int)stream.Length)];
        stream.ReadExactly(bytes);
        if (!DigestEquals(Convert.ToHexString(SHA256.HashData(bytes)), pin.Sha256))
            throw new InvalidDataException("C# HLS source evidence artifact changed after the Studio loader admitted it: " + pin.ArtifactId);
        return bytes;
    }

    /// <summary>Verifies the manifest-pinned inventory/captured-bytes relationship before either artifact is used as producer evidence.</summary>
    public static void ValidateSourceArtifactBindings(ReadOnlyMemory<byte> inventoryBytes, ReadOnlyMemory<byte> capturedBytes,
        string inventorySha256, string? expectedCaptureSha256)
    {
        if (expectedCaptureSha256 is not null && !Digest(expectedCaptureSha256))
            throw new InvalidDataException("C# HLS publication capture SHA-256 is invalid.");
        if (!Digest(inventorySha256) || !DigestEquals(Convert.ToHexString(SHA256.HashData(inventoryBytes.Span)), inventorySha256))
            throw new InvalidDataException("C# HLS source-inventory bytes differ from their publication pin.");
        using JsonDocument inventoryDocument = JsonDocument.Parse(inventoryBytes,
            new JsonDocumentOptions { AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow, MaxDepth = 32 });
        using JsonDocument capturedDocument = JsonDocument.Parse(capturedBytes,
            new JsonDocumentOptions { AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow, MaxDepth = 8 });
        JsonElement inventory = inventoryDocument.RootElement;
        JsonElement captured = capturedDocument.RootElement;
        CheckUnique(inventory);
        CheckUnique(captured);
        if (inventory.ValueKind != JsonValueKind.Object ||
            Text(inventory, "schema", 128) != "circuitweave.source-coverage-index/v1" ||
            captured.ValueKind != JsonValueKind.Object ||
            Text(captured, "schema", 96) != "circuitweave.captured-sources/v1" ||
            !DigestEquals(Text(captured, "inventorySha256", 64), inventorySha256))
            throw new InvalidDataException("C# HLS captured-source inventory identity differs from its manifest-pinned inventory artifact.");

        if (!inventory.TryGetProperty("captureVerification", out JsonElement verification) ||
            verification.ValueKind != JsonValueKind.Object ||
            !verification.TryGetProperty("rootProject", out JsonElement rootProjectValue) ||
            rootProjectValue.ValueKind != JsonValueKind.String || rootProjectValue.GetString() is not string rootProjectStatus ||
            rootProjectStatus is not ("matched" or "not-captured"))
            throw new InvalidDataException("C# HLS source inventory has no supported root-project capture status.");
        string? observedCaptureSha256 = null;
        if (verification.TryGetProperty("sourceCaptureSha256", out JsonElement captureValue) &&
            captureValue.ValueKind != JsonValueKind.Null)
        {
            if (captureValue.ValueKind != JsonValueKind.String || captureValue.GetString() is not string captureText || !Digest(captureText))
                throw new InvalidDataException("C# HLS source inventory capture SHA-256 is invalid.");
            observedCaptureSha256 = captureText;
        }
        if (expectedCaptureSha256 is null
                ? observedCaptureSha256 is not null || rootProjectStatus != "not-captured"
                : observedCaptureSha256 is null || rootProjectStatus != "matched" ||
                    !DigestEquals(expectedCaptureSha256, observedCaptureSha256))
            throw new InvalidDataException("C# HLS source inventory capture identity differs from publication evidence.");

        Dictionary<string, SourceIdentity> sourceIdentities = ReadIdentities(inventory,
            "capturedSourceFiles", 20_000, requireGeneratorFields: false);
        Dictionary<string, SourceIdentity> generatedIdentities = ReadIdentities(inventory,
            "generatedSourceFiles", 5_000, requireGeneratorFields: true, allowMissing: true);
        MatchByteRows(captured, "files", sourceIdentities);
        MatchByteRows(captured, "generatedFiles", generatedIdentities, allowMissing: true);
    }

    private sealed record SourceIdentity(string Sha256, long Length);

    private static Dictionary<string, SourceIdentity> ReadIdentities(JsonElement inventory,
        string name, int maximumCount, bool requireGeneratorFields, bool allowMissing = false)
    {
        if (!inventory.TryGetProperty(name, out JsonElement rows))
        {
            if (allowMissing) return new(StringComparer.OrdinalIgnoreCase);
            throw new InvalidDataException("C# HLS source inventory is missing " + name + ".");
        }
        if (rows.ValueKind != JsonValueKind.Array || rows.GetArrayLength() > maximumCount)
            throw new InvalidDataException("C# HLS source inventory has an invalid " + name + " count.");
        Dictionary<string, SourceIdentity> result = new(StringComparer.OrdinalIgnoreCase);
        foreach (JsonElement row in rows.EnumerateArray())
        {
            if (row.ValueKind != JsonValueKind.Object ||
                !row.TryGetProperty("path", out JsonElement pathValue) || pathValue.ValueKind != JsonValueKind.String ||
                pathValue.GetString() is not string path || path.Length is < 1 or > 4096 ||
                !row.TryGetProperty("sha256", out JsonElement digestValue) || digestValue.ValueKind != JsonValueKind.String ||
                digestValue.GetString() is not string digest || !Digest(digest) ||
                !row.TryGetProperty("length", out JsonElement lengthValue) || !lengthValue.TryGetInt64(out long length) ||
                length is < 0 or > 128L * 1024 * 1024 ||
                requireGeneratorFields && (!row.TryGetProperty("generator", out JsonElement generator) || generator.ValueKind != JsonValueKind.String ||
                    !row.TryGetProperty("hintName", out JsonElement hint) || hint.ValueKind != JsonValueKind.String) ||
                !result.TryAdd(path, new(digest, length)))
                throw new InvalidDataException("C# HLS source inventory has an invalid or duplicate " + name + " row.");
        }
        return result;
    }

    private static void MatchByteRows(JsonElement captured, string name,
        Dictionary<string, SourceIdentity> identities, bool allowMissing = false)
    {
        if (!captured.TryGetProperty(name, out JsonElement rows))
        {
            if (allowMissing && identities.Count == 0) return;
            throw new InvalidDataException("C# HLS captured-source artifact is missing " + name + ".");
        }
        if (rows.ValueKind != JsonValueKind.Array || rows.GetArrayLength() != identities.Count)
            throw new InvalidDataException("C# HLS captured-source " + name + " count differs from the inventory.");
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
        foreach (JsonElement row in rows.EnumerateArray())
        {
            if (row.ValueKind != JsonValueKind.Object ||
                !row.TryGetProperty("path", out JsonElement pathValue) || pathValue.ValueKind != JsonValueKind.String ||
                pathValue.GetString() is not string path || path.Length is < 1 or > 4096 || !seen.Add(path) ||
                !identities.TryGetValue(path, out SourceIdentity? identity) ||
                !row.TryGetProperty("bytes", out JsonElement bytesValue) || bytesValue.ValueKind != JsonValueKind.String)
                throw new InvalidDataException("C# HLS captured-source " + name + " contains an unknown or malformed row.");
            byte[] data;
            try { data = bytesValue.GetBytesFromBase64(); }
            catch (FormatException ex) { throw new InvalidDataException("C# HLS captured-source " + name + " bytes are malformed.", ex); }
            if (data.LongLength != identity.Length || !DigestEquals(Convert.ToHexString(SHA256.HashData(data)), identity.Sha256))
                throw new InvalidDataException("C# HLS captured-source bytes differ from inventory: " + path);
        }
    }

    private static string SnapshotDirectory(string relative)
    {
        const string prefix = "snapshots/";
        int separator = relative.IndexOf('/', prefix.Length);
        if (!relative.StartsWith(prefix, StringComparison.Ordinal) || separator <= prefix.Length)
            throw new InvalidDataException("C# HLS evidence artifact is outside the loaded immutable snapshot directory.");
        return relative[..separator];
    }

    private static StudioCSharpHlsPublicationArtifactPin Pin(JsonElement parent, string name)
    {
        JsonElement value = parent.GetProperty(name);
        if (value.ValueKind != JsonValueKind.Object || value.EnumerateObject().Count() != 2 ||
            !value.TryGetProperty("artifactId", out JsonElement id) || id.ValueKind != JsonValueKind.String ||
            !value.TryGetProperty("sha256", out JsonElement sha) || sha.ValueKind != JsonValueKind.String)
            throw new InvalidDataException("C# HLS publication evidence artifact pin is malformed: " + name);
        string artifactId = id.GetString()!;
        string digest = sha.GetString()!;
        if (artifactId.Length is < 1 or > 160 || artifactId.Any(ch =>
                !char.IsAsciiLetterOrDigit(ch) && ch is not ('-' or '_' or '.')) || !Digest(digest))
            throw new InvalidDataException("C# HLS publication evidence artifact pin is invalid: " + name);
        return new(artifactId, digest);
    }

    private static string DigestField(JsonElement parent, string name)
    {
        string value = Text(parent, name, 64);
        RequireDigest(value, name);
        return value;
    }

    private static string Text(JsonElement parent, string name, int max) =>
        parent.GetProperty(name).ValueKind == JsonValueKind.String && parent.GetProperty(name).GetString() is { } value &&
        value.Length is > 0 && value.Length <= max
            ? value : throw new InvalidDataException("C# HLS publication evidence string is invalid: " + name);

    private static void RequireDigest(string? value, string name)
    {
        if (!Digest(value)) throw new InvalidDataException("C# HLS publication evidence digest is invalid: " + name);
    }

    private static bool Digest(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
    private static bool DigestEquals(string? left, string? right) => Digest(left) && Digest(right) &&
        CryptographicOperations.FixedTimeEquals(Convert.FromHexString(left!), Convert.FromHexString(right!));
    private static bool OptionalDigestEquals(string? left, string? right) => left is null || right is null
        ? left is null && right is null : DigestEquals(left, right);

    private static void CheckUnique(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Object)
        {
            HashSet<string> seen = new(StringComparer.Ordinal);
            foreach (JsonProperty property in value.EnumerateObject())
            {
                if (!seen.Add(property.Name)) throw new InvalidDataException("C# HLS publication evidence contains duplicate properties.");
                CheckUnique(property.Value);
            }
        }
        else if (value.ValueKind == JsonValueKind.Array)
            foreach (JsonElement item in value.EnumerateArray()) CheckUnique(item);
    }
}
