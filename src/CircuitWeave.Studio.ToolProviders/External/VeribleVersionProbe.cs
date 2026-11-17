// SPDX-License-Identifier: GPL-3.0-only
using System.Runtime.InteropServices;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.ToolProviders.External;

public sealed record VeribleVersionProbeReceipt(string ToolId, string ExpectedVersion,
    bool MatchesExpected, ToolRunStatus Status, string CapturedOutput, string Diagnostic,
    string? ExecutableSha256, string? InvocationSha256);

/// <summary>Explicit exact-version observation through the shared host registry and one-use bridge.</summary>
public sealed class VeribleVersionProbe(ExternalToolHostSession session)
{
    public async Task<VeribleVersionProbeReceipt> RunAsync(string toolId, bool userApproved,
        CancellationToken token = default)
    {
        if (!userApproved)
            return Blocked(toolId, "Explicit user approval is required.");
        if (session is null || toolId is not (VeribleLint.Id or VeribleFormat.Id) ||
            !session.Registry.TryGet(toolId, out ApprovedToolProvider? provider) ||
            !provider.Actions.TryGetValue("version", out ApprovedToolAction? action) ||
            action.ExactArguments.Count != 1 || action.ExactArguments[0] != "--version")
            return Blocked(toolId, session?.VeribleConfigurationProblem ??
                "The selected Verible tool is not registered in the trusted host session.");
        if (!OperatingSystem.IsWindows() || RuntimeInformation.OSArchitecture != Architecture.X64)
            return new(toolId, provider.VersionPin, false, ToolRunStatus.Blocked, "",
                "Blocked: Verible host actions require Windows x64 AppContainer confinement.", null, null);

        DirectoryInfo? stage = null;
        try
        {
            token.ThrowIfCancellationRequested();
            string temp = Path.TrimEndingDirectorySeparator(Path.GetTempPath());
            SafeToolPaths.CheckComponentsNoLinks(temp, directory: true);
            string prefix = toolId == VeribleLint.Id ? "cw-verible-" : "cw-verible-format-";
            stage = Directory.CreateTempSubdirectory(prefix);
            StudioToolRequest request = new(toolId, action.ExactArguments, stage.FullName, action.MaximumDuration);
            session.Bridge.ApprovalGate.ApproveOnce(request, action.Id, action.Permission);
            ToolExecutionReceipt result = await session.Bridge.Executor.RunDetailedAsync(request, token);
            string output = result.CapturedStdout + result.CapturedStderr;
            if (token.IsCancellationRequested || result.Status == ToolRunStatus.Cancelled)
                return new(toolId, provider.VersionPin, false, ToolRunStatus.Cancelled, output,
                    "Verible version inspection cancelled.", result.ExecutableSha256, result.InvocationSha256);
            if (result.Status != ToolRunStatus.CompletedUnqualified)
                return new(toolId, provider.VersionPin, false, result.Status, output, result.Diagnostic,
                    result.ExecutableSha256, result.InvocationSha256);

            string firstLine = result.CapturedStdout.Split('\n', 2)[0].TrimEnd('\r');
            bool matches = !result.OutputTruncated && result.CapturedStderr.Length == 0 &&
                string.Equals(firstLine, "Version\t" + provider.VersionPin, StringComparison.Ordinal);
            return new(toolId, provider.VersionPin, matches,
                matches ? ToolRunStatus.CompletedUnqualified : ToolRunStatus.Blocked, output,
                matches ? "Observed expected Verible version; tool remains unqualified." :
                    "Blocked: Verible version output differs from the configured pin.",
                result.ExecutableSha256, result.InvocationSha256);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return new(toolId, provider.VersionPin, false, ToolRunStatus.Cancelled, "",
                "Verible version inspection cancelled.", null, null);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or
            UnauthorizedAccessException or InvalidOperationException or System.Security.SecurityException)
        {
            return new(toolId, provider.VersionPin, false, ToolRunStatus.Blocked, "",
                "Blocked: Verible version inspection failed (" + ex.GetType().Name + ").", null, null);
        }
        finally
        {
            try
            {
                if (stage is not null)
                {
                    SafeToolPaths.CheckComponentsNoLinks(stage.FullName, directory: true);
                    stage.Delete();
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    private static VeribleVersionProbeReceipt Blocked(string? toolId, string diagnostic) =>
        new(toolId ?? "", "", false, ToolRunStatus.Blocked, "", "Blocked: " + diagnostic, null, null);
}
