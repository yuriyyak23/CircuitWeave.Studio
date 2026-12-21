using System.Security.Cryptography;
using System.Collections.Immutable;
using System.Text.Json;
using CircuitWeave.Studio.Integration;
using Microsoft.Win32.SafeHandles;
using CircuitWeave.Studio.Model.SecureArtifacts;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>One live save attempt. Dispose if delivery becomes stale. Cancellation
/// releases unclaimed handles. Only ReconcileAsync owns handles after the claim.</summary>
public sealed class PendingRamSave : IDisposable
{
    private sealed record Attempt(SafeFileHandle Parent, SafeFileHandle Stage,
        Func<SafeFileHandle, CancellationToken, Task<string>> Complete) : IDisposable
    {
        public void Dispose() { Stage.Dispose(); Parent.Dispose(); }
    }

    private Attempt? pending;
    private readonly CancellationToken original;
    private readonly CancellationTokenRegistration registration;

    internal PendingRamSave(SafeFileHandle parent, SafeFileHandle staging, CancellationToken original,
        Func<SafeFileHandle, CancellationToken, Task<string>> complete)
    {
        this.original = original;
        // Preserve the original file objects across the UI handoff without reopening either path.
        SafeFileHandle owner = PinnedRuntimeLease.DuplicateStageLease(parent);
        SafeFileHandle? stage = null;
        try
        {
            stage = PinnedRuntimeLease.DuplicateStageLease(staging);
            pending = new(owner, stage, complete);
            registration = original.UnsafeRegister(static state => ((PendingRamSave)state!).Release(), this);
        }
        catch
        {
            stage?.Dispose();
            owner.Dispose();
            throw;
        }
    }

    private void Release() => Interlocked.Exchange(ref pending, null)?.Dispose();
    public void Dispose() { registration.Dispose(); Release(); }

    public async Task<string> ReconcileAsync(CancellationToken token)
    {
        using Attempt? attempt = Interlocked.Exchange(ref pending, null);
        registration.Dispose();
        original.ThrowIfCancellationRequested();
        if (attempt is null) throw new InvalidOperationException("RAM save already claimed or closed.");
        using CancellationTokenSource lifetime = CancellationTokenSource.CreateLinkedTokenSource(original, token);
        lifetime.Token.ThrowIfCancellationRequested();
        return await attempt.Complete(attempt.Stage, lifetime.Token).ConfigureAwait(false);
    }
}

public sealed record CSharpHlsSavedRamVariant(string RootId, StudioCSharpHlsTransitionResultV1 Result,
    StudioRamArchitecture Architecture, StudioRamLoopWitness Loop, CSharpHlsHostReceipt Receipt)
{
    public string? RecordSha256 { get; internal init; }
    public string? BirCheckpointSha256 { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public ImmutableArray<string> ValidatedLocalCheckpointSha256s { get; internal init; } = [];
    public string? CaptureSha256 { get; internal init; }
    public CSharpHlsVariantPin? BridgePin { get; internal init; }
    public string PublicationFormat { get; internal init; } = "compilation-v1";
    public StudioRamPhysicalPins? PhysicalPins { get; internal init; }
    public string? RankedReportSha256 { get; internal init; }
    public string? FoldedParentReportSha256 { get; internal init; }
    public string? RankedSummary { get; internal init; }
    public StudioRamVariantComparisonV1? PinnedComparison { get; internal init; }
    public StudioRamCandidateReviewPin? CandidateReviewPin { get; internal init; }
    internal CSharpHlsProducerHost.RetainedRamComparison? RetainedComparison { get; init; }
    internal StudioRetainedRamPortMapping? RetainedPortMapping { get; init; }
    internal bool PortMappingValidated { get; init; }
    public StudioRamPortMapping? PortMapping => PortMappingValidated ? RetainedPortMapping?.Mapping : null;
    public string? PortScheduleSha256 { get; internal init; }
    public string? RetainedComparisonConstraintsSha256 => RetainedComparison?.ApprovedConstraintsSha256;
    internal byte[]? PublishedAllocation { get; init; }
}

public static partial class CSharpHlsProducerHost
{
    private static CSharpHlsRamWritebackInput PrepareFoldedWriteback(RamLineage lineage,
        StudioRamStructuralReport.LoopWitness loop, StudioRamStructuralReport.Variant parent,
        StudioRamFoldedAlternativeV1 alternative, string reportSha256, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (alternative.Disposition != "CandidateOnly" || alternative.CertificateSha256 is null ||
            alternative.LoweredHwirSha256 is null || alternative.MappingSha256 is null ||
            alternative.ParentArchitectureCheckpointSha256 != parent.ArchitectureCheckpointSha256 ||
            alternative.ParentHwirCheckpointSha256 != parent.HwirCheckpointSha256 || alternative.ParentHwirSha256 != parent.HwirSha256)
            throw new InvalidDataException("Folded candidate differs from the verified parent.");
        using JsonDocument architecture = JsonDocument.Parse(lineage.ArchitecturePayload, PartialStageJson);
        JsonElement a = architecture.RootElement.GetProperty("Allocation");
        StudioRamRegisterBank[] banks = JsonSerializer.Deserialize<StudioRamRegisterBank[]>(a.GetProperty("Banks").GetRawText())
            ?? throw new InvalidDataException("Missing folded RAM banks.");
        // The Studio DTO has internal setters for staged fields. Inspect the
        // checkpoint before deserialization can silently drop those witnesses.
        JsonElement rawUnits = a.GetProperty("Units");
        if (rawUnits.GetArrayLength() > 512)
            throw new InvalidDataException("Folded units exceed the full BIR instruction bound.");
        int useCount = 0;
        foreach (var rawUnit in rawUnits.EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            JsonElement rawUses = rawUnit.GetProperty("Uses");
            if (rawUses.GetArrayLength() < 2)
                throw new InvalidDataException("Folded sharing requires at least two uses.");
            foreach (var use in rawUses.EnumerateArray())
            {
                token.ThrowIfCancellationRequested();
                if (++useCount > 1024 ||
                    use.TryGetProperty("IssueOffset", out var offset) && offset.GetInt32() != 0 ||
                    use.TryGetProperty("ReadyAfter", out var ready) && ready.ValueKind != JsonValueKind.Null)
                    throw new InvalidDataException("Folded writeback requires bounded, unstaged issues.");
            }
        }
        StudioRamSharedUnit[] units = JsonSerializer.Deserialize<StudioRamSharedUnit[]>(rawUnits.GetRawText())
            ?? throw new InvalidDataException("Missing folded RAM units.");
        StudioRamControlPhase[] phases = JsonSerializer.Deserialize<StudioRamControlPhase[]>(a.GetProperty("Phases").GetRawText())
            ?? throw new InvalidDataException("Missing folded RAM phases.");
        string? opcode = a.GetProperty("Opcode").GetString();
        string bir = a.GetProperty("BirSha256").GetString() ?? throw new InvalidDataException("Missing folded RAM BIR.");
        if (bir != parent.BirSha256 || (opcode ?? "dedicated") != parent.Selection || units.Any(unit => unit.Timing is not null))
            throw new InvalidDataException("Folded allocation differs from the selected parent.");
        StudioRamAllocation allocation = new StudioRamAllocation(bir, opcode, phases.Select(phase => phase.Phase).ToArray(), banks, units)
            { ControlPhases = phases };
        int header = loop.Phases.Single(phase => phase.Block == loop.Header).Phase;
        int latch = loop.Phases.Single(phase => phase.Block == loop.Latch).Phase;
        ImmutableDictionary<string, string>.Builder images = ImmutableDictionary.CreateBuilder<string, string>(StringComparer.Ordinal);
        ImmutableArray<string> registers = ReadSharedWritebackRegisters(lineage.Artifact, allocation, header, latch, token, images);
        return new(CSharpHlsStopStage.Hwir, alternative.CertificateSha256, true)
        {
            FoldedReportSha256 = reportSha256,
            SharedAllocation = opcode is null ? null : allocation,
            DedicatedAllocation = opcode is null ? allocation : null,
            ParentLatchImages = images.ToImmutable(), ParentHwir = lineage.Artifact,
            HwirSha256 = alternative.LoweredHwirSha256, ApprovedMemoryMappingSha256 = alternative.MappingSha256,
            SharedPhases = (header, latch), SharedRegisters = registers,
            SharedBankImages = ReadSharedWritebackBankImages(lineage.BirPayload, allocation, token),
            FullBirSchedule = true, BirOperations = ReadFullBirOperations(lineage.BirPayload, allocation, header, latch, token),
            HeaderFusionTransfers = ReadHeaderFusionTransfers(lineage.BirPayload, allocation, header, latch, token),
            MemoryMappingAccesses = ReadWritebackMappingAccesses(lineage.BirPayload, allocation, token)
        };
    }

    private const string RamCatalogSchema = "circuitweave.studio.ram-catalog/v1";
    private const string RamCatalogSchemaV2 = "circuitweave.studio.ram-catalog/v2";
    private const string RamCatalogSchemaV3 = "circuitweave.studio.ram-catalog/v3";
    private const string RamCatalogSchemaV4 = "circuitweave.studio.ram-catalog/v4";
    private const string RamCatalogSchemaV5 = "circuitweave.studio.ram-catalog/v5";
    private const string StructuralReportFile = "structural-report.json";
    private const int MaximumStructuralReportBytes = 8 * 1024 * 1024;
    private sealed record RamCatalogRecord(string Schema, CSharpHlsHostReceipt Receipt,
        string? Opcode, string? Checkpoint, byte[] Response)
    {
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public CSharpHlsVariantPin? BridgePin { get; init; }
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public string? PublicationFormat { get; init; }
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public StudioRamPhysicalPins? PhysicalPins { get; init; }
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public RetainedRamComparison? NonRankedComparisonV1 { get; init; }
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public StudioRetainedRamPortMapping? PortMappingV1 { get; init; }
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public RetainedRamStructuralReport? StructuralReportV1 { get; init; }
    }

    public static Task SaveRamVariantAsync(string destination, CSharpHlsProducerRun run,
        ReadOnlyMemory<byte> request, string? checkpoint, CancellationToken token,
        CSharpHlsStageCheckpoint? retainBir = null, bool retainInBridge = false) =>
        SavePinnedRamVariantAsync(destination, run, request, checkpoint, token, retainBir, retainInBridge);

    // Pin the exact catalog bytes across the save -> workspace admission boundary.
    public static Task<string> SavePinnedRamVariantAsync(string destination, CSharpHlsProducerRun run,
        ReadOnlyMemory<byte> request, string? checkpoint, CancellationToken token,
        CSharpHlsStageCheckpoint? retainBir = null, bool retainInBridge = false) =>
        SaveRamCoreAsync(destination, run, request, checkpoint, token, retainBir, retainInBridge, false);

    public static Task<string> SaveRecoverableRamVariantAsync(string destination, CSharpHlsProducerRun run,
        ReadOnlyMemory<byte> request, string? checkpoint, CancellationToken token,
        CSharpHlsStageCheckpoint? retainBir, bool retainInBridge) =>
        SaveRamCoreAsync(destination, run, request, checkpoint, token, retainBir, retainInBridge, true);

    private static async Task<string> SaveRamCoreAsync(string destination, CSharpHlsProducerRun run,
        ReadOnlyMemory<byte> request, string? checkpoint, CancellationToken token,
        CSharpHlsStageCheckpoint? retainBir, bool retainInBridge, bool allowRecovery)
    {
        token.ThrowIfCancellationRequested();
        if (request.Length is < 1 or > MaximumRequestBytes ||
            run.ProducerResponseLength is < 1 or > MaximumOutputBytesPerStream)
            throw new InvalidDataException("RAM package inputs exceed the approved transport bounds.");
        byte[] response = run.CopyProducerResponse();
        if (!run.HostReceipt.MatchesResponse(response))
            throw new InvalidDataException("RAM package response differs from the admitted Host receipt.");
        if (run.RamArchitecture is not { } architecture || run.RamLoop is null)
            throw new InvalidDataException("A saved RAM variant requires allocation and loop evidence.");
        retainBir ??= run.RetainedRamBir;
        checkpoint ??= retainBir?.Sha256;
        bool foldedCatalog = run.RetainedComparison?.Report?.Format is (StudioRamFoldedSearchV1.Format or StudioRamFoldedSearchV1.FormatV2) &&
            run.RetainedPhysicalPlan?.PublicationFormat == "compilation-v1";
        if (foldedCatalog && (retainBir is null || run.RetainedPhysicalPlan is null ||
            run.RankedReport is not null || run.RetainedPortMapping is not null))
            throw new InvalidDataException("Folded catalogs require local retained BIR and an exclusive unranked physical parent.");
        if (foldedCatalog && run.RetainedPhysicalPlan is { } foldedParent &&
            run.RetainedComparison is { Report: { } foldedReport } foldedComparison)
        {
            if (Convert.ToHexStringLower(SHA256.HashData(foldedComparison.ReportBytes.Span)) != foldedReport.Sha256 ||
                foldedParent.Selection is null || run.CandidateReviewPin is not null)
                throw new InvalidDataException("Folded catalog requires an exact unranked parent and report.");
            StudioRamFoldedSearchV1 folded = StudioRamFoldedSearchV1.Read(foldedComparison.ReportBytes, run.HostReceipt.RequestSha256.ToLowerInvariant(),
                architecture.SnapshotSha256.ToLowerInvariant(), foldedParent.BirCheckpointSha256, foldedReport.Intent, 0,
                v2: foldedReport.Format == StudioRamFoldedSearchV1.FormatV2);
            if (folded.IsPartial || folded.Alternatives.SingleOrDefault(row => row.Selection == foldedParent.Selection)?.Disposition != "CandidateOnly")
                throw new InvalidDataException("The selected parent has no folded candidate to retain.");
        }
        destination = SafeToolPaths.RequireCanonicalAbsolute(destination);
        string parent = Path.GetDirectoryName(destination) ?? throw new InvalidDataException("Choose a catalog directory.");
        PrivateWindowsToolStage.VerifyCatalogDirectory(parent);
        using SafeFileHandle parentLease = PinnedRuntimeLease.HoldStageRoot(parent);
        string staging = Path.Combine(parent, ".ram-" + Guid.NewGuid().ToString("N"));
        bool preserveRecovery = false;
        if (Directory.Exists(destination) || File.Exists(destination))
            throw new IOException("Choose a new RAM package destination.");
        using SafeFileHandle stageLease = PrivateWindowsToolStage.CreateCatalogStage(parentLease, staging);
        string? stagedBirSha = retainBir?.Sha256;
        async Task PublishAsync(string expectedRecordSha, SafeFileHandle heldStage, CancellationToken delivery,
            CSharpHlsVariantPin? confirmedPin = null)
        {
            delivery.ThrowIfCancellationRequested();
            PrivateWindowsToolStage.VerifyCatalogDirectory(staging);
            using SafeFileHandle witness = PinnedRuntimeLease.ObserveCatalogMove(staging);
            PinnedRuntimeLease.RequireCatalogDestination(witness, heldStage);
            delivery.ThrowIfCancellationRequested();
            heldStage.Dispose();
            // The one move can commit even when its acknowledgement is lost.
            // Neither cancellation nor a failed read authorizes a second move or rollback.
            preserveRecovery = true;
            Exception? moveFailure = null;
            try { Directory.Move(staging, destination); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                moveFailure = error;
            }

            try
            {
                // Both acknowledged and uncertain moves must install the original directory.
                // Keep it pinned through validation of the record and its referenced files.
                using CancellationTokenSource recovery = new(TimeSpan.FromSeconds(15));
                using SafeFileHandle installed = PinnedRuntimeLease.HoldStageRoot(destination);
                PinnedRuntimeLease.RequireCatalogDestination(witness, installed);
                PrivateWindowsToolStage.VerifyCatalogDirectory(destination);
                string installedPath = Path.Combine(destination, "variant.cw-ram");
                // An ordinary reopen of a bridge-backed package reacquires an HB run.
                // Reconciliation may only inspect the already validated pin and local bytes.
                CSharpHlsSavedRamVariant installedRecord = await ReadRamRecordAsync(installedPath,
                    recovery.Token, expectedRecordSha).ConfigureAwait(false);
                if (installedRecord.BridgePin is null && (installedRecord.PhysicalPins is not null ||
                    stagedBirSha is not null && installedRecord.Architecture.ArchitectureCheckpointSha256 is not null))
                    await ValidateRetainedPlanAsync(installedPath, installedRecord, recovery.Token,
                        readPortScheduleIdentity: installedRecord.PhysicalPins is not null).ConfigureAwait(false);
                else if (stagedBirSha is not null)
                    _ = await ReadMemoryBirCheckpointAsync(RetainedBirPath(installedPath, stagedBirSha),
                        stagedBirSha, recovery.Token, installedRecord.Architecture.RamBirSha256,
                        installedRecord.Result.CoreSnapshotSha256).ConfigureAwait(false);
                await CheckRamRecordAsync(installedPath, expectedRecordSha, recovery.Token).ConfigureAwait(false);
                recovery.Token.ThrowIfCancellationRequested();
                PinnedRuntimeLease.RequireCatalogDestination(witness, installed);
            }
            catch (Exception readError) when (readError is not OutOfMemoryException)
            {
                string retention = confirmedPin is null ? string.Empty :
                    $"HB retention confirmed for {confirmedPin.VariantProjectId} / {confirmedPin.RetentionId}. ";
                throw new CSharpHlsHostException(CSharpHlsHostFailure.CommitUnknown,
                    retention + $"RAM package move unconfirmed. Record SHA-256 {expectedRecordSha}. " +
                    $"Inspect {staging} and {destination}. No package admitted.",
                    moveFailure is null ? readError : new AggregateException(moveFailure, readError))
                    { ConfirmedVariantPin = confirmedPin };
            }
        }

        static async Task WriteNewAsync(string path, ReadOnlyMemory<byte> bytes, CancellationToken cancellation)
        {
            await using FileStream stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                64 * 1024, FileOptions.Asynchronous);
            await stream.WriteAsync(bytes, cancellation).ConfigureAwait(false);
            await stream.FlushAsync(cancellation).ConfigureAwait(false);
        }
        try
        {
            // The caller can still own the request buffer. Hash exactly the private
            // chunks written to staging before any bridge retention or package move.
            token.ThrowIfCancellationRequested();
            await using (FileStream output = new(Path.Combine(staging, "request.json"), FileMode.CreateNew,
                FileAccess.Write, FileShare.None, 64 * 1024, FileOptions.Asynchronous))
            {
                using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                byte[] buffer = new byte[Math.Min(request.Length, 64 * 1024)];
                for (int offset = 0; offset < request.Length; offset += buffer.Length)
                {
                    token.ThrowIfCancellationRequested();
                    int count = Math.Min(buffer.Length, request.Length - offset);
                    request.Slice(offset, count).CopyTo(buffer);
                    hash.AppendData(buffer, 0, count);
                    await output.WriteAsync(buffer.AsMemory(0, count), token).ConfigureAwait(false);
                }
                if (!EqualDigest(Convert.ToHexString(hash.GetHashAndReset()), run.HostReceipt.RequestSha256))
                    throw new InvalidDataException("RAM package request differs from the admitted Host receipt.");
                await output.FlushAsync(token).ConfigureAwait(false);
            }
            string publication = Path.Combine(staging, "publication");
            Directory.CreateDirectory(publication);
            using StudioSecureFileTree sourceTree = CircuitWeave.Studio.Model.SecureArtifacts.StudioSecureFileTree.Open(
                Path.GetDirectoryName(run.PublicationPath)!);
            foreach (CSharpHlsHostOutputFile file in run.HostReceipt.OutputFiles)
            {
                token.ThrowIfCancellationRequested();
                if (!SafeRelative(file.RelativePath)) throw new InvalidDataException("Invalid RAM publication path.");
                string source = Path.Combine(Path.GetDirectoryName(run.PublicationPath)!, file.RelativePath);
                SafeToolPaths.CheckComponentsNoLinks(source, directory: false);
                string target = Path.Combine(publication, file.RelativePath);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                await using FileStream input = sourceTree.OpenRegularRead(file.RelativePath);
                if (input.Length != file.Bytes) throw new InvalidDataException("RAM publication size changed.");
                await using FileStream output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                byte[] buffer = new byte[64 * 1024];
                long remaining = file.Bytes;
                while (remaining > 0)
                {
                    int count = (int)Math.Min(remaining, buffer.Length);
                    await input.ReadExactlyAsync(buffer.AsMemory(0, count), token).ConfigureAwait(false);
                    hash.AppendData(buffer, 0, count);
                    await output.WriteAsync(buffer.AsMemory(0, count), token).ConfigureAwait(false);
                    remaining -= count;
                }
                if (input.ReadByte() != -1) throw new InvalidDataException("RAM publication grew during save.");
                if (!EqualDigest(Convert.ToHexStringLower(hash.GetHashAndReset()), file.Sha256))
                    throw new InvalidDataException("RAM publication bytes changed during save.");
            }
            if (run.RankedReport is { } report)
                await WriteNewAsync(Path.Combine(staging, "ranked-report.json"), report, token).ConfigureAwait(false);
            using JsonDocument responseDoc = JsonDocument.Parse(response, PartialStageJson);
            string publicationFormat = responseDoc.RootElement.GetProperty("schema").GetString() switch
            {
                StudioRankedPublication.Schema => "ram-compilation-v2",
                "circuitweave.ram-compilation-result/v2" => "ram-compilation-v2",
                "circuitweave.csharp-hls-compilation-result/v1" => "compilation-v1",
                _ => throw new InvalidDataException("Unsupported RAM publication result.")
            };
            if (run.RetainedPhysicalPlan is { } selectedPlan && selectedPlan.PublicationFormat != publicationFormat)
                throw new InvalidDataException("Publication differs from the selected physical plan format.");
            if (foldedCatalog && publicationFormat != "compilation-v1")
                throw new InvalidDataException("Folded catalogs require a compilation-v1 parent.");
            StudioRamPhysicalPins? physical = (publicationFormat == "ram-compilation-v2" || foldedCatalog) &&
                run.RetainedPhysicalPlan is { Selection: { } selection } plan
                ? new(selection, plan.Metrics.BirSha256.ToLowerInvariant(), plan.BirCheckpointSha256.ToLowerInvariant(),
                    plan.ArchitectureCheckpointSha256.ToLowerInvariant(), plan.HwirCheckpointSha256.ToLowerInvariant(),
                    plan.Metrics.HwirSha256.ToLowerInvariant()) : null;
            if ((publicationFormat == "ram-compilation-v2" || foldedCatalog) && physical is null)
                throw new InvalidDataException("Staged publication requires the selected physical plan.");
            RetainedRamComparison? retainedComparison = run.RetainedComparison;
            if (retainedComparison is { } comparison && !foldedCatalog)
            {
                if (physical is null || run.RankedReport is not null ||
                    run.TransitionResult is not { RtlSha256: { } emittedRtl } observation)
                    throw new InvalidDataException("A retained non-ranked comparison requires an exclusive staged RTL candidate.");
                StudioRamVariantRowV1 row = StudioRamVariantComparisonReaderV1.ReadPinnedSelection(comparison.Comparison,
                    run.HostReceipt.RequestSha256.ToLowerInvariant(), architecture.SnapshotSha256.ToLowerInvariant(),
                    physical.BirSha256, comparison.ApprovedConstraintsSha256);
                if (row.RtlSha256 is { } expectedRtl && !EqualDigest(expectedRtl, emittedRtl) ||
                    row.ScheduleSha256 is { } expectedSchedule && !EqualDigest(expectedSchedule, observation.ScheduleSha256 ?? ""))
                    throw new InvalidDataException("The staged candidate differs from the retained comparison pins.");
                retainedComparison = comparison with
                {
                    Comparison = comparison.Comparison with
                    {
                        Rows = [row with { RtlSha256 = emittedRtl, ScheduleSha256 = observation.ScheduleSha256 }]
                    }
                };
            }
            StudioRetainedRamPortMapping? portMapping = run.RetainedPortMapping;
            if (portMapping is not null)
            {
                if (physical is null || retainBir is null || run.RankedReport is not null ||
                    portMapping.Mapping.Disposition != "Mapped" || retainedComparison is null ||
                    retainedComparison.ApprovedConstraintsSha256 != portMapping.ParentIntentSha256)
                    throw new InvalidDataException("A retained port mapping requires an exact staged physical selection and BIR.");
                portMapping.ValidateIdentity(run.HostReceipt.RequestSha256.ToLowerInvariant(),
                    architecture.SnapshotSha256.ToLowerInvariant(), physical);
            }
            RetainedRamStructuralReport? structuralReport = retainedComparison?.Report;
            if (structuralReport is not null)
            {
                ReadOnlyMemory<byte> reportBytes = retainedComparison!.ReportBytes;
                if (reportBytes.Length is < 1 or > MaximumStructuralReportBytes)
                    throw new InvalidDataException("Retained RAM structural report exceeds the byte limit.");
                await WriteNewAsync(Path.Combine(staging, StructuralReportFile), reportBytes, token).ConfigureAwait(false);
            }
            RamCatalogRecord record = new RamCatalogRecord(foldedCatalog ? RamCatalogSchemaV5 : structuralReport is not null ? RamCatalogSchemaV4 :
                portMapping is not null ? RamCatalogSchemaV3 :
                retainedComparison is null ? RamCatalogSchema : RamCatalogSchemaV2,
                run.HostReceipt, architecture.SharedOpcode, checkpoint, response)
                { PublicationFormat = publicationFormat, PhysicalPins = physical, NonRankedComparisonV1 = retainedComparison,
                    PortMappingV1 = portMapping, StructuralReportV1 = structuralReport };
            string recordPath = Path.Combine(staging, "variant.cw-ram");
            byte[] metadata = JsonSerializer.SerializeToUtf8Bytes(record);
            string recordSha = Convert.ToHexStringLower(SHA256.HashData(metadata));
            await WriteNewAsync(recordPath, metadata, token).ConfigureAwait(false);
            CSharpHlsSavedRamVariant saved = await ReadRamRecordAsync(recordPath, token, recordSha).ConfigureAwait(false);
            if (retainBir is not null)
            {
                if (saved.BirCheckpointSha256 is not { } pin || !EqualDigest(pin, retainBir.Sha256) ||
                    retainBir.Bytes.Length is < 1 or > 64 * 1024 * 1024)
                    throw new InvalidDataException("The retained BIR checkpoint differs from the saved variant provenance.");
                byte[] frozen = retainBir.Bytes.ToArray();
                if (!EqualDigest(Convert.ToHexStringLower(SHA256.HashData(frozen)), pin) ||
                    !EqualDigest(InspectRamBir(frozen, expectedSemanticSnapshotSha256: saved.Result.CoreSnapshotSha256, token: token)!.BoundarySha256,
                        saved.Architecture.RamBirSha256))
                    throw new InvalidDataException("The retained BIR checkpoint bytes differ from the saved pin.");
                await WriteNewAsync(RetainedBirPath(recordPath, pin), frozen, token).ConfigureAwait(false);
                if (!retainInBridge && saved.Architecture is
                    { ArchitectureCheckpointSha256: { } arch, HwirCheckpointSha256: { } hwir })
                {
                    // Local cache only. Reuse the approved manifests, or validate the direct build's stage store.
                    PhysicalRamSelection? selected = run.RetainedPhysicalPlan;
                    RamLineage? lineage = selected is null
                        ? await ReadRamLineageAsync(Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(run.PublicationPath)!)!, "stages"),
                            pin, arch, hwir, saved.Architecture.HwirSha256, saved.Architecture.SharedOpcode,
                            64 * 1024 * 1024, token, expectedBir: saved.Architecture.RamBirSha256).ConfigureAwait(false)
                        : null;
                    await WriteNewAsync(RetainedBirPath(recordPath, arch),
                        selected?.ArchitectureManifest ?? lineage!.ArchitectureManifest, token).ConfigureAwait(false);
                    await WriteNewAsync(RetainedBirPath(recordPath, hwir),
                        selected?.HwirManifest ?? lineage!.HwirManifest, token).ConfigureAwait(false);
                }
            }
            if (retainInBridge)
            {
                CSharpHlsVariantPin pin;
                IBridgeVariantSession authority = RequireBridge();
                try
                {
                    pin = await WithBridgeAsync(session => ReferenceEquals(session, authority)
                        ? session.Retain(saved, token, deferClaim: allowRecovery)
                        : throw new InvalidOperationException("HB session changed before retention."), token).ConfigureAwait(false);
                }
                catch (BridgeRetentionException error) when (error.Status == BridgeRetentionStatus.CommitUnknown)
                {
                    preserveRecovery = true;
                    PendingRamSave? pending = null;
                    if (allowRecovery && error.ReadOriginalVariant is { } read && !token.IsCancellationRequested)
                    {
                        try
                        {
                            pending = new(parentLease, stageLease, token, async (held, delivery) =>
                            {
                                CSharpHlsVariantPin confirmed;
                                using CancellationTokenSource budget = CancellationTokenSource.CreateLinkedTokenSource(delivery);
                                budget.CancelAfter(TimeSpan.FromSeconds(10));
                                try
                                {
                                    PrivateWindowsToolStage.VerifyCatalogDirectory(staging);
                                    using (SafeFileHandle current = PinnedRuntimeLease.HoldStageRoot(staging))
                                        PinnedRuntimeLease.RequireCatalogDestination(held, current);
                                    await CheckRamRecordAsync(recordPath, recordSha, budget.Token).ConfigureAwait(false);
                                    confirmed = await WithBridgeAsync(session => ReferenceEquals(session, authority)
                                        ? read(budget.Token)
                                        : throw new InvalidOperationException("HB session changed during recovery."),
                                        budget.Token).ConfigureAwait(false);
                                    confirmed.Validate(saved.CaptureSha256, saved.BirCheckpointSha256, saved.Architecture);
                                }
                                catch (Exception failure) when (failure is not OutOfMemoryException)
                                {
                                    throw new BridgeRetentionException(BridgeRetentionStatus.CommitUnknown,
                                        $"Original retention remains unconfirmed. Preserve {staging}.",
                                        new AggregateException(error, failure)) { UncertainAdvance = error.UncertainAdvance };
                                }
                                try
                                {
                                    budget.Token.ThrowIfCancellationRequested();
                                    return await FinishAsync(confirmed, held, delivery).ConfigureAwait(false);
                                }
                                catch (Exception failure) when (failure is not OutOfMemoryException)
                                {
                                    // The move failure already carries the exact HB pin and local publication details.
                                    if (failure is CSharpHlsHostException { ConfirmedVariantPin: not null })
                                        throw;
                                    // No compensating mutation after an uncertain Advance.
                                    CSharpHlsHostFailure outcome = failure is CSharpHlsHostException { Kind: CSharpHlsHostFailure.CommitUnknown }
                                        ? CSharpHlsHostFailure.CommitUnknown
                                        : failure is OperationCanceledException ? CSharpHlsHostFailure.Cancelled
                                        : CSharpHlsHostFailure.PublicationFailed;
                                    throw new CSharpHlsHostException(outcome,
                                        $"HB retention confirmed for {confirmed.VariantProjectId} / {confirmed.RetentionId}. " +
                                        $"RAM delivery incomplete. Inspect {staging} and {destination}.", failure)
                                        { ConfirmedVariantPin = confirmed };
                                }
                            });
                        }
                        catch (Exception failure) when (failure is not OutOfMemoryException)
                        {
                            throw new BridgeRetentionException(error.Status, $"Cannot hold the original stage at {staging}.",
                                new AggregateException(error, failure)) { UncertainAdvance = error.UncertainAdvance };
                        }
                    }
                    throw new BridgeRetentionException(error.Status,
                        $"Retention is unconfirmed. The staged package is available at {staging}.", error)
                    {
                        PendingSave = pending,
                        UncertainAdvance = error.UncertainAdvance
                    };
                }
                async Task<string> FinishAsync(CSharpHlsVariantPin exactPin, SafeFileHandle held, CancellationToken delivery)
                {
                    await CheckRamRecordAsync(recordPath, recordSha, delivery).ConfigureAwait(false);
                    // The save may have returned to UI code. Use only the original
                    // serialized record, never caller-owned arrays across that gap.
                    RamCatalogRecord frozen = DecodeRamRecord(metadata);
                    byte[] pinned = JsonSerializer.SerializeToUtf8Bytes(frozen with { BridgePin = exactPin });
                    if (pinned.Length > 4 * 1024 * 1024)
                        throw new InvalidDataException("Pinned RAM package exceeds the catalog limit.");
                    string digest = Convert.ToHexStringLower(SHA256.HashData(pinned));
                    string replacement = recordPath + ".pending";
                    await WriteNewAsync(replacement, pinned, delivery).ConfigureAwait(false);
                    delivery.ThrowIfCancellationRequested();
                    File.Move(replacement, recordPath, overwrite: true);
                    CSharpHlsSavedRamVariant installed = await ReadRamRecordAsync(recordPath, delivery, digest)
                        .ConfigureAwait(false);
                    _ = await ValidateRetainedPlanAsync(recordPath, installed, delivery,
                        readPortScheduleIdentity: installed.PhysicalPins is not null, expectedAuthority: authority)
                        .ConfigureAwait(false);
                    await CheckRamRecordAsync(recordPath, digest, delivery).ConfigureAwait(false);
                    await PublishAsync(digest, held, delivery, exactPin).ConfigureAwait(false);
                    return digest;
                }
                try { return await FinishAsync(pin, stageLease, token).ConfigureAwait(false); }
                catch (Exception error) when (!preserveRecovery)
                {
                    // Roll back only the unique project created by this save, never a discovered pin.
                    try
                    {
                        await WithBridgeAsync(session =>
                        {
                            if (!ReferenceEquals(session, authority))
                                throw new InvalidOperationException("HB session changed before retention cleanup.");
                            session.Release(saved with { BridgePin = pin }, CancellationToken.None);
                            return true;
                        }, CancellationToken.None).ConfigureAwait(false);
                    }
                    catch (Exception cleanup)
                    {
                        preserveRecovery = true;
                        throw new CSharpHlsHostException(CSharpHlsHostFailure.PublicationFailed,
                            $"Original HB retention confirmed for {pin.VariantProjectId} / {pin.RetentionId}; cleanup unconfirmed. " +
                            $"Inspect the incomplete save at {staging}.",
                            new AggregateException(error, cleanup)) { ConfirmedVariantPin = pin };
                    }
                    throw;
                }
            }
            token.ThrowIfCancellationRequested();
            // Revalidate the actual files after staging, including compilation-v1
            // packages whose checkpoint addresses live in architecture lineage.
            if (physical is not null || retainBir is not null && saved.Architecture.ArchitectureCheckpointSha256 is not null)
                await ValidateRetainedPlanAsync(recordPath, saved, token).ConfigureAwait(false);
            else if (retainBir is not null)
                _ = await ReadMemoryBirCheckpointAsync(RetainedBirPath(recordPath, retainBir.Sha256),
                    retainBir.Sha256, token, saved.Architecture.RamBirSha256, saved.Result.CoreSnapshotSha256).ConfigureAwait(false);
            await CheckRamRecordAsync(recordPath, recordSha, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            await PublishAsync(recordSha, stageLease, token).ConfigureAwait(false);
            return recordSha;
        }
        catch (Exception failure) when (!preserveRecovery)
        {
            PrivateWindowsToolStage.RemoveFailedCatalogStage(staging, stageLease, failure);
            throw;
        }
    }

    private static string RetainedBirPath(string recordPath, string pin)
    {
        if (pin.Length != 64 || !pin.All(Uri.IsHexDigit))
            throw new InvalidDataException("Malformed retained RAM BIR checkpoint digest.");
        return Path.Combine(Path.GetDirectoryName(recordPath)!, pin.ToLowerInvariant() + ".cw-stage");
    }

    private static async Task<CSharpHlsStageCheckpoint> ReadMemoryBirCheckpointAsync(string path, string digest,
        CancellationToken token, string? expectedBir = null, string? expectedSnapshot = null)
    {
        byte[] bytes = await ReadRamCatalogFileAsync(path, 64 * 1024 * 1024, token).ConfigureAwait(false);
        if (!EqualDigest(Convert.ToHexStringLower(SHA256.HashData(bytes)), digest))
            throw new InvalidDataException("Retained RAM BIR bytes differ from their checkpoint pin.");
        RamBirPins inspected = InspectRamBir(bytes, expectedSemanticSnapshotSha256: expectedSnapshot, token: token)!;
        if (expectedBir is not null && !EqualDigest(inspected.BoundarySha256, expectedBir))
            throw new InvalidDataException("Checkpoint belongs to another RAM BIR.");
        token.ThrowIfCancellationRequested();
        return new(digest.ToLowerInvariant(), bytes);
    }

    public static async Task<(ReadOnlyMemory<byte> Request, CSharpHlsStageCheckpoint Checkpoint)?>
        TryReadRetainedRamResumeInputsAsync(string recordPath, CSharpHlsSavedRamVariant variant, CancellationToken token)
    {
        if (variant.BridgePin is not null)
        {
            recordPath = SafeToolPaths.RequireCanonicalAbsolute(recordPath);
            byte[] request = await ReadRamCatalogFileAsync(Path.Combine(Path.GetDirectoryName(recordPath)!, "request.json"),
                MaximumRequestBytes, token).ConfigureAwait(false);
            if (!EqualDigest(Convert.ToHexStringLower(SHA256.HashData(request)), variant.Result.RequestSha256))
                throw new InvalidDataException("Saved request differs from the publication receipt.");
            await CheckRamRecordAsync(recordPath, variant.RecordSha256, token).ConfigureAwait(false);
            CSharpHlsStageCheckpoint authoritative = await ReacquireRamVariantAsync(variant, token).ConfigureAwait(false);
            await CheckRamRecordAsync(recordPath, variant.RecordSha256, token).ConfigureAwait(false);
            return (request, authoritative with
                { SavedRamOrigin = (variant.Result.RequestSha256, variant.Result.CoreSnapshotSha256) });
        }
        if (variant.BirCheckpointSha256 is not { } digest) return null;
        string path = RetainedBirPath(recordPath, digest);
        try { _ = File.GetAttributes(path); }
        catch (FileNotFoundException) { return null; }
        return await ReadRamResumeInputsAsync(recordPath, variant, path, token).ConfigureAwait(false);
    }

    public static async Task<CSharpHlsMemoryBirInput> ResumeSavedPhysicalAsync(string recordPath,
        CSharpHlsSavedRamVariant saved, CSharpHlsStageCheckpoint bir, CancellationToken token)
    {
        CSharpHlsMemoryBirInput input = await ReadSavedPhysicalAsync(recordPath, saved, bir, token).ConfigureAwait(false);
        if (saved.RankedReportSha256 is not { } pin)
        {
            await CheckRamRecordAsync(recordPath, saved.RecordSha256, token).ConfigureAwait(false);
            return input;
        }
        byte[] report = await ReadRankedReportAsync(Path.GetDirectoryName(recordPath)!, token).ConfigureAwait(false);
        if (!EqualDigest(Convert.ToHexStringLower(SHA256.HashData(report)), pin))
            throw new InvalidDataException("Saved ranking changed before exact replay.");
        await CheckRamRecordAsync(recordPath, saved.RecordSha256, token).ConfigureAwait(false);
        return input with { PublishRanking = true, SavedPlan = input.SavedPlan! with
            { RankedReport = report, RankedReportSha256 = pin } };
    }

    /// <summary>Prepare a separate candidate-only writeback stop from an admitted exact physical plan.</summary>
    public static async Task<CSharpHlsMemoryBirInput> ResumeSavedWritebackAsync(string recordPath,
        CSharpHlsSavedRamVariant saved, CSharpHlsStopStage stop, string? approvedCertificateSha256,
        CancellationToken token, bool birBoundSchedule = true)
    {
        if (stop is not (CSharpHlsStopStage.Hwir or CSharpHlsStopStage.Rtl) ||
            approvedCertificateSha256 is not null &&
                (approvedCertificateSha256.Length != 64 || !approvedCertificateSha256.All(char.IsAsciiHexDigitLower)) ||
            saved.Architecture.SharedOpcode is not null || saved.RankedReportSha256 is not null)
            throw new InvalidDataException("Writeback requires a dedicated saved plan, HWIR or RTL stop and a canonical optional replay pin.");
        CSharpHlsMemoryBirInput input = await ReadSavedPhysicalAsync(recordPath, saved, null, token).ConfigureAwait(false);
        await CheckRamRecordAsync(recordPath, saved.RecordSha256, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        return input with { Writeback = new(stop, approvedCertificateSha256, birBoundSchedule) };
    }

    public static bool CanResumeSavedSharedWriteback(CSharpHlsSavedRamVariant saved) =>
        HasSavedRegisterBankWritebackLoop(saved) &&
        IsSharedWritebackSelection(saved.Architecture.SharedOpcode) &&
        saved.Architecture.Allocation.Units.Count > 0 &&
        saved.Architecture.Allocation.Units.All(unit => unit.Timing is null);

    public static bool CanResumeSavedDedicatedFullBirWriteback(CSharpHlsSavedRamVariant saved) =>
        HasSavedRegisterBankWritebackLoop(saved) &&
        saved.Architecture.SharedOpcode is null && saved.Architecture.Allocation.Opcode is null &&
        saved.Architecture.Allocation.Units.Count == 0;

    public static bool CanResumeSavedSharedHeaderFusionWriteback(CSharpHlsSavedRamVariant saved)
    {
        if (!CanResumeSavedSharedWriteback(saved)) return false;
        StudioRamStructuralReport.LoopWitness loop = saved.Loop.Headers[0];
        int header = loop.Phases.Single(phase => phase.Block == loop.Header).Phase;
        return saved.Architecture.Allocation.Units.All(unit => unit.Uses.All(use => use.Phase != header));
    }

    /// <summary>Read the selected folded candidate from the retained, digest-bound report.</summary>
    public static StudioRamFoldedAlternativeV1? TryReadSavedFoldedAlternative(CSharpHlsSavedRamVariant saved)
    {
        if (saved.FoldedParentReportSha256 is not { } reportPin || saved.RetainedComparison is null) return null;
        if (saved.RecordSha256 is null || saved.PhysicalPins is not { } pins ||
            saved.RetainedComparison is not { Report: { Format: StudioRamFoldedSearchV1.Format or StudioRamFoldedSearchV1.FormatV2 } report } retained ||
            report.Sha256 != reportPin ||
            Convert.ToHexStringLower(SHA256.HashData(retained.ReportBytes.Span)) != reportPin ||
            saved.PublicationFormat != "compilation-v1" || saved.CandidateReviewPin is not null ||
            saved.PortMapping is not null || saved.BridgePin is null &&
                (!saved.ValidatedLocalCheckpointSha256s.Contains(pins.BirCheckpointSha256) ||
                 !saved.ValidatedLocalCheckpointSha256s.Contains(pins.ArchitectureCheckpointSha256) ||
                 !saved.ValidatedLocalCheckpointSha256s.Contains(pins.HwirCheckpointSha256)))
            throw new InvalidDataException("Folded replay requires the exact retained parent report and physical checkpoints.");
        StudioRamArchitecture architecture = saved.Architecture;
        StudioRamFoldedSearchV1 folded = StudioRamFoldedSearchV1.Read(retained.ReportBytes, saved.Receipt.RequestSha256.ToLowerInvariant(),
            architecture.SnapshotSha256.ToLowerInvariant(), pins.BirCheckpointSha256, report.Intent, 0,
            v2: report.Format == StudioRamFoldedSearchV1.FormatV2);
        if (folded.IsPartial) throw new InvalidDataException("An interrupted folded search cannot authorize saved replay.");
        StudioRamStructuralReport.Variant parent = folded.Baseline.Lineage.Report.Variants.SingleOrDefault(row => row.Selection == pins.Selection)
            ?? throw new InvalidDataException("The selected folded parent is absent.");
        if (parent.BirSha256 != pins.BirSha256 || parent.BirCheckpointSha256 != pins.BirCheckpointSha256 ||
            parent.ArchitectureCheckpointSha256 != pins.ArchitectureCheckpointSha256 ||
            parent.HwirCheckpointSha256 != pins.HwirCheckpointSha256 || parent.HwirSha256 != pins.HwirSha256)
            throw new InvalidDataException("Folded replay differs from the saved physical parent.");
        StudioRamFoldedAlternativeV1 alternative = folded.Alternatives.Single(row => row.Selection == pins.Selection);
        return alternative.Disposition == "CandidateOnly" ? alternative : null;
    }

    public static async Task<CSharpHlsMemoryBirInput> ResumeSavedFoldedAlternativeAsync(string recordPath,
        CSharpHlsSavedRamVariant saved, CSharpHlsStopStage stop, CancellationToken token)
    {
        if (stop is not (CSharpHlsStopStage.Hwir or CSharpHlsStopStage.Rtl) || saved.RecordSha256 is null)
            throw new InvalidDataException("Folded replay requires a pinned record and HWIR or RTL stop.");
        CSharpHlsSavedRamVariant current = await OpenRamVariantAsync(recordPath, token, saved.RecordSha256).ConfigureAwait(false);
        StudioRamFoldedAlternativeV1 alternative = TryReadSavedFoldedAlternative(current)
            ?? throw new InvalidDataException("The saved parent has no admitted folded candidate.");
        CSharpHlsMemoryBirInput input = await ResumeAllocationWritebackCoreAsync(recordPath, current, stop, alternative.CertificateSha256,
            token, alternative.LoweredHwirSha256, fullBir: true,
            dedicated: current.Architecture.SharedOpcode is null, headerFusion: true, memoryMapping: true,
            approvedMemoryMappingSha256: alternative.MappingSha256,
            sharedFusion: current.Architecture.SharedOpcode is not null).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        return input with { Writeback = input.Writeback! with { FoldedReportSha256 = current.FoldedParentReportSha256 } };
    }

    public static async Task<CSharpHlsMemoryBirInput> ResumeSavedFoldedPublicationAsync(string recordPath,
        CSharpHlsSavedRamVariant saved, CancellationToken token)
    {
        CSharpHlsMemoryBirInput replay = await ResumeSavedFoldedAlternativeAsync(recordPath, saved, CSharpHlsStopStage.Rtl, token).ConfigureAwait(false);
        return replay with { Writeback = replay.Writeback! with { PublishFoldedRtl = true } };
    }

    private static bool HasSavedRegisterBankWritebackLoop(CSharpHlsSavedRamVariant saved) =>
        saved is { RecordSha256: not null, BirCheckpointSha256: not null, RankedReportSha256: null,
            Architecture.ArchitectureCheckpointSha256: not null, Architecture.HwirCheckpointSha256: not null } &&
        saved.Architecture.MemorySchedule is null &&
        saved.Loop.Headers is [var loop] && loop.NestedLoops.IsDefaultOrEmpty &&
        (loop.LatchBindings.IsDefaultOrEmpty || loop.LatchBindings.Length == 1) &&
        loop.Phases.Any(phase => phase.Block == loop.Latch && phase.TrueTarget == loop.Header &&
            phase.FalseTarget is null);

    private static bool IsSharedWritebackSelection(string? selection) =>
        selection is "add" or "sub" or "mul" or "and" or "or" or "xor" or "add,mul" ||
        StudioRamChannelCapacity.Parse(selection) is not null;

    public static Task<CSharpHlsMemoryBirInput> ResumeSavedSharedWritebackAsync(string recordPath,
        CSharpHlsSavedRamVariant saved, CSharpHlsStopStage stop, string? approvedCertificateSha256,
        CancellationToken token) =>
        ResumeSavedSharedWritebackAsync(recordPath, saved, stop, approvedCertificateSha256, token, null);

    public static async Task<CSharpHlsMemoryBirInput> ResumeSavedSharedWritebackAsync(string recordPath,
        CSharpHlsSavedRamVariant saved, CSharpHlsStopStage stop, string? approvedCertificateSha256,
        CancellationToken token, string? approvedHwirSha256) =>
        await ResumeAllocationWritebackCoreAsync(recordPath, saved, stop, approvedCertificateSha256, token,
            approvedHwirSha256, false).ConfigureAwait(false);

    public static Task<CSharpHlsMemoryBirInput> ResumeSavedFullBirWritebackAsync(string recordPath,
        CSharpHlsSavedRamVariant saved, CSharpHlsStopStage stop, string? approvedCertificateSha256,
        CancellationToken token, string? approvedHwirSha256 = null) =>
        ResumeAllocationWritebackCoreAsync(recordPath, saved, stop, approvedCertificateSha256, token, approvedHwirSha256, true);

    public static Task<CSharpHlsMemoryBirInput> ResumeSavedDedicatedFullBirWritebackAsync(string recordPath,
        CSharpHlsSavedRamVariant saved, CSharpHlsStopStage stop, string? approvedCertificateSha256,
        CancellationToken token, string? approvedHwirSha256 = null) =>
        ResumeAllocationWritebackCoreAsync(recordPath, saved, stop, approvedCertificateSha256, token,
            approvedHwirSha256, fullBir: true, dedicated: true);

    public static Task<CSharpHlsMemoryBirInput> ResumeSavedHeaderFusionWritebackAsync(string recordPath,
        CSharpHlsSavedRamVariant saved, CSharpHlsStopStage stop, string? approvedCertificateSha256,
        CancellationToken token, string? approvedHwirSha256 = null) =>
        ResumeAllocationWritebackCoreAsync(recordPath, saved, stop, approvedCertificateSha256, token,
            approvedHwirSha256, fullBir: true, dedicated: true, headerFusion: true);

    public static Task<CSharpHlsMemoryBirInput> ResumeSavedSharedHeaderFusionWritebackAsync(string recordPath,
        CSharpHlsSavedRamVariant saved, CSharpHlsStopStage stop, string? approvedCertificateSha256,
        CancellationToken token, string? approvedHwirSha256 = null) =>
        ResumeAllocationWritebackCoreAsync(recordPath, saved, stop, approvedCertificateSha256, token,
            approvedHwirSha256, fullBir: true, headerFusion: true, sharedFusion: true);

    public static Task<CSharpHlsMemoryBirInput> ResumeSavedSharedHeaderFusionMappingAsync(string recordPath,
        CSharpHlsSavedRamVariant saved, CSharpHlsStopStage stop, string? approvedCertificateSha256,
        CancellationToken token, string? approvedHwirSha256, string? approvedMemoryMappingSha256) =>
        ResumeAllocationWritebackCoreAsync(recordPath, saved, stop, approvedCertificateSha256, token,
            approvedHwirSha256, fullBir: true, headerFusion: true, sharedFusion: true, memoryMapping: true,
            approvedMemoryMappingSha256: approvedMemoryMappingSha256);

    public static Task<CSharpHlsMemoryBirInput> ResumeSavedHeaderFusionMappingAsync(string recordPath,
        CSharpHlsSavedRamVariant saved, CSharpHlsStopStage stop, string? approvedCertificateSha256,
        CancellationToken token, string? approvedHwirSha256 = null) =>
        ResumeSavedHeaderFusionMappingAsync(recordPath, saved, stop, approvedCertificateSha256,
            token, approvedHwirSha256, null);

    public static Task<CSharpHlsMemoryBirInput> ResumeSavedHeaderFusionMappingAsync(string recordPath,
        CSharpHlsSavedRamVariant saved, CSharpHlsStopStage stop, string? approvedCertificateSha256,
        CancellationToken token, string? approvedHwirSha256, string? approvedMemoryMappingSha256) =>
        ResumeAllocationWritebackCoreAsync(recordPath, saved, stop, approvedCertificateSha256, token,
            approvedHwirSha256, fullBir: true, dedicated: true, headerFusion: true, memoryMapping: true,
            approvedMemoryMappingSha256: approvedMemoryMappingSha256);

    private static async Task<CSharpHlsMemoryBirInput> ResumeAllocationWritebackCoreAsync(string recordPath,
        CSharpHlsSavedRamVariant saved, CSharpHlsStopStage stop, string? approvedCertificateSha256,
        CancellationToken token, string? approvedHwirSha256, bool fullBir, bool dedicated = false,
        bool headerFusion = false, bool memoryMapping = false, string? approvedMemoryMappingSha256 = null,
        bool sharedFusion = false)
    {
        bool CanResume(CSharpHlsSavedRamVariant variant) => sharedFusion
            ? CanResumeSavedSharedHeaderFusionWriteback(variant) : dedicated
            ? CanResumeSavedDedicatedFullBirWriteback(variant) : CanResumeSavedSharedWriteback(variant);
        if (!CanResume(saved) || stop is not (CSharpHlsStopStage.Hwir or CSharpHlsStopStage.Rtl) ||
            headerFusion && (stop == CSharpHlsStopStage.Rtl || approvedCertificateSha256 is not null) &&
                (approvedCertificateSha256 is null || approvedHwirSha256 is null) ||
            approvedCertificateSha256 is not null &&
                (approvedCertificateSha256.Length != 64 || !approvedCertificateSha256.All(char.IsAsciiHexDigitLower)) ||
            approvedHwirSha256 is not null && (approvedCertificateSha256 is null ||
                approvedHwirSha256.Length != 64 || !approvedHwirSha256.All(char.IsAsciiHexDigitLower)) ||
            approvedMemoryMappingSha256 is { } mapping && (!memoryMapping || approvedHwirSha256 is null ||
                mapping.Length != 64 || !mapping.All(char.IsAsciiHexDigitLower)))
            throw new InvalidDataException("Writeback requires a pinned saved register-bank plan and a HWIR or RTL stop.");
        CSharpHlsSavedRamVariant current = await ReadRamRecordAsync(recordPath, token, saved.RecordSha256).ConfigureAwait(false);
        if (!CanResume(current))
            throw new InvalidDataException("The saved plan does not support this writeback format.");
        RamLineage? lineage = null;
        CSharpHlsMemoryBirInput input = await ReadSavedPhysicalAsync(recordPath, current, null, token, value => lineage = value).ConfigureAwait(false);
        ValidateCheckpointAllocation(input.PhysicalPlan!.ArchitectureManifest, current.PublishedAllocation, token);
        if (lineage is null) throw new InvalidDataException("Missing verified writeback lineage.");
        StudioRamStructuralReport.LoopWitness loop = current.Loop.Headers.Single();
        int header = loop.Phases.Single(phase => phase.Block == loop.Header).Phase;
        int latch = loop.Phases.Single(phase => phase.Block == loop.Latch).Phase;
        ImmutableDictionary<string, string>.Builder latchImages = ImmutableDictionary.CreateBuilder<string, string>(StringComparer.Ordinal);
        ImmutableArray<string> registers = ReadSharedWritebackRegisters(lineage.Artifact, current.Architecture.Allocation, header, latch,
            token, dedicated || sharedFusion ? latchImages : null);
        ImmutableHashSet<(int Bank, int Phase)> bankImages = ReadSharedWritebackBankImages(lineage.BirPayload, current.Architecture.Allocation, token);
        ImmutableHashSet<(int Phase, int Order)>? operations = fullBir
            ? ReadFullBirOperations(lineage.BirPayload, current.Architecture.Allocation, header, latch, token)
            : null;
        IReadOnlyList<StudioRamWritebackPhiTransfer>? transfers = headerFusion
            ? ReadHeaderFusionTransfers(lineage.BirPayload, current.Architecture.Allocation, header, latch, token)
            : null;
        await CheckRamRecordAsync(recordPath, current.RecordSha256, token).ConfigureAwait(false);
        return input with { Writeback = new(stop, approvedCertificateSha256, true)
            {
                SharedAllocation = dedicated ? null : current.Architecture.Allocation,
                DedicatedAllocation = dedicated ? current.Architecture.Allocation : null,
                ParentLatchImages = dedicated || sharedFusion ? latchImages.ToImmutable() : null,
                ParentHwir = fullBir ? lineage.Artifact : default,
                HwirSha256 = approvedHwirSha256,
                ApprovedMemoryMappingSha256 = approvedMemoryMappingSha256,
                SharedPhases = (header, latch),
                SharedRegisters = registers,
                SharedBankImages = bankImages,
                FullBirSchedule = fullBir, BirOperations = operations, HeaderFusionTransfers = transfers,
                MemoryMappingAccesses = memoryMapping
                    ? ReadWritebackMappingAccesses(lineage.BirPayload, current.Architecture.Allocation, token) : null
            } };
    }

    // Project the exact canonical parent graph using the same ordered bank walk as Core.
    private static ImmutableArray<string> ReadSharedWritebackRegisters(ReadOnlyMemory<byte> artifact,
        StudioRamAllocation allocation, int header, int latch, CancellationToken token,
        ImmutableDictionary<string, string>.Builder? latchImages = null)
    {
        using JsonDocument document = JsonDocument.Parse(artifact, PartialStageJson);
        JsonElement root = document.RootElement;
        if (root.GetProperty("schemaVersion").GetString() != "hwir/v0.1" ||
            root.GetProperty("modules") is not { ValueKind: JsonValueKind.Array } modules ||
            modules.GetArrayLength() != 1 || header == latch)
            throw new InvalidDataException("Shared writeback requires one canonical module and distinct loop phases.");
        JsonElement module = modules[0];
        Dictionary<string, JsonElement> nodes = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (JsonElement node in module.GetProperty("nodes").EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            if (node.GetProperty("id").GetString() is not { Length: > 0 } id || !nodes.TryAdd(id, node))
                throw new InvalidDataException("Ambiguous shared writeback node identity.");
        }
        string pc = $"cw_pc_{latch}";
        if (!nodes.ContainsKey($"cw_edge_{latch}_{header}") ||
            nodes.Keys.Count(id => id.StartsWith($"cw_edge_{latch}_", StringComparison.Ordinal)) != 1 ||
            nodes.Keys.Any(id => id.StartsWith("cw_wb_", StringComparison.Ordinal)) ||
            module.GetProperty("ports").EnumerateArray().Any(port =>
                (port.GetProperty("name").GetString() ?? "").StartsWith("cw_wb_", StringComparison.Ordinal)) ||
            !nodes.TryGetValue(pc, out JsonElement latchControl) || !IsKind(latchControl, "register") ||
            !nodes.TryGetValue($"cw_pc_{header}", out JsonElement headerControl) || !IsKind(headerControl, "register") ||
            latchControl.GetProperty("enable").ValueKind != JsonValueKind.String ||
            !HasResetProfile(latchControl) ||
            !latchControl.TryGetProperty("enablePolicy", out JsonElement policy) ||
            policy.GetString() != "ResetDominatesHold" || !SameControl(latchControl, headerControl))
            throw new InvalidDataException("Incompatible shared writeback controller.");

        ImmutableArray<string>.Builder result = ImmutableArray.CreateBuilder<string>();
        HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (StudioRamRegisterBank bank in allocation.Banks)
        for (int index = 0; index < bank.Elements; index++)
        {
            token.ThrowIfCancellationRequested();
            string id = $"cw_mem_{bank.Ordinal}_{index}";
            if (!seen.Add(id) || !nodes.TryGetValue(id, out JsonElement reg) || !IsKind(reg, "register"))
                throw new InvalidDataException("Incomplete or ambiguous shared writeback register bank.");
            string? next = reg.GetProperty("nextValue").GetString();
            if (next == id) continue;
            if (!SameControl(latchControl, reg) || next is null || !nodes.TryGetValue(next, out JsonElement gate) ||
                !IsKind(gate, "mux") || gate.GetProperty("condition").GetString() != pc ||
                gate.GetProperty("whenFalse").GetString() != id)
                throw new InvalidDataException("Shared writeback requires latch-gated bank writes with common control.");
            result.Add(id);
            latchImages?.Add(id, next);
        }
        if (result.Count == 0) throw new InvalidDataException("No shared latch writes to pipeline.");
        return result.ToImmutable();

        static bool IsKind(JsonElement node, string kind) => node.GetProperty("kind").GetString() == kind;
        static bool HasResetProfile(JsonElement node)
        {
            JsonElement reset = node.GetProperty("reset");
            return reset.ValueKind == JsonValueKind.Object &&
                reset.GetProperty("kind").GetString() == "Synchronous" &&
                reset.GetProperty("polarity").GetString() == "ActiveHigh" &&
                reset.GetProperty("value").GetString() == "0";
        }
        static bool SameControl(JsonElement first, JsonElement second)
        {
            if (first.GetProperty("clock").GetString() != second.GetProperty("clock").GetString() ||
                first.GetProperty("enable").GetString() != second.GetProperty("enable").GetString() ||
                !first.TryGetProperty("enablePolicy", out JsonElement a) ||
                !second.TryGetProperty("enablePolicy", out JsonElement b) || a.GetString() != b.GetString() ||
                second.GetProperty("reset") is not { ValueKind: JsonValueKind.Object } reset ||
                first.GetProperty("reset") is not { ValueKind: JsonValueKind.Object } reference)
                return false;
            // Core permits different reset values while preserving the reset signal and timing.
            foreach (JsonProperty field in reference.EnumerateObject())
                if (field.Name != "value" && (!reset.TryGetProperty(field.Name, out JsonElement value) ||
                    field.Value.GetRawText() != value.GetRawText())) return false;
            return reset.EnumerateObject().Count() == reference.EnumerateObject().Count();
        }
    }

    private static Task<byte[]> ReadRankedReportAsync(string directory, CancellationToken token) =>
        ReadRamCatalogFileAsync(Path.Combine(directory, "ranked-report.json"), 8 * 1024 * 1024, token);

    private static async Task<CSharpHlsMemoryBirInput> ReadSavedPhysicalAsync(string recordPath,
        CSharpHlsSavedRamVariant saved, CSharpHlsStageCheckpoint? bir, CancellationToken token,
        Action<RamLineage>? captureLineage = null, IBridgeVariantSession? expectedAuthority = null)
    {
        token.ThrowIfCancellationRequested();
        StudioRamArchitecture design = saved.Architecture;
        if (saved.BirCheckpointSha256 is not { } pin || bir is not null && !EqualDigest(pin, bir.Sha256) ||
            design.ArchitectureCheckpointSha256 is not { } arch || design.HwirCheckpointSha256 is not { } hwir ||
            EqualDigest(pin, arch) || EqualDigest(pin, hwir) || EqualDigest(arch, hwir))
            throw new InvalidDataException("Exact RAM lineage unavailable. Explicitly select a new BIR allocation or search.");
        string directory = Path.GetDirectoryName(SafeToolPaths.RequireCanonicalAbsolute(recordPath))!;
        Func<string, byte[]>? retained = null;
        if (saved.BridgePin is not null)
        {
            // All three checkpoint reads share the same reacquired HB receipt and run lease.
            (CSharpHlsStageCheckpoint Bir, byte[] Architecture, byte[] Hwir) group = await WithBridgeAsync(session => expectedAuthority is null || ReferenceEquals(session, expectedAuthority)
                ? session.OpenPhysical(saved, token)
                : throw new InvalidOperationException("HB session changed before retention validation."), token).ConfigureAwait(false);
            // Keep the caller's checkpoint for the byte comparison against this reacquired lineage.
            retained = key => key == pin ? group.Bir.Bytes.ToArray() : key == arch ? group.Architecture : group.Hwir;
        }
        RamLineage lineage;
        try
        {
            StudioRamStructuralIdentityRow? identity = saved.RetainedComparison?.StructuralIdentity;
            lineage = await ReadRamLineageAsync(directory, pin, arch, hwir, design.HwirSha256,
                design.SharedOpcode, 64 * 1024 * 1024, token, retained, design.RamBirSha256,
                portMapping: saved.RetainedPortMapping?.Mapping,
                expectedSemanticSnapshot: saved.RetainedPortMapping is null && identity is null ? null : design.SnapshotSha256,
                identity: identity).ConfigureAwait(false);
        }
        catch (FileNotFoundException ex) when (saved.BridgePin is null)
        {
            throw new InvalidDataException("Local cache lacks the exact physical checkpoints. Choose a fresh allocation or search explicitly.", ex);
        }
        token.ThrowIfCancellationRequested();
        // Use the same digest-verified BIR bytes that established both graph
        // prefixes. A supplied checkpoint must agree even if its label matches.
        if (bir is not null && !bir.Bytes.Span.SequenceEqual(lineage.BirManifest) ||
            !EqualDigest(InspectRamBir(lineage.BirManifest, expectedSemanticSnapshotSha256: design.SnapshotSha256, token: token)!.BoundarySha256,
                design.RamBirSha256))
            throw new InvalidDataException("RAM BIR checkpoint bytes differ from the saved lineage.");
        token.ThrowIfCancellationRequested();
        captureLineage?.Invoke(lineage);
        CSharpHlsHostReceipt receipt = saved.Receipt;
        return new(false, new(pin, lineage.BirManifest))
        {
            SharedOpcode = design.SharedOpcode,
            SavedPlan = new(design.RequestSha256, design.SnapshotSha256, pin, arch, hwir,
                design.Metrics, saved.Loop.LogicalMaximumEnabledEdges, saved.Loop.MaximumEnabledEdges,
                receipt.ProducerIdentitySha256, receipt.ProducerImageSha256, receipt.ProducerSourceSnapshotSha256,
                receipt.SystemRuntimeIdentitySha256, receipt.FirtoolRuntimeIdentitySha256,
                receipt.ManifestSha256, lineage.ArchitectureManifest, lineage.HwirManifest)
                { PublicationFormat = saved.PublicationFormat, Selection = saved.PhysicalPins?.Selection,
                    RetainedComparison = saved.RetainedComparison,
                    RetainedPortMapping = saved.RetainedPortMapping,
                    SavedRtlSha256 = design.RtlSha256 }
        };
    }

    private static async Task<byte[]> ReadRamCatalogFileAsync(string path, int limit, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using StudioSecureFileTree tree = CircuitWeave.Studio.Model.SecureArtifacts.StudioSecureFileTree.Open(Path.GetDirectoryName(path)!);
        await using FileStream stream = tree.OpenRegularRead(Path.GetFileName(path));
        long length = stream.Length;
        if (length < 1 || length > limit) throw new InvalidDataException("Invalid RAM catalog file size.");
        byte[] bytes = new byte[checked((int)length)];
        await stream.ReadExactlyAsync(bytes, token).ConfigureAwait(false);
        if (stream.ReadByte() != -1) throw new InvalidDataException("RAM catalog file changed during read.");
        return bytes;
    }

    private static async Task<string?> ValidateRetainedPlanAsync(string path, CSharpHlsSavedRamVariant saved,
        CancellationToken token, bool readPortScheduleIdentity = false, IBridgeVariantSession? expectedAuthority = null)
    {
        CSharpHlsMemoryBirInput exact = await ReadSavedPhysicalAsync(path, saved, null, token,
            expectedAuthority: expectedAuthority).ConfigureAwait(false);
        return ValidateCheckpointAllocation(exact.PhysicalPlan!.ArchitectureManifest, saved.PublishedAllocation,
            token, readPortScheduleIdentity);
    }

    private static async Task CheckRamRecordAsync(string path, string? expected, CancellationToken token)
    {
        byte[] bytes = await ReadRamCatalogFileAsync(path, 4 * 1024 * 1024, token).ConfigureAwait(false);
        if (expected is null || !EqualDigest(Convert.ToHexStringLower(SHA256.HashData(bytes)), expected))
            throw new InvalidDataException("RAM package was replaced during admission. Reopen it explicitly.");
        token.ThrowIfCancellationRequested();
    }

    public static Task<CSharpHlsSavedRamVariant> OpenRamVariantAsync(string path, CancellationToken token) =>
        OpenRamVariantAsync(path, token, null);

    public static async Task<CSharpHlsSavedRamVariant> OpenRamVariantAsync(string path, CancellationToken token,
        string? expectedRecordSha256) =>
        await OpenRamVariantAsync(path, token, expectedRecordSha256, true).ConfigureAwait(false);

    public static async Task<CSharpHlsSavedRamVariant> OpenRamVariantAsync(string path, CancellationToken token,
        string? expectedRecordSha256, bool includeRetainedComparison)
    {
        CSharpHlsSavedRamVariant saved = await ReadRamRecordAsync(path, token, expectedRecordSha256).ConfigureAwait(false);
        string? portSchedule = null;
        ImmutableArray<string> localCheckpoints = [];
        // Earlier packages may have an external BIR only. A present physical
        // cache must be complete, and never substitutes for HB ownership.
        bool LocalEntry(string? pin)
        {
            if (pin is null) return false;
            try { _ = File.GetAttributes(RetainedBirPath(path, pin)); return true; }
            catch (FileNotFoundException) { return false; }
        }
        if (saved.BridgePin is not null || saved.PhysicalPins is not null ||
            LocalEntry(saved.Architecture.ArchitectureCheckpointSha256) ||
            LocalEntry(saved.Architecture.HwirCheckpointSha256))
        {
            portSchedule = await ValidateRetainedPlanAsync(path, saved, token,
                readPortScheduleIdentity: expectedRecordSha256 is not null && saved.PhysicalPins is not null)
                .ConfigureAwait(false);
            if (saved.BridgePin is null)
                localCheckpoints = [saved.BirCheckpointSha256!.ToLowerInvariant(),
                    saved.Architecture.ArchitectureCheckpointSha256!.ToLowerInvariant(),
                    saved.Architecture.HwirCheckpointSha256!.ToLowerInvariant()];
        }
        else if (saved.BirCheckpointSha256 is { } bir && LocalEntry(bir))
        {
            _ = await ReadMemoryBirCheckpointAsync(RetainedBirPath(path, bir), bir, token,
                saved.Architecture.RamBirSha256, saved.Result.CoreSnapshotSha256).ConfigureAwait(false);
            localCheckpoints = [bir.ToLowerInvariant()];
        }
        await CheckRamRecordAsync(path, saved.RecordSha256, token).ConfigureAwait(false);
        return saved with { PublishedAllocation = null, PortMappingValidated = expectedRecordSha256 is not null && saved.RetainedPortMapping is not null,
            PortScheduleSha256 = portSchedule, ValidatedLocalCheckpointSha256s = localCheckpoints,
            RetainedComparison = includeRetainedComparison ? saved.RetainedComparison : null,
            PinnedComparison = includeRetainedComparison || saved.RetainedComparison is null ? saved.PinnedComparison : null };
    }

    private static RamCatalogRecord DecodeRamRecord(byte[] metadata) =>
        JsonSerializer.Deserialize<RamCatalogRecord>(metadata, new JsonSerializerOptions
        {
            MaxDepth = 32, AllowDuplicateProperties = false, RespectRequiredConstructorParameters = true,
            RespectNullableAnnotations = true, UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow
        }) ?? throw new InvalidDataException("Missing RAM catalog record.");

    private static async Task<CSharpHlsSavedRamVariant> ReadRamRecordAsync(string path, CancellationToken token, string? expectedRecordSha256 = null)
    {
        path = SafeToolPaths.RequireCanonicalAbsolute(path);
        string directory = Path.GetDirectoryName(path)!;
        byte[] metadata = await ReadRamCatalogFileAsync(path, 4 * 1024 * 1024, token).ConfigureAwait(false);
        string recordSha = Convert.ToHexStringLower(SHA256.HashData(metadata));
        if (expectedRecordSha256 is not null && !EqualDigest(recordSha, expectedRecordSha256))
            throw new InvalidDataException("RAM package changed since publication. Reopen it explicitly.");
        RamCatalogRecord record = DecodeRamRecord(metadata);
        using (JsonDocument catalogDocument = JsonDocument.Parse(metadata, new JsonDocumentOptions { MaxDepth = 32, AllowDuplicateProperties = false }))
        {
            JsonElement host = catalogDocument.RootElement.GetProperty("Receipt");
            bool hasDelivery = host.TryGetProperty("Delivery", out JsonElement delivery);
            bool recoveredExit = record.Receipt.Schema == RecoveredExitReceiptSchema;
            if (hasDelivery != (record.Receipt.Schema is RecoveredReceiptSchema or PrefixReceiptSchema or RecoveredExitReceiptSchema or StreamReceiptSchema) ||
                hasDelivery && (delivery.ValueKind != JsonValueKind.Object ||
                    delivery.TryGetProperty("StdoutPrefixBytes", out _) != (record.Receipt.Schema == PrefixReceiptSchema || recoveredExit) ||
                    delivery.TryGetProperty("ProcessOutputTruncated", out _) != recoveredExit) ||
                host.TryGetProperty("ResponseSha256", out _))
                throw new InvalidDataException("RAM host receipt has inconsistent delivery fields.");
            if (record.Schema == RamCatalogSchema && catalogDocument.RootElement.TryGetProperty("NonRankedComparisonV1", out _))
                throw new InvalidDataException("Legacy RAM catalog contains a new comparison field.");
            if (record.Schema is not (RamCatalogSchemaV3 or RamCatalogSchemaV4 or RamCatalogSchemaV5) &&
                catalogDocument.RootElement.TryGetProperty("PortMappingV1", out _))
                throw new InvalidDataException("Legacy RAM catalog contains a port mapping field.");
            if (record.Schema is not (RamCatalogSchemaV4 or RamCatalogSchemaV5) && catalogDocument.RootElement.TryGetProperty("StructuralReportV1", out _))
                throw new InvalidDataException("Legacy RAM catalog contains a structural report field.");
        }
        CSharpHlsHostReceipt receipt = record.Receipt;
        if (record.Schema is not (RamCatalogSchema or RamCatalogSchemaV2 or RamCatalogSchemaV3 or RamCatalogSchemaV4 or RamCatalogSchemaV5) ||
            record.Schema == RamCatalogSchemaV2 && record.NonRankedComparisonV1 is null ||
            record.Schema == RamCatalogSchema && record.NonRankedComparisonV1 is not null ||
            record.Schema == RamCatalogSchemaV3 && record.PortMappingV1 is null ||
            (record.Schema is RamCatalogSchemaV4 or RamCatalogSchemaV5) != (record.StructuralReportV1 is not null) ||
            record.StructuralReportV1 is not null && record.NonRankedComparisonV1 is null ||
            !receipt.MatchesResponse(record.Response) ||
            receipt.OutputFiles.Count is < 2 or > MaximumOutputFiles || receipt.OutputFiles.Any(file => file is null) ||
            new[] { receipt.RequestSha256, receipt.ProducerIdentitySha256, receipt.ProducerImageSha256,
                receipt.ProducerSourceSnapshotSha256, receipt.SystemRuntimeIdentitySha256,
                receipt.FirtoolRuntimeIdentitySha256, receipt.FirtoolSha256, receipt.ManifestSha256,
                receipt.StandardErrorSha256, receipt.StandardOutputSha256 }
                .Any(pin => pin is not { Length: 64 } || !pin.All(Uri.IsHexDigit)))
            throw new InvalidDataException("RAM catalog response pins differ.");
        byte[] request = await ReadRamCatalogFileAsync(Path.Combine(directory, "request.json"), MaximumRequestBytes, token)
            .ConfigureAwait(false);
        const string ram = "hwp-bounded-ram-1r1w-v1";
        using JsonDocument requestDoc = JsonDocument.Parse(request, new JsonDocumentOptions { MaxDepth = 32, AllowDuplicateProperties = false });
        JsonElement root = requestDoc.RootElement;
        ValidateLegacyRequestVersion(root);
        if (root.GetProperty("profileId").GetString() != ram ||
            !EqualDigest(Convert.ToHexString(SHA256.HashData(request)), receipt.RequestSha256))
            throw new InvalidDataException("RAM catalog request differs from its pinned input.");
        // The managed reader checks the exact schema against the physical pins below.
        if (record.PublicationFormat is not (null or "compilation-v1" or "ram-compilation-v2"))
            throw new InvalidDataException("Unsupported saved RAM publication format.");
        bool foldedCatalog = record.Schema == RamCatalogSchemaV5;
        if (foldedCatalog && (record.PublicationFormat != "compilation-v1" || record.PhysicalPins is null ||
            record.NonRankedComparisonV1 is null || record.PortMappingV1 is not null ||
            record.StructuralReportV1?.Format is not (StudioRamFoldedSearchV1.Format or StudioRamFoldedSearchV1.FormatV2)) ||
            !foldedCatalog && (record.PublicationFormat == "ram-compilation-v2") != (record.PhysicalPins is not null) ||
            !foldedCatalog && record.StructuralReportV1?.Format is (StudioRamFoldedSearchV1.Format or StudioRamFoldedSearchV1.FormatV2) &&
                record.Schema != RamCatalogSchemaV4)
            throw new InvalidDataException("Saved physical plan pins are missing or unexpected.");
        if (record.PortMappingV1 is { } storedMapping &&
            (record.PhysicalPins is null || record.PublicationFormat != "ram-compilation-v2" ||
             storedMapping.Mapping is not { Disposition: "Mapped" } ||
             record.NonRankedComparisonV1 is { } savedComparison &&
             savedComparison.ApprovedConstraintsSha256 != storedMapping.ParentIntentSha256))
            throw new InvalidDataException("Saved port mapping requires a staged mapped selection with the same approved search intent.");
        if (record.StructuralReportV1 is { } report &&
            (report.Sha256 is not { Length: 64 } || !report.Sha256.All(char.IsAsciiHexDigitLower) ||
             record.PortMappingV1 is { } mapped && report.Sha256 != mapped.ReportSha256))
            throw new InvalidDataException("Invalid retained RAM structural report pin.");
        byte[] companion = root.GetProperty("companion").GetProperty("base64").GetBytesFromBase64();
        using JsonDocument descriptor = JsonDocument.Parse(companion, new JsonDocumentOptions { MaxDepth = 16, AllowDuplicateProperties = false });
        if (record.Response.Length is < 1 or > MaximumOutputBytesPerStream)
            throw new InvalidDataException("RAM response exceeds the host bound.");
        using JsonDocument outer = JsonDocument.Parse(record.Response, PartialStageJson);
        byte[]? rankedBytes = outer.RootElement.GetProperty("schema").ValueEquals(StudioRankedPublication.Schema)
            ? await ReadRankedReportAsync(directory, token).ConfigureAwait(false) : null;
        StudioRankedPublication? ranking = rankedBytes is not null
            ? new StudioRankedPublication(outer.RootElement, rankedBytes) : null;
        if ((record.NonRankedComparisonV1 is not null || record.PortMappingV1 is not null) &&
            (ranking is not null || !foldedCatalog && record.PublicationFormat != "ram-compilation-v2" || record.PhysicalPins is null))
            throw new InvalidDataException("Non-ranked comparison conflicts with the saved publication.");
        byte[] compilation = ranking?.Compilation ?? record.Response;
        using JsonDocument response = ReadManagedCompilationResultResponse(compilation, root, companion, descriptor.RootElement, receipt.RequestSha256,
            receipt.ProducerImageSha256, receipt.ProducerSourceSnapshotSha256, null, ram, foldedCatalog ? null : record.PhysicalPins);
        string publication = Path.Combine(directory, "publication");
        OutputFile[] inventory = await InspectPublicationAsync(publication, token).ConfigureAwait(false);
        if (!inventory.Select(f => new CSharpHlsHostOutputFile(f.RelativePath, f.Bytes, f.Sha256))
            .OrderBy(f => f.RelativePath, StringComparer.Ordinal).SequenceEqual(receipt.OutputFiles.OrderBy(f => f.RelativePath, StringComparer.Ordinal)))
            throw new InvalidDataException("RAM catalog publication inventory changed.");
        OutputFile manifest = inventory.Single(f => f.RelativePath == "studio.project.json");
        if (!EqualDigest(manifest.Sha256, receipt.ManifestSha256))
            throw new InvalidDataException("RAM catalog manifest pin differs.");
        JsonElement result = response.RootElement;
        using JsonDocument publicationDocument = ParseInspectedManifest(inventory);
        string manifestPath = Path.Combine(publication, manifest.RelativePath);
        bool hasStructuralGraph = publicationDocument.RootElement.GetProperty("artifacts").EnumerateArray().Any(artifact =>
            artifact.GetProperty("id").ValueEquals(StudioStructuralGraphCapability.ArtifactId) ||
            artifact.GetProperty("kind").ValueEquals("structuralGraph") ||
            artifact.TryGetProperty("mediaType", out JsonElement media) && media.ValueEquals(StudioStructuralGraphCapability.MediaType));
        if (hasStructuralGraph)
        {
            if (ranking is not null || !result.GetProperty("profileId").ValueEquals("hwp-clocked-transaction-fsm-v1"))
                throw new InvalidDataException("RAM hierarchy requires an unranked transaction publication.");
            await ValidateStructuralGraphModeAsync(manifestPath, inventory, publicationDocument.RootElement,
                StudioStructuralGraphCapability.GraphSchemaV2, false, true, token).ConfigureAwait(false);
        }
        ManagedEvidence checkedEvidence = await ValidateManagedCompilationInventoryAsync(manifestPath,
            manifest, inventory, publicationDocument.RootElement, result, root, descriptor.RootElement, ram, token,
            approvedOpcode: record.Opcode, ranking: ranking, requireCandidateReviewPin: null).ConfigureAwait(false);
        if (record.PhysicalPins is { } physical &&
            (checkedEvidence.Architecture is not { } arch ||
             physical.Selection != (arch.SharedOpcode ?? "dedicated") ||
             !EqualDigest(physical.BirSha256, arch.RamBirSha256) ||
             !EqualDigest(physical.BirCheckpointSha256, record.Checkpoint ?? "") ||
             !EqualDigest(physical.ArchitectureCheckpointSha256, arch.ArchitectureCheckpointSha256 ?? "") ||
             !EqualDigest(physical.HwirCheckpointSha256, arch.HwirCheckpointSha256 ?? "") ||
             !EqualDigest(physical.HwirSha256, arch.HwirSha256)))
            throw new InvalidDataException("Saved staged plan differs from publication checkpoint lineage.");
        if (record.PortMappingV1 is { } mapping)
            mapping.ValidateIdentity(receipt.RequestSha256.ToLowerInvariant(),
                checkedEvidence.Architecture?.SnapshotSha256.ToLowerInvariant() ?? throw new InvalidDataException("Missing RAM snapshot."),
                record.PhysicalPins!);
        using JsonDocument evidence = JsonDocument.Parse(checkedEvidence.Provenance);
        string? checkpoint = evidence.RootElement.TryGetProperty("memoryBirCheckpointSha256", out JsonElement resumed) ? resumed.GetString() : null;
        if (!string.Equals(checkpoint, record.Checkpoint, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("RAM catalog checkpoint provenance differs.");
        StudioCSharpHlsTransitionResultV1 observation = CSharpHlsTransitionResultReader.Read(0, compilation, checkedEvidence.Provenance,
            new(StudioCSharpHlsTransitionProfile.TransactionFsm, receipt.RequestSha256.ToLowerInvariant(),
                result.GetProperty("snapshotSha256").GetString()!.ToLowerInvariant(),
                root.GetProperty("companion").GetProperty("sha256").GetString()!.ToLowerInvariant(),
                receipt.ProducerImageSha256.ToLowerInvariant(), receipt.ProducerSourceSnapshotSha256.ToLowerInvariant(),
                root.GetProperty("captureSha256").GetString()?.ToLowerInvariant(),
                null, null, true)
            { MemoryBirCheckpointSha256 = checkpoint?.ToLowerInvariant(), Physical = foldedCatalog ? null : record.PhysicalPins });
        record.BridgePin?.Validate(root.GetProperty("captureSha256").GetString(), checkpoint,
            checkedEvidence.Architecture ?? throw new InvalidDataException("Missing RAM allocation."));
        StudioRamVariantComparisonV1? comparison = ranking is null ? null : ranking.ProjectPinnedSelection(
            record.PhysicalPins ?? throw new InvalidDataException("Ranked RAM candidate has no physical pins."),
            observation.ScheduleSha256,
            checkedEvidence.RankingLineageSha256 ?? throw new InvalidDataException("Missing checked RAM ranking lineage."));
        RetainedRamComparison? retainedComparison = null;
        if (record.NonRankedComparisonV1 is { } stored)
        {
            StudioRamPhysicalPins pins = record.PhysicalPins!;
            StudioRamArchitecture architecture = checkedEvidence.Architecture ?? throw new InvalidDataException("Missing RAM allocation.");
            StudioRamVariantRowV1 row = StudioRamVariantComparisonReaderV1.ReadPinnedSelection(stored.Comparison, receipt.RequestSha256.ToLowerInvariant(),
                architecture.SnapshotSha256.ToLowerInvariant(), pins.BirSha256.ToLowerInvariant(),
                stored.ApprovedConstraintsSha256);
            if (row.Selection != pins.Selection ||
                !EqualDigest(row.ArchitectureCheckpointSha256, pins.ArchitectureCheckpointSha256) ||
                !EqualDigest(row.HwirCheckpointSha256, pins.HwirCheckpointSha256) ||
                row.HwirSha256 is null || !EqualDigest(row.HwirSha256, observation.HwirSha256) ||
                !EqualDigest(architecture.RamBirSha256, pins.BirSha256) ||
                !EqualDigest(observation.CoreSnapshotSha256, architecture.SnapshotSha256) ||
                row.ScheduleSha256 is { } schedule && !EqualDigest(schedule, observation.ScheduleSha256 ?? "") ||
                row.RtlSha256 is { } rtl && !EqualDigest(rtl, observation.RtlSha256 ?? ""))
                throw new InvalidDataException("Saved RAM comparison differs from the admitted publication lineage.");
            if (record.StructuralReportV1 is { } sourceReport)
            {
                if (sourceReport.Intent.IntentSha256() != stored.ApprovedConstraintsSha256)
                    throw new InvalidDataException("Retained RAM structural report intent differs from the approved pin.");
                byte[] reportBytes = await ReadRamCatalogFileAsync(Path.Combine(directory, StructuralReportFile),
                    MaximumStructuralReportBytes, token).ConfigureAwait(false);
                if (Convert.ToHexStringLower(SHA256.HashData(reportBytes)) != sourceReport.Sha256)
                    throw new InvalidDataException("Retained RAM structural report bytes differ from the catalog pin.");
                StudioRamVariantRowV1 projected = StudioRamVariantComparisonReaderV1.ReprojectPinnedSelection(reportBytes, sourceReport.Format,
                    sourceReport.Intent, pins, receipt.RequestSha256.ToLowerInvariant(), architecture.SnapshotSha256.ToLowerInvariant(),
                    out StudioRamStructuralIdentityRow? identity, out StudioRamPortMapping? reportMapping);
                if (foldedCatalog)
                {
                    StudioRamFoldedSearchV1 folded = StudioRamFoldedSearchV1.Read(reportBytes, receipt.RequestSha256.ToLowerInvariant(),
                        architecture.SnapshotSha256.ToLowerInvariant(), pins.BirCheckpointSha256, sourceReport.Intent, 0,
                        v2: sourceReport.Format == StudioRamFoldedSearchV1.FormatV2);
                    if (folded.IsPartial || folded.Alternatives.SingleOrDefault(alternative => alternative.Selection == pins.Selection)?.Disposition != "CandidateOnly" ||
                        identity is null || identity.ScheduleSha256 is not null || row.ScheduleSha256 is not null ||
                        reportMapping is not { Disposition: "Unmapped", Reason: "NoPortSchedule" } ||
                        record.PortMappingV1 is not null || checkedEvidence.CandidateReviewPin is not null)
                        throw new InvalidDataException("Folded catalog requires an exact unstaged candidate without schedule or review evidence.");
                }
                if (!row.StructuralMetrics.SequenceEqual(projected.StructuralMetrics) ||
                    projected.RtlSha256 is { } reportRtl && !EqualDigest(reportRtl, observation.RtlSha256 ?? ""))
                    throw new InvalidDataException("Saved structural metrics or RTL differ from the pinned RAM report.");
                string? expectedMappingSha256 = reportMapping is { Disposition: "Mapped" }
                    ? StudioRamPortLineage.MappingDigest(reportMapping) : null;
                if (record.PortMappingV1?.MappingSha256 != expectedMappingSha256)
                    throw new InvalidDataException("Saved RAM port mapping differs from the selected row of the pinned report.");
                stored = stored with { Report = sourceReport, ReportBytes = reportBytes, StructuralIdentity = identity };
            }
            if (expectedRecordSha256 is not null)
            {
                retainedComparison = stored;
                comparison = stored.Comparison with { Rows = [row with { ScheduleSha256 = observation.ScheduleSha256,
                    RtlSha256 = observation.RtlSha256 }] };
            }
        }
        StudioRamCandidateReviewPin? candidateReviewPin = ranking is null ? checkedEvidence.CandidateReviewPin :
            ReadRankedCandidateReviewPin(outer.RootElement, result, checkedEvidence);
        if (candidateReviewPin is not null && comparison is not null && record.PhysicalPins is { } reviewPhysical)
            candidateReviewPin = candidateReviewPin.BindComparison(
                StudioRamTargetSubject.FromPinnedComparison(reviewPhysical, comparison));

        return new(result.GetProperty("defaultRootId").GetString()!, observation,
            checkedEvidence.Architecture ?? throw new InvalidDataException("Missing RAM allocation."),
            checkedEvidence.Loop ?? throw new InvalidDataException("Missing RAM loop witness."), receipt)
            { RecordSha256 = recordSha, BirCheckpointSha256 = checkpoint, BridgePin = record.BridgePin,
                FoldedParentReportSha256 = foldedCatalog ? record.StructuralReportV1!.Sha256 : null,
                PublicationFormat = record.PublicationFormat ?? "compilation-v1",
                RankedReportSha256 = ranking is null ? null : outer.RootElement.GetProperty("reportSha256").GetString(),
                RankedSummary = ranking?.DescribeRanking(),
                PinnedComparison = comparison, RetainedComparison = retainedComparison,
                RetainedPortMapping = expectedRecordSha256 is null ? null : record.PortMappingV1,
                PhysicalPins = record.PhysicalPins, PublishedAllocation = checkedEvidence.Allocation,
                CandidateReviewPin = candidateReviewPin,
                CaptureSha256 = root.GetProperty("captureSha256").GetString() };
    }

    // Called only after StudioRankedPublication and the managed inventory, including the
    // ranking lineage and loop/allocation pins, have been validated. The non-ranked
    // compilation wire does not carry the compiler invocation.
    private static StudioRamCandidateReviewPin? ReadRankedCandidateReviewPin(JsonElement envelope,
        JsonElement compilation, ManagedEvidence evidence)
    {
        if (evidence.Allocation is null || evidence.LoopBound is null) return null;
        Guid invocation = envelope.GetProperty("replayInvocation").GetGuid();
        if (invocation == Guid.Empty || invocation == envelope.GetProperty("searchInvocation").GetGuid())
            throw new InvalidDataException("Invalid RAM replay invocation.");
        return ComputeCandidateReviewPin(invocation, compilation, evidence);
    }

    private static StudioRamCandidateReviewPin ReadPublishedCandidateReviewPin(JsonElement wire,
        JsonElement compilation, ManagedEvidence evidence)
    {
        string[] fields = ["schema", "compilerInvocation", "candidateSha256", "requestSha256", "snapshotSha256",
            "hwirSha256", "rtlSha256", "allocationSha256", "loopBoundSha256"];
        if (wire.ValueKind != JsonValueKind.Object || wire.EnumerateObject().Count() != fields.Length ||
            fields.Any(field => !wire.TryGetProperty(field, out _)) ||
            wire.GetProperty("schema").GetString() != "circuitweave.ram-candidate-review-pin/v1" ||
            !Guid.TryParseExact(wire.GetProperty("compilerInvocation").GetString(), "D", out Guid invocation) ||
            invocation == Guid.Empty || wire.GetProperty("compilerInvocation").GetString() != invocation.ToString("D") ||
            evidence.Allocation is null || evidence.LoopBound is null)
            throw new InvalidDataException("Invalid published RAM candidate review pin.");
        static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
        JsonElement physical = compilation.GetProperty("physical");
        if (wire.GetProperty("requestSha256").GetString() != compilation.GetProperty("requestSha256").GetString() ||
            wire.GetProperty("snapshotSha256").GetString() != compilation.GetProperty("snapshotSha256").GetString() ||
            wire.GetProperty("hwirSha256").GetString() != compilation.GetProperty("hwirSha256").GetString() ||
            wire.GetProperty("rtlSha256").GetString() != physical.GetProperty("rtlSha256").GetString() ||
            wire.GetProperty("allocationSha256").GetString() != Hash(evidence.Allocation) ||
            wire.GetProperty("loopBoundSha256").GetString() != Hash(evidence.LoopBound))
            throw new InvalidDataException("Published RAM candidate pin differs from the admitted artifacts.");
        StudioRamCandidateReviewPin computed = ComputeCandidateReviewPin(invocation, compilation, evidence);
        if (wire.GetProperty("candidateSha256").GetString() != computed.CandidateSha256)
            throw new InvalidDataException("Published RAM candidate digest differs from the admitted candidate.");
        return computed;
    }

    private static StudioRamCandidateReviewPin ComputeCandidateReviewPin(Guid invocation, JsonElement compilation,
        ManagedEvidence evidence)
    {
        if (invocation == Guid.Empty || evidence.Allocation is null || evidence.LoopBound is null)
            throw new InvalidDataException("Missing RAM candidate identity.");
        using JsonDocument allocationDocument = JsonDocument.Parse(evidence.Allocation,
            new JsonDocumentOptions { MaxDepth = 32, AllowDuplicateProperties = false });
        using JsonDocument boundDocument = JsonDocument.Parse(evidence.LoopBound,
            new JsonDocumentOptions { MaxDepth = 32, AllowDuplicateProperties = false });
        JsonElement allocation = allocationDocument.RootElement.GetProperty("allocation");
        JsonElement control = boundDocument.RootElement.GetProperty("certificate");
        JsonElement physical = compilation.GetProperty("physical");
        string? hwir = compilation.GetProperty("hwirSha256").GetString();
        string? rtl = physical.GetProperty("rtlSha256").GetString();
        string? request = compilation.GetProperty("requestSha256").GetString();
        string? snapshot = compilation.GetProperty("snapshotSha256").GetString();
        if (new[] { hwir, rtl, request, snapshot }.Any(p => p is not { Length: 64 } || !p.All(char.IsAsciiHexDigitLower)) ||
            control.GetProperty("hwirSha256").GetString() != hwir || control.GetProperty("rtlSha256").GetString() != rtl ||
            control.GetProperty("requestSha256").GetString() != request || control.GetProperty("snapshotSha256").GetString() != snapshot)
            throw new InvalidDataException("RAM candidate review identity differs from the admitted compilation.");

        // Match Core RamEvidenceImport.DigestOpened. The embedded plan and control
        // retain their producer serialization order and omission rules.
        using MemoryStream projection = new MemoryStream();
        using (Utf8JsonWriter writer = new Utf8JsonWriter(projection))
        {
            writer.WriteStartObject();
            writer.WriteString("schema", "circuitweave.ram-evidence-candidate/v1");
            writer.WriteString("compilerInvocation", invocation.ToString("D"));
            writer.WriteString("requestSha256", request);
            writer.WriteString("snapshotSha256", snapshot);
            writer.WriteString("hwirSha256", hwir);
            writer.WriteString("rtlSha256", rtl);
            writer.WritePropertyName("allocation");
            writer.WriteRawValue(allocation.GetRawText());
            writer.WritePropertyName("control");
            writer.WriteRawValue(control.GetRawText());
            writer.WriteEndObject();
        }
        string candidate = Convert.ToHexStringLower(SHA256.HashData(projection.ToArray()));
        string? bir = allocation.GetProperty("birSha256").GetString();
        string selection = allocation.GetProperty("opcode").GetString() ?? "dedicated";
        if (bir is null || bir != physical.GetProperty("birSha256").GetString() ||
            selection != physical.GetProperty("selection").GetString() ||
            hwir != physical.GetProperty("hwirSha256").GetString())
            throw new InvalidDataException("Invalid admitted RAM allocation identity.");
        StudioRamPhysicalPins physicalPins = new StudioRamPhysicalPins(selection, bir,
            physical.GetProperty("birCheckpointSha256").GetString()!,
            physical.GetProperty("architectureCheckpointSha256").GetString()!,
            physical.GetProperty("hwirCheckpointSha256").GetString()!, hwir!);
        return StudioRamCandidateReviewPin.CreateAdmitted(invocation, candidate, request!, snapshot!, physicalPins, rtl!);
    }

    public static async Task<(ReadOnlyMemory<byte> Request, CSharpHlsStageCheckpoint Checkpoint)> ReadRamResumeInputsAsync(
        string recordPath, CSharpHlsSavedRamVariant variant, string checkpointPath, CancellationToken token)
    {
        byte[] request = await ReadRamCatalogFileAsync(Path.Combine(Path.GetDirectoryName(recordPath)!, "request.json"),
            MaximumRequestBytes, token).ConfigureAwait(false);
        if (!EqualDigest(Convert.ToHexStringLower(SHA256.HashData(request)), variant.Result.RequestSha256))
            throw new InvalidDataException("The saved RAM request changed.");
        if (variant.BridgePin is not null)
            throw new InvalidDataException("An authoritative HardwareBridge variant cannot resume from a local file.");
        checkpointPath = SafeToolPaths.RequireCanonicalAbsolute(checkpointPath);
        byte[] bytes = await ReadRamCatalogFileAsync(checkpointPath, 64 * 1024 * 1024, token).ConfigureAwait(false);
        string digest = Convert.ToHexStringLower(SHA256.HashData(bytes));
        if (!Path.GetExtension(checkpointPath).Equals(".cw-stage", StringComparison.OrdinalIgnoreCase) ||
            !EqualDigest(digest, Path.GetFileNameWithoutExtension(checkpointPath)) ||
            variant.BirCheckpointSha256 is { } prior && !EqualDigest(digest, prior))
            throw new InvalidDataException("The checkpoint differs from its filename or saved BIR provenance.");
        if (!EqualDigest(InspectRamBir(bytes, expectedSemanticSnapshotSha256: variant.Result.CoreSnapshotSha256, token: token)!.BoundarySha256,
                variant.Architecture.RamBirSha256))
            throw new InvalidDataException("Checkpoint belongs to a different RAM BIR.");
        await CheckRamRecordAsync(recordPath, variant.RecordSha256, token).ConfigureAwait(false);
        return (request, new(digest, bytes)
            { SavedRamOrigin = (variant.Result.RequestSha256, variant.Result.CoreSnapshotSha256) });
    }
}
