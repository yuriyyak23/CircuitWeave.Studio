using System.Runtime.Versioning;
namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>Fixed formatter actions in a capability-free Windows x64 AppContainer.</summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsVeribleFormatAppContainerRunner : IToolProcessRunner
{
    public Task<ToolProcessResult> RunAsync(ToolLaunchSpec launch, CancellationToken cancellationToken)
    {
        string args;
        if (launch.Arguments.SequenceEqual(new[] { "--version" }, StringComparer.Ordinal)) args = "--version";
        else if (launch.Arguments.SequenceEqual(new[] { "--inplace=false", "--failsafe_success=false", "input.sv" }, StringComparer.Ordinal))
            args = "--inplace=false --failsafe_success=false input.sv";
        else throw new InvalidDataException("Only the fixed formatter version and preview actions are allowed.");
        return WindowsPinnedToolAppContainer.RunAsync(launch, "verible-verilog-format.exe", "cw-verible-format-", args, cancellationToken);
    }
}
