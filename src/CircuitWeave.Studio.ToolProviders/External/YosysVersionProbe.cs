using System.Security.Cryptography;
using System.Text.RegularExpressions;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.ToolProviders.External;

public sealed record YosysVersionProbeReceipt(ToolRunStatus Status, string ExpectedVersion,
    bool MatchesExpected, string CapturedOutput, string Diagnostic, string? ExecutableSha256,
    string? InvocationSha256);

/// <summary>Explicit fixed-argv Yosys version inspection; it grants no source-execution capability.</summary>
public sealed class YosysVersionProbe(ExternalToolHostSession session)
{
    public async Task<YosysVersionProbeReceipt> RunAsync(bool userApproved,
        CancellationToken token = default)
    {
        if (!userApproved)
            return new(ToolRunStatus.Blocked, "", false, "",
                "Blocked: explicit user approval is required.", null, null);

        if (session is null || session.YosysRuntime is null ||
            !session.Registry.TryGet("yosys", out ApprovedToolProvider? provider) ||
            !provider.Actions.TryGetValue("version", out ApprovedToolAction? action) ||
            action.ExactArguments.Count != 1 || action.ExactArguments[0] != "-V" ||
            !Regex.IsMatch(provider.VersionPin, "\\A[A-Za-z0-9][A-Za-z0-9._+-]{0,63}\\z"))
            return new(ToolRunStatus.Blocked, "", false, "",
                "Blocked: " + (session?.YosysConfigurationProblem ??
                    "Yosys profile/runtime is not registered in the trusted host session."), null, null);

        try
        {
            YosysWindowsInstallation snapshot = await YosysWindowsInstallation.CaptureAsync(
                provider.AbsoluteExecutablePath, session.YosysRuntime.LibraryDirectory, token);
            if (!Matches(snapshot, provider, session.YosysRuntime))
                return new(ToolRunStatus.Blocked, provider.VersionPin, false, "",
                    "Blocked: Yosys executable or fixed runtime map differs from trusted pins.",
                    snapshot.FileSha256.GetValueOrDefault("yosys.exe"), null);
            await snapshot.RequireCurrentAsync(token);

            StudioToolRequest request = new("yosys", action.ExactArguments,
                session.TrustedWorkingDirectory, action.MaximumDuration);
            session.Bridge.ApprovalGate.ApproveOnce(request, action.Id, action.Permission);
            ToolExecutionReceipt result = await session.Bridge.Executor.RunDetailedAsync(request, token);
            string output = result.CapturedStdout + result.CapturedStderr;
            if (token.IsCancellationRequested || result.Status == ToolRunStatus.Cancelled)
                return new(ToolRunStatus.Cancelled, provider.VersionPin, false, output,
                    "Yosys version inspection cancelled.", result.ExecutableSha256, result.InvocationSha256);
            if (result.Status != ToolRunStatus.CompletedUnqualified)
                return new(result.Status, provider.VersionPin, false, output, result.Diagnostic,
                    result.ExecutableSha256, result.InvocationSha256);

            YosysWindowsInstallation after = await YosysWindowsInstallation.CaptureAsync(
                provider.AbsoluteExecutablePath, session.YosysRuntime.LibraryDirectory, token);
            if (!Matches(after, provider, session.YosysRuntime))
                return new(ToolRunStatus.Blocked, provider.VersionPin, false, output,
                    "Blocked: Yosys executable or runtime changed during version inspection.",
                    result.ExecutableSha256, result.InvocationSha256);
            bool matches = !result.OutputTruncated && output.Split(['\r', '\n'],
                    StringSplitOptions.RemoveEmptyEntries).Any(line => IsVersionLine(line, provider.VersionPin));
            return new(matches ? ToolRunStatus.CompletedUnqualified : ToolRunStatus.Blocked,
                provider.VersionPin, matches, output,
                matches ? "Observed expected Yosys version; runtime remains unqualified." :
                    "Blocked: Yosys version output did not match the pinned version label.",
                result.ExecutableSha256, result.InvocationSha256);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return new(ToolRunStatus.Cancelled, provider.VersionPin, false, "",
                "Yosys version inspection cancelled.", null, null);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or
            UnauthorizedAccessException or InvalidOperationException or System.Security.SecurityException)
        {
            return new(ToolRunStatus.Blocked, provider.VersionPin, false, "",
                "Blocked: Yosys version inspection failed (" + ex.GetType().Name + ").", null, null);
        }
    }

    private static bool IsVersionLine(string line, string version)
    {
        string trimmed = line.Trim();
        string prefix = "Yosys " + version;
        return trimmed.StartsWith(prefix, StringComparison.Ordinal) &&
            (trimmed.Length == prefix.Length || trimmed[prefix.Length] is ' ' or '(');
    }

    private static bool Matches(YosysWindowsInstallation snapshot, ApprovedToolProvider provider,
        YosysRuntimeProfile runtime) =>
        CryptographicOperations.FixedTimeEquals(Convert.FromHexString(snapshot.IdentitySha256),
            Convert.FromHexString(runtime.IdentitySha256)) &&
        snapshot.FileSha256.Count == runtime.FileSha256.Count &&
        snapshot.FileSha256.All(x => runtime.FileSha256.TryGetValue(x.Key, out string? hash) &&
            string.Equals(hash, x.Value, StringComparison.OrdinalIgnoreCase)) &&
        runtime.FileSha256.TryGetValue("yosys.exe", out string? executableHash) &&
        string.Equals(executableHash, provider.ExecutableSha256, StringComparison.OrdinalIgnoreCase);
}
