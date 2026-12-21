namespace CircuitWeave.Studio.Schematic.External;

public enum YosysObservationCompletionKind
{
    Stale,
    MonitoringFailed,
    Stopped
}

public sealed record YosysObservationCompletion(YosysObservationCompletionKind Kind, string Reason);

/// <summary>Best-effort fail-closed invalidation; a change event is not a byte comparison.</summary>
public sealed class YosysObservationMonitor : IDisposable
{
    private readonly FileSystemWatcher watcher;
    private readonly FileSystemWatcher? parentWatcher;
    private readonly HashSet<string> selected;
    private readonly TaskCompletionSource<YosysObservationCompletion> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int disposed;
    public Task<YosysObservationCompletion> Completion => completion.Task;

    private YosysObservationMonitor(string root, IReadOnlyList<string> relativeFiles)
    {
        if (!Path.IsPathFullyQualified(root) || relativeFiles.Count is < 1 or > 128)
            throw new ArgumentException("Choose an absolute root and 1–128 selected files.");
        root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        selected = new HashSet<string>(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        foreach (string relative in relativeFiles)
        {
            if (Path.IsPathRooted(relative)) throw new ArgumentException("Selected file must be relative.");
            string full = Path.GetFullPath(Path.Combine(root, relative));
            string check = Path.GetRelativePath(root, full);
            if (check == ".." || check.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) || !selected.Add(full))
                throw new ArgumentException("Invalid or duplicate selected file.");
        }
        watcher = new FileSystemWatcher(root)
        {
            IncludeSubdirectories = true, InternalBufferSize = 32768,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite |
                NotifyFilters.Size | NotifyFilters.CreationTime | NotifyFilters.Attributes
        };
        try
        {
            watcher.Changed += Changed; watcher.Created += Changed; watcher.Deleted += Changed;
            watcher.Renamed += Renamed; watcher.Error += Error;
            // A watcher rooted inside the selected directory may not report that
            // directory itself being renamed or removed. Watch its parent as well.
            string? parent = Path.GetDirectoryName(root);
            if (!string.IsNullOrEmpty(parent))
            {
                parentWatcher = new FileSystemWatcher(parent)
                {
                    IncludeSubdirectories = false,
                    NotifyFilter = NotifyFilters.DirectoryName,
                    InternalBufferSize = 8192
                };
                parentWatcher.Deleted += Changed; parentWatcher.Renamed += Renamed;
                parentWatcher.Error += Error;
                parentWatcher.EnableRaisingEvents = true;
            }
            watcher.EnableRaisingEvents = true;
        }
        catch { parentWatcher?.Dispose(); watcher.Dispose(); throw; }
    }

    public static async Task<YosysObservationMonitor> StartAsync(string root, IReadOnlyList<string> files,
        Func<CancellationToken, Task> requireCurrent, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(requireCurrent);
        YosysObservationMonitor monitor = new YosysObservationMonitor(root, files);
        try
        {
            // Watch first, then re-read: this closes the initial capture/monitoring gap.
            await requireCurrent(token);
            token.ThrowIfCancellationRequested();
            if (monitor.Completion.IsCompleted) throw new InvalidDataException("STALE: source changed while monitoring started.");
            return monitor;
        }
        catch { monitor.Dispose(); throw; }
    }

    private void Changed(object sender, FileSystemEventArgs e) => Check(e.FullPath);
    private void Renamed(object sender, RenamedEventArgs e) { Check(e.OldFullPath); Check(e.FullPath); }
    private void Error(object sender, ErrorEventArgs e) => completion.TrySetResult(
        new YosysObservationCompletion(YosysObservationCompletionKind.MonitoringFailed,
            "BLOCKED: source change monitoring failed."));
    private void Check(string path)
    {
        string candidate = Path.TrimEndingDirectorySeparator(path);
        StringComparison comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (selected.Contains(candidate) || selected.Any(file => file.StartsWith(candidate + Path.DirectorySeparatorChar, comparison)))
            completion.TrySetResult(new YosysObservationCompletion(YosysObservationCompletionKind.Stale,
                "STALE: a selected source or its containing directory changed."));
    }
    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        parentWatcher?.Dispose(); watcher.Dispose(); completion.TrySetResult(
            new YosysObservationCompletion(YosysObservationCompletionKind.Stopped,
                "Source monitoring stopped."));
    }
}
