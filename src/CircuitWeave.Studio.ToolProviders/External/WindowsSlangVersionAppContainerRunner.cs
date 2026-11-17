using System.Runtime.Versioning;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>Only the pinned slang-server version query, under the same isolation as its session.</summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsSlangVersionAppContainerRunner : IToolProcessRunner
{
    public Task<ToolProcessResult> RunAsync(ToolLaunchSpec launch, CancellationToken cancellationToken)
    {
        if (!launch.Arguments.SequenceEqual(new[] { "--version" }, StringComparer.Ordinal))
            throw new InvalidDataException("Only the fixed slang-server version query is allowed.");
        return WindowsPinnedToolAppContainer.RunAsync(launch, "slang-server.exe", "cw-slang-", "--version", cancellationToken);
    }
}
