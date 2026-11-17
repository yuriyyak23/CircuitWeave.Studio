// SPDX-License-Identifier: GPL-3.0-only
using System.Security.Cryptography;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.ToolProviders.External;

public sealed record VerilatorVersionProbeReceipt(ToolRunStatus Status, string ExpectedVersion,
    bool MatchesExpected, string CapturedOutput, string Diagnostic, string? ExecutableSha256,
    string? InvocationSha256);

/// <summary>Explicit-consent fixed --version observation; it does not enable compilation or simulation.</summary>
public sealed class VerilatorVersionProbe(ExternalToolHostSession? session)
{
    public const string ProviderId = "verilator";
    public const string CandidateVersion = "5.055 devel (9040f8666)";

    public async Task<VerilatorVersionProbeReceipt> RunAsync(bool userApproved,
        CancellationToken token = default)
    {
        if (!userApproved)
            return new(ToolRunStatus.Blocked, "", false, "", "Blocked: Verilator version inspection requires explicit approval.", null, null);
        if (session is null || session.VerilatorRuntime is not { } runtime ||
            !session.Registry.TryGet(ProviderId, out ApprovedToolProvider? provider) ||
            !provider.Actions.TryGetValue("version", out ApprovedToolAction? action) ||
            !action.ExactArguments.SequenceEqual(["--version"], StringComparer.Ordinal) ||
            runtime.ExpectedVersion.Length is < 1 or > 128)
            return new(ToolRunStatus.Blocked, "", false, "",
                "Blocked: " + (session?.VerilatorConfigurationProblem ?? "Verilator profile/runtime is not registered for fixed version inspection."), null, null);

        try
        {
            VerilatorRuntimeSnapshot before = await VerilatorRuntimeSnapshot.CaptureAsync(provider.AbsoluteExecutablePath, token);
            if (!Matches(before, provider, runtime))
                return new(ToolRunStatus.Blocked, runtime.ExpectedVersion, false, "",
                    "Blocked: Verilator executable or suite DLL inventory differs from trusted profile pins.",
                    before.FileSha256.GetValueOrDefault("bin/verilator_bin.exe"), null);
            await before.RequireCurrentAsync(token);

            StudioToolRequest request = new(ProviderId, action.ExactArguments,
                session.TrustedWorkingDirectory, action.MaximumDuration);
            session.Bridge.ApprovalGate.ApproveOnce(request, action.Id, action.Permission);
            ToolExecutionReceipt result = await session.Bridge.Executor.RunDetailedAsync(request, token);
            string output = result.CapturedStdout + result.CapturedStderr;
            if (token.IsCancellationRequested || result.Status == ToolRunStatus.Cancelled)
                return new(ToolRunStatus.Cancelled, runtime.ExpectedVersion, false, output,
                    "Verilator version inspection cancelled.", result.ExecutableSha256, result.InvocationSha256);
            if (result.Status != ToolRunStatus.CompletedUnqualified)
                return new(result.Status, runtime.ExpectedVersion, false, output, result.Diagnostic,
                    result.ExecutableSha256, result.InvocationSha256);

            VerilatorRuntimeSnapshot after = await VerilatorRuntimeSnapshot.CaptureAsync(provider.AbsoluteExecutablePath, token);
            if (!Matches(after, provider, runtime))
                return new(ToolRunStatus.Blocked, runtime.ExpectedVersion, false, output,
                    "Blocked: Verilator executable or suite DLL inventory changed during version inspection.",
                    result.ExecutableSha256, result.InvocationSha256);
            bool matches = !result.OutputTruncated && output.Split(['\r', '\n'],
                StringSplitOptions.RemoveEmptyEntries).Any(line => IsVersionLine(line, runtime.ExpectedVersion));
            return new(matches ? ToolRunStatus.CompletedUnqualified : ToolRunStatus.Blocked,
                runtime.ExpectedVersion, matches, output,
                matches ? "Observed the profile-pinned Verilator CLI version; compilation/simulation remain unavailable." :
                    "Blocked: Verilator version output did not match the profile pin.",
                result.ExecutableSha256, result.InvocationSha256);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return new(ToolRunStatus.Cancelled, runtime.ExpectedVersion, false, "",
                "Verilator version inspection cancelled.", null, null);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or
            UnauthorizedAccessException or InvalidOperationException or System.Security.SecurityException or FormatException)
        {
            return new(ToolRunStatus.Blocked, runtime.ExpectedVersion, false, "",
                "Blocked: Verilator version inspection failed (" + ex.GetType().Name + ").", null, null);
        }
    }

    private static bool IsVersionLine(string line, string version) =>
        string.Equals(line.Trim(), "Verilator " + version, StringComparison.Ordinal);

    private static bool Matches(VerilatorRuntimeSnapshot snapshot, ApprovedToolProvider provider,
        VerilatorRuntimeProfile runtime) =>
        CryptographicOperations.FixedTimeEquals(Convert.FromHexString(snapshot.IdentitySha256),
            Convert.FromHexString(runtime.IdentitySha256)) &&
        snapshot.FileSha256.Count == runtime.FileSha256.Count && snapshot.FileSha256.All(x =>
            runtime.FileSha256.TryGetValue(x.Key, out string? pin) &&
            string.Equals(pin, x.Value, StringComparison.OrdinalIgnoreCase)) &&
        runtime.FileSha256.TryGetValue("bin/verilator_bin.exe", out string? exePin) &&
        string.Equals(exePin, provider.ExecutableSha256, StringComparison.OrdinalIgnoreCase);
}
