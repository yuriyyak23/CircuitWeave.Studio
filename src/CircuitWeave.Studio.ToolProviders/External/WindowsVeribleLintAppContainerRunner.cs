using System.Runtime.Versioning;
namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>Fixed lint actions in a capability-free Windows x64 AppContainer.</summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsVeribleLintAppContainerRunner : IToolProcessRunner
{
    private static readonly string[] LintArguments = ["--ruleset=default", "--rules=-module-filename",
        "--rules_config_search=false", "--autofix=no", "--lint_fatal=false", "--parse_fatal=false", "input.sv"];
    public Task<ToolProcessResult> RunAsync(ToolLaunchSpec launch, CancellationToken cancellationToken)
    {
        string args;
        if (launch.Arguments.SequenceEqual(new[] { "--version" }, StringComparer.Ordinal)) args = "--version";
        else if (launch.Arguments.SequenceEqual(LintArguments, StringComparer.Ordinal))
            args = "--ruleset=default --rules=-module-filename --rules_config_search=false --autofix=no --lint_fatal=false --parse_fatal=false input.sv";
        else throw new InvalidDataException("Only the fixed Verible version and lint actions are allowed.");
        return WindowsPinnedToolAppContainer.RunAsync(launch, "verible-verilog-lint.exe", "cw-verible-", args, cancellationToken);
    }
}
