using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.UIv2.Source;

internal sealed record SourceAdmissionRow(string Label, string Value);

/// <summary>Projects only bounded fields already admitted by StudioWorkspaceLoader.</summary>
internal static class SourceAdmissionProjection
{
    /// <summary>
    /// Read-only presentation of the retained loader session. No capture, policy negotiation,
    /// source revision inference or admission is performed here. Receipt identity is not a run ID.
    /// </summary>
    internal static IReadOnlyList<SourceAdmissionRow> BuildForSession(
        StudioWorkspaceSession? session, bool stale)
    {
        var rows = Build(session?.SourceInventory, stale).ToList();
        void Add(string label, string? value) => rows.Add(new(label,
            string.IsNullOrWhiteSpace(value) ? "Not published" : value));

        Add("Capture required inputs", "Not established here · exact generator bytes or approved signed zero-output, dependencies and Csc consumption required");
        Add("Independent source provenance", "Not established here · source origin is distinct from project overlay and SDK closure");
        Add("Fresh run / effective mode", "Not established by source inventory or legacy receipt");
        if (session is null || stale || session.SourceInventory?.IsLocalDraft == true)
        {
            Add("Core receipt facts", stale ? "Stale · prior snapshot retained" : "Not available");
            return rows.AsReadOnly();
        }

        // Do not display a receipt from a different publication or select a default
        // root when the current root is absent or ambiguous.
        var receipt = session.CSharpHlsProducerReceipt;
        var index = session.CSharpHlsDesignIndex;
        if (receipt is null || index is null ||
            !SameDigest(receipt.ManifestSha256, session.ProjectManifestSha256) ||
            !SameDigest(receipt.SnapshotSha256, index.SnapshotSha256) ||
            !string.Equals(receipt.DefaultRootId, index.DefaultRootId, StringComparison.Ordinal))
        {
            Add("Core receipt facts", "Not established · no matching admitted receipt/index");
            return rows.AsReadOnly();
        }

        Add("Core receipt facts", "CandidateOnly · publication-bound, not fresh execution or qualification");
        Add("Capture SHA-256 (receipt)", receipt.CaptureSha256);
        Add("Request SHA-256 (receipt)", receipt.RequestSha256);
        Add("Frozen snapshot SHA-256 (receipt)", receipt.SnapshotSha256);
        Add("Target framework (receipt)", receipt.TargetFramework);
        Add("Configuration (receipt)", receipt.Configuration);
        Add("Semantic profile (receipt)", receipt.ProfileId);
        Add("Execution model", "Not established by this receipt projection");
        var selected = index.Roots.Where(root => !string.IsNullOrWhiteSpace(session.SelectedCSharpHlsRootId) &&
            root.RootId == session.SelectedCSharpHlsRootId).Take(2).ToArray();
        if (selected.Length != 1)
        {
            Add("Selected design root", "Unknown · absent or ambiguous; no default substitution");
            return rows.AsReadOnly();
        }

        var root = selected[0];
        Add("Selected design root", root.RootId);
        Add("Published module name", root.ModuleName);
        Add("HWIR graph top ID", session.Graph.TopModuleId);
        Add("Root diagnostic (producer)", root.Code);
        Add("RTL diagnostic (producer)", root.RtlCode);
        Add("HWIR artifact identity", ArtifactIdentity(session, root.HwirArtifactId, root.HwirSha256, StudioArtifactKind.HardwareIr));
        Add("RTL artifact identity", ArtifactIdentity(session, root.RtlArtifactId, root.RtlSha256, StudioArtifactKind.SystemVerilog));
        Add("Source to RTL mapping", "Unmapped by this projection · requires accepted exact relation");
        return rows.AsReadOnly();
    }

    private static string ArtifactIdentity(StudioWorkspaceSession session, string? id, string? digest,
        StudioArtifactKind expectedKind)
    {
        if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(digest))
            return "Not published for selected root";
        var matches = session.Artifacts.Where(item => item.Artifact.Id == id).Take(2).ToArray();
        if (matches.Length != 1 || matches[0].Artifact.Kind != expectedKind ||
            session.Project.Artifacts.Count(item => item.Id == id) != 1 ||
            !session.Project.Artifacts.Contains(matches[0].Artifact) ||
            !matches[0].HasDeclaredDigest ||
            matches[0].ActualSize <= 0 ||
            matches[0].Artifact.ByteLength != matches[0].ActualSize ||
            !SameDigest(digest, matches[0].Artifact.Sha256) ||
            !SameDigest(digest, matches[0].ActualSha256))
            return "Unavailable · missing or mismatched inspected identity";
        return id + " · inspected byte identity only";
    }

    private static bool SameDigest(string? left, string? right) =>
        left is { Length: 64 } && left.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F') &&
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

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
