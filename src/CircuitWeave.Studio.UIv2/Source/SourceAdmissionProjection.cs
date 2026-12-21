using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.UIv2.Graph;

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
        List<SourceAdmissionRow> rows = Build(session?.SourceInventory, stale).ToList();
        void Add(string label, string? value) => rows.Add(new(label,
            string.IsNullOrWhiteSpace(value) ? "Not published" : value));

        Add("Capture required inputs", "Not established here · exact generator bytes or approved signed zero-output, dependencies and Csc consumption required");
        Add("Independent source provenance", "Not established here · source origin is distinct from project overlay and SDK closure");
        Add("Fresh run / effective mode", "Not established by source inventory or legacy receipt");
        if (session is null || stale || session.SourceInventory?.IsLocalDraft == true)
        {
            Add("Core receipt facts", stale ? "Stale · prior snapshot retained" : "Not available");
            Add("Capture input facts", stale ? "Stale · not current capture evidence" : "Not available · no admitted non-draft session");
            return rows.AsReadOnly();
        }

        AppendCaptureFacts(session, rows);

        // Do not display a receipt from a different publication or select a default
        // root when the current root is absent or ambiguous.
        StudioCSharpHlsProducerReceipt? receipt = session.CSharpHlsProducerReceipt;
        StudioCSharpHlsDesignIndex? index = session.CSharpHlsDesignIndex;
        if (receipt is null || index is null ||
            !SameDigest(receipt.ManifestSha256, session.ProjectManifestSha256) ||
            !SameDigest(receipt.SnapshotSha256, index.SnapshotSha256) ||
            !string.Equals(receipt.DefaultRootId, index.DefaultRootId, StringComparison.Ordinal))
        {
            Add("Core receipt facts", "Not established · no matching admitted receipt/index");
            return rows.AsReadOnly();
        }

        Add("Core receipt facts", "CandidateOnly · publication-bound, not fresh execution or qualification");
        Add("Project (approved read root relative)", receipt.CaptureProjectRelativePath);
        Add("Project tree SHA-256 (Host)", receipt.CaptureProjectTreeSha256);
        Add("Capture Host receipt SHA-256", receipt.CaptureHostReceiptSha256);
        Add("Capture SHA-256 (receipt)", receipt.CaptureSha256);
        Add("Request SHA-256 (receipt)", receipt.RequestSha256);
        Add("Frozen snapshot SHA-256 (receipt)", receipt.SnapshotSha256);
        Add("Target framework (receipt)", receipt.TargetFramework);
        Add("Configuration (receipt)", receipt.Configuration);
        Add("Semantic profile (receipt)", receipt.ProfileId);
        Add("Execution model", "Not established by this receipt projection");
        StudioCSharpHlsRoot[] selected = index.Roots.Where(root => !string.IsNullOrWhiteSpace(session.SelectedCSharpHlsRootId) &&
            root.RootId == session.SelectedCSharpHlsRootId).Take(2).ToArray();
        if (selected.Length != 1)
        {
            Add("Selected design root", "Unknown · absent or ambiguous; no default substitution");
            return rows.AsReadOnly();
        }

        StudioCSharpHlsRoot root = selected[0];
        Add("Selected design root", root.RootId);
        Add("Root status (producer)", root.Status is "CandidateHwirPublished" or "NeedsContract" or "Refused"
            ? root.Status : "Unknown / unsupported");
        Add("RTL status (producer)", root.RtlStatus is "CandidateOnly" or "NotRun" or "Refused"
            ? root.RtlStatus : "Unknown / unsupported");
        Add("Root diagnostic (producer)", root.Code);
        Add("RTL diagnostic (producer)", root.RtlCode);

        // A retained receipt describes a publication, not every root as a
        // published design. Keep the selected root's status and raw/canonical
        // digest domains distinct; never substitute a sibling's artifacts.
        bool published = root.Status == "CandidateHwirPublished" &&
            !string.IsNullOrWhiteSpace(root.ModuleName) && IsHex(root.CanonicalHwirSha256, 64);
        bool hwirInspected = false;
        string hwir = published
            ? ArtifactIdentity(session, root.HwirArtifactId, root.HwirSha256, StudioArtifactKind.HardwareIr, out hwirInspected)
            : (root.Status is "NeedsContract" or "Refused") &&
                root.HwirArtifactId is null && root.HwirSha256 is null && root.CanonicalHwirSha256 is null
                ? "Not published for selected root"
                : "Unavailable · inconsistent root status or HWIR pins";
        Add("Published module name", hwirInspected ? root.ModuleName : null);
        // Inspected HWIR bytes alone do not identify the currently imported graph.
        // Reuse the HWIR view's bounded structural consistency check. Revision 0
        // is local to this inspection; no revision-bearing capture escapes here.
        HwirGraphCapture? graphCapture = hwirInspected ? HwirGraphCapture.Inspect(session, 0).Capture : null;
        Add("HWIR graph top ID", !hwirInspected ? null : graphCapture is null
            ? "Unavailable · selected-root graph identity not established"
            : graphCapture.Graph.TopModuleId);
        Add("HWIR artifact identity", hwir);
        Add("Canonical HWIR SHA-256 (root)", hwirInspected
            ? root.CanonicalHwirSha256 + " · producer-reported canonical domain"
            : "Not established");

        string rtl = root.RtlStatus switch
        {
            "NotRun" or "Refused" when root.RtlArtifactId is null && root.RtlSha256 is null =>
                "Not published for selected root",
            "CandidateOnly" when hwirInspected && receipt.RtlCandidatePublished &&
                root.RtlArtifactId is string rtlId &&
                receipt.RtlArtifactIds.Count(id => id == rtlId) == 1 =>
                ArtifactIdentity(session, rtlId, root.RtlSha256, StudioArtifactKind.SystemVerilog, out _),
            _ => "Unavailable · inconsistent selected-root RTL status or receipt pins"
        };
        Add("RTL artifact identity", rtl);
        Add("Source to RTL mapping", "Unmapped by this projection · requires accepted exact relation");
        return rows.AsReadOnly();
    }

    // These are retained producer reports, not a reconstruction of actual Csc
    // inputs. Inventory and receipt capture digests have separate labels: the
    // loader does not establish that they share a digest domain.
    private static void AppendCaptureFacts(StudioWorkspaceSession session, List<SourceAdmissionRow> rows)
    {
        void Add(string label, string value) => rows.Add(new(label, value));
        static string Number(int n) => n.ToString(System.Globalization.CultureInfo.InvariantCulture);
        StudioSourceInventory? inventory = session.SourceInventory;
        Add("Capture input facts", inventory is null
            ? "Not published · no admitted source inventory"
            : "Retained producer inventory · not compiler consumption or fresh capture");
        Add("Inventory semantic report SHA-256", DigestFact(inventory?.SemanticReportSha256));
        Add("Inventory source capture SHA-256", DigestFact(inventory?.SourceCaptureSha256));
        Add("Project overlay", inventory?.ProducerRootProjectStatus switch
        {
            "matched" when IsHex(inventory.SourceCaptureSha256, 64) =>
                "Producer-reported root project match · not SDK/import closure",
            "not-captured" when inventory.SourceCaptureSha256 is null =>
                "Not captured · required project inputs not established",
            null => "Not published · required project inputs not established",
            _ => "Unavailable · inconsistent root-project capture facts"
        });
        Add("Import inventory SHA-256", inventory?.ProducerCheckedImports is >= 1 and <= 4096 &&
            inventory.ProducerRootProjectStatus == "matched" && IsHex(inventory.SourceCaptureSha256, 64)
            ? DigestFact(inventory.ImportInventorySha256)
            : "Not established · no matching bounded import report");
        Add("Metadata reference report",
            inventory?.ProducerMetadataReferenceMode == "executing-runtime" &&
            inventory.ProducerMetadataReferenceCount is int references && references is >= 0 and <= 20000
                ? Number(references) + " · executing-runtime · producer-reported, not exact Csc references"
                : "Not established · no supported reference report");
        Add("Generator output identities", inventory?.GeneratedSourceFiles?.Count is int generated && generated is > 0 and <= 5000
            ? Number(generated) + " listed · not actual generator consumption or closure"
            : "Not established · absent/empty inventory is not signed zero-output");
        StudioGeneratedSourceProvenance? provenance = inventory?.GeneratedSourceProvenance;
        bool generatorReport = inventory?.GeneratedSourceFiles?.Count is > 0 and <= 5000 &&
            provenance?.Status == "opt-in-unqualified" && IsHex(provenance.Sha256, 64) &&
            IsHex(provenance.ManifestSha256, 64);
        Add("Generator provenance manifest SHA-256", generatorReport
            ? provenance!.ManifestSha256 + " · opt-in-unqualified"
            : "Not established · no matching generated-source provenance report");
        Add("Generator dependency / analyzer crosswalk", "Not established · exact evaluated generator/support rows and dependency pins required (HB/Core)");
        Add("Csc consumption / SDK closure", "Not established · launch or runtime reference count does not prove actual consumption (HB/Core)");
        Add("Signed zero-output attestation", "Not established by source inventory · owner-approved attestation required if applicable (HB/Core)");

        // Bridge origin is a distinct, retained candidate context, never a
        // substitute for missing compiler inputs or a fresh source revision.
        StudioBridgeProvenance? bridge = session.BridgeProvenance;
        bool captured = bridge?.SourceKind == "capturedWorkingTree" &&
            IsHex(bridge.BaseCommit, 40) &&
            SameDigest(bridge.SourceCaptureSha256, inventory?.SourceCaptureSha256) &&
            IsHex(bridge.OriginalSourceSha256, 64);
        bool golden = bridge?.SourceKind == "pinnedGolden" &&
            IsHex(bridge.OriginalSourceSha256, 64);
        Add("Recorded bridge source origin", captured
            ? "capturedWorkingTree · retained candidate, base commit is not source revision"
            : golden ? "pinnedGolden · retained candidate, not fresh capture"
            : "Not established · missing or inconsistent bridge context");
        Add("Bridge original source SHA-256", captured || golden
            ? bridge!.OriginalSourceSha256 : "Not established");
        Add("Bridge base commit", captured ? bridge!.BaseCommit! + " · base only" : "Not established");
        Add("Independent source revision", "Not established by these retained reports · no inferred commit");
    }

    private static bool IsHex(string? value, int length) =>
        value is not null && value.Length == length && value.All(char.IsAsciiHexDigit);

    private static string DigestFact(string? value) =>
        IsHex(value, 64) ? value! : "Not published or invalid";

    private static string ArtifactIdentity(StudioWorkspaceSession session, string? id, string? digest,
        StudioArtifactKind expectedKind, out bool inspected)
    {
        inspected = false;
        if (string.IsNullOrWhiteSpace(id) || !IsHex(digest, 64))
            return "Unavailable · missing or invalid published artifact pins";
        StudioArtifactInspection[] matches = session.Artifacts.Where(item => item.Artifact.Id == id).Take(2).ToArray();
        if (matches.Length != 1 || matches[0].Artifact.Kind != expectedKind ||
            session.Project.Artifacts.Count(item => item.Id == id) != 1 ||
            !session.Project.Artifacts.Contains(matches[0].Artifact) ||
            !matches[0].HasDeclaredDigest ||
            matches[0].ActualSize is <= 0 or > 32L * 1024 * 1024 ||
            matches[0].Artifact.ByteLength != matches[0].ActualSize ||
            !SameDigest(digest, matches[0].Artifact.Sha256) ||
            !SameDigest(digest, matches[0].ActualSha256))
            return "Unavailable · missing or mismatched inspected identity";
        inspected = true;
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
