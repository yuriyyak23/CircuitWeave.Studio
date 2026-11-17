namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>Finds the merged download report beside the external-tools installation as an untrusted inventory hint.</summary>
public static class ExternalDownloadReportPathHint
{
    public static string Find(string? startingDirectory = null)
    {
        string installationReport = InstallationReportPathHint.Find(startingDirectory);
        return FindBesideInstallationReport(installationReport);
    }

    /// <summary>Finds optional metadata beside the report selected by the local operator profile.</summary>
    public static string FindBesideInstallationReport(string? installationReportPath)
    {
        if (string.IsNullOrWhiteSpace(installationReportPath)) return "";
        string report = SafeToolPaths.RequireCanonicalAbsolute(installationReportPath);
        if (OperatingSystem.IsWindows() &&
            new DriveInfo(Path.GetPathRoot(report)!).DriveType == DriveType.Network)
            return "";
        string? root = Path.GetDirectoryName(report);
        if (string.IsNullOrWhiteSpace(root)) return "";
        string candidate = Path.Combine(root, "download-report.json");
        return PathHintProbe.ExistsOrInaccessible(candidate) ? Path.GetFullPath(candidate) : "";
    }
}
