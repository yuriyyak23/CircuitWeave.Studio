using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.WaveformViewers;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>Explicit, one-use GUI handoff using the common approval bridge.</summary>
public sealed class GtkWaveApprovedHandoff
{
    /// <summary>
    /// Build a byte-bound viewer preview without invoking GTKWave. The UI must
    /// present this result and call OpenAsync only from a separate explicit action.
    /// </summary>
    public async Task<ViewerOpenResult> PreviewAsync(ExternalToolHostSession hostSession,
        string waveformPath, string expectedWaveformSha256,
        CancellationToken token = default)
    {
        if (!OperatingSystem.IsWindows() || System.Runtime.InteropServices.RuntimeInformation.OSArchitecture != System.Runtime.InteropServices.Architecture.X64)
            return new(ViewerStatus.Blocked, "GTKWave handoff requires Windows x64.");
        if (hostSession?.GtkWaveRuntime is not { } runtime ||
            !hostSession.Registry.TryGet("gtkwave", out ApprovedToolProvider? provider) ||
            !provider.Actions.ContainsKey("version") || !provider.Actions.ContainsKey("open"))
            return new(ViewerStatus.Blocked, "GTKWave is not registered with a pinned runtime in the trusted host session.");

        try
        {
            GtkWaveRuntimeSnapshot current = await GtkWaveRuntimeSnapshot.CaptureAsync(
                provider.AbsoluteExecutablePath, runtime.LibraryDirectory, token);
            if (!MatchesRuntime(current, runtime))
                return new(ViewerStatus.Blocked, "STALE: GTKWave executable/runtime differs from the trusted profile.");

            string profileId = "gtkwave:" + provider.VersionPin + ":" +
                provider.ExecutableSha256[..16].ToLowerInvariant();
            ApprovedViewerProfile profile = new ApprovedViewerProfile(profileId,
                ViewerKind.GtkWave, provider.AbsoluteExecutablePath,
                provider.ExecutableSha256, true);
            WaveformViewerAdapter adapter = new(new FixedProfile(profile),
                new DeclineConsent(), new NeverRunViewer());
            return await adapter.PreviewAsync(new ViewerOpenRequest(ViewerKind.GtkWave,
                waveformPath, ExpectedWaveformSha256: expectedWaveformSha256), token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        { return new(ViewerStatus.Cancelled, "Cancelled."); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or
                                   UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception)
        { return new(ViewerStatus.Blocked, "Blocked: " + ex.Message); }
    }

    /// <summary>Digest-bound explicit handoff through the already accepted shared host registry/bridge.</summary>
    public async Task<ViewerOpenResult> OpenAsync(ExternalToolHostSession hostSession,
        ViewerLaunchPreview approvedPreview, bool userApproved, CancellationToken token = default)
    {
        if (!userApproved) return new(ViewerStatus.Blocked, "Explicit approval is required.");
        if (!OperatingSystem.IsWindows() || System.Runtime.InteropServices.RuntimeInformation.OSArchitecture != System.Runtime.InteropServices.Architecture.X64)
            return new(ViewerStatus.Blocked, "GTKWave handoff requires Windows x64.");
        if (hostSession is null || approvedPreview is null || approvedPreview.Viewer != ViewerKind.GtkWave ||
            hostSession.GtkWaveRuntime is null ||
            !hostSession.Registry.TryGet("gtkwave", out ApprovedToolProvider? provider) ||
            !provider.Actions.TryGetValue("version", out ApprovedToolAction? versionAction) ||
            !provider.Actions.TryGetValue("open", out ApprovedToolAction? openAction) ||
            !SafeToolPaths.Equal(provider.AbsoluteExecutablePath, approvedPreview.ExecutablePath) ||
            !string.Equals(provider.ExecutableSha256, approvedPreview.ExecutableSha256, StringComparison.OrdinalIgnoreCase))
            return new(ViewerStatus.Blocked, "GTKWave is not registered in the trusted host session or preview identity differs.");
        string? tokenId = null;
        try
        {
            ToolExecutionReceipt versionReceipt = await ExecuteAsync(versionAction,
                versionAction.ExactArguments, token);
            if (versionReceipt.Status == ToolRunStatus.CleanupUnconfirmed)
                return new(ViewerStatus.CleanupUnconfirmed, "GTKWave version cleanup unconfirmed.");
            if (versionReceipt.Status == ToolRunStatus.Cancelled && token.IsCancellationRequested)
                return new(ViewerStatus.Cancelled, "Cancelled.");
            if (versionReceipt.Status != ToolRunStatus.CompletedUnqualified)
                return new(ViewerStatus.Blocked, versionReceipt.Diagnostic);
            string firstLine = versionReceipt.CapturedStdout.Split('\n', 2)[0].Trim();
            string expected = "GTKWave Analyzer v" + provider.VersionPin;
            if (!(firstLine == expected || firstLine.StartsWith(expected + " ", StringComparison.Ordinal)))
                return new(ViewerStatus.Blocked, "GTKWave version mismatch: " + firstLine);

            tokenId = hostSession.GtkWavePreviewTokens.Register(approvedPreview,
                provider.AbsoluteExecutablePath, provider.ExecutableSha256);
            ApprovedViewerProfile viewerProfile = new ApprovedViewerProfile(approvedPreview.ProfileId,
                ViewerKind.GtkWave, approvedPreview.ExecutablePath, approvedPreview.ExecutableSha256, true);
            WaveformViewerAdapter adapter = new(new FixedProfile(viewerProfile),
                new ExactConsent(approvedPreview),
                new BridgeViewerRunner(async ct => await ExecuteAsync(openAction,
                    ["--open-token", tokenId], ct)));
            return await adapter.OpenAfterUserActionAsync(new ViewerOpenRequest(ViewerKind.GtkWave,
                approvedPreview.WaveformPath, ExpectedWaveformSha256: approvedPreview.WaveformSha256), token);

            async Task<ToolExecutionReceipt> ExecuteAsync(ApprovedToolAction action,
                IReadOnlyList<string> arguments, CancellationToken operationToken)
            {
                StudioToolRequest request = new("gtkwave", arguments,
                    hostSession.TrustedWorkingDirectory, action.MaximumDuration);
                hostSession.Bridge.ApprovalGate.ApproveOnce(request, action.Id, action.Permission);
                return await hostSession.Bridge.Executor.RunDetailedAsync(request, operationToken);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        { return new(ViewerStatus.Cancelled, "Cancelled."); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or
                                   UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception)
        { return new(ViewerStatus.Blocked, "Blocked: " + ex.Message); }
        catch (ToolCleanupUnconfirmedException)
        { return new(ViewerStatus.CleanupUnconfirmed, "GTKWave launch cleanup unconfirmed."); }
        finally
        {
            if (tokenId is not null) hostSession.GtkWavePreviewTokens.Revoke(tokenId);
        }
    }

    private sealed class FixedProfile(ApprovedViewerProfile profile) : IApprovedViewerProfileSource
    {
        public ValueTask<ApprovedViewerProfile?> FindAsync(ViewerKind viewer, CancellationToken token) =>
            ValueTask.FromResult<ApprovedViewerProfile?>(viewer == ViewerKind.GtkWave ? profile : null);
    }
    private sealed class ExactConsent(ViewerLaunchPreview expected) : IViewerUserConsent
    {
        public ValueTask<bool> ConfirmAsync(ViewerLaunchPreview preview, CancellationToken token) =>
            ValueTask.FromResult(preview == expected);
    }
    private sealed class DeclineConsent : IViewerUserConsent
    {
        public ValueTask<bool> ConfirmAsync(ViewerLaunchPreview preview, CancellationToken token) =>
            ValueTask.FromResult(false);
    }
    private sealed class NeverRunViewer : IViewerProcessRunner
    {
        public Task<ViewerProcessOutcome> RunAsync(ViewerProcessInvocation invocation,
            CancellationToken token) =>
            throw new InvalidOperationException("Preview cannot invoke a viewer process.");
    }

    private static bool MatchesRuntime(GtkWaveRuntimeSnapshot current,
        GtkWaveRuntimeProfile pinned) =>
        string.Equals(current.IdentitySha256, pinned.IdentitySha256, StringComparison.OrdinalIgnoreCase) &&
        current.FileSha256.Count == pinned.FileSha256.Count &&
        current.FileSha256.All(file => pinned.FileSha256.TryGetValue(file.Key, out string? sha) &&
            string.Equals(file.Value, sha, StringComparison.OrdinalIgnoreCase));
    private sealed class BridgeViewerRunner(Func<CancellationToken, Task<ToolExecutionReceipt>> execute) : IViewerProcessRunner
    {
        public async Task<ViewerProcessOutcome> RunAsync(ViewerProcessInvocation invocation, CancellationToken token)
        {
            ToolExecutionReceipt receipt = await execute(token);
            if (receipt.Status == ToolRunStatus.CleanupUnconfirmed)
                throw new ToolCleanupUnconfirmedException("GTKWave launch cleanup unconfirmed.");
            if (receipt.Status == ToolRunStatus.Cancelled) throw new OperationCanceledException(token);
            return receipt.Status == ToolRunStatus.CompletedUnqualified && receipt.StartedAndRunning
                ? new ViewerProcessOutcome(null, receipt.Diagnostic) { OwnershipTransferred = true }
                : new ViewerProcessOutcome(-1, receipt.Diagnostic);
        }
    }

    internal sealed class GtkWaveBridgeRunner(GtkWaveRuntimeSnapshot runtime, GtkWavePreviewTokenStore tokens,
        GtkWaveJobLifetime? viewerJobs = null) : IToolProcessRunner
    {
        public async Task<ToolProcessResult> RunAsync(ToolLaunchSpec launch, CancellationToken token)
        {
            bool isVersion = launch.Arguments.Count == 1 && launch.Arguments[0] == "--version";
            ViewerLaunchPreview? preview = null;
            bool isOpen = launch.Arguments.Count == 2 && launch.Arguments[0] == "--open-token" &&
                tokens.TryConsume(launch.Arguments[1], out preview);
            if ((!isVersion && !isOpen) || !SafeToolPaths.Equal(launch.ExecutablePath, runtime.ExecutablePath))
                throw new InvalidDataException("Unapproved GTKWave action.");
            string tempRoot = Path.TrimEndingDirectorySeparator(Path.GetTempPath());
            SafeToolPaths.CheckComponentsNoLinks(tempRoot, directory: true);
            DirectoryInfo home = Directory.CreateTempSubdirectory("cw-gtkwave-home-");
            string? staged = null;
            WindowsGtkWaveJobProcess? process = null;
            bool handedOff = false;
            bool startupMayHaveLiveProcesses = false;
            try
            {
                if (isOpen)
                {
                    staged = Path.Combine(home.FullName, "waveform" + Path.GetExtension(preview!.WaveformPath).ToLowerInvariant());
                    await StageAsync(preview, staged, token);
                }
                string systemRoot = Environment.GetEnvironmentVariable("SystemRoot") ?? throw new InvalidOperationException("SystemRoot unavailable.");
            Dictionary<string, string> environment = new(StringComparer.OrdinalIgnoreCase)
            {
                ["SystemRoot"] = systemRoot,
                ["PATH"] = Path.GetDirectoryName(runtime.ExecutablePath) + ";" + runtime.LibraryDirectory + ";" + Path.Combine(systemRoot, "System32")
            };
            foreach (string? key in new[] { "HOME", "USERPROFILE", "APPDATA", "LOCALAPPDATA", "TEMP", "TMP", "XDG_CONFIG_HOME" })
                environment[key] = home.FullName;
                token.ThrowIfCancellationRequested();
                try
                {
                    process = WindowsGtkWaveJobProcess.Start(runtime.ExecutablePath,
                        [isVersion ? "--version" : staged!], home.FullName, environment);
                }
                catch (WindowsGtkWaveStartException ex)
                {
                    startupMayHaveLiveProcesses = ex.MayHaveLiveProcesses;
                    throw;
                }
                Task<byte[]> stdout = DrainOutputAsync(process.StandardOutput, launch.MaximumOutputBytesPerStream, process);
                Task<byte[]> stderr = DrainOutputAsync(process.StandardError, launch.MaximumOutputBytesPerStream, process);
                if (!isVersion)
                {
                    DateTime deadline = DateTime.UtcNow + TimeSpan.FromMilliseconds(750);
                    while (DateTime.UtcNow < deadline && !process.RootHasExited && await process.HasActiveProcessesAsync(token))
                        await Task.Delay(25, token);
                    if (!await process.IsQuiescentAsync())
                    {
                        token.ThrowIfCancellationRequested();
                        WindowsGtkWaveJobProcess ownedProcess = process;
                        if (viewerJobs is not null)
                        {
                            if (!viewerJobs.TryTrack(stop => MonitorAndCleanupAsync(ownedProcess, stdout, stderr, home, staged, stop)))
                                throw new OperationCanceledException("Viewer owner is shutting down.", token);
                        }
                        else _ = MonitorAndCleanupAsync(ownedProcess, stdout, stderr, home, staged, CancellationToken.None);
                        handedOff = true;
                        process = null;
                        return new ToolProcessResult(0, Encoding.UTF8.GetBytes("viewer started"), [], false, StartedAndRunning: true);
                    }
                }
                await FinishAsync(process, stdout, stderr, token);
                byte[] outBytes = await stdout;
                byte[] errBytes = await stderr;
                return new ToolProcessResult(process.RootExitCode, outBytes, errBytes, false);
            }
            finally
            {
                if (!handedOff)
                {
                    bool safeToClean = process is null && !startupMayHaveLiveProcesses;
                    if (process is not null)
                    {
                        try
                        {
                            if (!await process.IsQuiescentAsync()) process.Terminate();
                            await process.WaitForQuiescenceAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));
                            safeToClean = true;
                        }
                        catch (TimeoutException)
                        {
                            // Never remove a viewer's file while it may still be in use.
                            // Retain the handle and clean only after observed termination.
                            _ = CleanupAfterQuiescenceAsync(process, home, staged);
                            process = null;
                        }
                        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
                        {
                            // Job/process state is uncertain: leave temporary files intact.
                        }
                        process?.Dispose();
                    }
                    if (!safeToClean)
                        throw new ToolCleanupUnconfirmedException("GTKWave startup job cleanup unconfirmed.");
                    process?.Dispose();
                    if (!GtkWaveInvocationCleanup.Delete(home, staged))
                        throw new ToolCleanupUnconfirmedException("GTKWave startup staging cleanup unconfirmed.");
                }
            }
        }

        private static async Task StageAsync(ViewerLaunchPreview preview, string staged, CancellationToken token)
        {
            SafeToolPaths.CheckComponentsNoLinks(preview.WaveformPath, directory: false);
            await using FileStream source = new FileStream(preview.WaveformPath, FileMode.Open, FileAccess.Read,
                FileShare.Read, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
            long length = source.Length;
            if (length <= 0 || length > 8L * 1024 * 1024 * 1024)
                throw new InvalidDataException("Waveform size is outside the allowed limit.");
            await using FileStream destination = new FileStream(staged, FileMode.CreateNew, FileAccess.Write,
                FileShare.None, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
            using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            byte[] buffer = new byte[65536];
            long total = 0;
            int count;
            while ((count = await source.ReadAsync(buffer, token)) != 0)
            {
                total += count;
                if (total > length) throw new InvalidDataException("STALE: waveform grew during capture.");
                hash.AppendData(buffer, 0, count);
                await destination.WriteAsync(buffer.AsMemory(0, count), token);
            }
            if (total != length || !CryptographicOperations.FixedTimeEquals(hash.GetHashAndReset(), Convert.FromHexString(preview.WaveformSha256)))
                throw new InvalidDataException("STALE: waveform changed before launch.");
            await destination.FlushAsync(token);
            SafeToolPaths.CheckComponentsNoLinks(preview.WaveformPath, directory: false);
        }

        private static async Task CleanupAfterQuiescenceAsync(WindowsGtkWaveJobProcess process, DirectoryInfo home, string? staged)
        {
            try
            {
                await process.WaitForQuiescenceAsync(CancellationToken.None);
                process.Dispose();
                GtkWaveInvocationCleanup.Delete(home, staged);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception) { process.Dispose(); }
        }
        private static async Task FinishAsync(WindowsGtkWaveJobProcess process, Task<byte[]> stdout, Task<byte[]> stderr,
            CancellationToken token = default)
        {
            try
            {
                await process.WaitForQuiescenceAsync(token);
            }
            catch (OperationCanceledException)
            {
                process.Terminate();
                await process.WaitForQuiescenceAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));
                throw;
            }
            // Descendants in the job can inherit redirected pipes. They are guaranteed gone
            // before cleanup; bounded drain waiting prevents a duplicated pipe handle from
            // keeping cleanup alive indefinitely. A drain failure does not revoke job quiescence.
            try { await Task.WhenAll(stdout, stderr).WaitAsync(TimeSpan.FromSeconds(2)); }
            catch (TimeoutException)
            {
                process.CloseOutputPipes();
                try { await Task.WhenAll(stdout, stderr).WaitAsync(TimeSpan.FromSeconds(1)); }
                catch (TimeoutException) { }
                catch (IOException) { }
                catch (ObjectDisposedException) { }
                if (!stdout.IsCompleted || !stderr.IsCompleted)
                    throw new IOException("GTKWave output pipes remained open after the job became quiescent.");
            }
            catch (IOException) { }
            catch (ObjectDisposedException) { }
        }

        private static async Task<bool> MonitorAndCleanupAsync(WindowsGtkWaveJobProcess process,
            Task<byte[]> stdout, Task<byte[]> stderr, DirectoryInfo home, string? staged,
            CancellationToken stop)
        {
            bool quiescent = false;
            try
            {
                await FinishAsync(process, stdout, stderr, stop);
                quiescent = true;
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
                // FinishAsync requested job termination and awaited zero active
                // processes. Recheck rather than inferring quiescence from cancellation.
                try { quiescent = await process.IsQuiescentAsync(); }
                catch (Exception) { }
                if (quiescent)
                {
                    process.CloseOutputPipes();
                    try { await Task.WhenAll(stdout, stderr).WaitAsync(TimeSpan.FromSeconds(2)); }
                    catch (Exception) { }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or
                                       System.ComponentModel.Win32Exception or TimeoutException) { }
            finally { process.Dispose(); }
            return quiescent && stdout.IsCompleted && stderr.IsCompleted && GtkWaveInvocationCleanup.Delete(home, staged);
        }
    }

    internal static async Task<byte[]> DrainOutputAsync(Stream stream, int limit, WindowsGtkWaveJobProcess process)
    {
        if (limit <= 0) throw new ArgumentOutOfRangeException(nameof(limit));
        using MemoryStream bytes = new MemoryStream();
        byte[] buffer = new byte[4096];
        while (true)
        {
            int count = await stream.ReadAsync(buffer);
            if (count == 0) return bytes.ToArray();
            if (bytes.Length + count > limit)
            {
                try { process.Terminate(); }
                catch (System.ComponentModel.Win32Exception) { }
                throw new IOException("GTKWave output limit exceeded.");
            }
            bytes.Write(buffer, 0, count);
        }
    }
}

internal static class GtkWaveInvocationCleanup
{
    private const int MaximumCacheEntries = 4096;
    private const int MaximumCacheDepth = 32;
    private static readonly TimeSpan MaximumCleanupDuration = TimeSpan.FromSeconds(5);
    private const long MaximumCacheBytes = 64L * 1024 * 1024;
    private const long MaximumStagedWaveformBytes = 8L * 1024 * 1024 * 1024;

    internal static bool Delete(DirectoryInfo home, string? staged)
        => Delete(home, staged, out _);

    internal static bool Delete(DirectoryInfo home, string? staged, out string? refusal)
    {
        refusal = null;
        try
        {
            System.Diagnostics.Stopwatch cleanupTimer = System.Diagnostics.Stopwatch.StartNew();
            SafeToolPaths.CheckComponentsNoLinks(home.FullName, directory: true);
            string canonicalHome = Path.TrimEndingDirectorySeparator(Path.GetFullPath(home.FullName));
            if (staged is not null)
            {
                SafeToolPaths.CheckComponentsNoLinks(staged, directory: false);
                if (!SafeToolPaths.Equal(Path.GetDirectoryName(staged)!, canonicalHome) ||
                    !Path.GetFileName(staged).StartsWith("waveform.", StringComparison.Ordinal))
                    return false;
                if (new FileInfo(staged).Length > MaximumStagedWaveformBytes) return false;
            }
            int entries = 0;
            long bytes = 0;
            EnsureNoReparsePoints(home.FullName, staged, ref entries, ref bytes, depth: 0, cleanupTimer);
            if (staged is not null) DeleteFileAfterQuiescence(staged, cleanupTimer);
            entries = 0;
            bytes = 0;
            DeleteTreeWithoutFollowingLinks(home.FullName, ref entries, ref bytes, depth: 0, cleanupTimer);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { refusal = ex.Message; return false; }
    }

    private static void EnsureNoReparsePoints(string path, string? staged, ref int entries, ref long bytes,
        int depth, System.Diagnostics.Stopwatch cleanupTimer)
    {
        CheckCleanupBounds(depth, cleanupTimer);
        foreach (string entry in Directory.EnumerateFileSystemEntries(path))
        {
            CheckCleanupBounds(depth, cleanupTimer);
            if (++entries > MaximumCacheEntries) throw new IOException("GTKWave cache entry cleanup limit exceeded.");
            FileAttributes attributes = File.GetAttributes(entry);
            if ((attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("A reparse point appeared in the invocation-owned GTKWave home; cleanup refused.");
            if ((attributes & FileAttributes.Directory) != 0)
                EnsureNoReparsePoints(entry, staged, ref entries, ref bytes, depth + 1, cleanupTimer);
            else if (staged is null || !SafeToolPaths.Equal(entry, staged))
            {
                bytes = checked(bytes + new FileInfo(entry).Length);
                if (bytes > MaximumCacheBytes) throw new IOException("GTKWave cache cleanup byte limit exceeded.");
            }
        }
    }

    private static void DeleteTreeWithoutFollowingLinks(string path, ref int entries, ref long bytes,
        int depth, System.Diagnostics.Stopwatch cleanupTimer)
    {
        CheckCleanupBounds(depth, cleanupTimer);
        foreach (string entry in Directory.EnumerateFileSystemEntries(path))
        {
            CheckCleanupBounds(depth, cleanupTimer);
            if (++entries > MaximumCacheEntries) throw new IOException("GTKWave cache entry cleanup limit exceeded.");
            FileAttributes attributes = File.GetAttributes(entry);
            if ((attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("A reparse point appeared in the invocation-owned GTKWave home; cleanup refused.");
            if ((attributes & FileAttributes.Directory) != 0)
                DeleteTreeWithoutFollowingLinks(entry, ref entries, ref bytes, depth + 1, cleanupTimer);
            else
            {
                bytes = checked(bytes + new FileInfo(entry).Length);
                if (bytes > MaximumCacheBytes) throw new IOException("GTKWave cache cleanup byte limit exceeded.");
                DeleteFileAfterQuiescence(entry, cleanupTimer);
            }
        }
        DeleteDirectoryAfterQuiescence(path, cleanupTimer);
    }

    private static void DeleteFileAfterQuiescence(string path, System.Diagnostics.Stopwatch cleanupTimer)
    {
        IOException? last = null;
        for (int attempt = 0; attempt < 10; attempt++)
        {
            CheckCleanupBounds(depth: 0, cleanupTimer);
            try { File.Delete(path); return; }
            catch (IOException ex) { last = ex; Thread.Sleep(50); }
        }
        throw last ?? new IOException("Could not delete invocation-owned GTKWave file.");
    }

    private static void DeleteDirectoryAfterQuiescence(string path, System.Diagnostics.Stopwatch cleanupTimer)
    {
        IOException? last = null;
        for (int attempt = 0; attempt < 10; attempt++)
        {
            CheckCleanupBounds(depth: 0, cleanupTimer);
            try { Directory.Delete(path, recursive: false); return; }
            catch (IOException ex) { last = ex; Thread.Sleep(50); }
        }
        throw last ?? new IOException("Could not delete invocation-owned GTKWave directory.");
    }

    private static void CheckCleanupBounds(int depth, System.Diagnostics.Stopwatch cleanupTimer)
    {
        if (depth > MaximumCacheDepth) throw new IOException("GTKWave cache cleanup depth limit exceeded.");
        if (cleanupTimer.Elapsed > MaximumCleanupDuration)
            throw new IOException("GTKWave temporary cleanup time limit exceeded.");
    }
}
