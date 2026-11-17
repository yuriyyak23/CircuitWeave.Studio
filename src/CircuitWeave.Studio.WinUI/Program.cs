using Microsoft.UI.Reactor;
using CircuitWeave.Studio.WinUI.DesignSystem;
using CircuitWeave.Studio.WinUI.Accessibility;
using CircuitWeave.Studio.WinUI.Shell;
using CircuitWeave.Studio.WinUI.Components.Onboarding;
using CircuitWeave.Studio.Model;
using CircuitWeave.Studio.ToolProviders.External;
using CircuitWeave.Studio.WinUI.Components.ExternalTools;
using System.Runtime.InteropServices;

namespace CircuitWeave.Studio.WinUI;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        if (args.Contains("--ux18-self-test", StringComparer.Ordinal))
        {
            Environment.ExitCode = Qa.Ux18SemanticSmoke.Run(Console.Out);
            return;
        }
        if (args.Contains("--ux00-self-test", StringComparer.Ordinal))
        {
            Environment.ExitCode = Ux00Smoke.Run(Console.Out);
            return;
        }
        if (args.Contains("--ux01-self-test", StringComparer.Ordinal))
        {
            Environment.ExitCode = Ux01Smoke.Run(Console.Out);
            return;
        }
        if (args.Contains("--ux02-self-test", StringComparer.Ordinal))
        {
            Environment.ExitCode = Components.Ux02Smoke.Run(Console.Out);
            return;
        }
        if (args.Contains("--ux11-self-test", StringComparer.Ordinal))
        {
            int toolCenterResult = ToolCenterSmoke.Run(Console.Out);
            int waveCruxResult = WaveCruxCsvCancellationSmoke.Run(Console.Out);
            int gtkWaveResult = GtkWavePanelCancellationSmoke.Run(Console.Out);
            Environment.ExitCode = toolCenterResult != 0 ? toolCenterResult :
                waveCruxResult != 0 ? waveCruxResult : gtkWaveResult;
            return;
        }
        if (args.Contains("--ux14-self-test", StringComparer.Ordinal))
        {
            Environment.ExitCode = Ux14Smoke.Run(Console.Out);
            return;
        }
        if (args.Contains("--ux16-self-test", StringComparer.Ordinal))
        {
            Environment.ExitCode = Ux16Smoke.Run(Console.Out);
            return;
        }
        if (args.Contains("--ux12-self-test", StringComparer.Ordinal))
        {
            Environment.ExitCode = Components.Ux12Smoke.Run(Console.Out);
            return;
        }
        StudioLaunchArguments.Layout = ShellLayoutStore.Load();
        StudioLaunchArguments.Appearance = StudioAppearanceStore.Load();
        StudioLaunchArguments.HintsEnabled = OnboardingHintsStore.ReadEnabled();
        // A real WinExe entry point; opening the solution must not select a class-library
        // as startup project. Reactor owns the native WinUI window and dispatcher.
        bool startupArgumentsValid = true;
        string? externalToolsProfileOverride = null;
        try
        {
            StudioStartupSelection selection = StudioStartupCommandLine.Resolve(args,
                Environment.GetEnvironmentVariable(StudioStartupProject.EnvironmentVariable),
                StudioRecentProjectStore.Read());
            StudioLaunchArguments.InitialProjectPath = selection.ProjectPath;
            externalToolsProfileOverride = selection.ExternalToolsProfilePath;
        }
        catch (ArgumentException)
        {
            startupArgumentsValid = false;
            StudioLaunchArguments.InitialError = StudioStartupCommandLine.InvalidArgumentsMessage;
        }
        try
        {
            if (!startupArgumentsValid)
            {
                StudioLaunchArguments.ExternalTools = new ExternalToolStartupSettings("", "", null,
                    Array.Empty<InstalledToolDeclaration>(), "Studio startup options are invalid.", false,
                    "", Array.Empty<DownloadedExternalArtifact>(), null);
                MessageBoxW(IntPtr.Zero, StudioStartupCommandLine.InvalidArgumentsMessage,
                    "CircuitWeave Studio · startup", 0x00000000 | 0x00000010);
            }
            else
            {
                if (OperatingSystem.IsWindows())
                {
                    try { _ = WindowsAppContainerRunRecovery.RecoverStaleRunsForCurrentUser(); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
                        System.Security.SecurityException or ArgumentException or InvalidDataException or
                        System.ComponentModel.Win32Exception)
                    {
                        // Recovery is exact-path and fail-closed. A protected or malformed journal
                        // must not prevent startup; runners retry recovery before each action.
                        System.Diagnostics.Trace.TraceWarning("AppContainer run recovery deferred: " + ex.Message);
                    }
                }
                ExternalToolStartupSettings settings = ExternalToolStartupSettingsLoader
                    .LoadAsync(profilePathOverride: externalToolsProfileOverride).GetAwaiter().GetResult();
                StudioLaunchArguments.ExternalTools = settings;
                if (settings.NeedsSetup)
                {
                    ExternalToolStartupRoute route = ExternalToolStartupRoute.ForSettings(
                        settings, AppContext.BaseDirectory);
                    StudioLaunchArguments.InitialToolPanel = route.Panel;
                    StudioLaunchArguments.InitialSetupGuidance = route.Guidance;
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or
            System.Text.Json.JsonException or NotSupportedException)
        {
            ExternalToolStartupRoute route = ExternalToolStartupRoute.ForFailure(error);
            StudioLaunchArguments.InitialToolPanel = route.Panel;
            StudioLaunchArguments.InitialSetupGuidance = route.Guidance;
        }
        ReactorApp.Run<StudioWorkbench>("CircuitWeave Studio", 1480, 920);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int MessageBoxW(IntPtr hWnd, string text, string caption, uint type);
}

internal static class StudioLaunchArguments
{
    public static string? InitialProjectPath { get; set; }
    public static string? InitialError { get; set; }
    public static ExternalToolStartupSettings? ExternalTools { get; set; }
    public static string InitialToolPanel { get; set; } = "";
    public static string? InitialSetupGuidance { get; set; }
    public static StudioAppearance Appearance { get; set; } = StudioAppearance.Default;
    public static bool HintsEnabled { get; set; } = true;
    public static ShellLayoutState Layout { get; set; } = ShellLayoutState.Default;
}

internal sealed record ExternalToolStartupRoute(string Panel, string Guidance)
{
    public static bool ShouldKeepInventoryOpen(string? guidance, bool dismissed, string? activePanel) =>
        !string.IsNullOrWhiteSpace(guidance) && !dismissed &&
        !string.Equals(activePanel, "inventory", StringComparison.Ordinal);

    public static ExternalToolStartupRoute ForSettings(ExternalToolStartupSettings settings,
        string applicationDirectory) =>
        new("inventory", ExternalToolSetupGuidance.BuildMessage(applicationDirectory, settings));

    public static ExternalToolStartupRoute ForFailure(Exception error) =>
        new("inventory", ExternalToolSetupDiagnostics.DescribeSettingsFailure(error) +
            " Studio opened local setup and inventory for review; no tool was launched.");
}
