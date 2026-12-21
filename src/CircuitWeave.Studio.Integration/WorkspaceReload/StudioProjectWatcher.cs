namespace CircuitWeave.Studio.Integration;

/// <summary>
/// Observes the stable studio.project.json pointer and optional exact package files.
/// Never starts any process.
/// Existing ArtifactsChanged event/constructor remain available to the WinUI consumer.
/// </summary>
public sealed class StudioProjectWatcher : IDisposable
{
    private readonly FileSystemWatcher[] _watchers;
    private readonly object _gate = new();
    private readonly string _manifestPath;
    private readonly Dictionary<string, HashSet<string>> _trackedNamesByDirectory;
    private readonly TimeSpan _debounce;
    private CancellationTokenSource? _pending;
    private bool _disposed;

    public event EventHandler? ArtifactsChanged;
    public event EventHandler<StudioWatcherFaultEventArgs>? Faulted;

    public StudioProjectWatcher(string projectPath)
        : this(projectPath, TimeSpan.FromMilliseconds(150)) { }

    public StudioProjectWatcher(string projectPath, TimeSpan debounce)
        : this(projectPath, [], debounce) { }

    public StudioProjectWatcher(string projectPath, IReadOnlyList<string> additionalExactPaths)
        : this(projectPath, additionalExactPaths, TimeSpan.FromMilliseconds(150)) { }

    public StudioProjectWatcher(string projectPath, IReadOnlyList<string> additionalExactPaths, TimeSpan debounce)
    {
        if (debounce < TimeSpan.Zero || debounce > TimeSpan.FromSeconds(30))
            throw new ArgumentOutOfRangeException(nameof(debounce));
        _debounce = debounce;
        _manifestPath = Path.GetFullPath(projectPath);
        if (Path.GetFileName(_manifestPath) != "studio.project.json")
            throw new ArgumentException("Only studio.project.json can be watched.", nameof(projectPath));
        if (additionalExactPaths is null)
            throw new ArgumentNullException(nameof(additionalExactPaths));
        if (additionalExactPaths.Count > 8)
            throw new ArgumentOutOfRangeException(nameof(additionalExactPaths), "At most eight additional files can be watched.");
        _ = Path.GetDirectoryName(_manifestPath)
            ?? throw new ArgumentException("Project path has no directory.", nameof(projectPath));
        _trackedNamesByDirectory = new(OperatingSystem.IsWindows()
            ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        AddTracked(_manifestPath);
        foreach (string additionalPath in additionalExactPaths)
        {
            if (string.IsNullOrWhiteSpace(additionalPath) || !Path.IsPathFullyQualified(additionalPath))
                throw new ArgumentException("Additional watched files must have absolute paths.", nameof(additionalExactPaths));
            string fullPath = Path.GetFullPath(additionalPath);
            if (string.Equals(fullPath, _manifestPath, OperatingSystem.IsWindows()
                ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)) continue;
            AddTracked(fullPath);
        }
        List<FileSystemWatcher> watchers = new List<FileSystemWatcher>(_trackedNamesByDirectory.Count);
        try
        {
            foreach (string watchedDirectory in _trackedNamesByDirectory.Keys)
                watchers.Add(CreateWatcher(watchedDirectory));
            _watchers = watchers.ToArray();
        }
        catch
        {
            foreach (FileSystemWatcher watcher in watchers)
            {
                watcher.EnableRaisingEvents = false;
                watcher.Changed -= Changed;
                watcher.Created -= Changed;
                watcher.Renamed -= Renamed;
                watcher.Deleted -= Changed;
                watcher.Error -= Error;
                watcher.Dispose();
            }
            throw;
        }

        void AddTracked(string fullPath)
        {
            string parent = Path.GetDirectoryName(fullPath)
                ?? throw new ArgumentException("Watched path has no directory.", nameof(additionalExactPaths));
            if (!_trackedNamesByDirectory.TryGetValue(parent, out HashSet<string>? names))
                _trackedNamesByDirectory.Add(parent, names = new HashSet<string>(
                    OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal));
            names.Add(Path.GetFileName(fullPath));
        }

        FileSystemWatcher CreateWatcher(string watchedDirectory)
        {
            FileSystemWatcher watcher = new FileSystemWatcher(watchedDirectory)
            {
                IncludeSubdirectories = false,
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size |
                               NotifyFilters.FileName | NotifyFilters.CreationTime,
                Filter = "*",
                EnableRaisingEvents = false
            };
            watcher.Changed += Changed;
            watcher.Created += Changed;
            watcher.Renamed += Renamed;
            watcher.Deleted += Changed;
            watcher.Error += Error;
            watcher.EnableRaisingEvents = true;
            return watcher;
        }
    }

    private void Changed(object sender, FileSystemEventArgs args)
    {
        if (IsTracked(sender, args.Name)) Schedule();
    }

    private void Renamed(object sender, RenamedEventArgs args)
    {
        if (IsTracked(sender, args.Name) || IsTracked(sender, args.OldName)) Schedule();
    }

    private bool IsTracked(object sender, string? name) =>
        name is not null && sender is FileSystemWatcher watcher &&
        _trackedNamesByDirectory.TryGetValue(watcher.Path, out HashSet<string>? names) && names.Contains(name);

    private void Error(object sender, ErrorEventArgs args)
        => PublishFault(args.GetException());

    internal void PublishFault(Exception error)
    {
        lock (_gate)
        {
            if (_disposed) return;
        }
        StudioWatcherFaultEventArgs fault = new StudioWatcherFaultEventArgs(
            "File watcher overflow/fault; rescan required: " + error.Message);
        if (Faulted is { } subscribers)
            foreach (EventHandler<StudioWatcherFaultEventArgs> observer in subscribers.GetInvocationList())
            {
                try { observer(this, fault); }
                catch (Exception) { /* observers must never break the filesystem callback */ }
            }
        Schedule();
    }

    private void Schedule()
    {
        CancellationTokenSource? previous;
        CancellationTokenSource next;
        lock (_gate)
        {
            if (_disposed) return;
            previous = _pending;
            next = new CancellationTokenSource();
            _pending = next;
        }
        // A previous debounce may have completed and disposed its CTS between
        // replacing _pending and Cancel(). A burst must never crash the FS callback.
        try { previous?.Cancel(); }
        catch (ObjectDisposedException) { }
        _ = DebounceAsync(next);
    }

    private async Task DebounceAsync(CancellationTokenSource pending)
    {
        try
        {
            CancellationToken token = pending.Token;
            await Task.Delay(_debounce, token).ConfigureAwait(false);
            // A publisher writes staging files first and renames this pointer last.
            // A direct write is not considered ready until two bounded reads agree.
            for (int attempt = 0; attempt < 5; attempt++)
            {
                token.ThrowIfCancellationRequested();
                byte[]? first = null;
                byte[]? last = null;
                try
                {
                    if (File.Exists(_manifestPath))
                    {
                        first = await StudioWorkspaceLoader.ReadBoundedAsync(_manifestPath,
                            4 * 1024 * 1024, token).ConfigureAwait(false);
                        await Task.Delay(40, token).ConfigureAwait(false);
                        last = await StudioWorkspaceLoader.ReadBoundedAsync(_manifestPath,
                            4 * 1024 * 1024, token).ConfigureAwait(false);
                    }
                    // Deleted pointer also notifies: the coordinator must retain the last
                    // valid session and surface a rejection, not silently go blank.
                    if (first is null || (last is not null && first.AsSpan().SequenceEqual(last)))
                    {
                        lock (_gate)
                        {
                            if (_disposed || !ReferenceEquals(_pending, pending)) return;
                        }
                        NotifyChanged();
                        return;
                    }
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
                catch (IOException) { /* still being renamed/written; retry */ }
                catch (UnauthorizedAccessException) { /* report through loader below */ }
                await Task.Delay(40, token).ConfigureAwait(false);
            }
            lock (_gate)
            {
                if (_disposed || !ReferenceEquals(_pending, pending)) return;
            }
            NotifyChanged();
        }
        catch (OperationCanceledException) { /* coalesced or disposed */ }
        finally
        {
            lock (_gate)
            {
                if (ReferenceEquals(_pending, pending)) _pending = null;
            }
            pending.Dispose();
        }
    }

    private void NotifyChanged()
    {
        if (ArtifactsChanged is not { } subscribers) return;
        foreach (EventHandler observer in subscribers.GetInvocationList())
        {
            try { observer(this, EventArgs.Empty); }
            catch (Exception) { /* a faulty subscriber must not stop future reloads */ }
        }
    }

    public void Dispose()
    {
        CancellationTokenSource? pending;
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            pending = _pending;
            _pending = null;
        }
        foreach (FileSystemWatcher watcher in _watchers)
        {
            watcher.EnableRaisingEvents = false;
            watcher.Changed -= Changed;
            watcher.Created -= Changed;
            watcher.Renamed -= Renamed;
            watcher.Deleted -= Changed;
            watcher.Error -= Error;
            watcher.Dispose();
        }
        try { pending?.Cancel(); }
        catch (ObjectDisposedException) { }
    }
}

/// <summary>Immutable diagnostic; never a proof or an instruction to execute metadata.</summary>
public sealed class StudioWatcherFaultEventArgs : EventArgs
{
    public string Diagnostic { get; }
    public StudioWatcherFaultEventArgs(string diagnostic) => Diagnostic = diagnostic;
}
