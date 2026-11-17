namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>Finds the conventional sibling ExTool report as a UI convenience hint.</summary>
public static class InstallationReportPathHint
{
    public static string Find(string? startingDirectory = null)
    {
        var current = Path.GetFullPath(startingDirectory ?? AppContext.BaseDirectory);
        for (var depth = 0; depth < 8; depth++)
        {
            var candidate = Path.GetFullPath(Path.Combine(current, "..", "CircuitWeave ExTool", "installation-report.json"));
            if (PathHintProbe.ExistsOrInaccessible(candidate)) return candidate;
            var parent = Directory.GetParent(current)?.FullName;
            if (parent is null || string.Equals(parent, current, OperatingSystem.IsWindows()
                    ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)) break;
            current = parent;
        }
        return "";
    }

    /// <summary>Finds a nearby local profile as a hint, never as launch approval.</summary>
    public static string FindProfile(string? startingDirectory = null, string? userProfilePathOverride = null)
        => FindProfileCore(startingDirectory, userProfilePathOverride,
            candidate => PathHintProbe.ExistsOrInaccessible(candidate));

    internal static string FindProfileCore(string? startingDirectory, string? userProfilePathOverride,
        Func<string, bool> candidateAvailable)
    {
        var userProfile = userProfilePathOverride ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "CircuitWeaveStudio", "external-tools.local.json");
        if (candidateAvailable(userProfile)) return userProfile;
        var start = Path.GetFullPath(startingDirectory ?? AppContext.BaseDirectory);
        var current = start;
        for (var depth = 0; depth < 8; depth++)
        {
            var candidate = Path.Combine(current, "config", "external-tools.local.json");
            if (candidateAvailable(candidate)) return candidate;
            var parent = Directory.GetParent(current)?.FullName;
            if (parent is null || string.Equals(parent, current, OperatingSystem.IsWindows()
                    ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)) break;
            current = parent;
        }
        return userProfile;
    }
}
