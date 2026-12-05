// SPDX-License-Identifier: GPL-3.0-only
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.ToolProviders.External;

public sealed record NextpnrIce40VersionProbeReceipt(ToolRunStatus Status,
    string CapturedOutput, string Diagnostic, string? ExecutableSha256,
    string? InvocationSha256, string? RuntimeIdentitySha256 = null);

/// <summary>Explicit, fixed --version inspection; this grants no FPGA target or design-run capability.</summary>
public sealed class NextpnrIce40VersionProbe(ExternalToolHostSession? session)
{
    public const string ProviderId = "nextpnr-ice40";

    public async Task<NextpnrIce40VersionProbeReceipt> RunAsync(bool userApproved,
        CancellationToken token = default)
    {
        static NextpnrIce40VersionProbeReceipt Blocked(string reason) =>
            new(ToolRunStatus.Blocked, "", reason, null, null);
        if (!userApproved)
            return Blocked("Blocked: nextpnr-ice40 version inspection requires explicit approval.");
        if (session?.NextpnrIce40Runtime is not { } runtime ||
            !session.Registry.TryGet(ProviderId, out ApprovedToolProvider? provider) ||
            !provider.Actions.TryGetValue("version", out ApprovedToolAction? action) ||
            !action.ExactArguments.SequenceEqual(["--version"], StringComparer.Ordinal))
            return Blocked("Blocked: " + (session?.NextpnrIce40ConfigurationProblem ??
                "nextpnr-ice40 profile/runtime is not registered for fixed version inspection."));

        try
        {
            NextpnrIce40RuntimeSnapshot before = await NextpnrIce40RuntimeSnapshot.CaptureAsync(
                provider.AbsoluteExecutablePath, token);
            if (!before.Matches(runtime) ||
                !runtime.FileSha256.TryGetValue("bin/nextpnr-ice40.exe", out string? executablePin) ||
                !string.Equals(executablePin, provider.ExecutableSha256, StringComparison.OrdinalIgnoreCase))
                return Blocked("Blocked: nextpnr-ice40 executable/runtime differs from trusted profile pins.");

            StudioToolRequest request = new(ProviderId, action.ExactArguments,
                session.TrustedWorkingDirectory, action.MaximumDuration);
            session.Bridge.ApprovalGate.ApproveOnce(request, action.Id, action.Permission);
            ToolExecutionReceipt result = await session.Bridge.Executor.RunDetailedAsync(request, token);
            string output = result.CapturedStdout + result.CapturedStderr;
            if (result.Status == ToolRunStatus.CleanupUnconfirmed)
                return new(result.Status, output, result.Diagnostic, result.ExecutableSha256,
                    result.InvocationSha256, runtime.IdentitySha256);
            if (token.IsCancellationRequested || result.Status == ToolRunStatus.Cancelled)
                return new(ToolRunStatus.Cancelled, output, "nextpnr-ice40 version inspection cancelled.",
                    result.ExecutableSha256, result.InvocationSha256, runtime.IdentitySha256);
            if (result.Status != ToolRunStatus.CompletedUnqualified)
                return new(result.Status, output, result.Diagnostic,
                    result.ExecutableSha256, result.InvocationSha256, runtime.IdentitySha256);

            NextpnrIce40RuntimeSnapshot after = await NextpnrIce40RuntimeSnapshot.CaptureAsync(
                provider.AbsoluteExecutablePath, token);
            if (!after.Matches(runtime) || result.OutputTruncated || output.Trim().Length == 0)
                return new(ToolRunStatus.Blocked, output,
                    "Blocked: runtime changed or the bounded CLI version output was empty/truncated.",
                    result.ExecutableSha256, result.InvocationSha256, runtime.IdentitySha256);
            return new(ToolRunStatus.CompletedUnqualified, output,
                "Observed fixed --version output from the pinned nextpnr-ice40 runtime; this does not qualify target admission, synthesis, placement, routing, timing, or signoff.",
                result.ExecutableSha256, result.InvocationSha256, runtime.IdentitySha256);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        { return new(ToolRunStatus.Cancelled, "", "nextpnr-ice40 version inspection cancelled.", null, null); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or
            UnauthorizedAccessException or InvalidOperationException or System.Security.SecurityException or
            System.Security.Cryptography.CryptographicException)
        { return Blocked("Blocked: nextpnr-ice40 version inspection failed (" + ex.GetType().Name + ")."); }
    }
}
