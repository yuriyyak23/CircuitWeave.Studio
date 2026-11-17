using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.ToolProviders.External;

public sealed record SlangVersionProbeReceipt(ToolRunStatus Status, string ExpectedVersion,
    bool MatchesExpected, string CapturedOutput, string Diagnostic, string? ExecutableSha256,
    string? InvocationSha256, string? ObservedVersion = null);

/// <summary>Version-only observation through the shared trusted host registry and approval bridge.</summary>
public sealed class SlangVersionProbe(ExternalToolHostSession session)
{
    public async Task<SlangVersionProbeReceipt> RunAsync(bool userApproved,
        CancellationToken token = default)
    {
        if (!userApproved) return Blocked("Explicit user approval is required.");
        if (session is null || !session.Registry.TryGet("slang-server", out ApprovedToolProvider? provider) ||
            !provider.Actions.TryGetValue("version", out ApprovedToolAction? action) ||
            !action.ExactArguments.SequenceEqual(["--version"], StringComparer.Ordinal) ||
            !Regex.IsMatch(provider.VersionPin, @"\A[A-Za-z0-9][A-Za-z0-9._+-]{0,63}\z"))
            return Blocked(session?.SlangConfigurationProblem ??
                "slang-server version inspection is not registered in the trusted host session.");
        if (!OperatingSystem.IsWindows() || RuntimeInformation.OSArchitecture != Architecture.X64)
            return new(ToolRunStatus.Blocked, provider.VersionPin, false, "",
                "Blocked: slang-server host version inspection requires Windows x64 AppContainer confinement.", null, null);

        DirectoryInfo? stage = null;
        try
        {
            token.ThrowIfCancellationRequested();
            string temp = Path.TrimEndingDirectorySeparator(Path.GetTempPath());
            SafeToolPaths.CheckComponentsNoLinks(temp, directory: true);
            stage = Directory.CreateTempSubdirectory("cw-slang-");
            StudioToolRequest request = new(provider.Id, action.ExactArguments, stage.FullName, action.MaximumDuration);
            session.Bridge.ApprovalGate.ApproveOnce(request, action.Id, action.Permission);
            ToolExecutionReceipt result = await session.Bridge.Executor.RunDetailedAsync(request, token);
            string output = result.CapturedStdout + result.CapturedStderr;
            if (token.IsCancellationRequested || result.Status == ToolRunStatus.Cancelled)
                return new(ToolRunStatus.Cancelled, provider.VersionPin, false, output,
                    "slang-server version inspection cancelled.", result.ExecutableSha256, result.InvocationSha256);
            if (result.Status != ToolRunStatus.CompletedUnqualified)
                return new(result.Status, provider.VersionPin, false, output, result.Diagnostic,
                    result.ExecutableSha256, result.InvocationSha256);
            string? observedVersion = ReadObservedVersion(result.CapturedStdout);
            bool matches = !result.OutputTruncated && result.CapturedStderr.Length == 0 && observedVersion is not null &&
                MatchesPackageVersion(provider.VersionPin, observedVersion);
            return new(matches ? ToolRunStatus.CompletedUnqualified : ToolRunStatus.Blocked,
                provider.VersionPin, matches, output,
                matches ? "Observed slang-server " + observedVersion + " for pinned package " + provider.VersionPin + "; source execution remains blocked and tool is unqualified." :
                    "Blocked: slang-server version output differs from the exact pin.",
                result.ExecutableSha256, result.InvocationSha256, observedVersion);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return new(ToolRunStatus.Cancelled, provider.VersionPin, false, "",
                "slang-server version inspection cancelled.", null, null);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or
            UnauthorizedAccessException or InvalidOperationException or System.Security.SecurityException)
        {
            return new(ToolRunStatus.Blocked, provider.VersionPin, false, "",
                "Blocked: slang-server version inspection failed (" + ex.GetType().Name + ").", null, null);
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

    private static string? ReadObservedVersion(string stdout)
    {
        string line = stdout.TrimEnd('\r', '\n');
        const string prefix = "slang-server version ";
        if (!line.StartsWith(prefix, StringComparison.Ordinal)) return null;
        string version = line[prefix.Length..];
        return Regex.IsMatch(version,
            @"\A[0-9]+\.[0-9]+\.[0-9]+(?:\+[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?\z")
            ? version : null;
    }

    private static bool MatchesPackageVersion(string expected, string observed)
    {
        string core = expected.StartsWith('v') ? expected[1..] : expected;
        if (string.Equals(core, observed, StringComparison.Ordinal)) return true;
        string metadataPrefix = core + "+";
        return observed.StartsWith(metadataPrefix, StringComparison.Ordinal) &&
            Regex.IsMatch(observed[metadataPrefix.Length..], @"\A[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*\z");
    }

    private static SlangVersionProbeReceipt Blocked(string reason) =>
        new(ToolRunStatus.Blocked, "", false, "", "Blocked: " + reason, null, null);
}
