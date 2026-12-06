using CircuitWeave.Studio.Export.GraphLayouts;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>One trusted-session registry and approval bridge for profile-pinned host adapters.</summary>
public sealed class ExternalToolHostSession
{
    public ApprovedToolRegistry Registry { get; }
    public ApprovedToolBridge Bridge { get; }
    public string TrustedWorkingDirectory { get; }
    public GtkWaveRuntimeProfile? GtkWaveRuntime { get; }
    public string? GtkWaveConfigurationProblem { get; }
    public string? GraphvizConfigurationProblem { get; }
    public GraphvizRuntimeProfile? GraphvizRuntime { get; }
    public CirctRuntimeProfile? CirctRuntime { get; }
    public string? CirctConfigurationProblem { get; }
    public CirctFirtoolRuntimeProfile? CirctFirtoolRuntime { get; }
    public string? CirctFirtoolConfigurationProblem { get; }
    public YosysRuntimeProfile? YosysRuntime { get; }
    public string? YosysConfigurationProblem { get; }
    public VvpRuntimeProfile? VvpRuntime { get; }
    public string? VvpConfigurationProblem { get; }
    public VerilatorRuntimeProfile? VerilatorRuntime { get; }
    public string? VerilatorConfigurationProblem { get; }
    public IverilogRuntimeProfile? IverilogRuntime { get; }
    public string? IverilogConfigurationProblem { get; }
    public NextpnrIce40RuntimeProfile? NextpnrIce40Runtime { get; }
    public string? NextpnrIce40ConfigurationProblem { get; }
    public string? SlangConfigurationProblem { get; }
    public string? VeribleConfigurationProblem { get; }

    private ExternalToolHostSession(ApprovedToolRegistry registry, ApprovedToolBridge bridge,
        string trustedWorkingDirectory, string? graphvizConfigurationProblem,
        GtkWaveRuntimeProfile? gtkWaveRuntime, string? gtkWaveConfigurationProblem,
        GraphvizRuntimeProfile? graphvizRuntime,
        CirctRuntimeProfile? circtRuntime, CirctFirtoolRuntimeProfile? circtFirtoolRuntime,
        string? circtConfigurationProblem, string? circtFirtoolConfigurationProblem,
        string? veribleConfigurationProblem,
        YosysRuntimeProfile? yosysRuntime, string? yosysConfigurationProblem,
        VvpRuntimeProfile? vvpRuntime, string? vvpConfigurationProblem,
        VerilatorRuntimeProfile? verilatorRuntime, string? verilatorConfigurationProblem,
        IverilogRuntimeProfile? iverilogRuntime, string? iverilogConfigurationProblem,
        NextpnrIce40RuntimeProfile? nextpnrIce40Runtime, string? nextpnrIce40ConfigurationProblem,
        string? slangConfigurationProblem,
        GtkWavePreviewTokenStore gtkWavePreviewTokens)
    {
        Registry = registry;
        Bridge = bridge;
        TrustedWorkingDirectory = trustedWorkingDirectory;
        GtkWaveRuntime = gtkWaveRuntime;
        GtkWaveConfigurationProblem = gtkWaveConfigurationProblem;
        GraphvizConfigurationProblem = graphvizConfigurationProblem;
        GraphvizRuntime = graphvizRuntime;
        CirctRuntime = circtRuntime;
        CirctConfigurationProblem = circtConfigurationProblem;
        CirctFirtoolRuntime = circtFirtoolRuntime;
        CirctFirtoolConfigurationProblem = circtFirtoolConfigurationProblem;
        VeribleConfigurationProblem = veribleConfigurationProblem;
        YosysRuntime = yosysRuntime;
        YosysConfigurationProblem = yosysConfigurationProblem;
        VvpRuntime = vvpRuntime;
        VvpConfigurationProblem = vvpConfigurationProblem;
        VerilatorRuntime = verilatorRuntime;
        VerilatorConfigurationProblem = verilatorConfigurationProblem;
        IverilogRuntime = iverilogRuntime;
        IverilogConfigurationProblem = iverilogConfigurationProblem;
        NextpnrIce40Runtime = nextpnrIce40Runtime;
        NextpnrIce40ConfigurationProblem = nextpnrIce40ConfigurationProblem;
        SlangConfigurationProblem = slangConfigurationProblem;
        GtkWavePreviewTokens = gtkWavePreviewTokens;
    }

    internal GtkWavePreviewTokenStore GtkWavePreviewTokens { get; }

    /// <summary>
    /// Compose only the supported host actions from a local operator profile. Project and
    /// download metadata are not accepted. Construction is passive; it does not launch tools.
    /// </summary>
    public static ExternalToolHostSession Create(ExternalToolProfile profile,
        string trustedWorkingDirectory, IToolProcessRunner? processRunner = null,
        GtkWaveJobLifetime? viewerJobs = null)
    {
        ArgumentNullException.ThrowIfNull(profile);
        string workRoot = SafeToolPaths.RequireCanonicalAbsolute(trustedWorkingDirectory);
        SafeToolPaths.CheckComponentsNoLinks(workRoot, directory: true);

        List<ApprovedToolProvider> providers = [];
        ExternalToolProfileEntry? gtkWave = profile.Tools.SingleOrDefault(x =>
            x.Id.Equals("gtkwave", StringComparison.OrdinalIgnoreCase));
        GtkWaveRuntimeProfile? gtkWaveRuntime = profile.GtkWaveRuntime is { } gtkRuntimeSource
            ? gtkRuntimeSource with
            {
                FileSha256 = new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(
                    new Dictionary<string, string>(gtkRuntimeSource.FileSha256, StringComparer.Ordinal))
            }
            : null;
        string? gtkWaveProblem = gtkWave is not null && gtkWaveRuntime is null
            ? "GTKWave is pinned but its runtime file map is missing."
            : gtkWave is null && gtkWaveRuntime is not null
                ? "GTKWave runtime map is present but the executable pin is missing."
                : null;
        if (gtkWave is not null && gtkWaveRuntime is not null)
        {
            if (!Path.GetFileName(gtkWave.ExecutablePath).Equals("gtkwave.exe", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The GTKWave profile ID is pinned to gtkwave.exe.");
            string installRoot = Directory.GetParent(Path.GetDirectoryName(gtkWave.ExecutablePath)!)?.FullName ??
                throw new InvalidDataException("GTKWave executable has no package root.");
            providers.Add(new ApprovedToolProvider("gtkwave", gtkWave.Version,
                gtkWave.ExecutableSha256, installRoot, gtkWave.ExecutablePath,
                workRoot,
                [ExternalToolHostActions.GtkWaveVersion, ExternalToolHostActions.GtkWaveOpen]));
        }
        ExternalToolProfileEntry? graphviz = profile.Tools.SingleOrDefault(x =>
            x.Id.Equals("graphviz", StringComparison.OrdinalIgnoreCase));
        GraphvizRuntimeProfile? graphvizRuntime = profile.GraphvizRuntime;
        string? graphvizProblem = graphviz is null
            ? "Graphviz is not configured in the trusted external-tools profile."
            : graphvizRuntime is null
                ? "Graphviz is pinned but its runtime file map and GVBINDIR are missing."
            : null;
        if (graphviz is not null && graphvizRuntime is not null)
        {
            if (!Path.GetFileName(graphviz.ExecutablePath).Equals("dot.exe", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The graphviz profile ID is pinned to dot.exe.");
            string installRoot = Path.GetDirectoryName(graphviz.ExecutablePath)!;
            providers.Add(new ApprovedToolProvider("graphviz", graphviz.Version,
                graphviz.ExecutableSha256, installRoot, graphviz.ExecutablePath, workRoot,
                [ExternalToolHostActions.GraphvizVersion, ExternalToolHostActions.GraphvizRender],
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                { ["GVBINDIR"] = graphvizRuntime.PluginDirectory }));
        }
        else if (graphviz is null && graphvizRuntime is not null)
            graphvizProblem = "Graphviz runtime is present but the executable pin is missing.";

        ExternalToolProfileEntry? circt = profile.Tools.SingleOrDefault(x =>
            x.Id.Equals("circt", StringComparison.OrdinalIgnoreCase));
        CirctRuntimeProfile? circtRuntime = profile.CirctRuntime;
        string? circtProblem = circt is not null && circtRuntime is null
            ? "CIRCT is pinned but its runtime file map is missing."
            : circt is null && circtRuntime is not null
                ? "CIRCT runtime is present but the executable pin is missing."
                : null;
        if (circt is not null && circtRuntime is not null)
        {
            providers.Add(new ApprovedToolProvider("circt", circt.Version,
                circt.ExecutableSha256, circtRuntime.LibraryDirectory, circt.ExecutablePath,
                workRoot, [ExternalToolHostActions.CirctVersion]));
        }

        ExternalToolProfileEntry? circtFirtool = profile.Tools.SingleOrDefault(x =>
            x.Id.Equals("circt-firtool", StringComparison.OrdinalIgnoreCase));
        CirctFirtoolRuntimeProfile? circtFirtoolRuntime = profile.CirctFirtoolRuntime;
        string? circtFirtoolProblem = circtFirtool is not null && circtFirtoolRuntime is null
            ? "CIRCT firtool is pinned but its separate runtime file map is missing."
            : circtFirtool is null && circtFirtoolRuntime is not null
                ? "CIRCT firtool runtime map is present but the separate executable pin is missing."
                : circtFirtool is null
                    ? "CIRCT firtool is not configured as a separate pinned executable."
                    : null;
        if (circtFirtool is not null && circtFirtoolRuntime is not null)
        {
            if (!Path.GetFileName(circtFirtool.ExecutablePath).Equals("firtool.exe", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The circt-firtool profile ID is pinned only to firtool.exe.");
            providers.Add(new ApprovedToolProvider(CirctFirtoolVersionProbe.ProviderId,
                circtFirtool.Version, circtFirtool.ExecutableSha256,
                circtFirtoolRuntime.LibraryDirectory, circtFirtool.ExecutablePath, workRoot,
                [ExternalToolHostActions.CirctFirtoolVersion]));
        }

        ExternalToolProfileEntry? yosys = profile.Tools.SingleOrDefault(x =>
            x.Id.Equals("oss-cad-suite", StringComparison.OrdinalIgnoreCase));
        YosysRuntimeProfile? yosysRuntime = profile.YosysRuntime;
        string? yosysProblem = yosys is not null && yosysRuntime is null
            ? "Yosys is pinned but its fixed runtime file map is missing."
            : yosys is null && yosysRuntime is not null
                ? "Yosys runtime is present but the executable pin is missing."
                : yosysRuntime is not null && string.IsNullOrWhiteSpace(yosysRuntime.ExpectedVersion)
                    ? "Yosys runtime has no expected version pin."
                    : null;
        if (yosys is not null && yosysRuntime is not null && !string.IsNullOrWhiteSpace(yosysRuntime.ExpectedVersion))
        {
            if (!Path.GetFileName(yosys.ExecutablePath).Equals("yosys.exe", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The Yosys profile ID is pinned to yosys.exe.");
            string yosysRoot = Directory.GetParent(Path.GetDirectoryName(yosys.ExecutablePath)!)?.FullName ??
                throw new InvalidDataException("Yosys executable has no package root.");
            providers.Add(new ApprovedToolProvider("yosys", yosysRuntime.ExpectedVersion,
                yosys.ExecutableSha256, yosysRoot, yosys.ExecutablePath,
                workRoot, [ExternalToolHostActions.YosysVersion]));
        }

        ExternalToolProfileEntry? slang = profile.Tools.SingleOrDefault(x =>
            x.Id.Equals("slang-server", StringComparison.OrdinalIgnoreCase));
        string? slangProblem = slang is null ? "slang-server is not configured in the trusted external-tools profile." : null;
        if (slang is not null)
        {
            if (!Path.GetFileName(slang.ExecutablePath).Equals("slang-server.exe", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The slang-server profile ID is pinned to slang-server.exe.");
            providers.Add(new ApprovedToolProvider("slang-server", slang.Version,
                slang.ExecutableSha256, Path.GetDirectoryName(slang.ExecutablePath)!, slang.ExecutablePath,
                Path.TrimEndingDirectorySeparator(Path.GetTempPath()), [ExternalToolHostActions.SlangVersion]));
        }

        ExternalToolProfileEntry? vvp = profile.Tools.SingleOrDefault(x =>
            x.Id.Equals("vvp", StringComparison.OrdinalIgnoreCase));
        ExternalToolProfileEntry? ossCad = profile.Tools.SingleOrDefault(x =>
            x.Id.Equals("oss-cad-suite", StringComparison.OrdinalIgnoreCase));
        ExternalToolProfileEntry? iverilog = profile.Tools.SingleOrDefault(x =>
            x.Id.Equals("iverilog", StringComparison.OrdinalIgnoreCase));
        IverilogRuntimeProfile? iverilogRuntime = profile.IverilogRuntime;
        string? iverilogProblem = iverilog is not null && iverilogRuntime is null
            ? "Icarus is pinned but its fixed package support-tree map is missing."
            : iverilog is null && iverilogRuntime is not null
                ? "Icarus runtime map is present but the executable pin is missing."
                : null;
        if (iverilog is not null && iverilogRuntime is not null)
        {
            if (!Path.GetFileName(iverilog.ExecutablePath).Equals("iverilog.exe", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The Icarus profile ID is pinned only to iverilog.exe.");
            if (ossCad is not null && !string.Equals(iverilog.Version, ossCad.Version, StringComparison.Ordinal))
                throw new InvalidDataException("The Icarus profile entry must match the pinned OSS CAD Suite package release.");
            providers.Add(new ApprovedToolProvider("iverilog", iverilog.Version,
                iverilog.ExecutableSha256, iverilogRuntime.SuiteRoot, iverilog.ExecutablePath,
                Path.TrimEndingDirectorySeparator(Path.GetTempPath()),
                [ExternalToolHostActions.IverilogVersion, IverilogSyntaxCheck.CompileAction]));
        }
        VvpRuntimeProfile? vvpRuntime = profile.VvpRuntime;
        string? vvpProblem = vvp is not null && vvpRuntime is null
            ? "vvp is pinned but its separate runtime file map is missing."
            : vvp is null && vvpRuntime is not null
                ? "vvp runtime map is present but its executable pin is missing."
                : null;
        if (vvp is not null && vvpRuntime is not null)
        {
            if (!Path.GetFileName(vvp.ExecutablePath).Equals("vvp.exe", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The vvp profile ID is pinned only to vvp.exe.");
            if (ossCad is not null && !string.Equals(vvp.Version, ossCad.Version, StringComparison.Ordinal))
                throw new InvalidDataException("The vvp profile entry must match the pinned OSS CAD Suite package release.");
            providers.Add(new ApprovedToolProvider("vvp", vvp.Version,
                vvp.ExecutableSha256, Directory.GetParent(Path.GetDirectoryName(vvp.ExecutablePath)!)!.FullName,
                vvp.ExecutablePath, Path.TrimEndingDirectorySeparator(Path.GetTempPath()),
                [ExternalToolHostActions.VvpVersion]));
        }

        ExternalToolProfileEntry? verilator = profile.Tools.SingleOrDefault(x =>
            x.Id.Equals("verilator", StringComparison.OrdinalIgnoreCase));
        VerilatorRuntimeProfile? verilatorRuntime = profile.VerilatorRuntime;
        string? verilatorProblem = verilator is not null && verilatorRuntime is null
            ? "Verilator is pinned but its separate suite runtime file map is missing."
            : verilator is null && verilatorRuntime is not null
                ? "Verilator runtime map is present but its executable pin is missing."
                : null;
        if (verilator is not null && verilatorRuntime is not null)
        {
            if (!Path.GetFileName(verilator.ExecutablePath).Equals("verilator_bin.exe", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The verilator profile ID is pinned only to verilator_bin.exe.");
            if (ossCad is not null && !string.Equals(verilator.Version, ossCad.Version, StringComparison.Ordinal))
                throw new InvalidDataException("The Verilator profile entry must match the pinned OSS CAD Suite package release.");
            string suite = Directory.GetParent(verilatorRuntime.BinDirectory)?.FullName ??
                throw new InvalidDataException("Verilator executable has no suite root.");
            providers.Add(new ApprovedToolProvider("verilator", verilator.Version,
                verilator.ExecutableSha256, suite, verilator.ExecutablePath,
                Path.TrimEndingDirectorySeparator(Path.GetTempPath()),
                [ExternalToolHostActions.VerilatorVersion]));
        }

        ExternalToolProfileEntry? nextpnrIce40 = profile.Tools.SingleOrDefault(x =>
            x.Id.Equals("nextpnr-ice40", StringComparison.OrdinalIgnoreCase));
        NextpnrIce40RuntimeProfile? nextpnrRuntime = profile.NextpnrIce40Runtime;
        string? nextpnrProblem = nextpnrIce40 is not null && nextpnrRuntime is null
            ? "nextpnr-ice40 is pinned but its bounded runtime map is missing."
            : nextpnrIce40 is null && nextpnrRuntime is not null
                ? "nextpnr-ice40 runtime map is present but its executable pin is missing."
                : null;
        if (nextpnrIce40 is not null && nextpnrRuntime is not null)
        {
            string expectedExecutable = SafeToolPaths.RequireCanonicalAbsolute(
                Path.Combine(nextpnrRuntime.SuiteRoot, "bin", "nextpnr-ice40.exe"));
            if (!Path.GetFileName(nextpnrIce40.ExecutablePath).Equals("nextpnr-ice40.exe", StringComparison.OrdinalIgnoreCase) ||
                !SafeToolPaths.Equal(nextpnrIce40.ExecutablePath, expectedExecutable) ||
                !nextpnrRuntime.FileSha256.TryGetValue("bin/nextpnr-ice40.exe", out string? nextpnrExePin) ||
                !string.Equals(nextpnrExePin, nextpnrIce40.ExecutableSha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The nextpnr-ice40 profile pin must match the exact bounded runtime executable.");
            providers.Add(new ApprovedToolProvider("nextpnr-ice40", nextpnrIce40.Version,
                nextpnrIce40.ExecutableSha256, nextpnrRuntime.SuiteRoot, nextpnrIce40.ExecutablePath,
                workRoot,
                [ExternalToolHostActions.NextpnrIce40Version]));
        }

        ExternalToolProfileEntry? verible = profile.Tools.SingleOrDefault(x =>
            x.Id.Equals("verible", StringComparison.OrdinalIgnoreCase));
        ExternalToolProfileEntry? formatter = profile.Tools.SingleOrDefault(x =>
            x.Id.Equals("verible-format", StringComparison.OrdinalIgnoreCase));
        string? veribleProblem = null;
        string? lintPath = null;
        string? formatPath = null;
        if (verible is not null)
        {
            if (!Path.GetFileName(verible.ExecutablePath).Equals("verible-verilog-lint.exe", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The verible profile ID is pinned to verible-verilog-lint.exe.");
            lintPath = SafeToolPaths.RequireCanonicalAbsolute(verible.ExecutablePath);
            providers.Add(new ApprovedToolProvider(VeribleLint.Id, verible.Version,
                verible.ExecutableSha256, Path.GetDirectoryName(lintPath)!, lintPath,
                Path.TrimEndingDirectorySeparator(Path.GetTempPath()),
                [VeribleLint.VersionAction, VeribleLint.LintAction]));
        }
        if (formatter is not null)
        {
            if (!Path.GetFileName(formatter.ExecutablePath).Equals("verible-verilog-format.exe", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The verible-format profile ID is pinned to verible-verilog-format.exe.");
            formatPath = SafeToolPaths.RequireCanonicalAbsolute(formatter.ExecutablePath);
            bool sibling = verible is not null && SafeToolPaths.Equal(
                Path.GetDirectoryName(formatPath)!, Path.GetDirectoryName(lintPath!)!);
            bool matchingVersion = verible is not null && string.Equals(formatter.Version, verible.Version, StringComparison.Ordinal);
            if (!sibling || !matchingVersion)
            {
                formatPath = null;
                veribleProblem = !sibling
                    ? verible is null
                        ? "Verible formatter is pinned without a lint profile entry."
                        : "Verible formatter is not the profile-pinned lint sibling."
                    : "Verible formatter version differs from the profile-pinned lint version.";
            }
            else
            {
                providers.Add(new ApprovedToolProvider(VeribleFormat.Id, formatter.Version,
                    formatter.ExecutableSha256, Path.GetDirectoryName(formatPath)!, formatPath,
                    Path.TrimEndingDirectorySeparator(Path.GetTempPath()),
                    [VeribleFormat.VersionAction, VeribleFormat.FormatAction]));
            }
        }
        ApprovedToolRegistry registry = new ApprovedToolRegistry(providers);
        GtkWavePreviewTokenStore gtkWaveTokens = new GtkWavePreviewTokenStore();
        IToolProcessRunner runner = processRunner ?? new PinnedExternalToolProcessRunner(lintPath, formatPath,
            yosys is not null && yosysRuntime is not null ? yosysRuntime : null,
            gtkWave is not null && gtkWaveRuntime is not null ? gtkWaveRuntime : null, gtkWaveTokens,
            slang?.ExecutablePath, vvp is not null && vvpRuntime is not null ? vvpRuntime : null,
            verilator is not null && verilatorRuntime is not null ? verilatorRuntime : null,
            iverilog is not null && iverilogRuntime is not null ? iverilogRuntime : null,
            nextpnrIce40 is not null && nextpnrRuntime is not null ? nextpnrRuntime : null, viewerJobs);
        ApprovedToolBridge bridge = new ApprovedToolBridge(registry, runner,
            executionLimits: profile.ExecutionLimits ?? ExternalToolExecutionLimitDefaults.Create());
        return new ExternalToolHostSession(registry, bridge, workRoot, graphvizProblem, gtkWaveRuntime, gtkWaveProblem, graphvizRuntime,
            circt is not null && circtRuntime is not null ? circtRuntime : null,
            circtFirtool is not null && circtFirtoolRuntime is not null ? circtFirtoolRuntime : null,
            circtProblem, circtFirtoolProblem, veribleProblem,
            yosys is not null && yosysRuntime is not null ? yosysRuntime : null, yosysProblem,
            vvp is not null && vvpRuntime is not null ? vvpRuntime : null, vvpProblem,
            verilator is not null && verilatorRuntime is not null ? verilatorRuntime : null,
            verilatorProblem, iverilog is not null && iverilogRuntime is not null ? iverilogRuntime : null,
            iverilogProblem, nextpnrIce40 is not null && nextpnrRuntime is not null ? nextpnrRuntime : null,
            nextpnrProblem, slangProblem, gtkWaveTokens);
    }
}

internal static class ExternalToolHostActions
{
    internal static readonly ApprovedToolAction GraphvizVersion = new("version", "graph-layout",
        ["-V"], TimeSpan.FromSeconds(30), maximumOutputBytesPerStream: 16 * 1024,
        allowEmptyStdout: true);

    internal static readonly ApprovedToolAction GraphvizRender = new("render", "graph-layout",
        ["-Tsvg"], TimeSpan.FromSeconds(30), maximumOutputBytesPerStream: 1024 * 1024,
        maximumInputBytes: DeterministicGraphLayout.MaximumDotBytes);

    internal static readonly ApprovedToolAction CirctVersion = new("version", "circt-version",
        ["--version"], TimeSpan.FromSeconds(10), maximumOutputBytesPerStream: 16 * 1024);

    internal static readonly ApprovedToolAction CirctFirtoolVersion = new("version", "circt-firtool-version",
        ["--version"], TimeSpan.FromSeconds(10), maximumOutputBytesPerStream: 16 * 1024);

    internal static readonly ApprovedToolAction YosysVersion = new("version", "yosys-version",
        ["-V"], TimeSpan.FromSeconds(10), maximumOutputBytesPerStream: 16 * 1024);

    internal static readonly ApprovedToolAction VvpVersion = new("version", "vvp-version",
        ["-V"], TimeSpan.FromSeconds(10), maximumOutputBytesPerStream: 16 * 1024,
        allowEmptyStdout: true);

    internal static readonly ApprovedToolAction IverilogVersion = new("version", "iverilog-version",
        ["-V"], TimeSpan.FromSeconds(20), maximumOutputBytesPerStream: 64 * 1024,
        allowEmptyStdout: true);

    internal static readonly ApprovedToolAction VerilatorVersion = new("version", "verilator-version",
        ["--version"], TimeSpan.FromSeconds(15), maximumOutputBytesPerStream: 16 * 1024);

    internal static readonly ApprovedToolAction NextpnrIce40Version = new("version", "nextpnr-ice40-version",
        ["--version"], TimeSpan.FromSeconds(15), maximumOutputBytesPerStream: 16 * 1024);

    internal static readonly ApprovedToolAction SlangVersion = new("version", "slang-version",
        ["--version"], TimeSpan.FromSeconds(10), maximumOutputBytesPerStream: 16 * 1024);

    internal static readonly ApprovedToolAction GtkWaveVersion = new("version", "waveform-open",
        ["--version"], TimeSpan.FromSeconds(30), maximumOutputBytesPerStream: 65536,
        allowEmptyStdout: true);

    internal static readonly ApprovedToolAction GtkWaveOpen = new("open", "waveform-open",
        ["--open-token", "{token}"], TimeSpan.FromSeconds(60), maximumOutputBytesPerStream: 65536,
        argumentPolicy: ApprovedToolArgumentPolicy.GtkWavePreviewToken);
}
