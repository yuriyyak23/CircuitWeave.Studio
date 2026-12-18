using System.Text.Json;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.ToolProviders.External;

namespace CircuitWeave.Studio.UIv2.Services;

internal static class SavedRamVariants
{
    private const int MaximumPackages = 24;
    private const int MaximumDirectoryEntries = 256;

    internal static string RuntimeIdentity(CSharpHlsHostReceipt receipt) =>
        string.Join("/", receipt.ProducerIdentitySha256, receipt.ProducerImageSha256,
            receipt.ProducerSourceSnapshotSha256, receipt.SystemRuntimeIdentitySha256, receipt.FirtoolRuntimeIdentitySha256);

    internal static async Task<StudioWorkspaceSession> BindAsync(StudioWorkspaceSession session,
        string ramRecord, CancellationToken token) =>
        await BindPinnedAsync(session, ramRecord, null, token).ConfigureAwait(false);

    internal static async Task<StudioWorkspaceSession> BindPinnedAsync(StudioWorkspaceSession session,
        string ramRecord, string? expectedRecordSha256, CancellationToken token)
    {
        var ram = await CSharpHlsProducerHost.OpenRamVariantAsync(ramRecord, token, expectedRecordSha256).ConfigureAwait(false);
        var catalog = session.DesignCatalog ?? throw new InvalidDataException("Missing RAM design catalog.");
        var receipt = ram.Receipt;
        string runtimeIdentity = RuntimeIdentity(receipt);
        return session with { DesignCatalog = catalog.BindRamCandidate(receipt.ManifestSha256,
            ram.RootId, ram.Result, ram.Architecture, ram.Loop, runtimeIdentity, ram.BirCheckpointSha256, ram.BridgePin, ram.PhysicalPins, ram.RecordSha256) };
    }

    public static async Task<(IReadOnlyList<StudioSavedRamVariant> Entries, string Status)> DiscoverAsync(
        StudioWorkspaceSession current, string directory, Func<string, CancellationToken,
            Task<StudioLoadResult<StudioWorkspaceSession>>> openPublication, CancellationToken token)
    {
        if (current.DesignCatalog is not { DefaultDesign: { } key } catalog ||
            catalog.Find(key) is not { RamArchitecture: not null } baseline)
            return ([], "Open a saved RAM variant to compare against it.");

        string activePackage = Path.GetDirectoryName(Path.GetDirectoryName(current.ProjectPath)!)!;
        var currentBound = await BindPinnedAsync(current,
            Path.Combine(activePackage, "variant.cw-ram"), baseline.RamRecordSha256, token).ConfigureAwait(false);
        if (currentBound.DesignCatalog?.Find(key) is not { } revalidated ||
            baseline.RamPhysicalPins != revalidated.RamPhysicalPins ||
            baseline.RamRetentionLocator?.LocatorSha256() != revalidated.RamRetentionLocator?.LocatorSha256() ||
            baseline.PhysicalVariant is not { } active || revalidated.PhysicalVariant != active ||
            !string.Equals(baseline.RamBirCheckpointSha256, revalidated.RamBirCheckpointSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The current RAM variant changed. Reload it before comparing.");

        directory = Path.GetFullPath(directory);
        if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Choose a local RAM catalog folder without links.");

        List<StudioSavedRamVariant> designs = [new(Path.Combine(activePackage, "variant.cw-ram"), revalidated)];
        int checkedPackages = 0, refused = 0, inspected = 0;
        bool limited = false;
        Dictionary<string, int> incompatible = new(StringComparer.Ordinal);
        foreach (string package in Directory.EnumerateDirectories(directory))
        {
            token.ThrowIfCancellationRequested();
            if (++inspected > MaximumDirectoryEntries || checkedPackages >= MaximumPackages)
            {
                limited = true;
                break;
            }
            string name = Path.GetFileName(package);
            if (!name.StartsWith("ram-", StringComparison.OrdinalIgnoreCase) ||
                name.Length != 68 || !name.Skip(4).All(Uri.IsHexDigit))
                continue;
            string manifest = Path.Combine(package, "publication", "studio.project.json");
            if (string.Equals(manifest, current.ProjectPath, StringComparison.OrdinalIgnoreCase)) continue;
            checkedPackages++;
            try
            {
                if ((File.GetAttributes(package) & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException("Linked RAM package.");
                var load = await openPublication(manifest, token).ConfigureAwait(false);
                if (!load.Success || load.Value is null)
                    throw new InvalidDataException("RAM publication could not be loaded.");
                string record = Path.Combine(package, "variant.cw-ram");
                var bound = await BindAsync(load.Value, record, token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                if (bound.DesignCatalog is not { DefaultDesign: { } foundKey } loaded ||
                    loaded.Find(foundKey) is not { } found)
                    throw new InvalidDataException("RAM package has no admitted default design.");
                if (CompiledDesignCatalog.RamComparisonBlocker(baseline, found) is { } reason)
                {
                    incompatible[reason] = incompatible.GetValueOrDefault(reason) + 1;
                    continue;
                }
                if (found.PhysicalVariant is { } physical &&
                    !designs.Any(item => item.Design.PhysicalVariant == physical))
                    designs.Add(new(record, found));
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
        foreach (var (reason, count) in incompatible)
            status += $" Excluded {count} ({reason}).";
        token.ThrowIfCancellationRequested();
        if (limited) status += " Search limit reached.";
        return (designs.AsReadOnly(), status);
    }
}
