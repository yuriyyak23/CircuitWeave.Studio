// SPDX-License-Identifier: GPL-3.0-only
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.ToolProviders.External;

public sealed record VvpVersionProbeReceipt(ToolRunStatus Status, string ExpectedVersion,
    bool MatchesExpected, string CapturedOutput, string Diagnostic, string? ExecutableSha256,
    string? InvocationSha256);

/// <summary>Explicit fixed-argv vvp runtime version inspection; grants no Icarus simulation action.</summary>
public sealed class VvpVersionProbe(ExternalToolHostSession session)
{
    /// <summary>Candidate version string recovered from pinned binary bytes; not an observed CLI result.</summary>
    public const string CandidateVersion = "14.0 (devel) (s20260301-948-gbd5af2914-dirty)";
    public const string ProviderId = "vvp";

    public async Task<VvpVersionProbeReceipt> RunAsync(bool userApproved, CancellationToken token = default)
    {
        if (!userApproved)
            return new(ToolRunStatus.Blocked, "", false, "", "Blocked: explicit user approval is required.", null, null);
        if (session is null || session.VvpRuntime is not { } runtime ||
            !session.Registry.TryGet(ProviderId, out ApprovedToolProvider? provider) ||
            !provider.Actions.TryGetValue("version", out ApprovedToolAction? action) ||
            !action.ExactArguments.SequenceEqual(["-V"], StringComparer.Ordinal) ||
            runtime.ExpectedVersion != CandidateVersion)
            return new(ToolRunStatus.Blocked, "", false, "",
                "Blocked: " + (session?.VvpConfigurationProblem ??
                    "vvp profile/runtime is not registered for fixed version inspection."), null, null);

        try
        {
            VvpRuntimeSnapshot before = await VvpRuntimeSnapshot.CaptureAsync(
                provider.AbsoluteExecutablePath, runtime.LibraryDirectory, token);
            if (!Matches(before, provider, runtime))
                return new(ToolRunStatus.Blocked, runtime.ExpectedVersion, false, "",
                    "Blocked: vvp executable or fixed runtime map differs from trusted profile pins.",
                    before.FileSha256.GetValueOrDefault("bin/vvp.exe"), null);
            await before.RequireCurrentAsync(token);

            StudioToolRequest request = new(ProviderId, action.ExactArguments,
                session.TrustedWorkingDirectory, action.MaximumDuration);
            session.Bridge.ApprovalGate.ApproveOnce(request, action.Id, action.Permission);
            ToolExecutionReceipt result = await session.Bridge.Executor.RunDetailedAsync(request, token);
            string output = result.CapturedStdout + result.CapturedStderr;
            if (token.IsCancellationRequested || result.Status == ToolRunStatus.Cancelled)
                return new(ToolRunStatus.Cancelled, runtime.ExpectedVersion, false, output,
                    "vvp runtime version inspection cancelled.", result.ExecutableSha256, result.InvocationSha256);
            if (result.Status != ToolRunStatus.CompletedUnqualified)
                return new(result.Status, runtime.ExpectedVersion, false, output, result.Diagnostic,
                    result.ExecutableSha256, result.InvocationSha256);

            VvpRuntimeSnapshot after = await VvpRuntimeSnapshot.CaptureAsync(
                provider.AbsoluteExecutablePath, runtime.LibraryDirectory, token);
            if (!Matches(after, provider, runtime))
                return new(ToolRunStatus.Blocked, runtime.ExpectedVersion, false, output,
                    "Blocked: vvp executable or runtime changed during version inspection.",
                    result.ExecutableSha256, result.InvocationSha256);
            bool matches = !result.OutputTruncated && output.Split(['\r', '\n'],
                StringSplitOptions.RemoveEmptyEntries).Any(line => IsVersionLine(line, runtime.ExpectedVersion));
            return new(matches ? ToolRunStatus.CompletedUnqualified : ToolRunStatus.Blocked,
                runtime.ExpectedVersion, matches, output,
                matches ? "Observed the pinned Icarus runtime version; this does not qualify simulation." :
                    "Blocked: vvp version output did not match the pinned runtime version.",
                result.ExecutableSha256, result.InvocationSha256);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return new(ToolRunStatus.Cancelled, runtime.ExpectedVersion, false, "",
                "vvp runtime version inspection cancelled.", null, null);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or
            UnauthorizedAccessException or InvalidOperationException or System.Security.SecurityException)
        {
            return new(ToolRunStatus.Blocked, runtime.ExpectedVersion, false, "",
                "Blocked: vvp runtime version inspection failed (" + ex.GetType().Name + ").", null, null);
        }
    }

    private static bool IsVersionLine(string line, string version) =>
        string.Equals(line.Trim(), "Icarus Verilog runtime version " + version, StringComparison.Ordinal);

    private static bool Matches(VvpRuntimeSnapshot snapshot, ApprovedToolProvider provider,
        VvpRuntimeProfile runtime) =>
        CryptographicOperations.FixedTimeEquals(Convert.FromHexString(snapshot.IdentitySha256),
            Convert.FromHexString(runtime.IdentitySha256)) &&
        snapshot.FileSha256.Count == runtime.FileSha256.Count && snapshot.FileSha256.All(x =>
            runtime.FileSha256.TryGetValue(x.Key, out string? pin) &&
            string.Equals(pin, x.Value, StringComparison.OrdinalIgnoreCase)) &&
        runtime.FileSha256.TryGetValue("bin/vvp.exe", out string? exePin) &&
        string.Equals(exePin, provider.ExecutableSha256, StringComparison.OrdinalIgnoreCase);
}
