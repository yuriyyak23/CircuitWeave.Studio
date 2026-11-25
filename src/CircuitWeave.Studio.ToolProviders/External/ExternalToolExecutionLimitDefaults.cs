using CircuitWeave.Studio.ToolProviders;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>Default machine-local ceilings for the currently approved provider IDs.</summary>
public static class ExternalToolExecutionLimitDefaults
{
    public static IReadOnlyDictionary<string, ApprovedToolExecutionLimits> Create() =>
        new Dictionary<string, ApprovedToolExecutionLimits>(StringComparer.Ordinal)
        {
            ["circt"] = new(10_000, 65_536, 1_024, 1024 * 1024),
            ["circt-firtool"] = new(10_000, 65_536, 1_024, 1024 * 1024),
            ["graphviz"] = new(30_000, 1 * 1024 * 1024, 4 * 1024 * 1024, 4 * 1024 * 1024),
            ["gtkwave"] = new(60_000, 65_536, 65_536, 4 * 1024 * 1024),
            ["iverilog"] = new(20_000, 131_072, 1_024, 1_048_576),
            ["nextpnr-ice40"] = new(15_000, 16 * 1024, 1_024, 1 * 1024 * 1024),
            ["slang-server"] = new(120_000, 8 * 1024 * 1024, 112 * 1024 * 1024, 64 * 1024 * 1024),
            ["verible"] = new(10_000, 256 * 1024, 256 * 1024, 4 * 1024 * 1024),
            ["vvp"] = new(10_000, 65_536, 1_024, 1_048_576),
            ["verilator"] = new(15_000, 65_536, 1_024, 1_048_576),
            ["yosys"] = new(20_000, 1024 * 1024, 1024 * 1024, 64 * 1024 * 1024)
        };

    public static object CreateJsonShape() => new Dictionary<string, object>(StringComparer.Ordinal)
    {
        ["circt"] = new { maximumDurationMilliseconds = 10_000, maximumOutputBytesPerStream = 65_536,
            maximumInputBytes = 1_024, maximumArtifactBytes = 1024 * 1024 },
        ["circt-firtool"] = new { maximumDurationMilliseconds = 10_000, maximumOutputBytesPerStream = 65_536,
            maximumInputBytes = 1_024, maximumArtifactBytes = 1024 * 1024 },
        ["graphviz"] = new { maximumDurationMilliseconds = 30_000, maximumOutputBytesPerStream = 1_048_576,
            maximumInputBytes = 4_194_304, maximumArtifactBytes = 4_194_304 },
        ["gtkwave"] = new { maximumDurationMilliseconds = 60_000, maximumOutputBytesPerStream = 65_536,
            maximumInputBytes = 65_536, maximumArtifactBytes = 4 * 1024 * 1024 },
        ["iverilog"] = new { maximumDurationMilliseconds = 20_000, maximumOutputBytesPerStream = 131_072,
            maximumInputBytes = 1_024, maximumArtifactBytes = 1_048_576 },
        ["nextpnr-ice40"] = new { maximumDurationMilliseconds = 15_000, maximumOutputBytesPerStream = 16_384,
            maximumInputBytes = 1_024, maximumArtifactBytes = 1_048_576 },
        ["slang-server"] = new { maximumDurationMilliseconds = 120_000, maximumOutputBytesPerStream = 8 * 1024 * 1024,
            maximumInputBytes = 112 * 1024 * 1024, maximumArtifactBytes = 64 * 1024 * 1024 },
        ["verible"] = new { maximumDurationMilliseconds = 10_000, maximumOutputBytesPerStream = 256 * 1024,
            maximumInputBytes = 256 * 1024, maximumArtifactBytes = 4 * 1024 * 1024 },
        ["vvp"] = new { maximumDurationMilliseconds = 10_000, maximumOutputBytesPerStream = 65_536,
            maximumInputBytes = 1_024, maximumArtifactBytes = 1_048_576 },
        ["verilator"] = new { maximumDurationMilliseconds = 15_000, maximumOutputBytesPerStream = 65_536,
            maximumInputBytes = 1_024, maximumArtifactBytes = 1_048_576 },
        ["yosys"] = new { maximumDurationMilliseconds = 20_000, maximumOutputBytesPerStream = 1024 * 1024,
            maximumInputBytes = 1024 * 1024, maximumArtifactBytes = 64 * 1024 * 1024 }
    };
}
