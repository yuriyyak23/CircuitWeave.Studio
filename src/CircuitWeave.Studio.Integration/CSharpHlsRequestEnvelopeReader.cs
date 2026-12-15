using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CircuitWeave.Studio.Integration;

public enum StudioCSharpHlsCompanionProjection { CanonicalJsonSelectorMatched, PackedSelectorMatched, OpaqueCompanionBytesOnly }
public sealed record StudioCSharpHlsRequestEnvelopeExpectedV1(
    StudioCSharpHlsCaptureRequestForm Form, string RequestSha256, string CompanionSha256,
    string? CoreSnapshotSha256);
public sealed record StudioCSharpHlsTransitionEquationV1(string RootId, string StateParameter, string OutputPort);
public sealed record StudioCSharpHlsPackedFieldV1(string FieldName, int LeastSignificantBit, int Width, string OutputPort)
{
    public string? ResetBits { get; init; }
    public string? EnablePort { get; init; }
}
public sealed record StudioCSharpHlsTransitionContractV1(
    string ModuleName, string SemanticId, string ClockPort, string ResetPort, string ResetBits,
    string EnablePort, IReadOnlyList<StudioCSharpHlsTransitionEquationV1> Equations,
    string? PackedMethodDocumentationId, int? PackedStateOrdinal, int? PackedWidth,
    IReadOnlyList<StudioCSharpHlsPackedFieldV1> PackedFields)
{
    public string? PackedSchema { get; init; }
    public string? ReceiverDomain { get; init; }
    public string? ReturnPort { get; init; }
}
public sealed record StudioCSharpHlsRequestEnvelopeV1(
    StudioCSharpHlsCaptureRequestForm Form, string RequestSchema, string ProfileId,
    string RequestSha256, string? ScalarRequestSha256, string CompanionSha256,
    StudioCSharpHlsCompanionProjection CompanionProjection, string? SelectedRootId,
    StudioCSharpHlsTransitionContractV1? Transition)
{
    public bool CanAuthorizeExecution => false;
}

// Only portable wire identities and explicit declared state layout. No Roslyn,
// companion generation, source semantic admission, capability or execution grant.
public static class CSharpHlsRequestEnvelopeReader
{
    private const string ScalarProfile = "hwp-scalar-v1";
    private const string PackedProfile = "hwp-packed-transition-v1";
    private const string RequestPrefix = "circuitweave.csharp-hls-request/v";
    private static readonly JsonSerializerOptions Wire = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, MaxDepth = 16,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true, AllowDuplicateProperties = false
    };
    public static StudioCSharpHlsRequestEnvelopeV1 Read(ReadOnlyMemory<byte> bytes,
        StudioCSharpHlsRequestEnvelopeExpectedV1 expected)
    {
        ArgumentNullException.ThrowIfNull(expected);
        if (!Enum.IsDefined(expected.Form) || !Digest(expected.RequestSha256) || !Digest(expected.CompanionSha256) ||
            (expected.CoreSnapshotSha256 is not null && !Digest(expected.CoreSnapshotSha256)) ||
            bytes.Length is < 1 or > StudioCSharpHlsRequestCaptureScope.MaximumRequestBytes ||
            Sha(bytes.Span) != expected.RequestSha256)
            throw new InvalidDataException("Request envelope byte identity is invalid.");
        // Caller must supply a stable private buffer for the duration of this call.
        try
        {
            bool wrapped = expected.Form == StudioCSharpHlsCaptureRequestForm.ExplicitTransition;
            bool packed = expected.Form == StudioCSharpHlsCaptureRequestForm.DirectPacked;
            ReadOnlyMemory<byte> inner = bytes, contractBytes = default;
            string? scalarPin = null;
            if (wrapped)
                (inner, contractBytes, scalarPin) = CSharpHlsTransitionEnvelopeBytes.Read(bytes);
            using JsonDocument doc = JsonDocument.Parse(inner, new JsonDocumentOptions
            { MaxDepth = 16, AllowDuplicateProperties = false });
            JsonElement root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("Request envelope must be an object.");
            string schema = Text(root, "schemaVersion"), profile = Text(root, "profileId");
            if (!schema.StartsWith(RequestPrefix, StringComparison.Ordinal) ||
                !int.TryParse(schema.AsSpan(RequestPrefix.Length), out int version) || version is < 2 or > 17 ||
                schema != RequestPrefix + version.ToString(System.Globalization.CultureInfo.InvariantCulture) ||
                profile != (packed ? PackedProfile : ScalarProfile))
                throw new InvalidDataException("Unsupported or mismatched request form/schema/profile.");
            if (root.TryGetProperty("transition", out _) || root.TryGetProperty("request", out _) ||
                root.TryGetProperty("requestSha256", out _))
                throw new InvalidDataException("Scalar/packed request must not carry nested envelope fields.");
            var selector = Decode<Selector>(root.GetProperty("root"));
            var intent = Decode<Intent>(root.GetProperty("intent"));
            if (!Identity(selector.MetadataType, 512) || !Identity(selector.Member, 128) ||
                !Identity(selector.ReturnType, 512) || selector.GenericArity != 0 ||
                selector.ParameterTypes is not { Length: <= 16 } ||
                selector.ParameterTypes.Any(p => !Identity(p, 512)) ||
                !Name(intent.ModuleName) || !SemanticId(intent.SemanticId))
                throw new InvalidDataException("Invalid bounded request selector or intent.");
            JsonElement companion = root.GetProperty("companion");
            if (companion.ValueKind != JsonValueKind.Object || companion.EnumerateObject().Count() != 2)
                throw new InvalidDataException("Invalid companion payload shape.");
            string companionPin = Text(companion, "sha256"), b64 = Text(companion, "base64");
            if (companionPin != expected.CompanionSha256 || b64.Length > 1_400_000)
                throw new InvalidDataException("Companion pin or size mismatch.");
            byte[] payload = Convert.FromBase64String(b64);
            if (payload.Length is < 1 or > 1024 * 1024 || Sha(payload) != companionPin)
                throw new InvalidDataException("Companion original byte digest mismatch.");
            if (packed)
            {
                var transition = ReadPacked(payload, selector, intent, root.GetProperty("snapshot"));
                return new(expected.Form, schema, profile, expected.RequestSha256, null, companionPin,
                    StudioCSharpHlsCompanionProjection.PackedSelectorMatched, null, transition);
            }
            if (intent.ResultWidth is not (1 or 8 or 16 or 32 or 64) ||
                intent.Signedness is not ("signed" or "unsigned") || intent.Overflow != "wrap" ||
                intent.LatencyCycles != 0 || intent.InitiationInterval != 1)
                throw new InvalidDataException("Scalar request intent is outside the bounded profile.");
            Clocked? clocked = wrapped ? ReadClocked(contractBytes.Span) : null;
            // Core also accepts canonical generated C# companions. Without Roslyn
            // this consumer cannot prove their canonical form or selector. Never
            // parse C# via string heuristics or invent companion rows.
            int first = 0;
            while (first < payload.Length && char.IsWhiteSpace((char)payload[first])) first++;
            if (first == payload.Length) throw new InvalidDataException("Empty companion payload.");
            if (payload[first] != (byte)'{')
                return new(expected.Form, schema, wrapped ? "hwp-clocked-sync-enable-v1" : profile,
                    expected.RequestSha256, scalarPin, companionPin, StudioCSharpHlsCompanionProjection.OpaqueCompanionBytesOnly,
                    null, clocked is null ? null : Project(clocked));

            var set = JsonSerializer.Deserialize<Companions>(payload, Wire)
                ?? throw new InvalidDataException("Missing canonical companion set.");
            if (!payload.AsSpan().SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(set, Wire)) ||
                set.SchemaVersion != "circuitweave.csharp-hls-companions/v1" || set.ProfileId != ScalarProfile ||
                !Digest(set.SnapshotSha256) || set.SnapshotSha256 != expected.CoreSnapshotSha256 ||
                set.Roots is not { Length: >= 1 and <= 60 } ||
                set.Roots.Any(r => r is null || !ValidRoot(r)) ||
                set.Roots.Select(r => r.RootId).Distinct(StringComparer.OrdinalIgnoreCase).Count() != set.Roots.Length ||
                set.Roots.Select(r => r.ModuleName).Distinct(StringComparer.OrdinalIgnoreCase).Count() != set.Roots.Length)
                throw new InvalidDataException("Canonical companion set or independently expected Core snapshot mismatch.");
            var selected = set.Roots.Where(r => r.MetadataType == selector.MetadataType && r.Member == selector.Member &&
                r.ParameterTypes.SequenceEqual(selector.ParameterTypes, StringComparer.Ordinal) &&
                r.ReturnType == selector.ReturnType && r.GenericArity == selector.GenericArity &&
                r.ModuleName == intent.ModuleName && r.SemanticId == intent.SemanticId && r.ResultWidth == intent.ResultWidth &&
                r.Signedness == intent.Signedness && r.Overflow == intent.Overflow &&
                r.LatencyCycles == intent.LatencyCycles && r.InitiationInterval == intent.InitiationInterval).ToArray();
            if (selected is not [var selectedRoot]) throw new InvalidDataException("Companion selector is absent or ambiguous.");
            MatchSource(root.GetProperty("snapshot"), selectedRoot.AssemblyName, selectedRoot.SourcePath, selectedRoot.SourceSha256);
            if (clocked is not null)
            {
                if (clocked.Results[0].RootId != selectedRoot.RootId)
                    throw new InvalidDataException("First clocked equation does not match the exact selected companion.");
                foreach (var equation in clocked.Results)
                {
                    var match = set.Roots.SingleOrDefault(r => r.RootId == equation.RootId);
                    if (match is null || match.ResultWidth != clocked.ResetBits.Length ||
                        match.AssemblyName != selectedRoot.AssemblyName ||
                        !match.ParameterTypes.SequenceEqual(selectedRoot.ParameterTypes, StringComparer.Ordinal))
                        throw new InvalidDataException("Clocked equation companion signature or width mismatch.");
                    if (match.RootId != selectedRoot.RootId)
                        MatchSource(root.GetProperty("snapshot"), match.AssemblyName, match.SourcePath, match.SourceSha256);
                }
            }
            return new(expected.Form, schema, wrapped ? "hwp-clocked-sync-enable-v1" : profile,
                expected.RequestSha256, scalarPin, companionPin, StudioCSharpHlsCompanionProjection.CanonicalJsonSelectorMatched,
                selectedRoot.RootId, clocked is null ? null : Project(clocked));
        }
        catch (JsonException ex) { throw new InvalidDataException("Malformed request envelope JSON.", ex); }
        catch (InvalidOperationException ex) { throw new InvalidDataException("Malformed request envelope value.", ex); }
        catch (KeyNotFoundException ex) { throw new InvalidDataException("Missing request envelope field.", ex); }
        catch (FormatException ex) { throw new InvalidDataException("Malformed request envelope payload.", ex); }
    }

    private static Clocked ReadClocked(ReadOnlySpan<byte> bytes)
    {
        var clocked = JsonSerializer.Deserialize<Clocked>(bytes, Wire)
            ?? throw new InvalidDataException("Missing clocked contract.");
        if (!bytes.SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(clocked, Wire)))
            throw new InvalidDataException("Clocked contract is not canonical.");
        var names = Controls(clocked.ModuleName, clocked.SemanticId, clocked.ClockPort, clocked.ResetPort,
            clocked.ResetBits, clocked.EnablePort);
        var ids = new HashSet<string>(StringComparer.Ordinal);
        if (clocked.Results is not { Length: >= 1 and <= 16 } ||
            clocked.Results.Any(r => r is null || !Identity(r.RootId, 128) || !ids.Add(r.RootId) ||
                !Name(r.StateParameter) || !names.Add(r.StateParameter) || !Name(r.OutputPort) || !names.Add(r.OutputPort)))
            throw new InvalidDataException("Clocked equation identity or port collision.");
        return clocked;
    }
    private static StudioCSharpHlsTransitionContractV1 Project(Clocked c) =>
        new(c.ModuleName, c.SemanticId, c.ClockPort, c.ResetPort, c.ResetBits, c.EnablePort,
            Array.AsReadOnly(c.Results), null, null, null, Array.Empty<StudioCSharpHlsPackedFieldV1>());

    private static StudioCSharpHlsTransitionContractV1 ReadPacked(byte[] bytes, Selector selector, Intent intent, JsonElement snapshot)
    {
        if (bytes.Length > 65536) throw new InvalidDataException("Packed contract exceeds 64 KiB.");
        var packed = JsonSerializer.Deserialize<Packed>(bytes, Wire) ?? throw new InvalidDataException("Missing packed contract.");
        bool objectState = packed.Schema == "circuitweave.packed-transition/v3";
        bool individual = objectState || packed.Schema == "circuitweave.packed-transition/v2";
        var names = Controls(packed.ModuleName, packed.SemanticId, packed.ClockPort, packed.ResetPort,
            packed.ResetBits, packed.EnablePort, individual);
        var s = packed.Selection;
        if ((!individual && packed.Schema != "circuitweave.packed-transition/v1") || s is null ||
            packed.ModuleName != intent.ModuleName || packed.SemanticId != intent.SemanticId ||
            s.StateRefKind != (objectState ? "None" : "Ref") || s.PackedWidth is < 1 or > 4096 ||
            s.ReceiverDomain != (objectState ? "NonNullSelectedPaths" : null) ||
            s.Fields is not { Length: >= 1 and <= 16 } || packed.OutputPorts is null ||
            (individual ? packed.RegisterControls?.Count != s.Fields.Length : packed.RegisterControls is not null) ||
            packed.OutputPorts.Count != s.Fields.Length || (uint)s.StateOrdinal >= (uint)selector.ParameterTypes.Length ||
            (selector.ReturnType == "System.Void" ? packed.ReturnPort is not null :
                !objectState || packed.ReturnPort is null || !Name(packed.ReturnPort) || !names.Add(packed.ReturnPort)) ||
            intent.ResultWidth != s.PackedWidth ||
            intent.Signedness != "unsigned" || intent.Overflow != "wrap" ||
            intent.LatencyCycles != 1 || intent.InitiationInterval != 1 ||
            !Identity(s.AssemblyName, 128) || !SafePath(s.SourcePath) || !Digest(s.SourceSha256))
            throw new InvalidDataException("Packed selector, intent or layout is invalid.");
        string[] types = (string[])selector.ParameterTypes.Clone();
        if (!objectState) types[s.StateOrdinal] += "@";
        string docId = "M:" + selector.MetadataType + "." + selector.Member + "(" + string.Join(",", types) + ")";
        if (!Identity(s.MethodDocumentationId, 2048) || s.MethodDocumentationId != docId)
            throw new InvalidDataException("Packed method documentation ID mismatch.");
        var fields = new List<StudioCSharpHlsPackedFieldV1>();
        var enables = new HashSet<string>(StringComparer.Ordinal) { packed.EnablePort };
        foreach (var field in s.Fields)
        {
            if (field?.FieldName is not { Length: > 0 and <= 128 } path || !path.Split('.').All(Name))
                throw new InvalidDataException("Invalid packed storage path.");
            string physical = path.Replace(".", "__", StringComparison.Ordinal);
            var control = packed.RegisterControls?.GetValueOrDefault(path);
            string? reset = individual ? control?.ResetBits : packed.ResetBits;
            if (control?.EnablePort is { } enable && (!Name(enable) || enables.Add(enable) && !names.Add(enable)))
                throw new InvalidDataException("Invalid packed register enable.");
            if (!Name(physical) || !names.Add(physical) ||
                reset is not { Length: >= 1 and <= 64 } || reset.Any(bit => bit is not ('0' or '1')) ||
                field.Width != reset.Length || field.LeastSignificantBit < 0 ||
                (long)field.LeastSignificantBit + field.Width > s.PackedWidth ||
                fields.Any(f => field.LeastSignificantBit < f.LeastSignificantBit + f.Width &&
                    f.LeastSignificantBit < field.LeastSignificantBit + field.Width) ||
                !packed.OutputPorts.TryGetValue(field.FieldName, out string? output) || !Name(output) || !names.Add(output))
                throw new InvalidDataException("Packed field range or output identity is invalid.");
            fields.Add(new(field.FieldName, field.LeastSignificantBit, field.Width, output)
                { ResetBits = reset, EnablePort = control?.EnablePort ?? packed.EnablePort });
        }
        MatchSource(snapshot, s.AssemblyName, s.SourcePath, s.SourceSha256);
        return new(packed.ModuleName, packed.SemanticId, packed.ClockPort, packed.ResetPort, packed.ResetBits ?? string.Empty,
            packed.EnablePort, Array.Empty<StudioCSharpHlsTransitionEquationV1>(), docId, s.StateOrdinal, s.PackedWidth, fields.AsReadOnly())
            { PackedSchema = packed.Schema, ReceiverDomain = s.ReceiverDomain, ReturnPort = packed.ReturnPort };
    }

    private static void MatchSource(JsonElement snapshot, string assembly, string path, string sourceSha256)
    {
        int matches = 0, nodes = 0;
        void Visit(JsonElement node, int depth, string prefix)
        {
            if (depth > 6 || ++nodes > 65) throw new InvalidDataException("Selected source graph outside bounds.");
            if (Text(node, "assemblyName") == assembly)
                foreach (JsonElement source in node.GetProperty("sources").EnumerateArray())
                    if (prefix + Text(source, "path") == path)
                    {
                        if (++matches != 1 || Text(source, "sha256") != sourceSha256)
                            throw new InvalidDataException("Ambiguous or mismatched selected source pin.");
                        string encoded = Text(source, "base64");
                        if (encoded.Length > 2_800_000) throw new InvalidDataException("Selected source exceeds byte bound.");
                        byte[] raw = Convert.FromBase64String(encoded);
                        if (raw.Length is < 1 or > 2 * 1024 * 1024 || Sha(raw) != sourceSha256)
                            throw new InvalidDataException("Selected source original byte hash mismatch.");
                    }
            if (node.TryGetProperty("projectReferences", out var children))
                foreach (JsonElement child in children.EnumerateArray())
                    Visit(child, depth + 1, "project/" + Text(child, "projectId") + "/");
        }
        Visit(snapshot, 0, "");
        if (matches != 1) throw new InvalidDataException("Selected source owner not found.");
    }
    private static HashSet<string> Controls(string module, string semantic, string clock, string reset, string? bits, string enable,
        bool individual = false)
    {
        if (!Name(module) || !SemanticId(semantic) || !Name(clock) || !Name(reset) || !Name(enable) ||
            (individual ? bits is not null : bits is not { Length: >= 1 and <= 64 } || bits.Any(c => c is not ('0' or '1'))))
            throw new InvalidDataException("Transition control or reset identity invalid.");
        var names = new HashSet<string>(new[] { clock, reset, enable }, StringComparer.Ordinal);
        if (names.Count != 3) throw new InvalidDataException("Transition control ports collide.");
        return names;
    }
    private static bool ValidRoot(CompanionRoot r) => Identity(r.RootId, 128) && Identity(r.AssemblyName, 128) &&
        SafePath(r.SourcePath) && Digest(r.SourceSha256) && r.DeclarationStart >= 0 &&
        r.DeclarationLength is >= 1 and <= 4 * 1024 * 1024 && Identity(r.MetadataType, 512) &&
        Identity(r.Member, 128) && r.MemberKind == "method" && r.GenericArity == 0 &&
        r.ParameterTypes is { Length: <= 16 } && r.ParameterTypes.All(p => Identity(p, 512)) &&
        Identity(r.ReturnType, 512) && Name(r.ModuleName) && SemanticId(r.SemanticId) &&
        r.ResultWidth is 1 or 8 or 16 or 32 or 64 && r.Signedness is "signed" or "unsigned" &&
        r.Overflow == "wrap" && r.LatencyCycles == 0 && r.InitiationInterval == 1;
    private static T Decode<T>(JsonElement e) where T : class =>
        e.Deserialize<T>(Wire) ?? throw new InvalidDataException("Missing typed request field.");
    private static string Text(JsonElement e, string key) =>
        e.GetProperty(key).GetString() ?? throw new InvalidDataException("Null request field: " + key);
    private static bool Identity(string? s, int max) => !string.IsNullOrWhiteSpace(s) && s.Length <= max && !s.Any(char.IsControl);
    private static bool Name(string? s) => s is { Length: > 0 and <= 128 } &&
        (char.IsAsciiLetter(s[0]) || s[0] == '_') && s.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');
    private static bool SemanticId(string? s) => s is { Length: > 0 and <= 128 } &&
        s.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.');
    private static bool SafePath(string? s) => Identity(s, 4096) && !s!.StartsWith('/') &&
        !s.Contains('\\') && !s.Contains(':') && s.Split('/').All(p => p is not ("" or "." or ".."));
    private static bool Digest(string? s) => s is { Length: 64 } && s.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
    private static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    private sealed record Selector(string MetadataType, string Member, string[] ParameterTypes, string ReturnType, int GenericArity = 0);
    private sealed record Intent(string ModuleName, string SemanticId, int ResultWidth, string Signedness,
        string Overflow = "wrap", int LatencyCycles = 0, int InitiationInterval = 1);
    private sealed record Clocked(string ModuleName, string SemanticId, string ClockPort, string ResetPort,
        string ResetBits, string EnablePort, StudioCSharpHlsTransitionEquationV1[] Results);
    private sealed record Packed(string Schema, string ModuleName, string SemanticId, string ClockPort, string ResetPort,
        string? ResetBits, string EnablePort, Selection Selection, Dictionary<string, string> OutputPorts,
        Dictionary<string, RegisterControl>? RegisterControls = null, string? ReturnPort = null);
    private sealed record RegisterControl(string ResetBits, string? EnablePort = null);
    private sealed record Selection(string AssemblyName, string SourcePath, string SourceSha256, string MethodDocumentationId,
        int StateOrdinal, string StateRefKind, int PackedWidth, Slice[] Fields, string? ReceiverDomain = null);
    private sealed record Slice(string FieldName, int LeastSignificantBit, int Width);
    private sealed record Companions(string SchemaVersion, string ProfileId, string SnapshotSha256, CompanionRoot[] Roots);
    private sealed record CompanionRoot(string RootId, string AssemblyName, string SourcePath, string SourceSha256,
        int DeclarationStart, int DeclarationLength, string MetadataType, string Member, string MemberKind, int GenericArity,
        string[] ParameterTypes, string ReturnType, string ModuleName, string SemanticId, int ResultWidth, string Signedness,
        string Overflow, int LatencyCycles, int InitiationInterval);
}
