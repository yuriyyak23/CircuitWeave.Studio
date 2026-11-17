// SPDX-License-Identifier: GPL-3.0-only
using System.Security.Cryptography;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.ToolProviders.External;

public sealed record IverilogVersionProbeReceipt(ToolRunStatus Status, string ExpectedVersion,
    bool MatchesExpected, string CapturedOutput, string Diagnostic, string? ExecutableSha256,
    string? InvocationSha256);

/// <summary>Explicit fixed-argv Icarus -V package observation; it grants no compilation/simulation action.</summary>
public sealed class IverilogVersionProbe(ExternalToolHostSession? session)
{
    /// <summary>Candidate recovered from the pinned executable's read-only bytes; not a CLI observation.</summary>
    public const string CandidateVersion = "Icarus Verilog version 14.0 (devel) (s20260301-948-gbd5af2914-dirty)";
    public const string ProviderId = "iverilog";

    public async Task<IverilogVersionProbeReceipt> RunAsync(bool userApproved, CancellationToken token = default)
    {
        if (!userApproved)
            return new(ToolRunStatus.Blocked, "", false, "", "Blocked: explicit user approval is required.", null, null);
        if (session?.IverilogRuntime is not { } runtime ||
            !session.Registry.TryGet(ProviderId, out ApprovedToolProvider? provider) ||
            !provider.Actions.TryGetValue("version", out ApprovedToolAction? action) ||
            !action.ExactArguments.SequenceEqual(["-V"], StringComparer.Ordinal) ||
            runtime.ExpectedVersion != CandidateVersion)
            return new(ToolRunStatus.Blocked, "", false, "", "Blocked: " +
                (session?.IverilogConfigurationProblem ?? "Icarus is not registered for fixed version inspection."), null, null);

        try
        {
            IverilogRuntimeSnapshot before = await IverilogRuntimeSnapshot.CaptureAsync(provider.AbsoluteExecutablePath, token);
            if (!Matches(before, provider, runtime))
                return new(ToolRunStatus.Blocked, runtime.ExpectedVersion, false, "",
                    "Blocked: Icarus executable or package support-tree differs from trusted pins.",
                    before.FileSha256.GetValueOrDefault("bin/iverilog.exe"), null);
            await before.RequireCurrentAsync(token);

            StudioToolRequest request = new(ProviderId, action.ExactArguments,
                session.TrustedWorkingDirectory, action.MaximumDuration);
            session.Bridge.ApprovalGate.ApproveOnce(request, action.Id, action.Permission);
            ToolExecutionReceipt result = await session.Bridge.Executor.RunDetailedAsync(request, token);
            string output = result.CapturedStdout + result.CapturedStderr;
            if (token.IsCancellationRequested || result.Status == ToolRunStatus.Cancelled)
                return new(ToolRunStatus.Cancelled, runtime.ExpectedVersion, false, output,
                    "Icarus version inspection cancelled.", result.ExecutableSha256, result.InvocationSha256);
            if (result.Status != ToolRunStatus.CompletedUnqualified)
                return new(result.Status, runtime.ExpectedVersion, false, output, result.Diagnostic,
                    result.ExecutableSha256, result.InvocationSha256);

            IverilogRuntimeSnapshot after = await IverilogRuntimeSnapshot.CaptureAsync(provider.AbsoluteExecutablePath, token);
            if (!Matches(after, provider, runtime))
                return new(ToolRunStatus.Blocked, runtime.ExpectedVersion, false, output,
                    "Blocked: Icarus executable or package support-tree changed during version inspection.",
                    result.ExecutableSha256, result.InvocationSha256);
            bool matches = !result.OutputTruncated && output.Split(['\r', '\n'],
                StringSplitOptions.RemoveEmptyEntries).Any(line =>
                    string.Equals(line.Trim(), runtime.ExpectedVersion, StringComparison.Ordinal));
            return new(matches ? ToolRunStatus.CompletedUnqualified : ToolRunStatus.Blocked,
                runtime.ExpectedVersion, matches, output,
                matches ? "Observed the pinned Icarus compiler version; this does not qualify compilation or simulation." :
                    "Blocked: Icarus version output did not match the pinned candidate label.",
                result.ExecutableSha256, result.InvocationSha256);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return new(ToolRunStatus.Cancelled, runtime.ExpectedVersion, false, "",
                "Icarus version inspection cancelled.", null, null);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or
            UnauthorizedAccessException or InvalidOperationException or System.Security.SecurityException)
        {
            return new(ToolRunStatus.Blocked, runtime.ExpectedVersion, false, "",
                "Blocked: Icarus version inspection failed (" + ex.GetType().Name + ").", null, null);
        }
    }

    private static bool Matches(IverilogRuntimeSnapshot snapshot, ApprovedToolProvider provider,
        IverilogRuntimeProfile runtime) =>
        SafeToolPaths.Equal(snapshot.SuiteRoot, runtime.SuiteRoot) &&
        CryptographicOperations.FixedTimeEquals(Convert.FromHexString(snapshot.IdentitySha256),
            Convert.FromHexString(runtime.IdentitySha256)) &&
        snapshot.FileSha256.Count == runtime.FileSha256.Count && snapshot.FileSha256.All(x =>
            runtime.FileSha256.TryGetValue(x.Key, out string? pin) &&
            string.Equals(pin, x.Value, StringComparison.OrdinalIgnoreCase)) &&
        runtime.FileSha256.TryGetValue("bin/iverilog.exe", out string? exePin) &&
        string.Equals(exePin, provider.ExecutableSha256, StringComparison.OrdinalIgnoreCase);
}
