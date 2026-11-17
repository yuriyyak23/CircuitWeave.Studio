using System.Text;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Model;

namespace CircuitWeave.Studio.Integration;

/// <summary>Untrusted, manifest-consistent mapping proposals; never an attestation.</summary>
public sealed record StudioRtlMappingCandidateSet(string ProjectId, string BuildId,
    string SourceDigest, string BindingsLockDigest, string HwirDigest, string TargetDigest,
    string ToolchainDigest, IReadOnlyList<StudioRtlMappingCandidate> Mappings,
    string Notice);

public sealed record StudioRtlMappingCandidate(string GraphNodeId, string InstancePath,
    string RtlModule, string RtlSignal, string SourceSymbolDigest, string HwirDigest,
    string RtlDigest, string TargetDigest, string ToolchainDigest, int? BitLow,
    int? BitHigh, string? RtlFilePath, string EvidenceScope);

/// <summary>
/// Reads only the fixed unindexed sidecar beside the pinned HWIR. Bindings are
/// consistency checks over producer declarations and already captured artifacts;
/// they do not authenticate the producer or the claimed transformation.
/// </summary>
public sealed class StudioRtlMappingCandidateReader
{
    public const string FileName = "rtl-mapping-candidate.json";
    public const string SchemaVersion = "cwstudio.rtl-mapping-candidate/v1";
    public const int MaxBytes = 4 * 1024 * 1024;
    public const int MaxMappings = 5_000;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public async Task<StudioLoadResult<StudioRtlMappingCandidateSet>> ReadAsync(
        string projectDirectory, string hwirPath, StudioProjectManifest project,
        StudioGraphSnapshot graph, IReadOnlyList<StudioArtifactInspection> artifacts,
        StudioPublishedBuildState? buildState, CancellationToken cancellationToken = default)
    {
        try
        {
            string root = Path.GetFullPath(projectDirectory);
            string directory = Path.GetDirectoryName(Path.GetFullPath(hwirPath))
                ?? throw new InvalidDataException("Mapping candidate snapshot directory is unavailable.");
            if (Path.GetFileName(Path.GetDirectoryName(directory)) != "snapshots" ||
                !IsLowerHex(Path.GetFileName(directory), 64))
                return new(null, "Mapping candidate unavailable for legacy/flat layout.");
            string path = Path.Combine(directory, FileName);
            if (!File.Exists(path)) return new(null, "Mapping candidate sidecar absent.");
            if (buildState is null || buildState.ProjectId != project.ProjectId ||
                string.IsNullOrWhiteSpace(buildState.BuildId))
                return new(null, "Mapping candidate unavailable: no current project-bound build-state identity.");
            string relative = Path.GetRelativePath(root, path).Replace('\\', '/');
            string checkedPath = new WorkspaceArtifactLocator().ResolveExistingPath(root,
                new StudioArtifactReference("rtl-mapping-candidate", StudioArtifactKind.VerificationReport, relative));
            FileInfo info = new(checkedPath);
            if (info.Length is <= 0 or > MaxBytes)
                return new(null, "Mapping candidate sidecar exceeds 4 MiB or is empty.");
            byte[] bytes = await StudioWorkspaceLoader.ReadBoundedAsync(checkedPath, MaxBytes,
                cancellationToken).ConfigureAwait(false);
            try { _ = StrictUtf8.GetCharCount(bytes); }
            catch (DecoderFallbackException) { return new(null, "Mapping candidate sidecar is not strict UTF-8."); }
            using JsonDocument document = JsonDocument.Parse(bytes, new JsonDocumentOptions
            { MaxDepth = 16, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
            CheckUniqueProperties(document.RootElement, cancellationToken);
            return new(Parse(document.RootElement, project, graph, artifacts, buildState), null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or UnauthorizedAccessException or
            ArgumentException or InvalidOperationException or FormatException or OverflowException or
            System.Security.SecurityException)
        { return new(null, "Mapping candidate unavailable: " + ex.GetType().Name + "."); }
    }

    public static StudioRtlMappingCandidateSet Parse(JsonElement root,
        StudioProjectManifest project, StudioGraphSnapshot graph,
        IReadOnlyList<StudioArtifactInspection> artifacts, StudioPublishedBuildState buildState)
    {
        Fields(root, ["schemaVersion", "buildId", "disposition", "evidenceScope", "sourceDigest",
            "bindingsLockDigest", "hwirDigest", "targetDigest", "toolchainDigest", "mappings", "notice"], [], "candidate");
        if (Text(root, "schemaVersion", 64) != SchemaVersion ||
            Text(root, "disposition", 32) != "unqualified" ||
            Text(root, "evidenceScope", 64) != "candidateUnqualified")
            throw new InvalidDataException("Unsupported or trust-raising mapping candidate schema/status.");
        string buildId = Text(root, "buildId", 128);
        string sourceDigest = Digest(root, "sourceDigest");
        string lockDigest = Digest(root, "bindingsLockDigest");
        string hwirDigest = Digest(root, "hwirDigest");
        string targetDigest = Digest(root, "targetDigest");
        string toolchainDigest = Digest(root, "toolchainDigest");
        if (buildState.ProjectId != project.ProjectId || buildState.BuildId != buildId ||
            !SameDigest(buildState.SourceDigest, sourceDigest) ||
            !SameDigest(buildState.BindingsLockDigest, lockDigest) ||
            !SameDigest(buildState.HwirDigest, hwirDigest) ||
            !SameDigest(buildState.ToolchainDigest, toolchainDigest))
            throw new InvalidDataException("Mapping candidate project/build/source/HWIR/lock identity mismatch.");
        if (!root.TryGetProperty("mappings", out JsonElement mappingArray) ||
            mappingArray.ValueKind != JsonValueKind.Array || mappingArray.GetArrayLength() is < 1 or > MaxMappings)
            throw new InvalidDataException("Mapping candidate rows exceed the supported count.");
        HashSet<string> graphIds = graph.Nodes.Select(n => n.Id).ToHashSet(StringComparer.Ordinal);
        StudioArtifactInspection[] rtl = artifacts.Where(a => a.Artifact.Kind == StudioArtifactKind.SystemVerilog).ToArray();
        List<StudioRtlMappingCandidate> mappings = new(mappingArray.GetArrayLength());
        HashSet<string> pairs = new(StringComparer.Ordinal);
        HashSet<string> destinations = new(StringComparer.Ordinal);
        StudioRtlMappingCandidate? previous = null;
        foreach (JsonElement item in mappingArray.EnumerateArray())
        {
            Fields(item, ["graphNodeId", "instancePath", "rtlModule", "rtlSignal", "sourceSymbolDigest",
                "hwirDigest", "rtlDigest", "targetDigest", "toolchainDigest", "evidenceScope"],
                ["bitLow", "bitHigh", "rtlFilePath"], "mapping");
            string nodeId = Text(item, "graphNodeId", 256);
            string instance = Text(item, "instancePath", 256);
            string module = Text(item, "rtlModule", 128);
            string signal = Text(item, "rtlSignal", 128);
            string sourceSymbol = Digest(item, "sourceSymbolDigest");
            string rowHwir = Digest(item, "hwirDigest");
            string rtlDigest = Digest(item, "rtlDigest");
            string rowTarget = Digest(item, "targetDigest");
            string rowToolchain = Digest(item, "toolchainDigest");
            string scope = Text(item, "evidenceScope", 64);
            int? low = OptionalInt(item, "bitLow");
            int? high = OptionalInt(item, "bitHigh");
            string? rtlFilePath = OptionalText(item, "rtlFilePath", 256);
            if (!graphIds.Contains(nodeId) || !ValidInstance(instance) || !ValidIdentifier(module) ||
                !ValidIdentifier(signal) || scope != "candidateUnqualified" ||
                !SameDigest(rowHwir, hwirDigest) || !SameDigest(rowTarget, targetDigest) ||
                !SameDigest(rowToolchain, toolchainDigest) || low < 0 || high < 0 ||
                low.HasValue != high.HasValue || high < low || high > 1_048_575 ||
                (rtlFilePath is not null && !ValidRelativePath(rtlFilePath)))
                throw new InvalidDataException("Mapping candidate row is malformed or mismatched.");
            // RtlFilePath is backend-local source metadata; the publisher stores
            // the bytes under its own manifest path. Only the digest identifies
            // the captured artifact, and it must identify exactly one artifact.
            StudioArtifactInspection[] matches = rtl.Where(a => SameDigest(a.ActualSha256, rtlDigest)).ToArray();
            if (matches.Length != 1)
                throw new InvalidDataException("Mapping candidate RTL identity is absent or ambiguous in the manifest.");
            StudioRtlMappingCandidate row = new(nodeId, instance, module, signal, sourceSymbol, rowHwir,
                rtlDigest, rowTarget, rowToolchain, low, high, rtlFilePath, scope);
            string nodeInstance = instance + "\n" + nodeId;
            string destination = instance + "\n" + module + "\n" + signal + "\n" + low + ":" + high;
            if (!pairs.Add(nodeInstance) || !destinations.Add(destination))
                throw new InvalidDataException("Duplicate graph-node/instance or RTL destination mapping candidate.");
            if (previous is not null && CompareCanonical(previous, row) > 0)
                throw new InvalidDataException("Mapping candidate rows are not in canonical producer order.");
            mappings.Add(row);
            previous = row;
        }
        return new(project.ProjectId, buildId, sourceDigest, lockDigest, hwirDigest,
            targetDigest, toolchainDigest, Array.AsReadOnly(mappings.ToArray()),
            "Unindexed local sidecar proposal · bytes are not manifest-SHA-pinned · internally cross-checked against captured manifest artifacts only · UNQUALIFIED; target/source-symbol claims are not independently anchored or semantically verified.");
    }

    private static void CheckUniqueProperties(JsonElement value, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (value.ValueKind == JsonValueKind.Object)
        {
            HashSet<string> names = new(StringComparer.Ordinal);
            foreach (JsonProperty property in value.EnumerateObject())
            {
                if (!names.Add(property.Name)) throw new JsonException("Duplicate JSON property.");
                CheckUniqueProperties(property.Value, token);
            }
        }
        else if (value.ValueKind == JsonValueKind.Array)
            foreach (JsonElement item in value.EnumerateArray()) CheckUniqueProperties(item, token);
    }

    private static void Fields(JsonElement value, string[] required, string[] optional, string label)
    {
        if (value.ValueKind != JsonValueKind.Object) throw new InvalidDataException(label + " must be an object.");
        HashSet<string> known = required.Concat(optional).ToHashSet(StringComparer.Ordinal);
        foreach (JsonProperty p in value.EnumerateObject())
            if (!known.Contains(p.Name)) throw new InvalidDataException("Unknown mapping candidate field.");
        foreach (string field in required)
            if (!value.TryGetProperty(field, out _)) throw new InvalidDataException("Missing mapping candidate field.");
    }

    private static string Text(JsonElement value, string name, int max)
    {
        if (!value.TryGetProperty(name, out JsonElement property) || property.ValueKind != JsonValueKind.String)
            throw new InvalidDataException("Invalid mapping candidate text field.");
        string result = property.GetString()!;
        if (result.Length is 0 || result.Length > max || UnsafeText(result))
            throw new InvalidDataException("Invalid mapping candidate text field.");
        return result;
    }

    private static string? OptionalText(JsonElement value, string name, int max)
    {
        if (!value.TryGetProperty(name, out JsonElement property) || property.ValueKind == JsonValueKind.Null) return null;
        return Text(value, name, max);
    }

    private static int? OptionalInt(JsonElement value, string name)
    {
        if (!value.TryGetProperty(name, out JsonElement property) || property.ValueKind == JsonValueKind.Null) return null;
        return property.ValueKind == JsonValueKind.Number && property.TryGetInt32(out int result) ? result :
            throw new InvalidDataException("Invalid mapping candidate bit index.");
    }

    private static string Digest(JsonElement value, string name)
    {
        string digest = Text(value, name, 64);
        if (!IsHex(digest, 64)) throw new InvalidDataException("Invalid mapping candidate digest.");
        return digest;
    }

    private static bool SameDigest(string? left, string? right) => left is not null && right is not null &&
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
    private static bool IsHex(string value, int length) => value.Length == length && value.All(char.IsAsciiHexDigit);
    private static bool IsLowerHex(string value, int length) => value.Length == length && value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
    private static bool ValidIdentifier(string value) => value.Length <= 128 &&
        (char.IsAsciiLetter(value[0]) || value[0] == '_') && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '$' or '-');
    private static bool ValidInstance(string value) => value.Length >= 2 && value[0] == '/' &&
        value.Split('/').Skip(1).All(s => s.Length is >= 1 and <= 64 && s is not ("." or "..") &&
            s.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.'));
    private static bool ValidRelativePath(string value) => value.Length <= 256 && !Path.IsPathRooted(value) &&
        !value.Contains('\\') && value.Split('/').All(s => s.Length > 0 && s is not ("." or "..") &&
            s.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.'));
    private static int CompareCanonical(StudioRtlMappingCandidate left, StudioRtlMappingCandidate right)
    {
        int result = string.CompareOrdinal(left.InstancePath, right.InstancePath);
        if (result == 0) result = string.CompareOrdinal(left.GraphNodeId, right.GraphNodeId);
        if (result == 0) result = string.CompareOrdinal(left.RtlSignal, right.RtlSignal);
        return result;
    }
    private static bool UnsafeText(string value) => value.Any(c => char.IsControl(c) || c is '\uFFFD' or '\u200E' or '\u200F' or '\u061C' or >= '\u202A' and <= '\u202E' or >= '\u2066' and <= '\u2069');
}
