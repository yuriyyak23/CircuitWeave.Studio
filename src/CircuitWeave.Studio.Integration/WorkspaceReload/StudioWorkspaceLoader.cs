using System.Buffers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Model;
using CircuitWeave.Studio.Model.SecureArtifacts;
using CircuitWeave.Studio.Traces;

namespace CircuitWeave.Studio.Integration;

/// <summary>
/// File-only consumer. Captures every referenced artifact into private, bounded, immutable
/// import storage BEFORE invoking any parser. A later publisher rename cannot mix reads
/// from two generations. SHA-256 is byte integrity, never qualified hardware evidence.
/// </summary>
public sealed class StudioWorkspaceLoader
{
    // A record copy may add verified lineage or a selected view, but may
    // never replace the loader's inventory, design index or underlying graph.
    internal sealed record Admission(string Path, string Manifest, StudioProjectManifest Project,
        IReadOnlyList<StudioArtifactInspection> Artifacts, StudioCSharpHlsDesignIndex? Index,
        string? GraphArtifactId, StudioGraphSnapshot Graph, IReadOnlyList<StudioRtlPreview>? Previews, string? Text, string? RtlPath,
        StudioAppliedRunPublication? AppliedRunPublication, StudioChannelIntentPublication? ChannelIntentPublication);

    public static bool MatchesAdmission(StudioWorkspaceSession session) =>
        session.LoadedPublication is { } pin && pin.Path == session.ProjectPath &&
        pin.Manifest == session.ProjectManifestSha256 && ReferenceEquals(pin.Project, session.Project) &&
        (session.DesignCatalog is not { } catalog ||
            catalog.ProjectId == pin.Project.ProjectId &&
            string.Equals(catalog.ManifestSha256, pin.Manifest, StringComparison.OrdinalIgnoreCase)) &&
        (session.CSharpHlsProducerReceipt is not { } receipt ||
            string.Equals(receipt.ManifestSha256, pin.Manifest, StringComparison.OrdinalIgnoreCase)) &&
        ReferenceEquals(pin.Artifacts, session.Artifacts) && ReferenceEquals(pin.Index, session.CSharpHlsDesignIndex) &&
        ReferenceEquals(pin.AppliedRunPublication, session.AppliedRunPublication) &&
        ReferenceEquals(pin.ChannelIntentPublication, session.ChannelIntentPublication) &&
        (session.SelectedCSharpHlsRootId is null
            ? session.SelectedView is null && ReferenceEquals(pin.Graph, session.Graph) &&
              ReferenceEquals(pin.Previews, session.RtlPreviews) && ReferenceEquals(pin.Text, session.RtlText) &&
              pin.RtlPath == session.RtlArtifactPath
            : CSharpHlsRootSelection.IsSelectedView(session));

    private const string SyntheticAluExperimentMediaType = "application/vnd.circuitweave.synthetic-alu-experiment+json";
    private const long MaxArtifactBytes = 32L * 1024 * 1024;
    private const long MaxProjectBytes = 128L * 1024 * 1024;
    private const int MaxPhysicalReportPreviews = 8;
    private const int MaxPhysicalReportPreviewBytes = 256 * 1024;
    private const int MaxPhysicalReportPreviewTotalBytes = 512 * 1024;
    private const int MaxYosysNetlistPreviews = 4;
    private const int MaxYosysNetlistPreviewTotalBytes = 8 * 1024 * 1024;
    private readonly JsonStudioProjectReader _projects = new();
    private readonly IStudioArtifactLocator _paths = new WorkspaceArtifactLocator();
    private readonly IStudioGraphReader _hwir = new HwirGraphImport();
    private readonly IVcdSignalCatalogReader _vcd = new VcdCatalogReader();
    private readonly VcdTimelineReader _timeline = new();
    private readonly StudioCandidateRetireTraceReader _retire = new();
    private readonly StudioBuildStateReader _buildState = new();
    private readonly StudioSecureArtifactReader _secureArtifacts = new();
    private readonly StudioSecureArtifactReader? _secureArtifactsForTests;
    private readonly Func<string, CancellationToken, Task>? _afterManifestCapture;
    private readonly Func<string, long, CancellationToken, Task>? _afterArtifactChunkCopied;

    public StudioWorkspaceLoader() { }

    internal StudioWorkspaceLoader(Func<string, CancellationToken, Task> afterManifestCapture)
    {
        _afterManifestCapture = afterManifestCapture ?? throw new ArgumentNullException(nameof(afterManifestCapture));
    }

    internal StudioWorkspaceLoader(
        Func<string, CancellationToken, Task> afterManifestCapture,
        Func<string, long, CancellationToken, Task> afterArtifactChunkCopied)
        : this(afterManifestCapture)
    {
        _afterArtifactChunkCopied = afterArtifactChunkCopied ??
            throw new ArgumentNullException(nameof(afterArtifactChunkCopied));
    }

    internal StudioWorkspaceLoader(StudioSecureArtifactReader secureArtifactsForTests) =>
        _secureArtifactsForTests = secureArtifactsForTests ?? throw new ArgumentNullException(nameof(secureArtifactsForTests));

    public Task<StudioLoadResult<StudioWorkspaceSession>> OpenAsync(
        string projectPath, CancellationToken cancellationToken = default)
        => OpenCoreAsync(projectPath, null, cancellationToken);

    public Task<StudioLoadResult<StudioWorkspaceSession>> OpenPinnedAsync(
        string projectPath, string expectedManifestSha256, CancellationToken cancellationToken = default)
    {
        if (expectedManifestSha256 is not { Length: 64 } || !expectedManifestSha256.All(Uri.IsHexDigit))
            throw new ArgumentException("A 64-character hexadecimal manifest SHA-256 pin is required.", nameof(expectedManifestSha256));
        return OpenCoreAsync(projectPath, expectedManifestSha256, cancellationToken);
    }

    private async Task<StudioLoadResult<StudioWorkspaceSession>> OpenCoreAsync(
        string projectPath, string? expectedManifestSha256, CancellationToken cancellationToken)
    {
        string? pinnedRoot = null;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            string fullPath = Path.GetFullPath(projectPath);
            if (!string.Equals(Path.GetFileName(fullPath), "studio.project.json",
                    StringComparison.OrdinalIgnoreCase))
                return new(null, "Select a studio.project.json generated by CircuitWeave.");

            string root = Path.GetDirectoryName(fullPath)!;
            // Capture an immutable pointer without holding a publisher lock
            // across parsing or callbacks. Reacquire the exact pin for admission.
            using StudioSecureFileTree tree = StudioSecureFileTree.Open(root);
            byte[] pointerBytes;
            await using (FileStream pointer = tree.OpenRegularRead(Path.GetFileName(fullPath)))
            {
                long length = pointer.Length;
                if (length is <= 0 or > StudioJson.MaxProjectBytes)
                    return new(null, "Project manifest is empty or exceeds 4 MiB.");
                pointerBytes = new byte[(int)length];
                await pointer.ReadExactlyAsync(pointerBytes, cancellationToken).ConfigureAwait(false);
                if (pointer.Length != length)
                    return new(null, "Project manifest changed during capture.");
            }
            string manifestPin = Convert.ToHexString(SHA256.HashData(pointerBytes));
            if (expectedManifestSha256 is not null &&
                !string.Equals(manifestPin, expectedManifestSha256, StringComparison.OrdinalIgnoreCase))
                return new(null, "Project manifest differs from the independently pinned digest.");
            if (_afterManifestCapture is not null)
                await _afterManifestCapture(fullPath, cancellationToken).ConfigureAwait(false);
            StudioLoadResult<StudioProjectManifest> manifestResult = _projects.ReadCaptured(pointerBytes, cancellationToken);
            if (!manifestResult.Success || manifestResult.Value is null)
                return new(null, manifestResult.Error ?? "Project manifest rejected.");

            StudioProjectManifest project = manifestResult.Value with
            {
                Artifacts = Array.AsReadOnly(manifestResult.Value.Artifacts.ToArray())
            };
            // The manifest can legally contain distinct IDs but must not alias one
            // physical path via case or separator variants. Reject before copying.
            WorkspaceArtifactLocator.EnsureNoPathCollisions(project.Artifacts);
            bool allArtifactsPinned = project.Artifacts.Count > 0 && project.Artifacts.All(a =>
                a.Sha256 is { Length: 64 } hash && hash.All(Uri.IsHexDigit) &&
                a.ByteLength is >= 0);
            // SecureArtifactReader currently materializes one artifact in memory.
            // Require declared lengths to bound that allocation and the aggregate
            // before opening any artifact handle.
            if (allArtifactsPinned)
            {
                long declaredTotal = 0;
                foreach (StudioArtifactReference artifact in project.Artifacts)
                {
                    long declared = artifact.ByteLength!.Value;
                    if (declared > MaxArtifactBytes || declared > MaxProjectBytes - declaredTotal)
                        return new(null, declared > MaxArtifactBytes
                            ? "Artifact exceeds 32 MiB inspection limit."
                            : "Project inspection exceeds 128 MiB.");
                    declaredTotal += declared;
                }
            }
            await using FileStream admittedPointer = await HoldManifestAsync(tree, fullPath, manifestPin, cancellationToken)
                .ConfigureAwait(false);
            pinnedRoot = Directory.CreateTempSubdirectory("cwstudio-readonly-").FullName;
            List<StudioArtifactInspection> inspections = new List<StudioArtifactInspection>();
            Dictionary<string, string> pinnedFiles = new Dictionary<string, string>(StringComparer.Ordinal);
            List<StudioPhysicalReportPreview> physicalReportPreviews = new List<StudioPhysicalReportPreview>();
            int physicalReportPreviewBytes = 0;
            List<StudioYosysNetlistPreview> yosysNetlistPreviews = new List<StudioYosysNetlistPreview>();
            int yosysNetlistPreviewBytes = 0;
            long totalBytes = 0;

            foreach (StudioArtifactReference artifact in project.Artifacts)
            {
                cancellationToken.ThrowIfCancellationRequested();
                long remainingProjectBytes = MaxProjectBytes - totalBytes;
                long artifactLimit = RemainingArtifactLimit(totalBytes);
                string limitMessage = remainingProjectBytes < MaxArtifactBytes
                    ? "Project inspection exceeds 128 MiB."
                    : "Artifact exceeds 32 MiB inspection limit.";
                string originalPath;
                string relative;
                string pinnedPath;
                string? digest;
                long count;
                byte[]? physicalCandidateBytes = null;
                bool physicalCandidate = IsPhysicalReportPreviewCandidate(artifact);
                bool hasPreviewSlot = physicalCandidate && HasExactPhysicalReportPreviewPin(artifact) &&
                    physicalReportPreviews.Count < MaxPhysicalReportPreviews;
                bool yosysCandidate = IsYosysNetlistPreviewCandidate(artifact);
                bool hasYosysPreviewSlot = yosysCandidate && HasExactYosysNetlistPreviewPin(artifact) &&
                    yosysNetlistPreviews.Count < MaxYosysNetlistPreviews;
                byte[]? yosysCandidateBytes = null;
                if (artifact.Sha256 is { Length: 64 } && artifact.ByteLength is >= 0)
                {
                    // Secure reads deliberately fail closed on unsupported OS/architectures.
                    // Resolve the display path separately; it is not used to open bytes.
                    originalPath = _paths.ResolveExistingPath(root, artifact);
                    relative = Path.GetRelativePath(root, originalPath);
                    pinnedPath = Path.Combine(pinnedRoot, relative);
                    if (artifact.ByteLength!.Value > artifactLimit)
                        throw new InvalidDataException(limitMessage);
                    StudioVerifiedArtifact verified = await (_secureArtifactsForTests ?? _secureArtifacts).ReadFromTreeAsync(
                        tree, artifact, artifactLimit, cancellationToken).ConfigureAwait(false);
                    ReadOnlyMemory<byte> content = verified.Content;
                    count = verified.ByteLength;
                    digest = verified.Sha256;
                    if (hasPreviewSlot && count <= MaxPhysicalReportPreviewBytes &&
                        count <= MaxPhysicalReportPreviewTotalBytes - physicalReportPreviewBytes)
                        physicalCandidateBytes = content.ToArray();
                    if (hasYosysPreviewSlot && count <= YosysNetlistPreviewReader.MaximumBytes &&
                        count <= MaxYosysNetlistPreviewTotalBytes - yosysNetlistPreviewBytes)
                        yosysCandidateBytes = content.ToArray();
                    Directory.CreateDirectory(Path.GetDirectoryName(pinnedPath)!);
                    await using FileStream destination = new(pinnedPath, FileMode.CreateNew, FileAccess.Write,
                        FileShare.None, 64 * 1024, FileOptions.Asynchronous);
                    await destination.WriteAsync(content, cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    originalPath = _paths.ResolveExistingPath(root, artifact);
                    relative = Path.GetRelativePath(root, originalPath);
                    pinnedPath = Path.Combine(pinnedRoot, relative);
                    (digest, count) = await CopyAndHashAsync(tree, relative, originalPath, pinnedPath,
                        artifactLimit, cancellationToken, limitMessage, _afterArtifactChunkCopied).ConfigureAwait(false);
                    if (hasPreviewSlot && count <= MaxPhysicalReportPreviewBytes &&
                        count <= MaxPhysicalReportPreviewTotalBytes - physicalReportPreviewBytes)
                        physicalCandidateBytes = await File.ReadAllBytesAsync(pinnedPath, cancellationToken)
                            .ConfigureAwait(false);
                    if (hasYosysPreviewSlot && count <= YosysNetlistPreviewReader.MaximumBytes &&
                        count <= MaxYosysNetlistPreviewTotalBytes - yosysNetlistPreviewBytes)
                        yosysCandidateBytes = await File.ReadAllBytesAsync(pinnedPath, cancellationToken)
                            .ConfigureAwait(false);
                }
                totalBytes += count;
                if (artifact.Sha256 is not null &&
                    !string.Equals(digest, artifact.Sha256, StringComparison.OrdinalIgnoreCase))
                    return new(null, "Artifact SHA-256 mismatch: " + artifact.Id);
                if (artifact.ByteLength is not null && artifact.ByteLength != count)
                    return new(null, "Artifact size mismatch: " + artifact.Id);
                inspections.Add(new(artifact, originalPath, digest,
                    artifact.Sha256 is not null, count));
                pinnedFiles.Add(artifact.Id, pinnedPath);
                if (hasPreviewSlot)
                {
                    string? previewText = null;
                    string? unavailableReason = null;
                    if (count > MaxPhysicalReportPreviewBytes)
                        unavailableReason = "Text preview disabled above 256 KiB.";
                    else if (count > MaxPhysicalReportPreviewTotalBytes - physicalReportPreviewBytes)
                        unavailableReason = "Aggregate physical report preview budget exceeded.";
                    else if (physicalCandidateBytes is null)
                        unavailableReason = "Physical report preview bytes were not captured.";
                    else if (!string.Equals(Convert.ToHexString(SHA256.HashData(physicalCandidateBytes)),
                                 digest, StringComparison.OrdinalIgnoreCase))
                        unavailableReason = "Captured physical report preview digest mismatch.";
                    else if (!TryDecodePhysicalReportText(physicalCandidateBytes, out previewText))
                        unavailableReason = "Physical report is not bounded safe ASCII text.";
                    else physicalReportPreviewBytes += physicalCandidateBytes.Length;

                    physicalReportPreviews.Add(new(artifact.Id, digest, count,
                        previewText, unavailableReason));
                }
                if (yosysCandidate && yosysNetlistPreviews.Count < MaxYosysNetlistPreviews)
                {
                    StudioYosysNetlistPreview preview;
                    if (!HasExactYosysNetlistPreviewPin(artifact))
                        preview = new(artifact.Id, digest, count, null, null, null,
                            "A declared SHA-256 and byte length are required for a structural preview.");
                    else if (count > YosysNetlistPreviewReader.MaximumBytes)
                        preview = new(artifact.Id, digest, count, null, null, null,
                            "Yosys JSON preview is limited to 2 MiB; integrity remains separately inspected.");
                    else if (count > MaxYosysNetlistPreviewTotalBytes - yosysNetlistPreviewBytes)
                        preview = new(artifact.Id, digest, count, null, null, null,
                            "Aggregate Yosys JSON preview budget exceeded; integrity remains separately inspected.");
                    else if (yosysCandidateBytes is null)
                        preview = new(artifact.Id, digest, count, null, null, null,
                            "Captured Yosys JSON bytes are unavailable.");
                    else if (!string.Equals(Convert.ToHexString(SHA256.HashData(yosysCandidateBytes)),
                                 digest, StringComparison.OrdinalIgnoreCase))
                        preview = new(artifact.Id, digest, count, null, null, null,
                            "Captured Yosys JSON digest mismatch.");
                    else
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        preview = YosysNetlistPreviewReader.Read(artifact.Id, digest, yosysCandidateBytes);
                        if (preview.HasSummary) yosysNetlistPreviewBytes += yosysCandidateBytes.Length;
                    }
                    yosysNetlistPreviews.Add(preview);
                }
            }

            StudioAppliedRunPublication? appliedRunPublication = await StudioAppliedRunPublication.CaptureAsync(
                inspections, pinnedFiles, cancellationToken).ConfigureAwait(false);

            // Windows retains a no-write/no-delete handle. Unix permits replacement of an open file.
            if (!OperatingSystem.IsWindows())
                await AssertPointerUnchangedAsync(tree, fullPath, pointerBytes, cancellationToken).ConfigureAwait(false);

            StudioSyntheticAluExperiment? syntheticAluExperiment = null;
            StudioArtifactInspection[] experimentManifests = inspections.Where(item =>
                item.Artifact.Kind == StudioArtifactKind.CandidateRunProvenance &&
                item.Artifact.MediaType == SyntheticAluExperimentMediaType).ToArray();
            if (experimentManifests.Length > 1)
                return new(null, "Project contains duplicate experiment manifests.");
            if (experimentManifests.Length == 1)
            {
                StudioArtifactInspection inspection = experimentManifests[0];
                byte[] capturedBytes = await ReadBoundedAsync(pinnedFiles[inspection.Artifact.Id],
                    64 * 1024, cancellationToken).ConfigureAwait(false);
                if (!inspection.HasDeclaredDigest || inspection.Artifact.ByteLength is null ||
                    inspection.Artifact.ByteLength != inspection.ActualSize ||
                    !string.Equals(Convert.ToHexString(SHA256.HashData(capturedBytes)),
                        inspection.ActualSha256, StringComparison.OrdinalIgnoreCase))
                    return new(null, "Experiment manifest is not bound to its captured project byte pin.");
                syntheticAluExperiment = ReadSyntheticAluExperiment(capturedBytes, inspections,
                    inspection.ActualSha256, cancellationToken);
            }

            string? previewGraphId = project.DefaultGraphArtifactId;
            CSharpHlsDesignIndexReader.CapturedIndex? capturedIndex = null;
            if (inspections.Any(x => x.Artifact.Id == CSharpHlsDesignIndexReader.ArtifactId))
            {
                StudioArtifactInspection indexInspection = inspections.Single(x => x.Artifact.Id == CSharpHlsDesignIndexReader.ArtifactId);
                if (!indexInspection.HasDeclaredDigest || indexInspection.Artifact.ByteLength != indexInspection.ActualSize)
                    return new(null, "Design index requires a manifest byte pin.");
                byte[] indexBytes = await ReadBoundedAsync(pinnedFiles[indexInspection.Artifact.Id],
                    2 * 1024 * 1024, cancellationToken).ConfigureAwait(false);
                if (indexBytes.LongLength != indexInspection.ActualSize ||
                    !string.Equals(Convert.ToHexString(SHA256.HashData(indexBytes)), indexInspection.ActualSha256,
                        StringComparison.OrdinalIgnoreCase))
                    return new(null, "Design index changed after capture.");
                capturedIndex = new(indexBytes, inspections);
                previewGraphId = capturedIndex.ResolvePreview(previewGraphId);
            }
            else if (inspections.Any(x => x.Artifact.Id == CSharpHlsDesignIndexReader.LocationMapArtifactId))
                return new(null, "RTL location map requires a design index.");
            StudioArtifactInspection? hwirArtifact = previewGraphId is null ? null :
                inspections.FirstOrDefault(a => a.Artifact.Id == previewGraphId &&
                                                a.Artifact.Kind == StudioArtifactKind.HardwareIr);
            string? pinnedHwir = hwirArtifact is null ? null : pinnedFiles[hwirArtifact.Artifact.Id];
            StudioArtifactInspection[] structuralGraphs = inspections.Where(a => a.Artifact.Kind == StudioArtifactKind.StructuralGraph ||
                a.Artifact.Id == StudioStructuralGraphCapability.ArtifactId ||
                a.Artifact.MediaType == StudioStructuralGraphCapability.MediaType).ToArray();
            if (structuralGraphs.Length > 1 || structuralGraphs.Length == 1 &&
                (hwirArtifact is null || project.DefaultGraphArtifactId != "hwir" || previewGraphId != "hwir" ||
                 structuralGraphs[0].Artifact.Id != StudioStructuralGraphCapability.ArtifactId ||
                 structuralGraphs[0].Artifact.Kind != StudioArtifactKind.StructuralGraph ||
                 structuralGraphs[0].Artifact.MediaType != StudioStructuralGraphCapability.MediaType))
                return new(null, "Structural graph declaration is ambiguous or lacks its default HWIR.");
            StudioGraphSnapshot graph;
            if (hwirArtifact is null)
            {
                StudioArtifactInspection[] localInventory = inspections.Where(x => x.Artifact.Kind == StudioArtifactKind.SourceInventory).ToArray();
                StudioArtifactInspection[] localSources = inspections.Where(x => x.Artifact.Kind == StudioArtifactKind.CapturedSources).ToArray();
                if (previewGraphId is not null || inspections.Count != 2 || localInventory.Length != 1 ||
                    localSources.Length != 1 || !localInventory[0].HasDeclaredDigest || !localSources[0].HasDeclaredDigest ||
                    localInventory[0].Artifact.ByteLength is null || localSources[0].Artifact.ByteLength is null ||
                    !(await ReadSourceInventoryAsync(pinnedFiles[localInventory[0].Artifact.Id], cancellationToken).ConfigureAwait(false)).IsLocalDraft)
                    return new(null, "No default HWIR artifact in manifest.");
                graph = new("studio.source-only/v1", project.ProjectId, "", "No HWIR: local source draft",
                    Array.Empty<StudioGraphNode>(), Array.Empty<StudioGraphEdge>(), Trust: StudioDocumentTrust.Untrusted,
                    Notice: "Local C# draft only. No HWIR was published.");
            }
            else if (structuralGraphs.Length == 1)
            {
                StudioArtifactInspection structural = structuralGraphs[0];
                if (!structural.HasDeclaredDigest || structural.Artifact.ByteLength != structural.ActualSize ||
                    !hwirArtifact.HasDeclaredDigest || hwirArtifact.Artifact.ByteLength != hwirArtifact.ActualSize)
                    return new(null, "Structural graph and HWIR require declared byte pins.");
                byte[] graphBytes = await ReadBoundedAsync(pinnedFiles[structural.Artifact.Id], StudioJson.MaxGraphBytes, cancellationToken).ConfigureAwait(false);
                byte[] hwirBytes = await ReadBoundedAsync(pinnedHwir!, (int)StudioSecureArtifactReader.HardMaximumBytes, cancellationToken).ConfigureAwait(false);
                if (graphBytes.LongLength != structural.ActualSize || hwirBytes.LongLength != hwirArtifact.ActualSize ||
                    !string.Equals(Convert.ToHexString(SHA256.HashData(graphBytes)), structural.ActualSha256, StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(Convert.ToHexString(SHA256.HashData(hwirBytes)), hwirArtifact.ActualSha256, StringComparison.OrdinalIgnoreCase))
                    return new(null, "Structural graph or HWIR changed after capture.");
                graph = StudioJson.DeserializeStrict<StudioGraphSnapshot>(graphBytes, cancellationToken);
                using JsonDocument hwirDocument = JsonDocument.Parse(hwirBytes, new JsonDocumentOptions { MaxDepth = 64 });
                RejectDuplicateSourceMapProperties(hwirDocument.RootElement, cancellationToken);
                JsonElement hwirRoot = hwirDocument.RootElement;
                string? top = hwirRoot.ValueKind == JsonValueKind.Object &&
                    hwirRoot.TryGetProperty("topModule", out JsonElement topElement) && topElement.ValueKind == JsonValueKind.String
                    ? topElement.GetString() : null;
                StudioProvenance? provenance = graph.Provenance;
                if (string.IsNullOrWhiteSpace(top) || !hwirRoot.TryGetProperty("schemaVersion", out JsonElement schema) ||
                    schema.ValueKind != JsonValueKind.String || !schema.ValueEquals("hwir/v0.1") ||
                    graph.TopModuleId != "module:" + top || graph.SnapshotId != project.ProjectId ||
                    graph.Trust != StudioDocumentTrust.StructuralOnly || provenance is null ||
                    (!string.Equals(provenance.HwirDigest, hwirArtifact.ActualSha256, StringComparison.OrdinalIgnoreCase) &&
                     capturedIndex?.HasDefaultRootArtifactPin(provenance.HwirDigest) != true) ||
                    provenance.SourceDigest is not null || provenance.BindingsLockDigest is not null || provenance.RtlDigest is not null ||
                    provenance.ToolchainDigest is not null || provenance.VerificationDigest is not null ||
                    StudioSnapshotValidator.Validate(graph, cancellationToken).Count != 0)
                    return new(null, "Structural graph differs from its pinned project or HWIR.");
                IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>? declaredClockAndReset = null;
                if (graph.SchemaVersion == StudioContractVersions.GraphV2)
                {
                    if (string.Equals(provenance.HwirDigest, hwirArtifact.ActualSha256, StringComparison.OrdinalIgnoreCase))
                    {
                        if (!hwirRoot.TryGetProperty("domain", out JsonElement directDomain) ||
                            directDomain.ValueKind != JsonValueKind.String || !directDomain.ValueEquals("CircuitWeave/HWIR/canonical/v1"))
                            return new(null, "Hierarchy requires canonical HWIR.");
                        declaredClockAndReset = StudioHierarchyValidator.Validate(graph, hwirRoot, cancellationToken);
                    }
                    else
                    {
                        // The index may bind the graph to canonical root HWIR while
                        // the default graph artifact is a visualization preview.
                        // Reopen the exact indexed bytes before admitting hierarchy.
                        if (capturedIndex?.HasDefaultRootArtifactPin(provenance.HwirDigest) != true)
                            return new(null, "Hierarchy has no exact canonical HWIR pin.");
                        StudioArtifactInspection[] candidates = inspections.Where(item => item.Artifact.Kind == StudioArtifactKind.HardwareIr &&
                            string.Equals(item.ActualSha256, provenance.HwirDigest, StringComparison.OrdinalIgnoreCase) &&
                            item.HasDeclaredDigest && item.Artifact.ByteLength == item.ActualSize).ToArray();
                        if (candidates.Length != 1)
                            return new(null, "Hierarchy canonical HWIR artifact is ambiguous.");
                        StudioArtifactInspection canonical = candidates[0];
                        byte[] canonicalBytes = await ReadBoundedAsync(pinnedFiles[canonical.Artifact.Id],
                            (int)StudioSecureArtifactReader.HardMaximumBytes, cancellationToken).ConfigureAwait(false);
                        if (canonicalBytes.LongLength != canonical.ActualSize ||
                            !string.Equals(Convert.ToHexString(SHA256.HashData(canonicalBytes)), provenance.HwirDigest,
                                StringComparison.OrdinalIgnoreCase))
                            return new(null, "Hierarchy canonical HWIR changed after capture.");
                        using JsonDocument canonicalDocument = JsonDocument.Parse(canonicalBytes, new JsonDocumentOptions
                            { MaxDepth = 64, AllowDuplicateProperties = false });
                        JsonElement canonicalRoot = canonicalDocument.RootElement;
                        if (!canonicalRoot.TryGetProperty("domain", out JsonElement domain) ||
                            domain.ValueKind != JsonValueKind.String || !domain.ValueEquals("CircuitWeave/HWIR/canonical/v1"))
                            return new(null, "Hierarchy requires canonical HWIR.");
                        declaredClockAndReset = StudioHierarchyValidator.Validate(graph, canonicalRoot, cancellationToken);
                    }
                }
                graph = graph with
                {
                    Notice = "READ ONLY / STRUCTURAL ONLY — no independently qualified C#↔RTL proof.",
                    Nodes = Array.AsReadOnly(graph.Nodes.Select(node => node with
                    {
                        Properties = node.Properties is null ? null :
                            new Dictionary<string, string>(node.Properties, StringComparer.Ordinal).AsReadOnly(),
                        DeclaredClockAndReset = declaredClockAndReset?.GetValueOrDefault(node.Id)
                    }).ToArray()),
                    Edges = Array.AsReadOnly(graph.Edges.ToArray()),
                    Hierarchy = graph.Hierarchy is { } hierarchy ? StudioHierarchyValidator.Freeze(hierarchy) : null
                };
            }
            else
            {
                StudioLoadResult<StudioGraphSnapshot> hwir = await _hwir.ReadAsync(pinnedHwir!, cancellationToken).ConfigureAwait(false);
                if (!hwir.Success || hwir.Value is null)
                    return new(null, "HWIR import failed: " + hwir.Error);
                graph = hwir.Value with { Trust = StudioDocumentTrust.StructuralOnly,
                    Notice = "READ ONLY / STRUCTURAL ONLY — no independently qualified C#↔RTL proof." };
            }
            if (syntheticAluExperiment is { } experiment &&
                (!string.Equals(project.ProjectId, "synthetic-8080-style-alu-u4-20261213", StringComparison.Ordinal) ||
                 !string.Equals(graph.TopModuleId, "module:" + experiment.Top, StringComparison.Ordinal)))
                return new(null, "Synthetic ALU experiment identity/top does not match the imported project graph.");

            StudioImportedSourceMap? sourceMap = null;
            StudioArtifactInspection[] sourceMaps = inspections.Where(a => a.Artifact.Kind == StudioArtifactKind.SourceMap).Take(2).ToArray();
            if (sourceMaps.Length > 1)
                return new(null, "Ambiguous source maps. A unique source-map artifact is required for graph navigation.");
            StudioArtifactInspection? source = sourceMaps.SingleOrDefault();
            if (source is not null)
            {
                sourceMap = await ReadSourceMapAsync(pinnedFiles[source.Artifact.Id], cancellationToken)
                    .ConfigureAwait(false);
                if (sourceMap.SnapshotId != project.ProjectId)
                    return new(null, "Source-map snapshotId differs from projectId.");
                if (sourceMap.Mappings.Any(m => m is null || m.Source is null || string.IsNullOrWhiteSpace(m.GraphNodeId) ||
                    string.IsNullOrWhiteSpace(m.Source.Repository) ||
                    string.IsNullOrWhiteSpace(m.Source.Commit) ||
                    string.IsNullOrWhiteSpace(m.Source.RelativePath)))
                    return new(null, "Incomplete source-map identity.");
                if (sourceMap.Mappings.Any(m => m.GraphNodeId.Length > 1024 || m.Source.RelativePath.Length > 4096 ||
                    (m.Source.Symbol?.Length ?? 0) > 1024 || m.Source.Repository.Length > 4096 || m.Source.Commit.Length > 256 ||
                    (m.Assembly?.Length ?? 0) > 4096 || (m.SourceIdentityDigest?.Length ?? 0) > 4096 ||
                    (m.Role?.Length ?? 0) > 4096 || (m.HwirNodeId?.Length ?? 0) > 4096 || (m.RtlSignal?.Length ?? 0) > 4096))
                    return new(null, "Source-map identity exceeds field limits.");
                if (sourceMap.Mappings.Any(m => new[] { m.GraphNodeId, m.Source.Repository, m.Source.Commit,
                        m.Source.RelativePath, m.Source.Symbol, m.Assembly, m.SourceIdentityDigest,
                        m.Role, m.HwirNodeId, m.RtlSignal }.Any(UnsafeSourceMapText)))
                    return new(null, "Source-map identity contains unsafe display controls.");
                if (sourceMap.Mappings.Any(m => m.Source.Line is <= 0 || m.Source.Column is <= 0))
                    return new(null, "Source-map coordinates must be positive when present.");
                if (sourceMap.Mappings.GroupBy(m => m.GraphNodeId, StringComparer.Ordinal)
                    .Any(g => g.Count() != 1))
                    return new(null, "Duplicate source-map node identity.");
                if (graph.SchemaVersion == StudioContractVersions.GraphV2)
                {
                    Dictionary<string, StudioGraphNode> nodes = graph.Nodes.ToDictionary(node => node.Id, StringComparer.Ordinal);
                    foreach (StudioImportedSourceMapping mapping in sourceMap.Mappings)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        string? hwirNode = mapping.GraphNodeId.StartsWith("hwir:", StringComparison.Ordinal)
                            ? mapping.GraphNodeId[5..] : null;
                        if (!nodes.TryGetValue(mapping.GraphNodeId, out StudioGraphNode? node) || node.Source != mapping.Source ||
                            node.Properties?.GetValueOrDefault("assembly") != mapping.Assembly ||
                            node.Properties?.GetValueOrDefault("sourceIdentityDigest") != mapping.SourceIdentityDigest ||
                            node.Properties?.GetValueOrDefault("sourceRole") != mapping.Role || mapping.HwirNodeId != hwirNode)
                            return new(null, "Hierarchy source map differs from its pinned HWIR origins.");
                    }
                }
            }

            StudioBridgeProvenance? bridgeProvenance = null;
            StudioArtifactInspection[] bridgeArtifacts = inspections.Where(a => a.Artifact.Kind == StudioArtifactKind.BridgeProvenance).ToArray();
            if (bridgeArtifacts.Length > 1) return new(null, "Multiple bridge provenance artifacts are unsupported.");
            if (bridgeArtifacts.Length == 1)
            {
                StudioArtifactInspection item = bridgeArtifacts[0];
                if (!item.HasDeclaredDigest || item.Artifact.ByteLength is null)
                    return new(null, "Bridge provenance requires a manifest digest and length.");
                bridgeProvenance = await ReadBridgeProvenanceAsync(pinnedFiles[item.Artifact.Id], cancellationToken)
                    .ConfigureAwait(false);
            }

            StudioSourceInventory? sourceInventory = null;
            bool sourceInventoryUnavailable = false;
            StudioArtifactInspection[] inventoryArtifacts = inspections.Where(a => a.Artifact.Kind == StudioArtifactKind.SourceInventory).ToArray();
            if (inventoryArtifacts.Length > 1) return new(null, "Multiple source inventories are unsupported.");
            if (inventoryArtifacts.Length == 1)
            {
                StudioArtifactInspection item = inventoryArtifacts[0];
                if (!item.HasDeclaredDigest || item.Artifact.ByteLength is null)
                    return new(null, "Source inventory requires a manifest digest and length.");
                try
                {
                    sourceInventory = await ReadSourceInventoryAsync(pinnedFiles[item.Artifact.Id], cancellationToken)
                        .ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is InvalidDataException or JsonException or InvalidOperationException or
                    KeyNotFoundException or FormatException or OverflowException)
                {
                    // A malformed or legacy inventory cannot authorize source joins. Keep the
                    // structurally valid project usable and omit source inventory projections.
                    sourceInventoryUnavailable = true;
                }
            }

            IReadOnlyDictionary<string, string>? capturedSourceTexts = null;
            StudioArtifactInspection[] sourceArtifacts = inspections.Where(a => a.Artifact.Kind == StudioArtifactKind.CapturedSources).ToArray();
            if (sourceArtifacts.Length > 1) return new(null, "Multiple captured source artifacts are unsupported.");
            if (sourceArtifacts.Length == 1)
            {
                StudioArtifactInspection item = sourceArtifacts[0];
                if (!item.HasDeclaredDigest || item.Artifact.ByteLength is null)
                    return new(null, "Captured sources require a manifest digest and length.");
                if (sourceInventory?.CapturedSourceFiles is not null && inventoryArtifacts.Length == 1)
                    capturedSourceTexts = await ReadCapturedSourcesAsync(pinnedFiles[item.Artifact.Id], sourceInventory,
                        inventoryArtifacts[0].ActualSha256, cancellationToken).ConfigureAwait(false);
                else sourceInventoryUnavailable = true;
            }
            IReadOnlyDictionary<string, IReadOnlyList<StudioObservedDependency>>? sourceDependencies = null;
            StudioArtifactInspection[] dependencyArtifacts = inspections.Where(a => a.Artifact.Kind == StudioArtifactKind.SourceDependencies).ToArray();
            if (dependencyArtifacts.Length > 1) return new(null, "Multiple source dependency artifacts are unsupported.");
            if (dependencyArtifacts.Length == 1)
            {
                StudioArtifactInspection item = dependencyArtifacts[0];
                if (!item.HasDeclaredDigest || item.Artifact.ByteLength is null || sourceInventory is null)
                    return new(null, "Source dependencies require digest-qualified inventory.");
                sourceDependencies = await ReadSourceDependenciesAsync(pinnedFiles[item.Artifact.Id], sourceInventory, cancellationToken).ConfigureAwait(false);
            }
            bool compactPresent = inspections.Any(x => x.Artifact.Id == "csc-compact-dependencies");
            bool shardPresent = inspections.Any(x => x.Artifact.Id == "csc-semantic-index" || x.Artifact.Id.StartsWith("csc-semantic-types-", StringComparison.Ordinal));
            if (compactPresent && shardPresent) throw new InvalidDataException("Multiple semantic replay representations are unsupported.");
            string? inventorySha = inventoryArtifacts.Length == 1 ? inventoryArtifacts[0].ActualSha256 : null;
            StudioSemanticShardReader.Result? semanticReplay = compactPresent
                ? await StudioCompactSemanticReader.ReadAsync(inspections, pinnedFiles, sourceInventory, inventorySha, cancellationToken).ConfigureAwait(false)
                : await StudioSemanticShardReader.ReadAsync(inspections, pinnedFiles, sourceInventory, inventorySha, cancellationToken).ConfigureAwait(false);
            // Compact replay explicitly supersedes the older dependency index. For
            // sharded publications retain a separately supplied legacy index.
            bool useReplayDependencies = semanticReplay is not null && (compactPresent || sourceDependencies is null);
            if (useReplayDependencies) sourceDependencies = semanticReplay!.Dependencies;

            if (bridgeProvenance?.SourceKind == "capturedWorkingTree" &&
                (sourceInventory?.SourceCaptureSha256 != bridgeProvenance.SourceCaptureSha256 ||
                 sourceMap is null || !sourceMap.Mappings.Any(m => m.Source.Commit == bridgeProvenance.BaseCommit &&
                     m.Source.RelativePath == bridgeProvenance.SourcePath)))
                return new(null, "Captured bridge provenance does not match source inventory and source map.");

            StudioArtifactInspection[] rawSlotArtifacts = inspections.Where(a => a.Artifact.Id == "raw-slot-candidate").ToArray();
            if (rawSlotArtifacts.Length > 0 && sourceInventory?.CapturedSourceFiles is not null)
            {
                if (rawSlotArtifacts.Length != 1 || rawSlotArtifacts[0].Artifact.Kind != StudioArtifactKind.CandidateRunProvenance ||
                    !rawSlotArtifacts[0].HasDeclaredDigest || rawSlotArtifacts[0].ActualSize > 64 * 1024 || capturedSourceTexts is null || sourceMap is null)
                    throw new InvalidDataException("Raw-slot provenance requires captured source inventory and source map.");
                using JsonDocument document = JsonDocument.Parse(await ReadBoundedAsync(pinnedFiles[rawSlotArtifacts[0].Artifact.Id],
                    64 * 1024, cancellationToken).ConfigureAwait(false));
                JsonElement raw = document.RootElement; RejectDuplicateSourceMapProperties(raw, cancellationToken);
                if (raw.GetProperty("schema").GetString() != "circuitweave.raw-slot-candidate/v1" || raw.GetProperty("status").GetString() != "unqualified")
                    throw new InvalidDataException("Invalid raw-slot candidate provenance.");
                foreach ((string? field, string? suffix) in new[] {
                    ("stagesSha256", "/HybridCPU_ISE/CloseToHSL/Core/Decoder/DeclarativeDecoderStages.cs"),
                    ("layoutSha256", "/HybridCPU_ISE/NonRTL/Arch/Compat/VLIW_Instruction.Layout.cs"),
                    ("metadataSha256", "/HybridCPU_ISE/CloseToHSL/Core/Pipeline/Metadata/BundleMetadata.cs") })
                {
                    string? hash = raw.GetProperty(field).GetString();
                    StudioCapturedSourceFile[] files = sourceInventory.CapturedSourceFiles.Where(f => f.Path.Replace('\\', '/').EndsWith(suffix, StringComparison.OrdinalIgnoreCase) && f.Sha256 == hash).ToArray();
                    if (hash is not { Length: 64 } || !hash.All(char.IsAsciiHexDigit) || files.Length != 1 || !capturedSourceTexts.ContainsKey(files[0].Path))
                        throw new InvalidDataException("Raw-slot provenance source differs from captured inventory.");
                }
                if (!sourceMap.Mappings.Any(m => m.GraphNodeId == "module:raw_slot_projection" &&
                    m.Source.RelativePath == "HybridCPU_ISE/CloseToHSL/Core/Decoder/DeclarativeDecoderStages.cs" &&
                    m.Source.Symbol == "YAKSys_Hybrid_CPU.Core.Decoder.RawSlotReader.Read" &&
                    sourceInventory.Symbols.SelectMany(t => t.Members ?? Array.Empty<StudioSourceInventoryMember>()).Any(member =>
                        member.Id.StartsWith("M:YAKSys_Hybrid_CPU.Core.Decoder.RawSlotReader.Read(", StringComparison.Ordinal) &&
                        member.Locations.Any(location => location.File.Replace('\\', '/').EndsWith("/" + m.Source.RelativePath, StringComparison.OrdinalIgnoreCase) &&
                            (m.Source.Line is null || m.Source.Line == location.Line) && (m.Source.Column is null || m.Source.Column == location.Column)))))
                    throw new InvalidDataException("Raw-slot source map differs from captured inventory.");
            }

            StudioArtifactInspection[] rawBundleArtifacts = inspections.Where(a => a.Artifact.Id == "raw-bundle-candidate").ToArray();
            if (rawBundleArtifacts.Length > 0 && sourceInventory?.CapturedSourceFiles is not null)
            {
                if (rawBundleArtifacts.Length != 1 || rawBundleArtifacts[0].Artifact.Kind != StudioArtifactKind.CandidateRunProvenance ||
                    !rawBundleArtifacts[0].HasDeclaredDigest || rawBundleArtifacts[0].ActualSize > 64 * 1024 || capturedSourceTexts is null || sourceMap is null)
                    throw new InvalidDataException("Raw-bundle provenance requires captured source inventory and source map.");
                using JsonDocument document = JsonDocument.Parse(await ReadBoundedAsync(pinnedFiles[rawBundleArtifacts[0].Artifact.Id],
                    64 * 1024, cancellationToken).ConfigureAwait(false));
                JsonElement raw = document.RootElement; RejectDuplicateSourceMapProperties(raw, cancellationToken);
                if (raw.GetProperty("schema").GetString() != "circuitweave.raw-bundle-candidate/v1" || raw.GetProperty("status").GetString() != "unqualified")
                    throw new InvalidDataException("Invalid raw-bundle candidate provenance.");
                JsonElement hashes = raw.GetProperty("sourceHashes");
                string[] suffixes = new[] { "/HybridCPU_ISE/CloseToHSL/Core/Decoder/DeclarativeDecoderStages.cs", "/HybridCPU_ISE/NonRTL/Arch/Compat/VLIW_Instruction.Layout.cs", "/HybridCPU_ISE/CloseToHSL/Core/Pipeline/Metadata/BundleMetadata.cs" };
                if (hashes.ValueKind != JsonValueKind.Array || hashes.GetArrayLength() != suffixes.Length) throw new InvalidDataException("Invalid raw-bundle source identities.");
                for (int i = 0; i < suffixes.Length; i++)
                {
                    string? hash = hashes[i].GetString();
                    StudioCapturedSourceFile[] files = sourceInventory.CapturedSourceFiles.Where(f => f.Path.Replace('\\', '/').EndsWith(suffixes[i], StringComparison.OrdinalIgnoreCase) && f.Sha256 == hash).ToArray();
                    if (hash is not { Length: 64 } || !hash.All(char.IsAsciiHexDigit) || files.Length != 1 || !capturedSourceTexts.ContainsKey(files[0].Path))
                        throw new InvalidDataException("Raw-bundle provenance source differs from captured inventory.");
                }
                foreach ((string? nodeId, string? symbol) in new[] { ("module:raw_bundle_projection", "YAKSys_Hybrid_CPU.Core.Decoder.RawBundleReader.Read"), ("module:raw_slot_projection", "YAKSys_Hybrid_CPU.Core.Decoder.RawSlotReader.Read") })
                    if (!sourceMap.Mappings.Any(m => m.GraphNodeId == nodeId && m.Source.RelativePath == "HybridCPU_ISE/CloseToHSL/Core/Decoder/DeclarativeDecoderStages.cs" && m.Source.Symbol == symbol &&
                        sourceInventory.Symbols.SelectMany(t => t.Members ?? Array.Empty<StudioSourceInventoryMember>()).Any(member => member.Id.StartsWith("M:" + symbol + "(", StringComparison.Ordinal) && member.Locations.Any(location =>
                            location.File.Replace('\\', '/').EndsWith("/" + m.Source.RelativePath, StringComparison.OrdinalIgnoreCase) && (m.Source.Line is null || m.Source.Line == location.Line) && (m.Source.Column is null || m.Source.Column == location.Column)))))
                        throw new InvalidDataException("Raw-bundle source map differs from captured inventory.");
            }

            StudioSchedulerCallProvenance? schedulerCall = null;
            StudioArtifactInspection[] schedulerArtifacts = inspections.Where(a => a.Artifact.Id == "scheduler-call-provenance").ToArray();
            if (schedulerArtifacts.Length > 0)
            {
                if (schedulerArtifacts.Length != 1 || schedulerArtifacts[0].Artifact.Kind != StudioArtifactKind.CandidateRunProvenance ||
                    !schedulerArtifacts[0].HasDeclaredDigest || schedulerArtifacts[0].ActualSize > 64 * 1024 ||
                    sourceInventory?.CapturedSourceFiles is null || capturedSourceTexts is null || sourceMap is null)
                    throw new InvalidDataException("Scheduler call provenance requires captured source inventory and source map.");
                using JsonDocument schedulerDocument = JsonDocument.Parse(await ReadBoundedAsync(pinnedFiles[schedulerArtifacts[0].Artifact.Id],
                    64 * 1024, cancellationToken).ConfigureAwait(false));
                JsonElement value = schedulerDocument.RootElement; RejectDuplicateSourceMapProperties(value, cancellationToken);
                string Required(string name, int max)
                {
                    string? text = value.GetProperty(name).GetString();
                    if (string.IsNullOrWhiteSpace(text) || text.Length > max || UnsafeSourceMapText(text)) throw new InvalidDataException("Invalid scheduler provenance " + name);
                    return text;
                }
                static bool Hex(string s, int length) => s.Length == length && s.All(char.IsAsciiHexDigit);
                string commit = Required("baseCommit", 40); string hwirDigest = Required("hwirSha256", 64);
                if (Required("schema", 128) != "circuitweave.scheduler-call-provenance/v1" || Required("status", 64) != "candidate-unqualified" ||
                    !Hex(commit, 40) || !Hex(hwirDigest, 64) || Required("sourceCaptureSha256", 64) != sourceInventory.SourceCaptureSha256)
                    throw new InvalidDataException("Invalid scheduler provenance identity.");
                JsonElement sourceArray = value.GetProperty("sources");
                if (sourceArray.ValueKind != JsonValueKind.Array || sourceArray.GetArrayLength() != 2) throw new InvalidDataException("Scheduler provenance requires two sources.");
                List<StudioSchedulerCallSource> sourceList = new List<StudioSchedulerCallSource>();
                foreach (JsonElement entry in sourceArray.EnumerateArray())
                {
                    string Entry(string name, int max)
                    {
                        string? text = entry.GetProperty(name).GetString();
                        if (string.IsNullOrWhiteSpace(text) || text.Length > max || UnsafeSourceMapText(text)) throw new InvalidDataException("Invalid scheduler source " + name);
                        return text;
                    }
                    string path = Entry("path", 4096); string hash = Entry("sha256", 64); string symbol = Entry("symbol", 4096); string role = Entry("role", 64);
                    if (Path.IsPathRooted(path) || path.Contains(':') || path.Replace('\\', '/').Split('/').Any(x => x is "" or "." or "..") || !Hex(hash, 64))
                        throw new InvalidDataException("Unsafe scheduler source identity.");
                    string suffix = "/" + path.Replace('\\', '/');
                    StudioCapturedSourceFile[] files = sourceInventory.CapturedSourceFiles.Where(f => f.Path.Replace('\\', '/').EndsWith(suffix, StringComparison.OrdinalIgnoreCase) && f.Sha256 == hash).ToArray();
                    if (files.Length != 1 || !capturedSourceTexts.ContainsKey(files[0].Path) ||
                        !sourceInventory.Symbols.SelectMany(t => t.Members ?? Array.Empty<StudioSourceInventoryMember>()).Any(m =>
                            (m.Id == "F:" + symbol || m.Id.StartsWith("M:" + symbol + "(", StringComparison.Ordinal)) && m.Locations.Any(l => string.Equals(l.File, files[0].Path, StringComparison.OrdinalIgnoreCase))))
                        throw new InvalidDataException("Scheduler provenance source differs from captured inventory.");
                    sourceList.Add(new(path, hash, symbol, role));
                }
                if (sourceList.Count(x => x.Role == "field-declaration") != 1 || sourceList.Count(x => x.Role == "call-prefix") != 1 ||
                    !sourceMap.Mappings.Any(m => m.Source.Commit == commit && m.Source.RelativePath == sourceList.Single(x => x.Role == "call-prefix").Path && m.Source.Symbol == sourceList.Single(x => x.Role == "call-prefix").Symbol))
                    throw new InvalidDataException("Scheduler provenance source roles or map differ.");
                StudioArtifactInspection[] canonicalItems = inspections.Where(a => a.Artifact.Id == "scheduler-canonical-hwir").ToArray();
                bool canonicalMatched = false;
                if (canonicalItems.Length > 0)
                {
                    if (canonicalItems.Length != 1 || canonicalItems[0].Artifact.Kind != StudioArtifactKind.CandidateRunProvenance ||
                        !canonicalItems[0].HasDeclaredDigest || canonicalItems[0].ActualSize > 8 * 1024 * 1024)
                        throw new InvalidDataException("Invalid scheduler canonical HWIR artifact.");
                    byte[] bytes = await ReadBoundedAsync(pinnedFiles[canonicalItems[0].Artifact.Id],
                        8 * 1024 * 1024, cancellationToken).ConfigureAwait(false);
                    byte[] prefix = Encoding.UTF8.GetBytes("CircuitWeave/HWIR/canonical/v1\n");
                    using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                    hash.AppendData(prefix); hash.AppendData(bytes);
                    if (!string.Equals(Convert.ToHexString(hash.GetHashAndReset()), hwirDigest, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Scheduler canonical HWIR digest differs from provenance.");
                    using JsonDocument canonicalDocument = JsonDocument.Parse(bytes);
                    RejectDuplicateSourceMapProperties(canonicalDocument.RootElement, cancellationToken);
                    if (!canonicalDocument.RootElement.TryGetProperty("domain", out JsonElement domain) ||
                        domain.GetString() != "CircuitWeave/HWIR/canonical/v1")
                        throw new InvalidDataException("Unsupported canonical HWIR domain.");
                    Dictionary<string, JsonElement> canonicalOrigins = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
                    foreach (JsonElement module in canonicalDocument.RootElement.GetProperty("modules").EnumerateArray())
                    {
                        string moduleId = module.GetProperty("id").GetString() ?? throw new InvalidDataException("Missing canonical module identity.");
                        void AddOrigin(JsonElement element, string graphId)
                        {
                            if (element.TryGetProperty("origin", out JsonElement origin) && origin.ValueKind == JsonValueKind.Object &&
                                !canonicalOrigins.TryAdd(graphId, origin))
                                throw new InvalidDataException("Duplicate canonical origin identity.");
                        }
                        AddOrigin(module, "module:" + moduleId);
                        foreach (JsonElement node in module.GetProperty("nodes").EnumerateArray())
                            AddOrigin(node, "hwir:" + moduleId + ":" + node.GetProperty("id").GetString());
                        foreach (JsonElement instance in module.GetProperty("instances").EnumerateArray())
                            AddOrigin(instance, "instance:" + moduleId + ":" + instance.GetProperty("id").GetString());
                    }
                    foreach (StudioImportedSourceMapping mapping in sourceMap.Mappings)
                    {
                        if (!canonicalOrigins.TryGetValue(mapping.GraphNodeId, out JsonElement origin) ||
                            origin.GetProperty("repository").GetString() != mapping.Source.Repository ||
                            origin.GetProperty("commit").GetString() != mapping.Source.Commit ||
                            origin.GetProperty("path").GetString() != mapping.Source.RelativePath ||
                            origin.GetProperty("assembly").GetString() != mapping.Assembly ||
                            origin.GetProperty("identityDigest").GetString() != mapping.SourceIdentityDigest ||
                            !string.Equals(origin.GetProperty("role").GetString(), mapping.Role, StringComparison.OrdinalIgnoreCase) ||
                            origin.GetProperty("type").GetString() + "." + origin.GetProperty("member").GetString() != mapping.Source.Symbol ||
                            (origin.TryGetProperty("line", out JsonElement line) ? line.GetInt32() : (int?)null) != mapping.Source.Line ||
                            (origin.TryGetProperty("column", out JsonElement column) ? column.GetInt32() : (int?)null) != mapping.Source.Column)
                            throw new InvalidDataException("Scheduler source map differs from canonical HWIR origin.");
                    }
                    StudioLoadResult<StudioGraphSnapshot> canonicalGraph = await _hwir.ReadAsync(pinnedFiles[canonicalItems[0].Artifact.Id], cancellationToken).ConfigureAwait(false);
                    if (!canonicalGraph.Success || canonicalGraph.Value is null)
                        throw new InvalidDataException("Canonical HWIR graph import failed: " + canonicalGraph.Error);
                    graph = canonicalGraph.Value with
                    {
                        Trust = StudioDocumentTrust.StructuralOnly,
                        Notice = "READ ONLY / STRUCTURAL ONLY — graph imported from digest-matched canonical HWIR; no independently qualified proof.",
                        Nodes = Array.AsReadOnly(canonicalGraph.Value.Nodes.ToArray()),
                        Edges = Array.AsReadOnly(canonicalGraph.Value.Edges.ToArray())
                    };
                    canonicalMatched = true;
                }
                schedulerCall = new(commit, hwirDigest, sourceList.AsReadOnly(), canonicalMatched);
            }

            StudioSignalCatalog? signals = null;
            StudioVcdTimeline? timeline = null;
            StudioArtifactInspection[] traces = inspections.Where(a => a.Artifact.Kind == StudioArtifactKind.VcdWaveform).Take(2).ToArray();
            StudioArtifactInspection? waveform = traces.Length == 1 ? traces[0] : null;
            if (waveform is not null)
            {
                string pinnedWaveform = pinnedFiles[waveform.Artifact.Id];
                StudioLoadResult<StudioSignalCatalog> vcd = await _vcd.ReadHeaderAsync(pinnedWaveform, cancellationToken)
                    .ConfigureAwait(false);
                if (!vcd.Success) return new(null, "VCD header rejected: " + vcd.Error);
                signals = vcd.Value;
                if (waveform.ActualSize <= 32 * 1024 * 1024)
                {
                    StudioLoadResult<StudioVcdTimeline> values = await _timeline.ReadAsync(pinnedWaveform, cancellationToken)
                        .ConfigureAwait(false);
                    if (!values.Success) return new(null, "VCD transitions rejected: " + values.Error);
                    timeline = values.Value;
                }
            }

            string? rtlText = null;
            string? rtlPath = null;
            StudioArtifactInspection[] rtlArtifacts = inspections.Where(a => a.Artifact.Kind == StudioArtifactKind.SystemVerilog).ToArray();


            List<StudioRtlPreview> rtlPreviews = new List<StudioRtlPreview>();
            foreach (StudioArtifactInspection item in rtlArtifacts.Take(8))
            {
                string? text = null;
                string? reason = null;
                if (item.ActualSize > 1_000_000) reason = "Text preview disabled above 1 MB.";
                else
                {
                    try
                    {
                        text = await File.ReadAllTextAsync(pinnedFiles[item.Artifact.Id],
                            new UTF8Encoding(false, true), cancellationToken).ConfigureAwait(false);
                    }
                    catch (DecoderFallbackException) { reason = "SystemVerilog artifact is not valid UTF-8."; }
                }
                rtlPreviews.Add(new(item.Artifact.Id, item.AbsolutePath, item.ActualSha256,
                    item.HasDeclaredDigest, item.ActualSize, text, reason));
            }

            if (rtlArtifacts.Length == 1)
            {
                rtlPath = rtlArtifacts[0].AbsolutePath;
                rtlText = rtlPreviews[0].Text;
            }

            // Only already verified private artifact copies are read; MLIR is
            // presentation data, never a request to invoke CIRCT.
            List<StudioMlirPreview> mlirPreviews = new List<StudioMlirPreview>();
            StudioArtifactInspection[] mlirArtifacts = inspections.Where(a => a.Artifact.Kind == StudioArtifactKind.Mlir).ToArray();
            foreach (StudioArtifactInspection? item in mlirArtifacts.Take(8))
            {
                string? text = null;
                string? reason = null;
                if (item.ActualSize > 1_000_000) reason = "Text preview disabled above 1 MB.";
                else
                {
                    try
                    {
                        text = await File.ReadAllTextAsync(pinnedFiles[item.Artifact.Id],
                            new UTF8Encoding(false, true), cancellationToken).ConfigureAwait(false);
                    }
                    catch (DecoderFallbackException) { reason = "MLIR artifact is not valid UTF-8."; }
                }
                mlirPreviews.Add(new(item.Artifact.Id, item.AbsolutePath, item.ActualSha256,
                    item.HasDeclaredDigest, item.ActualSize, text, reason));
            }

            List<string> diagnostics = new List<string>
            {
                "No compilation or verification started by Studio.",
                "Artifact hashes prove file integrity only, not RTL equivalence.",
                "Source-to-RTL names remain unqualified until compiler evidence is available."
            };
            if (traces.Length > 1)
                diagnostics.Add("Multiple VCD artifacts. No unique waveform is bound to this view.");
            if (rtlArtifacts.Length > 1)
                diagnostics.Add("Multiple RTL artifacts. Select an exact document or design root.");
            if (!allArtifactsPinned)
                diagnostics.Add("Legacy artifact admission: one or more artifacts lack a complete SHA-256/byte-length pin; artifact-set coherence is unavailable.");
            if (sourceInventoryUnavailable)
                diagnostics.Add("Source inventory/captured-source linkage is unavailable or unsupported; no source bytes were joined to project artifacts.");
            if (mlirArtifacts.Length > 8)
                diagnostics.Add("MLIR preview limited to the first 8 published artifacts.");
            if (rtlArtifacts.Length > 8)
                diagnostics.Add("SystemVerilog preview limited to the first 8 published artifacts.");
            if (inspections.Count(a => IsPhysicalReportPreviewCandidate(a.Artifact)) > MaxPhysicalReportPreviews)
                diagnostics.Add("Physical report text preview limited to the first 8 published candidates.");
            if (inspections.Count(a => IsYosysNetlistPreviewCandidate(a.Artifact)) > MaxYosysNetlistPreviews)
                diagnostics.Add("Yosys JSON structural preview limited to the first 4 published candidates.");
            if (sourceMap is not null && sourceMap.Mappings.Any(m => m.RtlSignal is not null))
                diagnostics.Add("Candidate RTL signal links present: NOT independently attested.");
            if (project.Artifacts.Any(a => a.Kind == StudioArtifactKind.VerificationReport))
                diagnostics.Add("Verification report is present but has NOT been qualified by an independent verifier.");

            List<StudioRetireTraceDocument> traceDocuments = new List<StudioRetireTraceDocument>();
            foreach (StudioArtifactInspection? trace in inspections.Where(a => a.Artifact.Kind == StudioArtifactKind.RetireTrace))
            {
                cancellationToken.ThrowIfCancellationRequested();
                StudioLoadResult<StudioRetireTraceDocument> resultTrace = await _retire.ReadDocumentAsync(pinnedFiles[trace.Artifact.Id],
                    cancellationToken).ConfigureAwait(false);
                if (!resultTrace.Success)
                {
                    diagnostics.Add("Unsupported candidate trace '" + trace.Artifact.Id +
                        "': " + resultTrace.Error);
                    continue;
                }
                traceDocuments.Add(resultTrace.Value!);
            }

            // Unreferenced sidecar remains purely diagnostic. Capture it in the same
            // private storage; it MUST NOT influence snapshot acceptance or trust.
            StudioPublishedBuildState? buildState = null;
            if (hwirArtifact is not null)
            {
            await TryCaptureDiagnosticSidecarsAsync(tree, root, pinnedRoot, hwirArtifact.AbsolutePath, cancellationToken).ConfigureAwait(false);
            StudioLoadResult<StudioPublishedBuildState> state = await _buildState.ReadAsync(pinnedRoot, pinnedHwir!, project.ProjectId,
                cancellationToken).ConfigureAwait(false);
            if (state.Success)
            {
                buildState = state.Value;
                diagnostics.Add("Build-state is unreferenced diagnostic metadata; candidateOnly, NOT ATTESTED.");
            }
            else if (hwirArtifact.Artifact.RelativePath.StartsWith("snapshots/", StringComparison.Ordinal))
                diagnostics.Add("Build-state unavailable: " + state.Error);
            }

            StudioRtlMappingCandidateSet? rtlMappingCandidates = null;
            if (pinnedHwir is not null) {
            StudioLoadResult<StudioRtlMappingCandidateSet> mappingCandidate =
                await new StudioRtlMappingCandidateReader().ReadAsync(pinnedRoot, pinnedHwir,
                    project, graph, inspections, buildState, cancellationToken).ConfigureAwait(false);
            if (mappingCandidate.Success)
            {
                rtlMappingCandidates = mappingCandidate.Value;
                diagnostics.Add("RTL mapping candidate rows are producer proposals only: UNQUALIFIED; no source-to-RTL attestation or highlighting.");
            }
            else if (mappingCandidate.Error is not null &&
                     !mappingCandidate.Error.Contains("sidecar absent", StringComparison.Ordinal))
                diagnostics.Add(mappingCandidate.Error);
            }

            StudioCsrCandidateRunReceipt? csrReceipt = null;
            StudioCsrCandidateRunHwir? csrRunHwir = null;
            StudioVectorPodCsrReceiptSummary? vectorPodCsrReceipts = null;
            StudioLegacyVectorPodCsrReceiptSummary? legacyVectorPodCsrReceipts = null;
            StudioImmediateDispatchReceipt? immediateDispatchReceipt = null;
            StudioSchedulerRunEvidenceReceipt? schedulerRunEvidenceReceipt = null;
            StudioSmtRankTailReceiptSummary? smtRankTailReceipts = null;
            StudioSchedulerCycleCounterReceipt? schedulerCycleCounterReceipt = null;
            StudioStageflowCsrSemanticsReceipt? stageflowCsrSemanticsReceipt = null;
            StudioSmtRankCollectedCrosscheck? smtRankCollectedCrosscheck = null;
            StudioCsrStorageEventCrosscheck? csrStorageEventCrosscheck = null;
            StudioMemoryLogicalEventCandidate? memoryLogicalEventCandidate = null;
            StudioPipelineMemoryStepReceipts? pipelineMemoryStepReceipts = null;
            StudioAssistRankedCandidateChain? assistRankedCandidateChain = null;
            StudioAssistReservationSummary? assistReservation = null;
            StudioAssistAttemptChainSummary? assistAttemptChain = null;
            StudioStageBLaneSummary? stageBLane = null;
            StudioSmtAssistRankReachabilitySummary? smtAssistRankReachability = null;
            StudioConsumedDecodedBundleSlotsSummary? consumedDecodedBundleSlots = null;
            StudioPageFaultDeliveryRtlReceipt? pageFaultDeliveryRtlReceipt = null;
            StudioStageAwareFaultWinnerRtlReceipt? stageAwareFaultWinnerRtlReceipt = null;
            StudioTrapEntryRetireRtlReceipt? trapEntryRetireRtlReceipt = null;
            StudioSchedulerTdmPhaseReceipt? schedulerTdmPhaseReceipt = null;
            StudioVectorSegmentReadRtlReceipt? vectorSegmentReadRtlReceipt = null;
            StudioSchedulerTdmLegacyRankReceipt? schedulerTdmLegacyRankReceipt = null;
            StudioSmtLegalityGuardPlaneCrosscheck? smtLegalityGuardPlaneCrosscheck = null;
            StudioPageFaultComposedRtlReceipt? pageFaultComposedRtlReceipt = null;
            StudioSmtDuplicateRetryCrosscheck? smtDuplicateRetryCrosscheck = null;
            StudioSmtNominationRepeatCandidate? smtNominationRepeatCandidate = null;
            StudioTypedSlotFactsRunReceipt? typedSlotFactsRunReceipt = null;
            List<StudioFormalRunCandidate> formalRunCandidates = new();
            foreach (StudioArtifactInspection formalReceipt in inspections
                         .Where(item => item.Artifact.Kind == StudioArtifactKind.CandidateRunProvenance &&
                             item.Artifact.Id.StartsWith("ext14-formal-", StringComparison.Ordinal))
                         .Take(8))
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    byte[] formalBytes = await ReadBoundedAsync(pinnedFiles[formalReceipt.Artifact.Id],
                        128 * 1024, cancellationToken).ConfigureAwait(false);
                    using JsonDocument formalDocument = JsonDocument.Parse(formalBytes,
                        new JsonDocumentOptions { MaxDepth = 12 });
                    string reportId = formalDocument.RootElement.GetProperty("reportArtifactId").GetString()
                        ?? throw new InvalidDataException("Formal candidate has no report artifact ID.");
                    StudioArtifactInspection reportInspection = inspections.SingleOrDefault(item => item.Artifact.Id == reportId)
                        ?? throw new InvalidDataException("Formal candidate report is not present in the project snapshot.");
                    byte[] reportBytes = await ReadBoundedAsync(pinnedFiles[reportId], 32 * 1024 * 1024,
                        cancellationToken).ConfigureAwait(false);
                    formalRunCandidates.Add(new FormalRunCandidateReader().Read(project, inspections,
                        formalReceipt, formalBytes, reportBytes, buildState, cancellationToken));
                    diagnostics.Add("Formal run candidate is manifest-bound producer data only: StructuralOnly; Formal NotRun; no proof qualification.");
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or
                    UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or
                    InvalidOperationException or KeyNotFoundException or OverflowException)
                {
                    diagnostics.Add("Formal run candidate unavailable: bounded parsing, manifest binding, or producer build-state consistency check failed.");
                }
            }
            if (inspections.Count(item => item.Artifact.Kind == StudioArtifactKind.CandidateRunProvenance &&
                    item.Artifact.Id.StartsWith("ext14-formal-", StringComparison.Ordinal)) > 8)
                diagnostics.Add("Formal run candidate preview limited to the first 8 receipts.");
            CsrCandidateRunReceiptReader csrReader = new();
            string csrReceiptId = CsrCandidateRunReceiptReader.IsSupportedProject(project.ProjectId)
                ? csrReader.GetReceiptArtifactId(project) : string.Empty;
            if (csrReceiptId.Length > 0 && inspections.Any(a => a.Artifact.Id == csrReceiptId))
            {
                try
                {
                    byte[] capturedReceipt = await ReadBoundedAsync(pinnedFiles[csrReceiptId],
                        16 * 1024, cancellationToken).ConfigureAwait(false);
                    csrReceipt = csrReader.Read(project, inspections,
                        capturedReceipt, cancellationToken, sourceInventory?.CapturedSourceFiles);
                    diagnostics.Add("CSR candidate run receipt is producer-reported data: StructuralOnly; Formal NotRun; no Golden equivalence.");
                    if (csrReceipt.RunHwirArtifactMatchesReceipt)
                    {
                        string runHwirId = csrReader.GetRunHwirArtifactId(project);
                        StudioArtifactInspection runHwirArtifact = inspections.Single(item => item.Artifact.Id == runHwirId);
                        StudioLoadResult<StudioGraphSnapshot> runGraph = await _hwir.ReadAsync(
                            pinnedFiles[runHwirId], cancellationToken).ConfigureAwait(false);
                        if (runGraph.Success && runGraph.Value is { } parsedRunGraph)
                        {
                            StudioGraphSnapshot candidateGraph = parsedRunGraph with
                            {
                                SnapshotId = "csr-run-hwir:" + runHwirId,
                                Title = "CSR run HWIR (candidate structural inspection)",
                                Nodes = Array.AsReadOnly(parsedRunGraph.Nodes.ToArray()),
                                Edges = Array.AsReadOnly(parsedRunGraph.Edges.ToArray()),
                                Notice = "Receipt-bound producer candidate. Separate serialization from the published preview; matching display identifiers do not establish HWIR equivalence or proof."
                            };
                            csrRunHwir = new(runHwirId, runHwirArtifact.ActualSha256,
                                candidateGraph, string.Equals(candidateGraph.TopModuleId, graph.TopModuleId,
                                    StringComparison.Ordinal));
                        }
                        else diagnostics.Add("CSR candidate run-HWIR graph unavailable: " + (runGraph.Error ?? "unsupported HWIR."));
                    }
                    if (!csrReceipt.RunHwirArtifactMatchesReceipt)
                        diagnostics.Add("CSR publication does not include the candidate run-HWIR bytes; the receipt's run-file digest cannot be checked. The Studio preview is a separate serialization.");
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or
                    UnauthorizedAccessException or ArgumentException or InvalidOperationException or KeyNotFoundException)
                {
                    diagnostics.Add("CSR run receipt view unavailable: " + ex.Message);
                }
            }

            if (project.ProjectId == VectorPodCsrReceiptReader.SupportedProjectId)
            {
                try
                {
                    byte[] candidateReceipt = await ReadBoundedAsync(
                        pinnedFiles[VectorPodCsrReceiptReader.CandidateReceiptArtifactId], 16 * 1024,
                        cancellationToken).ConfigureAwait(false);
                    byte[] simulationReceipt = await ReadBoundedAsync(
                        pinnedFiles[VectorPodCsrReceiptReader.SimulationReceiptArtifactId], 16 * 1024,
                        cancellationToken).ConfigureAwait(false);
                    byte[] verificationReceipt = await ReadBoundedAsync(
                        pinnedFiles[VectorPodCsrReceiptReader.VerificationReceiptArtifactId], 16 * 1024,
                        cancellationToken).ConfigureAwait(false);
                    if (LegacyVectorPodCsrReceiptReader.HasExactSchemaTuple(candidateReceipt, simulationReceipt, verificationReceipt))
                    {
                        legacyVectorPodCsrReceipts = new LegacyVectorPodCsrReceiptReader().Read(project, inspections,
                            candidateReceipt, simulationReceipt, verificationReceipt, cancellationToken);
                        diagnostics.Add("Legacy VectorPod CSR receipts are producer-reported observations only: UNQUALIFIED; StructuralOnly; Formal NotRun; no Golden equivalence or hardware proof.");
                    }
                    else
                    {
                        vectorPodCsrReceipts = new VectorPodCsrReceiptReader().Read(project, inspections,
                            candidateReceipt, simulationReceipt, verificationReceipt, cancellationToken);
                        diagnostics.Add("VectorPod CSR candidate/simulation/verification receipts are producer-reported observations only: UNQUALIFIED; StructuralOnly; Formal NotRun; no Golden equivalence or hardware proof.");
                    }
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or
                    UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or
                    InvalidOperationException or KeyNotFoundException or OverflowException)
                {
                    diagnostics.Add("VectorPod CSR receipt observation unavailable: " + ex.Message);
                }
            }

            if (project.ProjectId == ImmediateDispatchReceiptReader.SupportedProjectId &&
                inspections.Any(a => a.Artifact.Id == ImmediateDispatchReceiptReader.ArtifactId))
            {
                try
                {
                    byte[] receipt = await ReadBoundedAsync(pinnedFiles[ImmediateDispatchReceiptReader.ArtifactId],
                        16 * 1024, cancellationToken).ConfigureAwait(false);
                    immediateDispatchReceipt = new ImmediateDispatchReceiptReader().Read(project, inspections, receipt, cancellationToken);
                    diagnostics.Add("Immediate dispatch is a producer-reported unattested finite candidate: UNQUALIFIED; no Golden equivalence or formal proof.");
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or
                    UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or
                    InvalidOperationException or KeyNotFoundException or OverflowException)
                {
                    diagnostics.Add("Immediate-dispatch receipt observation unavailable: " + ex.Message);
                }
            }
            else if (project.ProjectId == ImmediateDispatchReceiptReader.SupportedProjectId)
                diagnostics.Add("Immediate-dispatch receipt observation unavailable: receipt artifact is not published.");

            if (project.ProjectId == SchedulerRunEvidenceReceiptReader.SupportedProjectId)
            {
                if (inspections.Any(item => item.Artifact.Id == SchedulerRunEvidenceReceiptReader.ReceiptArtifactId))
                {
                    try
                    {
                        byte[] receipt = await ReadBoundedAsync(
                            pinnedFiles[SchedulerRunEvidenceReceiptReader.ReceiptArtifactId], 16 * 1024,
                            cancellationToken).ConfigureAwait(false);
                        schedulerRunEvidenceReceipt = new SchedulerRunEvidenceReceiptReader().Read(
                            project, inspections, receipt, cancellationToken);
                        diagnostics.Add("Scheduler simulation and class-admission results are producer-reported only: UNQUALIFIED; StructuralOnly; Formal NotRun; no processor equivalence claim.");
                    }
                    catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or
                        UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or
                        InvalidOperationException or KeyNotFoundException or OverflowException)
                    {
                        diagnostics.Add("Scheduler run-evidence observation unavailable: " + ex.Message);
                    }
                }
                else diagnostics.Add("Scheduler run-evidence observation unavailable: receipt artifact is not published.");
            }

            if (project.ProjectId == SchedulerCycleCounterReceiptReader.SupportedProjectId)
            {
                if (inspections.Any(item => item.Artifact.Id == SchedulerCycleCounterReceiptReader.ReceiptArtifactId))
                {
                    try
                    {
                        byte[] receipt = await ReadBoundedAsync(
                            pinnedFiles[SchedulerCycleCounterReceiptReader.ReceiptArtifactId], 16 * 1024,
                            cancellationToken).ConfigureAwait(false);
                        schedulerCycleCounterReceipt = new SchedulerCycleCounterReceiptReader().Read(
                            project, inspections, receipt, cancellationToken);
                        diagnostics.Add("Scheduler-cycle-counter observations are producer-reported only: UNQUALIFIED; StructuralOnly; Formal NotRun; no scheduler, RTL or hardware equivalence claim.");
                    }
                    catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or
                        UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or
                        InvalidOperationException or KeyNotFoundException or OverflowException)
                    {
                        diagnostics.Add("Scheduler-cycle-counter receipt observation unavailable: " + ex.Message);
                    }
                }
                else diagnostics.Add("Scheduler-cycle-counter receipt observation unavailable: receipt artifact is not published.");
            }

            if (project.ProjectId == StageflowCsrSemanticsReceiptReader.SupportedProjectId)
            {
                string[] requiredIds = [StageflowCsrSemanticsReceiptReader.SemanticsArtifactId,
                    StageflowCsrSemanticsReceiptReader.CaptureIndexArtifactId,
                    StageflowCsrSemanticsReceiptReader.CaptureReceiptArtifactId,
                    StageflowCsrSemanticsReceiptReader.SourceInventoryArtifactId];
                if (requiredIds.All(id => inspections.Any(item => item.Artifact.Id == id)))
                {
                    try
                    {
                        byte[] semanticsBytes = await ReadBoundedAsync(
                            pinnedFiles[StageflowCsrSemanticsReceiptReader.SemanticsArtifactId], 16 * 1024,
                            cancellationToken).ConfigureAwait(false);
                        byte[] captureIndexBytes = await ReadBoundedAsync(
                            pinnedFiles[StageflowCsrSemanticsReceiptReader.CaptureIndexArtifactId], 16 * 1024,
                            cancellationToken).ConfigureAwait(false);
                        byte[] captureReceiptBytes = await ReadBoundedAsync(
                            pinnedFiles[StageflowCsrSemanticsReceiptReader.CaptureReceiptArtifactId], 4 * 1024,
                            cancellationToken).ConfigureAwait(false);
                        byte[] inventoryBytes = await ReadBoundedAsync(
                            pinnedFiles[StageflowCsrSemanticsReceiptReader.SourceInventoryArtifactId], 32 * 1024,
                            cancellationToken).ConfigureAwait(false);
                        stageflowCsrSemanticsReceipt = new StageflowCsrSemanticsReceiptReader().Read(project,
                            inspections, semanticsBytes, captureIndexBytes, captureReceiptBytes, inventoryBytes,
                            cancellationToken);
                        diagnostics.Add("StageFlow CSR semantics cross-check and source capture are producer-reported only: UNQUALIFIED; StructuralOnly; Formal NotRun; no RTL, timing, reset, Golden or hardware equivalence claim.");
                    }
                    catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or
                        UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or
                        InvalidOperationException or KeyNotFoundException or OverflowException)
                    {
                        diagnostics.Add("StageFlow CSR semantics observation unavailable: " + ex.Message);
                    }
                }
                else diagnostics.Add("StageFlow CSR semantics observation unavailable: one or more expected manifest artifacts are missing.");
            }

            if (project.ProjectId == SmtRankTailReceiptReader.SupportedProjectId)
            {
                if (inspections.Any(item => item.Artifact.Id == SmtRankTailReceiptReader.ReferenceArtifactId) &&
                    inspections.Any(item => item.Artifact.Id == SmtRankTailReceiptReader.SimulationArtifactId))
                {
                    try
                    {
                        byte[] referenceReceipt = await ReadBoundedAsync(
                            pinnedFiles[SmtRankTailReceiptReader.ReferenceArtifactId], 8 * 1024,
                            cancellationToken).ConfigureAwait(false);
                        byte[] simulationReceipt = await ReadBoundedAsync(
                            pinnedFiles[SmtRankTailReceiptReader.SimulationArtifactId], 8 * 1024,
                            cancellationToken).ConfigureAwait(false);
                        smtRankTailReceipts = new SmtRankTailReceiptReader().Read(
                            project, inspections, referenceReceipt, simulationReceipt, cancellationToken);
                        diagnostics.Add("SMT rank-tail source-reference and RTL-vector receipts are producer-reported only: UNQUALIFIED; StructuralOnly; Formal NotRun; not scheduler or Golden equivalence.");
                    }
                    catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or
                        UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or
                        InvalidOperationException or KeyNotFoundException or OverflowException)
                    {
                        diagnostics.Add("SMT rank-tail receipt observation unavailable: " + ex.Message);
                    }
                }
                else diagnostics.Add("SMT rank-tail receipt observation unavailable: one or both receipt artifacts are not published.");
            }

            if (project.ProjectId == SmtRankCollectedCrosscheckReader.SupportedProjectId)
            {
                string crosscheckId = SmtRankCollectedCrosscheckReader.ArtifactId;
                if (inspections.Any(item => item.Artifact.Id == crosscheckId))
                {
                    try
                    {
                        byte[] crosscheckBytes = await ReadBoundedAsync(pinnedFiles[crosscheckId], 2048,
                            cancellationToken).ConfigureAwait(false);
                        smtRankCollectedCrosscheck = new SmtRankCollectedCrosscheckReader().Read(
                            project, inspections, crosscheckBytes, cancellationToken);
                        diagnostics.Add("SMT rank-collected semantic cross-check is producer-declared software data only: UNQUALIFIED; StructuralOnly; Formal NotRun; no source-authenticity or RTL/formal equivalence claim.");
                    }
                    catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or
                        UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or
                        InvalidOperationException or KeyNotFoundException or OverflowException)
                    {
                        diagnostics.Add("SMT rank-collected semantic cross-check unavailable: " + ex.Message);
                    }
                }
                else diagnostics.Add("SMT rank-collected semantic cross-check unavailable: optional manifest artifact is not published.");
            }

            if (project.ProjectId == CsrStorageEventCrosscheckReader.SupportedProjectId)
            {
                string crosscheckId = CsrStorageEventCrosscheckReader.ArtifactId;
                if (inspections.Any(item => item.Artifact.Id == crosscheckId))
                {
                    try
                    {
                        byte[] crosscheckBytes = await ReadBoundedAsync(pinnedFiles[crosscheckId], 2048,
                            cancellationToken).ConfigureAwait(false);
                        csrStorageEventCrosscheck = new CsrStorageEventCrosscheckReader().Read(
                            project, inspections, crosscheckBytes, cancellationToken);
                        diagnostics.Add("CSR storage-event semantic cross-check is producer-declared software data only: UNQUALIFIED; StructuralOnly; Formal NotRun; no source-authenticity or RTL/formal equivalence claim.");
                    }
                    catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or
                        UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or
                        InvalidOperationException or KeyNotFoundException or OverflowException)
                    {
                        diagnostics.Add("CSR storage-event semantic cross-check unavailable: " + ex.Message);
                    }
                }
                else diagnostics.Add("CSR storage-event semantic cross-check unavailable: optional manifest artifact is not published.");
            }

            if (project.ProjectId == MemoryLogicalEventCandidateReader.SupportedProjectId)
            {
                string candidateId = MemoryLogicalEventCandidateReader.ArtifactId;
                if (inspections.Any(item => item.Artifact.Id == candidateId))
                {
                    try
                    {
                        byte[] candidateBytes = await ReadBoundedAsync(pinnedFiles[candidateId], 2048,
                            cancellationToken).ConfigureAwait(false);
                        memoryLogicalEventCandidate = new MemoryLogicalEventCandidateReader().Read(
                            project, inspections, candidateBytes, cancellationToken);
                        diagnostics.Add("Memory logical-event candidate is producer-declared unqualified data only: StructuralOnly; Formal NotRun; source hashes are declarations and the HWIR semantic digest is not an artifact pin.");
                    }
                    catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or
                        UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or
                        InvalidOperationException or KeyNotFoundException or OverflowException)
                    {
                        diagnostics.Add("Memory logical-event candidate unavailable: " + ex.Message);
                    }
                }
                else diagnostics.Add("Memory logical-event candidate unavailable: optional manifest artifact is not published.");
            }

            if (project.ProjectId == PipelineMemoryStepReceiptReader.SupportedProjectId)
            {
                string[] receiptIds = [PipelineMemoryStepReceiptReader.CandidateArtifactId,
                    PipelineMemoryStepReceiptReader.RunArtifactId, PipelineMemoryStepReceiptReader.EvaluatorArtifactId];
                if (receiptIds.All(id => inspections.Any(item => item.Artifact.Id == id)))
                {
                    try
                    {
                        byte[] candidateBytes = await ReadBoundedAsync(pinnedFiles[receiptIds[0]], 16 * 1024,
                            cancellationToken).ConfigureAwait(false);
                        byte[] runBytes = await ReadBoundedAsync(pinnedFiles[receiptIds[1]], 16 * 1024,
                            cancellationToken).ConfigureAwait(false);
                        byte[] evaluatorBytes = await ReadBoundedAsync(pinnedFiles[receiptIds[2]], 16 * 1024,
                            cancellationToken).ConfigureAwait(false);
                        pipelineMemoryStepReceipts = new PipelineMemoryStepReceiptReader().Read(project, inspections,
                            candidateBytes, runBytes, evaluatorBytes, cancellationToken);
                        diagnostics.Add("Pipeline memory-step receipts are producer-reported data only: UNQUALIFIED; StructuralOnly; Formal NotRun; no physical timing, CPU or Golden equivalence.");
                    }
                    catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or
                        UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or
                        InvalidOperationException or KeyNotFoundException or OverflowException)
                    {
                        diagnostics.Add("Pipeline memory-step receipt summary unavailable: bounded parsing or manifest binding failed.");
                    }
                }
                else diagnostics.Add("Pipeline memory-step receipt summary unavailable: one or more optional receipt artifacts are not published.");
            }

            if (project.ProjectId == AssistRankedCandidateChainReader.SupportedProjectId)
            {
                string[] receiptIds = [AssistRankedCandidateChainReader.CompileReceiptArtifactId,
                    AssistRankedCandidateChainReader.EvaluatorArtifactId];
                if (receiptIds.All(id => inspections.Any(item => item.Artifact.Id == id)))
                {
                    try
                    {
                        byte[] compileBytes = await ReadBoundedAsync(pinnedFiles[receiptIds[0]], 16 * 1024,
                            cancellationToken).ConfigureAwait(false);
                        byte[] evaluatorBytes = await ReadBoundedAsync(pinnedFiles[receiptIds[1]], 16 * 1024,
                            cancellationToken).ConfigureAwait(false);
                        assistRankedCandidateChain = new AssistRankedCandidateChainReader().Read(project,
                            inspections, compileBytes, evaluatorBytes, cancellationToken);
                        diagnostics.Add("Assist-ranked receipts are producer-reported combinational differential claims only: UNQUALIFIED; StructuralOnly; Formal NotRun; no source-level or sequential equivalence.");
                    }
                    catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or
                        UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or
                        InvalidOperationException or KeyNotFoundException or OverflowException)
                    {
                        diagnostics.Add("Assist-ranked candidate-chain receipt summary unavailable: bounded parsing or manifest binding failed.");
                    }
                }
                else diagnostics.Add("Assist-ranked candidate-chain receipt summary unavailable: one or more optional receipt artifacts are not published.");
            }

            if (project.ProjectId == AssistReservationReader.SupportedProjectId)
            {
                string[] receiptIds = [AssistReservationReader.SemanticReceiptArtifactId,
                    AssistReservationReader.SimulationReceiptArtifactId];
                if (receiptIds.All(id => inspections.Any(item => item.Artifact.Id == id)))
                {
                    try
                    {
                        byte[] semanticBytes = await ReadBoundedAsync(pinnedFiles[receiptIds[0]], 16 * 1024,
                            cancellationToken).ConfigureAwait(false);
                        byte[] simulationBytes = await ReadBoundedAsync(pinnedFiles[receiptIds[1]], 16 * 1024,
                            cancellationToken).ConfigureAwait(false);
                        assistReservation = new AssistReservationReader().Read(project, inspections,
                            semanticBytes, simulationBytes, cancellationToken);
                        diagnostics.Add("Assist reservation crosscheck and simulation receipts are producer-reported claims only: UNQUALIFIED; StructuralOnly; Formal NotRun; source/tool hashes do not attest provenance or installed binaries; no dynamic scheduler, Golden, CPU-cycle or reset equivalence.");
                    }
                    catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or
                        UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or
                        InvalidOperationException or KeyNotFoundException or OverflowException)
                    {
                        diagnostics.Add("Assist reservation receipt summary unavailable: bounded parsing or manifest binding failed.");
                    }
                }
                else diagnostics.Add("Assist reservation receipt summary unavailable: optional receipt artifacts are not published.");
            }

            if (project.ProjectId == AssistAttemptChainReader.SupportedProjectId)
            {
                string[] receiptIds = [AssistAttemptChainReader.SemanticArtifactId,
                    AssistAttemptChainReader.RtlReceiptArtifactId];
                if (receiptIds.All(id => inspections.Any(item => item.Artifact.Id == id)))
                {
                    try
                    {
                        byte[] semanticBytes = await ReadBoundedAsync(pinnedFiles[receiptIds[0]], 16 * 1024,
                            cancellationToken).ConfigureAwait(false);
                        byte[] receiptBytes = await ReadBoundedAsync(pinnedFiles[receiptIds[1]], 16 * 1024,
                            cancellationToken).ConfigureAwait(false);
                        assistAttemptChain = new AssistAttemptChainReader().Read(project, inspections,
                            semanticBytes, receiptBytes, cancellationToken);
                        diagnostics.Add("Assist attempt-chain semantic and RTL receipts are producer-reported observations only: UNQUALIFIED; StructuralOnly; Formal NotRun; source/tool hashes do not attest provenance or installed binaries; no reservation-state cascade or full Processor/Golden equivalence.");
                    }
                    catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or
                        UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or
                        InvalidOperationException or KeyNotFoundException or OverflowException)
                    {
                        diagnostics.Add("Assist attempt-chain receipt summary unavailable: bounded parsing or manifest binding failed.");
                    }
                }
                else diagnostics.Add("Assist attempt-chain receipt summary unavailable: optional receipt artifacts are not published.");
            }

            if (project.ProjectId == StageBLaneReader.SupportedProjectId)
            {
                string[] receiptIds = [StageBLaneReader.SemanticArtifactId, StageBLaneReader.SimulationArtifactId];
                if (receiptIds.All(id => inspections.Any(item => item.Artifact.Id == id)))
                {
                    try
                    {
                        byte[] semanticBytes = await ReadBoundedAsync(pinnedFiles[receiptIds[0]], 16 * 1024,
                            cancellationToken).ConfigureAwait(false);
                        byte[] simulationBytes = await ReadBoundedAsync(pinnedFiles[receiptIds[1]], 16 * 1024,
                            cancellationToken).ConfigureAwait(false);
                        stageBLane = new StageBLaneReader().Read(project, inspections, semanticBytes,
                            simulationBytes, cancellationToken);
                        diagnostics.Add("Stage B lane receipts and counts are producer-reported only: UNQUALIFIED; StructuralOnly; Formal NotRun; no Stage A, scheduler mutation/commit, CPU cycle/reset/stall/replay, or Golden equivalence.");
                    }
                    catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or
                        UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or
                        InvalidOperationException or KeyNotFoundException or OverflowException)
                    {
                        diagnostics.Add("Stage B lane receipt summary unavailable: bounded parsing or manifest binding failed.");
                    }
                }
                else diagnostics.Add("Stage B lane receipt summary unavailable: optional receipt artifacts are not published.");
            }

            if (project.ProjectId == SmtAssistRankReachabilityReader.SupportedProjectId)
            {
                if (inspections.Any(item => item.Artifact.Id == SmtAssistRankReachabilityReader.ArtifactId))
                {
                    try
                    {
                        byte[] receiptBytes = await ReadBoundedAsync(
                            pinnedFiles[SmtAssistRankReachabilityReader.ArtifactId], 16 * 1024,
                            cancellationToken).ConfigureAwait(false);
                        smtAssistRankReachability = new SmtAssistRankReachabilityReader().Read(
                            project, inspections, receiptBytes, cancellationToken);
                        diagnostics.Add("SMT Assist semantic crosscheck is producer-reported data only: UNQUALIFIED; StructuralOnly; Formal NotRun; no SMT solver execution or proof is published.");
                    }
                    catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or
                        UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or
                        InvalidOperationException or KeyNotFoundException or OverflowException)
                    {
                        diagnostics.Add("SMT Assist crosscheck summary unavailable: bounded parsing or manifest binding failed.");
                    }
                }
                else diagnostics.Add("SMT Assist crosscheck summary unavailable: optional receipt artifact is not published.");
            }

            if (project.ProjectId == PageFaultDeliveryRtlReceiptReader.SupportedProjectId)
            {
                if (inspections.Any(item => item.Artifact.Id == PageFaultDeliveryRtlReceiptReader.ReceiptArtifactId))
                {
                    try
                    {
                        byte[] receiptBytes = await ReadBoundedAsync(
                            pinnedFiles[PageFaultDeliveryRtlReceiptReader.ReceiptArtifactId], 8 * 1024,
                            cancellationToken).ConfigureAwait(false);
                        pageFaultDeliveryRtlReceipt = new PageFaultDeliveryRtlReceiptReader().Read(
                            project, inspections, receiptBytes, cancellationToken);
                        diagnostics.Add("Page-fault delivery RTL receipt is bounded producer data only: UNQUALIFIED; StructuralOnly; Formal NotRun; no source/runtime attestation or sequential equivalence.");
                    }
                    catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or
                        UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or
                        InvalidOperationException or KeyNotFoundException or OverflowException)
                    {
                        diagnostics.Add("Page-fault delivery RTL receipt unavailable: bounded parsing or manifest binding failed.");
                    }
                }
                else diagnostics.Add("Page-fault delivery RTL receipt unavailable: optional receipt artifact is not published.");
            }

            if (project.ProjectId == StageAwareFaultWinnerRtlReceiptReader.SupportedProjectId)
            {
                if (inspections.Any(item => item.Artifact.Id == StageAwareFaultWinnerRtlReceiptReader.ReceiptArtifactId))
                {
                    try
                    {
                        byte[] receiptBytes = await ReadBoundedAsync(
                            pinnedFiles[StageAwareFaultWinnerRtlReceiptReader.ReceiptArtifactId], 8 * 1024,
                            cancellationToken).ConfigureAwait(false);
                        stageAwareFaultWinnerRtlReceipt = new StageAwareFaultWinnerRtlReceiptReader().Read(
                            project, inspections, receiptBytes, cancellationToken);
                        diagnostics.Add("Stage-aware fault-winner RTL receipt is bounded producer data only: UNQUALIFIED; StructuralOnly; Formal NotRun; no source/tool attestation or sequential equivalence.");
                    }
                    catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or
                        UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or
                        InvalidOperationException or KeyNotFoundException or OverflowException)
                    {
                        diagnostics.Add("Stage-aware fault-winner RTL receipt unavailable: bounded parsing or manifest binding failed.");
                    }
                }
                else diagnostics.Add("Stage-aware fault-winner RTL receipt unavailable: optional receipt artifact is not published.");
            }

            if (project.ProjectId == PageFaultComposedRtlReceiptReader.SupportedProjectId)
            {
                if (inspections.Any(item => item.Artifact.Id == PageFaultComposedRtlReceiptReader.ReceiptArtifactId))
                {
                    try
                    {
                        byte[] receiptBytes = await ReadBoundedAsync(
                            pinnedFiles[PageFaultComposedRtlReceiptReader.ReceiptArtifactId], 4 * 1024,
                            cancellationToken).ConfigureAwait(false);
                        pageFaultComposedRtlReceipt = new PageFaultComposedRtlReceiptReader().Read(
                            project, inspections, receiptBytes, cancellationToken);
                        diagnostics.Add("Composed page-fault RTL receipt is bounded producer data only: UNQUALIFIED; StructuralOnly; Formal NotRun; no equivalence or proof.");
                    }
                    catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or
                        UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or
                        InvalidOperationException or KeyNotFoundException or OverflowException)
                    {
                        diagnostics.Add("Composed page-fault RTL receipt unavailable: bounded parsing or manifest binding failed.");
                    }
                }
                else diagnostics.Add("Composed page-fault RTL receipt unavailable: optional receipt artifact is not published.");
            }

            if (project.ProjectId == TrapEntryRetireRtlReceiptReader.SupportedProjectId)
            {
                if (inspections.Any(item => item.Artifact.Id == TrapEntryRetireRtlReceiptReader.ReceiptArtifactId))
                {
                    try
                    {
                        byte[] receiptBytes = await ReadBoundedAsync(
                            pinnedFiles[TrapEntryRetireRtlReceiptReader.ReceiptArtifactId], 8 * 1024,
                            cancellationToken).ConfigureAwait(false);
                        trapEntryRetireRtlReceipt = new TrapEntryRetireRtlReceiptReader().Read(
                            project, inspections, receiptBytes, cancellationToken);
                        diagnostics.Add("Trap-entry RTL receipt is bounded producer data only: UNQUALIFIED; StructuralOnly; Formal NotRun; combinational projection only.");
                    }
                    catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or
                        UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or
                        InvalidOperationException or KeyNotFoundException or OverflowException)
                    {
                        diagnostics.Add("Trap-entry RTL receipt unavailable: bounded parsing or manifest binding failed.");
                    }
                }
                else diagnostics.Add("Trap-entry RTL receipt unavailable: optional receipt artifact is not published.");
            }

            if (project.ProjectId == SmtLegalityGuardPlaneCrosscheckReader.SupportedProjectId)
            {
                if (inspections.Any(item => item.Artifact.Id == SmtLegalityGuardPlaneCrosscheckReader.ReceiptArtifactId))
                {
                    try
                    {
                        byte[] receiptBytes = await ReadBoundedAsync(
                            pinnedFiles[SmtLegalityGuardPlaneCrosscheckReader.ReceiptArtifactId], 2 * 1024,
                            cancellationToken).ConfigureAwait(false);
                        smtLegalityGuardPlaneCrosscheck = new SmtLegalityGuardPlaneCrosscheckReader().Read(
                            project, inspections, receiptBytes, cancellationToken);
                        diagnostics.Add("SMT legality guard-plane crosscheck is bounded producer-reported model data only: UNQUALIFIED; StructuralOnly; Formal NotRun; no C#-to-HWIR/RTL equivalence or proof.");
                    }
                    catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or
                        UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or
                        InvalidOperationException or KeyNotFoundException or OverflowException)
                    {
                        diagnostics.Add("SMT legality guard-plane crosscheck unavailable: bounded parsing or manifest binding failed.");
                    }
                }
                else diagnostics.Add("SMT legality guard-plane crosscheck unavailable: optional receipt artifact is not published.");
            }

            if (project.ProjectId == SmtDuplicateRetryCrosscheckReader.SupportedProjectId)
            {
                if (inspections.Any(item => item.Artifact.Id == SmtDuplicateRetryCrosscheckReader.ReceiptArtifactId))
                {
                    try
                    {
                        byte[] receiptBytes = await ReadBoundedAsync(
                            pinnedFiles[SmtDuplicateRetryCrosscheckReader.ReceiptArtifactId], 2 * 1024,
                            cancellationToken).ConfigureAwait(false);
                        smtDuplicateRetryCrosscheck = new SmtDuplicateRetryCrosscheckReader().Read(
                            project, inspections, receiptBytes, cancellationToken);
                        diagnostics.Add("SMT duplicate-retry crosscheck is bounded producer-reported abstract data only: UNQUALIFIED; StructuralOnly; Formal NotRun; no RTL/Golden equivalence or proof.");
                    }
                    catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or
                        UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or
                        InvalidOperationException or KeyNotFoundException or OverflowException)
                    {
                        diagnostics.Add("SMT duplicate-retry crosscheck unavailable: bounded parsing or manifest binding failed.");
                    }
                }
                else diagnostics.Add("SMT duplicate-retry crosscheck unavailable: optional receipt artifact is not published.");
            }

            if (project.ProjectId == SmtNominationRepeatCandidateReader.SupportedProjectId)
            {
                if (inspections.Any(item => item.Artifact.Id == SmtNominationRepeatCandidateReader.ReceiptArtifactId))
                {
                    try
                    {
                        byte[] receiptBytes = await ReadBoundedAsync(
                            pinnedFiles[SmtNominationRepeatCandidateReader.ReceiptArtifactId], 2 * 1024,
                            cancellationToken).ConfigureAwait(false);
                        smtNominationRepeatCandidate = new SmtNominationRepeatCandidateReader().Read(
                            project, inspections, receiptBytes, cancellationToken);
                        diagnostics.Add("SMT nomination-repeat admission candidate is producer-reported data only: UNQUALIFIED; StructuralOnly; Formal NotRun; no source, RTL, temporal, or Golden equivalence claim.");
                    }
                    catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or
                        UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or
                        InvalidOperationException or KeyNotFoundException or OverflowException)
                    {
                        diagnostics.Add("SMT nomination-repeat candidate unavailable: bounded parsing or manifest binding failed.");
                    }
                }
                else diagnostics.Add("SMT nomination-repeat candidate unavailable: optional receipt artifact is not published.");
            }

            if (project.ProjectId == TypedSlotFactsRunReceiptReader.SupportedProjectId)
            {
                if (inspections.Any(item => item.Artifact.Id == TypedSlotFactsRunReceiptReader.ReceiptArtifactId))
                {
                    try
                    {
                        byte[] receiptBytes = await ReadBoundedAsync(
                            pinnedFiles[TypedSlotFactsRunReceiptReader.ReceiptArtifactId], 8 * 1024,
                            cancellationToken).ConfigureAwait(false);
                        typedSlotFactsRunReceipt = new TypedSlotFactsRunReceiptReader().Read(
                            project, inspections, receiptBytes, cancellationToken);
                        diagnostics.Add("Typed-slot simulation status is producer-reported data only: UNQUALIFIED; StructuralOnly; Formal NotRun; no C#-to-HWIR/RTL or Golden equivalence or proof.");
                    }
                    catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or
                        UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or
                        InvalidOperationException or KeyNotFoundException or OverflowException)
                    {
                        diagnostics.Add("Typed-slot run receipt unavailable: bounded parsing or manifest binding failed.");
                    }
                }
                else diagnostics.Add("Typed-slot run receipt unavailable: optional receipt artifact is not published.");
            }

            if (project.ProjectId == SchedulerTdmLegacyRankReceiptReader.SupportedProjectId)
            {
                if (inspections.Any(item => item.Artifact.Id == SchedulerTdmLegacyRankReceiptReader.ReceiptArtifactId))
                {
                    try
                    {
                        byte[] receiptBytes = await ReadBoundedAsync(
                            pinnedFiles[SchedulerTdmLegacyRankReceiptReader.ReceiptArtifactId], 4 * 1024,
                            cancellationToken).ConfigureAwait(false);
                        schedulerTdmLegacyRankReceipt = new SchedulerTdmLegacyRankReceiptReader().Read(
                            project, inspections, receiptBytes, cancellationToken);
                        diagnostics.Add("Scheduler TDM legacy-rank receipt is bounded producer candidate-model data only: UNQUALIFIED; StructuralOnly; Formal NotRun; boundary and mask construction, credit-ranked order/admission, and equivalence remain outside scope.");
                    }
                    catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or
                        UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or
                        InvalidOperationException or KeyNotFoundException or OverflowException)
                    {
                        diagnostics.Add("Scheduler TDM legacy-rank receipt unavailable: bounded parsing or manifest binding failed.");
                    }
                }
                else diagnostics.Add("Scheduler TDM legacy-rank receipt unavailable: optional receipt artifact is not published.");
            }

            if (project.ProjectId == VectorSegmentReadRtlReceiptReader.SupportedProjectId)
            {
                if (inspections.Any(item => item.Artifact.Id == VectorSegmentReadRtlReceiptReader.ReceiptArtifactId))
                {
                    try
                    {
                        byte[] receiptBytes = await ReadBoundedAsync(
                            pinnedFiles[VectorSegmentReadRtlReceiptReader.ReceiptArtifactId], 8 * 1024,
                            cancellationToken).ConfigureAwait(false);
                        vectorSegmentReadRtlReceipt = new VectorSegmentReadRtlReceiptReader().Read(
                            project, inspections, receiptBytes, cancellationToken);
                        diagnostics.Add("Vector-segment lifecycle RTL receipt is bounded producer data only: UNQUALIFIED; StructuralOnly; Formal NotRun; no C#-to-RTL, runtime, sequential-controller, or Processor equivalence.");
                    }
                    catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or
                        UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or
                        InvalidOperationException or KeyNotFoundException or OverflowException)
                    {
                        diagnostics.Add("Vector-segment lifecycle RTL receipt unavailable: bounded parsing or manifest binding failed.");
                    }
                }
                else diagnostics.Add("Vector-segment lifecycle RTL receipt unavailable: optional receipt artifact is not published.");
            }

            if (project.ProjectId == SchedulerTdmPhaseReceiptReader.SupportedProjectId)
            {
                if (inspections.Any(item => item.Artifact.Id == SchedulerTdmPhaseReceiptReader.ReceiptArtifactId))
                {
                    try
                    {
                        byte[] receiptBytes = await ReadBoundedAsync(
                            pinnedFiles[SchedulerTdmPhaseReceiptReader.ReceiptArtifactId], 4 * 1024,
                            cancellationToken).ConfigureAwait(false);
                        schedulerTdmPhaseReceipt = new SchedulerTdmPhaseReceiptReader().Read(
                            project, inspections, receiptBytes, cancellationToken);
                        diagnostics.Add("Scheduler TDM phase receipt is bounded producer candidate-model data only: UNQUALIFIED; StructuralOnly; Formal NotRun; no source-to-RTL or Processor equivalence.");
                    }
                    catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or
                        UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or
                        InvalidOperationException or KeyNotFoundException or OverflowException)
                    {
                        diagnostics.Add("Scheduler TDM phase receipt unavailable: bounded parsing or manifest binding failed.");
                    }
                }
                else diagnostics.Add("Scheduler TDM phase receipt unavailable: optional receipt artifact is not published.");
            }

            if (project.ProjectId == ConsumedDecodedBundleSlotsReader.SupportedProjectId)
            {
                if (inspections.Any(item => item.Artifact.Id == ConsumedDecodedBundleSlotsReader.ReceiptArtifactId))
                {
                    try
                    {
                        byte[] receiptBytes = await ReadBoundedAsync(
                            pinnedFiles[ConsumedDecodedBundleSlotsReader.ReceiptArtifactId], 16 * 1024,
                            cancellationToken).ConfigureAwait(false);
                        consumedDecodedBundleSlots = new ConsumedDecodedBundleSlotsReader().Read(
                            project, inspections, receiptBytes, cancellationToken);
                        diagnostics.Add("Consumed decoded-bundle slots status and source-fact simulation are producer-reported data only: UNQUALIFIED; StructuralOnly; Formal NotRun; no same-cycle source-to-RTL proof.");
                    }
                    catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or
                        UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or
                        InvalidOperationException or KeyNotFoundException or OverflowException)
                    {
                        diagnostics.Add("Consumed decoded-bundle slots receipt unavailable: bounded parsing or manifest binding failed.");
                    }
                }
                else diagnostics.Add("Consumed decoded-bundle slots receipt unavailable: optional receipt artifact is not published.");
            }

            StudioCSharpHlsDesignIndex? csharpHlsDesignIndex = null;
            if (capturedIndex is not null)
            {
                byte[] locationMapBytes = Array.Empty<byte>();
                if (inspections.Any(item => item.Artifact.Id == CSharpHlsDesignIndexReader.LocationMapArtifactId))
                    locationMapBytes = await ReadBoundedAsync(
                        pinnedFiles[CSharpHlsDesignIndexReader.LocationMapArtifactId], 2 * 1024 * 1024,
                        cancellationToken).ConfigureAwait(false);
                csharpHlsDesignIndex = capturedIndex.Complete(
                    locationMapBytes, capturedSourceTexts, rtlPreviews, sourceInventory, pinnedFiles, cancellationToken);
                diagnostics.Add(csharpHlsDesignIndex.Roots.Any(root => root.ExactRtlLocation is not null)
                    ? "C# HLS roots are candidate inventory; exact source/HWIR/RTL location candidates are pinned to this publication; verification is NotRun."
                    : "C# HLS roots are candidate inventory; RTL mapping is Unmapped and verification is NotRun.");
            }

            StudioChannelIntentPublication? channelIntentPublication = await StudioChannelIntentPublication.CaptureAsync(
                inspections, pinnedFiles, graph, cancellationToken).ConfigureAwait(false);
            if (channelIntentPublication is not null)
                diagnostics.Add(channelIntentPublication.CaptureProblem is { } problem
                    ? "Channel protocol EvidenceUnavailable · " + problem
                    : "Channel intent documents captured; disclosure requires an independently supplied sequential intent pin.");

            // Windows retains a no-write/no-delete handle. Unix permits replacement of an open file.
            if (!OperatingSystem.IsWindows())
                await AssertPointerUnchangedAsync(tree, fullPath, pointerBytes, cancellationToken).ConfigureAwait(false);
            StudioWorkspaceSession session = new(fullPath, project, graph, Array.AsReadOnly(inspections.ToArray()),
                sourceMap, signals, rtlText, rtlPath,
                Array.AsReadOnly(diagnostics.ToArray()), buildState, timeline,
                Array.AsReadOnly(traceDocuments.ToArray()), Array.AsReadOnly(mlirPreviews.ToArray()), sourceInventory, bridgeProvenance, capturedSourceTexts, sourceDependencies, schedulerCall,
                semanticReplay is null ? null : semanticReplay.Summary with { ProvidesDependencies = useReplayDependencies },
                csrReceipt, Array.AsReadOnly(rtlPreviews.ToArray()), csrRunHwir, vectorPodCsrReceipts, immediateDispatchReceipt,
                legacyVectorPodCsrReceipts, schedulerRunEvidenceReceipt, smtRankTailReceipts,
                schedulerCycleCounterReceipt, stageflowCsrSemanticsReceipt, smtRankCollectedCrosscheck,
                csrStorageEventCrosscheck, memoryLogicalEventCandidate, pipelineMemoryStepReceipts,
                assistRankedCandidateChain, assistReservation, assistAttemptChain,
                stageBLane, smtAssistRankReachability, Array.AsReadOnly(formalRunCandidates.ToArray()), rtlMappingCandidates,
                consumedDecodedBundleSlots, pageFaultDeliveryRtlReceipt, stageAwareFaultWinnerRtlReceipt,
                trapEntryRetireRtlReceipt, schedulerTdmPhaseReceipt, vectorSegmentReadRtlReceipt,
                schedulerTdmLegacyRankReceipt, smtLegalityGuardPlaneCrosscheck, pageFaultComposedRtlReceipt,
                smtDuplicateRetryCrosscheck, smtNominationRepeatCandidate, typedSlotFactsRunReceipt,
                Array.AsReadOnly(physicalReportPreviews.ToArray()),
                Array.AsReadOnly(yosysNetlistPreviews.ToArray()), csharpHlsDesignIndex,
                manifestPin, SyntheticAluExperiment: syntheticAluExperiment);
            CompiledDesignCatalog? catalog = CompiledDesignCatalog.Project(session);
            cancellationToken.ThrowIfCancellationRequested();
            return new(session with
            {
                DesignCatalog = catalog,
                AppliedRunPublication = appliedRunPublication,
                ChannelIntentPublication = channelIntentPublication,
                LoadedPublication = new(fullPath, manifestPin, project, session.Artifacts, csharpHlsDesignIndex,
                    hwirArtifact?.Artifact.Id, graph, session.RtlPreviews, session.RtlText, session.RtlArtifactPath,
                    appliedRunPublication, channelIntentPublication)
            }, null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or NotSupportedException or
            ArgumentException or JsonException or InvalidOperationException or
            System.Security.SecurityException or KeyNotFoundException or FormatException or OverflowException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return new(null, ex.Message);
        }
        finally
        {
            // Private import files are never exposed to the UI and outlive no parser.
            if (pinnedRoot is not null)
            {
                try { Directory.Delete(pinnedRoot, recursive: true); }
                catch (IOException) { /* best-effort cleanup of canceled imports */ }
                catch (UnauthorizedAccessException) { /* best-effort cleanup */ }
            }
        }
    }

    private static StudioSyntheticAluExperiment ReadSyntheticAluExperiment(byte[] bytes,
        IReadOnlyList<StudioArtifactInspection> inspections, string manifestSha256,
        CancellationToken cancellationToken)
    {
        using JsonDocument document = JsonDocument.Parse(bytes,
            new JsonDocumentOptions { MaxDepth = 8, CommentHandling = JsonCommentHandling.Disallow });
        JsonElement root = document.RootElement;
        static string RequiredString(JsonElement element, string name, int maximumLength)
        {
            if (!element.TryGetProperty(name, out JsonElement value) || value.ValueKind != JsonValueKind.String)
                throw new InvalidDataException("Synthetic ALU experiment is missing string field: " + name);
            string text = value.GetString() ?? string.Empty;
            if (text.Length == 0 || text.Length > maximumLength || text.Any(char.IsControl))
                throw new InvalidDataException("Synthetic ALU experiment field is invalid: " + name);
            return text;
        }

        static void RequireExactFields(JsonElement element, IReadOnlySet<string> expected, string label)
        {
            if (element.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException(label + " must be a JSON object.");
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (JsonProperty property in element.EnumerateObject())
                if (!expected.Contains(property.Name) || !seen.Add(property.Name))
                    throw new InvalidDataException(label + " contains an unknown or duplicate field: " + property.Name);
            if (!seen.SetEquals(expected))
                throw new InvalidDataException(label + " is missing a required field.");
        }

        string[] rootFields = ["schema", "scope", "qualification", "admission", "requestedMode", "effectiveMode",
            "sourceToRtl", "actualOpsAdc", "runId", "top", "requestSha256", "validatorDigest", "checks", "artifacts"];
        RequireExactFields(root, new HashSet<string>(rootFields, StringComparer.Ordinal), "Experiment manifest");
        if (RequiredString(root, "schema", 128) != "circuitweave.synthetic-alu-experiment/v1")
            throw new InvalidDataException("Unsupported experiment manifest schema.");
        string scope = RequiredString(root, "scope", 64);
        string qualification = RequiredString(root, "qualification", 64);
        string admission = RequiredString(root, "admission", 64);
        string requestedMode = RequiredString(root, "requestedMode", 64);
        string effectiveMode = RequiredString(root, "effectiveMode", 64);
        string sourceToRtl = RequiredString(root, "sourceToRtl", 64);
        string actualOpsAdc = RequiredString(root, "actualOpsAdc", 64);
        if (scope != "SyntheticOnly" || qualification != "CandidateOnly" || admission != "NotAdmitted" ||
            requestedMode != "Prototype" || effectiveMode != "Prototype" || sourceToRtl != "Unmapped" ||
            actualOpsAdc != "NotEstablished")
            throw new InvalidDataException("Experiment manifest contains a promoted or unsupported status.");

        string runId = RequiredString(root, "runId", 256);
        string top = RequiredString(root, "top", 512);
        string requestSha256 = RequiredString(root, "requestSha256", 64);
        string validatorDigest = RequiredString(root, "validatorDigest", 64);
        string checks = RequiredString(root, "checks", 4096);
        static bool IsSha256(string text) => text.Length == 64 &&
            text.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
        if (!IsSha256(requestSha256) || !IsSha256(validatorDigest))
            throw new InvalidDataException("Experiment manifest digest fields must be lowercase SHA-256 values.");

        if (!root.TryGetProperty("artifacts", out JsonElement artifactRows) ||
            artifactRows.ValueKind != JsonValueKind.Array || artifactRows.GetArrayLength() != 12)
            throw new InvalidDataException("Experiment manifest must declare exactly 12 artifact pins.");
        Dictionary<string, StudioArtifactInspection> inspectedByPath = new Dictionary<string, StudioArtifactInspection>(StringComparer.Ordinal);
        foreach (StudioArtifactInspection inspection in inspections)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string path = NormalizeExperimentPath(inspection.Artifact.RelativePath);
            if (!inspectedByPath.TryAdd(path, inspection))
                throw new InvalidDataException("Project contains duplicate normalized artifact paths.");
        }

        HashSet<string> seenPaths = new HashSet<string>(StringComparer.Ordinal);
        List<string> artifactPaths = new List<string>(12);
        foreach (JsonElement row in artifactRows.EnumerateArray())
        {
            cancellationToken.ThrowIfCancellationRequested();
            RequireExactFields(row, new HashSet<string>(["path", "bytes", "sha256"], StringComparer.Ordinal),
                "Experiment artifact pin");
            if (!row.TryGetProperty("path", out JsonElement pathElement) || pathElement.ValueKind != JsonValueKind.String ||
                !row.TryGetProperty("bytes", out JsonElement lengthElement) || !lengthElement.TryGetInt64(out long expectedLength) || expectedLength < 0 ||
                !row.TryGetProperty("sha256", out JsonElement digestElement) || digestElement.ValueKind != JsonValueKind.String)
                throw new InvalidDataException("Experiment artifact pin is malformed.");
            string rawPath = pathElement.GetString() ?? string.Empty;
            string path = NormalizeExperimentPath(rawPath);
            if (!string.Equals(rawPath, path, StringComparison.Ordinal) || !seenPaths.Add(path))
                throw new InvalidDataException("Experiment artifact path is noncanonical or duplicated.");
            string expectedDigest = digestElement.GetString() ?? string.Empty;
            if (!IsSha256(expectedDigest) || !inspectedByPath.TryGetValue(path, out StudioArtifactInspection? inspection))
                throw new InvalidDataException("Experiment artifact is absent from the imported project: " + path);
            if (!inspection.HasDeclaredDigest || inspection.Artifact.ByteLength is null ||
                inspection.ActualSize != expectedLength || inspection.Artifact.ByteLength != expectedLength ||
                !string.Equals(inspection.ActualSha256, expectedDigest, StringComparison.Ordinal) ||
                !string.Equals(inspection.Artifact.Sha256, expectedDigest, StringComparison.Ordinal))
                throw new InvalidDataException("Experiment artifact pin differs from captured project bytes: " + path);
            artifactPaths.Add(path);
        }
        return new(scope, qualification, admission, requestedMode, effectiveMode, sourceToRtl,
            actualOpsAdc, runId, top, requestSha256, validatorDigest, checks,
            Array.AsReadOnly(artifactPaths.ToArray()), artifactPaths.Count, artifactRows.GetArrayLength(),
            manifestSha256.ToLowerInvariant());

        static string NormalizeExperimentPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || path.Length > 4096 || Path.IsPathRooted(path) ||
                path.Contains('\\') || path.Contains(':'))
                throw new InvalidDataException("Experiment artifact path must be a canonical relative path.");
            string[] segments = path.Split('/');
            if (segments.Any(segment => segment.Length == 0 || segment is "." or ".." || segment.Any(char.IsControl)))
                throw new InvalidDataException("Experiment artifact path contains an invalid segment.");
            return path;
        }
    }

    private static async Task<StudioBridgeProvenance> ReadBridgeProvenanceAsync(string path, CancellationToken token)
    {
        byte[] bytes = await ReadBoundedAsync(path, 1024 * 1024, token).ConfigureAwait(false);
        using JsonDocument document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 32 });
        JsonElement root = document.RootElement;
        RejectDuplicateSourceMapProperties(root, token);
        string Field(JsonElement element, string name, int max)
        {
            string? value = element.GetProperty(name).GetString();
            if (string.IsNullOrWhiteSpace(value) || value.Length > max || UnsafeSourceMapText(value))
                throw new InvalidDataException("Invalid bridge provenance " + name + ".");
            return value;
        }
        string Hash(JsonElement element, string name)
        {
            string value = Field(element, name, 64);
            if (value.Length != 64 || value.Any(c => !char.IsAsciiHexDigit(c)))
                throw new InvalidDataException("Invalid bridge provenance hash.");
            return value;
        }
        if (Field(root, "schema", 128) != "circuitweave.bridge-hwir-provenance/v1" ||
            Field(root, "status", 64) != "candidateUnqualified")
            throw new InvalidDataException("Unsupported or qualified bridge provenance.");
        string sourceHash = Hash(root, "originalSourceSha256");
        string metadataHash = Hash(root, "metadataSha256");
        string hwirHash = Hash(root, "hwirSha256");
        JsonElement snapshot = root.GetProperty("sourceSnapshot");
        if (Field(snapshot, "schema", 128) != "hybridcpu.hardwarebridge.source-snapshot/v1")
            throw new InvalidDataException("Unsupported HardwareBridge snapshot.");
        string snapshotHash = Hash(snapshot, "snapshotDigest");
        JsonElement documents = snapshot.GetProperty("documents");
        if (documents.ValueKind != JsonValueKind.Array || documents.GetArrayLength() != 1 ||
            !string.Equals(Hash(documents[0], "sha256"), sourceHash, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Bridge source snapshot differs from source digest.");
        string sourcePath = Field(documents[0], "virtualPath", 4096);
        string sourceKind = root.TryGetProperty("sourceKind", out _) ? Field(root, "sourceKind", 64) : "pinnedGolden";
        string? baseCommit = null; string? sourceCaptureHash = null;
        if (sourceKind == "capturedWorkingTree")
        {
            baseCommit = Field(root, "baseCommit", 40);
            if (baseCommit.Length != 40 || baseCommit.Any(c => !char.IsAsciiHexDigit(c)) ||
                Field(snapshot, "languageHostMode", 128) != "roslyn-captured-working-tree")
                throw new InvalidDataException("Invalid captured working-tree context.");
            sourceCaptureHash = Hash(root, "sourceCaptureSha256");
        }
        else if (sourceKind != "pinnedGolden") throw new InvalidDataException("Unknown bridge source kind.");
        _ = Field(root, "scope", 1024);
        return new(snapshotHash, sourceHash, metadataHash, hwirHash, sourcePath, sourceKind, baseCommit, sourceCaptureHash);
    }

    private static async Task<IReadOnlyDictionary<string, IReadOnlyList<StudioObservedDependency>>> ReadSourceDependenciesAsync(
        string path, StudioSourceInventory inventory, CancellationToken token)
    {
        byte[] bytes = await ReadBoundedAsync(path, (int)MaxArtifactBytes, token).ConfigureAwait(false);
        using JsonDocument document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 16 });
        JsonElement root = document.RootElement;
        RejectDuplicateSourceMapProperties(root, token);
        if (root.GetProperty("schema").GetString() != "circuitweave.source-dependency-index/v1" ||
            root.GetProperty("disposition").GetString() != "incomplete-unqualified" ||
            root.GetProperty("semanticReportSha256").GetString() != inventory.SemanticReportSha256)
            throw new InvalidDataException("Source dependency index provenance differs from inventory.");
        JsonElement strings = root.GetProperty("strings"); JsonElement rows = root.GetProperty("members");
        if (strings.GetArrayLength() > 1_000_000 || rows.GetArrayLength() > 100_000) throw new InvalidDataException("Source dependencies exceed limits.");
        string Text(JsonElement v)
        {
            int n = v.GetInt32();
            if (n < 0 || n >= strings.GetArrayLength()) throw new InvalidDataException("Invalid source dependency string index.");
            string? value = strings[n].GetString();
            if (string.IsNullOrWhiteSpace(value) || value.Length > 8192 || UnsafeSourceMapText(value)) throw new InvalidDataException("Invalid source dependency text.");
            return value;
        }
        HashSet<(string Assembly, string Symbol, string Id)> known = inventory.Symbols.SelectMany(s => (s.Members ?? Array.Empty<StudioSourceInventoryMember>()).Select(m => (s.Assembly, s.Symbol, m.Id))).ToHashSet();
        Dictionary<string, IReadOnlyList<StudioObservedDependency>> result = new Dictionary<string, IReadOnlyList<StudioObservedDependency>>(StringComparer.Ordinal);
        int total = 0;
        foreach (JsonElement row in rows.EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            if (row.GetArrayLength() != 4) throw new InvalidDataException("Invalid dependency member row.");
            string assembly = Text(row[0]); string symbol = Text(row[1]); string member = Text(row[2]);
            if (!known.Contains((assembly, symbol, member))) throw new InvalidDataException("Unknown dependency source member.");
            List<StudioObservedDependency> list = new List<StudioObservedDependency>();
            foreach (JsonElement edge in row[3].EnumerateArray())
            {
                if (edge.GetArrayLength() != 9 || ++total > 1_000_000) throw new InvalidDataException("Invalid dependency edge.");
                string kind = Text(edge[0]); string target = Text(edge[1]); _ = Text(edge[2]); string targetAssembly = Text(edge[3]); string file = Text(edge[4]);
                int line = edge[5].GetInt32(); int column = edge[6].GetInt32();
                if (line < 1 || column < 1 || edge[7].GetInt32() < line || edge[8].GetInt32() < 1) throw new InvalidDataException("Invalid dependency coordinate.");
                list.Add(new(kind, target, targetAssembly, file, line, column));
            }
            if (!result.TryAdd(assembly + "|" + symbol + "|" + member, Array.AsReadOnly(list.ToArray())))
                throw new InvalidDataException("Duplicate dependency source member.");
        }
        if (total != root.GetProperty("edgeCount").GetInt32()) throw new InvalidDataException("Dependency count differs.");
        return new System.Collections.ObjectModel.ReadOnlyDictionary<string, IReadOnlyList<StudioObservedDependency>>(result);
    }

    private static async Task<IReadOnlyDictionary<string, string>> ReadCapturedSourcesAsync(string path,
        StudioSourceInventory inventory, string inventoryDigest, CancellationToken token)
    {
        byte[] bytes = await ReadBoundedAsync(path, (int)MaxArtifactBytes, token).ConfigureAwait(false);
        using JsonDocument document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 8 });
        JsonElement root = document.RootElement;
        RejectDuplicateSourceMapProperties(root, token);
        if (root.GetProperty("schema").GetString() != "circuitweave.captured-sources/v1" ||
            !string.Equals(root.GetProperty("inventorySha256").GetString(), inventoryDigest, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Captured sources inventory identity differs.");
        JsonElement entries = root.GetProperty("files");
        Dictionary<string, StudioCapturedSourceFile> identities = inventory.CapturedSourceFiles!.ToDictionary(f => f.Path, StringComparer.OrdinalIgnoreCase);
        if (entries.ValueKind != JsonValueKind.Array || entries.GetArrayLength() != identities.Count)
            throw new InvalidDataException("Captured sources file count differs from inventory.");
        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, string> texts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        UTF8Encoding utf8 = new UTF8Encoding(false, true);
        foreach (JsonElement entry in entries.EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            string? file = entry.GetProperty("path").GetString();
            if (file is null || !seen.Add(file) || !identities.TryGetValue(file, out StudioCapturedSourceFile? identity) || identity.Length > 2 * 1024 * 1024)
                throw new InvalidDataException("Unrecognized or oversized captured source.");
            byte[] data = entry.GetProperty("bytes").GetBytesFromBase64();
            if (data.LongLength != identity.Length || !CryptographicOperations.FixedTimeEquals(SHA256.HashData(data), Convert.FromHexString(identity.Sha256)))
                throw new InvalidDataException("Captured source bytes differ from inventory.");
            try { texts.Add(file, utf8.GetString(data).TrimStart('\uFEFF')); }
            catch (DecoderFallbackException) { /* Integrity remains valid; no text preview. */ }
        }
        if (inventory.GeneratedSourceFiles is { } generatedIdentities)
        {
            if (!root.TryGetProperty("generatedFiles", out JsonElement generated) || generated.ValueKind != JsonValueKind.Array ||
                generated.GetArrayLength() != generatedIdentities.Count)
                throw new InvalidDataException("Generated source file count differs from inventory.");
            Dictionary<string, StudioGeneratedSourceFile> expected = generatedIdentities.ToDictionary(f => f.Path, StringComparer.OrdinalIgnoreCase);
            foreach (JsonElement entry in generated.EnumerateArray())
            {
                token.ThrowIfCancellationRequested();
                string? file = entry.GetProperty("path").GetString();
                if (file is null || !seen.Add(file) || !expected.TryGetValue(file, out StudioGeneratedSourceFile? identity))
                    throw new InvalidDataException("Unrecognized generated source identity.");
                byte[] data = entry.GetProperty("bytes").GetBytesFromBase64();
                if (data.LongLength != identity.Length || !CryptographicOperations.FixedTimeEquals(SHA256.HashData(data), Convert.FromHexString(identity.Sha256)))
                    throw new InvalidDataException("Generated source bytes differ from inventory.");
                try { texts.Add(file, utf8.GetString(data).TrimStart('\uFEFF')); }
                catch (DecoderFallbackException) { throw new InvalidDataException("Generated source is not valid UTF-8."); }
            }
        }
        else if (root.TryGetProperty("generatedFiles", out _))
            throw new InvalidDataException("Generated source text requires captured identities.");
        return new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(texts);
    }

    private static bool IsCanonicalCapturedRelativePath(string path) =>
        path.Length is > 0 and <= 4096 && !path.StartsWith('/') && !path.Contains('\\') && !path.Contains(':') &&
        !UnsafeSourceMapText(path) && path.IsNormalized(NormalizationForm.FormC) &&
        path.Split('/').All(part => part is not ("" or "." or ".."));

    private static async Task<StudioSourceInventory> ReadSourceInventoryAsync(string path, CancellationToken token)
    {
        byte[] bytes = await ReadBoundedAsync(path, (int)MaxArtifactBytes, token).ConfigureAwait(false);
        using JsonDocument document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 32 });
        JsonElement root = document.RootElement;
        RejectDuplicateSourceMapProperties(root, token);
        string Field(JsonElement value, string name, int max)
        {
            string? text = value.GetProperty(name).GetString();
            if (string.IsNullOrWhiteSpace(text) || text.Length > max || UnsafeSourceMapText(text))
                throw new InvalidDataException("Invalid source inventory " + name + ".");
            return text;
        }
        IReadOnlyList<string>? StringArray(JsonElement value, string name)
        {
            if (!value.TryGetProperty(name, out JsonElement array)) return null;
            if (array.ValueKind != JsonValueKind.Array || array.GetArrayLength() > 5000)
                throw new InvalidDataException("Invalid source inventory " + name + ".");
            List<string> items = new(array.GetArrayLength());
            foreach (JsonElement item in array.EnumerateArray())
            {
                string? text = item.GetString();
                if (string.IsNullOrWhiteSpace(text) || text.Length > 8192 || text.Any(c => char.IsControl(c) && c is not ('\r' or '\n' or '\t')))
                    throw new InvalidDataException("Invalid source inventory " + name + " entry.");
                items.Add(text);
            }
            return Array.AsReadOnly(items.ToArray());
        }
        string disposition = Field(root, "disposition", 64);
        string inventorySchema = Field(root, "schema", 128);
        bool localDraft = inventorySchema == "studio.local-source-inventory/v1";
        if ((!localDraft && inventorySchema != "circuitweave.source-coverage-index/v1") ||
            disposition != "incomplete-unqualified")
            throw new InvalidDataException("Unsupported or qualified source inventory.");
        if (localDraft && root.EnumerateObject().Any(p => p.Name is not
            ("schema" or "disposition" or "project" or "configuration" or "semanticReportSha256" or "capturedSourceFiles" or "symbols")))
            throw new InvalidDataException("Local draft contains unsupported provenance fields.");
        string digest = Field(root, "semanticReportSha256", 64);
        if (digest.Length != 64 || digest.Any(c => !char.IsAsciiHexDigit(c)))
            throw new InvalidDataException("Invalid inventory provenance digest.");
        int? checkedFiles = null;
        string? sourceCaptureHash = null;
        string? rootProjectStatus = null;
        int? checkedImports = null;
        string? importInventorySha = null;
        int? importProjects = null;
        int? importOccurrences = null;
        string? metadataReferenceMode = null;
        int? metadataReferenceCount = null;
        bool producerCheckedSourcePaths = false;
        if (localDraft && root.TryGetProperty("captureVerification", out _))
            throw new InvalidDataException("Local draft cannot claim producer capture verification.");
        if (root.TryGetProperty("captureVerification", out JsonElement verification))
        {
            if (Field(verification, "schema", 128) != "circuitweave.source-capture-check/v1" ||
                Field(verification, "status", 128) != "producer-reported-listed-inputs-match" ||
                Field(verification, "semanticReportSha256", 64) != digest)
                throw new InvalidDataException("Invalid source capture verification claim.");
            if (verification.TryGetProperty("sourceCaptureSha256", out JsonElement sourceCaptureValue) &&
                sourceCaptureValue.ValueKind != JsonValueKind.Null)
            {
                if (sourceCaptureValue.ValueKind != JsonValueKind.String || sourceCaptureValue.GetString() is not { } value ||
                    value.Length != 64 || value.Any(c => !char.IsAsciiHexDigit(c)))
                    throw new InvalidDataException("Invalid source capture digest.");
                sourceCaptureHash = value;
            }
            string projectGraphSha = Field(verification, "projectGraphSha256", 64);
            if (projectGraphSha.Length != 64 || projectGraphSha.Any(c => !char.IsAsciiHexDigit(c)))
                throw new InvalidDataException("Invalid source project graph digest.");
            _ = Field(verification, "scope", 1024);
            if (verification.TryGetProperty("sourceReachabilityEvidence", out JsonElement pathEvidence) && pathEvidence.ValueKind != JsonValueKind.Null)
            {
                if (pathEvidence.GetString() != "producer-checked-semantic-report") throw new InvalidDataException("Invalid source reachability evidence.");
                producerCheckedSourcePaths = true;
            }
            if (verification.TryGetProperty("metadataReferenceMode", out JsonElement referenceMode))
            {
                if (referenceMode.ValueKind != JsonValueKind.String || referenceMode.GetString() != "executing-runtime" ||
                    !verification.TryGetProperty("metadataReferenceCount", out JsonElement referenceCount) ||
                    !referenceCount.TryGetInt32(out int n) || n is < 0 or > 20000)
                    throw new InvalidDataException("Invalid metadata reference provenance.");
                metadataReferenceMode = referenceMode.GetString(); metadataReferenceCount = n;
            }
            else if (verification.TryGetProperty("metadataReferenceCount", out _))
                throw new InvalidDataException("Metadata reference count has no mode.");
            if (verification.TryGetProperty("rootProject", out _))
            {
                rootProjectStatus = Field(verification, "rootProject", 32);
                if (rootProjectStatus is not ("matched" or "not-captured"))
                    throw new InvalidDataException("Invalid root project capture status.");
            }
            if (rootProjectStatus is null ||
                rootProjectStatus == "matched" && sourceCaptureHash is null ||
                rootProjectStatus == "not-captured" && sourceCaptureHash is not null)
                throw new InvalidDataException("Root-project capture status and source capture SHA-256 disagree.");
            if (verification.TryGetProperty("checkedImports", out JsonElement importsValue) && importsValue.ValueKind != JsonValueKind.Null)
            {
                if (!importsValue.TryGetInt32(out int n) || n is < 1 or > 4096 || rootProjectStatus != "matched")
                    throw new InvalidDataException("Invalid producer-reported import count.");
                importInventorySha = Field(verification, "importInventorySha256", 64);
                if (importInventorySha.Length != 64 || importInventorySha.Any(c => !char.IsAsciiHexDigit(c)))
                    throw new InvalidDataException("Invalid import inventory digest.");
                checkedImports = n;
            }
            else if (verification.TryGetProperty("importInventorySha256", out JsonElement importHashValue) && importHashValue.ValueKind != JsonValueKind.Null)
                throw new InvalidDataException("Import digest requires a checked import count.");
            if (verification.TryGetProperty("checkedImportProjects", out JsonElement projectCount) && projectCount.ValueKind != JsonValueKind.Null)
            {
                if (checkedImports is null || !projectCount.TryGetInt32(out int p) || p is < 1 or > 101 ||
                    !verification.TryGetProperty("importFileOccurrences", out JsonElement occurrences) || !occurrences.TryGetInt32(out int f) ||
                    f < checkedImports || f > 413696)
                    throw new InvalidDataException("Invalid producer-reported project import coverage.");
                importProjects = p;
                importOccurrences = f;
            }
            else if (verification.TryGetProperty("importFileOccurrences", out JsonElement orphanOccurrences) && orphanOccurrences.ValueKind != JsonValueKind.Null)
                throw new InvalidDataException("Import occurrences require a checked project count.");
            int count = verification.GetProperty("checkedFiles").GetInt32();
            if (count < 0 || count > 20_000) throw new InvalidDataException("Invalid checked file count.");
            checkedFiles = count;
        }
        IReadOnlyList<StudioCapturedSourceFile>? capturedSources = null;
        if (root.TryGetProperty("capturedSourceFiles", out JsonElement capturedArray))
        {
            if ((!localDraft && checkedFiles is null) || capturedArray.ValueKind != JsonValueKind.Array || capturedArray.GetArrayLength() > 20_000)
                throw new InvalidDataException("Captured source identities require a bounded producer capture report.");
            List<StudioCapturedSourceFile> files = new List<StudioCapturedSourceFile>(capturedArray.GetArrayLength());
            HashSet<string> paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> relativePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (JsonElement file in capturedArray.EnumerateArray())
            {
                token.ThrowIfCancellationRequested();
                string sourcePath = Field(file, "path", 4096);
                string hash = Field(file, "sha256", 64);
                long length = file.GetProperty("length").GetInt64();
                string? relativePath = file.TryGetProperty("relativePath", out JsonElement relativeValue)
                    ? relativeValue.GetString() : null;
                if (!Path.IsPathFullyQualified(sourcePath) || !paths.Add(sourcePath) ||
                    relativePath is not null && (!IsCanonicalCapturedRelativePath(relativePath) || !relativePaths.Add(relativePath)) ||
                    hash.Length != 64 || hash.Any(c => !char.IsAsciiHexDigit(c)) || length < 0 || length > 128L * 1024 * 1024)
                    throw new InvalidDataException("Invalid or duplicate captured source identity.");
                files.Add(new(sourcePath, hash, length, relativePath));
            }
            capturedSources = Array.AsReadOnly(files.ToArray());
        }
        IReadOnlyList<StudioGeneratedSourceFile>? generatedSources = null;
        StudioGeneratedSourceProvenance? generatedProvenance = null;
        if (root.TryGetProperty("generatedSourceFiles", out JsonElement generatedArray))
        {
            if (checkedFiles is null || generatedArray.ValueKind != JsonValueKind.Array || generatedArray.GetArrayLength() is < 1 or > 5000)
                throw new InvalidDataException("Generated sources require a bounded producer capture report.");
            if (root.TryGetProperty("generatedSourceProvenance", out JsonElement provenance))
            {
                string generatorPath = Field(provenance, "path", 4096);
                string generatorHash = Field(provenance, "sha256", 64);
                string manifestHash = Field(provenance, "manifestSha256", 64);
                string generatorStatus = Field(provenance, "status", 64);
                if (!Path.IsPathFullyQualified(generatorPath) || generatorHash.Length != 64 || generatorHash.Any(c => !char.IsAsciiHexDigit(c)) ||
                    manifestHash.Length != 64 || manifestHash.Any(c => !char.IsAsciiHexDigit(c)) || generatorStatus != "opt-in-unqualified")
                    throw new InvalidDataException("Invalid generated source provenance.");
                generatedProvenance = new(generatorPath, generatorHash, manifestHash, generatorStatus);
            }
            List<StudioGeneratedSourceFile> files = new List<StudioGeneratedSourceFile>();
            HashSet<string> paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (JsonElement file in generatedArray.EnumerateArray())
            {
                string sourcePath = Field(file, "path", 4096);
                string hash = Field(file, "sha256", 64);
                string generator = Field(file, "generator", 4096);
                string hint = Field(file, "hintName", 4096);
                long length = file.GetProperty("length").GetInt64();
                if (Path.IsPathRooted(sourcePath) || sourcePath.Contains(':') ||
                    sourcePath.Replace('\\', '/').Split('/').Any(part => part.Length == 0 || part is "." or "..") ||
                    !paths.Add(sourcePath) || hash.Length != 64 || hash.Any(c => !char.IsAsciiHexDigit(c)) || length < 0 || length > 2 * 1024 * 1024)
                    throw new InvalidDataException("Invalid or duplicate generated source identity.");
                files.Add(new(sourcePath, hash, length, generator, hint));
            }
            generatedSources = files.AsReadOnly();
        }
        else if (root.TryGetProperty("generatedSourceProvenance", out _))
            throw new InvalidDataException("Generated source provenance requires generated identities.");
        string project = Field(root, "project", 4096);
        string configuration = Field(root, "configuration", 128);
        JsonElement symbols = root.GetProperty("symbols");
        if (symbols.ValueKind != JsonValueKind.Array || symbols.GetArrayLength() > 100_000)
            throw new InvalidDataException("Invalid source inventory symbol count.");
        List<StudioSourceInventorySymbol> result = new List<StudioSourceInventorySymbol>(symbols.GetArrayLength());
        HashSet<(string, string)> unique = new HashSet<(string, string)>();
        foreach (JsonElement entry in symbols.EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            if (localDraft && entry.EnumerateObject().Any(p => p.Name is not ("symbol" or "assembly" or "kind" or "declarations" or "members")))
                throw new InvalidDataException("Local draft contains unsupported symbol claims.");
            if (localDraft && entry.GetProperty("members").GetArrayLength() != 0)
                throw new InvalidDataException("Local draft member semantics are not admitted.");
            string symbol = Field(entry, "symbol", 4096);
            string assembly = Field(entry, "assembly", 1024);
            string kind = Field(entry, "kind", 64);
            string? containingType = null;
            if (entry.TryGetProperty("containingType", out JsonElement parent) && parent.ValueKind != JsonValueKind.Null)
                containingType = Field(entry, "containingType", 4096);
            StudioSourceCoverage? coverage = null;
            if (entry.TryGetProperty("coverage", out JsonElement coverageValue))
            {
                coverage = new(Field(coverageValue, "inventory", 64), Field(coverageValue, "hardwareRole", 64),
                    Field(coverageValue, "hwir", 64), Field(coverageValue, "rtl", 64),
                    Field(coverageValue, "simulation", 64), Field(coverageValue, "independentVerification", 64),
                    Field(coverageValue, "studio", 64));
                if (coverage.Inventory != "partial-semantic" || coverage.HardwareRole != "unclassified" ||
                    coverage.Hwir != "not-established" || coverage.Rtl != "not-established" ||
                    coverage.Simulation != "not-run" || coverage.IndependentVerification != "not-run" || coverage.Studio != "not-published")
                    throw new InvalidDataException("Unsupported source inventory coverage assertion.");
            }
            string? blockingReason = entry.TryGetProperty("blockingReason", out _) ? Field(entry, "blockingReason", 2048) : null;
            StudioProducerStageStatus? typeProducerStatus = null;
            if (entry.TryGetProperty("producerStageStatus", out JsonElement typeStatus))
                typeProducerStatus = new(Field(typeStatus, "inventory", 2048), Field(typeStatus, "hwir", 2048),
                    Field(typeStatus, "rtl", 2048), Field(typeStatus, "simulation", 2048),
                    Field(typeStatus, "independentVerification", 2048), Field(typeStatus, "studio", 2048));
            string? accessibility = entry.TryGetProperty("accessibility", out _) ? Field(entry, "accessibility", 64) : null;
            List<StudioSourceAttribute>? attributes = null;
            if (entry.TryGetProperty("attributes", out JsonElement typeAttributes))
            {
                if (typeAttributes.ValueKind != JsonValueKind.Array || typeAttributes.GetArrayLength() > 5000)
                    throw new InvalidDataException("Invalid type attributes.");
                attributes = new(typeAttributes.GetArrayLength());
                foreach (JsonElement attribute in typeAttributes.EnumerateArray())
                {
                    JsonElement location = attribute.GetProperty("location");
                    int line = location.GetProperty("startLine").GetInt32();
                    int column = location.GetProperty("startColumn").GetInt32();
                    if (line < 1 || column < 1) throw new InvalidDataException("Invalid type attribute location.");
                    string? attributeText = attribute.GetProperty("text").GetString();
                    if (string.IsNullOrWhiteSpace(attributeText) || attributeText.Length > 8192 ||
                        attributeText.Any(c => char.IsControl(c) && c is not ('\r' or '\n' or '\t')))
                        throw new InvalidDataException("Invalid type attribute text.");
                    attributes.Add(new(Field(attribute, "type", 8192), attributeText, Field(location, "file", 4096), line, column));
                }
            }
            List<string>? typeDependencies = null;
            if (entry.TryGetProperty("dependencies", out JsonElement typeRefs))
            {
                if (typeRefs.ValueKind != JsonValueKind.Array || typeRefs.GetArrayLength() > 100_000)
                    throw new InvalidDataException("Invalid type dependencies.");
                typeDependencies = new(typeRefs.GetArrayLength());
                foreach (JsonElement typeRef in typeRefs.EnumerateArray())
                {
                    string? text = typeRef.GetString();
                    if (string.IsNullOrWhiteSpace(text) || text.Length > 8192 || UnsafeSourceMapText(text))
                        throw new InvalidDataException("Invalid type dependency.");
                    typeDependencies.Add(text);
                }
            }
            if (!unique.Add((assembly, symbol))) throw new InvalidDataException("Duplicate source inventory identity.");
            JsonElement declarations = entry.GetProperty("declarations");
            JsonElement members = entry.GetProperty("members");
            if (declarations.ValueKind != JsonValueKind.Array || declarations.GetArrayLength() > 5000 ||
                members.ValueKind != JsonValueKind.Array || members.GetArrayLength() > 100_000)
                throw new InvalidDataException("Source inventory entry exceeds limits.");
            List<StudioSourceInventoryDeclaration> parts = new List<StudioSourceInventoryDeclaration>(declarations.GetArrayLength());
            foreach (JsonElement declaration in declarations.EnumerateArray())
            {
                JsonElement location = declaration.GetProperty("location");
                string file = Field(location, "file", 4096);
                int line = location.GetProperty("startLine").GetInt32();
                int column = location.GetProperty("startColumn").GetInt32();
                JsonElement memberIds = declaration.GetProperty("memberIds");
                if (line < 1 || column < 1 || memberIds.ValueKind != JsonValueKind.Array || memberIds.GetArrayLength() > 100_000)
                    throw new InvalidDataException("Invalid source inventory declaration.");
                List<string> declaredIds = new(memberIds.GetArrayLength());
                HashSet<string> uniqueDeclaredIds = new(StringComparer.Ordinal);
                foreach (JsonElement memberId in memberIds.EnumerateArray())
                {
                    string? value = memberId.GetString();
                    if (string.IsNullOrWhiteSpace(value) || value.Length > 8192 || UnsafeSourceMapText(value) || !uniqueDeclaredIds.Add(value))
                        throw new InvalidDataException("Invalid declaration member identity.");
                    declaredIds.Add(value);
                }
                IReadOnlyList<string>? modifiers = null;
                if (declaration.TryGetProperty("modifiers", out JsonElement modifierValue))
                {
                    string text = modifierValue.GetString() ?? throw new InvalidDataException("Invalid declaration modifiers.");
                    if (text.Length > 8192 || UnsafeSourceMapText(text)) throw new InvalidDataException("Invalid declaration modifiers.");
                    modifiers = Array.AsReadOnly(text.Split(' ', StringSplitOptions.RemoveEmptyEntries));
                }
                parts.Add(new(file, line, column, declaredIds.Count, Array.AsReadOnly(declaredIds.ToArray()), modifiers, StringArray(declaration, "attributes")));
            }
            List<StudioSourceInventoryMember> memberEntries = new(members.GetArrayLength());
            HashSet<string> memberIdentities = new(StringComparer.Ordinal);
            foreach (JsonElement member in members.EnumerateArray())
            {
                token.ThrowIfCancellationRequested();
                string id = Field(member, "id", 8192);
                if (!memberIdentities.Add(id)) throw new InvalidDataException("Duplicate source inventory member.");
                string? memberKind = member.TryGetProperty("kind", out _) ? Field(member, "kind", 64) : null;
                int? dependencies = member.TryGetProperty("observedDependencyCount", out JsonElement dependencyCount)
                    ? dependencyCount.GetInt32() : null;
                if (dependencies is < 0 or > 100_000) throw new InvalidDataException("Invalid observed dependency count.");
                List<StudioSourceInventoryMemberLocation> locations = new();
                if (member.TryGetProperty("locations", out JsonElement memberLocations))
                {
                    if (memberLocations.ValueKind != JsonValueKind.Array || memberLocations.GetArrayLength() > 5000)
                        throw new InvalidDataException("Invalid member locations.");
                    foreach (JsonElement location in memberLocations.EnumerateArray())
                    {
                        string file = Field(location, "file", 4096);
                        int line = location.GetProperty("startLine").GetInt32();
                        int column = location.GetProperty("startColumn").GetInt32();
                        if (line < 1 || column < 1) throw new InvalidDataException("Invalid member location.");
                        locations.Add(new(file, line, column));
                    }
                }
                string? memberAccessibility = member.TryGetProperty("accessibility", out _) ? Field(member, "accessibility", 64) : null;
                bool? isStatic = member.TryGetProperty("isStatic", out JsonElement staticValue) ? staticValue.GetBoolean() : null;
                string? memberBlocker = member.TryGetProperty("blockingReason", out _) ? Field(member, "blockingReason", 2048) : null;
                StudioProducerStageStatus? producerStatus = null;
                if (member.TryGetProperty("producerStageStatus", out JsonElement status))
                    producerStatus = new(Field(status, "inventory", 2048), Field(status, "hwir", 2048),
                        Field(status, "rtl", 2048), Field(status, "simulation", 2048),
                        Field(status, "independentVerification", 2048), Field(status, "studio", 2048));
                memberEntries.Add(new(id, memberKind, dependencies, Array.AsReadOnly(locations.ToArray()), memberAccessibility, isStatic, StringArray(member, "attributes"), memberBlocker, producerStatus));
            }
            // Partial semantic inventories intentionally list declaration-wide member IDs while
            // projecting only selected members. Preserve those inert IDs when the producer has
            // explicitly marked the type partial/unqualified; complete inventories stay strict.
            if (coverage?.Inventory != "partial-semantic" &&
                parts.Any(part => part.MemberIds!.Any(id => !memberIdentities.Contains(id))))
                throw new InvalidDataException("Declaration references an unknown source member.");
            StudioSourceReachability? reachability = null;
            if (entry.TryGetProperty("sourceReachability", out JsonElement reach))
            {
                int depth = reach.GetProperty("depth").GetInt32();
                if (depth < 0 || depth > 100_000) throw new InvalidDataException("Invalid source reachability depth.");
                if (depth == 0) reachability = new(depth, null, null, null, null);
                else
                {
                    string edgeKind = Field(reach, "edgeKind", 64);
                    if (edgeKind is not ("observed-type-reference" or "nested-source-type" or "observed-member-reference" or "semantic-member-owner"))
                        throw new InvalidDataException("Invalid source reachability edge kind.");
                    reachability = new(depth, Field(reach, "parentAssembly", 1024), Field(reach, "parentSymbol", 4096), edgeKind,
                        reach.TryGetProperty("fromMember", out _) ? Field(reach, "fromMember", 8192) : null);
                }
            }
            result.Add(new(symbol, assembly, kind, members.GetArrayLength(), Array.AsReadOnly(parts.ToArray()), Array.AsReadOnly(memberEntries.ToArray()), containingType, coverage, blockingReason, typeDependencies?.AsReadOnly(), accessibility, attributes?.AsReadOnly(), reachability, typeProducerStatus));
        }
        StudioSourceReachabilitySummary? reachabilitySummary = null;
        if (root.TryGetProperty("sourceReachability", out JsonElement reachSummary))
        {
            string hash = Field(reachSummary, "reportSha256", 64);
            string rootAssembly = Field(reachSummary, "rootAssembly", 1024); string rootSymbol = Field(reachSummary, "rootSymbol", 4096);
            int count = reachSummary.GetProperty("typeCount").GetInt32();
            if (Field(reachSummary, "disposition", 64) != "producer-supplied-unverified" || hash.Length != 64 || hash.Any(c => !char.IsAsciiHexDigit(c)) ||
                count < 1 || count != result.Count(x => x.SourceReachability is not null))
                throw new InvalidDataException("Invalid source reachability summary.");
            Dictionary<(string Assembly, string Symbol), StudioSourceInventorySymbol> byIdentity = result.ToDictionary(x => (x.Assembly, x.Symbol));
            if (!byIdentity.TryGetValue((rootAssembly, rootSymbol), out StudioSourceInventorySymbol? rootType) || rootType.SourceReachability?.Depth != 0 ||
                result.Count(x => x.SourceReachability?.Depth == 0) != 1)
                throw new InvalidDataException("Invalid source reachability root.");
            foreach (StudioSourceInventorySymbol? item in result.Where(x => x.SourceReachability is { Depth: > 0 }))
            {
                StudioSourceReachability reach = item.SourceReachability!;
                if (!byIdentity.TryGetValue((reach.ParentAssembly!, reach.ParentSymbol!), out StudioSourceInventorySymbol? parent) ||
                    parent.SourceReachability?.Depth != reach.Depth - 1 ||
                    (reach.FromMember is not null && parent.Members?.Any(m => m.Id == reach.FromMember) != true))
                    throw new InvalidDataException("Source reachability parent or member is invalid.");
            }
            if (producerCheckedSourcePaths && (!reachSummary.TryGetProperty("evidenceMode", out JsonElement pathMode) || pathMode.GetString() != "exact-report-v1"))
                throw new InvalidDataException("Source reachability evidence mode differs.");
            reachabilitySummary = new(hash, rootAssembly, rootSymbol, count, producerCheckedSourcePaths);
        }
        else if (producerCheckedSourcePaths || result.Any(x => x.SourceReachability is not null)) throw new InvalidDataException("Source reachability summary missing.");
        StudioBridgeModelInventory? bridgeModel = null;
        if (root.TryGetProperty("bridgeModelInventory", out JsonElement bridge))
        {
            if (Field(bridge, "schema", 128) != "hardwarebridge.model-inventory/v1" ||
                Field(bridge, "disposition", 64) != "source-only-unqualified")
                throw new InvalidDataException("Invalid bridge model inventory identity.");
            string indexSha = Field(bridge, "sourceIndexSha256", 64);
            string reportSha = Field(bridge, "semanticReportSha256", 64);
            if (indexSha.Length != 64 || indexSha.Any(c => !char.IsAsciiHexDigit(c)) || reportSha != digest)
                throw new InvalidDataException("Invalid bridge model inventory provenance.");
            int typeCount = bridge.GetProperty("types").GetInt32();
            int classes = bridge.GetProperty("classes").GetInt32();
            int structs = bridge.GetProperty("structs").GetInt32();
            int declarations = bridge.GetProperty("declarations").GetInt32();
            int memberCount = bridge.GetProperty("members").GetInt32();
            if (typeCount != result.Count || classes != result.Count(x => x.Kind == "Class") || structs != result.Count(x => x.Kind == "Struct") ||
                declarations != result.Sum(x => x.Declarations.Count) || memberCount != result.Sum(x => x.MemberCount))
                throw new InvalidDataException("Bridge model inventory counts differ from published symbols.");
            bridgeModel = new(indexSha, reportSha, typeCount, classes, structs, declarations, memberCount);
        }
        return new(project, configuration, digest, Array.AsReadOnly(result.ToArray()), checkedFiles, sourceCaptureHash, capturedSources, rootProjectStatus, checkedImports, importInventorySha, importProjects, importOccurrences, generatedSources, generatedProvenance, bridgeModel, metadataReferenceMode, metadataReferenceCount, reachabilitySummary, disposition, localDraft);
    }

    private async Task TryCaptureDiagnosticSidecarsAsync(
        StudioSecureFileTree tree, string root, string pinnedRoot, string originalHwir, CancellationToken cancellationToken)
    {
        string originalDir = Path.GetDirectoryName(originalHwir)!;
        foreach ((string fileName, int maximumBytes) in new[]
                 {
                     ("studio-build-state.json", 256 * 1024),
                     (StudioRtlMappingCandidateReader.FileName, StudioRtlMappingCandidateReader.MaxBytes)
                 })
        {
            string candidate = Path.Combine(originalDir, fileName);
            if (!File.Exists(candidate)) continue;
            string? pinned = null;
            try
            {
                string relative = Path.GetRelativePath(root, candidate).Replace('\\', '/');
                string checkedPath = _paths.ResolveExistingPath(root,
                    new StudioArtifactReference("diagnostic-sidecar", StudioArtifactKind.VerificationReport, relative));
                pinned = Path.Combine(pinnedRoot, Path.GetRelativePath(root, checkedPath));
                if (!File.Exists(pinned))
                    await CopyAndHashAsync(tree, relative, checkedPath, pinned, maximumBytes, cancellationToken)
                        .ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or
                UnauthorizedAccessException or System.Security.SecurityException)
            {
                // Diagnostic sidecars cannot reject or validate a manifest.
                if (pinned is not null)
                {
                    try { File.Delete(pinned); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                    catch (System.Security.SecurityException) { }
                }
            }
        }
    }

    private static async Task AssertPointerUnchangedAsync(
        StudioSecureFileTree tree, string path, byte[] first, CancellationToken token)
    {
        await using FileStream pointer = tree.OpenRegularRead(Path.GetFileName(path));
        if (pointer.Length != first.Length) throw new InvalidDataException("Manifest changed during import (size mismatch). Retry stable publication.");
        byte[] current = new byte[first.Length];
        await pointer.ReadExactlyAsync(current, token).ConfigureAwait(false);
        if (pointer.Length != first.Length || !first.AsSpan().SequenceEqual(current))
            throw new InvalidDataException("Manifest changed during import; retry stable publication.");
    }

    /// <summary>Recheck the original manifest pin at delivery. The caller owns
    /// the returned handle through the synchronous commit and retains the tree.</summary>
    public static Task<FileStream> HoldManifestAsync(StudioSecureFileTree tree,
        StudioWorkspaceSession session, CancellationToken token) =>
        HoldManifestAsync(tree, session.ProjectPath, session.ProjectManifestSha256, token);

    private static async Task<FileStream> HoldManifestAsync(StudioSecureFileTree tree,
        string path, string? manifestPin, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        FileStream pointer = tree.OpenRegularRead(Path.GetFileName(path));
        try
        {
            long length = pointer.Length;
            if (manifestPin is not { Length: 64 } pin ||
                length is <= 0 or > StudioJson.MaxProjectBytes ||
                !Convert.ToHexString(await SHA256.HashDataAsync(pointer, token).ConfigureAwait(false))
                    .Equals(pin, StringComparison.OrdinalIgnoreCase) || pointer.Length != length)
                throw new InvalidDataException("Manifest changed during import; retry stable publication.");
            token.ThrowIfCancellationRequested();
            return pointer;
        }
        catch { pointer.Dispose(); throw; }
    }

    internal static async Task<byte[]> ReadBoundedAsync(
        string path, int maxBytes, CancellationToken token)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Linked manifest is forbidden.");
        await using FileStream input = new FileStream(path, FileMode.Open, FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete, 64 * 1024,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (input.Length > maxBytes) throw new InvalidDataException("Input exceeds its bounded capture limit.");
        using MemoryStream output = new MemoryStream();
        byte[] buffer = ArrayPool<byte>.Shared.Rent(64 * 1024);
        try
        {
            int count;
            while ((count = await input.ReadAsync(buffer.AsMemory(), token)
                       .ConfigureAwait(false)) > 0)
            {
                if (count > maxBytes - output.Length)
                    throw new InvalidDataException("Input exceeds its bounded capture limit.");
                output.Write(buffer, 0, count);
            }
        }
        finally { ArrayPool<byte>.Shared.Return(buffer); }
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Linked manifest is forbidden.");
        return output.ToArray();
    }

    internal static long RemainingArtifactLimit(long capturedBytes)
    {
        if (capturedBytes is < 0 or > MaxProjectBytes)
            throw new ArgumentOutOfRangeException(nameof(capturedBytes));
        return Math.Min(MaxArtifactBytes, MaxProjectBytes - capturedBytes);
    }

    private static bool IsPhysicalReportPreviewCandidate(StudioArtifactReference artifact) =>
        artifact.Kind == StudioArtifactKind.VerificationReport &&
        artifact.MediaType is "opensta/wns-tns-text/v1" or
            "openroad/placement-text/v1" or "nextpnr/fpga-text/v1";

    private static bool HasExactPhysicalReportPreviewPin(StudioArtifactReference artifact) =>
        artifact.Sha256 is { Length: 64 } digest && digest.All(char.IsAsciiHexDigit) &&
        artifact.ByteLength is >= 0;

    private static bool IsYosysNetlistPreviewCandidate(StudioArtifactReference artifact) =>
        artifact.Kind == StudioArtifactKind.YosysNetlist && artifact.MediaType == "application/json";

    private static bool HasExactYosysNetlistPreviewPin(StudioArtifactReference artifact) =>
        IsYosysNetlistPreviewCandidate(artifact) &&
        artifact.Sha256 is { Length: 64 } digest && digest.All(char.IsAsciiHexDigit) &&
        artifact.ByteLength is > 0 and <= MaxArtifactBytes;

    private static bool TryDecodePhysicalReportText(byte[] bytes, out string? text)
    {
        text = null;
        int lineLength = 0;
        int lineCount = 1;
        for (int index = 0; index < bytes.Length; index++)
        {
            byte value = bytes[index];
            if (value == '\n')
            {
                lineCount++;
                lineLength = 0;
                continue;
            }
            if (value == '\r')
            {
                if (index + 1 >= bytes.Length || bytes[index + 1] != '\n') return false;
                continue;
            }
            if (value != '\t' && value is not (>= 32 and <= 126)) return false;
            if (++lineLength > 4096) return false;
        }
        if (lineCount > 4096) return false;
        text = Encoding.ASCII.GetString(bytes);
        return true;
    }

    private static async Task<(string Hash, long Length)> CopyAndHashAsync(
        StudioSecureFileTree tree, string relative, string sourcePath, string pinnedPath, long limit, CancellationToken token,
        string limitMessage = "Artifact exceeds 32 MiB inspection limit.",
        Func<string, long, CancellationToken, Task>? afterChunkCopied = null)
    {
        await using FileStream input = tree.OpenRegularRead(relative);
        long initialLength = input.Length;
        token.ThrowIfCancellationRequested();
        // An initial size check avoids creating or writing a staged copy when the
        // current file can never fit. The streaming check below remains authoritative
        // because the source may grow after this observation.
        if (initialLength > limit) throw new InvalidDataException(limitMessage);
        Directory.CreateDirectory(Path.GetDirectoryName(pinnedPath)!);
        await using FileStream output = new FileStream(pinnedPath, FileMode.CreateNew, FileAccess.Write,
            FileShare.None, 64 * 1024, FileOptions.Asynchronous);
        (string Hash, long Length) captured = await CopyAndHashContentAsync(input, output, limit, token,
                limitMessage, afterChunkCopied is null ? null :
                    (length, callbackToken) => afterChunkCopied(sourcePath, length, callbackToken))
            .ConfigureAwait(false);
        if (captured.Length != initialLength || input.Length != initialLength)
            throw new InvalidDataException("Artifact changed size during capture.");
        return captured;
    }

    internal static async Task<(string Hash, long Length)> CopyAndHashContentAsync(
        Stream input, Stream output, long limit, CancellationToken token, string limitMessage,
        Func<long, CancellationToken, Task>? afterChunkCopied = null)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(limitMessage);
        if (limit < 0) throw new ArgumentOutOfRangeException(nameof(limit));
        using IncrementalHash sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = ArrayPool<byte>.Shared.Rent(64 * 1024);
        long length = 0;
        try
        {
            int count;
            while ((count = await input.ReadAsync(buffer.AsMemory(0, 64 * 1024), token)
                       .ConfigureAwait(false)) != 0)
            {
                if (count > limit - length)
                    throw new InvalidDataException(limitMessage);
                length += count;
                sha.AppendData(buffer, 0, count);
                await output.WriteAsync(buffer.AsMemory(0, count), token).ConfigureAwait(false);
                if (afterChunkCopied is not null)
                    await afterChunkCopied(length, token).ConfigureAwait(false);
            }
            await output.FlushAsync(token).ConfigureAwait(false);
        }
        finally { ArrayPool<byte>.Shared.Return(buffer); }
        return (Convert.ToHexString(sha.GetHashAndReset()).ToLowerInvariant(), length);
    }

    private static async Task<StudioImportedSourceMap> ReadSourceMapAsync(
        string path, CancellationToken cancellationToken)
    {
        byte[] bytes = await ReadBoundedAsync(path, 16 * 1024 * 1024, cancellationToken)
            .ConfigureAwait(false);
        using (JsonDocument document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 32 }))
            RejectDuplicateSourceMapProperties(document.RootElement, cancellationToken);
        StudioImportedSourceMap map = JsonSerializer.Deserialize<StudioImportedSourceMap>(bytes, StudioJson.Options)
                  ?? throw new InvalidDataException("Empty source map.");
        if (map.SchemaVersion != StudioContractVersions.SourceMap ||
            map.Mappings is null || map.Mappings.Count > 100_000 ||
            string.IsNullOrWhiteSpace(map.SnapshotId) ||
            map.Completeness is not ("partial" or "complete"))
            throw new InvalidDataException("Unsupported or incomplete source map.");
        return map with { Mappings = Array.AsReadOnly(map.Mappings.ToArray()) };
    }

    internal static void RejectDuplicateSourceMapProperties(JsonElement element, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (element.ValueKind == JsonValueKind.Object)
        {
            HashSet<string> names = new HashSet<string>(StringComparer.Ordinal);
            foreach (JsonProperty property in element.EnumerateObject())
            {
                if (!names.Add(property.Name)) throw new InvalidDataException("Duplicate source-map JSON property.");
                RejectDuplicateSourceMapProperties(property.Value, token);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (JsonElement item in element.EnumerateArray()) RejectDuplicateSourceMapProperties(item, token);
    }

    internal static bool UnsafeSourceMapText(string? value) => value is not null && value.Any(c =>
        char.IsControl(c) || c is '\u061c' or '\u200e' or '\u200f' or >= '\u202a' and <= '\u202e' or >= '\u2066' and <= '\u2069');
}
