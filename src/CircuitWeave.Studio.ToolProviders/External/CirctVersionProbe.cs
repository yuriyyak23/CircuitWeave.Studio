using System.Text.RegularExpressions;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.ToolProviders.External;

public sealed record CirctVersionProbeReceipt(ToolRunStatus Status, string ExpectedVersion,
    bool MatchesExpected, string CapturedOutput, string Diagnostic, string? ExecutableSha256,
    string? InvocationSha256);

/// <summary>Explicit fixed-argv CIRCT version inspection through the shared host-session bridge.</summary>
public sealed class CirctVersionProbe(ExternalToolHostSession session)
{
    public async Task<CirctVersionProbeReceipt> RunAsync(bool userApproved,
        CancellationToken token = default)
    {
        if (!userApproved)
            return new(ToolRunStatus.Blocked, "", false, "",
                "Blocked: explicit user approval is required.", null, null);

        if (session is null || session.CirctRuntime is null ||
            !session.Registry.TryGet("circt", out ApprovedToolProvider? provider) ||
            !provider.Actions.TryGetValue("version", out ApprovedToolAction? action) ||
            action.ExactArguments.Count != 1 || action.ExactArguments[0] != "--version" ||
            !Regex.IsMatch(provider.VersionPin, "\\A[A-Za-z0-9][A-Za-z0-9._+-]{0,63}\\z"))
            return new(ToolRunStatus.Blocked, "", false, "",
                "Blocked: " + (session?.CirctConfigurationProblem ??
                    "CIRCT profile/runtime is not registered in the trusted host session."), null, null);
        try
        {
            CirctRuntimeSnapshot snapshot = await CirctRuntimeSnapshot.CaptureAsync(
                provider.AbsoluteExecutablePath, session.CirctRuntime.LibraryDirectory, token);
            if (!Matches(snapshot, provider, session.CirctRuntime))
                return new(ToolRunStatus.Blocked, provider.VersionPin, false, "",
                    "Blocked: CIRCT runtime differs from the user profile pins.",
                    snapshot.FileSha256.GetValueOrDefault("circt-opt.exe"), null);
            await snapshot.RequireCurrentAsync(token);

            StudioToolRequest request = new("circt", action.ExactArguments,
                session.TrustedWorkingDirectory, action.MaximumDuration);
            session.Bridge.ApprovalGate.ApproveOnce(request, action.Id, action.Permission);
            ToolExecutionReceipt result = await session.Bridge.Executor.RunDetailedAsync(request, token);
            string output = result.CapturedStdout + result.CapturedStderr;
            if (token.IsCancellationRequested || result.Status == ToolRunStatus.Cancelled)
                return new(ToolRunStatus.Cancelled, provider.VersionPin, false, output,
                    "CIRCT version inspection cancelled.", result.ExecutableSha256, result.InvocationSha256);
            if (result.Status != ToolRunStatus.CompletedUnqualified)
                return new(result.Status, provider.VersionPin, false, output, result.Diagnostic,
                    result.ExecutableSha256, result.InvocationSha256);
            CirctRuntimeSnapshot after = await CirctRuntimeSnapshot.CaptureAsync(
                provider.AbsoluteExecutablePath, session.CirctRuntime.LibraryDirectory, token);
            if (!Matches(after, provider, session.CirctRuntime))
                return new(ToolRunStatus.Blocked, provider.VersionPin, false, output,
                    "Blocked: CIRCT runtime changed during version inspection.",
                    result.ExecutableSha256, result.InvocationSha256);
            bool matches = result.Status == ToolRunStatus.CompletedUnqualified && !result.OutputTruncated &&
                output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
                    .Any(line => line.Trim().Equals("CIRCT " + provider.VersionPin, StringComparison.Ordinal));
            string diagnostic = result.Status != ToolRunStatus.CompletedUnqualified ? result.Diagnostic :
                matches ? "Observed expected CIRCT version; runtime remains unqualified." :
                "Blocked: CIRCT version output did not match the pinned version label.";
            return new(result.Status == ToolRunStatus.CompletedUnqualified && !matches
                    ? ToolRunStatus.Blocked : result.Status,
                provider.VersionPin, matches, output, diagnostic, result.ExecutableSha256, result.InvocationSha256);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or
            UnauthorizedAccessException or InvalidOperationException or System.Security.SecurityException)
        {
            return new(ToolRunStatus.Blocked, provider.VersionPin, false, "",
                "Blocked: CIRCT version inspection failed (" + ex.GetType().Name + ").", null, null);
        }
    }

    private static bool Matches(CirctRuntimeSnapshot snapshot, ApprovedToolProvider provider,
        CirctRuntimeProfile runtime) =>
        string.Equals(snapshot.IdentitySha256, runtime.IdentitySha256, StringComparison.OrdinalIgnoreCase) &&
        snapshot.FileSha256.Count == runtime.FileSha256.Count &&
        snapshot.FileSha256.All(x => runtime.FileSha256.TryGetValue(x.Key, out string? hash) &&
            string.Equals(hash, x.Value, StringComparison.OrdinalIgnoreCase)) &&
        runtime.FileSha256.TryGetValue("circt-opt.exe", out string? executableHash) &&
        string.Equals(executableHash, provider.ExecutableSha256, StringComparison.OrdinalIgnoreCase);
}
