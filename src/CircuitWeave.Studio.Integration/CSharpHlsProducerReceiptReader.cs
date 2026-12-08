using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Integration;

public sealed record StudioCSharpHlsProducerReceipt(string RequestSha256, string? CaptureSha256, string SnapshotSha256,
    string ManifestSha256, string StudioSnapshotSha256, string ProfileId, string Configuration,
    string TargetFramework, string ProducerVersion, string? ProducerImageSha256,
    string? ProducerSourceSnapshotSha256, string DefaultRootId, bool RtlCandidatePublished,
    IReadOnlyList<string> RtlArtifactIds,
    StudioCSharpHlsPublicationEvidence? PublicationEvidence = null,
    string? AtomicReceiptSha256 = null);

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
    private static readonly HashSet<string> AtomicReceiptFields = new(StringComparer.Ordinal)
    {
        "schema", "status", "verificationStatus", "requestSha256", "captureSha256",
        "producerImageSha256", "producerSourceSnapshotSha256", "snapshotSha256", "companionSha256",
        "sourceInventory", "capturedSources", "sourceClassification", "rootId", "canonicalHwirSha256",
        "hwir", "designIndex", "rtlStatus", "rtlMapping", "rtl"
    };
    private static readonly HashSet<string> AtomicReceiptV2Fields = new(AtomicReceiptFields, StringComparer.Ordinal)
    {
        "rtlLocationMap"
    };
    private static readonly HashSet<string> AtomicReceiptV5Fields = new(AtomicReceiptV2Fields, StringComparer.Ordinal)
    {
        "backendEmission"
    };
    private static readonly HashSet<string> AtomicReceiptV6Fields = new(AtomicReceiptV5Fields, StringComparer.Ordinal)
    {
        "sourceHwirRtlEvidence"
    };

    public static StudioCSharpHlsProducerReceipt Read(ReadOnlyMemory<byte> bytes,
        string expectedRequestSha256, StudioWorkspaceSession session,
        string? expectedProducerImageSha256 = null, string? expectedProducerSourceSnapshotSha256 = null,
        string? expectedAtomicReceiptSha256 = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (bytes.Length is < 1 or > MaximumBytes) throw new InvalidDataException("Core C# HLS receipt exceeds 512 KiB.");
        if (!Digest(expectedRequestSha256)) throw new InvalidDataException("Expected C# HLS request SHA-256 is invalid.");
        // Own the bounded receipt bytes for the entire read.
        using JsonDocument document = JsonDocument.Parse(bytes.ToArray(), new JsonDocumentOptions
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
        if (indexSchema != loadedIndex.Schema || !EqualDigest(snapshotSha, loadedIndex.SnapshotSha256) ||
            !EqualDigest(companionSha, loadedIndex.CompanionSha256) || defaultRoot != loadedIndex.DefaultRootId ||
            !EqualDigest(manifestSha, session.ProjectManifestSha256) || loadedIndex.Roots.Count is < 1 or > 60 ||
            loadedIndex.Roots.Select(item => item.RootId).Distinct(StringComparer.Ordinal).Count() != loadedIndex.Roots.Count)
            throw new InvalidDataException("Core receipt does not identify this loaded request snapshot, companion, root index, or manifest bytes.");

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
        JsonElement toolchain = Object(root, "toolchain");
        string rtlStatus = String(rtl, "status", 64);
        string rtlMapping = String(rtl, "mapping", 64);
        string? defaultRtlId = NullableString(rtl, "artifactId", 128);
        string? defaultRtlSha = NullableDigest(rtl, "sha256");
        StudioCSharpHlsRoot admittedDefaultRoot = loadedIndex.Roots.SingleOrDefault(item => item.RootId == defaultRoot) ??
            throw new InvalidDataException("Core receipt default root is absent from the loaded design index.");
        JsonElement receiptRootIdentity = Object(root, "root");
        if (admittedDefaultRoot.Status != "CandidateHwirPublished" ||
            String(receiptRootIdentity, "id", 128) != defaultRoot ||
            String(receiptRootIdentity, "module", 512) != admittedDefaultRoot.ModuleName ||
            !EqualDigest(DigestString(hwir, "canonicalSha256"), admittedDefaultRoot.CanonicalHwirSha256))
            throw new InvalidDataException("Core receipt selected root, module or canonical HWIR digest differs from the admitted default root.");
        // Preview bytes and canonical HWIR bytes are distinct domains.
        if (rtlStatus is not ("CandidateOnly" or "NotRun" or "Refused") ||
            rtlStatus != admittedDefaultRoot.RtlStatus ||
            rtlMapping is not ("Unmapped" or "ExactLocationCandidate") || rtlMapping != admittedDefaultRoot.RtlMapping ||
            (defaultRtlId is null) != (defaultRtlSha is null) ||
            (rtlStatus == "CandidateOnly") != (defaultRtlId is not null) ||
            defaultRtlId != admittedDefaultRoot.RtlArtifactId ||
            !OptionalEqualDigest(defaultRtlSha, admittedDefaultRoot.RtlSha256))
            throw new InvalidDataException("Core receipt default RTL status or artifact identity differs from the admitted root.");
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
            string? rootCanonicalSha = NullableDigest(receiptRoot, "canonicalHwirSha256");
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
                !OptionalEqualDigest(rootHwirSha, admittedRoot.HwirSha256) ||
                !OptionalEqualDigest(rootCanonicalSha, admittedRoot.CanonicalHwirSha256) ||
                rootRtlStatus != admittedRoot.RtlStatus ||
                (rootRtlMapping is not null && rootRtlMapping != admittedRoot.RtlMapping) ||
                (loadedIndex.Schema == CSharpHlsDesignIndexReader.SchemaV3 && rootRtlMapping is null) ||
                rootRtlId != admittedRoot.RtlArtifactId || !OptionalEqualDigest(rootRtlSha, admittedRoot.RtlSha256))
                throw new InvalidDataException("Core receipt root artifact links differ from the loaded design index.");
            if ((rootStatus == "CandidateHwirPublished") != (rootHwirId is not null) ||
                (rootHwirId is null) != (rootHwirSha is null) ||
                (rootRtlStatus == "CandidateOnly") != (rootRtlId is not null) ||
                (rootRtlId is null) != (rootRtlSha is null))
                throw new InvalidDataException("Core receipt root status contradicts its artifact pins.");
            if (rootHwirId is not null)
                _ = ExactArtifact(session, rootHwirId, StudioArtifactKind.HardwareIr, rootHwirSha!, studioSnapshotSha);
            if (rootRtlId is not null)
            {
                _ = ExactArtifact(session, rootRtlId, StudioArtifactKind.SystemVerilog, rootRtlSha!, studioSnapshotSha);
                rtlIds.Add(rootRtlId);
            }
        }
        if (seenRoots.Count != loadedIndex.Roots.Count || !seenRoots.Contains(defaultRoot))
            throw new InvalidDataException("Core receipt root inventory is incomplete or has no default root.");

        StudioCSharpHlsPublicationEvidence? publicationEvidence = null;
        // Optional evidence is absent only when its reserved ID is absent
        // from both inventories. A wrong kind or duplicate must not bypass it.
        if (session.Artifacts.Any(item => item.Artifact.Id == CSharpHlsPublicationEvidenceReader.ArtifactId) ||
            session.Project.Artifacts.Any(item => item.Id == CSharpHlsPublicationEvidenceReader.ArtifactId))
        {
            StudioArtifactInspection[] evidenceRows = session.Artifacts.Where(item =>
                item.Artifact.Id == CSharpHlsPublicationEvidenceReader.ArtifactId).Take(2).ToArray();
            if (evidenceRows.Length != 1)
                throw new InvalidDataException("Core receipt publication-evidence identity is absent or ambiguous.");
            _ = ExactArtifact(session, CSharpHlsPublicationEvidenceReader.ArtifactId,
                StudioArtifactKind.CandidateRunProvenance, evidenceRows[0].ActualSha256, studioSnapshotSha);
            if (producerImageSha256 is null || producerSourceSnapshotSha256 is null ||
                expectedProducerImageSha256 is null || expectedProducerSourceSnapshotSha256 is null)
                throw new InvalidDataException("Atomic C# HLS publication evidence requires externally expected producer image/source pins.");
            publicationEvidence = CSharpHlsPublicationEvidenceReader.Read(session, requestSha,
                expectedProducerImageSha256, expectedProducerSourceSnapshotSha256);
            if (!OptionalEqualDigest(publicationEvidence.CaptureSha256, captureSha) ||
                !EqualDigest(publicationEvidence.SnapshotSha256, snapshotSha) ||
                !EqualDigest(publicationEvidence.CompanionSha256, companionSha) ||
                publicationEvidence.RootId != defaultRoot)
                throw new InvalidDataException("Atomic C# HLS publication evidence differs from the post-publication receipt snapshot, companion, capture, or root.");
        }
        if (rtlMapping == "ExactLocationCandidate" && publicationEvidence is not
            { Schema: CSharpHlsPublicationEvidenceReader.SchemaV4, SourceHwirRtlEvidence: not null })
            throw new InvalidDataException("ExactLocationCandidate requires publication evidence v4 with independent source/HWIR/RTL proof.");
        string? atomicReceiptSha256 = ValidateAtomicReceipt(session, expectedAtomicReceiptSha256,
            requestSha, captureSha, producerImageSha256, producerSourceSnapshotSha256,
            snapshotSha, studioSnapshotSha, companionSha, defaultRoot, publicationEvidence, rtl, toolchain);
        if (rtlMapping == "ExactLocationCandidate" && atomicReceiptSha256 is null)
            throw new InvalidDataException("ExactLocationCandidate requires an atomic receipt v6 artifact.");
        _ = indexArtifact;
        return new(requestSha, captureSha, snapshotSha, manifestSha, studioSnapshotSha, profile, configuration,
            targetFramework, producerVersion, producerImageSha256, producerSourceSnapshotSha256,
            defaultRoot, rtlIds.Count > 0 || defaultRtlId is not null,
            Array.AsReadOnly(rtlIds.Distinct(StringComparer.Ordinal).ToArray()), publicationEvidence, atomicReceiptSha256);
    }

    private static string? ValidateAtomicReceipt(StudioWorkspaceSession session, string? expectedSha,
        string requestSha, string? captureSha, string? producerImageSha, string? producerSourceSha,
        string snapshotSha, string studioSnapshotSha, string companionSha, string defaultRoot,
        StudioCSharpHlsPublicationEvidence? evidence, JsonElement producerRtl, JsonElement producerToolchain)
    {
        StudioArtifactInspection[] inspected = session.Artifacts.Where(item =>
            item.Artifact.Id == "csharp-hls-atomic-receipt").Take(2).ToArray();
        StudioArtifactReference[] manifest = session.Project.Artifacts.Where(item =>
            item.Id == "csharp-hls-atomic-receipt").Take(2).ToArray();
        if (inspected.Length == 0 && manifest.Length == 0)
        {
            if (expectedSha is not null)
                throw new InvalidDataException("Core atomic receipt pointer has no matching loaded manifest artifact.");
            return null;
        }
        if (inspected.Length != 1 || manifest.Length != 1 || evidence is null ||
            inspected[0].Artifact.Kind != StudioArtifactKind.CandidateRunProvenance ||
            !inspected[0].HasDeclaredDigest || manifest[0] != inspected[0].Artifact ||
            inspected[0].Artifact.ByteLength != inspected[0].ActualSize ||
            inspected[0].ActualSize is < 1 or > CSharpHlsPublicationEvidenceReader.MaximumBytes ||
            !EqualDigest(inspected[0].ActualSha256, inspected[0].Artifact.Sha256) ||
            expectedSha is not null && (!Digest(expectedSha) || !EqualDigest(expectedSha, inspected[0].ActualSha256)))
            throw new InvalidDataException("Atomic producer receipt pointer must identify exactly one bounded, manifest-pinned artifact.");

        byte[] artifactBytes;
        using (FileStream stream = new(inspected[0].AbsolutePath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            if (stream.Length is < 1 or > CSharpHlsPublicationEvidenceReader.MaximumBytes ||
                stream.Length != inspected[0].ActualSize)
                throw new InvalidDataException("Atomic producer receipt artifact changed or exceeds its byte bound.");
            artifactBytes = new byte[checked((int)stream.Length)];
            stream.ReadExactly(artifactBytes);
        }
        string actualSha = Convert.ToHexString(SHA256.HashData(artifactBytes));
        if (!EqualDigest(actualSha, inspected[0].ActualSha256))
            throw new InvalidDataException("Atomic producer receipt bytes differ from the loaded manifest pointer.");

        using JsonDocument document = JsonDocument.Parse(artifactBytes, new JsonDocumentOptions
        { AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow, MaxDepth = 8 });
        JsonElement root = document.RootElement;
        CheckUniqueObjects(root, 0);
        string atomicSchema = root.ValueKind == JsonValueKind.Object ? String(root, "schema", 96) : "";
        bool atomicV2 = atomicSchema == "circuitweave.csharp-hls-atomic-receipt/v2";
        bool atomicV3 = atomicSchema == "circuitweave.csharp-hls-atomic-receipt/v3";
        bool atomicV4 = atomicSchema == "circuitweave.csharp-hls-atomic-receipt/v4";
        bool atomicV5 = atomicSchema == "circuitweave.csharp-hls-atomic-receipt/v5";
        bool atomicV6 = atomicSchema == "circuitweave.csharp-hls-atomic-receipt/v6";
        HashSet<string> expectedAtomicFields = atomicV6 ? AtomicReceiptV6Fields : atomicV5 ? AtomicReceiptV5Fields :
            atomicV2 || atomicV3 || atomicV4 ? AtomicReceiptV2Fields : AtomicReceiptFields;
        if (root.ValueKind != JsonValueKind.Object ||
            root.EnumerateObject().Any(property => !expectedAtomicFields.Contains(property.Name)) ||
            expectedAtomicFields.Any(name => !root.TryGetProperty(name, out _)) ||
            atomicSchema is not ("circuitweave.csharp-hls-atomic-receipt/v1" or
                "circuitweave.csharp-hls-atomic-receipt/v2" or "circuitweave.csharp-hls-atomic-receipt/v3" or
                "circuitweave.csharp-hls-atomic-receipt/v4" or "circuitweave.csharp-hls-atomic-receipt/v5" or
                "circuitweave.csharp-hls-atomic-receipt/v6") ||
            String(root, "status", 64) != "CandidateOnly" || String(root, "verificationStatus", 64) != "NotRun")
            throw new InvalidDataException("Atomic producer receipt schema, fields, or qualification status is invalid.");

        string? atomicCapture = root.GetProperty("captureSha256").ValueKind == JsonValueKind.Null
            ? null : DigestString(root, "captureSha256");
        string? atomicImage = DigestString(root, "producerImageSha256");
        string? atomicSource = DigestString(root, "producerSourceSnapshotSha256");
        string atomicSnapshot = DigestString(root, "snapshotSha256");
        string atomicCompanion = DigestString(root, "companionSha256");
        string atomicRoot = String(root, "rootId", 128);
        if (!EqualDigest(DigestString(root, "requestSha256"), requestSha) ||
            !OptionalEqualDigest(atomicCapture, captureSha) ||
            producerImageSha is null || producerSourceSha is null ||
            !EqualDigest(atomicImage, producerImageSha) || !EqualDigest(atomicSource, producerSourceSha) ||
            !EqualDigest(atomicSnapshot, snapshotSha) || !EqualDigest(atomicCompanion, companionSha) ||
            atomicRoot != defaultRoot || atomicRoot != evidence.RootId ||
            !EqualDigest(DigestString(root, "canonicalHwirSha256"), evidence.CanonicalHwirSha256) ||
            String(root, "rtlStatus", 64) != evidence.RtlStatus || String(root, "rtlMapping", 64) != evidence.RtlMapping ||
            !PinEquals(AtomicPin(root, "sourceInventory"), evidence.SourceInventory) ||
            !PinEquals(AtomicPin(root, "capturedSources"), evidence.CapturedSources) ||
            !PinEquals(AtomicPin(root, "sourceClassification"), evidence.SourceClassification) ||
            !PinEquals(AtomicPin(root, "hwir"), evidence.Hwir) ||
            !PinEquals(AtomicPin(root, "designIndex"), evidence.DesignIndex) ||
            !OptionalPinEquals(root.GetProperty("rtl"), evidence.Rtl))
            throw new InvalidDataException("Atomic producer receipt identity or artifact pins differ from the post-publication envelope/evidence.");

        if (atomicV2)
        {
            if (String(root, "rtlMapping", 64) != "Unmapped")
                throw new InvalidDataException("Atomic producer receipt v2 must retain Unmapped RTL mapping status.");
        }
        if (atomicV2 || atomicV3 || atomicV4 || atomicV5 || atomicV6)
        {
            if (!atomicV6 && evidence.RtlMapping != "Unmapped")
                throw new InvalidDataException("Only atomic receipt v6 may admit ExactLocationCandidate mapping.");
            if ((atomicV3 || atomicV4 || atomicV5) && evidence.RtlMapping != "Unmapped")
                throw new InvalidDataException("Atomic producer receipts v3-v5 must retain Unmapped RTL mapping status until source-to-RTL location evidence is established.");
            StudioCSharpHlsPublicationArtifactPin mapPin = AtomicPin(root, "rtlLocationMap");
            if ((atomicV4 || atomicV5) && (evidence.RtlLocationMap is null || !PinEquals(mapPin, evidence.RtlLocationMap)))
                throw new InvalidDataException("Atomic producer receipt v4/v5 RTL location-map pin differs from publication evidence v3.");
            if (atomicV6)
            {
                StudioCSharpHlsPublicationArtifactPin proofPin = AtomicPin(root, "sourceHwirRtlEvidence");
                if (evidence.Schema != CSharpHlsPublicationEvidenceReader.SchemaV4 ||
                    evidence.RtlMapping != "ExactLocationCandidate" || evidence.SourceHwirRtlEvidence is null ||
                    !PinEquals(proofPin, evidence.SourceHwirRtlEvidence) || String(root, "rtlMapping", 64) != "ExactLocationCandidate")
                    throw new InvalidDataException("Atomic receipt v6 source/HWIR/RTL evidence pin or exact mapping differs from publication evidence v4.");
            }
            else if (evidence.RtlMapping != "Unmapped")
                throw new InvalidDataException("Atomic receipts v1-v5 must retain Unmapped RTL mapping status.");
            StudioCSharpHlsDesignIndex loadedIndex = session.CSharpHlsDesignIndex ??
                throw new InvalidDataException("Loaded publication has no admitted C# HLS design index for its RTL location map.");
            ValidateAtomicRtlLocationMap(session, mapPin, atomicSnapshot, studioSnapshotSha, atomicCompanion,
                loadedIndex, allowExact: atomicV6);
            if (atomicV5 || atomicV6)
                ValidateBackendEmissionEvidence(session, root, producerRtl, producerToolchain, atomicRoot, studioSnapshotSha,
                    loadedIndex, evidence.RtlStatus, evidence.Rtl);
        }

        return actualSha;
    }

    private static void ValidateBackendEmissionEvidence(StudioWorkspaceSession session, JsonElement atomicReceipt,
        JsonElement producerRtl, JsonElement producerToolchain, string rootId, string studioSnapshotSha,
        StudioCSharpHlsDesignIndex index, string rtlStatus, StudioCSharpHlsPublicationArtifactPin? rtlPin)
    {
        JsonElement emissionPinValue = Property(atomicReceipt, "backendEmission");
        if (String(producerRtl, "status", 64) != rtlStatus)
            throw new InvalidDataException("Atomic backend-emission evidence RTL status differs from the producer response.");
        if (rtlStatus != "CandidateOnly")
        {
            if (emissionPinValue.ValueKind != JsonValueKind.Null || rtlPin is not null ||
                NullableString(producerRtl, "artifactId", 160) is not null || NullableDigest(producerRtl, "sha256") is not null ||
                producerRtl.TryGetProperty("scalarAdmissionSha256", out _) && NullableDigest(producerRtl, "scalarAdmissionSha256") is not null ||
                producerRtl.TryGetProperty("loweringDigest", out _) && NullableDigest(producerRtl, "loweringDigest") is not null)
                throw new InvalidDataException("Atomic producer receipt v5 must omit backend emission evidence when RTL was not emitted.");
            return;
        }

        if (emissionPinValue.ValueKind != JsonValueKind.Object || rtlPin is null)
            throw new InvalidDataException("Atomic producer receipt v5 requires backend emission evidence for CandidateOnly RTL.");
        StudioCSharpHlsPublicationArtifactPin emissionPin = AtomicPinValue(emissionPinValue);
        if (emissionPin.ArtifactId != "csharp-hls-backend-emission-evidence" ||
            emissionPin.Sha256 != emissionPin.Sha256.ToLowerInvariant())
            throw new InvalidDataException("Atomic producer backend-emission pin identity or lowercase digest is invalid.");

        StudioArtifactInspection inspected = ExactArtifact(session, emissionPin.ArtifactId,
            StudioArtifactKind.CandidateRunProvenance, emissionPin.Sha256, studioSnapshotSha);
        if (inspected.ActualSize is < 1 or > 64 * 1024)
            throw new InvalidDataException("Backend-emission evidence exceeds its 64 KiB bound.");
        byte[] bytes;
        using (FileStream stream = new(inspected.AbsolutePath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            if (stream.Length is < 1 or > 64 * 1024 || stream.Length != inspected.ActualSize)
                throw new InvalidDataException("Backend-emission evidence changed or exceeds its 64 KiB bound.");
            bytes = new byte[checked((int)stream.Length)];
            stream.ReadExactly(bytes);
        }
        if (!EqualDigest(Convert.ToHexString(SHA256.HashData(bytes)), emissionPin.Sha256))
            throw new InvalidDataException("Backend-emission evidence bytes differ from the atomic receipt pin.");

        using JsonDocument document = JsonDocument.Parse(bytes, new JsonDocumentOptions
        { AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow, MaxDepth = 8 });
        JsonElement evidence = document.RootElement;
        CheckUniqueObjects(evidence, 0);
        HashSet<string> fields = new(StringComparer.Ordinal)
        {
            "schema", "status", "rootId", "contractVersion", "moduleName", "hwir",
            "scalarAdmissionSha256", "mlirSha256", "firtoolVersion", "firtoolSha256",
            "fileListPath", "fileListSha256", "versionAuditSha256", "exportAuditSha256",
            "loweringDigest", "rtl"
        };
        if (evidence.ValueKind != JsonValueKind.Object || evidence.EnumerateObject().Any(item => !fields.Contains(item.Name)) ||
            fields.Any(name => !evidence.TryGetProperty(name, out _)))
            throw new InvalidDataException("Backend-emission evidence has unknown or missing fields.");

        string moduleName = String(evidence, "moduleName", 128);
        StudioCSharpHlsRoot root = index.Roots.SingleOrDefault(item => item.RootId == rootId) ??
            throw new InvalidDataException("Backend-emission evidence root is absent from the loaded design index.");
        StudioCSharpHlsPublicationArtifactPin hwirPin = AtomicPinValue(Property(evidence, "hwir"));
        StudioCSharpHlsPublicationArtifactPin emittedRtlPin = AtomicPinValue(Property(evidence, "rtl"));
        string firtoolSha = LowerDigestString(evidence, "firtoolSha256");
        string mlirSha = LowerDigestString(evidence, "mlirSha256");
        string scalarAdmissionSha = LowerDigestString(evidence, "scalarAdmissionSha256");
        string fileListSha = LowerDigestString(evidence, "fileListSha256");
        string versionAuditSha = LowerDigestString(evidence, "versionAuditSha256");
        string exportAuditSha = LowerDigestString(evidence, "exportAuditSha256");
        string loweringDigest = LowerDigestString(evidence, "loweringDigest");
        string firtoolVersion = String(evidence, "firtoolVersion", 64);
        string fileListPath = String(evidence, "fileListPath", 160);

        StudioCSharpHlsPublicationArtifactPin receiptHwirPin = AtomicPin(atomicReceipt, "hwir");
        StudioCSharpHlsPublicationArtifactPin receiptRtlPin = AtomicPinValue(Property(atomicReceipt, "rtl"));
        string canonicalHwirSha = LowerDigestString(atomicReceipt, "canonicalHwirSha256");
        string responseFirtoolSha = LowerDigestString(producerRtl, "firtoolSha256");
        string responseMlirSha = LowerDigestString(producerRtl, "mlirSha256");
        string responseFileListSha = LowerDigestString(producerRtl, "fileListSha256");
        string responseVersionAuditSha = LowerDigestString(producerRtl, "versionAuditSha256");
        string responseExportAuditSha = LowerDigestString(producerRtl, "exportAuditSha256");
        string responseScalarAdmissionSha = LowerDigestString(producerRtl, "scalarAdmissionSha256");
        string responseLoweringDigest = LowerDigestString(producerRtl, "loweringDigest");
        string responseFirtoolVersion = String(producerToolchain, "firtoolVersion", 64);

        if (String(evidence, "schema", 128) != "circuitweave.csharp-hls-backend-emission-evidence/v1" ||
            String(evidence, "status", 64) != "CandidateOnly" || String(evidence, "rootId", 128) != rootId ||
            String(evidence, "contractVersion", 64) != "cw-int08-scalar-files/v2" ||
            !SafeModuleName(moduleName) || moduleName != root.ModuleName ||
            hwirPin.ArtifactId != receiptHwirPin.ArtifactId || !EqualDigest(hwirPin.Sha256, canonicalHwirSha) ||
            !EqualDigest(hwirPin.Sha256, receiptHwirPin.Sha256) ||
            emittedRtlPin.ArtifactId != receiptRtlPin.ArtifactId || !EqualDigest(emittedRtlPin.Sha256, receiptRtlPin.Sha256) ||
            !PinEquals(receiptRtlPin, rtlPin) ||
            String(producerRtl, "artifactId", 160) != rtlPin.ArtifactId ||
            !EqualDigest(LowerDigestString(producerRtl, "sha256"), rtlPin.Sha256) ||
            !EqualDigest(firtoolSha, responseFirtoolSha) || !EqualDigest(mlirSha, responseMlirSha) ||
            !EqualDigest(fileListSha, responseFileListSha) || !EqualDigest(versionAuditSha, responseVersionAuditSha) ||
            !EqualDigest(exportAuditSha, responseExportAuditSha) || firtoolVersion != responseFirtoolVersion ||
            !EqualDigest(scalarAdmissionSha, responseScalarAdmissionSha) ||
            !EqualDigest(loweringDigest, responseLoweringDigest) ||
            fileListPath != moduleName + ".f")
            throw new InvalidDataException("Backend-emission evidence does not match the atomic receipt, producer observations, root, HWIR, or RTL.");
    }

    private static string LowerDigestString(JsonElement parent, string name)
    {
        string value = DigestString(parent, name);
        if (value != value.ToLowerInvariant())
            throw new InvalidDataException("Backend-emission digest must use lowercase hexadecimal: " + name);
        return value;
    }

    private static bool SafeModuleName(string value) => value.Length is > 0 and <= 128 &&
        (char.IsAsciiLetter(value[0]) || value[0] == '_') &&
        value.All(character => char.IsAsciiLetterOrDigit(character) || character is '_' or '$');

    private static void ValidateAtomicRtlLocationMap(StudioWorkspaceSession session,
        StudioCSharpHlsPublicationArtifactPin pin, string snapshotSha, string studioSnapshotSha, string companionSha,
        StudioCSharpHlsDesignIndex index, bool allowExact)
    {
        if (pin.ArtifactId != CSharpHlsDesignIndexReader.LocationMapArtifactId)
            throw new InvalidDataException("Atomic producer receipt v2 uses an unsupported RTL location-map artifact identity.");
        StudioArtifactInspection inspected = ExactArtifact(session, pin.ArtifactId,
            StudioArtifactKind.CandidateRunProvenance, pin.Sha256, studioSnapshotSha);
        if (inspected.ActualSize is < 1 or > 2 * 1024 * 1024)
            throw new InvalidDataException("Atomic producer RTL location-map artifact exceeds its 2 MiB bound.");
        byte[] bytes;
        using (FileStream stream = new(inspected.AbsolutePath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            if (stream.Length is < 1 or > 2 * 1024 * 1024 || stream.Length != inspected.ActualSize)
                throw new InvalidDataException("Atomic producer RTL location-map bytes changed or exceed their bound.");
            bytes = new byte[checked((int)stream.Length)];
            stream.ReadExactly(bytes);
        }
        if (!EqualDigest(Convert.ToHexString(SHA256.HashData(bytes)), pin.Sha256))
            throw new InvalidDataException("Atomic producer RTL location-map bytes differ from the receipt artifact pin.");

        using JsonDocument document = JsonDocument.Parse(bytes, new JsonDocumentOptions
        { AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow, MaxDepth = 12 });
        JsonElement map = document.RootElement;
        CheckUniqueObjects(map, 0);
        HashSet<string> mapFields = new(["schema", "snapshotSha256", "companionSha256", "roots"], StringComparer.Ordinal);
        if (map.ValueKind != JsonValueKind.Object || map.EnumerateObject().Any(property => !mapFields.Contains(property.Name)) ||
            mapFields.Any(name => !map.TryGetProperty(name, out _)) ||
            String(map, "schema", 96) != CSharpHlsDesignIndexReader.LocationMapSchema ||
            !EqualDigest(DigestString(map, "snapshotSha256"), snapshotSha) ||
            !EqualDigest(DigestString(map, "companionSha256"), companionSha) ||
            !EqualDigest(snapshotSha, index.SnapshotSha256) || !EqualDigest(companionSha, index.CompanionSha256))
            throw new InvalidDataException("Atomic producer RTL location map identity differs from the receipt or loaded design index.");

        JsonElement roots = Property(map, "roots");
        if (roots.ValueKind != JsonValueKind.Array || roots.GetArrayLength() is < 1 or > 60 ||
            roots.GetArrayLength() != index.Roots.Count)
            throw new InvalidDataException("Atomic producer RTL location-map root count differs from the loaded design index.");
        HashSet<string> seen = new(StringComparer.Ordinal);
        string previous = "";
        foreach (JsonElement row in roots.EnumerateArray())
        {
            if (row.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("Atomic producer RTL location-map root row is malformed.");
            string rootId = String(row, "rootId", 128);
            string status = String(row, "status", 64);
            if (!seen.Add(rootId) || StringComparer.Ordinal.Compare(previous, rootId) >= 0 ||
                (status != "Unmapped" && !(allowExact && status == "ExactLocationCandidate")))
                throw new InvalidDataException("Atomic producer RTL location-map roots are duplicated, unordered, or invalid.");
            previous = rootId;
            StudioCSharpHlsRoot admitted = index.Roots.SingleOrDefault(item => item.RootId == rootId) ??
                throw new InvalidDataException("Atomic producer RTL location-map root is absent from the loaded design index.");
            if (status != admitted.RtlMapping)
                throw new InvalidDataException("Atomic producer RTL location-map root mapping differs from the loaded design index.");
        }

        StudioArtifactInspection[] indexArtifacts = session.Artifacts.Where(item =>
            item.Artifact.Id == CSharpHlsDesignIndexReader.ArtifactId &&
            item.Artifact.Kind == StudioArtifactKind.CandidateRunProvenance).Take(2).ToArray();
        if (indexArtifacts.Length != 1)
            throw new InvalidDataException("Atomic producer receipt cannot revalidate the loaded design-index artifact.");
        StudioArtifactInspection indexArtifact = indexArtifacts[0];
        if (indexArtifact.ActualSize is < 1 or > 2 * 1024 * 1024)
            throw new InvalidDataException("Atomic producer design-index artifact exceeds its 2 MiB bound.");
        byte[] indexBytes;
        using (FileStream stream = new(indexArtifact.AbsolutePath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            if (stream.Length is < 1 or > 2 * 1024 * 1024 || stream.Length != indexArtifact.ActualSize)
                throw new InvalidDataException("Atomic producer design-index bytes changed or exceed their bound.");
            indexBytes = new byte[checked((int)stream.Length)];
            stream.ReadExactly(indexBytes);
        }
        StudioCSharpHlsDesignIndex revalidatedIndex = CSharpHlsDesignIndexReader.Read(indexBytes,
            session.Artifacts, bytes, session.CapturedSourceTexts, session.RtlPreviews, session.SourceInventory);
        if (revalidatedIndex.Schema != index.Schema || !EqualDigest(revalidatedIndex.SnapshotSha256, index.SnapshotSha256) ||
            !EqualDigest(revalidatedIndex.CompanionSha256, index.CompanionSha256) ||
            revalidatedIndex.DefaultRootId != index.DefaultRootId || revalidatedIndex.Roots.Count != index.Roots.Count ||
            revalidatedIndex.Roots.Zip(index.Roots).Any(pair => pair.First.RootId != pair.Second.RootId ||
                pair.First.RtlMapping != pair.Second.RtlMapping))
            throw new InvalidDataException("Atomic producer RTL location map does not match the fully validated loaded design index.");
    }

    private static StudioCSharpHlsPublicationArtifactPin AtomicPin(JsonElement parent, string name)
    {
        JsonElement value = parent.GetProperty(name);
        HashSet<string> expected = new(["artifactId", "sha256"], StringComparer.Ordinal);
        if (value.ValueKind != JsonValueKind.Object || value.EnumerateObject().Any(item => !expected.Contains(item.Name)) ||
            expected.Any(item => !value.TryGetProperty(item, out _)))
            throw new InvalidDataException("Atomic producer receipt artifact pin is malformed: " + name);
        return new(String(value, "artifactId", 160), DigestString(value, "sha256"));
    }

    private static bool PinEquals(StudioCSharpHlsPublicationArtifactPin left,
        StudioCSharpHlsPublicationArtifactPin right) => left.ArtifactId == right.ArtifactId &&
        EqualDigest(left.Sha256, right.Sha256);

    private static bool OptionalPinEquals(JsonElement value, StudioCSharpHlsPublicationArtifactPin? expected)
    {
        if (value.ValueKind == JsonValueKind.Null) return expected is null;
        return expected is not null && PinEquals(AtomicPinValue(value), expected);
    }

    private static StudioCSharpHlsPublicationArtifactPin AtomicPinValue(JsonElement value)
    {
        HashSet<string> expected = new(["artifactId", "sha256"], StringComparer.Ordinal);
        if (value.ValueKind != JsonValueKind.Object || value.EnumerateObject().Any(item => !expected.Contains(item.Name)) ||
            expected.Any(item => !value.TryGetProperty(item, out _)))
            throw new InvalidDataException("Atomic producer receipt RTL pin is malformed.");
        return new(String(value, "artifactId", 160), DigestString(value, "sha256"));
    }

    private static StudioArtifactInspection ExactArtifact(StudioWorkspaceSession session, string id,
        StudioArtifactKind kind, string sha, string snapshotSha)
    {
        StudioArtifactInspection[] rows = session.Artifacts.Where(item => item.Artifact.Id == id).Take(2).ToArray();
        if (rows.Length != 1 || rows[0].Artifact.Kind != kind ||
            !EqualDigest(rows[0].ActualSha256, sha) || !EqualDigest(rows[0].Artifact.Sha256, sha) ||
            !rows[0].HasDeclaredDigest || rows[0].ActualSize is < 1 or > 32L * 1024 * 1024 ||
            rows[0].Artifact.ByteLength != rows[0].ActualSize ||
            !rows[0].Artifact.RelativePath.StartsWith("snapshots/" + snapshotSha + "/", StringComparison.Ordinal))
            throw new InvalidDataException("Core receipt artifact does not link to exactly one inspected artifact in the loaded snapshot: " + id);
        StudioArtifactReference[] manifestRows = session.Project.Artifacts.Where(item => item.Id == id).Take(2).ToArray();
        if (manifestRows.Length != 1 || manifestRows[0] != rows[0].Artifact)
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
    private static bool OptionalEqualDigest(string? left, string? right) => left is null || right is null
        ? left is null && right is null : EqualDigest(left, right);
}
