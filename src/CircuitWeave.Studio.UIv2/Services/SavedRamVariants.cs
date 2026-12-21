using System.Text.Json;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.ToolProviders.External;

namespace CircuitWeave.Studio.UIv2.Services;

internal static class SavedRamVariants
{
    private const int MaximumPackages = 24;
    internal const int MaximumChoices = MaximumPackages + 1;
    private const int MaximumDirectoryEntries = 256;

    internal static string RuntimeIdentity(CSharpHlsHostReceipt receipt) =>
        string.Join("/", receipt.ProducerIdentitySha256, receipt.ProducerImageSha256,
            receipt.ProducerSourceSnapshotSha256, receipt.SystemRuntimeIdentitySha256, receipt.FirtoolRuntimeIdentitySha256);

    private static bool SameComparison(StudioRamVariantComparisonV1? current, StudioRamVariantComparisonV1? previous)
    {
        if (current is null || previous is null) return current is null && previous is null;
        if (current.Schema != previous.Schema || current.Status != previous.Status ||
            current.RequestSha256 != previous.RequestSha256 || current.SnapshotSha256 != previous.SnapshotSha256 ||
            current.BirSha256 != previous.BirSha256 || current.TargetMeasurements != previous.TargetMeasurements ||
            current.Rows.Length != previous.Rows.Length) return false;

        for (int index = 0; index < current.Rows.Length; index++)
        {
            StudioRamVariantRowV1 a = current.Rows[index];
            StudioRamVariantRowV1 b = previous.Rows[index];
            if (a.Selection != b.Selection || a.ArchitectureCheckpointSha256 != b.ArchitectureCheckpointSha256 ||
                a.HwirCheckpointSha256 != b.HwirCheckpointSha256 || a.ConstraintsSha256 != b.ConstraintsSha256 ||
                a.HwirSha256 != b.HwirSha256 || a.ScheduleSha256 != b.ScheduleSha256 || a.RtlSha256 != b.RtlSha256 ||
                a.TargetEvidenceId != b.TargetEvidenceId || !a.StructuralMetrics.SequenceEqual(b.StructuralMetrics)) return false;
        }
        return true;
    }

    internal sealed class RevalidationFailure(StudioCompiledDesign design, Exception error)
        : IOException("RAM package revalidation failed · " + error.Message, error)
    {
        internal StudioCompiledDesign Design { get; } = design;
    }

    internal static async Task<CSharpHlsSavedRamVariant> RevalidateAsync(string record,
        StudioCompiledDesign design, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        try
        {
            if (design.RamRecordSha256 is not { Length: 64 } pin || !pin.All(char.IsAsciiHexDigit) ||
                design.RamArchitecture is null || design.PhysicalVariant is null)
                throw new InvalidDataException("The selected RAM design has no valid package identity.");
            CSharpHlsSavedRamVariant saved = await CSharpHlsProducerHost.OpenRamVariantAsync(record, token, pin,
                includeRetainedComparison: design.PinnedRamComparison is not null).ConfigureAwait(false);
            if (!string.Equals(saved.Receipt.ManifestSha256, design.Key.ManifestSha256, StringComparison.OrdinalIgnoreCase) ||
                RuntimeIdentity(saved.Receipt) != design.RamRuntimeIdentity ||
                saved.PhysicalPins != design.RamPhysicalPins ||
                saved.FoldedParentReportSha256 != design.RamFoldedParentReportSha256 ||
                !saved.ValidatedLocalCheckpointSha256s.SequenceEqual(design.RamValidatedLocalCheckpointSha256s) ||
                saved.RankedReportSha256 != design.RankedReportSha256 ||
                !SameComparison(saved.PinnedComparison, design.PinnedRamComparison) ||
                !CSharpHlsVariantPin.SameLocator(saved.BridgePin, design.RamRetentionLocator) ||
                saved.RootId != design.RootId || saved.Architecture.RamBirSha256 != design.RamArchitecture.RamBirSha256 ||
                saved.Architecture.HwirSha256 != design.RamArchitecture.HwirSha256 ||
                saved.Architecture.RtlSha256 != design.RamArchitecture.RtlSha256 ||
                saved.Architecture.ArchitectureCheckpointSha256 != design.RamArchitecture.ArchitectureCheckpointSha256 ||
                saved.Architecture.HwirCheckpointSha256 != design.RamArchitecture.HwirCheckpointSha256 ||
                saved.Architecture.RequestSha256 != design.RamArchitecture.RequestSha256 ||
                saved.Architecture.SnapshotSha256 != design.RamArchitecture.SnapshotSha256 ||
                saved.Result.ScheduleSha256 != design.ScheduleSha256 ||
                design.PortScheduleSha256 is { } portSchedule && saved.PortScheduleSha256 != portSchedule ||
                saved.Result.TransactionCompletion != design.RamCompletion ||
                !string.Equals(saved.BirCheckpointSha256, design.RamBirCheckpointSha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The RAM variant changed. Refresh the comparison.");
            token.ThrowIfCancellationRequested();
            return saved;
        }
        catch (Exception error) when (error is IOException or InvalidDataException or JsonException or
            UnauthorizedAccessException or ArgumentException or KeyNotFoundException or InvalidOperationException or
            FormatException or OverflowException or NotSupportedException or System.Security.SecurityException)
        {
            token.ThrowIfCancellationRequested();
            throw new RevalidationFailure(design, error);
        }
    }

    internal static async Task<StudioWorkspaceSession> BindAsync(StudioWorkspaceSession session,
        string ramRecord, CancellationToken token) =>
        await BindPinnedAsync(session, ramRecord, null, token).ConfigureAwait(false);

    internal static async Task<StudioWorkspaceSession> BindPinnedAsync(StudioWorkspaceSession session,
        string ramRecord, string? expectedRecordSha256, CancellationToken token)
    {
        CSharpHlsSavedRamVariant ram = await CSharpHlsProducerHost.OpenRamVariantAsync(ramRecord, token, expectedRecordSha256).ConfigureAwait(false);
        return Bind(session, ram);
    }

    internal static async Task<StudioWorkspaceSession> BindPinnedWithoutRetainedComparisonAsync(
        StudioWorkspaceSession session, string ramRecord, string expectedRecordSha256, CancellationToken token)
    {
        CSharpHlsSavedRamVariant ram = await CSharpHlsProducerHost.OpenRamVariantAsync(ramRecord, token, expectedRecordSha256,
            includeRetainedComparison: false).ConfigureAwait(false);
        return Bind(session, ram);
    }

    private static StudioWorkspaceSession Bind(StudioWorkspaceSession session, CSharpHlsSavedRamVariant ram)
    {
        CompiledDesignCatalog catalog = session.DesignCatalog ?? throw new InvalidDataException("Missing RAM design catalog.");
        CSharpHlsHostReceipt receipt = ram.Receipt;
        string runtimeIdentity = RuntimeIdentity(receipt);
        return session with { DesignCatalog = catalog.BindRamCandidate(receipt.ManifestSha256,
            ram.RootId, ram.Result, ram.Architecture, ram.Loop, runtimeIdentity, ram.BirCheckpointSha256,
            ram.BridgePin, ram.PhysicalPins, ram.RecordSha256, ram.RankedReportSha256, ram.RankedSummary,
            ram.PinnedComparison, ram.RetainedComparisonConstraintsSha256, ram.PortMapping, ram.PortScheduleSha256,
            ram.ValidatedLocalCheckpointSha256s, ram.FoldedParentReportSha256) };
    }

    public static async Task<(IReadOnlyList<StudioSavedRamVariant> Entries, string Status)> DiscoverAsync(
        StudioWorkspaceSession current, string directory, Func<string, CancellationToken,
            Task<StudioLoadResult<StudioWorkspaceSession>>> openPublication, CancellationToken token)
    {
        if (current.DesignCatalog is not { DefaultDesign: { } key } catalog ||
            catalog.Find(key) is not { RamArchitecture: not null } baseline)
            return ([], "Open a saved RAM variant to compare against it.");

        string activePackage = Path.GetDirectoryName(Path.GetDirectoryName(current.ProjectPath)!)!;
        string activeRecord = Path.Combine(activePackage, "variant.cw-ram");
        CSharpHlsSavedRamVariant saved = await RevalidateAsync(activeRecord, baseline, token).ConfigureAwait(false);
        StudioCompiledDesign revalidated;
        try
        {
            revalidated = Bind(current, saved).DesignCatalog?.Find(key) ??
                throw new InvalidDataException("Missing RAM design after revalidation.");
            if (revalidated.PhysicalVariant != baseline.PhysicalVariant)
                throw new InvalidDataException("RAM physical identity changed.");
        }
        catch (InvalidDataException error)
        {
            token.ThrowIfCancellationRequested();
            throw new RevalidationFailure(baseline, error);
        }
        directory = Path.GetFullPath(directory);
        if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Choose a local RAM catalog folder without links.");

        List<StudioSavedRamVariant> designs = [new(activeRecord, revalidated)];
        int checkedPackages = 0, refused = 0, inspected = 0;
        Dictionary<BridgeRetentionStatus, int> bridgeRefusals = [];
        bool limited = false;
        Dictionary<string, int> incompatible = new(StringComparer.Ordinal);
        // Bound enumeration itself as well as validated package count. A catalog
        // with millions of unrelated children must not force a full scan.
        foreach (string package in Directory.EnumerateFileSystemEntries(directory))
        {
            token.ThrowIfCancellationRequested();
            if (++inspected > MaximumDirectoryEntries || checkedPackages >= MaximumPackages)
            {
                limited = true;
                break;
            }
            string name = Path.GetFileName(package);
            if (!name.StartsWith("ram-", StringComparison.OrdinalIgnoreCase) ||
                name.Length != 68 || !name.Skip(4).All(Uri.IsHexDigit) || !Directory.Exists(package))
                continue;
            string manifest = Path.Combine(package, "publication", "studio.project.json");
            if (string.Equals(manifest, current.ProjectPath, StringComparison.OrdinalIgnoreCase)) continue;
            checkedPackages++;
            try
            {
                if ((File.GetAttributes(package) & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException("Linked RAM package.");
                StudioLoadResult<StudioWorkspaceSession> load = await openPublication(manifest, token).ConfigureAwait(false);
                if (!load.Success || load.Value is null)
                    throw new InvalidDataException("RAM publication could not be loaded.");
                string record = Path.Combine(package, "variant.cw-ram");
                StudioWorkspaceSession bound = await BindAsync(load.Value, record, token).ConfigureAwait(false);
                if (!string.Equals(name[4..], bound.DesignCatalog?.ManifestSha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("RAM package directory differs from the publication identity.");
                token.ThrowIfCancellationRequested();
                if (bound.DesignCatalog is not { DefaultDesign: { } foundKey } loaded ||
                    loaded.Find(foundKey) is not { } found)
                    throw new InvalidDataException("RAM package has no admitted default design.");
                if (CompiledDesignCatalog.RamComparisonBlocker(revalidated, found) is { } reason)
                {
                    incompatible[reason] = incompatible.GetValueOrDefault(reason) + 1;
                    continue;
                }
                if (found.PhysicalVariant is { } physical &&
                    !designs.Any(item => item.Design.PhysicalVariant == physical))
                    designs.Add(new(record, found));
            }
            catch (BridgeRetentionException error)
            {
                token.ThrowIfCancellationRequested();
                bridgeRefusals[error.Status] = bridgeRefusals.GetValueOrDefault(error.Status) + 1;
            }
            catch (Exception error) when (error is IOException or InvalidDataException or JsonException or
                UnauthorizedAccessException or ArgumentException or KeyNotFoundException or InvalidOperationException or
                FormatException or OverflowException or NotSupportedException or System.Security.SecurityException)
            {
                refused++;
            }
        }
        string status = designs.Count == 1 ? "No other compatible RAM variants found." :
            $"{designs.Count} compatible RAM variants, including the current design.";
        if (refused > 0) status += $" Unreadable or refused packages: {refused}.";
        foreach ((string? reason, int count) in incompatible)
            status += $" Excluded {count} ({reason}).";
        foreach ((BridgeRetentionStatus reason, int count) in bridgeRefusals)
            status += $" HardwareBridge {reason} · {count} excluded.";
        token.ThrowIfCancellationRequested();
        if (limited) status += " Search limit reached.";
        return (designs.AsReadOnly(), status);
    }
}
