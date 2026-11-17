using System.Text;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.WinUI.Components;
using CircuitWeave.Studio.Model;
using CircuitWeave.Studio.ToolProviders.External;

namespace CircuitWeave.Studio.WinUI.Components.Onboarding;

/// <summary>
/// UI-only availability facts captured from one accepted read-only publication.
/// No status in this model grants tool execution or hardware verification authority.
/// </summary>
internal sealed record OnboardingFacts(
    bool Project, bool Stale, bool Graph, bool Source, bool ExactSourceRelations,
    bool Rtl, bool Waveform, bool BuildObservations, bool ToolPins, bool RuntimeDeclarations,
    int ArtifactCount, int GraphNodeCount,
    int PhysicalCandidateCount = 0, bool ToolSetupBlocked = false)
{
    internal static OnboardingFacts From(
        StudioWorkspaceSession? session, bool stale, ExternalToolStartupSettings? settings)
    {
        return new OnboardingFacts(
            session is not null, stale,
            session?.Graph.Nodes.Count > 0,
            session?.SourceInventory?.Symbols.Count > 0 ||
                session?.CapturedSourceTexts?.Count > 0,
            session?.SourceMap?.Mappings.Count > 0,
            (session?.RtlPreviews?.Any(p => p.Text is not null && p.UnavailableReason is null) == true) ||
                session?.RtlText is not null,
            // The existing Workbench Waveforms tab requires a VCD signal catalog.
            // An FST artifact alone does not make that passive VCD view usable.
            session?.Signals is not null,
            session?.BuildState is not null || session?.Diagnostics.Count > 0,
            settings?.Profile?.Tools.Count > 0,
            settings?.Profile?.GtkWaveRuntime is not null ||
                settings?.Profile?.YosysRuntime is not null ||
                settings?.Profile?.CirctRuntime is not null,
            session?.Artifacts.Count ?? 0, session?.Graph.Nodes.Count ?? 0,
            // A manifest physical report is a candidate, never a parsed metric.
            // Only captured bytes with a matching declared digest may unlock the
            // existing passive UX10 physical-artifact browser.
            session?.Artifacts.Take(PhysicalDashboardModel.MaximumDisplayRows).Count(a =>
                a.Artifact.Kind == StudioArtifactKind.VerificationReport &&
                PhysicalDashboardModel.IsPhysicalFormat(a.Artifact.MediaType) &&
                a.HasDeclaredDigest && a.Artifact.Sha256 is { Length: 64 } &&
                a.Artifact.ByteLength == a.ActualSize &&
                string.Equals(a.Artifact.Sha256, a.ActualSha256,
                    StringComparison.OrdinalIgnoreCase)) ?? 0,
            settings?.Problem is not null);
    }
}

internal sealed record GuidedTask(
    string Id, string Title, string TargetPanel, string Status,
    string Reason, string NextStep, bool CanOpen);

internal static class OnboardingAssessment
{
    internal static IReadOnlyList<GuidedTask> Tasks(OnboardingFacts facts)
    {
        static GuidedTask Make(string id, string title, string panel,
            bool available, bool stale, string absent, string next)
        {
            string status = stale ? "Stale — refresh required" :
                available ? "Passive inspect — available" : "NotAvailable";
            string reason = stale ? "Previously accepted snapshot; current publication may differ." :
                available ? "Read-only view of accepted publication. NOT VERIFIED." : absent;
            return new(id, title, panel, status, reason, next, available && !stale);
        }
        return [
            Make("architecture", "Explore Hardware Structure", "HWIR Graph",
                facts.Project && facts.Graph, facts.Stale,
                facts.Project ? "No published HWIR graph nodes." : "Open a validated publication first.",
                "Choose a published node; edges are structural only."),
            Make("source", "Inspect Source & RTL",
                facts.ExactSourceRelations ? "Source Map" : "SystemVerilog",
                facts.Project && (facts.ExactSourceRelations || facts.Rtl), facts.Stale,
                facts.Source ? "Source inventory is available for bounded preview in this guide; " +
                    "no published Source Map or RTL view is available." :
                    "No captured source, exact source mappings or RTL are available.",
                "Source-only inventory can be read below. The Source Map tab requires a " +
                "published mapping; decoded RTL is a separate passive view. Missing steps remain NotAvailable."),
            Make("waveform", "Inspect Waveforms", "Waveforms",
                facts.Project && facts.Waveform, facts.Stale,
                "No admitted VCD signal catalog for the built-in timeline. FST alone requires a separate approved external viewer.",
                "Internal VCD preview is bounded; FST/external viewer require existing " +
                "runtime pins and separate user-approved handoff. Opening a tab never launches tools."),
            Make("evidence", "Diagnose Build Evidence", "Verification",
                facts.Project && facts.BuildObservations, facts.Stale,
                "No published build observations or diagnostics are present.",
                "Inspect raw evidence and scope. Tool exit success, build observations and " +
                "source-only inventory are NOT independent Verified proof."),
            new("physical", "Inspect Physical Report", "Physical",
                facts.Stale ? "Stale — refresh required" :
                facts.Project && facts.PhysicalCandidateCount > 0
                    ? "Passive inspect — captured report candidate / UNQUALIFIED"
                    : "Blocked — no digest-matched published physical report candidate",
                facts.Stale ? "Current publication freshness has not been established; previous snapshot retained." :
                facts.PhysicalCandidateCount > 0
                    ? "Captured physical report candidate with matching declared digest. This is byte integrity only, " +
                      "NOT parsed measurements, qualified signoff, or exact physical cross-probe."
                    : "No admitted physical report candidate. A generic verification report or numeric " +
                      "tool success is not a physical observation.",
                "Existing Physical view shows bounded manifest inventory. Numerical metrics require an " +
                "independently selected, pinned PhysicalReportProjection binding and compatible target, " +
                "units, PDK, constraints and corner. Native GUI handoff remains BLOCKED.",
                facts.Project && !facts.Stale && facts.PhysicalCandidateCount > 0)
        ];
    }

    /// <summary>Conservative checklist: a configured pin is not a checked binary or approval.</summary>
    internal static IReadOnlyList<string> Prerequisites(OnboardingFacts f) => [
        f.Project ? "Project: accepted read-only publication" : "Project: missing — Open Publication",
        f.Stale ? "Digest/freshness: STALE — manually refresh before navigating" :
            f.Project ? "Digest/freshness: accepted at load; not independently verified" : "Digest/freshness: NotRun",
        f.ArtifactCount > 0 ? "Artifacts: inspected in accepted publication (" + f.ArtifactCount + ")" :
            "Artifacts: missing or source-only",
        f.Graph ? "HWIR: published graph (" + f.GraphNodeCount + " nodes; structural only)" :
            "HWIR: NotAvailable",
        f.ExactSourceRelations ? "Exact producer relations: present (no inferred identity)" :
            "Exact producer relations: NotAvailable — no name matching",
        f.Rtl ? "RTL: captured decoded preview; not proof or original bytes" : "RTL: NotAvailable",
        f.Waveform ? "VCD signal catalog: captured for bounded passive viewing" : "VCD signal catalog: NotAvailable (FST external handoff is separate)",
        f.ToolSetupBlocked ? "Tools setup: BLOCKED — inspect local Tool Center details; no execution authority" :
            "Tools setup: no reported startup blocker; this is not execution readiness",
        f.ToolPins ? "Tool pins: configured; binary/version NOT independently inspected here" :
            "Tool pins: missing — Inspect Tools",
        f.RuntimeDeclarations ? "Runtime DLL: declared; actual load/approval NotRun" :
            "Runtime DLL: not declared/NotAvailable",
        "Execution permission: NOT GRANTED by onboarding; explicit existing approval required",
        f.PhysicalCandidateCount > 0
            ? "Physical: " + f.PhysicalCandidateCount + " digest-matched manifest candidate(s), UNQUALIFIED; metric binding/corner still NotAvailable"
            : "Physical: no digest-matched published candidate; metric binding/corner NotAvailable",
        "Native sandbox: blocked operations remain Blocked"
    ];

    /// <summary>No paths, source, hashes, profile contents, filenames or secret-bearing errors.</summary>
    internal static string SafeDiagnostics(OnboardingFacts f)
    {
        return "CircuitWeave Studio UX16 · local diagnostic summary (no upload)\n" +
            "Project loaded: " + f.Project + "\n" +
            "Snapshot stale: " + f.Stale + "\n" +
            "Published artifact count: " + f.ArtifactCount + "\n" +
            "Published HWIR node count: " + f.GraphNodeCount + "\n" +
            "Source available: " + f.Source + "\n" +
            "Exact relations available: " + f.ExactSourceRelations + "\n" +
            "RTL preview available: " + f.Rtl + "\n" +
            "Built-in VCD catalog available: " + f.Waveform + "\n" +
            "Build observations available: " + f.BuildObservations + "\n" +
            "Tool pins declared: " + f.ToolPins + "\n" +
            "Runtime declared: " + f.RuntimeDeclarations + "\n" +
            "Tool setup blocked: " + f.ToolSetupBlocked + "\n" +
            "Physical manifest candidates: " + f.PhysicalCandidateCount + "\n" +
            "Onboarding consent: NONE · Verification: NOT ASSESSED\n";
    }
}

internal sealed record RecentPublication(string Path, bool Available);

/// <summary>
/// Bounded, versioned user-local history; a hint only, never a trusted artifact source.
/// Reads/writes are called by event/effect handlers, not Reactor Render.
/// Each candidate is rechecked for availability when Welcome opens, and the normal
/// StudioWorkspaceLoader must revalidate its bytes before it can become accepted.
/// </summary>
internal static class OnboardingRecentStore
{
    private const int Limit = 6;
    private const int MaxBytes = 32_768;
    private const string Name = "ux16-recent-publications.v1.json";

    internal static IReadOnlyList<RecentPublication> Read(string? settingsDirectory = null)
    {
        try
        {
            string file = GetFile(settingsDirectory);
            if (!File.Exists(file)) return [];
            FileInfo info = new(file);
            if (info.Length is <= 0 or > MaxBytes ||
                (info.Attributes & FileAttributes.ReparsePoint) != 0) return [];
            string[]? paths = JsonSerializer.Deserialize<string[]>(File.ReadAllText(file, Encoding.UTF8));
            if (paths is null || paths.Length > Limit) return [];
            return paths.Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(p => Check(p)).Where(p => p is not null)
                .Cast<RecentPublication>().Take(Limit).ToArray();
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException
            or NotSupportedException or System.Security.SecurityException or JsonException)
        { return []; }
    }

    internal static bool TryRememberValidated(string acceptedPath, string? settingsDirectory = null)
    {
        string? temp = null;
        try
        {
            string path = StudioStartupProject.Normalize(acceptedPath);
            if (!Path.IsPathFullyQualified(path) || !File.Exists(path)) return false;
            string target = GetFile(settingsDirectory);
            string directory = Path.GetDirectoryName(target)!;
            Directory.CreateDirectory(directory);
            if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0 ||
                (File.Exists(target) && (File.GetAttributes(target) & FileAttributes.ReparsePoint) != 0))
                return false;
            string[] paths = new[] { path }.Concat(Read(settingsDirectory).Select(x => x.Path))
                .Distinct(StringComparer.OrdinalIgnoreCase).Take(Limit).ToArray();
            byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(paths);
            if (bytes.Length > MaxBytes) return false;
            temp = Path.Combine(directory, ".ux16-" + Guid.NewGuid().ToString("N") + ".tmp");
            using (FileStream stream = new(temp, FileMode.CreateNew, FileAccess.Write,
                FileShare.None, 4096, FileOptions.WriteThrough))
            {
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temp, target, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException
            or NotSupportedException or System.Security.SecurityException)
        { return false; }
        finally
        {
            if (temp is not null)
            {
                try { File.Delete(temp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }
    }

    private static RecentPublication? Check(string? path)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path)) return null;
            string normalized = StudioStartupProject.Normalize(path);
            return new(normalized, File.Exists(normalized));
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException
            or NotSupportedException or System.Security.SecurityException) { return null; }
    }

    private static string GetFile(string? supplied)
    {
        string root = supplied ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "CircuitWeaveStudio");
        if (string.IsNullOrWhiteSpace(root)) throw new IOException("Local preferences unavailable.");
        return Path.Combine(Path.GetFullPath(root), Name);
    }
}


/// <summary>
/// UI-only one-byte hint preference. Invalid or untrusted state fails to hints on.
/// This is not an artifact, execution setting or security policy.
/// </summary>
internal static class OnboardingHintsStore
{
    private const string Name = "ux16-hints.v1.txt";

    internal static bool ReadEnabled(string? settingsDirectory = null)
    {
        try
        {
            string file = PathFor(settingsDirectory);
            if (!File.Exists(file)) return true;
            FileInfo info = new(file);
            if (info.Length != 1 || (info.Attributes & FileAttributes.ReparsePoint) != 0)
                return true;
            return File.ReadAllText(file, Encoding.ASCII) != "0";
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException
            or NotSupportedException or System.Security.SecurityException) { return true; }
    }

    internal static bool TrySave(bool enabled, string? settingsDirectory = null)
    {
        string? temp = null;
        try
        {
            string file = PathFor(settingsDirectory);
            string directory = Path.GetDirectoryName(file)!;
            Directory.CreateDirectory(directory);
            if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0 ||
                (File.Exists(file) && (File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0))
                return false;
            temp = Path.Combine(directory, ".ux16-hints-" + Guid.NewGuid().ToString("N") + ".tmp");
            File.WriteAllText(temp, enabled ? "1" : "0", Encoding.ASCII);
            File.Move(temp, file, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException
            or NotSupportedException or System.Security.SecurityException) { return false; }
        finally
        {
            if (temp is not null)
            {
                try { File.Delete(temp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }
    }

    private static string PathFor(string? directory)
    {
        string root = directory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "CircuitWeaveStudio");
        if (string.IsNullOrWhiteSpace(root)) throw new IOException("Local preferences unavailable.");
        return Path.Combine(Path.GetFullPath(root), Name);
    }
}
