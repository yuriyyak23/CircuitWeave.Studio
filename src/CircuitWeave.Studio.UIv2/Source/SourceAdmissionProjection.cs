using CircuitWeave.Studio.Integration;

namespace CircuitWeave.Studio.UIv2.Source;

internal sealed record SourceAdmissionRow(string Label, string Value);

/// <summary>Projects only bounded fields already admitted by StudioWorkspaceLoader.</summary>
internal static class SourceAdmissionProjection
{
    internal static IReadOnlyList<SourceAdmissionRow> Build(
        StudioSourceInventory? inventory, bool stale)
    {
        if (inventory is null)
            return Array.AsReadOnly(new[]
            {
                new SourceAdmissionRow("Snapshot state", stale ? "Stale accepted snapshot" : "No accepted source inventory"),
                new SourceAdmissionRow("Inventory disposition", "Not published"),
                new SourceAdmissionRow("Captured source identities", "Not published"),
                new SourceAdmissionRow("Roslyn/Csc admission", "Not established"),
                new SourceAdmissionRow("Source reachability", "Not established")
            });

        if (inventory.IsLocalDraft)
            return Array.AsReadOnly(new[] {
                new SourceAdmissionRow("Snapshot state", stale ? "Stale local draft" : "Local draft · unqualified"),
                new SourceAdmissionRow("Captured source identities", inventory.CapturedSourceFiles?.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "Not available"),
                new SourceAdmissionRow("Roslyn/Csc admission", "Not established · MSBuild and compiler were not run"),
                new SourceAdmissionRow("Source reachability", "Not established · package references and dependencies may be incomplete")
            });

        int symbols = inventory.Symbols.Count;
        int stageRows = inventory.Symbols.Count(symbol => symbol.ProducerStageStatus is not null);
        int blockingReasons = inventory.Symbols.Count(symbol =>
            !string.IsNullOrWhiteSpace(symbol.BlockingReason) ||
            (symbol.Members?.Any(member => !string.IsNullOrWhiteSpace(member.BlockingReason)) ?? false));
        int generatedFiles = inventory.GeneratedSourceFiles?.Count ?? 0;
        string generation = generatedFiles == 0
            ? "Not published"
            : generatedFiles.ToString(System.Globalization.CultureInfo.InvariantCulture) +
                " file(s) · " + (inventory.GeneratedSourceProvenance?.Status == "opt-in-unqualified"
                    ? "opt-in-unqualified" : "provenance unavailable");
        string imports = inventory.ProducerCheckedImports is int importCount
            ? importCount.ToString(System.Globalization.CultureInfo.InvariantCulture) + " import(s) · " +
                (inventory.ProducerCheckedImportProjects?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "project count unavailable") +
                " project(s) · " +
                (inventory.ProducerImportFileOccurrences?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "occurrence count unavailable") +
                " file occurrence(s) · producer-reported"
            : "Not published";
        string capture = inventory.ProducerCheckedFiles is int checkedFiles
            ? checkedFiles.ToString(System.Globalization.CultureInfo.InvariantCulture) +
                " listed input(s) · producer-reported match, unqualified"
            : "Not published";
        string reachability = inventory.SourceReachability is { ProducerCheckedEdges: true }
            ? "Producer-supplied, unverified"
            : "Not established";
        string rootProject = inventory.ProducerRootProjectStatus is string rootStatus &&
            (rootStatus is "matched" or "not-captured")
            ? rootStatus + " · producer-reported"
            : "Not published";

        return Array.AsReadOnly(new[]
        {
            new SourceAdmissionRow("Snapshot state", stale ? "Stale accepted snapshot" : "Accepted snapshot"),
            new SourceAdmissionRow("Inventory disposition", inventory.ProducerAdmissionDisposition == "incomplete-unqualified"
                ? "incomplete-unqualified" : "Unknown / unsupported"),
            new SourceAdmissionRow("Captured source identities", inventory.CapturedSourceFiles?.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "Not published"),
            new SourceAdmissionRow("Listed input capture", capture),
            new SourceAdmissionRow("Root project capture", rootProject),
            new SourceAdmissionRow("MSBuild import capture", imports),
            new SourceAdmissionRow("Producer-declared type-stage rows", stageRows.ToString(System.Globalization.CultureInfo.InvariantCulture) +
                " / " + symbols.ToString(System.Globalization.CultureInfo.InvariantCulture) + " · unqualified"),
            new SourceAdmissionRow("Symbols with source-only blocking reasons", blockingReasons.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            new SourceAdmissionRow("Generated source provenance", generation),
            new SourceAdmissionRow("Roslyn/Csc admission", "Not established"),
            new SourceAdmissionRow("Source reachability", reachability)
        });
    }
}
