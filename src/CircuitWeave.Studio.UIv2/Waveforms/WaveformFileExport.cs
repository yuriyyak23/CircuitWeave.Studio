using System.Text;

namespace CircuitWeave.Studio.UIv2.Waveforms;

internal sealed record WaveformExportContext(object? Viewport, string? Signal);

/// <summary>Local UI-thread picker custody. A rendered A-B-A change creates a new scope;
/// invalidation never releases a pending picker before its own finally.</summary>
internal sealed class WaveformExportGate
{
    internal sealed class Scope(object viewport, string signal)
    {
        internal object Viewport { get; } = viewport;
        internal string Signal { get; } = signal;
    }

    private Scope? _scope;
    private object? _owner;
    internal bool Busy => _owner is not null;

    internal Scope? Resolve(object? viewport, string? signal)
    {
        if (viewport is null || signal is null) return _scope = null;
        if (_scope is null || !ReferenceEquals(_scope.Viewport, viewport) ||
            !string.Equals(_scope.Signal, signal, StringComparison.Ordinal))
            _scope = new Scope(viewport, signal);
        return _scope;
    }

    internal void Invalidate() => _scope = null;

    internal bool CanBegin(Scope? captured, bool stale) =>
        captured is not null && ReferenceEquals(captured, _scope) && !stale && _owner is null;

    internal object? TryBegin(Scope? captured, bool stale)
    {
        if (!CanBegin(captured, stale)) return null;
        return _owner = new object();
    }

    internal bool CanComplete(Scope? captured, object? owner, bool stale) =>
        captured is not null && ReferenceEquals(captured, _scope) &&
        owner is not null && ReferenceEquals(owner, _owner) && !stale;

    internal bool Finish(object owner)
    {
        if (!ReferenceEquals(owner, _owner)) return false;
        _owner = null;
        return true;
    }
}

internal static class WaveformFileExport
{
    // The picker selects a destination, not permission to replace an existing file.
    public static void WriteNew(string path, string projectPath, string extension, string text)
    {
        if (!Path.IsPathFullyQualified(path) || !Path.IsPathFullyQualified(projectPath) ||
            extension is not (".csv" or ".svg") ||
            !Path.GetExtension(path).Equals(extension, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Choose an absolute destination with the requested extension.");
        string full = Path.GetFullPath(path);
        string root = Path.GetDirectoryName(Path.GetFullPath(projectPath))!;
        string relative = Path.GetRelativePath(root, full);
        if (!Path.IsPathRooted(relative) && relative != ".." &&
            !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw new InvalidDataException("Choose a destination outside the publication.");
        if (new Uri(full).IsUnc)
            throw new InvalidDataException("Choose a local destination.");
        for (DirectoryInfo? directory = new(Path.GetDirectoryName(full)!); directory is not null; directory = directory.Parent)
            if ((directory.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Destination directories cannot contain links or reparse points.");
        using FileStream stream = new(full, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        using StreamWriter writer = new(stream, new UTF8Encoding(false));
        writer.Write(text);
    }
}
