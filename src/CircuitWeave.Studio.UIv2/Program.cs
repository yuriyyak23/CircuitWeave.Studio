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
    internal static string? InitialToolProfile { get; set; }
    internal static string? Error { get; set; }
    internal static UiUserPreferences Preferences { get; set; } = UiUserPreferences.Default;

    internal static void ResolveArguments(IReadOnlyList<string> args)
    {
        List<string> projectArguments = new List<string>();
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
            else projectArguments.Add(args[i]);
        }
        InitialProject = ResolveProject(projectArguments);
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
            throw new ArgumentException("Usage: UIv2 [--project <absolute publication or Studio solution path>]");

        if (!Path.IsPathFullyQualified(path) ||
            (!Path.GetFileName(path).Equals("studio.project.json", StringComparison.OrdinalIgnoreCase) &&
                !StudioSolutionFile.HasSolutionExtension(path)))
            throw new ArgumentException("Choose an absolute path to studio.project.json, .cwsolution or .cwproject.");
        return Path.GetFullPath(path);
    }
}
