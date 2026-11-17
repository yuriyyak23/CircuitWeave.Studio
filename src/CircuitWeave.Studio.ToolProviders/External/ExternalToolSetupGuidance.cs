namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>Builds actionable first-run guidance without invoking setup scripts.</summary>
public static class ExternalToolSetupGuidance
{
    public static string BuildMessage(string applicationDirectory, string profilePath)
    {
        string reportPath = InstallationReportPathHint.Find(applicationDirectory);
        return BuildMessage(applicationDirectory, profilePath, reportPath, hasInstallationDeclarations: false);
    }

    public static string BuildMessage(string applicationDirectory, ExternalToolStartupSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        bool hasInstalledBinaryDeclarations = settings.Declarations.Any(declaration =>
            declaration.Kind.Equals("binary-archive", StringComparison.OrdinalIgnoreCase) &&
            declaration.Status.Equals("extracted", StringComparison.OrdinalIgnoreCase));
        return BuildMessage(applicationDirectory, settings.ProfilePath, settings.ReportPath,
            hasInstalledBinaryDeclarations, hasLocalPins: settings.Profile?.Tools.Count > 0);
    }

    public static string BuildMessage(string applicationDirectory, string profilePath,
        string installationReportPath, bool hasInstallationDeclarations)
        => BuildMessage(applicationDirectory, profilePath, installationReportPath,
            hasInstallationDeclarations, hasLocalPins: false);

    private static string BuildMessage(string applicationDirectory, string profilePath,
        string installationReportPath, bool hasInstallationDeclarations, bool hasLocalPins)
    {
        string? checkout = FindCheckout(applicationDirectory);
        string installationRoot = ResolveInstallationRoot(installationReportPath);
        string message = "CircuitWeave Studio found missing or incomplete external-tools settings. " +
            $"The local JSON profile is at: {profilePath}. Review its paths and pins in Tool inventory. " +
            "Neither project metadata nor installation/download reports grant launch permission. ";

        if (checkout is null)
            message += "Install/profile scripts are not included in this published application. Use a source checkout to create pins; downloads are not installations or approvals. ";
        else
        {
            string scripts = Path.Combine(checkout, "eng", "external-tools");
            string install = EscapePowerShellSingleQuotedValue(Path.Combine(scripts, "Install-ExternalTools.ps1"));
            string profile = EscapePowerShellSingleQuotedValue(Path.Combine(scripts, "New-ExternalToolProfile.ps1"));
            string root = EscapePowerShellSingleQuotedValue(installationRoot);
            if (hasInstallationDeclarations)
            {
                message += $"An installation report with binary entries was loaded from: {installationReportPath}. " +
                    (hasLocalPins
                        ? "The local profile already contains tool pins, but one or more entries are missing, stale or mismatched. Review the affected pins against current files in Tool inventory; do not reinstall or overwrite the profile based only on report metadata. No tool was launched. "
                        : "If its declared files are present and this is the installation you intend to use, you do not need to reinstall it; create local pins by hashing its files: " +
                          $"& '{profile}' -ExToolRoot '{root}' -OutputPath '{EscapePowerShellSingleQuotedValue(profilePath)}'. " +
                          "Review the generated paths and pins in Tool inventory. This script does not launch tools. ");
            }
            else if (hasLocalPins)
            {
                message += $"The local profile contains tool pins, but no installed binary declarations were loaded from: {installationReportPath}. " +
                    "Check that report's location and access in Tool inventory; a missing or unreadable report does not establish that the pinned tools are absent. Do not reinstall based on this report error. ";
            }
            else
            {
                message += $"No installed binary declarations were loaded from: {installationReportPath}. " +
                    $"To explicitly install the selected core profile into that location, run: & '{install}' -Profile core -Destination '{root}' -Install. " +
                    $"Then create local pins by hashing files: & '{profile}' -ExToolRoot '{root}' -OutputPath '{EscapePowerShellSingleQuotedValue(profilePath)}'. ";
            }
        }

        message += $"External tools are stored under: {installationRoot}; installation declarations come from installation-report.json and download inventory comes from download-report.json in that directory. ";

        return message + "Studio opened Tool inventory for review and will not run download/install scripts automatically.";
    }

    private static string ResolveInstallationRoot(string reportPath)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(reportPath) && Path.IsPathFullyQualified(reportPath) &&
                Path.GetFileName(reportPath).Equals("installation-report.json", StringComparison.OrdinalIgnoreCase) &&
                Path.GetDirectoryName(Path.GetFullPath(reportPath)) is { Length: > 0 } root)
                return root;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException) { }
        string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        return Path.Combine(desktop, "CircuitWeave ExTool");
    }

    private static string? FindCheckout(string applicationDirectory)
    {
        string current = Path.GetFullPath(applicationDirectory);
        for (int depth = 0; depth < 10; depth++)
        {
            string installScript = Path.Combine(current, "eng", "external-tools", "Install-ExternalTools.ps1");
            string profileScript = Path.Combine(current, "eng", "external-tools", "New-ExternalToolProfile.ps1");
            if (File.Exists(installScript) && File.Exists(profileScript)) return current;
            DirectoryInfo? parent = Directory.GetParent(current);
            if (parent is null) break;
            current = parent.FullName;
        }
        return null;
    }

    private static string EscapePowerShellSingleQuotedValue(string value) =>
        value.Replace("'", "''", StringComparison.Ordinal);
}
