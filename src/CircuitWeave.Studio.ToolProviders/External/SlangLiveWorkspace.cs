using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.RtlSource.External;
using CircuitWeave.Studio.RtlSource.External.Lsp;

namespace CircuitWeave.Studio.ToolProviders.External;

public sealed record SlangSourceLine(int Number, string Text);
public sealed record SlangSourceExcerpt(string FileId, int FocusLine, int FocusColumn,
    string SnapshotSha256, IReadOnlyList<SlangSourceLine> Lines);

/// <summary>Host-owned lifetime of an approved confined multi-query source snapshot.</summary>
public sealed class SlangLiveWorkspace : IAsyncDisposable
{
    private readonly SlangSourceStage stage;
    private readonly SlangPersistentSession session;
    private readonly FileSystemWatcher watcher;
    private readonly FileSystemWatcher? parentWatcher;
    private readonly HashSet<string> selectedPaths;
    private string? invalidationReason;
    private int disposed;

    private SlangLiveWorkspace(SlangSourceStage stage, SlangPersistentSession session, string sourceRoot)
    {
        this.stage = stage;
        this.session = session;
        selectedPaths = stage.Workspace.Files.Select(file => Path.GetFullPath(Path.Combine(sourceRoot,
                file.RelativePath.Replace('/', Path.DirectorySeparatorChar))))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        watcher = new FileSystemWatcher(sourceRoot)
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite |
                           NotifyFilters.Size | NotifyFilters.CreationTime | NotifyFilters.Attributes,
            InternalBufferSize = 32768
        };
        try
        {
            watcher.Changed += Changed;
            watcher.Created += Changed;
            watcher.Deleted += Changed;
            watcher.Renamed += Renamed;
            watcher.Error += WatcherError;
            // A watcher rooted in the workspace may not observe its own rename.
            string? parent = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(sourceRoot));
            if (!string.IsNullOrEmpty(parent))
            {
                parentWatcher = new FileSystemWatcher(parent)
                {
                    IncludeSubdirectories = false,
                    NotifyFilter = NotifyFilters.DirectoryName,
                    InternalBufferSize = 8192
                };
                parentWatcher.Deleted += Changed;
                parentWatcher.Renamed += Renamed;
                parentWatcher.Error += WatcherError;
                parentWatcher.EnableRaisingEvents = true;
            }
            watcher.EnableRaisingEvents = true;
        }
        catch { parentWatcher?.Dispose(); watcher.Dispose(); throw; }
    }
    public string SnapshotSha256 => stage.Workspace.Source.SnapshotDigest;
    public Task<ToolExecutionReceipt> Completion => session.Completion;
    public async IAsyncEnumerable<SlangDiagnosticObservation> ReadDiagnosticsAsync(
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken token = default)
    {
        await foreach (SlangDiagnosticObservation findings in session.ReadDiagnosticsAsync(token))
        {
            if (Volatile.Read(ref disposed) != 0 || InvalidationReason is not null || session.Completion.IsCompleted)
                yield break;
            bool current = true;
            try { await RequireCurrentAsync(token); }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ObjectDisposedException)
            {
                current = false;
                Invalidate("STALE: unable to revalidate the selected source before delivering diagnostics.");
            }
            if (!current || Volatile.Read(ref disposed) != 0 || InvalidationReason is not null || session.Completion.IsCompleted)
                yield break;
            yield return findings;
        }
    }
    public string? InvalidationReason => Volatile.Read(ref invalidationReason);

    public static async Task<SlangLiveWorkspace> OpenAsync(string path, string version, string sha,
        string sourceRoot, IReadOnlyList<string> files, string top, IReadOnlyList<string> includes,
        IReadOnlyDictionary<string, string> defines, bool userApproved, CancellationToken token = default,
        IReadOnlyDictionary<string, ApprovedToolExecutionLimits>? executionLimits = null)
    {
        if (!userApproved) throw new UnauthorizedAccessException("Explicit approval is required.");
        token.ThrowIfCancellationRequested();
        if (!SlangExecutionPolicy.IsSourceExecutionEnabled)
            throw new InvalidDataException(SlangExecutionPolicy.SourceExecutionBlockedReason);
        if (!OperatingSystem.IsWindows() || System.Runtime.InteropServices.RuntimeInformation.OSArchitecture != System.Runtime.InteropServices.Architecture.X64)
            throw new PlatformNotSupportedException("The slang session requires Windows x64.");
        if (!string.Equals(Path.GetFileName(path), "slang-server.exe", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Select slang-server.exe.");
        SlangSourceStage stage = await SlangSourceStage.CreateAsync(sourceRoot, files, top, includes, defines, token);
        try
        {
            ApprovedToolAction check = new ApprovedToolAction("version", "studio.tools.language", ["--version"],
                TimeSpan.FromSeconds(5), 4096);
            ApprovedToolAction action = new ApprovedToolAction("session", "studio.tools.language", [],
                TimeSpan.FromMinutes(2), 8 * 1024 * 1024, duplex: true, maximumInputBytes: 112 * 1024 * 1024);
            ApprovedToolProvider provider = new ApprovedToolProvider("slang-server", version, sha,
                Path.GetDirectoryName(path) ?? "", path, stage.Root, [check, action]);
            ApprovedToolBridge bridge = new ApprovedToolBridge(new ApprovedToolRegistry([provider]), new WindowsSlangVersionAppContainerRunner(),
                duplexRunner: new WindowsSlangAppContainerRunner(), executionLimits: executionLimits);
            AppContainerInputTreeManifest inputTree = stage.CreateAppContainerInputManifest();
            StudioToolRequest checkRequest = inputTree.Bind(new StudioToolRequest(provider.Id, check.ExactArguments, stage.Root, TimeSpan.FromSeconds(5)));
            bridge.ApprovalGate.ApproveOnce(checkRequest, check.Id, check.Permission);
            ToolExecutionReceipt checkResult = await bridge.Executor.RunDetailedWithInputTreeAsync(
                checkRequest, inputTree, token);
            if (checkResult.Status != ToolRunStatus.CompletedUnqualified || checkResult.CapturedStderr.Length != 0 ||
                checkResult.CapturedStdout.Trim() != "slang-server version " + provider.VersionPin)
                throw new InvalidDataException("Server version check failed: " + checkResult.Diagnostic);
            string rules = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(stage.Workspace.ServerConfigurationJson)));
            StudioToolRequest request = stage.CreateAppContainerInputManifest().Bind(
                new StudioToolRequest(provider.Id, action.ExactArguments, stage.Root, TimeSpan.FromMinutes(2)));
            bridge.ApprovalGate.ApproveOnce(request, action.Id, action.Permission);
            SlangPersistentSession session = await SlangPersistentSession.OpenAsync(bridge.Executor, stage, request,
                provider.VersionPin, provider.ExecutableSha256, rules, token);
            SlangLiveWorkspace? live = null;
            try
            {
                live = new SlangLiveWorkspace(stage, session, sourceRoot);
                // Close the gap between initial capture and watcher activation.
                await live.RequireCurrentAsync(token);
                return live;
            }
            catch
            {
                if (live is not null) await live.DisposeAsync();
                else await session.DisposeAsync();
                throw;
            }
        }
        catch { stage.Dispose(); throw; }
    }

    public async Task<SlangNavigationResult> QueryAsync(string file, int line, int column, bool references,
        CancellationToken token = default, bool refreshDiagnostics = false)
    {
        ThrowIfInvalidated();
        SlangNavigationResult result = await session.QueryAsync(new HdlExternalLocation(file, line, column,
            null, stage.Workspace.Source.SnapshotDigest) { DocumentVersion = 1 }, references, token, refreshDiagnostics);
        await RequireCurrentAsync(token);
        if (session.Completion.IsCompleted)
            throw new InvalidDataException("STALE: session ended before navigation results could be delivered.");
        return result;
    }

    public async Task<SlangNavigationResult> RefreshAllDiagnosticsAsync(CancellationToken token = default)
    {
        ThrowIfInvalidated();
        HdlExternalLocation origin = new HdlExternalLocation(stage.Workspace.Files[0].RelativePath, 1, 1,
            null, stage.Workspace.Source.SnapshotDigest) { DocumentVersion = 1 };
        SlangNavigationResult result = await session.QueryAsync(origin, false, token, refreshAllDiagnostics: true);
        await RequireCurrentAsync(token);
        if (session.Completion.IsCompleted)
            throw new InvalidDataException("STALE: session ended before diagnostic results could be delivered.");
        return result;
    }

    /// <summary>Read only from the selected immutable snapshot; never resolve a server-supplied path.</summary>
    public async Task<SlangSourceExcerpt> ReadExcerptAsync(HdlExternalLocation location, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(location);
        await RequireCurrentAsync(token);
        if (session.Completion.IsCompleted || location.SnapshotDigest != SnapshotSha256)
            throw new InvalidDataException("STALE: source location belongs to a different or closed session.");
        HdlPinnedFile file = stage.Workspace.Files.SingleOrDefault(f => string.Equals(f.RelativePath, location.FileId, StringComparison.Ordinal))
            ?? throw new InvalidDataException("Source file is not part of the selected snapshot.");
        if (location.DocumentVersion != file.DocumentVersion || location.Line < 1 || location.Column < 1)
            throw new InvalidDataException("Invalid or stale source position.");
        string[] lines = file.Utf8Text.Split('\n');
        if (location.Line > lines.Length) throw new InvalidDataException("Source line is outside the selected snapshot.");
        string selectedLine = lines[location.Line - 1].TrimEnd('\r');
        int column = location.Column - 1;
        if (column > selectedLine.Length || (column < selectedLine.Length && char.IsLowSurrogate(selectedLine[column])))
            throw new InvalidDataException("UTF-16 source column is outside the selected snapshot.");
        int first = Math.Max(1, location.Line - 3);
        int last = Math.Min(lines.Length, location.Line + 3);
        List<SlangSourceLine> excerpt = new List<SlangSourceLine>(last - first + 1);
        for (int number = first; number <= last; number++)
        {
            token.ThrowIfCancellationRequested();
            string text = lines[number - 1].TrimEnd('\r');
            const int maxChars = 512;
            int start = number == location.Line ? Math.Clamp(column - maxChars / 2, 0, Math.Max(0, text.Length - maxChars)) : 0;
            if (start > 0 && start < text.Length && char.IsLowSurrogate(text[start])) start--;
            int end = Math.Min(text.Length, start + maxChars);
            if (end < text.Length && char.IsLowSurrogate(text[end])) end--;
            string visible = (start > 0 ? "…" : "") + text[start..end] + (end < text.Length ? "…" : "");
            excerpt.Add(new(number, visible));
        }
        await RequireCurrentAsync(token);
        if (session.Completion.IsCompleted) throw new InvalidDataException("Session ended while reading the source.");
        return new(file.RelativePath, location.Line, location.Column, SnapshotSha256, excerpt.AsReadOnly());
    }

    public async Task RequireCurrentAsync(CancellationToken token = default)
    {
        ThrowIfInvalidated();
        try { await stage.RequireCurrentAsync(token); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Invalidate("STALE: selected source or staging snapshot cannot be revalidated.");
            throw;
        }
        ThrowIfInvalidated();
    }

    private void Changed(object sender, FileSystemEventArgs e) => InvalidateIfSelected(e.FullPath);
    private void Renamed(object sender, RenamedEventArgs e)
    {
        InvalidateIfSelected(e.OldFullPath);
        InvalidateIfSelected(e.FullPath);
    }
    private void WatcherError(object sender, ErrorEventArgs e) =>
        Invalidate("BLOCKED: source change monitoring failed; reopen the session.");

    private void InvalidateIfSelected(string path)
    {
        string candidate = Path.TrimEndingDirectorySeparator(path);
        if (selectedPaths.Contains(candidate) || selectedPaths.Any(file => file.StartsWith(
                candidate + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)))
            Invalidate("STALE: a selected source or its containing directory changed.");
    }
    private void Invalidate(string reason)
    {
        if (Volatile.Read(ref disposed) != 0) return;
        if (Interlocked.CompareExchange(ref invalidationReason, reason, null) is null)
            session.Abort();
    }
    private void ThrowIfInvalidated()
    {
        if (InvalidationReason is { } reason) throw new InvalidDataException(reason);
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        parentWatcher?.Dispose();
        watcher.Dispose();
        try { await session.DisposeAsync(); }
        finally { stage.Dispose(); }
    }
}
