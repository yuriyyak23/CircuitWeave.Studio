using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using System.Runtime.CompilerServices;

namespace CircuitWeave.Studio.UIv2.Source;

public enum SourceTextState { InventoryOnly, NoText, Available, Unsupported }
public enum SourceTreeLevel { Assembly, Namespace, Type, File, Member, Declaration }
public sealed record SourceTreeRow(
    string Key, SourceTreeLevel Level, string Label, SourceOutlineEntry? Entry,
    bool HasChildren);

/// <summary>Human-readable tree labels only. Never use these values for lookup or joins.</summary>
public static class SourceTreeDisplayNames
{
    // Type arguments and parameter types may also carry Roslyn's global qualifier.
    // This is display-only: exact IDs and search continue using the original value.
    private static string WithoutGlobalPrefix(string value) =>
        value.Replace("global::", "", StringComparison.Ordinal);

    public static string Namespace(string value) => WithoutGlobalPrefix(value);

    /// <summary>Extract the display grouping without treating dots inside generic
    /// arguments as namespace separators. This is not a symbol identity parser.</summary>
    public static string NamespaceForType(string typeSymbol)
    {
        int depth = 0, lastSeparator = -1;
        for (int index = 0; index < typeSymbol.Length; index++)
        {
            char ch = typeSymbol[index];
            if (ch is '<' or '[' or '(' or '{') depth++;
            else if (ch is '>' or ']' or ')' or '}') depth = Math.Max(0, depth - 1);
            else if (ch == '.' && depth == 0) lastSeparator = index;
        }
        return lastSeparator < 0 ? "(global)" : typeSymbol[..lastSeparator];
    }

    public static string Type(string value, string namespaceLabel)
    {
        string name = WithoutGlobalPrefix(value);
        string prefix = WithoutGlobalPrefix(namespaceLabel) + ".";
        return name.StartsWith(prefix, StringComparison.Ordinal) ? name[prefix.Length..] : name;
    }

    public static string Member(string memberId, string typeSymbol)
    {
        // XML documentation IDs may carry M:/P:/F:/E: prefixes. They are
        // presentation syntax here; the original member ID remains untouched.
        string name = memberId.Length > 2 && memberId[1] == ':' &&
            memberId[0] is 'M' or 'P' or 'F' or 'E' ? memberId[2..] : memberId;
        name = WithoutGlobalPrefix(name);
        string type = WithoutGlobalPrefix(typeSymbol);
        string prefix = type + ".";
        return name.StartsWith(prefix, StringComparison.Ordinal) ? name[prefix.Length..] : name;
    }
}

/// <summary>
/// Identity is assembly + full Roslyn type/member ID + exact published location.
/// Display grouping is never used as an identity or a source-to-HWIR join.
/// </summary>
public sealed record SourceOutlineEntry(
    string Key, string Assembly, string NamespaceLabel, string TypeSymbol,
    string? MemberId, string Kind, string? File, int? Line, int? Column,
    string? FileSha256, SourceTextState TextState, string? BlockingReason,
    string? HwirProducerStatus, string? VerificationProducerStatus,
    int? ObservedDependencyCount)
{
    public string Label => MemberId ?? TypeSymbol;
    public bool IsMember => MemberId is not null;
    public bool IsTypeDeclaration { get; init; }
}

public sealed record SourceWorkspaceSelection(
    string ProjectId, long Revision, string ArtifactId, string ArtifactSha256,
    string ViewKind, SourceOutlineEntry Entry)
{
    public const string SourceViewKind = "CSharpSource";

    public static SourceWorkspaceSelection? Capture(
        StudioWorkspaceSession session, long revision, SourceOutlineEntry entry)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(entry);
        StudioArtifactKind kind = entry.TextState == SourceTextState.Available
            ? StudioArtifactKind.CapturedSources : StudioArtifactKind.SourceInventory;
        StudioArtifactInspection[] matching = session.Artifacts.Where(x => x.Artifact.Kind == kind).Take(2).ToArray();
        if (matching.Length != 1 || !matching[0].HasDeclaredDigest ||
            !IsDigest(matching[0].ActualSha256)) return null;
        return new(session.Project.ProjectId, revision, matching[0].Artifact.Id,
            matching[0].ActualSha256, SourceViewKind, entry);
    }

    public bool IsCurrent(StudioWorkspaceSession? session, long revision)
    {
        if (session is null || revision != Revision ||
            !string.Equals(session.Project.ProjectId, ProjectId, StringComparison.Ordinal) ||
            ViewKind != SourceViewKind || !IsDigest(ArtifactSha256)) return false;
        StudioArtifactKind kind = Entry.TextState == SourceTextState.Available
            ? StudioArtifactKind.CapturedSources : StudioArtifactKind.SourceInventory;
        if (!session.Artifacts.Any(x => x.Artifact.Kind == kind &&
            x.Artifact.Id == ArtifactId && x.HasDeclaredDigest &&
            string.Equals(x.ActualSha256, ArtifactSha256, StringComparison.OrdinalIgnoreCase))) return false;
        if (Entry.FileSha256 is not null &&
            session.SourceInventory?.CapturedSourceFiles?.Any(x =>
                string.Equals(x.Path, Entry.File, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(x.Sha256, Entry.FileSha256, StringComparison.OrdinalIgnoreCase)) != true)
            return false;
        return true;
    }

    private static bool IsDigest(string? value) => value is { Length: 64 } &&
        value.All(char.IsAsciiHexDigit);
}

/// <summary>
/// Bounded UI-only projection of the already accepted and immutable loader data.
/// No Roslyn parsing, path reads, rehash of decoded BOM-stripped text, or admission claims.
/// </summary>
public sealed class SourceWorkspaceIndex
{
    public const int MaximumEntries = 25_000;
    // One immutable accepted-session instance owns one index across stage TabView
    // remounts. Weak keys release the projection when a project is replaced.
    // Never join by project title/id or hold a global strong session reference.
    private static readonly ConditionalWeakTable<StudioWorkspaceSession, SourceWorkspaceIndex>
        AcceptedIndexes = new();

    public static SourceWorkspaceIndex ForAcceptedSession(StudioWorkspaceSession? session) =>
        session is null ? Create(null, null) : AcceptedIndexes.GetValue(
            session, s => Create(s.SourceInventory, s.CapturedSourceTexts));

    private readonly IReadOnlyDictionary<string, string>? _captured;
    private readonly IReadOnlyList<SourceOutlineEntry> _entries;
    private readonly HashSet<SourceOutlineEntry> _entryMembership;
    private readonly HashSet<string> _ambiguousKeys;
    private readonly IReadOnlyDictionary<string, SourceOutlineEntry> _uniqueEntriesByKey;
    // Accepted-session-local, bounded decoded model cache: multiple overloads in
    // one file must not re-index the same 2 MiB capture on every selection.
    private const int MaxCachedDocuments = 4;
    private readonly Dictionary<string, SourceDocumentModel> _documents = new(StringComparer.Ordinal);
    private readonly LinkedList<string> _recentDocuments = new();

    private SourceWorkspaceIndex(IReadOnlyList<SourceOutlineEntry> entries,
        IReadOnlyDictionary<string, string>? captured, bool truncated)
    {
        _entries = entries;
        _entryMembership = entries.ToHashSet();
        IGrouping<string, SourceOutlineEntry>[] grouped = entries
            .GroupBy(e => e.Key, StringComparer.Ordinal).ToArray();
        _ambiguousKeys = grouped.Where(g => g.Count() != 1)
            .Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
        _uniqueEntriesByKey = grouped.Where(g => g.Count() == 1)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        _captured = captured;
        Truncated = truncated;
    }

    public IReadOnlyList<SourceOutlineEntry> Entries => _entries;
    public bool Truncated { get; }
    public int AmbiguousEntryCount => _ambiguousKeys.Count;

    public static SourceWorkspaceIndex Create(StudioSourceInventory? inventory,
        IReadOnlyDictionary<string, string>? captured, CancellationToken cancellationToken = default)
    {
        if (inventory is null) return new([], null, false);
        Dictionary<string, StudioCapturedSourceFile> files = new Dictionary<string, StudioCapturedSourceFile>(StringComparer.OrdinalIgnoreCase);
        HashSet<string> ambiguousFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (StudioCapturedSourceFile file in inventory.CapturedSourceFiles ?? [])
        {
            cancellationToken.ThrowIfCancellationRequested();
            // The accepted loader validates the source manifest and raw captured bytes.
            if (!files.TryAdd(file.Path, file)) ambiguousFiles.Add(file.Path);
        }
        List<SourceOutlineEntry> entries = new List<SourceOutlineEntry>();
        bool truncated = false;

        void Add(string assembly, string type, string? member, string kind,
            string? path, int? line, int? column, string? blocker, string? hwir,
            string? evidence, int? dependencies, bool typeDeclaration = false)
        {
            if (entries.Count >= MaximumEntries) { truncated = true; return; }
            string ns = SourceTreeDisplayNames.NamespaceForType(type); // grouping label only
            files.TryGetValue(path ?? "", out StudioCapturedSourceFile? capturedFile);
            SourceTextState state = SourceTextState.InventoryOnly;
            if (ambiguousFiles.Contains(path ?? "")) state = SourceTextState.Unsupported;
            else if (captured is not null && capturedFile is not null)
            {
                state = capturedFile.Sha256.Length != 64 ||
                    !capturedFile.Sha256.All(char.IsAsciiHexDigit) ||
                    capturedFile.Length is < 0 or > 2 * 1024 * 1024
                    ? SourceTextState.Unsupported
                    : captured.TryGetValue(capturedFile.Path, out string? text)
                        ? text.Length > 2 * 1024 * 1024
                            ? SourceTextState.Unsupported : SourceTextState.Available
                        : SourceTextState.NoText;
            }
            else if (captured is not null && path is not null) state = SourceTextState.NoText;

            // Length-prefix each field: separators in producer identities cannot collide.
            string identity = string.Concat(new[] { assembly, type, member ?? "", path ?? "",
                line?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "",
                column?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "" }
                .Select(part => part.Length.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + part));
            entries.Add(new(identity, assembly, ns, type, member, kind,
                path, line, column, capturedFile?.Sha256, state,
                blocker, hwir, evidence, dependencies) { IsTypeDeclaration = typeDeclaration });
        }

        foreach (StudioSourceInventorySymbol type in inventory.Symbols)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (truncated) break;
            StudioSourceInventoryDeclaration? decl = type.Declarations.Count == 1 ? type.Declarations[0] : null;
            Add(type.Assembly, type.Symbol, null, type.Kind,
                decl?.File, decl?.Line, decl?.Column, type.BlockingReason,
                type.ProducerStageStatus?.Hwir, type.ProducerStageStatus?.IndependentVerification, null);
            if (type.Declarations.Count > 1)
            {
                foreach (StudioSourceInventoryDeclaration declaration in type.Declarations)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (truncated) break;
                    Add(type.Assembly, type.Symbol, null, type.Kind,
                        declaration.File, declaration.Line, declaration.Column, type.BlockingReason,
                        type.ProducerStageStatus?.Hwir, type.ProducerStageStatus?.IndependentVerification,
                        null, typeDeclaration: true);
                }
            }
            foreach (StudioSourceInventoryMember member in type.Members ?? [])
            {
                if (truncated) break;
                if (member.Locations.Count == 0)
                {
                    Add(type.Assembly, type.Symbol, member.Id, member.Kind ?? "Member",
                        null, null, null, member.BlockingReason ?? type.BlockingReason,
                        member.ProducerStageStatus?.Hwir, member.ProducerStageStatus?.IndependentVerification,
                        member.ObservedDependencyCount);
                    continue;
                }
                foreach (StudioSourceInventoryMemberLocation? location in member.Locations.Distinct())
                {
                    if (truncated) break;
                    Add(type.Assembly, type.Symbol, member.Id, member.Kind ?? "Member",
                        location.File, location.Line, location.Column,
                        member.BlockingReason ?? type.BlockingReason,
                        member.ProducerStageStatus?.Hwir, member.ProducerStageStatus?.IndependentVerification,
                        member.ObservedDependencyCount);
                }
            }
        }

        // A virtualized view can show all admitted rows in this bounded projection.
        // No type/method identity is collapsed by its display label.
        entries.Sort((a, b) =>
        {
            int cmp = string.Compare(a.Assembly, b.Assembly, StringComparison.Ordinal);
            if (cmp != 0) return cmp;
            cmp = string.Compare(a.NamespaceLabel, b.NamespaceLabel, StringComparison.Ordinal);
            if (cmp != 0) return cmp;
            cmp = string.Compare(a.TypeSymbol, b.TypeSymbol, StringComparison.Ordinal);
            if (cmp != 0) return cmp;
            cmp = a.IsMember.CompareTo(b.IsMember);
            return cmp != 0 ? cmp : string.Compare(a.Key, b.Key, StringComparison.Ordinal);
        });
        return new(entries.AsReadOnly(), captured, truncated);
    }

    public IReadOnlyList<SourceOutlineEntry> Find(string? query,
        bool blockingOnly = false, bool availableOnly = false)
    {
        string term = (query ?? "").Trim();
        if (term.Length > 256) return [];
        return _entries.Where(x =>
            (!blockingOnly || !string.IsNullOrWhiteSpace(x.BlockingReason)) &&
            (!availableOnly || x.TextState == SourceTextState.Available) &&
            (term.Length == 0 ||
             x.Assembly.Contains(term, StringComparison.OrdinalIgnoreCase) ||
             x.TypeSymbol.Contains(term, StringComparison.OrdinalIgnoreCase) ||
             (x.MemberId?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
             (x.File?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false))).ToArray();
    }

    /// <summary>
    /// A virtual-list-ready hierarchy; search reveals parent nodes of matching entries.
    /// Collapse state affects only presentation, never exact source identity.
    /// </summary>
    public IReadOnlyList<SourceTreeRow> VisibleTree(string? query,
        IReadOnlySet<string> collapsed, bool groupFiles = false,
        bool blockingOnly = false, bool availableOnly = false)
    {
        ArgumentNullException.ThrowIfNull(collapsed);
        bool filtering = !string.IsNullOrWhiteSpace(query);
        List<SourceTreeRow> result = new List<SourceTreeRow>();
        foreach (IGrouping<string, SourceOutlineEntry> assembly in Find(query, blockingOnly, availableOnly).GroupBy(e => e.Assembly, StringComparer.Ordinal))
        {
            string aKey = "assembly:" + assembly.Key.Length + ":" + assembly.Key;
            result.Add(new(aKey, SourceTreeLevel.Assembly, assembly.Key, null, true));
            if (!filtering && collapsed.Contains(aKey)) continue;
            foreach (IGrouping<string, SourceOutlineEntry> ns in assembly.GroupBy(e => e.NamespaceLabel, StringComparer.Ordinal))
            {
                string nKey = aKey + "/namespace:" + ns.Key.Length + ":" + ns.Key;
                result.Add(new(nKey, SourceTreeLevel.Namespace, SourceTreeDisplayNames.Namespace(ns.Key), null, true));
                if (!filtering && collapsed.Contains(nKey)) continue;
                foreach (IGrouping<string, SourceOutlineEntry> type in ns.GroupBy(e => e.TypeSymbol, StringComparer.Ordinal))
                {
                    SourceOutlineEntry? typeEntry = type.FirstOrDefault(e => !e.IsMember && !e.IsTypeDeclaration);
                    string tKey = nKey + "/type:" + type.Key.Length + ":" + type.Key;
                    result.Add(new(tKey, SourceTreeLevel.Type, SourceTreeDisplayNames.Type(type.Key, ns.Key),
                        typeEntry, type.Any(e => e.IsMember || e.IsTypeDeclaration)));
                    if (!filtering && collapsed.Contains(tKey)) continue;
                    foreach (SourceOutlineEntry declaration in type.Where(e => e.IsTypeDeclaration)
                        .DistinctBy(e => e.Key))
                    {
                        string label = declaration.File + ":" + declaration.Line + ":" + declaration.Column;
                        result.Add(new(declaration.Key, SourceTreeLevel.Declaration, label, declaration, false));
                    }
                    if (groupFiles)
                    {
                        foreach (IGrouping<string, SourceOutlineEntry> file in type.Where(e => e.IsMember).GroupBy(
                            e => e.File ?? "(no published location)", StringComparer.Ordinal))
                        {
                            string fKey = tKey + "/file:" + file.Key.Length + ":" + file.Key;
                            result.Add(new(fKey, SourceTreeLevel.File, file.Key, null, true));
                            if (!filtering && collapsed.Contains(fKey)) continue;
                            foreach (SourceOutlineEntry? member in file)
                                result.Add(new(member.Key, SourceTreeLevel.Member,
                                    SourceTreeDisplayNames.Member(member.MemberId!, member.TypeSymbol), member, false));
                        }
                    }
                    else
                        foreach (SourceOutlineEntry? member in type.Where(e => e.IsMember))
                            result.Add(new(member.Key, SourceTreeLevel.Member,
                                SourceTreeDisplayNames.Member(member.MemberId!, member.TypeSymbol), member, false));
                }
            }
        }
        return result;
    }

    public IReadOnlyList<SourceOutlineEntry> FindExact(string assembly, string type, string memberId) =>
        _entries.Where(e => e.Assembly == assembly && e.TypeSymbol == type &&
            e.MemberId == memberId).ToArray();

    /// <summary>One exact accepted source key or null; duplicates never pick the first row.</summary>
    public SourceOutlineEntry? FindUniqueByKey(string? key) =>
        key is not null && _uniqueEntriesByKey.TryGetValue(key, out SourceOutlineEntry? entry) ? entry : null;

    public bool IsAmbiguous(SourceOutlineEntry entry) => _ambiguousKeys.Contains(entry.Key);

    public SourceDocumentModel? OpenText(SourceOutlineEntry entry)
    {
        if (_ambiguousKeys.Contains(entry.Key) ||
            entry.TextState != SourceTextState.Available ||
            !_entryMembership.Contains(entry) ||
            entry.File is null || entry.FileSha256 is null || _captured is null ||
            !_captured.TryGetValue(entry.File, out string? text)) return null;
        string key = entry.File.Length + ":" + entry.File + ":" + entry.FileSha256;
        lock (_documents)
        {
            if (_documents.TryGetValue(key, out SourceDocumentModel? cached))
            {
                _recentDocuments.Remove(key);
                _recentDocuments.AddLast(key);
                return cached;
            }
        }
        // Only already decoded accepted in-memory text; never read a live file.
        SourceDocumentModel projected = SourceDocumentModel.Create(
            entry.File, entry.FileSha256, text);
        lock (_documents)
        {
            // Concurrent consumers may have populated this exact document.
            if (_documents.TryGetValue(key, out SourceDocumentModel? cached)) return cached;
            _documents.Add(key, projected);
            _recentDocuments.AddLast(key);
            if (_recentDocuments.Count > MaxCachedDocuments)
            {
                string oldest = _recentDocuments.First!.Value;
                _recentDocuments.RemoveFirst();
                _documents.Remove(oldest);
            }
            return projected;
        }
    }
}

/// <summary>
/// No bidirectional member-ID/source-digest bridge is published by the current
/// StudioSourceInventory + StudioImportedSourceMap contracts. Fail closed.
/// </summary>
public static class SourceHwirJump
{
    // Reverse the exact location map only. No member identity is inferred from a symbol label.
    public static StudioCSharpHlsRoot? ExactEndpoint(StudioWorkspaceSession session,
        SourceWorkspaceSelection? selection, long revision, bool stale)
    {
        if (stale || selection is null || !selection.IsCurrent(session, revision) ||
            session.CSharpHlsDesignIndex is not { } index ||
            selection.Entry is not { TextState: SourceTextState.Available, FileSha256.Length: 64 } entry ||
            !entry.FileSha256.All(char.IsAsciiHexDigit) ||
            SourceDocumentIdentity.Capture(session, revision, entry) is null)
            return null;
        IReadOnlyList<StudioCapturedSourceFile>? files = session.SourceInventory?.CapturedSourceFiles;
        StudioCapturedSourceFile[]? matches = files?.Where(file => file.Path == entry.File &&
            string.Equals(file.Sha256, entry.FileSha256, StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
        if (matches is not { Length: 1 } || files!.Count(file => file.RelativePath == matches[0].RelativePath) != 1)
            return null;
        SourceOutlineEntry[] entries = SourceWorkspaceIndex.ForAcceptedSession(session).Entries.Where(candidate =>
            candidate.TextState == SourceTextState.Available && candidate.File == entry.File &&
            string.Equals(candidate.FileSha256, entry.FileSha256, StringComparison.OrdinalIgnoreCase) &&
            candidate.Line == entry.Line && candidate.Column == entry.Column).Take(2).ToArray();
        if (entries.Length != 1 || entries[0] != entry) return null;
        StudioCSharpHlsRoot[] roots = index.Roots.Where(root => root.Status == "CandidateHwirPublished" &&
            root.RtlStatus == "CandidateOnly" && root.ExactRtlLocation is { } location &&
            location.SourcePath == matches[0].RelativePath && location.SourceLine == entry.Line &&
            location.SourceColumn == entry.Column).Take(2).ToArray();
        return roots.Length == 1 ? roots[0] : null;
    }

    public static string BlockReason(StudioWorkspaceSession session,
        SourceWorkspaceSelection? selection, long revision, bool stale)
    {
        if (stale) return "Stale publication: revalidate before navigation.";
        if (selection is null || !selection.IsCurrent(session, revision))
            return "Select a source identity from this accepted revision.";
        if (!selection.Entry.IsMember)
            return "Choose an exact member; type labels are not HWIR identities.";
        if (selection.Entry.TextState != SourceTextState.Available)
            return "The selected member has no readable, captured source.";
        if (session.SourceMap is null)
            return "No accepted source-map artifact is available.";
        if (!string.Equals(session.SourceMap.SnapshotId, session.Project.ProjectId, StringComparison.Ordinal))
            return "Source map belongs to a different snapshot.";
        // Source.Symbol is not a full Roslyn member ID, and SourceIdentityDigest
        // has no documented projection from CapturedSourceFiles.Sha256.
        return "S01-C-MEMBER-RELATION-UNPUBLISHED · Unmapped: published source-map lacks an exact member-ID + source-digest join; HWIR cross-probe is blocked.";
    }
}
