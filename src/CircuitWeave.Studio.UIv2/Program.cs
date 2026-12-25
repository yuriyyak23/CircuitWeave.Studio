using CircuitWeave.Studio.Integration;
using Microsoft.UI.Reactor;
using CircuitWeave.Studio.UIv2.Settings;
using CircuitWeave.Studio.UIv2.Services;

namespace CircuitWeave.Studio.UIv2;

public static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
#if STUDIO_PROVISIONED_LOCAL_IMPORT
        RunWithLocalHost(args, (path, mode, profile, deliver, token) =>
            global::LiveLocalPublication.RunAsync(path, mode, profile, deliver, token));
#else
        Run(args, null);
#endif
    }

    /// <summary>Starts UIv2 with a Local route provisioned by the trusted deployment.</summary>
    public static void RunWithLocalHost(string[] args, LocalHardwareImport localHost)
    {
        ArgumentNullException.ThrowIfNull(localHost);
        Run(args, localHost);
    }

    /// <summary>The Host owns approval, the live lease and CAS. Delivery is awaited through UI commit.</summary>
    public delegate Task LocalHardwareImport(string projectPath, StudioCSharpHlsValidationMode mode, string profile,
        Func<StudioWorkspaceSession, StudioAppliedRunV2, Action, CancellationToken, Task> deliver,
        CancellationToken token);

    private static void Run(string[] args, LocalHardwareImport? localHost)
    {
        try
        {
            StartupOptions.ResolveArguments(args);
        }
        catch (ArgumentException ex)
        {
            StartupOptions.Error = ex.Message;
            StartupOptions.InitialProject = null;
            StartupOptions.InitialProjectSha256 = null;
            StartupOptions.InitialCSharpHlsRootId = null;
            StartupOptions.InitialToolProfile = null;
        }

        StartupOptions.Preferences = UiPreferenceStore.Load();
        StartupOptions.LocalHost = localHost;
        ReactorApp.Run<Application.StudioRoot>(new WindowSpec
        {
            Title = "CircuitWeave Studio — UIv2",
            MinWidth = 680,
            MinHeight = 360
        }, _ => { });
    }
}

internal static class StartupOptions
{
    internal static Program.LocalHardwareImport? LocalHost { get; set; }
    internal static string? InitialProject { get; set; }
    internal static string? InitialProjectSha256 { get; set; }
    internal static string? InitialCSharpHlsRootId { get; set; }
    internal static string? InitialToolProfile { get; set; }
    internal static string? Error { get; set; }
    internal static UiUserPreferences Preferences { get; set; } = UiUserPreferences.Default;

    internal static void ResolveArguments(IReadOnlyList<string> args)
    {
        List<string> projectArguments = new List<string>();
        string? projectSha256 = null;
        string? csharpRootId = null;
        for (int i = 0; i < args.Count; i++)
        {
            if (args[i] == "--external-tools-profile")
            {
                if (InitialToolProfile is not null || ++i >= args.Count ||
                    !Path.IsPathFullyQualified(args[i]) ||
                    !Path.GetExtension(args[i]).Equals(".json", StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("A single absolute --external-tools-profile <local.json> is required.");
                InitialToolProfile = Path.GetFullPath(args[i]);
            }
            else if (args[i] == "--project-sha256")
            {
                if (projectSha256 is not null || ++i >= args.Count ||
                    args[i].Length != 64 || !args[i].All(char.IsAsciiHexDigit))
                    throw new ArgumentException("A single --project-sha256 <64-hex manifest SHA-256> is required.");
                projectSha256 = args[i];
            }
            else if (args[i] == "--csharp-root-id")
            {
                if (csharpRootId is not null || ++i >= args.Count ||
                    args[i].Length is < 1 or > 256 || args[i].Any(c => char.IsControl(c) || char.IsWhiteSpace(c)))
                    throw new ArgumentException("A single --csharp-root-id <bounded exact root ID> is required.");
                csharpRootId = args[i];
            }
            else projectArguments.Add(args[i]);
        }
        InitialProject = ResolveProject(projectArguments);
        if (projectSha256 is not null && InitialProject is null)
            throw new ArgumentException("--project-sha256 requires --project <absolute studio.project.json>.");
        if (projectSha256 is not null &&
            !Path.GetFileName(InitialProject).Equals("studio.project.json", StringComparison.OrdinalIgnoreCase) &&
            !StudioSolutionFile.HasSolutionExtension(InitialProject))
            throw new ArgumentException("--project-sha256 requires a publication manifest or Studio solution.");
        InitialProjectSha256 = projectSha256?.ToLowerInvariant();
        if (csharpRootId is not null && (InitialProject is null || projectSha256 is null))
            throw new ArgumentException("--csharp-root-id requires a project and independently pinned --project-sha256.");
        InitialCSharpHlsRootId = csharpRootId;
    }

    internal static string? ResolveProject(IReadOnlyList<string> args)
    {
        if (args.Count == 0) return null;
        string path;
        if (args.Count == 2 && args[0] == "--project")
            path = args[1];
        else if (args.Count == 1 && !args[0].StartsWith("-", StringComparison.Ordinal))
            path = args[0];
        else
            throw new ArgumentException("Usage: UIv2 [--project <absolute publication or Studio solution path>] [--project-sha256 <64-hex manifest SHA-256>] [--csharp-root-id <exact indexed root ID>]");

        if (!Path.IsPathFullyQualified(path) ||
            (!Path.GetFileName(path).Equals("studio.project.json", StringComparison.OrdinalIgnoreCase) &&
                !StudioSolutionFile.HasSolutionExtension(path)))
            throw new ArgumentException("Choose an absolute path to studio.project.json, .cwsolution or .cwproject.");
        return Path.GetFullPath(path);
    }
}
