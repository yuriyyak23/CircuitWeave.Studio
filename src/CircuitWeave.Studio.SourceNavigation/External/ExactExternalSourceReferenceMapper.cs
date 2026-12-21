// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.ObjectModel;

namespace CircuitWeave.Studio.SourceNavigation.External;

/// <summary>
/// A host-admitted opaque external file ID. ExpectedFileSha256 is independently pinned
/// against local bytes; SourceIdentityDigest from source-map v1 is NOT a file hash.
/// </summary>
public sealed record AdmittedExternalSourceFile(
    string FileId, string Repository, string Commit, string RelativePath,
    string ExpectedFileSha256);

/// <summary>
/// Binds a tool location to ONE index-owned v1 source candidate and optionally to bytes
/// from an explicitly selected TrustedSourceCheckout. No external path is ever opened.
/// Source identities remain UNQUALIFIED (not proof of source-to-RTL equivalence).
/// </summary>
public sealed class ExactExternalSourceReferenceMapper : IExternalSourceReferenceMapper
{
    private const int MaxFiles = 100_000;
    private readonly SourceExplorerIndex _sourceIndex;
    private readonly TrustedSourceCheckout _checkout;
    private readonly string _snapshotDigest;
    private readonly string _sourceSetDigest;
    private readonly IReadOnlyDictionary<string, AdmittedExternalSourceFile> _files;
    private readonly HashSet<(string Repository, string Commit, string Path, int Line)> _ambiguousLocations;

    public ExactExternalSourceReferenceMapper(
        SourceExplorerIndex sourceIndex, TrustedSourceCheckout userSelectedCheckout,
        string admittedSnapshotDigest, string admittedSourceSetDigest,
        IReadOnlyCollection<AdmittedExternalSourceFile> admittedFiles)
    {
        _sourceIndex = sourceIndex ?? throw new ArgumentNullException(nameof(sourceIndex));
        _checkout = userSelectedCheckout ?? throw new ArgumentNullException(nameof(userSelectedCheckout));
        ArgumentNullException.ThrowIfNull(admittedFiles);
        if (!IsSha(admittedSnapshotDigest) || !IsSha(admittedSourceSetDigest))
            throw new ArgumentException("Accepted snapshot and source set require SHA-256 pins.");
        if (admittedFiles.Count > MaxFiles)
            throw new ArgumentException("Too many external source-file bindings.");
        _snapshotDigest = admittedSnapshotDigest;
        _sourceSetDigest = admittedSourceSetDigest;
        // Never trust a caller-supplied IReadOnlyCollection.Count as an allocation cap.
        // A custom collection can report one item but enumerate arbitrarily many.
        List<AdmittedExternalSourceFile> items = new List<AdmittedExternalSourceFile>(
            Math.Min(Math.Max(admittedFiles.Count, 0), MaxFiles));
        foreach (AdmittedExternalSourceFile item in admittedFiles)
        {
            if (items.Count >= MaxFiles)
                throw new ArgumentException("Too many external source-file bindings.");
            items.Add(item);
        }
        AdmittedExternalSourceFile[] bindings = items.ToArray();
        long chars = 0;
        foreach (AdmittedExternalSourceFile? binding in bindings)
        {
            if (binding is null) continue;
            if (binding.FileId?.Length > 512 || binding.Repository?.Length > 1024 ||
                binding.Commit?.Length > 64 || binding.RelativePath?.Length > 4096 ||
                binding.ExpectedFileSha256?.Length > 64)
                throw new ArgumentException("Oversized source file binding.");
            chars += (binding.FileId?.Length ?? 0) + (binding.Repository?.Length ?? 0) +
                (binding.Commit?.Length ?? 0) + (binding.RelativePath?.Length ?? 0) +
                (binding.ExpectedFileSha256?.Length ?? 0);
            if (chars > 16 * 1024 * 1024)
                throw new ArgumentException("Source file metadata exceeds 16 Mi characters.");
        }
        Dictionary<string, int> byId = new Dictionary<string, int>(StringComparer.Ordinal);
        Dictionary<(string Repository, string Commit, string Path), int> byPath = new Dictionary<(string Repository, string Commit, string Path), int>();
        foreach (AdmittedExternalSourceFile? binding in bindings)
        {
            if (binding is null) continue;
            // Count each independently present identity BEFORE validating the other
            // fields. An incomplete duplicate must not rescue the otherwise valid
            // record through an early 'continue'.
            if (!string.IsNullOrWhiteSpace(binding.FileId))
                byId[binding.FileId] = byId.GetValueOrDefault(binding.FileId) + 1;
            if (string.IsNullOrWhiteSpace(binding.Repository) ||
                string.IsNullOrWhiteSpace(binding.Commit) ||
                string.IsNullOrWhiteSpace(binding.RelativePath))
                continue;
            (string Repository, string Commit, string Path) key = PathKey(binding.Repository, binding.Commit, binding.RelativePath);
            byPath[key] = byPath.GetValueOrDefault(key) + 1;
        }
        Dictionary<string, AdmittedExternalSourceFile> allowed = new Dictionary<string, AdmittedExternalSourceFile>(StringComparer.Ordinal);
        foreach (AdmittedExternalSourceFile? binding in bindings)
        {
            if (binding is null ||
                string.IsNullOrWhiteSpace(binding.Repository) ||
                string.IsNullOrWhiteSpace(binding.Commit) ||
                string.IsNullOrWhiteSpace(binding.RelativePath) ||
                binding.FileId is not { Length: > 0 and <= 512 } ||
                binding.FileId.Any(c => char.IsControl(c) || c is '/' or '\\' or ':') ||
                !SourceExplorerIndex.IsSafeRelativePath(binding.RelativePath) ||
                string.IsNullOrWhiteSpace(binding.Repository) ||
                !SourceExplorerIndex.IsFullCommit(binding.Commit) ||
                !IsSha(binding.ExpectedFileSha256) ||
                byId[binding.FileId] != 1 ||
                byPath[PathKey(binding.Repository, binding.Commit, binding.RelativePath)] != 1)
                continue;
            allowed.Add(binding.FileId, binding);
        }
        _files = new ReadOnlyDictionary<string, AdmittedExternalSourceFile>(allowed);

        // A source index performs exact case-sensitive lookup. A case-variant path
        // can nevertheless name the SAME file on Windows. Do not let the first
        // spelling become a unique binding when another graph node names its alias.
        // This is intentionally conservative across OSes.
        Dictionary<(string, string, string, int), int> locations = new Dictionary<(string, string, string, int), int>();
        foreach (SourceExplorerNode node in _sourceIndex.Nodes)
        {
            if (node.Origin is not { Repository: { } repository, Commit: { } commit,
                RelativePath: { } path, Line: > 0 } origin)
                continue;
            (string, string, string, int Value) location = (repository.ToUpperInvariant(), commit.ToUpperInvariant(),
                Normalize(path).ToUpperInvariant(), origin.Line!.Value);
            locations[location] = locations.GetValueOrDefault(location) + 1;
        }
        _ambiguousLocations = locations.Where(pair => pair.Value > 1)
            .Select(pair => pair.Key).ToHashSet();
    }

    public async Task<string?> ResolveTrustedSourceIdAsync(
        ExternalSourceReference reference, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (reference is null ||
            !string.Equals(reference.SnapshotDigest, _snapshotDigest, StringComparison.Ordinal) ||
            !string.Equals(reference.SourceSetDigest, _sourceSetDigest, StringComparison.Ordinal) ||
            reference.Line <= 0 || reference.Column <= 0 ||
            string.IsNullOrWhiteSpace(reference.ExternalFileId) ||
            reference.ExternalSymbolId is null ||
            !SourceExplorerIndex.IsQualifiedSymbolId(reference.ExternalSymbolId) ||
            !_files.TryGetValue(reference.ExternalFileId, out AdmittedExternalSourceFile? file))
            return null;

        // There is no 'closest line' or display-name fallback. Even a repeated path:line
        // with a different symbol is ambiguous in SourceExplorerIndex.
        if (_ambiguousLocations.Contains(LocationKey(file.Repository, file.Commit,
                file.RelativePath, reference.Line)))
            return null;
        SourceExplorerSelection candidate = _sourceIndex.ByPathLine(file.RelativePath, reference.Line);
        if (candidate is not { Status: SourceExplorerStatus.Unqualified, Unique: { } node } ||
            node.Origin is not { } origin ||
            !string.Equals(origin.Repository, file.Repository, StringComparison.Ordinal) ||
            !string.Equals(origin.Commit, file.Commit, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(Normalize(origin.RelativePath), Normalize(file.RelativePath),
                StringComparison.Ordinal) ||
            origin.Column != reference.Column ||
            !string.Equals(origin.SymbolId, reference.ExternalSymbolId, StringComparison.Ordinal) ||
            string.IsNullOrWhiteSpace(origin.SourceIdentityDigest))
            return null;

        // TrustedSourceCheckout rechecks .git HEAD, confinement, reparse points, SHA-256,
        // UTF-8, and line/column before returning any target; never expose its path here.
        LocalSourceResult opened = await _checkout.ResolveAsync(_sourceIndex, node.GraphNodeId,
            file.ExpectedFileSha256, cancellationToken).ConfigureAwait(false);
        if (opened.Status != SourceExplorerStatus.Unqualified ||
            opened.Target is not { } target ||
            !string.Equals(target.Repository, file.Repository, StringComparison.Ordinal) ||
            !string.Equals(target.Commit, file.Commit, StringComparison.OrdinalIgnoreCase) ||
            target.Line != reference.Line || target.Column != reference.Column ||
            !string.Equals(target.Sha256, file.ExpectedFileSha256, StringComparison.Ordinal))
            return null;
        return origin.SourceIdentityDigest; // opaque producer identity, NOT verified evidence
    }

    private static string Normalize(string path) => path.Replace('\\', '/');

    // Conservative portable aliases: exact-origin lookup remains case-sensitive,
    // but multiple bindings that may alias on Windows must fail closed.
    private static (string Repository, string Commit, string Path) PathKey(
        string repository, string commit, string path) =>
        (repository.ToUpperInvariant(), commit.ToUpperInvariant(),
            Normalize(path).ToUpperInvariant());

    private static (string Repository, string Commit, string Path, int Line) LocationKey(
        string repository, string commit, string path, int line) =>
        (repository.ToUpperInvariant(), commit.ToUpperInvariant(),
            Normalize(path).ToUpperInvariant(), line);
    private static bool IsSha(string? value) =>
        value is { Length: 64 } &&
        value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
}
