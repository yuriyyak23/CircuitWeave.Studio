using CircuitWeave.Studio.ToolProviders.External;

namespace CircuitWeave.Studio.UIv2.Settings;

/// <summary>Read-only, non-authorizing inventory from the shared ToolProviders contract.</summary>
public sealed record PassiveSetupInspection(
    string ProfilePath, string ReportPath, string InstallationRoot,
    int Downloaded, int Declared, int Configured,
    bool ProfileInspected, bool Approved, string Status, string Guidance,
    string? PinCommand)
{
    public static PassiveSetupInspection NotRun { get; } =
        new("", "", "", 0, 0, 0, false, false, "Not inspected", "", null);
}

public static class PassiveSetupInspector
{
    public static async Task<PassiveSetupInspection> InspectAsync(
        UiUserPreferences preferences, CancellationToken token = default)
    {
        try
        {
            // The shared loader calls ExternalToolProfileReader.ReadAsync and the typed
            // installation/download readers. Never LoadAsync (which may create files).
            ExternalToolStartupSettings settings =
                await ExternalToolStartupSettingsLoader.LoadForInspectionAsync(
                    AppContext.BaseDirectory, preferences.ProfilePath, token);
            token.ThrowIfCancellationRequested();
            string reportPath = settings.ReportPath;
            string root = preferences.InstallRoot ?? (preferences.ReportPath is null
                ? (string.IsNullOrWhiteSpace(reportPath) ? "" : Path.GetDirectoryName(reportPath) ?? "")
                : Path.GetDirectoryName(preferences.ReportPath) ?? "");
            string? scripts = FindScripts(AppContext.BaseDirectory);
            // The generator needs an explicit chosen root and an existing installer
            // checkout. A missing installer is not silently replaced by a download.
            string? command = scripts is not null && root.Length > 0 && settings.ProfilePath.Length > 0
                ? "& '" + Escape(Path.Combine(scripts, "New-ExternalToolProfile.ps1")) +
                  "' -ExToolRoot '" + Escape(root) + "' -OutputPath '" +
                  Escape(settings.ProfilePath) + "'"
                : null;
            bool inspected = settings.Problem is null && settings.Profile is { Tools.Count: > 0 };
            string status = settings.Problem is not null ? "Blocked: " + settings.Problem :
                inspected ? "Inspected profile paths/declarations (NOT runtime qualified)" :
                "Not configured: no inspected local pins";
            return new(settings.ProfilePath, reportPath, root,
                settings.DownloadedArtifacts.Count(x => x.Status == "downloaded"), settings.Declarations.Count,
                settings.Profile?.Tools.Count ?? 0, inspected, Approved: false, status,
                scripts is null
                    ? "Install/profile scripts unavailable here. Use an operator-controlled source checkout."
                    : ExternalToolSetupGuidance.BuildMessage(AppContext.BaseDirectory, settings),
                command);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
            System.Security.SecurityException or ArgumentException or InvalidDataException or
            System.Text.Json.JsonException or NotSupportedException)
        {
            return PassiveSetupInspection.NotRun with
            {
                Status = "Blocked: " + ExternalToolSetupDiagnostics.DescribeSettingsFailure(ex),
                ProfilePath = preferences.ProfilePath ?? ""
            };
        }
    }

    private static string? FindScripts(string start)
    {
        try
        {
            string current = Path.GetFullPath(start);
            for (int i = 0; i < 10; i++)
            {
                string scripts = Path.Combine(current, "eng", "external-tools");
                if (File.Exists(Path.Combine(scripts, "Install-ExternalTools.ps1")) &&
                    File.Exists(Path.Combine(scripts, "New-ExternalToolProfile.ps1")))
                    return scripts;
                string? parent = Directory.GetParent(current)?.FullName;
                if (parent is null) break;
                current = parent;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
            ArgumentException or NotSupportedException) { }
        return null;
    }

    private static string Escape(string value) => value.Replace("'", "''", StringComparison.Ordinal);
}
