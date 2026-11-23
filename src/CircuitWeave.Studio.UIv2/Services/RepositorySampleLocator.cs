namespace CircuitWeave.Studio.UIv2.Services;

/// <summary>
/// Finds the optional HybridCPU repository fixture in a source checkout. The
/// discovered manifest remains untrusted input and must go through the normal
/// StudioWorkspaceLoader before it is shown.
/// </summary>
public static class RepositorySampleLocator
{
    public const string ExpectedProjectId = "hybridcpu-studio-examples";

    public static bool HasExpectedProjectId(string? projectId) =>
        string.Equals(projectId, ExpectedProjectId, StringComparison.Ordinal);

    public static string? Find(string startDirectory)
    {
        if (string.IsNullOrWhiteSpace(startDirectory)) return null;

        DirectoryInfo? directory;
        try { directory = new DirectoryInfo(Path.GetFullPath(startDirectory)); }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException)
        { return null; }

        // Packaged builds carry the explicitly labeled fixture next to the app.
        // It is still untrusted and is admitted only by the regular project loader.
        try
        {
            string packagedManifest = Path.Combine(directory.FullName, "samples", "HybridCPU", "studio.project.json");
            if (File.Exists(packagedManifest)) return Path.GetFullPath(packagedManifest);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            // Fall through to source-checkout discovery or unavailable state.
        }

        while (directory is not null)
        {
            string projectMarker = Path.Combine(directory.FullName, "src", "CircuitWeave.Studio.UIv2",
                "CircuitWeave.Studio.UIv2.csproj");
            string manifest = Path.Combine(directory.FullName, "samples", "HybridCPU", "studio.project.json");
            try
            {
                if (File.Exists(projectMarker) && File.Exists(manifest))
                    return Path.GetFullPath(manifest);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                // A non-readable ancestor is not a usable sample source.
            }
            directory = directory.Parent;
        }

        return null;
    }
}
