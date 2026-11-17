using System.Text.RegularExpressions;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.ToolProviders.External;

public sealed record CirctFirtoolVersionProbeReceipt(ToolRunStatus Status,
    string ExpectedVersion, bool MatchesExpected, string CapturedOutput,
    string Diagnostic, string? ExecutableSha256, string? InvocationSha256);

/// <summary>Explicit fixed-argv firtool version inspection; separate identity from circt-opt.</summary>
public sealed class CirctFirtoolVersionProbe(ExternalToolHostSession session)
{
    public const string ProviderId = "circt-firtool";
    public const string ExpectedRelease = "firtool-1.163.0";

    public async Task<CirctFirtoolVersionProbeReceipt> RunAsync(bool userApproved,
        CancellationToken token = default)
    {
        if (!userApproved)
            return new(ToolRunStatus.Blocked, "", false, "",
                "Blocked: explicit user approval is required.", null, null);

        if (session is null || session.CirctFirtoolRuntime is null ||
            !session.Registry.TryGet(ProviderId, out ApprovedToolProvider? provider) ||
            !provider.Actions.TryGetValue("version", out ApprovedToolAction? action) ||
            action.ExactArguments.Count != 1 || action.ExactArguments[0] != "--version" ||
            !string.Equals(provider.VersionPin, ExpectedRelease, StringComparison.Ordinal) ||
            !Regex.IsMatch(provider.VersionPin, "\\A[A-Za-z0-9][A-Za-z0-9._+-]{0,63}\\z"))
            return new(ToolRunStatus.Blocked, "", false, "",
                "Blocked: " + (session?.CirctFirtoolConfigurationProblem ??
                    "firtool is not registered with its distinct executable/runtime profile."), null, null);

        try
        {
            CirctFirtoolRuntimeSnapshot snapshot = await CirctFirtoolRuntimeSnapshot.CaptureAsync(
                provider.AbsoluteExecutablePath, session.CirctFirtoolRuntime.LibraryDirectory, token);
            if (!Matches(snapshot, provider, session.CirctFirtoolRuntime))
                return new(ToolRunStatus.Blocked, provider.VersionPin, false, "",
                    "Blocked: firtool executable/runtime differs from the user profile pins.",
                    snapshot.FileSha256.GetValueOrDefault("firtool.exe"), null);
            await snapshot.RequireCurrentAsync(token);

            StudioToolRequest request = new(ProviderId, action.ExactArguments,
                session.TrustedWorkingDirectory, action.MaximumDuration);
            session.Bridge.ApprovalGate.ApproveOnce(request, action.Id, action.Permission);
            ToolExecutionReceipt result = await session.Bridge.Executor.RunDetailedAsync(request, token);
            string output = result.CapturedStdout + result.CapturedStderr;
            if (token.IsCancellationRequested || result.Status == ToolRunStatus.Cancelled)
                return new(ToolRunStatus.Cancelled, provider.VersionPin, false, output,
                    "firtool version inspection cancelled.", result.ExecutableSha256, result.InvocationSha256);
            if (result.Status != ToolRunStatus.CompletedUnqualified)
                return new(result.Status, provider.VersionPin, false, output, result.Diagnostic,
                    result.ExecutableSha256, result.InvocationSha256);

            CirctFirtoolRuntimeSnapshot after = await CirctFirtoolRuntimeSnapshot.CaptureAsync(
                provider.AbsoluteExecutablePath, session.CirctFirtoolRuntime.LibraryDirectory, token);
            if (!Matches(after, provider, session.CirctFirtoolRuntime))
                return new(ToolRunStatus.Blocked, provider.VersionPin, false, output,
                    "Blocked: firtool runtime changed during version inspection.",
                    result.ExecutableSha256, result.InvocationSha256);
            bool matches = !result.OutputTruncated && output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
                .Any(line => line.Trim().Equals("CIRCT " + provider.VersionPin, StringComparison.Ordinal));
            string diagnostic = matches
                ? "Observed expected firtool version; runtime remains unqualified."
                : "Blocked: firtool version output did not match the pinned release label.";
            return new(matches ? ToolRunStatus.CompletedUnqualified : ToolRunStatus.Blocked,
                provider.VersionPin, matches, output, diagnostic,
                result.ExecutableSha256, result.InvocationSha256);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or
            UnauthorizedAccessException or InvalidOperationException or System.Security.SecurityException)
        {
            return new(ToolRunStatus.Blocked, provider.VersionPin, false, "",
                "Blocked: firtool version inspection failed (" + ex.GetType().Name + ").", null, null);
        }
    }

    private static bool Matches(CirctFirtoolRuntimeSnapshot snapshot,
        ApprovedToolProvider provider, CirctFirtoolRuntimeProfile runtime) =>
        string.Equals(snapshot.IdentitySha256, runtime.IdentitySha256, StringComparison.OrdinalIgnoreCase) &&
        snapshot.FileSha256.Count == runtime.FileSha256.Count &&
        snapshot.FileSha256.All(item => runtime.FileSha256.TryGetValue(item.Key, out string? hash) &&
            string.Equals(hash, item.Value, StringComparison.OrdinalIgnoreCase)) &&
        runtime.FileSha256.TryGetValue("firtool.exe", out string? executableHash) &&
        string.Equals(executableHash, provider.ExecutableSha256, StringComparison.OrdinalIgnoreCase);
}
