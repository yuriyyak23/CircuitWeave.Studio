// SPDX-License-Identifier: GPL-3.0-only
using System.Text;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;

namespace CircuitWeave.Studio.WinUI.Components;

/// <summary>
/// Opaque diagnostic or producer assertion, never a proof verdict. Message and Code
/// preserve the original published text; UI-generated categorization is separate.
/// </summary>
internal sealed record Ux09Problem(string Key, string Severity, string Source,
    string Artifact, string Tool, string? Code, string Message, string Category, bool IsProblem);

internal sealed record Ux09Projection(IReadOnlyList<Ux09Problem> Problems,
    IReadOnlyList<StudioArtifactInspection> Reports, IReadOnlyList<StudioPublishedStage> Stages,
    string Execution, string Evidence, string Coverage, string Trust, string Chronology,
    int TotalProblemRecords = 0, bool IncompleteProblemsPreview = false,
    bool BuildStateBoundToHwir = false);

/// <summary>
/// Derives display-only information from one admitted immutable workspace. It never
/// interprets a tool's PASS as proof, reads files or invents external diagnostic codes.
/// </summary>
internal static class VerificationProjection
{
    internal const int ProblemPreviewBudget = 2048;
    internal const int ExportEvidenceBudget = 128;

    public static Ux09Projection Build(StudioWorkspaceSession session, string? warning)
    {
        ArgumentNullException.ThrowIfNull(session);
        List<Ux09Problem> problems = new List<Ux09Problem>(Math.Min(ProblemPreviewBudget,
            session.Diagnostics.Count + (session.BuildState?.Stages?.Count ?? 0) + 2));
        void Add(Ux09Problem row)
        {
            if (problems.Count < ProblemPreviewBudget) problems.Add(row);
        }

        bool hasWarning = !string.IsNullOrWhiteSpace(warning);
        StudioPublishedBuildState? state = session.BuildState;
        StudioPublishedStage[] stages = state?.Stages?.ToArray() ?? [];
        bool bound = IsCurrentHwirStageSource(session);
        int total = session.Diagnostics.Count + stages.Length +
            (hasWarning ? 1 : 0) + (state is not null && !bound ? 1 : 0);

        if (hasWarning)
            Add(new("stale", "Stale / warning", "Workspace revision", session.ProjectPath,
                "Load gate / watcher", null, warning!, "Stale", true));

        if (state is not null && !bound)
            Add(new("build-identity", "Unverifiable", "Build-state sidecar",
                state.BuildId, "Producer assertion", null,
                "Build-state identity is NOT bound to exactly one declared-SHA-matched current HWIR " +
                "artifact. Stage outcomes cannot be attributed to the active HWIR snapshot.",
                "Identity", true));

        // Prioritize short, typed producer stages and refusals over a potentially
        // huge list of opaque import diagnostics. Never invent a parsing/tool
        // failure classification for raw text.
        for (int i = 0; i < stages.Length; i++)
        {
            StudioPublishedStage stage = stages[i];
            string severity = stage.Status switch
            {
                "refused" => "Refused · producer",
                "notRun" => "NotRun · producer",
                "completed" => "Observed · UNQUALIFIED",
                _ => "Unknown · producer"
            };
            Add(new("stage:" + i, severity, stage.Stage, state!.BuildId,
                bound ? "Producer assertion · current HWIR bound" :
                    "Producer assertion · HWIR unbound",
                stage.Status, stage.Message,
                stage.Status == "refused" ? "Refusal" : "Status",
                stage.Status == "refused"));
        }

        for (int i = 0; i < session.Diagnostics.Count && problems.Count < ProblemPreviewBudget; i++)
            Add(new("import:" + i, "Unknown · unclassified", "Unknown (no typed location)",
                session.ProjectPath, "Studio importer", null,
                session.Diagnostics[i] ?? "", "Import", true));

        StudioArtifactInspection[] reports = session.Artifacts
            .Where(x => x.Artifact.Kind == StudioArtifactKind.VerificationReport)
            .OrderBy(x => x.Artifact.Id, StringComparer.Ordinal)
            .ToArray();
        int digestBoundReports = reports.Count(IsDigestBound);

        // The absence of a sidecar or report is NOT evidence that a tool was NotRun.
        string execution = state is null
            ? "Unknown · build-state sidecar unavailable (tool execution not established)"
            : bound
                ? "Producer assertions · " + state.Status + " · UNQUALIFIED"
                : "Unverifiable · producer stages not bound to active HWIR SHA-256";
        string evidence = reports.Length == 0
            ? "NoArtifact · no published VerificationReport; tool run status Unknown"
            : "Raw references: " + reports.Length + " · manifest-SHA-bound: " +
                digestBoundReports + " · independently qualified: 0 (not established)";
        string trust = (hasWarning ? "STALE warning · " : "") +
            "Graph trust claim: " + session.Graph.Trust +
            " · independently scoped formal proof: Unverifiable / UNQUALIFIED";
        return new(problems, reports, stages, execution, evidence,
            "Unknown · no independently qualified property or coverage scope",
            trust, "Unknown · published build-stage/artifact contracts have no timestamps",
            total, problems.Count < total, bound);
    }

    /// <summary>Confirms only that the build-stage sidecar references this admitted HWIR's bytes.</summary>
    public static bool IsCurrentHwirStageSource(StudioWorkspaceSession session)
    {
        StudioPublishedBuildState? state = session.BuildState;
        if (state is null || !string.Equals(state.ProjectId, session.Project.ProjectId,
            StringComparison.Ordinal)) return false;
        StudioArtifactInspection[] current = session.Artifacts.Where(a =>
            a.Artifact.Kind == StudioArtifactKind.HardwareIr &&
            (session.Project.DefaultGraphArtifactId is null ||
             string.Equals(a.Artifact.Id, session.Project.DefaultGraphArtifactId,
                 StringComparison.Ordinal))).ToArray();
        return current.Length == 1 && IsDigestBound(current[0]) &&
            string.Equals(current[0].ActualSha256, state.HwirDigest,
                StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>True for declared SHA-256 == inspected SHA-256; never indicates proof.</summary>
    public static bool IsDigestBound(StudioArtifactInspection artifact) =>
        artifact.HasDeclaredDigest && ValidSha(artifact.Artifact.Sha256) &&
        ValidSha(artifact.ActualSha256) &&
        string.Equals(artifact.Artifact.Sha256, artifact.ActualSha256,
            StringComparison.OrdinalIgnoreCase);

    public static string DigestStatus(StudioArtifactInspection artifact) =>
        IsDigestBound(artifact) ? "Declared SHA-256 matched · byte integrity ONLY" :
            "UNQUALIFIED · declared SHA missing/mismatched";

    private static bool ValidSha(string? value) =>
        value is { Length: 64 } && value.All(c =>
            c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F');

    /// <summary>
    /// A reusable gate for future typed findings: only one exact source-map row,
    /// verified captured bytes and matching bridge/source identities may permit
    /// local captured excerpt viewing. No live checkout/source opener is authorized.
    /// </summary>
    public static bool HasExactCapturedSource(StudioWorkspaceSession session,
        StudioSourceLocation? location, string? digest)
    {
        StudioBridgeProvenance? bridge = session.BridgeProvenance;
        if (location?.Line is not > 0 || location.Column is not > 0 ||
            !ValidSha(digest) || session.SourceMap is null ||
            session.SourceInventory?.CapturedSourceFiles is null ||
            session.CapturedSourceTexts is null || bridge is null ||
            !string.Equals(bridge.SourceKind, "capturedWorkingTree", StringComparison.Ordinal) ||
            !string.Equals(bridge.BaseCommit, location.Commit, StringComparison.Ordinal) ||
            !string.Equals(bridge.OriginalSourceSha256, digest, StringComparison.OrdinalIgnoreCase) ||
            !ValidSha(bridge.SourceCaptureSha256) ||
            !ValidSha(session.SourceInventory.SourceCaptureSha256) ||
            !string.Equals(bridge.SourceCaptureSha256, session.SourceInventory.SourceCaptureSha256,
                StringComparison.OrdinalIgnoreCase)) return false;

        string path = location.RelativePath.Replace('\\', '/');
        if (path.StartsWith('/') || path.Contains(':') ||
            path.Split('/').Any(p => p is "" or "." or "..") ||
            !string.Equals(bridge.SourcePath.Replace('\\', '/'), path, StringComparison.Ordinal) ||
            session.SourceMap.Mappings.Count(m => m.Source == location) != 1)
            return false;

        StudioCapturedSourceFile[] files = session.SourceInventory.CapturedSourceFiles.Where(f =>
            f.Path.Replace('\\', '/').EndsWith("/" + path, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(f.Sha256, digest, StringComparison.OrdinalIgnoreCase)).ToArray();
        return files.Length == 1 && session.CapturedSourceTexts.ContainsKey(files[0].Path) &&
            CapturedNodeSource.Excerpt(session, location) is not null;
    }

    /// <summary>User-initiated clipboard text, never a signature, proof, new file or attestation.</summary>
    public static string ExportUnqualifiedSummary(StudioWorkspaceSession session, Ux09Projection projection)
    {
        StringBuilder output = new StringBuilder();
        output.AppendLine("UNQUALIFIED — UI-DERIVED SUMMARY — NOT AN ATTESTATION");
        output.AppendLine("Observed is not proved. PASS, return code 0 or completed stage cannot confer verification.");
        output.AppendLine("Independent proof: Unknown / Unverifiable in current Studio API");
        output.AppendLine("Project: " + session.Project.ProjectId + " · snapshot: " + session.Graph.SnapshotId);
        output.AppendLine("Execution: " + projection.Execution);
        output.AppendLine("Evidence: " + projection.Evidence);
        output.AppendLine("Coverage: " + projection.Coverage);
        output.AppendLine("Trust: " + projection.Trust);
        output.AppendLine("Chronology: " + projection.Chronology);
        output.AppendLine("Problem preview: " + projection.Problems.Count + " of " +
            projection.TotalProblemRecords +
            (projection.IncompleteProblemsPreview ? " · INCOMPLETE" : ""));
        output.AppendLine("Raw report references (not proof endorsements):");
        foreach (StudioArtifactInspection? artifact in projection.Reports.Take(ExportEvidenceBudget))
            output.AppendLine(artifact.Artifact.Id + " | " + artifact.Artifact.RelativePath +
                " | SHA-256 " + artifact.ActualSha256 + " | " + DigestStatus(artifact));
        if (projection.Reports.Count > ExportEvidenceBudget)
            output.AppendLine("INCOMPLETE: first " + ExportEvidenceBudget + " report references only.");
        output.AppendLine("Source navigation requires validated positions and matching captured SHA.");
        return output.ToString();
    }
}
