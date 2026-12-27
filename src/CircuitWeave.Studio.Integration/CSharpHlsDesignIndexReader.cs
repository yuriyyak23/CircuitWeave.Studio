using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Integration;

public sealed record StudioCSharpHlsRtlLocation(string SourcePath, int SourceLine, int SourceColumn,
    string HwirOutputNodeId, string RtlModule, string RtlSignal, int RtlLine, int RtlColumn);

public sealed record StudioCSharpHlsRoot(string RootId, string Status, string Code, string Message,
    string? ModuleName, string? HwirArtifactId, string? HwirSha256, string? CanonicalHwirSha256,
    string RtlStatus, string RtlMapping, string? RtlArtifactId, string? RtlSha256,
    string RtlCode, string RtlMessage, StudioCSharpHlsRtlLocation? ExactRtlLocation = null);

public sealed record StudioCSharpHlsDesignIndex(string Schema, string SnapshotSha256, string CompanionSha256,
    string DefaultRootId, IReadOnlyList<StudioCSharpHlsRoot> Roots);

/// <summary>Reads Core's bounded design index and optional location map after the loader has admitted their bytes.</summary>
public static class CSharpHlsDesignIndexReader
{
    public const string ArtifactId = "csharp-hls-design-index";
    public const string SchemaV2 = "circuitweave.csharp-hls-design-index/v2";
    public const string SchemaV3 = "circuitweave.csharp-hls-design-index/v3";
    public const string Schema = SchemaV3;
    public const string LocationMapArtifactId = "csharp-hls-rtl-location-map";
    public const string LocationMapSchema = "circuitweave.csharp-hls-rtl-location-map/v1";
    private const int MaxBytes = 2 * 1024 * 1024;
    private const int MaxCanonicalHwirBytes = 32 * 1024 * 1024;
    // Deliberate consumer work bound; keep lower than the parser's per-module ceiling until the Core semantic limits are bound here.
    private const int MaxHwirEndpoints = 100_000;
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = false,
        AllowDuplicateProperties = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        WriteIndented = false,
        MaxDepth = 12
    };

    public static StudioCSharpHlsDesignIndex Read(ReadOnlySpan<byte> bytes,
        IReadOnlyList<StudioArtifactInspection> artifacts,
        ReadOnlySpan<byte> locationMapBytes = default,
        IReadOnlyDictionary<string, string>? capturedSourceTexts = null,
        IReadOnlyList<StudioRtlPreview>? rtlPreviews = null,
        StudioSourceInventory? sourceInventory = null) =>
        ReadCore(ReadIndex(bytes, artifacts), artifacts, locationMapBytes, capturedSourceTexts, rtlPreviews, sourceInventory, null);

    // Revalidation in the publication readers uses the same parser but must
    // not reopen canonical HWIR through the compatibility path.
    internal static StudioCSharpHlsDesignIndex ReadVerifiedArtifacts(ReadOnlySpan<byte> bytes,
        StudioWorkspaceSession session, ReadOnlySpan<byte> locationMapBytes) =>
        ReadCore(ReadIndex(bytes, session.Artifacts), session.Artifacts, locationMapBytes, session.CapturedSourceTexts,
            session.RtlPreviews, session.SourceInventory, session);

    // The ordinary loader owns these private copies until all parsers finish.
    // Never use the original inspection path for a captured import.
    internal sealed class CapturedIndex
    {
        private readonly IndexDto _index;
        private readonly IReadOnlyList<StudioArtifactInspection> _artifacts;

        internal CapturedIndex(ReadOnlySpan<byte> bytes, IReadOnlyList<StudioArtifactInspection> artifacts)
        {
            _artifacts = artifacts;
            _index = ReadIndex(bytes, artifacts);
            if (_index.Schema == SchemaV3)
            {
                foreach (RootDto root in _index.Roots)
                {
                    if (root.DesignArtifactId is { } hwir) RequirePin(Unique(artifacts, hwir, StudioArtifactKind.HardwareIr));
                    if (root.RtlArtifactId is { } rtl) RequirePin(Unique(artifacts, rtl, StudioArtifactKind.SystemVerilog));
                }
                RequirePin(Unique(artifacts, LocationMapArtifactId, StudioArtifactKind.CandidateRunProvenance));
            }

            static void RequirePin(StudioArtifactInspection item)
            {
                if (!item.HasDeclaredDigest || item.Artifact.ByteLength != item.ActualSize ||
                    !EqualDigest(item.ActualSha256, item.Artifact.Sha256))
                    throw new InvalidDataException("Missing design-index v3 manifest pin for " + item.Artifact.Id);
            }
        }

        internal string ResolvePreview(string? preview)
        {
            RootDto root = _index.Roots.Single(x => x.RootId == _index.DefaultRootId);
            // Core can publish a separate visualization graph alongside canonical root HWIR.
            if (preview is not null && preview != root.DesignArtifactId &&
                _index.Roots.Any(x => x.DesignArtifactId == preview))
                throw new InvalidDataException("Manifest preview identifies a different indexed root.");
            return preview ?? root.DesignArtifactId!;
        }

        internal bool HasDefaultRootArtifactPin(string? digest)
        {
            RootDto root = _index.Roots.Single(row => row.RootId == _index.DefaultRootId);
            if (root.DesignArtifactId is null || !EqualDigest(root.DesignArtifactSha256, digest)) return false;
            StudioArtifactInspection item = Unique(_artifacts, root.DesignArtifactId, StudioArtifactKind.HardwareIr);
            return item.HasDeclaredDigest && item.Artifact.ByteLength == item.ActualSize &&
                EqualDigest(item.Artifact.Sha256, digest) && EqualDigest(item.ActualSha256, digest);
        }

        internal StudioCSharpHlsDesignIndex Complete(ReadOnlySpan<byte> locationMapBytes,
            IReadOnlyDictionary<string, string>? sources, IReadOnlyList<StudioRtlPreview>? previews,
            StudioSourceInventory? inventory, IReadOnlyDictionary<string, string> pinnedFiles,
            CancellationToken token)
        {
            ArgumentNullException.ThrowIfNull(pinnedFiles);
            token.ThrowIfCancellationRequested();
            StudioCSharpHlsDesignIndex result = ReadCore(_index, _artifacts, locationMapBytes, sources, previews,
                inventory, null, pinnedFiles, token);
            token.ThrowIfCancellationRequested();
            return result;
        }
    }

    private static IndexDto ReadIndex(ReadOnlySpan<byte> bytes, IReadOnlyList<StudioArtifactInspection> artifacts)
    {
        ArgumentNullException.ThrowIfNull(artifacts);
        if (bytes.Length is < 1 or > MaxBytes)
            throw new InvalidDataException("C# HLS design index exceeds its 2 MiB bound.");
        StudioArtifactInspection indexArtifact = Unique(artifacts, ArtifactId, StudioArtifactKind.CandidateRunProvenance);
        RequireSha(bytes, indexArtifact.ActualSha256, "design index");
        IndexDto index = JsonSerializer.Deserialize<IndexDto>(bytes, Options)
            ?? throw new InvalidDataException("C# HLS design index is empty.");
        if (index.Schema is not (SchemaV2 or SchemaV3) || !Digest(index.SnapshotSha256) || !Digest(index.CompanionSha256) ||
            index.SourceOffsetUnit != "utf16" || index.Roots is null || index.Roots.Count is < 1 or > 60 ||
            index.Roots.Any(x => x is null) ||
            index.Roots.Select(x => x.RootId).Distinct(StringComparer.Ordinal).Count() != index.Roots.Count ||
            index.Roots.Any(x => !SafeRootId(x.RootId)) ||
            index.Roots.Count(x => x.RootId == index.DefaultRootId) != 1)
            throw new InvalidDataException("C# HLS design index identity or root inventory is invalid.");
        byte[] canonicalIndex = JsonSerializer.SerializeToUtf8Bytes(index with
        { Roots = index.Roots.OrderBy(x => x.RootId, StringComparer.Ordinal).ToArray() }, Options);
        if (!bytes.SequenceEqual(canonicalIndex)) throw new InvalidDataException("C# HLS design index is not canonical.");

        foreach (RootDto root in index.Roots)
        {
            if (root.Status is not ("CandidateHwirPublished" or "NeedsContract" or "Refused") ||
                root.RtlStatus is not ("CandidateOnly" or "NotRun" or "Refused"))
                throw new InvalidDataException("C# HLS root status is invalid.");
            if (root.Status == "CandidateHwirPublished")
                RequireArtifact(artifacts, root.DesignArtifactId, StudioArtifactKind.HardwareIr, root.DesignArtifactSha256, "root HWIR");
            else if (root.DesignArtifactId is not null || root.DesignArtifactSha256 is not null || root.RootId == index.DefaultRootId)
                throw new InvalidDataException("Non-published root is the default or declares HWIR.");
            if (root.RtlStatus == "CandidateOnly")
                RequireArtifact(artifacts, root.RtlArtifactId, StudioArtifactKind.SystemVerilog, root.RtlArtifactSha256, "root RTL");
            else if (root.RtlArtifactId is not null || root.RtlArtifactSha256 is not null)
                throw new InvalidDataException("Root without candidate RTL declares an RTL artifact.");
            if (index.Schema == SchemaV3) ValidateV3Root(root);
        }
        return index;
    }

    private static void ValidateV3Root(RootDto root)
    {
        static bool UnsafePath(string? path) => path is not null &&
            (string.IsNullOrWhiteSpace(path) || path.Contains('\\') || path.Contains(':') ||
             path.Split('/').Any(p => p is "" or "." or ".."));
        bool published = root.Status == "CandidateHwirPublished";
        if (published && (root.DesignArtifactSha256 != root.CanonicalHwirSha256 || !Digest(root.ValidatorDigest)) ||
            !published && (root.CanonicalHwirSha256 is not null || root.ValidatorDigest is not null ||
                root.SourceHwirMappingsOmitted != 0 || root.RtlStatus == "CandidateOnly") ||
            root.RtlMapping == "ExactLocationCandidate" && root.RtlStatus != "CandidateOnly" ||
            root.SymbolIdentitySha256 is not null && !Digest(root.SymbolIdentitySha256) ||
            root.SourceSha256 is not null && !Digest(root.SourceSha256) || UnsafePath(root.SourcePath) ||
            root.DeclarationStart is < 0 || root.DeclarationLength is < 1 || root.SourceHwirMappings is null ||
            root.Code is null or { Length: > 64 } || root.Message is null or { Length: > 512 } ||
            root.RtlCode is null or { Length: > 64 } || root.RtlMessage is null or { Length: > 512 } ||
            root.Diagnostics is null or { Count: > 8 } || root.Diagnostics.Any(row =>
                row.Deserialize<DiagnosticDto>(Options) is not { } d ||
                string.IsNullOrWhiteSpace(d.Code) || d.Code.Length > 64 ||
                d.Severity is not ("Info" or "Warning" or "Error") || UnsafePath(d.SourcePath) ||
                string.IsNullOrWhiteSpace(d.Message) || d.Message.Length > 512 || d.Start is < 0 || d.Length is < 1 ||
                !row.TryGetProperty("sourcePath", out _) || !row.TryGetProperty("start", out _) ||
                !row.TryGetProperty("length", out _)))
            throw new InvalidDataException("Design-index v3 root identity, diagnostics or mapping is invalid.");
    }

    private static StudioCSharpHlsDesignIndex ReadCore(IndexDto index,
        IReadOnlyList<StudioArtifactInspection> artifacts, ReadOnlySpan<byte> locationMapBytes,
        IReadOnlyDictionary<string, string>? capturedSourceTexts, IReadOnlyList<StudioRtlPreview>? rtlPreviews,
        StudioSourceInventory? sourceInventory, StudioWorkspaceSession? verifiedSession,
        IReadOnlyDictionary<string, string>? pinnedFiles = null, CancellationToken cancellationToken = default)
    {
        bool isV3 = index.Schema == SchemaV3;
        // A reserved ID is unique across roles, not just within its expected kind.
        StudioArtifactInspection[] maps = artifacts.Where(x => x.Artifact.Id == LocationMapArtifactId).Take(2).ToArray();
        LocationMapDto? map = null;
        if (isV3)
        {
            if (maps.Length != 1 || maps[0].Artifact.Kind != StudioArtifactKind.CandidateRunProvenance ||
                locationMapBytes.IsEmpty)
                throw new InvalidDataException("C# HLS design-index v3 requires one admitted RTL location map.");
            if (locationMapBytes.Length > MaxBytes) throw new InvalidDataException("RTL location map exceeds its 2 MiB bound.");
            RequireSha(locationMapBytes, maps[0].ActualSha256, "RTL location map");
            map = JsonSerializer.Deserialize<LocationMapDto>(locationMapBytes, Options)
                ?? throw new InvalidDataException("RTL location map is empty.");
            if (map.Roots is null || map.Roots.Count is < 1 or > 60 || map.Roots.Any(x => x is null))
                throw new InvalidDataException("RTL location map has invalid rows.");
            byte[] canonicalMap = JsonSerializer.SerializeToUtf8Bytes(map with
            { Roots = map.Roots.OrderBy(x => x.RootId, StringComparer.Ordinal).ToArray() }, Options);
            if (!locationMapBytes.SequenceEqual(canonicalMap)) throw new InvalidDataException("RTL location map is not canonical.");
            if (map.Schema != LocationMapSchema || !EqualDigest(map.SnapshotSha256, index.SnapshotSha256) ||
                !EqualDigest(map.CompanionSha256, index.CompanionSha256) ||
                map.Roots.Select(x => x.RootId).Distinct(StringComparer.Ordinal).Count() != map.Roots.Count ||
                map.Roots.Any(x => x.Status is not ("Unmapped" or "ExactLocationCandidate")) ||
                !map.Roots.SequenceEqual(map.Roots.OrderBy(x => x.RootId, StringComparer.Ordinal)) ||
                !map.Roots.Select(x => x.RootId).ToHashSet(StringComparer.Ordinal).SetEquals(index.Roots.Select(x => x.RootId)))
                throw new InvalidDataException("RTL location map snapshot, companion or root inventory does not match the design index.");
        }
        else if (maps.Length != 0 || !locationMapBytes.IsEmpty)
            throw new InvalidDataException("C# HLS design-index v2 cannot carry an RTL location map.");

        // Scoped to one admitted inventory. Keep duplicate entries so an
        // ambiguous source stays a refusal, even across many mapped roots.
        Lazy<ILookup<string?, StudioCapturedSourceFile>> files = new Lazy<ILookup<string?, StudioCapturedSourceFile>>(() =>
            (sourceInventory?.CapturedSourceFiles ?? []).ToLookup(file =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                return file.RelativePath;
            }, StringComparer.Ordinal));
        Lazy<ILookup<(string, string), StudioSourceInventorySymbol>> symbols = new Lazy<ILookup<(string, string), StudioSourceInventorySymbol>>(() =>
            (sourceInventory?.Symbols ?? []).ToLookup(item =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                return (item.Assembly, item.Symbol);
            }));
        StudioCSharpHlsRoot[] roots = index.Roots.Select(root =>
        {
            string? hwirId = root.DesignArtifactId;
            if (isV3)
                ValidateSourceHwirMappings(root, artifacts, capturedSourceTexts, sourceInventory,
                    verifiedSession, pinnedFiles, files, symbols, cancellationToken);

            StudioCSharpHlsRtlLocation? exactLocation = null;
            if (!isV3)
            {
                if (root.RtlMapping != "Unmapped") throw new InvalidDataException("Design-index v2 only supports Unmapped RTL status.");
            }
            else
            {
                if (root.RtlMapping is not ("Unmapped" or "ExactLocationCandidate"))
                    throw new InvalidDataException("Design-index v3 RTL mapping status is invalid.");
                LocationMapRowDto row = map!.Roots!.Single(x => x.RootId == root.RootId);
                if (row.Status != root.RtlMapping)
                    throw new InvalidDataException("Design-index RTL mapping status differs from its location map.");
                if (row.Status == "Unmapped")
                {
                    if (row.Reason is not { Length: > 0 and <= 512 } || HasEndpoint(row))
                        throw new InvalidDataException("Unmapped RTL row contains malformed or unexpected endpoints.");
                }
                else
                    exactLocation = ValidateExactRow(root, row, artifacts, capturedSourceTexts, rtlPreviews, files.Value);
            }
            return new StudioCSharpHlsRoot(root.RootId, root.Status, root.Code, Bound(root.Message), root.ModuleName,
                hwirId, root.DesignArtifactSha256, root.CanonicalHwirSha256, root.RtlStatus, root.RtlMapping,
                root.RtlArtifactId, root.RtlArtifactSha256, root.RtlCode, Bound(root.RtlMessage), exactLocation);
        }).ToArray();
        return new(index.Schema, index.SnapshotSha256, index.CompanionSha256, index.DefaultRootId, Array.AsReadOnly(roots));
    }

    private static void ValidateSourceHwirMappings(RootDto root,
        IReadOnlyList<StudioArtifactInspection> artifacts, IReadOnlyDictionary<string, string>? sources,
        StudioSourceInventory? sourceInventory, StudioWorkspaceSession? verifiedSession,
        IReadOnlyDictionary<string, string>? pinnedFiles,
        Lazy<ILookup<string?, StudioCapturedSourceFile>> files,
        Lazy<ILookup<(string, string), StudioSourceInventorySymbol>> symbols, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        IReadOnlyList<JsonElement> rows = root.SourceHwirMappings ?? [];
        if (rows.Count > 8192 || root.SourceHwirMappingsOmitted is < 0 or > 100_000)
            throw new InvalidDataException("Source-to-HWIR mapping count exceeds its bound.");
        if (root.SourceHwirMappingStatus == "Unmapped")
        {
            if (rows.Count != 0)
                throw new InvalidDataException("Unmapped source-to-HWIR status cannot contain mapping rows.");
            return;
        }
        if (root.SourceHwirMappingStatus != "Partial" || root.Status != "CandidateHwirPublished" ||
            rows.Count == 0 || !Digest(root.CanonicalHwirSha256) ||
            !EqualDigest(root.CanonicalHwirSha256, root.DesignArtifactSha256))
            throw new InvalidDataException("Partial source-to-HWIR status requires a published, digest-bound HWIR and at least one row.");
        if (sources is null || sourceInventory?.CapturedSourceFiles is null ||
            sourceInventory.Symbols is null)
            throw new InvalidDataException("Partial source-to-HWIR mappings require captured source bytes and inventory.");

        StudioArtifactInspection hwirArtifact = Unique(artifacts, root.DesignArtifactId!, StudioArtifactKind.HardwareIr);
        byte[] hwirBytes;
        if (pinnedFiles is not null)
        {
            if (!pinnedFiles.TryGetValue(hwirArtifact.Artifact.Id, out string? capturedPath) ||
                !Path.IsPathFullyQualified(capturedPath) ||
                hwirArtifact.ActualSize is < 1 or > MaxCanonicalHwirBytes)
                throw new InvalidDataException("Canonical HWIR is absent from the bounded captured import.");
            hwirBytes = StudioWorkspaceLoader.ReadBoundedAsync(capturedPath, MaxCanonicalHwirBytes,
                cancellationToken).GetAwaiter().GetResult();
            if (hwirBytes.LongLength != hwirArtifact.ActualSize)
                throw new InvalidDataException("Captured canonical HWIR size differs from the inspection.");
        }
        else
        {
            hwirBytes = verifiedSession is null
                ? ReadBoundedArtifact(hwirArtifact, MaxCanonicalHwirBytes, "canonical HWIR")
                : CSharpHlsVerifiedPublicationArtifact.Read(verifiedSession, hwirArtifact,
                    MaxCanonicalHwirBytes, root.CanonicalHwirSha256!);
        }
        cancellationToken.ThrowIfCancellationRequested();
        // Both file readers above verify the digest on their own handle.
        // Private loader copies require a fresh hash on this read.
        string hwirSha = pinnedFiles is null ? hwirArtifact.ActualSha256 : Sha(hwirBytes);
        if (!EqualDigest(hwirSha, root.CanonicalHwirSha256) ||
            !EqualDigest(hwirSha, hwirArtifact.ActualSha256))
            throw new InvalidDataException("Source-to-HWIR mappings are not bound to the exact canonical HWIR bytes.");

        Dictionary<(string Kind, string Id), JsonElement> endpoints = [];
        HashSet<string> moduleIds = new(StringComparer.Ordinal);
        int endpointCount = 0;
        // Borrow endpoints only while the admitted document is alive. Cloning a module
        // would duplicate its nodes and their origins before the per-node pass.
        using JsonDocument document = JsonDocument.Parse(hwirBytes, new JsonDocumentOptions
            { MaxDepth = 64, AllowDuplicateProperties = false });
        {
            JsonElement design = document.RootElement;
            if (design.ValueKind != JsonValueKind.Object ||
                Text(design, "domain") != "CircuitWeave/HWIR/canonical/v1" || Text(design, "schemaVersion") != "hwir/v0.1" ||
                !design.TryGetProperty("modules", out JsonElement modules) || modules.ValueKind != JsonValueKind.Array ||
                modules.GetArrayLength() is < 1 or > 128)
                throw new InvalidDataException("Canonical HWIR source mapping input has an invalid envelope.");
            foreach (JsonElement module in modules.EnumerateArray())
            {
                cancellationToken.ThrowIfCancellationRequested();
                string? moduleId = Text(module, "id");
                if (moduleId is null || moduleId.Length is < 1 or > 512 ||
                    !moduleIds.Add(moduleId) ||
                    !module.TryGetProperty("nodes", out JsonElement nodes) || nodes.ValueKind != JsonValueKind.Array ||
                    nodes.GetArrayLength() > 8192)
                    throw new InvalidDataException("Canonical HWIR module endpoint inventory is invalid.");
                AddEndpoint("module", moduleId, module);
                foreach (JsonElement node in nodes.EnumerateArray())
                {
                    string? nodeId = Text(node, "id");
                    if (nodeId is null || nodeId.Length is < 1 or > 512)
                        throw new InvalidDataException("Canonical HWIR node endpoint inventory is invalid.");
                    AddEndpoint("node", moduleId + ":" + nodeId, node);
                }
            }
        }

        ILookup<string?, StudioCapturedSourceFile> filesByRelativePath = files.Value;
        ILookup<(string, string), StudioSourceInventorySymbol> symbolsByIdentity = symbols.Value;
        HashSet<(string Kind, string Id)> seenRows = [];
        foreach (JsonElement row in rows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (row.ValueKind != JsonValueKind.Object ||
                !HasExactProperties(row, "sourcePath", "sourceSha256", "sourceSpanStart", "sourceSpanLength",
                    "sourceSpanSha256", "sourceLine", "sourceColumn", "sourceSymbol", "sourceIdentitySha256",
                    "sourceRole", "hwirElementKind", "hwirElementId", "canonicalHwirSha256"))
                throw new InvalidDataException("Source-to-HWIR mapping row has missing or unknown properties.");

            string? path = Text(row, "sourcePath"), kind = Text(row, "hwirElementKind"), id = Text(row, "hwirElementId");
            string? sourceSha = Text(row, "sourceSha256"), spanSha = Text(row, "sourceSpanSha256");
            string? symbol = Text(row, "sourceSymbol"), identity = Text(row, "sourceIdentitySha256"), role = Text(row, "sourceRole");
            int? spanStart = Integer(row, "sourceSpanStart"), spanLength = Integer(row, "sourceSpanLength");
            int? line = Integer(row, "sourceLine"), column = Integer(row, "sourceColumn");
            string? canonicalSha = Text(row, "canonicalHwirSha256");
            if (!SafeRelativeSourcePath(path) || kind is not ("module" or "node") || id is not { Length: > 0 and <= 512 } ||
                !Digest(sourceSha) || !Digest(spanSha) || !Digest(identity) || !Digest(canonicalSha) ||
                !EqualDigest(canonicalSha, hwirSha) || spanStart is null or < 0 || spanLength is null or < 1 or > 4 * 1024 * 1024 ||
                line is null or < 1 || column is null or < 1 || symbol is not { Length: > 0 and <= 1024 } ||
                role is not ("Primary" or "DependencyBody") || !seenRows.Add((kind, id)) ||
                !endpoints.TryGetValue((kind, id), out JsonElement endpoint) ||
                !endpoint.TryGetProperty("origin", out JsonElement origin) || origin.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("Source-to-HWIR mapping row has an invalid or ambiguous HWIR endpoint.");

            StudioCapturedSourceFile[] identities = filesByRelativePath[path!].Take(2).ToArray();
            string originAssembly = Text(origin, "assembly")!;
            string originType = Text(origin, "type")!;
            string originMember = Text(origin, "member")!;
            string? sourceText = null;
            bool hasSourceText = identities.Length == 1 && sources.TryGetValue(identities[0].Path, out sourceText);
            StudioSourceInventorySymbol[] sourceTypes = symbolsByIdentity[(originAssembly, originType)]
                .Concat(symbolsByIdentity[(originAssembly, "global::" + originType)]).Take(2).ToArray();
            string originSymbol = originType + "." + originMember;
            StudioSourceInventoryMember[] sourceMembers = sourceTypes.Length == 1
                ? (sourceTypes[0].Members ?? []).Where(member =>
                    IsMappedMemberId(member.Id, originSymbol) &&
                    hasSourceText && MemberDeclarationMatches(sourceText!, originMember, member.Id, member.Locations,
                        identities[0].Path, spanStart!.Value, spanLength!.Value, originAssembly, originType,
                        sourceInventory.Symbols))
                    .Take(2).ToArray()
                : [];
            bool capturedIdentityMatches = identities.Length == 1 && EqualDigest(identities[0].Sha256, sourceSha) &&
                identities[0].Length >= 1 && !string.IsNullOrWhiteSpace(identities[0].Path);
            bool originMatches = OriginMatches(origin, path!, symbol!, identity!, role!, spanStart!.Value, spanLength!.Value,
                line!.Value, column!.Value);
            bool spanMatches = hasSourceText && sourceText is not null &&
                SourceSpanMatches(sourceText, spanStart!.Value, spanLength!.Value, line!.Value, column!.Value, spanSha!);
            if (!capturedIdentityMatches || sourceTypes.Length != 1 ||
                (role == "Primary" && (path != root.SourcePath || !EqualDigest(sourceSha, root.SourceSha256) ||
                    !EqualDigest(identity, root.SymbolIdentitySha256))) ||
                !hasSourceText || sourceText is null || sourceMembers.Length != 1 || !originMatches || !spanMatches)
                throw new InvalidDataException($"Source-to-HWIR mapping rejected: cap={capturedIdentityMatches}, " +
                    $"types={sourceTypes.Length}, text={hasSourceText}, members={sourceMembers.Length}, " +
                    $"origin={originMatches}, span={spanMatches}, {originMember} at {line}:{column}.");
        }

        void AddEndpoint(string kind, string id, JsonElement endpoint)
        {
            if (++endpointCount > MaxHwirEndpoints)
                throw new InvalidDataException("Canonical HWIR source mapping endpoint inventory exceeds its bound.");
            if (!endpoints.TryAdd((kind, id), endpoint))
                throw new InvalidDataException("Canonical HWIR source mapping endpoints are not unique.");

        }
    }


    private static bool MemberDeclarationMatches(string sourceText, string memberName, string memberId,
        IReadOnlyList<StudioSourceInventoryMemberLocation> inventoryLocations, string sourcePath,
        int spanStart, int spanLength, string originAssembly, string originType,
        IReadOnlyList<StudioSourceInventorySymbol> sourceSymbols)
    {
        if (TryParseAccessorId(memberId, out string? accessorKind, out string? propertyName,
                out string? setterMetadataType))
            return AccessorDeclarationMatches(sourceText, accessorKind!, propertyName!, inventoryLocations,
                sourcePath, spanStart, spanLength, setterMetadataType, originAssembly, originType, sourceSymbols);

        // Kept intentionally narrow: ambiguous or unsupported signatures remain unmapped.
        int openId = memberId.IndexOf('('), closeId = memberId.IndexOf(')', openId + 1);
        if (openId < 0 || closeId < 0) return false;
        string signature = memberId[(openId + 1)..closeId];
        if (!TryParseMetadataParameterTypes(signature, out string[] requestedTypes)) return false;
        int matchingDeclarations = 0;
        foreach (Match nameMatch in Regex.Matches(sourceText,
            @"\b" + Regex.Escape(memberName) + @"\s*\(", RegexOptions.CultureInvariant))
        {
            int open = sourceText.IndexOf('(', nameMatch.Index + nameMatch.Length - 1);
            int close = MatchingDelimiter(sourceText, open, '(', ')');
            if (close < 0) continue;
            if (!TryParseSourceParameterTypes(sourceText[(open + 1)..close], out string[] sourceTypes) ||
                !SourceParameterTypesMatch(sourceTypes, requestedTypes, sourceText, originAssembly, originType,
                    sourceSymbols)) continue;
            int body = close + 1;
            while (body < sourceText.Length && char.IsWhiteSpace(sourceText[body])) body++;
            int bodyEnd;
            if (body < sourceText.Length && sourceText[body] == '{')
                bodyEnd = MatchingDelimiter(sourceText, body, '{', '}');
            else if (body + 1 < sourceText.Length && sourceText.AsSpan(body).StartsWith("=>", StringComparison.Ordinal))
                bodyEnd = sourceText.IndexOf(';', body + 2);
            else continue;
            if (bodyEnd < 0 || spanLength < 1) continue;

            int lineStart = sourceText.LastIndexOf('\n', Math.Max(0, nameMatch.Index - 1));
            lineStart = lineStart < 0 ? 0 : lineStart + 1;
            int declarationStart = lineStart;
            while (declarationStart < sourceText.Length && sourceText[declarationStart] is ' ' or '\t') declarationStart++;
            if (spanStart < declarationStart || spanStart > bodyEnd + 1 || spanLength > bodyEnd + 1 - spanStart) continue;
            bool inventoriedDeclaration = inventoryLocations.Any(location =>
                string.Equals(location.File, sourcePath,
                    OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) &&
                InventoryLocationInsideDeclaration(sourceText, location, declarationStart, bodyEnd + 1));
            if (!inventoriedDeclaration) continue;
            matchingDeclarations++;
        }
        return matchingDeclarations == 1;
    }

    private static bool IsMappedMemberId(string memberId, string originSymbol) =>
        memberId.StartsWith("M:" + originSymbol + "(", StringComparison.Ordinal) ||
        memberId.Equals("M:" + originSymbol, StringComparison.Ordinal);

    private static bool TryParseAccessorId(string memberId, out string? accessorKind, out string? propertyName,
        out string? setterMetadataType)
    {
        accessorKind = null;
        propertyName = null;
        setterMetadataType = null;
        if (!memberId.StartsWith("M:", StringComparison.Ordinal)) return false;
        int parameterStart = memberId.IndexOf('(');
        int memberEnd = parameterStart < 0 ? memberId.Length : parameterStart;
        int memberSeparator = memberId.LastIndexOf('.', memberEnd - 1);
        if (memberSeparator < 2) return false;
        string accessorName = memberId[(memberSeparator + 1)..memberEnd];
        string signature = parameterStart < 0 ? string.Empty : memberId[(parameterStart + 1)..].TrimEnd(')');
        if (accessorName.StartsWith("get_", StringComparison.Ordinal) && signature.Length == 0)
            accessorKind = "get";
        else if (accessorName.StartsWith("set_", StringComparison.Ordinal) &&
            TryParseMetadataParameterTypes(signature, out string[] setterTypes) && setterTypes.Length == 1)
        {
            accessorKind = "set";
            setterMetadataType = NormalizeTypeName(setterTypes[0]);
        }
        else return false;
        propertyName = accessorName[4..];
        return IsSimpleTypeName(propertyName);
    }

    private static bool AccessorDeclarationMatches(string sourceText, string accessorKind, string propertyName,
        IReadOnlyList<StudioSourceInventoryMemberLocation> inventoryLocations, string sourcePath,
        int spanStart, int spanLength, string? setterMetadataType, string originAssembly, string originType,
        IReadOnlyList<StudioSourceInventorySymbol> sourceSymbols)
    {
        if (spanLength < 1) return false;
        int matches = 0;
        foreach (Match property in Regex.Matches(sourceText,
            @"(?<type>(?:global::)?[A-Za-z_][A-Za-z0-9_.]*)\s+" + Regex.Escape(propertyName) + @"\b\s*\{",
            RegexOptions.CultureInvariant))
        {
            string propertyType = property.Groups["type"].Value;
            if (!TryResolveScalarPropertyType(propertyType, sourceText, originAssembly, originType, sourceSymbols,
                    out string? metadataPropertyType) ||
                (accessorKind == "set" && !string.Equals(metadataPropertyType, setterMetadataType,
                    StringComparison.Ordinal))) continue;
            int open = sourceText.IndexOf('{', property.Index + property.Length - 1);
            int close = MatchingDelimiter(sourceText, open, '{', '}');
            if (close <= open) continue;
            string propertyBody = sourceText[(open + 1)..close];
            foreach (Match accessor in Regex.Matches(propertyBody,
                @"\b(?<kind>get|set|init)\b\s*(?<body>=>|\{)", RegexOptions.CultureInvariant))
            {
                if (!string.Equals(accessor.Groups["kind"].Value, accessorKind, StringComparison.Ordinal)) continue;
                int accessorStart = open + 1 + accessor.Index;
                int bodyStart = open + 1 + accessor.Index + accessor.Length;
                int bodyEnd;
                if (accessor.Groups["body"].Value == "=>")
                    bodyEnd = sourceText.IndexOf(';', bodyStart);
                else
                {
                    int bodyOpen = bodyStart - 1;
                    bodyEnd = MatchingDelimiter(sourceText, bodyOpen, '{', '}');
                }
                if (bodyEnd < bodyStart || spanStart < bodyStart || spanStart > bodyEnd ||
                    spanLength > bodyEnd - spanStart + (accessor.Groups["body"].Value == "{" ? 1 : 0)) continue;
                bool inventoriedAccessor = inventoryLocations.Any(location =>
                    string.Equals(location.File, sourcePath,
                        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) &&
                    InventoryLocationInsideDeclaration(sourceText, location, accessorStart, bodyEnd + 1));
                if (inventoriedAccessor) matches++;
            }
        }
        return matches == 1;
    }

    private static bool TryResolveScalarPropertyType(string sourceType, string sourceText, string originAssembly,
        string originType, IReadOnlyList<StudioSourceInventorySymbol> sourceSymbols, out string? metadataType)
    {
        metadataType = null;
        string normalized = NormalizeTypeName(sourceType);
        string keywordType = MetadataType(normalized);
        string[] scalarMetadataTypes =
        [
            "System.Boolean", "System.Byte", "System.SByte", "System.Int16", "System.UInt16",
            "System.Int32", "System.UInt32", "System.Int64", "System.UInt64", "System.Char",
            "System.Single", "System.Double", "System.Decimal"
        ];
        if (scalarMetadataTypes.Contains(keywordType, StringComparer.Ordinal))
        {
            bool clrTypeShadowed = sourceSymbols.Any(symbol => symbol.Assembly == originAssembly &&
                string.Equals(NormalizeTypeName(symbol.Symbol), keywordType, StringComparison.Ordinal));
            bool isCSharpKeyword = normalized is "bool" or "byte" or "sbyte" or "short" or "ushort" or
                "int" or "uint" or "long" or "ulong" or "char" or "float" or "double" or "decimal";
            if (isCSharpKeyword || (!clrTypeShadowed && SourceParameterTypesMatch([normalized], [keywordType],
                    sourceText, originAssembly, originType, sourceSymbols)))
            {
                metadataType = keywordType;
                return true;
            }
            return false;
        }

        if (normalized.Contains('.', StringComparison.Ordinal))
        {
            string[] exactEnums = sourceSymbols.Where(symbol => symbol.Assembly == originAssembly && symbol.Kind == "enum")
                .Select(symbol => NormalizeTypeName(symbol.Symbol)).Where(name => name == normalized)
                .Distinct(StringComparer.Ordinal).Take(2).ToArray();
            if (exactEnums.Length == 1)
            {
                metadataType = exactEnums[0];
                return true;
            }
            return false;
        }

        if (!IsSimpleTypeName(normalized) || HasTypeAlias(sourceText, normalized)) return false;
        string containingType = NormalizeTypeName(originType);
        int separator = containingType.LastIndexOf('.');
        string declaringNamespace = separator < 0 ? string.Empty : containingType[..separator];
        string qualifiedName = declaringNamespace.Length == 0 ? normalized : declaringNamespace + "." + normalized;
        string nestedName = containingType + "." + normalized;
        string[] enums = sourceSymbols.Where(symbol => symbol.Assembly == originAssembly && symbol.Kind == "enum")
            .Select(symbol => NormalizeTypeName(symbol.Symbol)).Where(name => name == qualifiedName || name == nestedName)
            .Distinct(StringComparer.Ordinal).Take(2).ToArray();
        if (enums.Length != 1) return false;
        metadataType = enums[0];
        return true;
    }

    private static bool SourceParameterTypesMatch(string[] sourceTypes, string[] metadataTypes, string sourceText,
        string originAssembly, string originType, IReadOnlyList<StudioSourceInventorySymbol> sourceSymbols)
    {
        if (sourceTypes.Length != metadataTypes.Length) return false;
        for (int i = 0; i < sourceTypes.Length; i++)
        {
            string sourceType = NormalizeTypeName(MetadataType(sourceTypes[i]));
            string metadataType = NormalizeTypeName(metadataTypes[i]);
            if (string.Equals(sourceType, metadataType, StringComparison.Ordinal)) continue;
            if (sourceType.Contains('.', StringComparison.Ordinal) || !IsSimpleTypeName(sourceType) ||
                HasTypeAlias(sourceText, sourceType)) return false;

            string containingType = NormalizeTypeName(originType);
            int containingTypeSeparator = containingType.LastIndexOf('.');
            string declaringNamespace = containingTypeSeparator < 0 ? string.Empty : containingType[..containingTypeSeparator];
            string namespaceType = declaringNamespace.Length == 0 ? sourceType : declaringNamespace + "." + sourceType;
            string nestedType = containingType + "." + sourceType;
            string[] assemblyTypes = sourceSymbols.Where(symbol => symbol.Assembly == originAssembly)
                .Select(symbol => NormalizeTypeName(symbol.Symbol)).Where(name => name.Length > 0)
                .Distinct(StringComparer.Ordinal).ToArray();
            bool namespaceTypeExists = assemblyTypes.Count(name => name == namespaceType) == 1;
            bool nestedTypeExists = assemblyTypes.Contains(nestedType, StringComparer.Ordinal);
            if (nestedTypeExists)
            {
                if (string.Equals(nestedType, metadataType, StringComparison.Ordinal)) continue;
                return false;
            }
            if (namespaceTypeExists && string.Equals(namespaceType, metadataType, StringComparison.Ordinal)) continue;

            if (TryGetClrIntegerType(sourceType, out string? clrType) &&
                string.Equals(clrType, metadataType, StringComparison.Ordinal) &&
                HasExplicitSystemUsing(sourceText) &&
                !assemblyTypes.Any(name => string.Equals(SimpleTypeName(name), sourceType, StringComparison.Ordinal)))
                continue;

            return false;
        }
        return true;
    }

    private static bool IsSimpleTypeName(string name) => Regex.IsMatch(name,
        @"^[A-Za-z_][A-Za-z0-9_]*$", RegexOptions.CultureInvariant);

    private static string NormalizeTypeName(string name) => name.StartsWith("global::", StringComparison.Ordinal)
        ? name[8..]
        : name;

    private static string SimpleTypeName(string name)
    {
        int separator = name.LastIndexOf('.');
        return separator < 0 ? name : name[(separator + 1)..];
    }

    private static bool HasTypeAlias(string sourceText, string typeName) =>
        Regex.Matches(sourceText, @"(?m)^\s*(?:global\s+)?using\s+(?<alias>@?[A-Za-z_][A-Za-z0-9_]*)\s*=")
            .Cast<Match>().Any(match => string.Equals(match.Groups["alias"].Value.TrimStart('@'), typeName,
                StringComparison.Ordinal));

    private static bool HasExplicitSystemUsing(string sourceText)
    {
        Match namespaceStart = Regex.Match(sourceText, @"\bnamespace\s+[A-Za-z_][A-Za-z0-9_.]*\s*[;{]",
            RegexOptions.CultureInvariant);
        string compilationUnitHeader = namespaceStart.Success ? sourceText[..namespaceStart.Index] : sourceText;
        return Regex.IsMatch(compilationUnitHeader,
            @"(?m)^\s*(?:global\s+)?using\s+System\s*;\s*(?://[^\r\n]*)?$", RegexOptions.CultureInvariant);
    }

    private static bool TryGetClrIntegerType(string sourceType, out string? metadataType)
    {
        metadataType = sourceType switch
        {
            "Byte" => "System.Byte",
            "SByte" => "System.SByte",
            "Int16" => "System.Int16",
            "UInt16" => "System.UInt16",
            "Int32" => "System.Int32",
            "UInt32" => "System.UInt32",
            "Int64" => "System.Int64",
            "UInt64" => "System.UInt64",
            _ => null
        };
        return metadataType is not null;
    }

    private static bool InventoryLocationInsideDeclaration(string sourceText,
        StudioSourceInventoryMemberLocation location, int declarationStart, int declarationEnd)
    {
        int offset = OffsetAt(sourceText, location.Line, location.Column);
        return offset >= declarationStart && offset < declarationEnd &&
            Coordinates(sourceText, offset, location.Line, location.Column);
    }

    private static bool TryParseMetadataParameterTypes(string signature, out string[] types)
    {
        if (signature.Length == 0)
        {
            types = [];
            return true;
        }
        types = signature.Split(',', StringSplitOptions.None);
        return types.Length <= 64 && types.All(type => type.Length is > 0 and <= 256 &&
            Regex.IsMatch(type, @"^(?:global::)?[A-Za-z_][A-Za-z0-9_.]*$", RegexOptions.CultureInvariant));
    }

    private static bool TryParseSourceParameterTypes(string parameters, out string[] types)
    {
        List<string> parts = [];
        int start = 0, parenDepth = 0;
        bool lineComment = false, blockComment = false, stringLiteral = false, charLiteral = false,
            verbatim = false, escaped = false;
        for (int i = 0; i < parameters.Length; i++)
        {
            char current = parameters[i], next = i + 1 < parameters.Length ? parameters[i + 1] : '\0';
            if (lineComment) { if (current == '\n') lineComment = false; continue; }
            if (blockComment) { if (current == '*' && next == '/') { blockComment = false; i++; } continue; }
            if (stringLiteral)
            {
                if (verbatim && current == '"' && next == '"') { i++; continue; }
                if (!verbatim && escaped) { escaped = false; continue; }
                if (!verbatim && current == '\\') { escaped = true; continue; }
                if (current == '"') stringLiteral = false;
                continue;
            }
            if (charLiteral)
            {
                if (escaped) { escaped = false; continue; }
                if (current == '\\') { escaped = true; continue; }
                if (current == '\'') charLiteral = false;
                continue;
            }
            if (current == '/' && next == '/') { lineComment = true; i++; continue; }
            if (current == '/' && next == '*') { blockComment = true; i++; continue; }
            if (current == '@' && next == '"') { stringLiteral = true; verbatim = true; i++; continue; }
            if (current == '"') { stringLiteral = true; verbatim = false; continue; }
            if (current == '\'') { charLiteral = true; continue; }
            if (current == '(') parenDepth++;
            else if (current == ')')
            {
                if (--parenDepth < 0) { types = []; return false; }
            }
            else if (current == ',' && parenDepth == 0)
            {
                parts.Add(parameters[start..i]);
                start = i + 1;
            }
        }
        if (parenDepth != 0 || lineComment || blockComment || stringLiteral || charLiteral)
        {
            types = [];
            return false;
        }
        if (parameters.Trim().Length != 0) parts.Add(parameters[start..]);
        types = new string[parts.Count];
        for (int i = 0; i < parts.Count; i++)
        {
            Match parameter = Regex.Match(parts[i],
                @"^\s*(?:this\s+)?(?<type>(?:global::)?[A-Za-z_][A-Za-z0-9_.]*)\s+@?[A-Za-z_][A-Za-z0-9_]*\s*(?:=.*)?$",
                RegexOptions.CultureInvariant);
            if (!parameter.Success)
            {
                types = [];
                return false;
            }
            types[i] = MetadataType(parameter.Groups["type"].Value);
        }
        return types.Length <= 64;
    }

    private static string MetadataType(string type) => type switch
    {
        "byte" => "System.Byte", "sbyte" => "System.SByte", "short" => "System.Int16",
        "ushort" => "System.UInt16", "int" => "System.Int32", "uint" => "System.UInt32",
        "long" => "System.Int64", "ulong" => "System.UInt64", "char" => "System.Char",
        "bool" => "System.Boolean", "float" => "System.Single", "double" => "System.Double",
        "decimal" => "System.Decimal", "string" => "System.String", "object" => "System.Object",
        _ => type
    };

    private static int MatchingDelimiter(string source, int open, char opening, char closing)
    {
        if (open < 0 || open >= source.Length || source[open] != opening) return -1;
        int depth = 0;
        bool lineComment = false, blockComment = false, stringLiteral = false, charLiteral = false, verbatim = false, escaped = false;
        for (int i = open; i < source.Length; i++)
        {
            char current = source[i], next = i + 1 < source.Length ? source[i + 1] : '\0';
            if (lineComment) { if (current == '\n') lineComment = false; continue; }
            if (blockComment) { if (current == '*' && next == '/') { blockComment = false; i++; } continue; }
            if (stringLiteral)
            {
                if (verbatim && current == '"' && next == '"') { i++; continue; }
                if (!verbatim && escaped) { escaped = false; continue; }
                if (!verbatim && current == '\\') { escaped = true; continue; }
                if (current == '"') stringLiteral = false;
                continue;
            }
            if (charLiteral)
            {
                if (escaped) { escaped = false; continue; }
                if (current == '\\') { escaped = true; continue; }
                if (current == '\'') charLiteral = false;
                continue;
            }
            if (current == '/' && next == '/') { lineComment = true; i++; continue; }
            if (current == '/' && next == '*') { blockComment = true; i++; continue; }
            if (current == '@' && next == '"') { stringLiteral = true; verbatim = true; i++; continue; }
            if (current == '"') { stringLiteral = true; verbatim = false; continue; }
            if (current == '\'') { charLiteral = true; continue; }
            if (current == opening) depth++;
            else if (current == closing && --depth == 0) return i;
        }
        return -1;
    }

    private static byte[] ReadBoundedArtifact(StudioArtifactInspection inspection, int maxBytes, string role)
    {
        if (!Path.IsPathFullyQualified(inspection.AbsolutePath))
            throw new InvalidDataException(role + " artifact path is not absolute.");
        using FileStream stream = new(inspection.AbsolutePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length is < 1 || stream.Length > maxBytes || stream.Length != inspection.ActualSize)
            throw new InvalidDataException(role + " artifact changed or exceeds its byte bound.");
        long expectedLength = stream.Length;
        byte[] bytes = new byte[checked((int)expectedLength)];
        stream.ReadExactly(bytes);
        if (stream.Length != expectedLength || stream.ReadByte() != -1)
            throw new InvalidDataException(role + " artifact changed length while being read.");
        if (!EqualDigest(Sha(bytes), inspection.ActualSha256))
            throw new InvalidDataException(role + " artifact bytes differ from the loaded manifest inspection.");
        return bytes;
    }

    private static bool OriginMatches(JsonElement origin, string path, string symbol, string identity, string role,
        int spanStart, int spanLength, int line, int column) =>
        Text(origin, "path") == path && Text(origin, "assembly") is { Length: > 0 } assembly &&
        Text(origin, "type") is { Length: > 0 } type && Text(origin, "member") is { Length: > 0 } member &&
        Text(origin, "identityDigest") is { } originIdentity && EqualDigest(originIdentity, identity) &&
        Text(origin, "role") == role && type + "." + member == symbol &&
        Integer(origin, "spanStart") == spanStart && Integer(origin, "spanLength") == spanLength &&
        Integer(origin, "line") == line && Integer(origin, "column") == column;

    private static bool SourceSpanMatches(string source, int start, int length, int line, int column, string spanSha)
    {
        if (start < 0 || length < 1 || start > source.Length || length > source.Length - start ||
            !Coordinates(source, start, line, column)) return false;
        return EqualDigest(Sha(Encoding.UTF8.GetBytes(source.Substring(start, length))), spanSha);
    }

    private static bool SafeRelativeSourcePath(string? path) => path is { Length: > 0 and <= 4096 } &&
        !path.StartsWith('/') && !path.Contains('\\') && !path.Contains(':') && !path.Any(char.IsControl) &&
        path.Split('/').All(part => part.Length > 0 && part is not ("." or ".."));

    private static bool HasExactProperties(JsonElement element, params string[] names)
    {
        HashSet<string> expected = names.ToHashSet(StringComparer.Ordinal);
        int count = 0;
        foreach (JsonProperty property in element.EnumerateObject())
        {
            count++;
            if (!expected.Remove(property.Name)) return false;
        }
        return count == names.Length && expected.Count == 0;
    }

    private static string? Text(JsonElement element, string property) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out JsonElement value) &&
        value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static int? Integer(JsonElement element, string property) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out JsonElement value) &&
        value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int parsed) ? parsed : null;

    private static StudioCSharpHlsRtlLocation ValidateExactRow(RootDto root, LocationMapRowDto row,
        IReadOnlyList<StudioArtifactInspection> artifacts, IReadOnlyDictionary<string, string>? sources,
        IReadOnlyList<StudioRtlPreview>? previews, ILookup<string?, StudioCapturedSourceFile> files)
    {
        if (root.Status != "CandidateHwirPublished" || root.RtlStatus != "CandidateOnly" ||
            root.SymbolIdentitySha256 != row.SymbolIdentitySha256 || root.SourcePath != row.SourcePath ||
            !EqualDigest(root.SourceSha256, row.SourceSha256) || root.DesignArtifactId != row.HwirArtifactId ||
            !EqualDigest(root.CanonicalHwirSha256, row.CanonicalHwirSha256) ||
            root.RtlArtifactId != row.RtlArtifactId || !EqualDigest(root.RtlArtifactSha256, row.RtlArtifactSha256) ||
            row.SourceSpanStart is not int start || row.SourceSpanLength is not int length ||
            !Digest(row.SymbolIdentitySha256) || !Digest(row.SourceSha256) || !Digest(row.SourceSpanSha256) ||
            !Digest(row.CanonicalHwirSha256) || !Digest(row.RtlArtifactSha256) ||
            row.Reason is not null || row.SourcePath is null || row.SourcePath.Length > 4096 || row.SourcePath.StartsWith('/') ||
            row.SourcePath.Contains('\\') || row.SourcePath.Contains(':') ||
            row.SourcePath.Split('/').Any(part => part is "" or "." or "..") ||
            row.SourcePath.Any(char.IsControl) || row.HwirOutputNodeId is null || row.HwirOutputNodeId.Length > 512 ||
            row.HwirOutputNodeId.Any(char.IsControl) || !SafeRtlIdentifier(row.RtlModule) || row.RtlSignal != "result" ||
            row.SourceSpanLength is not (>= 1 and <= 4 * 1024 * 1024) ||
            row.SourceLine is not > 0 || row.SourceColumn is not > 0 || row.RtlLine is not > 0 || row.RtlColumn is not > 0)
            throw new InvalidDataException("Exact RTL location does not match its indexed root identities.");
        JsonElement[] sourceHwirMatches = root.SourceHwirMappings?.Where(mapping =>
            MatchesSourceHwirNode(mapping, row, root.CanonicalHwirSha256!)).Take(2).ToArray() ?? [];
        if (root.SourceHwirMappingStatus != "Partial" || root.SourceHwirMappingsOmitted is < 0 or > 100_000 ||
            sourceHwirMatches.Length != 1)
            throw new InvalidDataException("Exact RTL location does not identify exactly one matching source-to-HWIR node mapping.");
        _ = Unique(artifacts, row.HwirArtifactId!, StudioArtifactKind.HardwareIr);
        StudioArtifactInspection rtl = Unique(artifacts, row.RtlArtifactId!, StudioArtifactKind.SystemVerilog);
        if (!EqualDigest(rtl.ActualSha256, row.RtlArtifactSha256))
            throw new InvalidDataException("Exact RTL location artifact digest is not pinned.");
        StudioCapturedSourceFile[] sourceIdentities = files[row.SourcePath!].Take(2).ToArray();
        StudioCapturedSourceFile? sourceIdentity = sourceIdentities.Length == 1 ? sourceIdentities[0] : null;
        string? sourceText = null;
        bool hasSourceText = sourceIdentity is not null && sources is not null &&
            sources.TryGetValue(sourceIdentity.Path, out sourceText);
        bool sourceShaMatches = sourceIdentity is not null && EqualDigest(sourceIdentity.Sha256, row.SourceSha256);
        bool spanInBounds = sourceText is not null && start >= 0 && length >= 1 &&
            start <= sourceText.Length && length <= sourceText.Length - start;
        bool spanHashMatches = spanInBounds && EqualDigest(
            Sha(Encoding.UTF8.GetBytes(sourceText!.Substring(start, length))), row.SourceSpanSha256);
        bool sourceCoordinatesMatch = sourceText is not null &&
            Coordinates(sourceText, start, row.SourceLine.Value, row.SourceColumn.Value);
        if (sourceIdentity is null || !sourceShaMatches || !hasSourceText || sourceText is null ||
            !spanInBounds || !spanHashMatches || !sourceCoordinatesMatch)
            throw new InvalidDataException("Exact RTL location source path, bytes, span or coordinates are not captured.");
        StudioRtlPreview? preview = previews?.SingleOrDefault(x => x.ArtifactId == row.RtlArtifactId);
        if (preview?.Text is { } previewText &&
            (!EqualDigest(Sha(Encoding.UTF8.GetBytes(previewText)), row.RtlArtifactSha256) ||
             !Coordinates(previewText, OffsetAt(previewText, row.RtlLine!.Value, row.RtlColumn!.Value), row.RtlLine.Value, row.RtlColumn.Value)))
            throw new InvalidDataException("Exact RTL location coordinates do not match the available pinned preview.");
        return new(row.SourcePath, row.SourceLine.Value, row.SourceColumn.Value, row.HwirOutputNodeId,
            row.RtlModule!, row.RtlSignal!, row.RtlLine.Value, row.RtlColumn.Value);
    }

    private static bool MatchesSourceHwirNode(JsonElement mapping, LocationMapRowDto row, string canonicalHwirSha256)
    {
        static string? Text(JsonElement value, string name) =>
            value.ValueKind == JsonValueKind.Object && value.TryGetProperty(name, out JsonElement item) &&
            item.ValueKind == JsonValueKind.String ? item.GetString() : null;
        static int? Integer(JsonElement value, string name) =>
            value.ValueKind == JsonValueKind.Object && value.TryGetProperty(name, out JsonElement item) &&
            item.TryGetInt32(out int parsed) ? parsed : null;

        return Text(mapping, "hwirElementKind") == "node" &&
            Text(mapping, "hwirElementId") == row.HwirOutputNodeId &&
            EqualDigest(Text(mapping, "canonicalHwirSha256"), canonicalHwirSha256) &&
            Text(mapping, "sourcePath") == row.SourcePath &&
            EqualDigest(Text(mapping, "sourceSha256"), row.SourceSha256) &&
            Integer(mapping, "sourceSpanStart") == row.SourceSpanStart &&
            Integer(mapping, "sourceSpanLength") == row.SourceSpanLength &&
            EqualDigest(Text(mapping, "sourceSpanSha256"), row.SourceSpanSha256) &&
            Integer(mapping, "sourceLine") == row.SourceLine &&
            Integer(mapping, "sourceColumn") == row.SourceColumn;
    }

    private static bool Coordinates(string text, int offset, int line, int column)
    {
        if (offset < 0 || offset > text.Length) return false;
        int actualLine = 1, actualColumn = 1;
        for (int i = 0; i < offset; i++)
        {
            if (text[i] == '\n') { actualLine++; actualColumn = 1; }
            else if (text[i] != '\r') actualColumn++;
        }
        return actualLine == line && actualColumn == column;
    }

    private static int OffsetAt(string text, int line, int column)
    {
        int offset = 0, currentLine = 1;
        while (offset < text.Length && currentLine < line)
            if (text[offset++] == '\n') currentLine++;
        int start = offset;
        int end = text.IndexOfAny(['\r', '\n'], start);
        if (end < 0) end = text.Length;
        return column < 1 || column > end - start + 1 ? -1 : start + column - 1;
    }

    private static bool HasEndpoint(LocationMapRowDto row) => row.SymbolIdentitySha256 is not null || row.SourcePath is not null ||
        row.SourceSha256 is not null || row.SourceSpanStart is not null || row.SourceSpanLength is not null ||
        row.SourceSpanSha256 is not null || row.SourceLine is not null || row.SourceColumn is not null ||
        row.HwirArtifactId is not null || row.CanonicalHwirSha256 is not null || row.HwirOutputNodeId is not null ||
        row.RtlArtifactId is not null || row.RtlArtifactSha256 is not null || row.RtlModule is not null ||
        row.RtlSignal is not null || row.RtlLine is not null || row.RtlColumn is not null;

    private static bool SafeRootId(string? value) => value is { Length: > 0 and <= 128 } &&
        value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.' or ':');
    private static bool SafeRtlIdentifier(string? value) => value is { Length: > 0 and <= 128 } &&
        (char.IsAsciiLetter(value[0]) || value[0] == '_') &&
        value.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '$');

    private static StudioArtifactInspection Unique(IReadOnlyList<StudioArtifactInspection> artifacts, string id, StudioArtifactKind kind)
    {
        StudioArtifactInspection[] found = artifacts.Where(x => x.Artifact.Id == id).Take(2).ToArray();
        return found.Length == 1 && found[0].Artifact.Kind == kind
            ? found[0] : throw new InvalidDataException("Expected one manifest-admitted " + id + " artifact of the required role.");
    }
    private static void RequireArtifact(IReadOnlyList<StudioArtifactInspection> artifacts, string? id,
        StudioArtifactKind kind, string? sha, string role)
    {
        if (id is null || !Digest(sha)) throw new InvalidDataException(role + " identity is missing.");
        StudioArtifactInspection item = Unique(artifacts, id, kind);
        if (!EqualDigest(item.ActualSha256, sha)) throw new InvalidDataException(role + " SHA does not match the design index.");
    }
    private static void RequireSha(ReadOnlySpan<byte> bytes, string sha, string role)
    {
        if (!EqualDigest(Sha(bytes), sha)) throw new InvalidDataException(role + " SHA does not match the admitted manifest bytes.");
    }
    private static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    private static bool Digest(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
    private static bool EqualDigest(string? left, string? right) => Digest(left) && Digest(right) &&
        CryptographicOperations.FixedTimeEquals(Convert.FromHexString(left!), Convert.FromHexString(right!));
    private static string Bound(string? value) => value is { Length: > 1024 } ? value[..1024] : value ?? string.Empty;

    private sealed record IndexDto(string Schema, string SnapshotSha256, string CompanionSha256,
        string DefaultRootId, IReadOnlyList<RootDto> Roots, string SourceOffsetUnit = "utf16");
    private sealed record DiagnosticDto(string Code, string Severity, string Message, string? SourcePath, int? Start, int? Length);
    private sealed record RootDto(string RootId, string Status, string Code, string Message,
        string? SymbolIdentitySha256, string? SourcePath, string? SourceSha256, int? DeclarationStart,
        int? DeclarationLength, string? ModuleName, string? DesignArtifactId, string? DesignArtifactSha256,
        string? CanonicalHwirSha256, string? ValidatorDigest, string RtlStatus = "NotRun",
        string RtlMapping = "Unmapped", string? RtlArtifactId = null, string? RtlArtifactSha256 = null,
        string RtlCode = "CWHLS2100", string RtlMessage = "", IReadOnlyList<JsonElement>? Diagnostics = null,
        bool DiagnosticsTruncated = false, string SourceHwirMappingStatus = "Unmapped",
        IReadOnlyList<JsonElement>? SourceHwirMappings = null, int SourceHwirMappingsOmitted = 0);
    private sealed record LocationMapDto(string Schema, string SnapshotSha256, string CompanionSha256,
        IReadOnlyList<LocationMapRowDto>? Roots);
    private sealed record LocationMapRowDto(string RootId, string Status, string? Reason,
        string? SymbolIdentitySha256, string? SourcePath, string? SourceSha256,
        int? SourceSpanStart, int? SourceSpanLength, string? SourceSpanSha256,
        int? SourceLine, int? SourceColumn, string? HwirArtifactId, string? CanonicalHwirSha256,
        string? HwirOutputNodeId, string? RtlArtifactId, string? RtlArtifactSha256,
        string? RtlModule, string? RtlSignal, int? RtlLine, int? RtlColumn);
}
