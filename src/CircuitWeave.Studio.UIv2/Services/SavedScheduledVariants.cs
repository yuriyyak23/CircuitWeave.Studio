using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.Contracts;
using System.Text.Json;

namespace CircuitWeave.Studio.UIv2.Services;

/// <summary>Finds persisted scheduled variants by reopening each publication through ordinary admission.</summary>
internal static class SavedScheduledVariants
{
    public const int MaximumPublicationPaths = 24;

    public static async Task<IReadOnlyList<StudioSavedScheduledVariant>> DiscoverAsync(
        StudioWorkspaceSession current,
        IReadOnlyList<string> publicationPaths,
        Func<string, CancellationToken, Task<StudioLoadResult<StudioWorkspaceSession>>> openPublication,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(publicationPaths);
        ArgumentNullException.ThrowIfNull(openPublication);
        token.ThrowIfCancellationRequested();

        List<StudioSavedScheduledVariant> entries = [];
        IReadOnlyList<StudioCompiledDesign> currentDesigns = CurrentDesigns(current);
        if (currentDesigns.Count == 0) return [];
        foreach (StudioCompiledDesign design in currentDesigns)
            entries.Add(new(current.ProjectPath, design, true));

        HashSet<string> paths = new(StringComparer.OrdinalIgnoreCase);
        foreach (string candidatePath in publicationPaths)
        {
            token.ThrowIfCancellationRequested();
            if (paths.Count >= MaximumPublicationPaths)
                break;
            if (string.IsNullOrWhiteSpace(candidatePath) || !Path.IsPathFullyQualified(candidatePath))
                continue;
            string path;
            try { path = Path.GetFullPath(candidatePath); }
            catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException) { continue; }
            if (!paths.Add(path) || SamePath(path, current.ProjectPath))
                continue;

            try
            {
                StudioLoadResult<StudioWorkspaceSession> result =
                    await openPublication(path, token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                if (!result.Success || result.Value is null)
                    continue;
                StudioWorkspaceSession loaded = result.Value;
                CSharpHlsScheduledPublication? reopen =
                    await ScheduledPublicationReopenStore.ReadAsync(loaded, token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                if (reopen is null)
                    continue;
                StudioWorkspaceSession bound = reopen.Bind(loaded);
                foreach (StudioCompiledDesign design in CompatibleDesigns(current, bound))
                {
                    if (design.PhysicalVariant is not { } variant ||
                        entries.Any(entry => entry.Design.PhysicalVariant == variant))
                        continue;
                    entries.Add(new(path, design, false));
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or
                ArgumentException or UnauthorizedAccessException or NotSupportedException or
                FormatException or KeyNotFoundException or InvalidOperationException or System.Security.SecurityException)
            {
                // One stale, malformed or refused recent path cannot block other saved candidates.
            }
        }
        token.ThrowIfCancellationRequested();
        return entries.AsReadOnly();
    }

    private static IReadOnlyList<StudioCompiledDesign> CurrentDesigns(StudioWorkspaceSession session)
    {
        CompiledDesignCatalog? catalog = session.DesignCatalog ?? CompiledDesignCatalog.Project(session);
        return catalog?.Designs.Where(design => design.Status == StudioCompiledDesignStatus.CandidateHwirPublished &&
                design.Lineage is not null && design.RootId is not null &&
                design.Hwir is { PinStatus: StudioCatalogArtifactPinStatus.Pinned } &&
                design.PhysicalVariant is not null &&
                !string.IsNullOrEmpty(design.ScheduleSha256))
            .ToArray() ?? [];
    }

    private static IEnumerable<StudioCompiledDesign> CompatibleDesigns(
        StudioWorkspaceSession current, StudioWorkspaceSession candidate)
    {
        CompiledDesignCatalog? currentCatalog = current.DesignCatalog ?? CompiledDesignCatalog.Project(current);
        CompiledDesignCatalog? candidateCatalog = candidate.DesignCatalog ?? CompiledDesignCatalog.Project(candidate);
        if (currentCatalog is null || candidateCatalog is null ||
            string.IsNullOrWhiteSpace(currentCatalog.CoreSnapshotSha256) ||
            !string.Equals(currentCatalog.CoreSnapshotSha256, candidateCatalog.CoreSnapshotSha256,
                StringComparison.OrdinalIgnoreCase))
            yield break;
        foreach (StudioCompiledDesign design in candidateCatalog.Designs)
        {
            if (design.Status != StudioCompiledDesignStatus.CandidateHwirPublished ||
                design.RootId is null || design.Lineage is null ||
                design.Hwir is not { PinStatus: StudioCatalogArtifactPinStatus.Pinned } ||
                design.ProfileId is null || design.PhysicalVariant is null ||
                string.IsNullOrEmpty(design.ScheduleSha256) ||
                string.IsNullOrEmpty(design.ScheduledSnapshotSha256))
                continue;
            StudioCompiledDesign[] matches = currentCatalog.Designs.Where(item =>
                item.Status == StudioCompiledDesignStatus.CandidateHwirPublished &&
                item.Hwir is { PinStatus: StudioCatalogArtifactPinStatus.Pinned } &&
                item.ProfileId == design.ProfileId &&
                item.ScheduledRequestSha256 is { Length: 64 } request && request.All(char.IsAsciiHexDigit) &&
                design.ScheduledRequestSha256 is { Length: 64 } candidate && candidate.All(char.IsAsciiHexDigit) &&
                StudioCompiledDesign.CompareVariants(item, design).SameSemanticBasis &&
                item.ScheduledSnapshotSha256 == design.ScheduledSnapshotSha256 &&
                item.RootId == design.RootId && item.Lineage is not null &&
                item.Lineage.SemanticId == design.Lineage.SemanticId &&
                item.Lineage.BirId == design.Lineage.BirId &&
                !string.IsNullOrWhiteSpace(item.Lineage.ArchitectureId)).ToArray();
            // DesignId is scoped to a publication manifest revision. Cross-publication
            // matching uses the compiler-owned semantic and BIR identities above.
            if (matches.Length != 1)
                continue;
            yield return design;
        }
    }

    private static bool SamePath(string left, string right) =>
        string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(left)),
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(right)),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
}
