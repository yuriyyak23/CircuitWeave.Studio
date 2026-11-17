namespace CircuitWeave.Studio.Model;

/// <summary>Explicit startup paths supplied by the local operator, not by a project artifact.</summary>
public sealed record StudioStartupSelection(string? ProjectPath, string? ExternalToolsProfilePath);

public static class StudioStartupCommandLine
{
    public const string ExternalToolsProfileOption = "--external-tools-profile";
    public const string Usage = "CircuitWeave Studio [--project <studio.project.json> | <studio.project.json>] " +
        "[--external-tools-profile <absolute-local-path>]";
    public const string InvalidArgumentsMessage = "Invalid startup options. Usage: " + Usage +
        ". No external-tools profile was loaded and no tools were inspected or launched.";

    public static StudioStartupSelection Resolve(IReadOnlyList<string> arguments,
        string? projectEnvironmentPath, string? lastValidatedProjectPath)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        List<string> projectArguments = new List<string>(2);
        string? profilePath = null;
        bool profileSpecified = false;
        for (int index = 0; index < arguments.Count; index++)
        {
            string argument = arguments[index];
            if (argument == "--project")
            {
                if (index + 1 >= arguments.Count)
                    throw new ArgumentException("A project manifest path must follow --project.");
                projectArguments.Add(argument);
                projectArguments.Add(arguments[++index]);
                continue;
            }

            if (argument == ExternalToolsProfileOption)
            {
                if (profileSpecified)
                    throw new ArgumentException("The external-tools profile option may appear only once.");
                profileSpecified = true;
                if (index + 1 >= arguments.Count)
                    throw new ArgumentException("A profile path must follow --external-tools-profile.");
                profilePath = NormalizeProfilePath(arguments[++index]);
                continue;
            }

            if (argument.StartsWith("--", StringComparison.Ordinal))
                throw new ArgumentException("Unsupported Studio startup option.");
            projectArguments.Add(argument);
        }

        if (projectArguments.Count > 2)
            throw new ArgumentException("Specify only one Studio project manifest.");
        string? projectPath = StudioStartupProject.Resolve(projectArguments,
            projectEnvironmentPath, lastValidatedProjectPath);
        return new StudioStartupSelection(projectPath, profilePath);
    }

    private static string NormalizeProfilePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Length > 4096 || path.Any(char.IsControl) ||
            !Path.IsPathFullyQualified(path) || string.IsNullOrEmpty(Path.GetFileName(path)))
            throw new ArgumentException("An absolute, bounded external-tools profile path is required.");
        string canonical = Path.GetFullPath(path);
        StringComparison comparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (!string.Equals(Path.TrimEndingDirectorySeparator(path),
                Path.TrimEndingDirectorySeparator(canonical), comparison))
            throw new ArgumentException("A canonical external-tools profile path is required.");
        if (OperatingSystem.IsWindows() &&
            (canonical.StartsWith(@"\\", StringComparison.Ordinal) ||
             canonical.AsSpan(Path.GetPathRoot(canonical)!.Length).Contains(':')))
            throw new ArgumentException("Only local external-tools profile paths are supported.");
        return canonical;
    }
}
