using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Bindings;
using CircuitWeave.Studio.UIv2.Navigation;

namespace CircuitWeave.Studio.UIv2.Services;

internal enum WorkspaceOpenKind { Publication, Solution, Reload }

/// <summary>UI open intent, not a producer request or evidence identity.</summary>
internal sealed record WorkspaceLoadRequest(
    string Candidate, WorkspaceOpenKind Kind = WorkspaceOpenKind.Publication,
    string? ExpectedProjectId = null, bool OpenSources = false, bool OpenHwir = false,
    string? ProducerRequestSha256 = null, byte[]? ProducerReceiptBytes = null,
    CSharpHlsScheduledPublication? Scheduled = null, CSharpHlsPackedRunPins? Packed = null,
    StudioSavedScheduledVariant? ExpectedScheduledVariant = null,
    StudioSavedRamVariant? ExpectedRamVariant = null, string? ExpectedRamRecordSha256 = null,
    PreparedScalarPublication? PreparedScalar = null, StudioWorkspaceSession? ReloadFrom = null,
    string? ReloadNode = null, TrustedLocalWorkspaceDelivery? TrustedLocal = null,
    string? ExpectedManifestSha256 = null, string? ExpectedCSharpHlsRootId = null);

internal sealed record TrustedLocalWorkspaceDelivery(StudioWorkspaceSession Session,
    StudioAppliedRunV2 Publication, Action RevalidateHost)
{
    internal void Check(StudioWorkspaceSession session, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var binding = Publication.Binding;
        if (!ReferenceEquals(session, Session) || binding.AuthorityScope != "Local" ||
            !binding.CommitConfirmed || binding.Generation <= 0 ||
            !string.Equals(session.ProjectManifestSha256, binding.WorkspaceManifestSha256, StringComparison.OrdinalIgnoreCase) ||
            DateTimeOffset.UtcNow >= binding.DeadlineUtc)
            throw new InvalidDataException("The trusted Local publication differs from the held workspace or has expired.");
    }

    internal void ValidateCommit(StudioWorkspaceSession session, CancellationToken token)
    {
        Check(session, token);
        RevalidateHost();
        Check(session, token);
    }
}

internal enum WorkspaceLoadStatus { Prepared, Refused, Cancelled, Superseded }

/// <summary>Prepared is not committed; only the UI owns acceptance.</summary>
internal sealed record WorkspaceLoadResult
{
    private WorkspaceLoadResult(WorkspaceLoadStatus status, PreparedWorkspaceLoad? prepared, string? error,
        string? revalidationPath = null, StudioWorkspaceSession? observedPublication = null)
    {
        Status = status;
        Prepared = prepared;
        Error = error;
        RevalidationPath = revalidationPath;
        ObservedPublication = observedPublication;
    }

    public WorkspaceLoadStatus Status { get; }
    public PreparedWorkspaceLoad? Prepared { get; }
    public string? Error { get; }
    // Set only when an ordinary publication admission was actually attempted
    // and refused (not a solution parse, receipt mismatch or UI projection).
    public string? RevalidationPath { get; }
    // A loader may have observed a different current publication before
    // preparation failed or was cancelled. This is not a prepared/admitted
    // replacement and cannot publish anything; only freshness can change.
    public StudioWorkspaceSession? ObservedPublication { get; }

    internal static WorkspaceLoadResult Ready(PreparedWorkspaceLoad prepared) =>
        new(WorkspaceLoadStatus.Prepared, prepared, null, observedPublication: prepared.Session);
    internal static WorkspaceLoadResult Refused(string error, string? revalidationPath = null,
        StudioWorkspaceSession? observedPublication = null) =>
        new(WorkspaceLoadStatus.Refused, null, error, revalidationPath, observedPublication);
    internal static WorkspaceLoadResult Cancelled(StudioWorkspaceSession? observedPublication = null,
        string? revalidationPath = null) =>
        new(WorkspaceLoadStatus.Cancelled, null, null, revalidationPath, observedPublication);

    internal static bool PublicationBytesDiffer(StudioWorkspaceSession accepted, StudioWorkspaceSession observed)
    {
        if (accepted.ProjectManifestSha256 is { Length: 64 } prior &&
            observed.ProjectManifestSha256 is { Length: 64 } next &&
            !string.Equals(prior, next, StringComparison.OrdinalIgnoreCase))
            return true;
        // An admitted unpinned legacy manifest may stay unchanged while an
        // artifact changes. Compare observed actual identities, not filenames
        // or UI labels alone. No claim is made for absent observations.
        if (accepted.Artifacts.Count != observed.Artifacts.Count) return true;
        Dictionary<string, StudioArtifactInspection> remaining = new Dictionary<string, StudioArtifactInspection>(accepted.Artifacts.Count, StringComparer.Ordinal);
        foreach (StudioArtifactInspection item in accepted.Artifacts)
            if (!remaining.TryAdd(item.Artifact.Id, item)) return true;
        foreach (StudioArtifactInspection item in observed.Artifacts)
            if (!remaining.Remove(item.Artifact.Id, out StudioArtifactInspection? original) ||
                original.Artifact.Kind != item.Artifact.Kind || original.Artifact.RelativePath != item.Artifact.RelativePath ||
                original.ActualSize != item.ActualSize ||
                !string.Equals(original.ActualSha256, item.ActualSha256, StringComparison.OrdinalIgnoreCase))
                return true;
        return remaining.Count != 0;
    }

    // Caller reads exact ticket/accepted identity on the owning UI thread.
    // Supersession wins over cancellation; obsolete completions cannot update UI.
    public WorkspaceLoadResult AtDelivery(bool ownsOperation, CancellationToken token) =>
        !ownsOperation ? new(WorkspaceLoadStatus.Superseded, null, null) :
        token.IsCancellationRequested ? Cancelled(ObservedPublication, RevalidationPath) : this;
}

internal sealed record PreparedWorkspaceLoad(
    StudioWorkspaceSession Session, BindingMatrixSnapshot Bindings,
    StudioSolutionFile? Solution, bool OpenSources, bool OpenHwir, bool OpenOptimization = false,
    string? SelectedNode = null)
{
    // Revision is chosen at commit from the latest accepted document model,
    // not from a render captured before asynchronous admission.
    public DocumentWorkspace CreateDocuments(DocumentWorkspace current)
    {
        DocumentWorkspace next = current.NewSnapshot(Session.Project.ProjectId);
        if (Solution is not null) next = Solution.RestoreTabs(next);
        if (OpenSources) next = next.Open(WorkbenchView.Sources);
        if (OpenHwir) next = next.Open(WorkbenchView.Hwir);
        if (OpenOptimization) next = next.Open(WorkbenchView.Optimization);
        return next;
    }
}

/// <summary>Stateless preparation over the existing admission and read-only binding paths.
/// No Reactor, operation gate, accepted-state write, producer invocation or alternate loader.
/// Delegate seams permit orchestration tests without filesystem/WinUI or fabricated admission.
/// </summary>
internal sealed class WorkspaceLoadCoordinator(
    Func<string, CancellationToken, Task<StudioLoadResult<StudioWorkspaceSession>>> openPublication,
    Func<string, string, ReadOnlyMemory<byte>, CancellationToken, Task<ProducerPublicationLoad>> openProducerPublication,
    Func<StudioWorkspaceSession, CancellationToken, Task<BindingMatrixSnapshot>> readBindings,
    Func<string, CancellationToken, Task<StudioSolutionFile>>? readSolution = null,
    Func<StudioWorkspaceSession, CancellationToken, Task<CSharpHlsScheduledPublication?>>? readScheduledReopen = null,
    Func<StudioWorkspaceSession, string, CancellationToken, Task<StudioWorkspaceSession>>? bindSavedRam = null,
    Func<StudioWorkspaceSession, string, string, CancellationToken, Task<StudioWorkspaceSession>>? bindPinnedRam = null,
    Func<StudioWorkspaceSession, string, string, CancellationToken, Task<StudioWorkspaceSession>>? bindPinnedRamWithoutRetainedComparison = null,
    Func<string, string, CancellationToken, Task<StudioLoadResult<StudioWorkspaceSession>>>? openPinnedPublication = null)
{
    public async Task<WorkspaceLoadResult> PrepareAsync(WorkspaceLoadRequest request,
        DocumentWorkspace reloadDocuments, IEnumerable<string> reloadInputs, CancellationToken token)
    {
        string? ordinaryValidation = null;
        StudioWorkspaceSession? observed = null;
        try
        {
            token.ThrowIfCancellationRequested();
            if (!Enum.IsDefined(request.Kind))
                return WorkspaceLoadResult.Refused("Unsupported workspace open route.");
            if (request.ProducerReceiptBytes is not null || request.ProducerRequestSha256 is not null)
                return WorkspaceLoadResult.Refused("Raw producer receipts cannot authorize publication. Open through the approved scalar host.");
            if (request.Kind == WorkspaceOpenKind.Reload && request.ReloadFrom is null)
                return WorkspaceLoadResult.Refused("Reload requires the accepted publication.");
            if (request.ExpectedManifestSha256 is { } expectedProjectManifest &&
                (request.Kind is not (WorkspaceOpenKind.Publication or WorkspaceOpenKind.Solution) || expectedProjectManifest.Length != 64 ||
                 !expectedProjectManifest.All(char.IsAsciiHexDigit)))
                return WorkspaceLoadResult.Refused("The startup manifest pin is invalid or belongs to a non-publication route.");
            if (request.ExpectedCSharpHlsRootId is { } startupRoot &&
                (request.Kind is not (WorkspaceOpenKind.Publication or WorkspaceOpenKind.Solution) ||
                 request.ExpectedManifestSha256 is null || startupRoot.Length is < 1 or > 256 ||
                 startupRoot.Any(c => char.IsControl(c) || char.IsWhiteSpace(c))))
                return WorkspaceLoadResult.Refused("Explicit startup root requires a pinned publication and a bounded exact root ID.");
            if (request.ReloadFrom is { } prior &&
                (request.Kind != WorkspaceOpenKind.Reload || prior.ProjectPath != request.Candidate ||
                 prior.Project.ProjectId != request.ExpectedProjectId))
                return WorkspaceLoadResult.Refused("Reload requires the accepted project and publication path.");
            int publicationContexts = (request.TrustedLocal is null ? 0 : 1) + (request.PreparedScalar is null ? 0 : 1) + (request.Scheduled is null ? 0 : 1) + (request.Packed is null ? 0 : 1) +
                (request.ProducerReceiptBytes is null ? 0 : 1) + (request.ExpectedScheduledVariant is null ? 0 : 1) +
                (request.ExpectedRamVariant is null ? 0 : 1) + (request.ExpectedRamRecordSha256 is null ? 0 : 1) +
                (request.ExpectedManifestSha256 is null ? 0 : 1);
            bool pinnedReload = request.Kind == WorkspaceOpenKind.Reload && request.ExpectedRamRecordSha256 is not null;
            bool pinnedSolution = request.Kind == WorkspaceOpenKind.Solution && request.ExpectedManifestSha256 is not null;
            if (publicationContexts > 1 || (publicationContexts != 0 && request.Kind != WorkspaceOpenKind.Publication && !pinnedReload && !pinnedSolution))
                return WorkspaceLoadResult.Refused("Conflicting publication admission context.");
            if (request.OpenSources && request.OpenHwir)
                return WorkspaceLoadResult.Refused("Select a single initial workspace view.");
            if (request.ExpectedScheduledVariant is { } expectedScheduled &&
                !string.Equals(Path.GetFullPath(request.Candidate), Path.GetFullPath(expectedScheduled.PublicationPath),
                    StringComparison.OrdinalIgnoreCase))
                return WorkspaceLoadResult.Refused("Choose the scheduled publication from the comparison again.");
            if ((request.ProducerReceiptBytes is null) != (request.ProducerRequestSha256 is null))
                return WorkspaceLoadResult.Refused("Core C# HLS request digest and receipt must be supplied together.");

            StudioSolutionFile? solution = request.Kind switch
            {
                WorkspaceOpenKind.Solution => await (readSolution is null
                    ? Task.Run(() => StudioSolutionFile.Read(request.Candidate), token)
                    : readSolution(request.Candidate, token)).ConfigureAwait(false),
                WorkspaceOpenKind.Reload => StudioSolutionFile.Create(request.Candidate, reloadInputs, reloadDocuments),
                _ => null
            };

            token.ThrowIfCancellationRequested();
            string publication = solution?.Publication ?? request.Candidate;
            string? ramRecord = null;
            if (Path.GetExtension(publication).Equals(".cw-ram", StringComparison.OrdinalIgnoreCase))
            {
                ramRecord = Path.GetFullPath(publication);
                publication = Path.Combine(Path.GetDirectoryName(ramRecord)!, "publication", "studio.project.json");
            }
            string? expectedPin = request.ExpectedRamRecordSha256 ?? request.ExpectedRamVariant?.Design.RamRecordSha256;
            if ((request.ExpectedRamVariant is not null || expectedPin is not null) &&
                (expectedPin is not { Length: 64 } || !expectedPin.All(char.IsAsciiHexDigit)))
                return WorkspaceLoadResult.Refused("The selected RAM variant has no valid record pin. Refresh the comparison.");
            if (pinnedReload && ramRecord is null)
            {
                string? package = Path.GetDirectoryName(Path.GetDirectoryName(Path.GetFullPath(publication)));
                if (package is not null) ramRecord = Path.Combine(package, "variant.cw-ram");
            }
            if (expectedPin is not null && (ramRecord is null || bindPinnedRam is null))
                return WorkspaceLoadResult.Refused("Pinned RAM package admission is unavailable.");
            if (request.ExpectedRamVariant is { } expectedRam &&
                (ramRecord is null || !string.Equals(ramRecord, expectedRam.RecordPath, StringComparison.OrdinalIgnoreCase)))
                return WorkspaceLoadResult.Refused("Choose the RAM package from the comparison again.");
            StudioLoadResult<StudioWorkspaceSession> response;
            if (request.TrustedLocal is { } local)
            {
                local.Check(local.Session, token);
                response = new(local.Session, null);
            }
            else if (request.PreparedScalar is { } scalar)
                response = new(scalar.Consume(publication, token), null);
            else if (request.ProducerReceiptBytes is { } receipt && request.ProducerRequestSha256 is { } digest)
            {
                ProducerPublicationLoad producer = await openProducerPublication(publication, digest, receipt, token).ConfigureAwait(false);
                response = producer.Result;
                observed = producer.ObservedPublication;
            }
            else
            {
                if (request.Scheduled is null) ordinaryValidation = publication;
                string? expectedManifest = request.ExpectedManifestSha256 ?? request.ExpectedRamVariant?.Design.Key.ManifestSha256 ??
                    request.ExpectedScheduledVariant?.Design.Key.ManifestSha256 ?? request.Scheduled?.ManifestSha256 ??
                    request.Packed?.ManifestSha256;
                if (expectedManifest is null)
                    response = await openPublication(publication, token).ConfigureAwait(false);
                else if (openPinnedPublication is null)
                    return WorkspaceLoadResult.Refused("Pinned manifest admission is unavailable.");
                else
                    response = await openPinnedPublication(publication, expectedManifest, token).ConfigureAwait(false);
            }

            if (response.Success) observed = response.Value;
            if (!response.Success || response.Value is null)
                return WorkspaceLoadResult.Refused(response.Error ?? "Publication not accepted", ordinaryValidation, observed);
            token.ThrowIfCancellationRequested();
            if (!string.Equals(Path.GetFullPath(publication), Path.GetFullPath(response.Value.ProjectPath),
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                return WorkspaceLoadResult.Refused("The loader returned a different publication path.", ordinaryValidation, observed);
            ordinaryValidation = null; // later projection failures are not byte revalidation failures
            StudioWorkspaceSession session = request.Scheduled?.Bind(response.Value) ?? response.Value;
            // A plain loader has no producer receipt. Keep the previously admitted
            // one only when the newly inspected publication is byte-identical.
            bool unchanged = request.ReloadFrom is { ProjectManifestSha256: { Length: 64 } priorPin } original &&
                string.Equals(priorPin, session.ProjectManifestSha256, StringComparison.OrdinalIgnoreCase) &&
                !WorkspaceLoadResult.PublicationBytesDiffer(original, session);
            if (request.ReloadFrom is { SelectedCSharpHlsRootId: not null } previous &&
                (!unchanged || !StudioWorkspaceLoader.MatchesAdmission(previous)))
                return WorkspaceLoadResult.Refused(
                    "Selected root publication changed. Open the new publication explicitly.", publication, observed);
            if (request.ReloadFrom is { CSharpHlsProducerReceipt: { } retained })
            {
                if (!unchanged || !string.Equals(retained.ManifestSha256, session.ProjectManifestSha256,
                        StringComparison.OrdinalIgnoreCase))
                    return WorkspaceLoadResult.Refused("Scalar publication changed. Open with a matching producer receipt.",
                        publication, observed);
                session = session with { CSharpHlsProducerReceipt = retained };
            }
            if (ramRecord is not null || session.Artifacts.Any(a => a.Artifact.Id is "ram-allocation" or "ram-loop-bound" or
                "ram-architecture-lineage" or "ram-ranking-lineage"))
            {
                if (request.Scheduled is not null || request.Packed is not null || request.TrustedLocal is not null || request.PreparedScalar is not null || request.ProducerReceiptBytes is not null)
                    return WorkspaceLoadResult.Refused("Conflicting RAM publication context.", observedPublication: observed);
                if (request.ExpectedScheduledVariant is not null || session.Artifacts.Any(a =>
                    a.Artifact.Id == "retained-schedule" && a.Artifact.Kind == StudioArtifactKind.CandidateRunProvenance))
                    return WorkspaceLoadResult.Refused("RAM publication also claims scheduled lineage.", observedPublication: observed);
                string manifestPath = Path.GetFullPath(publication);
                ordinaryValidation = manifestPath;
                string package = Path.GetDirectoryName(Path.GetDirectoryName(manifestPath)!)!;
                ramRecord ??= Path.Combine(package, "variant.cw-ram");
                if (!string.Equals(manifestPath, Path.Combine(Path.GetDirectoryName(ramRecord)!,
                    "publication", "studio.project.json"), StringComparison.OrdinalIgnoreCase))
                    return WorkspaceLoadResult.Refused("RAM publication must be inside its saved variant package.");
                if (expectedPin is { } recordSha)
                {
                    StudioCompiledDesign? previouslyAdmittedRam = request.ExpectedRamVariant?.Design;
                    if (pinnedReload && request.ReloadFrom?.DesignCatalog is { DefaultDesign: { } previousKey } previousCatalog)
                        previouslyAdmittedRam = previousCatalog.Find(previousKey);
                    Func<StudioWorkspaceSession, string, string, CancellationToken, Task<StudioWorkspaceSession>> bind = previouslyAdmittedRam is { PinnedRamComparison: null } && bindPinnedRamWithoutRetainedComparison is not null
                        ? bindPinnedRamWithoutRetainedComparison : bindPinnedRam!;
                    session = await bind(session, ramRecord, recordSha, token).ConfigureAwait(false);
                }
                else if (bindSavedRam is null)
                    return WorkspaceLoadResult.Refused("Saved RAM publication admission is unavailable.", observedPublication: observed);
                else session = await bindSavedRam(session, ramRecord, token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                if (session.DesignCatalog is not { DefaultDesign: { } ramKey } catalog ||
                    catalog.Find(ramKey) is not { RamArchitecture: not null, RamRecordSha256: { } actualPin } ||
                    expectedPin is not null && !string.Equals(actualPin, expectedPin, StringComparison.OrdinalIgnoreCase))
                    return WorkspaceLoadResult.Refused("RAM admission did not bind the selected package pin.",
                        ordinaryValidation, observed);
                ordinaryValidation = null;
            }
            token.ThrowIfCancellationRequested();
            if (request.ExpectedRamVariant is { Design: var expectedDesign } &&
                (session.DesignCatalog?.Find(expectedDesign.Key) is not { } reopened ||
                 expectedDesign.RamPhysicalPins != reopened.RamPhysicalPins ||
                 expectedDesign.RamFoldedParentReportSha256 != reopened.RamFoldedParentReportSha256 ||
                 expectedDesign.RankedReportSha256 != reopened.RankedReportSha256 ||
                 expectedDesign.RankingLineageSha256 != reopened.RankingLineageSha256 ||
                 expectedDesign.PinnedRamComparison?.Rows[0].ConstraintsSha256 != reopened.PinnedRamComparison?.Rows[0].ConstraintsSha256 ||
                 !CSharpHlsVariantPin.SameLocator(expectedDesign.RamRetentionLocator, reopened.RamRetentionLocator) ||
                 expectedDesign.PhysicalVariant is not { } variant || reopened.PhysicalVariant != variant ||
                 !string.Equals(reopened.RamBirCheckpointSha256, expectedDesign.RamBirCheckpointSha256,
                     StringComparison.OrdinalIgnoreCase)))
                return WorkspaceLoadResult.Refused("The saved RAM variant changed. Refresh the comparison.",
                    observedPublication: observed);
            bool hasSchedule = session.Artifacts.Any(artifact => artifact.Artifact.Id == "retained-schedule" &&
                artifact.Artifact.Kind == StudioArtifactKind.CandidateRunProvenance);
            if (hasSchedule && request.Scheduled is null &&
                (request.Packed is not null || request.TrustedLocal is not null || request.PreparedScalar is not null || request.ProducerReceiptBytes is not null ||
                 readScheduledReopen is null))
                return WorkspaceLoadResult.Refused("Scheduled lineage requires a dedicated admission or recovery record.",
                    observedPublication: observed);
            if (ramRecord is null && request.Scheduled is null && request.Packed is null &&
                request.TrustedLocal is null && request.PreparedScalar is null && request.ProducerReceiptBytes is null && readScheduledReopen is not null)
            {
                CSharpHlsScheduledPublication? saved = await readScheduledReopen(session, token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                if (saved is not null)
                {
                    session = saved.Bind(session);
                    if (session.DesignCatalog?.Designs.Any(design => design.Lineage is not null) != true)
                        return WorkspaceLoadResult.Refused("Saved scheduled publication has no bound architecture variant.",
                            observedPublication: observed);
                }
                else if (hasSchedule)
                {
                    return WorkspaceLoadResult.Refused("No trusted local recovery record for this scheduled publication. Open it through an approved Core run.",
                        observedPublication: observed);
                }
            }
            CSharpHlsPackedPublication.ValidateArtifacts(session, request.Packed);
            token.ThrowIfCancellationRequested();
            if (request.ExpectedScheduledVariant is { Design: var requested } &&
                (session.DesignCatalog?.Find(requested.Key) is not { } selected ||
                 requested.PhysicalVariant is not { } scheduledVariant || selected.PhysicalVariant != scheduledVariant))
                return WorkspaceLoadResult.Refused("The saved scheduled variant changed. Refresh the variant list.",
                    observedPublication: observed);
            if (request.ExpectedProjectId is not null &&
                !string.Equals(session.Project.ProjectId, request.ExpectedProjectId, StringComparison.Ordinal))
                return WorkspaceLoadResult.Refused("Project identity changed · accepted snapshot retained.",
                    observedPublication: observed);

            // Commit the physical identity and its verified graph/RTL as one snapshot.
            // A manifest default alone never selects a root.
            string? selectedRoot = request.ReloadFrom?.SelectedCSharpHlsRootId ??
                session.CSharpHlsProducerReceipt?.DefaultRootId;
            if (request.ExpectedCSharpHlsRootId is { } requestedStartupRoot)
            {
                if (selectedRoot is not null && selectedRoot != requestedStartupRoot)
                    return WorkspaceLoadResult.Refused("Startup and producer select different roots.", observedPublication: observed);
                selectedRoot = requestedStartupRoot;
            }
            if (request.ExpectedScheduledVariant is { } savedSelection)
            {
                if (savedSelection.Design.PhysicalVariant?.RootId is not { Length: > 0 } savedRoot ||
                    savedRoot != savedSelection.Design.RootId || selectedRoot is not null && selectedRoot != savedRoot)
                    return WorkspaceLoadResult.Refused("Saved schedule and publication select different roots.",
                        observedPublication: observed);
                selectedRoot = savedRoot;
            }
            if (session.DesignCatalog?.Designs is [{ PhysicalVariant: { } physical }])
            {
                if (selectedRoot is not null && selectedRoot != physical.RootId)
                    return WorkspaceLoadResult.Refused("Producer and physical variant select different roots.",
                        observedPublication: observed);
                selectedRoot = physical.RootId;
            }
            if (selectedRoot is not null)
            {
                StudioLoadResult<StudioWorkspaceSession> selection = await CSharpHlsRootSelection.SelectAsync(session, selectedRoot, token)
                    .ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                if (!selection.Success || selection.Value is null)
                    return WorkspaceLoadResult.Refused(selection.Error ?? "Physical variant root admission failed.",
                        observedPublication: observed);
                session = selection.Value;
            }

            if (session.SelectedCSharpHlsRootId != selectedRoot || !StudioWorkspaceLoader.MatchesAdmission(session))
                return WorkspaceLoadResult.Refused("Prepared view differs from the admitted publication or requested root.",
                    publication, observed);
            BindingMatrixSnapshot bindings = await readBindings(session, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (!string.Equals(bindings.ProjectId, session.Project.ProjectId, StringComparison.Ordinal))
                return WorkspaceLoadResult.Refused("Binding projection belongs to a different project.",
                    observedPublication: observed);

            string? node = null;
            if (unchanged && request.ReloadNode is { } id &&
                request.ReloadFrom?.SelectedCSharpHlsRootId == session.SelectedCSharpHlsRootId)
            {
                foreach (StudioGraphNode candidate in session.Graph.Nodes)
                {
                    token.ThrowIfCancellationRequested();
                    if (candidate.Id != id) continue;
                    if (node is not null) { node = null; break; }
                    node = id;
                }
            }
            return WorkspaceLoadResult.Ready(new(session, bindings, solution, request.OpenSources, request.OpenHwir,
                OpenOptimization: request.ExpectedRamVariant is not null || request.ExpectedScheduledVariant is not null,
                SelectedNode: node));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return WorkspaceLoadResult.Cancelled(observed);
        }
        catch (Exception ex)
        {
            // Cancellation can race an I/O or producer failure. It must never
            // trigger publication revalidation for an abandoned operation.
            if (token.IsCancellationRequested)
                return WorkspaceLoadResult.Cancelled(observed);
            return WorkspaceLoadResult.Refused(ex.GetType().Name + " · " + ex.Message, ordinaryValidation, observed);
        }
    }
}
