using System.Security.Cryptography;
using System.Text;

namespace CircuitWeave.Studio.SourceNavigation;

/// <summary>The decoded text belongs to the bytes whose digest was checked, not a later path re-open.</summary>
public sealed record LocalSourceTarget(
    string AbsolutePath, string Repository, string Commit, int Line, int Column,
    string Sha256, string Utf8Text);

public sealed record LocalSourceResult(
    SourceExplorerStatus Status, LocalSourceTarget? Target, string Diagnostic);

/// <summary>
/// Explicit opt-in local checkout. Does not execute git, shell, code, tools or URI handlers.
/// Local .git/HEAD is a checkout consistency check, not proof of repository authority.
/// </summary>
public sealed class TrustedSourceCheckout
{
    private const int MaxSourceBytes = 4 * 1024 * 1024;
    private readonly string _root;
    private readonly string _repository;

    private TrustedSourceCheckout(string root, string repository)
    {
        _root = root;
        _repository = repository;
    }

    /// <param name="selectedAbsoluteRoot">A directory explicitly selected by the user, not a value from source metadata.</param>
    /// <param name="repositoryIdentity">Repository identifier explicitly approved by the user.</param>
    public static TrustedSourceCheckout SelectLocalRoot(
        string selectedAbsoluteRoot, string repositoryIdentity)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(selectedAbsoluteRoot);
        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryIdentity);
        if (selectedAbsoluteRoot.Contains("://", StringComparison.Ordinal) ||
            selectedAbsoluteRoot.StartsWith(@"\\", StringComparison.Ordinal) ||
            selectedAbsoluteRoot.StartsWith("//", StringComparison.Ordinal) ||
            !Path.IsPathFullyQualified(selectedAbsoluteRoot))
            throw new ArgumentException("Select a fully qualified local directory, not a remote URL, UNC or relative path.");
        string root = Path.GetFullPath(selectedAbsoluteRoot);
        if (!Directory.Exists(root) || HasReparsePointInAncestors(root))
            throw new InvalidDataException("Selected root is missing or traverses a reparse point.");
        string dotGit = Path.Combine(root, ".git");
        if (!Directory.Exists(dotGit) || HasReparsePointInAncestors(dotGit))
            throw new InvalidDataException("A local .git directory is required (linked worktrees are not supported).");
        _ = ReadCheckedOutCommit(root);
        return new(root, repositoryIdentity);
    }

    /// <summary>
    /// Resolve only a selection made by this index, not a caller-authored node/status.
    /// v1 source locations remain UNQUALIFIED regardless of local hash equality.
    /// The caller supplies a full SHA-256 file pin independently of sourceIdentityDigest.
    /// </summary>
    public Task<LocalSourceResult> ResolveAsync(
        SourceExplorerIndex index, string graphNodeId, string? expectedFileSha256,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(index);
        ArgumentException.ThrowIfNullOrWhiteSpace(graphNodeId);
        cancellationToken.ThrowIfCancellationRequested();
        return ResolveSelectionAsync(index.ByGraphNodeId(graphNodeId), expectedFileSha256, cancellationToken);
    }

    /// <summary>Exact signature-bearing symbol lookup; ambiguous overload candidates cannot open a file.</summary>
    public Task<LocalSourceResult> ResolveSymbolAsync(
        SourceExplorerIndex index, string exactSymbolId, string? expectedFileSha256,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(index);
        ArgumentException.ThrowIfNullOrWhiteSpace(exactSymbolId);
        cancellationToken.ThrowIfCancellationRequested();
        return ResolveSelectionAsync(index.BySymbolId(exactSymbolId), expectedFileSha256, cancellationToken);
    }

    private async Task<LocalSourceResult> ResolveSelectionAsync(
        SourceExplorerSelection selection, string? expectedFileSha256,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (selection.Status != SourceExplorerStatus.Unqualified ||
            selection.Candidates.Count != 1 || selection.Unique is not { } node ||
            node.Status != SourceExplorerStatus.Unqualified || node.Origin is not { } origin ||
            origin.SymbolId is null || origin.Line is not > 0 || origin.Column is not > 0)
            return new(selection.Status == SourceExplorerStatus.Unqualified
                    ? SourceExplorerStatus.Ambiguous : selection.Status,
                null, "Index did not produce one unqualified exact source candidate.");
        if (!SourceExplorerIndex.IsSafeRelativePath(origin.RelativePath) ||
            !string.Equals(origin.Repository, _repository, StringComparison.Ordinal))
            return new(SourceExplorerStatus.Blocked, null, "Unsafe path or unapproved repository identity.");
        if (!SourceExplorerIndex.IsFullCommit(origin.Commit))
            return new(SourceExplorerStatus.Partial, null, "Full commit identity is required.");
        if (expectedFileSha256 is not { Length: 64 } || !expectedFileSha256.All(Uri.IsHexDigit))
            return new(SourceExplorerStatus.Blocked, null, "An independently supplied full source-file SHA-256 pin is required.");
        try
        {
            string head = ReadCheckedOutCommit(_root);
            if (!string.Equals(origin.Commit, head, StringComparison.OrdinalIgnoreCase))
                return new(SourceExplorerStatus.Stale, null, "Checked-out HEAD differs from source origin commit.");
            string[] segments = origin.RelativePath.Replace('\\', '/').Split('/');
            string filePath = Path.GetFullPath(Path.Combine([_root, .. segments]));
            string prefix = Path.EndsInDirectorySeparator(_root) ? _root :
                _root + Path.DirectorySeparatorChar;
            if (!filePath.StartsWith(prefix, OperatingSystem.IsWindows() ?
                    StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) ||
                HasReparsePointInAncestors(filePath))
                return new(SourceExplorerStatus.Blocked, null, "Traversal or reparse point detected.");
            cancellationToken.ThrowIfCancellationRequested();
            await using FileStream stream = new FileStream(filePath, FileMode.Open, FileAccess.Read,
                FileShare.Read, 81920, FileOptions.Asynchronous | FileOptions.SequentialScan);
            if (stream.Length > MaxSourceBytes)
                return new(SourceExplorerStatus.Blocked, null, "Source exceeds 4 MiB limit.");
            // Bound actual bytes read as well as the initial length: the file may grow mid-read.
            using MemoryStream memory = new MemoryStream((int)Math.Min(stream.Length, MaxSourceBytes));
            byte[] buffer = new byte[81920];
            while (true)
            {
                int remaining = MaxSourceBytes + 1 - (int)memory.Length;
                int read = await stream.ReadAsync(
                    buffer.AsMemory(0, Math.Min(buffer.Length, remaining)), cancellationToken)
                    .ConfigureAwait(false);
                if (read == 0) break;
                memory.Write(buffer, 0, read);
                if (memory.Length > MaxSourceBytes)
                    return new(SourceExplorerStatus.Blocked, null, "Source exceeds 4 MiB limit.");
            }
            byte[] bytes = memory.ToArray();
            string digest = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
            if (!string.Equals(digest, expectedFileSha256, StringComparison.OrdinalIgnoreCase))
                return new(SourceExplorerStatus.Stale, null, "Local file SHA-256 differs from independently supplied pin.");
            if (HasReparsePointInAncestors(filePath) ||
                !string.Equals(ReadCheckedOutCommit(_root), head, StringComparison.OrdinalIgnoreCase))
                return new(SourceExplorerStatus.Stale, null, "Source checkout changed during read.");
            string text = new UTF8Encoding(false, true).GetString(bytes);
            string[] lines = text.Split('\n');
            int lineIndex = origin.Line.Value - 1;
            if (lineIndex >= lines.Length ||
                origin.Column.GetValueOrDefault(1) >
                    lines[lineIndex].TrimEnd('\r').Length + 1)
                return new(SourceExplorerStatus.Stale, null,
                    "Source location falls outside the digest-checked file.");
            return new(SourceExplorerStatus.Unqualified,
                new(filePath, origin.Repository, head, origin.Line.Value,
                    origin.Column.GetValueOrDefault(1), digest, text),
                "Local file bytes and checkout commit matched; provenance still UNQUALIFIED.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
            or ArgumentException or InvalidDataException or DecoderFallbackException)
        {
            return new(SourceExplorerStatus.Blocked, null, "Local source unavailable: " + ex.Message);
        }
    }

    private static bool HasReparsePointInAncestors(string path)
    {
        for (FileSystemInfo? item = File.Exists(path) ? new FileInfo(path) :
             Directory.Exists(path) ? new DirectoryInfo(path) : null;
             item is not null; item = item is FileInfo
                 ? new DirectoryInfo(Path.GetDirectoryName(item.FullName)!)
                 : ((DirectoryInfo)item).Parent)
        {
            if ((item.Attributes & FileAttributes.ReparsePoint) != 0 || item.LinkTarget is not null)
                return true;
        }
        // For a missing leaf, check every existing ancestor too.
        if (!File.Exists(path) && !Directory.Exists(path))
        {
            string? parent = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(parent) && parent != path)
                return HasReparsePointInAncestors(parent);
        }
        return false;
    }

    private static string ReadCheckedOutCommit(string root)
    {
        string dotGit = Path.Combine(root, ".git");
        string headPath = Path.Combine(dotGit, "HEAD");
        if (HasReparsePointInAncestors(headPath)) throw new InvalidDataException("Linked git metadata refused.");
        string head = ReadSmallText(headPath, 512).Trim();
        if (SourceExplorerIndex.IsFullCommit(head)) return head;
        if (!head.StartsWith("ref: refs/heads/", StringComparison.Ordinal))
            throw new InvalidDataException("Unsupported .git/HEAD format.");
        string gitRef = head[5..];
        if (!SourceExplorerIndex.IsSafeRelativePath(gitRef) ||
            !gitRef.StartsWith("refs/heads/", StringComparison.Ordinal))
            throw new InvalidDataException("Unsafe HEAD ref.");
        string refPath = Path.Combine(dotGit, gitRef.Replace('/', Path.DirectorySeparatorChar));
        if (File.Exists(refPath))
        {
            if (HasReparsePointInAncestors(refPath))
                throw new InvalidDataException("Linked git ref refused.");
            string sha = ReadSmallText(refPath, 512).Trim();
            if (SourceExplorerIndex.IsFullCommit(sha)) return sha;
            throw new InvalidDataException("Invalid Git ref digest.");
        }
        string packed = Path.Combine(dotGit, "packed-refs");
        if (HasReparsePointInAncestors(packed)) throw new InvalidDataException("Linked packed-refs refused.");
        if (!File.Exists(packed)) throw new InvalidDataException("HEAD ref is unresolved.");
        foreach (string line in ReadSmallText(packed, 1024 * 1024).Split('\n'))
        {
            string trimmed = line.Trim();
            int split = trimmed.IndexOf(' ');
            if (split <= 0 || trimmed[(split + 1)..] != gitRef) continue;
            string sha = trimmed[..split];
            if (SourceExplorerIndex.IsFullCommit(sha)) return sha;
        }
        throw new InvalidDataException("HEAD ref not present in packed-refs.");
    }

    private static string ReadSmallText(string path, int maxLength)
    {
        long size = new FileInfo(path).Length;
        if (size > maxLength) throw new InvalidDataException("Oversized git metadata.");
        return File.ReadAllText(path, new UTF8Encoding(false, true));
    }
}
