// SPDX-License-Identifier: GPL-3.0-only
using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.ToolProviders.External;

public sealed record IverilogSyntaxCheckResult(ToolRunStatus Status, string Message,
    string? SourceSha256 = null, string? Output = null);

/// <summary>Compile-only check of an immutable admitted RTL snapshot. It never invokes vvp.</summary>
public sealed class IverilogSyntaxCheck(ExternalToolHostSession hostSession)
{
    internal const string Id = "iverilog";
    internal const string StagedName = "input.sv";
    internal static readonly ApprovedToolAction CompileAction = new("compile-check", "iverilog-compile-check",
        ["-g2012", "-tnull", StagedName], TimeSpan.FromSeconds(20), 128 * 1024,
        allowEmptyStdout: true);
    private static readonly UTF8Encoding Utf8 = new(false, true);

    public async Task<IverilogSyntaxCheckResult> RunCapturedAsync(ExternalToolProfileEntry pin,
        ReadOnlyMemory<byte> capturedSource, string expectedSourceSha256, bool userApproved,
        CancellationToken token = default)
    {
        if (!userApproved)
            return new(ToolRunStatus.Blocked, "Blocked: explicit approval is required for compile-only Icarus check.");

        DirectoryInfo? stage = null;
        try
        {
            token.ThrowIfCancellationRequested();
            byte[] bytes = capturedSource.ToArray();
            if (!IsDigest(expectedSourceSha256) || bytes.Length is 0 or > 1024 * 1024 ||
                !CryptographicOperations.FixedTimeEquals(SHA256.HashData(bytes), Convert.FromHexString(expectedSourceSha256)))
                return new(ToolRunStatus.Blocked, "Blocked: captured RTL differs from the accepted artifact SHA-256.");
            string source = Utf8.GetString(bytes);
            if (string.IsNullOrWhiteSpace(source))
                return new(ToolRunStatus.Blocked, "Blocked: admitted RTL is empty.");
            if (IverilogSourcePolicy.HasActiveIncludeDirective(source))
                return new(ToolRunStatus.Blocked, IverilogSourcePolicy.IncludeBlockedReason,
                    expectedSourceSha256);

            if (!hostSession.Registry.TryGet(Id, out ApprovedToolProvider? registered) ||
                registered.VersionPin != pin.Version ||
                !registered.ExecutableSha256.Equals(pin.ExecutableSha256, StringComparison.OrdinalIgnoreCase) ||
                !SafeToolPaths.Equal(registered.AbsoluteExecutablePath, pin.ExecutablePath) ||
                !registered.Actions.ContainsKey(ExternalToolHostActions.IverilogVersion.Id) ||
                !registered.Actions.ContainsKey(CompileAction.Id) || hostSession.IverilogRuntime is null)
                return new(ToolRunStatus.Blocked, "Blocked: the shared host does not contain the exact Icarus pin and compile action.");

            string temp = Path.TrimEndingDirectorySeparator(Path.GetTempPath());
            SafeToolPaths.CheckComponentsNoLinks(temp, directory: true);
            stage = Directory.CreateTempSubdirectory("cw-iverilog-");
            string inputPath = Path.Combine(stage.FullName, StagedName);
            await using (FileStream stream = new(inputPath, FileMode.CreateNew, FileAccess.Write,
                FileShare.None, 65536, FileOptions.Asynchronous))
                await stream.WriteAsync(bytes, token);
            AppContainerInputTreeManifest inputTree = new(
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                { [StagedName] = Convert.ToHexString(SHA256.HashData(bytes)) }, [""]);
            ToolExecutionReceipt compile = await ExecuteCompileAsync(inputTree, stage.FullName, token);
            return new(compile.Status,
                compile.Status == ToolRunStatus.CompletedUnqualified
                    ? "Icarus compile-only check completed; no simulation or proof was run."
                    : compile.Status == ToolRunStatus.ProcessFailed
                        ? "Icarus returned exit code " + compile.ExitCode.ToString(
                            System.Globalization.CultureInfo.InvariantCulture) + "."
                        : compile.Diagnostic,
                expectedSourceSha256, BoundedOutput(compile.CapturedStdout, compile.CapturedStderr));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        { return new(ToolRunStatus.Cancelled, "Cancelled: Icarus compile-only check was cancelled."); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or
            ArgumentException or System.Security.SecurityException or BadImageFormatException or InvalidOperationException)
        { return new(ToolRunStatus.Blocked, "Blocked: Icarus compile-only check failed (" + ex.GetType().Name + ")."); }
        finally
        {
            if (stage is not null)
            {
                try { SafeToolPaths.CheckComponentsNoLinks(stage.FullName, directory: true); stage.Delete(true); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or System.Security.SecurityException)
                { throw new ToolCleanupUnconfirmedException("Private tool staging cleanup unconfirmed.", ex); }
            }
        }

        async Task<ToolExecutionReceipt> ExecuteCompileAsync(AppContainerInputTreeManifest tree,
            string workingDirectory, CancellationToken cancellationToken)
        {
            StudioToolRequest request = tree.Bind(new StudioToolRequest(Id,
                CompileAction.ExactArguments, workingDirectory, CompileAction.MaximumDuration));
            hostSession.Bridge.ApprovalGate.ApproveOnce(request, CompileAction.Id, CompileAction.Permission);
            return await hostSession.Bridge.Executor.RunDetailedWithInputTreeAsync(request, tree, cancellationToken);
        }
    }

    private static string BoundedOutput(string stdout, string stderr)
    {
        const int maximum = 64 * 1024;
        string value = string.Join('\n', stdout, stderr).Trim();
        return value.Length <= maximum ? value : value[..maximum] + "\n[truncated]";
    }

    private static bool IsDigest(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
}
