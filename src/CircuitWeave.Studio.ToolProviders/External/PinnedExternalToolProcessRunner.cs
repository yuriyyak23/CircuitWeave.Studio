// SPDX-License-Identifier: GPL-3.0-only
using System.Runtime.InteropServices;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>
/// Keeps profile-pinned Verible and Slang actions on their fixed AppContainer runners while other
/// approved host providers use the ordinary bounded runner. Unknown Verible-looking paths
/// fail closed instead of falling through to an unrestricted process launcher.
/// </summary>
internal sealed class PinnedExternalToolProcessRunner : IToolProcessRunner
{
    private readonly string? _lintPath;
    private readonly string? _formatPath;
    private readonly YosysRuntimeProfile? _yosysRuntime;
    private readonly GtkWaveRuntimeProfile? _gtkWaveRuntime;
    private readonly GtkWavePreviewTokenStore? _gtkWaveTokens;
    private readonly GtkWaveJobLifetime? _viewerJobs;
    private readonly string? _slangPath;
    private readonly VvpRuntimeProfile? _vvpRuntime;
    private readonly string? _vvpPath;
    private readonly VerilatorRuntimeProfile? _verilatorRuntime;
    private readonly string? _verilatorPath;
    private readonly IverilogRuntimeProfile? _iverilogRuntime;
    private readonly string? _iverilogPath;
    private readonly NextpnrIce40RuntimeProfile? _nextpnrIce40Runtime;
    private readonly string? _nextpnrIce40Path;
    private readonly IToolProcessRunner _fallback = new BoundedProcessRunner();

    public PinnedExternalToolProcessRunner(string? lintPath, string? formatPath,
        YosysRuntimeProfile? yosysRuntime = null, GtkWaveRuntimeProfile? gtkWaveRuntime = null,
        GtkWavePreviewTokenStore? gtkWaveTokens = null, string? slangPath = null,
        VvpRuntimeProfile? vvpRuntime = null, VerilatorRuntimeProfile? verilatorRuntime = null,
        IverilogRuntimeProfile? iverilogRuntime = null,
        NextpnrIce40RuntimeProfile? nextpnrIce40Runtime = null, GtkWaveJobLifetime? viewerJobs = null)
    {
        _lintPath = CanonicalOptional(lintPath);
        _formatPath = CanonicalOptional(formatPath);
        _yosysRuntime = yosysRuntime;
        _gtkWaveRuntime = gtkWaveRuntime;
        _gtkWaveTokens = gtkWaveTokens;
        _viewerJobs = viewerJobs;
        _slangPath = CanonicalOptional(slangPath);
        _vvpRuntime = vvpRuntime;
        _vvpPath = vvpRuntime is null ? null : SafeToolPaths.RequireCanonicalAbsolute(
            Path.Combine(vvpRuntime.BinDirectory, "vvp.exe"));
        _verilatorRuntime = verilatorRuntime;
        _verilatorPath = verilatorRuntime is null ? null : SafeToolPaths.RequireCanonicalAbsolute(
            Path.Combine(verilatorRuntime.BinDirectory, "verilator_bin.exe"));
        _iverilogRuntime = iverilogRuntime;
        _iverilogPath = iverilogRuntime is null ? null : SafeToolPaths.RequireCanonicalAbsolute(
            Path.Combine(iverilogRuntime.SuiteRoot, "bin", "iverilog.exe"));
        _nextpnrIce40Runtime = nextpnrIce40Runtime;
        _nextpnrIce40Path = nextpnrIce40Runtime is null ? null : SafeToolPaths.RequireCanonicalAbsolute(
            Path.Combine(nextpnrIce40Runtime.SuiteRoot, "bin", "nextpnr-ice40.exe"));
    }

    public Task<ToolProcessResult> RunAsync(ToolLaunchSpec launch, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(launch);
        string executable = SafeToolPaths.RequireCanonicalAbsolute(launch.ExecutablePath);
        string fileName = Path.GetFileName(executable);
        if (fileName.Equals("iverilog.exe", StringComparison.OrdinalIgnoreCase))
        {
            if (_iverilogRuntime is null || _iverilogPath is null || !SafeToolPaths.Equal(executable, _iverilogPath) ||
                !(launch.Arguments.SequenceEqual(["-V"], StringComparer.Ordinal) ||
                  launch.Arguments.SequenceEqual(IverilogSyntaxCheck.CompileAction.ExactArguments, StringComparer.Ordinal)))
                throw new UnauthorizedAccessException("Only configured Icarus -V and compile-only actions are registered.");
            if (!OperatingSystem.IsWindows() || RuntimeInformation.OSArchitecture != Architecture.X64)
                throw new PlatformNotSupportedException("Icarus requires its Windows x64 AppContainer runner.");
            return new WindowsIverilogVersionAppContainerRunner(executable, _iverilogRuntime)
                .RunAsync(launch, cancellationToken);
        }
        if (fileName.Equals("nextpnr-ice40.exe", StringComparison.OrdinalIgnoreCase))
        {
            if (_nextpnrIce40Runtime is null || _nextpnrIce40Path is null ||
                !SafeToolPaths.Equal(executable, _nextpnrIce40Path) ||
                !launch.Arguments.SequenceEqual(["--version"], StringComparer.Ordinal))
                throw new UnauthorizedAccessException("Only the configured nextpnr-ice40 --version action is registered.");
            if (!OperatingSystem.IsWindows() || RuntimeInformation.OSArchitecture != Architecture.X64)
                throw new PlatformNotSupportedException("nextpnr-ice40 version inspection requires its Windows x64 AppContainer runner.");
            return new WindowsNextpnrIce40VersionAppContainerRunner(executable, _nextpnrIce40Runtime)
                .RunAsync(launch, cancellationToken);
        }
        if (fileName.Equals("slang-server.exe", StringComparison.OrdinalIgnoreCase))
        {
            if (_slangPath is null || !SafeToolPaths.Equal(executable, _slangPath) ||
                !launch.Arguments.SequenceEqual(["--version"], StringComparer.Ordinal))
                throw new UnauthorizedAccessException("Only the configured slang-server version inspection is registered.");
            if (!OperatingSystem.IsWindows() || RuntimeInformation.OSArchitecture != Architecture.X64)
                throw new PlatformNotSupportedException("Slang version inspection requires its Windows x64 AppContainer runner.");
            return new WindowsSlangVersionAppContainerRunner().RunAsync(launch, cancellationToken);
        }
        if (fileName.Equals("vvp.exe", StringComparison.OrdinalIgnoreCase))
        {
            if (_vvpRuntime is null || _vvpPath is null || !SafeToolPaths.Equal(executable, _vvpPath) ||
                !launch.Arguments.SequenceEqual(["-V"], StringComparer.Ordinal))
                throw new UnauthorizedAccessException("Only the configured vvp -V version inspection is registered.");
            if (!OperatingSystem.IsWindows() || RuntimeInformation.OSArchitecture != Architecture.X64)
                throw new PlatformNotSupportedException("vvp version inspection requires its Windows x64 AppContainer runner.");
            return new WindowsVvpVersionAppContainerRunner(executable, _vvpRuntime)
                .RunAsync(launch, cancellationToken);
        }
        if (fileName.Equals("verilator_bin.exe", StringComparison.OrdinalIgnoreCase))
        {
            if (_verilatorRuntime is null || _verilatorPath is null || !SafeToolPaths.Equal(executable, _verilatorPath) ||
                !launch.Arguments.SequenceEqual(["--version"], StringComparer.Ordinal))
                throw new UnauthorizedAccessException("Only the configured Verilator --version observation is registered.");
            if (!OperatingSystem.IsWindows() || RuntimeInformation.OSArchitecture != Architecture.X64)
                throw new PlatformNotSupportedException("Verilator version inspection requires its Windows x64 AppContainer runner.");
            return new WindowsVerilatorVersionAppContainerRunner(executable, _verilatorRuntime)
                .RunAsync(launch, cancellationToken);
        }
        if (fileName.Equals("verible-verilog-lint.exe", StringComparison.OrdinalIgnoreCase))
        {
            if (_lintPath is null || !SafeToolPaths.Equal(executable, _lintPath))
                throw new UnauthorizedAccessException("Unregistered Verible lint executable path.");
            if (!OperatingSystem.IsWindows() || RuntimeInformation.OSArchitecture != Architecture.X64)
                throw new PlatformNotSupportedException("Verible requires its Windows x64 AppContainer runner.");
            return new WindowsVeribleLintAppContainerRunner().RunAsync(launch, cancellationToken);
        }
        if (fileName.Equals("verible-verilog-format.exe", StringComparison.OrdinalIgnoreCase))
        {
            if (_formatPath is null || !SafeToolPaths.Equal(executable, _formatPath))
                throw new UnauthorizedAccessException("Unregistered Verible formatter executable path.");
            if (!OperatingSystem.IsWindows() || RuntimeInformation.OSArchitecture != Architecture.X64)
                throw new PlatformNotSupportedException("Verible requires its Windows x64 AppContainer runner.");
            return new WindowsVeribleFormatAppContainerRunner().RunAsync(launch, cancellationToken);
        }
        if (fileName.Equals("yosys.exe", StringComparison.OrdinalIgnoreCase))
        {
            if (_yosysRuntime is null || launch.Arguments.Count != 1 || launch.Arguments[0] != "-V" ||
                !SafeToolPaths.Equal(Path.GetDirectoryName(Path.GetDirectoryName(executable)!)!,
                    Path.GetDirectoryName(_yosysRuntime.LibraryDirectory)!))
                throw new UnauthorizedAccessException("Only the configured Yosys version probe is registered.");
            return RunYosysVersionAsync(launch, executable, cancellationToken);
        }
        if (fileName.Equals("gtkwave.exe", StringComparison.OrdinalIgnoreCase))
        {
            if (_gtkWaveRuntime is null || _gtkWaveTokens is null ||
                !(launch.Arguments.SequenceEqual(["--version"]) ||
                  launch.Arguments.Count == 2 && launch.Arguments[0] == "--open-token" &&
                  System.Text.RegularExpressions.Regex.IsMatch(launch.Arguments[1], "\\A[0-9A-F]{64}\\z")))
                throw new UnauthorizedAccessException("Only registered GTKWave version and opaque-preview actions are allowed.");
            return RunGtkWaveAsync(launch, executable, cancellationToken);
        }
        return _fallback.RunAsync(launch, cancellationToken);
    }

    private async Task<ToolProcessResult> RunGtkWaveAsync(ToolLaunchSpec launch, string executable,
        CancellationToken token)
    {
        if (!OperatingSystem.IsWindows() || RuntimeInformation.OSArchitecture != Architecture.X64)
            throw new PlatformNotSupportedException("GTKWave handoff requires Windows x64.");
        GtkWaveRuntimeSnapshot snapshot = await GtkWaveRuntimeSnapshot.CaptureAsync(
            executable, _gtkWaveRuntime!.LibraryDirectory, token);
        if (!string.Equals(snapshot.IdentitySha256, _gtkWaveRuntime.IdentitySha256, StringComparison.OrdinalIgnoreCase) ||
            snapshot.FileSha256.Count != _gtkWaveRuntime.FileSha256.Count ||
            !snapshot.FileSha256.All(x => _gtkWaveRuntime.FileSha256.TryGetValue(x.Key, out string? pin) &&
                string.Equals(pin, x.Value, StringComparison.OrdinalIgnoreCase)) ||
            !_gtkWaveRuntime.FileSha256.TryGetValue("bin/gtkwave.exe", out string? exePin) ||
            !string.Equals(exePin, launch.ExecutableSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("STALE: GTKWave runtime differs from the trusted profile.");
        return await new GtkWaveApprovedHandoff.GtkWaveBridgeRunner(snapshot, _gtkWaveTokens!, _viewerJobs)
            .RunAsync(launch, token);
    }

    private async Task<ToolProcessResult> RunYosysVersionAsync(ToolLaunchSpec launch, string executable,
        CancellationToken token)
    {
        if (!OperatingSystem.IsWindows() || !RuntimeInformation.OSArchitecture.Equals(Architecture.X64))
            throw new PlatformNotSupportedException("Pinned Yosys version inspection requires Windows x64.");
        YosysWindowsInstallation installation = await YosysWindowsInstallation.CaptureAsync(
            executable, _yosysRuntime!.LibraryDirectory, token);
        if (!installation.FileSha256.TryGetValue("yosys.exe", out string? expected) ||
            !string.Equals(expected, launch.ExecutableSha256, StringComparison.OrdinalIgnoreCase) ||
            installation.FileSha256.Count != _yosysRuntime.FileSha256.Count ||
            !installation.FileSha256.All(x => _yosysRuntime.FileSha256.TryGetValue(x.Key, out string? pin) &&
                string.Equals(pin, x.Value, StringComparison.OrdinalIgnoreCase)) ||
            !string.Equals(installation.IdentitySha256, _yosysRuntime.IdentitySha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("STALE: Yosys runtime differs from the trusted profile before launch.");

        string stage = Directory.CreateTempSubdirectory("cw-yosys-").FullName;
        try
        {
            AppContainerInputTreeManifest manifest = new AppContainerInputTreeManifest(
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase), [""]);
            ToolLaunchSpec confinedLaunch = new ToolLaunchSpec(executable, stage,
                [WindowsYosysAppContainerRunner.IdentityArgument(installation), "-V"],
                new Dictionary<string, string>(), launch.MaximumOutputBytesPerStream,
                launch.ExecutableSha256, launch.MaximumInputBytes, manifest);
            return await new WindowsYosysAppContainerRunner(installation).RunAsync(confinedLaunch, token);
        }
        finally
        {
            try { Directory.Delete(stage, recursive: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    private static string? CanonicalOptional(string? path) =>
        string.IsNullOrWhiteSpace(path) ? null : SafeToolPaths.RequireCanonicalAbsolute(path);
}
