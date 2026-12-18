using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.ToolProviders;

/// <summary>The only permission surface. Keep this reference in trusted host/UI code, not data readers.</summary>
public interface ITrustedToolApprovalGate
{
    /// <summary>
    /// Called only inside an explicit user-approved action handler. Approval is exact, one-use,
    /// expires after 60 seconds, and does not start a process.
    /// </summary>
    void ApproveOnce(StudioToolRequest request, string actionId, string permission);
}

public enum ToolRunStatus
{
    Blocked,
    CompletedUnqualified,
    ProcessFailed,
    Cancelled,
    TimedOut,
    OutputLimitExceeded,
    CleanupUnconfirmed
}

/// <summary>No hardware-verification, trace-equivalence, or VerifiedEvidence semantics.</summary>
public sealed record ToolExecutionReceipt(
    string ToolId, string ActionId, ToolRunStatus Status, int ExitCode,
    string? ExecutableSha256, string? InvocationSha256,
    string? CapturedStdoutSha256, string? CapturedStderrSha256,
    string? ArtifactSha256, bool OutputTruncated, string Diagnostic,
    string CapturedStdout = "", string CapturedStderr = "", bool StartedAndRunning = false)
{
    public StudioToolResult ToStudioResult() => new(ToolId, ExitCode, ExecutableSha256 ?? "",
        OutputTruncated, Diagnostic);
}

/// <summary>
/// Separate privileged approval from the IStudioToolExecutor adapter. The adapter alone
/// cannot authorize a run. User-controlled projects cannot supply actions or providers.
/// </summary>
public sealed class ApprovedToolBridge
{
    public ITrustedToolApprovalGate ApprovalGate { get; }
    public ApprovedStudioToolExecutor Executor { get; }

    public ApprovedToolBridge(ApprovedToolRegistry registry, IToolProcessRunner? runner = null,
        TimeProvider? timeProvider = null, IConfinedDuplexToolRunner? duplexRunner = null,
        IReadOnlyDictionary<string, ApprovedToolExecutionLimits>? executionLimits = null)
    {
        ToolApprovalGate gate = new ToolApprovalGate(registry, timeProvider ?? TimeProvider.System);
        ApprovalGate = gate;
        Executor = new ApprovedStudioToolExecutor(registry, gate, runner ?? new BoundedProcessRunner(),
            duplexRunner, executionLimits);
    }
}

internal sealed class ToolApprovalGate(ApprovedToolRegistry registry, TimeProvider timeProvider) : ITrustedToolApprovalGate
{
    private readonly ConcurrentDictionary<string, PendingApproval> _approvals = new(StringComparer.Ordinal);

    public void ApproveOnce(StudioToolRequest request, string actionId, string permission)
    {
        request = ToolInvocationDigest.Snapshot(request);
        if (request is null || string.IsNullOrEmpty(request.ToolId) ||
            string.IsNullOrEmpty(actionId) || string.IsNullOrEmpty(permission) ||
            !registry.TryGet(request.ToolId, out ApprovedToolProvider? provider) ||
            !provider.Actions.TryGetValue(actionId, out ApprovedToolAction? action) || action.Permission != permission ||
            !ApprovedStudioToolExecutor.ValidRequest(request, provider, action))
            throw new UnauthorizedAccessException("Unapproved tool action or parameters");

        string key = ToolInvocationDigest.ForRequest(request);
        DateTimeOffset now = timeProvider.GetUtcNow();
        PendingApproval approval = new PendingApproval(actionId, now.AddSeconds(60));
        // Expired grants must never authorize a run, but must not permanently prevent a new
        // explicit approval for the same action. Compare-and-swap avoids replacing a fresh grant.
        while (true)
        {
            if (_approvals.TryAdd(key, approval))
                return;
            if (!_approvals.TryGetValue(key, out PendingApproval? previous))
                continue;
            if (previous.Expires > now)
                throw new InvalidOperationException("Action already has a pending approval");
            if (_approvals.TryUpdate(key, approval, previous))
                return;
        }
    }

    internal bool Consume(StudioToolRequest request, out string actionId)
    {
        actionId = "";
        if (!_approvals.TryRemove(ToolInvocationDigest.ForRequest(request), out PendingApproval? approval) ||
            approval.Expires <= timeProvider.GetUtcNow())
            return false;
        actionId = approval.ActionId;
        return true;
    }

    private sealed record PendingApproval(string ActionId, DateTimeOffset Expires);
}

public sealed class ApprovedStudioToolExecutor : IStudioToolExecutor
{
    private readonly ApprovedToolRegistry _registry;
    private readonly ToolApprovalGate _gate;
    private readonly IToolProcessRunner _runner;
    private readonly IConfinedDuplexToolRunner? _duplexRunner;
    private readonly IReadOnlyDictionary<string, ApprovedToolExecutionLimits> _executionLimits;

    internal ApprovedStudioToolExecutor(ApprovedToolRegistry registry, ToolApprovalGate gate,
        IToolProcessRunner runner, IConfinedDuplexToolRunner? duplexRunner,
        IReadOnlyDictionary<string, ApprovedToolExecutionLimits>? executionLimits)
    {
        _registry = registry;
        _gate = gate;
        _runner = runner;
        _duplexRunner = duplexRunner;
        Dictionary<string, ApprovedToolExecutionLimits> copied = new Dictionary<string, ApprovedToolExecutionLimits>(StringComparer.Ordinal);
        foreach ((string id, ApprovedToolExecutionLimits limits) in executionLimits ?? new Dictionary<string, ApprovedToolExecutionLimits>())
        {
            if (string.IsNullOrEmpty(id) ||
                !System.Text.RegularExpressions.Regex.IsMatch(id, @"\A[A-Za-z][A-Za-z0-9._-]{0,63}\z") || limits is null)
                throw new ArgumentException("Invalid tool execution limit entry.", nameof(executionLimits));
            limits.Validate();
            copied.Add(id, limits);
        }
        _executionLimits = new System.Collections.ObjectModel.ReadOnlyDictionary<string, ApprovedToolExecutionLimits>(copied);
    }

    public async Task<StudioToolResult> RunAsync(StudioToolRequest request,
        CancellationToken cancellationToken = default) =>
        (await RunDetailedAsync(request, cancellationToken)).ToStudioResult();

    /// <summary>Discards a pending one-use approval when host preflight fails.</summary>
    public void RevokePendingApproval(StudioToolRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        _gate.Consume(ToolInvocationDigest.Snapshot(request), out _);
    }

    /// <summary>Single-use detailed receipt; returns Blocked if approval or pin is absent.</summary>
    public async Task<ToolExecutionReceipt> RunDetailedAsync(StudioToolRequest request,
        CancellationToken cancellationToken = default)
        => await RunDetailedCoreAsync(request, null, cancellationToken);

    internal async Task<ToolExecutionReceipt> RunDetailedWithInputTreeAsync(StudioToolRequest request,
        External.AppContainerInputTreeManifest inputTree,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(inputTree);
        return await RunDetailedCoreAsync(request, inputTree, cancellationToken);
    }

    private async Task<ToolExecutionReceipt> RunDetailedCoreAsync(StudioToolRequest request,
        External.AppContainerInputTreeManifest? inputTree,
        CancellationToken cancellationToken)
    {
        request = ToolInvocationDigest.Snapshot(request);
        string id = request?.ToolId ?? "";
        string? actionId = "";
        if (request is null || !_gate.Consume(request, out actionId) ||
            !InputTreeMatches(request, inputTree) ||
            !_registry.TryGet(id, out ApprovedToolProvider? provider) ||
            !provider.Actions.TryGetValue(actionId, out ApprovedToolAction? action) ||
            !ValidRequest(request, provider, action) || action.Duplex)
            return Denied(id, actionId, "Blocked: no matching fresh explicit approval");

        if (request.StandardInput is { Length: > 0 } inputBytes && inputBytes.Length > action.MaximumInputBytes)
            return Denied(id, actionId, "Blocked: standard input exceeds the action byte limit");
        if (request.StandardInput is not null && action.MaximumInputBytes <= 0)
            return Denied(id, actionId, "Blocked: this action does not accept standard input");

        ApprovedToolExecutionLimits limits = EffectiveLimits(id, action);

        // One budget covers preflight SHA-256, process lifetime, and output hashing.
        // An external cancellation always wins over a local deadline.
        using CancellationTokenSource budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        budget.CancelAfter(TimeSpan.FromMilliseconds(Math.Min(request.Timeout.TotalMilliseconds,
            limits.MaximumDurationMilliseconds)));
        CancellationToken token = budget.Token;
        try
        {
            token.ThrowIfCancellationRequested();
            SafeToolPaths.CheckComponentsNoLinks(provider.TrustedInstallRoot, directory: true);
            SafeToolPaths.CheckComponentsNoLinks(provider.TrustedWorkingRoot, directory: true);
            string workingDirectory = SafeToolPaths.RequireCanonicalAbsolute(request.Workspace);
            SafeToolPaths.CheckComponentsNoLinks(workingDirectory, directory: true);
            string hash = await SafeToolPaths.HashNativeExecutableAsync(provider.AbsoluteExecutablePath, token);
            token.ThrowIfCancellationRequested();
            if (!hash.Equals(provider.ExecutableSha256, StringComparison.OrdinalIgnoreCase))
                return Denied(id, actionId, "Blocked: executable SHA-256 pin mismatch");

            string? outputPath = action.OutputFileName is null ? null : Path.Combine(workingDirectory, action.OutputFileName);
            if (outputPath is not null && PathEntryExists(outputPath))
                return Denied(id, actionId, "Blocked: output path already exists (stale/link prevention)");

            // Narrow the check-to-use window; protected trusted roots or a handle-based OS
            // broker are still mandatory when defending against privileged filesystem writers.
            SafeToolPaths.CheckComponentsNoLinks(provider.AbsoluteExecutablePath, directory: false);
            token.ThrowIfCancellationRequested();
            ToolLaunchSpec launch = new ToolLaunchSpec(provider.AbsoluteExecutablePath, workingDirectory,
                request.Arguments, provider.Environment, limits.MaximumOutputBytesPerStream, hash,
                limits.MaximumInputBytes, inputTree, request.StandardInput);
            string invocationHash = ToolInvocationDigest.ForInvocation(provider, action, request, limits);
            // File outputs also need an active size watchdog: checking only after exit
            // allows an indefinitely running provider to fill the working volume.
            // Polling limits exposure; an OS-level disk quota remains necessary for hard bounds.
            using CancellationTokenSource artifactExceeded = new CancellationTokenSource();
            using CancellationTokenSource watchStop = new CancellationTokenSource();
            using CancellationTokenSource runnerCancellation = CancellationTokenSource.CreateLinkedTokenSource(
                token, artifactExceeded.Token);
            Task watch = outputPath is null ? Task.CompletedTask :
                WatchOutputAsync(outputPath, limits.MaximumArtifactBytes, watchStop.Token, artifactExceeded);
            ToolProcessResult result;
            try
            {
                result = await _runner.RunAsync(launch, runnerCancellation.Token);
            }
            catch (OperationCanceledException) when (artifactExceeded.IsCancellationRequested &&
                                                      !token.IsCancellationRequested)
            {
                return new(id, actionId, ToolRunStatus.OutputLimitExceeded, -1, hash, invocationHash,
                    null, null, null, false, "Blocked: output artifact exceeded size limit while running");
            }
            finally
            {
                watchStop.Cancel();
                await watch;
            }
            // A trusted GTKWave open may have already transferred job ownership.
            // A late cancellation must not misreport that handoff as never started.
            bool handedOff = id == "gtkwave" && actionId == "open" && result.StartedAndRunning && outputPath is null;
            if (!handedOff) token.ThrowIfCancellationRequested();
            if (artifactExceeded.IsCancellationRequested)
                return new(id, actionId, ToolRunStatus.OutputLimitExceeded, -1, hash, invocationHash,
                    null, null, null, false, "Blocked: unsafe or oversized output artifact");

            if (result.OutputTruncated || result.StandardOutput.Length > limits.MaximumOutputBytesPerStream ||
                result.StandardError.Length > limits.MaximumOutputBytesPerStream)
                return new(id, actionId, ToolRunStatus.OutputLimitExceeded, -1, hash, invocationHash,
                    result.CapturedStdoutSha256, result.CapturedStderrSha256, null, true,
                    "Blocked: output limit exceeded (captured prefix only)");
            if (result.ExitCode != 0)
                return new(id, actionId, ToolRunStatus.ProcessFailed, result.ExitCode, hash, invocationHash,
                    result.CapturedStdoutSha256, result.CapturedStderrSha256, null, false,
                    "Blocked: external process returned nonzero exit code",
                    CapturedStdout: result.StdoutText, CapturedStderr: result.StderrText);

            string artifactDigest;
            if (outputPath is null)
            {
                if (result.StandardOutput.Length == 0 && !action.AllowEmptyStdout)
                    return Denied(id, actionId, "Blocked: no output artifact or stdout bytes");
                artifactDigest = result.CapturedStdoutSha256;
            }
            else
            {
                SafeToolPaths.CheckComponentsNoLinks(outputPath, directory: false);
                await using FileStream output = new FileStream(outputPath, FileMode.Open, FileAccess.Read,
                    FileShare.Read, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
                if (output.Length > limits.MaximumArtifactBytes)
                    return Denied(id, actionId, "Blocked: produced artifact exceeds size limit");
                artifactDigest = Convert.ToHexString(await SHA256.HashDataAsync(output, token));
            }
            if (!handedOff) token.ThrowIfCancellationRequested();
            return new(id, actionId, ToolRunStatus.CompletedUnqualified, 0, hash, invocationHash,
                result.CapturedStdoutSha256, result.CapturedStderrSha256, artifactDigest, false,
                result.StartedAndRunning
                    ? "UNQUALIFIED: interactive viewer started and remains running; hardware verification NOT RUN"
                    : "UNQUALIFIED: external command exited 0; output byte integrity only; hardware verification NOT RUN",
                result.StdoutText, result.StderrText, result.StartedAndRunning);
        }
        catch (External.WslCleanupUnconfirmedException)
        {
            return new(id, actionId, ToolRunStatus.CleanupUnconfirmed, -1, null, null, null, null, null, false,
                "Blocked: WSL cleanup could not be confirmed");
        }
        catch (ToolCleanupUnconfirmedException)
        {
            return new(id, actionId, ToolRunStatus.CleanupUnconfirmed, -1, null, null, null, null, null, false,
                "Blocked: tool cleanup could not be confirmed");
        }
        catch (OperationCanceledException)
        {
            ToolRunStatus status = cancellationToken.IsCancellationRequested ? ToolRunStatus.Cancelled : ToolRunStatus.TimedOut;
            return new(id, actionId, status, -1, null, null, null, null, null, false,
                status == ToolRunStatus.Cancelled ? "Blocked: tool cancelled" : "Blocked: tool timed out");
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or
                                   ArgumentException or InvalidOperationException or NotSupportedException or
                                   System.ComponentModel.Win32Exception or System.Runtime.InteropServices.COMException)
        {
            return Denied(id, actionId, "Blocked: unsafe/missing path, tool launch, or output (" +
                ex.GetType().Name + ")");
        }
    }

    /// <summary>Runs an approved duplex action through a host-supplied confinement broker.</summary>
    public async Task<ToolExecutionReceipt> RunDuplexAsync(StudioToolRequest request,
        Func<Stream, Stream, CancellationToken, Task> session,
        CancellationToken cancellationToken = default)
        => await RunDuplexCoreAsync(request, session, null, cancellationToken);

    internal async Task<ToolExecutionReceipt> RunDuplexWithInputTreeAsync(StudioToolRequest request,
        Func<Stream, Stream, CancellationToken, Task> session,
        External.AppContainerInputTreeManifest inputTree,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(inputTree);
        return await RunDuplexCoreAsync(request, session, inputTree, cancellationToken);
    }

    private async Task<ToolExecutionReceipt> RunDuplexCoreAsync(StudioToolRequest request,
        Func<Stream, Stream, CancellationToken, Task> session,
        External.AppContainerInputTreeManifest? inputTree,
        CancellationToken cancellationToken)
    {
        request = ToolInvocationDigest.Snapshot(request);
        string id = request?.ToolId ?? "";
        string? actionId = "";
        if (request is null || !_gate.Consume(request, out actionId) ||
            !InputTreeMatches(request, inputTree) ||
            !_registry.TryGet(id, out ApprovedToolProvider? provider) ||
            !provider.Actions.TryGetValue(actionId, out ApprovedToolAction? action) ||
            !ValidRequest(request, provider, action) || !action.Duplex ||
            session is null || _duplexRunner is null)
            return Denied(id, actionId, "Blocked: no matching approval or confined duplex runner");

        ApprovedToolExecutionLimits limits = EffectiveLimits(id, action);

        using CancellationTokenSource budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        budget.CancelAfter(TimeSpan.FromMilliseconds(Math.Min(request.Timeout.TotalMilliseconds,
            limits.MaximumDurationMilliseconds)));
        CancellationToken token = budget.Token;
        try
        {
            token.ThrowIfCancellationRequested();
            SafeToolPaths.CheckComponentsNoLinks(provider.TrustedInstallRoot, directory: true);
            SafeToolPaths.CheckComponentsNoLinks(provider.TrustedWorkingRoot, directory: true);
            string workingDirectory = SafeToolPaths.RequireCanonicalAbsolute(request.Workspace);
            SafeToolPaths.CheckComponentsNoLinks(workingDirectory, directory: true);
            string hash = await SafeToolPaths.HashNativeExecutableAsync(provider.AbsoluteExecutablePath, token);
            if (!hash.Equals(provider.ExecutableSha256, StringComparison.OrdinalIgnoreCase))
                return Denied(id, actionId, "Blocked: executable SHA-256 pin mismatch");
            SafeToolPaths.CheckComponentsNoLinks(provider.AbsoluteExecutablePath, directory: false);
            token.ThrowIfCancellationRequested();
            ToolLaunchSpec launch = new ToolLaunchSpec(provider.AbsoluteExecutablePath, workingDirectory,
                request.Arguments, provider.Environment, limits.MaximumOutputBytesPerStream, hash,
                limits.MaximumInputBytes, inputTree);
            string invocationHash = ToolInvocationDigest.ForInvocation(provider, action, request, limits);
            await _duplexRunner.RunAsync(launch, session, token);
            token.ThrowIfCancellationRequested();
            return new(id, actionId, ToolRunStatus.CompletedUnqualified, 0, hash, invocationHash,
                null, null, null, false, "UNQUALIFIED: duplex session completed; hardware verification NOT RUN");
        }
        catch (External.WslCleanupUnconfirmedException)
        {
            return new(id, actionId, ToolRunStatus.CleanupUnconfirmed, -1, null, null, null, null, null, false,
                "Blocked: WSL duplex cleanup could not be confirmed");
        }
        catch (ToolCleanupUnconfirmedException)
        {
            return new(id, actionId, ToolRunStatus.CleanupUnconfirmed, -1, null, null, null, null, null, false,
                "Blocked: duplex cleanup could not be confirmed");
        }
        catch (OperationCanceledException)
        {
            ToolRunStatus status = cancellationToken.IsCancellationRequested ? ToolRunStatus.Cancelled : ToolRunStatus.TimedOut;
            return new(id, actionId, status, -1, null, null, null, null, null, false,
                status == ToolRunStatus.Cancelled ? "Blocked: session cancelled" : "Blocked: session timed out");
        }
        catch (TimeoutException)
        {
            return new(id, actionId, ToolRunStatus.TimedOut, -1, null, null, null, null, null, false,
                "Blocked: duplex protocol timed out");
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or
                                   ArgumentException or InvalidOperationException or NotSupportedException or
                                   System.ComponentModel.Win32Exception or System.Runtime.InteropServices.COMException)
        {
            string detail = ex.Message.Length <= 512 ? ex.Message : ex.Message[..512];
            return Denied(id, actionId, "Blocked: duplex session failed (" +
                ex.GetType().Name + "): " + detail);
        }
    }

    internal static bool ValidRequest(StudioToolRequest request, ApprovedToolProvider provider, ApprovedToolAction action)
    {
        if (request is null || request.ToolId != provider.Id || !action.Matches(request.Arguments) ||
            request.Timeout <= TimeSpan.Zero || request.Timeout > action.MaximumDuration)
            return false;
        if (request.StandardInput is { } input &&
            (action.MaximumInputBytes <= 0 || input.Length > action.MaximumInputBytes)) return false;
        try
        {
            string workspace = SafeToolPaths.RequireCanonicalAbsolute(request.Workspace);
            return SafeToolPaths.IsWithin(provider.TrustedWorkingRoot, workspace);
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException)
        { return false; }
    }

    private static bool InputTreeMatches(StudioToolRequest request,
        External.AppContainerInputTreeManifest? inputTree) => inputTree is null
        ? request.InputTreeSha256 is null
        : request.InputTreeSha256 is { Length: 64 } digest && digest.All(Uri.IsHexDigit) &&
          string.Equals(digest, inputTree.IdentitySha256, StringComparison.OrdinalIgnoreCase);

    private static bool PathEntryExists(string path)
    {
        try { _ = File.GetAttributes(path); return true; }
        catch (FileNotFoundException) { }
        catch (DirectoryNotFoundException) { }

        // File.GetAttributes/Exists can miss dangling symbolic links on some platforms;
        // LinkTarget examines the directory entry rather than its nonexistent target.
        return new FileInfo(path).LinkTarget is not null ||
               new DirectoryInfo(path).LinkTarget is not null;
    }

    private ApprovedToolExecutionLimits EffectiveLimits(string toolId, ApprovedToolAction action)
    {
        string settingsId = toolId == "verible-format" ? "verible" : toolId;
        _executionLimits.TryGetValue(settingsId, out ApprovedToolExecutionLimits? configured);
        return new ApprovedToolExecutionLimits(
            Math.Min((int)action.MaximumDuration.TotalMilliseconds,
                configured?.MaximumDurationMilliseconds ?? 300_000),
            Math.Min(action.MaximumOutputBytesPerStream, configured?.MaximumOutputBytesPerStream ?? 8 * 1024 * 1024),
            Math.Min(action.MaximumInputBytes, configured?.MaximumInputBytes ?? 112 * 1024 * 1024),
            Math.Min(action.MaximumArtifactBytes, configured?.MaximumArtifactBytes ?? 64 * 1024 * 1024));
    }

    private static async Task WatchOutputAsync(string path, long maximumBytes,
        CancellationToken stop, CancellationTokenSource artifactExceeded)
    {
        try
        {
            while (true)
            {
                stop.ThrowIfCancellationRequested();
                FileInfo file = new FileInfo(path);
                if (file.LinkTarget is not null || new DirectoryInfo(path).LinkTarget is not null ||
                    (file.Exists && file.Length > maximumBytes))
                {
                    artifactExceeded.Cancel();
                    return;
                }
                await Task.Delay(TimeSpan.FromMilliseconds(25), stop);
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // An unreadable or swapped directory entry is never permitted to complete.
            artifactExceeded.Cancel();
        }
    }

    private static ToolExecutionReceipt Denied(string toolId, string actionId, string diagnostic) =>
        new(toolId, actionId, ToolRunStatus.Blocked, -1, null, null, null, null, null, false, diagnostic);
}

internal static class ToolInvocationDigest
{
    // IReadOnlyList and byte[] may still be owned and changed by the caller. Bind
    // validation, approval consumption, launch and receipt to one private copy.
    internal static StudioToolRequest Snapshot(StudioToolRequest request) => request is null ? null! :
        new(request.ToolId, request.Arguments?.ToArray()!, request.Workspace, request.Timeout,
            request.StandardInput?.ToArray(), request.InputTreeSha256);

    internal static string ForRequest(StudioToolRequest request) => Hash([
        request.ToolId ?? "", request.Workspace ?? "", request.Timeout.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture),
        request.StandardInput is null ? "no-stdin" : Convert.ToHexString(SHA256.HashData(request.StandardInput)),
        request.InputTreeSha256 ?? "no-input-tree",
        .. (request.Arguments ?? []).Select(x => x ?? "")]);

    internal static string ForInvocation(ApprovedToolProvider provider, ApprovedToolAction action, StudioToolRequest request,
        ApprovedToolExecutionLimits limits) =>
        Hash([provider.Id, provider.VersionPin, provider.ExecutableSha256, provider.AbsoluteExecutablePath,
            action.Id, action.Permission, action.ArgumentPolicy.ToString(), .. request.Arguments,
            request.Workspace, request.Timeout.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture),
            limits.MaximumDurationMilliseconds.ToString(System.Globalization.CultureInfo.InvariantCulture),
            limits.MaximumOutputBytesPerStream.ToString(System.Globalization.CultureInfo.InvariantCulture),
            limits.MaximumInputBytes.ToString(System.Globalization.CultureInfo.InvariantCulture),
            limits.MaximumArtifactBytes.ToString(System.Globalization.CultureInfo.InvariantCulture),
            request.StandardInput is null ? "no-stdin" : Convert.ToHexString(SHA256.HashData(request.StandardInput)),
            request.InputTreeSha256 ?? "no-input-tree",
            .. action.AllowEmptyStdout ? new[] { "allow-empty-stdout" } : Array.Empty<string>(),
            .. action.Duplex ? new[] { "duplex", action.MaximumInputBytes.ToString(System.Globalization.CultureInfo.InvariantCulture) } : Array.Empty<string>()]);

    // Length-prefixed UTF-8 fields prevent separator/argv ambiguity and are deterministic.
    private static string Hash(IEnumerable<string> values)
    {
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (string value in values)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(value);
            hash.AppendData(BitConverter.GetBytes(System.Net.IPAddress.HostToNetworkOrder(bytes.Length)));
            hash.AppendData(bytes);
        }
        return Convert.ToHexString(hash.GetHashAndReset());
    }
}
