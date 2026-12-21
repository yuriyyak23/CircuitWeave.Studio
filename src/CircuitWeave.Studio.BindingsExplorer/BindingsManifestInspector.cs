using System.Security.Cryptography;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Text.Json;

namespace CircuitWeave.Studio.BindingsExplorer;

/// <summary>
/// Bounded, fail-closed read-only adapter for producer hwbindings/v0.2 and
/// hwbindings.lock/v0.1 (pinned to CircuitWeave 4119439c).
/// Replays the producer's authoring canonicalization; does NOT resolve C#,
/// verify source closures, trust author-declared "verified", or qualify RTL.
/// </summary>
public static class BindingsManifestInspector
{
    public const string ManifestVersion = "hwbindings/v0.2";
    public const string LockVersion = "hwbindings.lock/v0.1";
    public const int MaxJsonBytes = 4 * 1024 * 1024;
    private const int MaxEntries = 4096;
    private static readonly JsonDocumentOptions DocumentOptions = new()
    {
        AllowTrailingCommas = false,
        CommentHandling = JsonCommentHandling.Disallow,
        MaxDepth = 64
    };

    public static BindingsInspection Inspect(
        string manifestJson, string? lockJson,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        BindingsManifestDocument manifest = ParseManifest(manifestJson, cancellationToken);
        List<string> diagnostics = new List<string>
        {
            "Authoring manifest only: attribute metadata and resolver owner were not published.",
            "NOT RUN / UNQUALIFIED: digest matching and producer status are NOT independently verified hardware evidence."
        };

        if (lockJson is null)
        {
            diagnostics.Add("No hwbindings.lock/v0.1 artifact supplied; all lock entries are missing.");
            return new BindingsInspection(BindingsInspectionAvailability.Degraded, manifest.Entries,
                manifest.ManifestDigest, manifest.ToolchainDigest, null, null, diagnostics)
            {
                CanonicalManifest = manifest.CanonicalJson, ManifestContentSha256 = Sha256(manifestJson)
            };
        }

        BindingsLockDocument bindingLock = ParseLock(lockJson, cancellationToken);
        bool globalStale =
            bindingLock.ManifestDigest != manifest.ManifestDigest ||
            bindingLock.ToolchainDigest != manifest.ToolchainDigest;
        if (bindingLock.ManifestDigest != manifest.ManifestDigest)
            diagnostics.Add("STALE LOCK: manifest canonical SHA-256 does not match.");
        if (bindingLock.ToolchainDigest != manifest.ToolchainDigest)
            diagnostics.Add("STALE LOCK: pinned toolchain digest does not match.");

        bool degraded = globalStale;
        List<BindingInspectorEntry> rows = new List<BindingInspectorEntry>(manifest.Entries.Count);
        HashSet<string> manifestIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (BindingInspectorEntry entry in manifest.Entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            manifestIds.Add(entry.BindingId);
            if (!bindingLock.Bindings.TryGetValue(entry.BindingId, out BindingLockDetails? locked))
            {
                degraded = true;
                diagnostics.Add("MISSING LOCK ENTRY: " + entry.BindingId);
                rows.Add(entry);
                continue;
            }

            bool stale = globalStale ||
                locked.DeclaredStatus != entry.DeclaredManifestStatus ||
                locked.ImplementationDigest != entry.ImplementationDigest ||
                (entry.Source.SymbolDigest is not null &&
                    locked.SourceSymbolDigest != entry.Source.SymbolDigest);
            // The producer lock writer requires all three authoring pins before
            // it can lock an independently admitted source. An unpinned manifest
            // is inspectable, but an arbitrary sourceSymbolDigest must never be
            // presented as a successful equality check.
            bool uncheckable = entry.Source.Assembly is null ||
                entry.Source.SourceDigest is null || entry.Source.SymbolDigest is null;
            if (stale)
            {
                degraded = true;
                diagnostics.Add("STALE LOCK ENTRY: " + entry.BindingId);
            }
            else if (uncheckable)
            {
                degraded = true;
                diagnostics.Add("UNCHECKABLE LOCK SOURCE: " + entry.BindingId +
                    " (manifest lacks assembly/sourceDigest/symbolDigest pins).");
            }
            rows.Add(entry with
            {
                Lock = locked,
                LockMatch = stale ? BindingLockMatch.Stale :
                    uncheckable ? BindingLockMatch.Uncheckable : BindingLockMatch.ManifestMatched
            });
        }

        foreach (string? extra in bindingLock.Bindings.Keys.Order(StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!manifestIds.Contains(extra))
            {
                degraded = true;
                diagnostics.Add("ORPHAN LOCK ENTRY: " + extra);
            }
        }

        diagnostics.Add("Source closure, semantic contract and target digests are display-only: " +
                        "they cannot be recomputed from a v0.2 authoring manifest.");
        return new(degraded ? BindingsInspectionAvailability.Degraded :
                BindingsInspectionAvailability.Available, rows,
            manifest.ManifestDigest, manifest.ToolchainDigest, bindingLock.TargetDigest,
            bindingLock.SourceClosureDigest, diagnostics)
        {
            CanonicalManifest = manifest.CanonicalJson, ManifestContentSha256 = Sha256(manifestJson),
            LockContentSha256 = Sha256(lockJson),
            LockDocument = bindingLock
        };
    }

    public static BindingsManifestDocument ParseManifest(
        string json, CancellationToken cancellationToken = default)
    {
        using JsonDocument document = ParseJson(json);
        JsonElement root = document.RootElement;
        CheckObject(root, "$", ["schemaVersion", "generatorTargetFramework", "toolchain", "bindings"]);
        if (Text(root, "schemaVersion") != ManifestVersion)
            Refuse(BindingsInspectorCodes.InvalidSchema, "Unsupported hwbindings manifest version.");
        if (Text(root, "generatorTargetFramework") != "net11.0")
            Refuse(BindingsInspectorCodes.InvalidSchema, "Unsupported generatorTargetFramework.");
        string framework = Text(root, "generatorTargetFramework");

        JsonElement tool = root.GetProperty("toolchain");
        CheckObject(tool, "$.toolchain",
            ["sdkPin", "languageVersion", "hardwareLanguageProfile", "backend"]);

        JsonElement bindings = Array(root, "bindings", 1, MaxEntries);
        List<BindingInspectorEntry> entries = new List<BindingInspectorEntry>(bindings.GetArrayLength());
        HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
        Dictionary<string, BindingSourceIdentity> selectors = new Dictionary<string, BindingSourceIdentity>(StringComparer.Ordinal);
        foreach ((JsonElement item, int index) in bindings.EnumerateArray().Select((item, i) => (item, i)))
        {
            cancellationToken.ThrowIfCancellationRequested();
            string location = "$.bindings[" + index + "]";
            CheckObject(item, location,
                ["bindingId", "revision", "status", "source", "hardware",
                 "implementation", "policy", "evidence"], ["blockReason"]);
            string id = Text(item, "bindingId");
            if (!ids.Add(id))
                Refuse(BindingsInspectorCodes.DuplicateBinding, "Repeated bindingId: " + id);
            int revision = Number(item, "revision", 1);
            string status = Choice(Text(item, "status"), "proposed", "blocked", "verified");
            string? blockReason = OptionalText(item, "blockReason");
            if (status == "blocked" && blockReason is null)
                Refuse(BindingsInspectorCodes.InvalidData, id + ": blocked requires blockReason.");

            JsonElement s = item.GetProperty("source");
            CheckObject(s, location + ".source",
                ["repository", "commit", "path", "type", "member", "memberKind",
                 "parameterTypes", "returnType", "genericArity"],
                ["assembly", "sourceDigest", "symbolDigest"]);
            string commit = Hex(Text(s, "commit"), 40);
            string relativePath = RepositoryPath(Text(s, "path"));
            string[] parameterTypes = Strings(Array(s, "parameterTypes", 0, 128));
            BindingSourceIdentity source = new BindingSourceIdentity(
                Text(s, "repository"), commit, relativePath, OptionalText(s, "assembly"),
                Text(s, "type"), Text(s, "member"),
                Choice(Text(s, "memberKind"), "type", "field", "method"),
                parameterTypes, Text(s, "returnType"), Number(s, "genericArity", 0),
                OptionalHex(s, "sourceDigest"), OptionalHex(s, "symbolDigest"));

            // The selector omits owner, so a single method signature cannot silently
            // acquire a different repository, commit, path or assembly in this snapshot.
            // ParameterTypes/generic arity are included: overloads remain distinct.
            string selector = JsonSerializer.Serialize(new
            {
                source.DeclaringType, source.Member, source.MemberKind,
                source.ParameterTypes, source.ReturnType, source.GenericArity
            });
            if (selectors.TryGetValue(selector, out BindingSourceIdentity? previous))
            {
                // Multiple distinct binding IDs may nominate the *same* owned
                // source symbol (e.g. different target policies). The producer
                // forbids duplicate bindingId, not duplicate source selectors.
                // Reject only conflicting identity/ownership for an identical selector.
                if (previous.Repository != source.Repository ||
                    previous.Commit != source.Commit ||
                    previous.RelativePath != source.RelativePath ||
                    previous.Assembly != source.Assembly ||
                    previous.SourceDigest != source.SourceDigest ||
                    previous.SymbolDigest != source.SymbolDigest)
                    Refuse(BindingsInspectorCodes.ConflictingSourceOwner,
                        "Conflicting exact symbol ownership/pins: " + source.ExactSymbol);
            }
            else
                selectors.Add(selector, source);

            JsonElement h = item.GetProperty("hardware");
            CheckObject(h, location + ".hardware",
                ["moduleName", "kind", "semanticId"],
                ["resultWidth", "signedness", "overflow", "latencyCycles",
                 "initiationInterval", "clock", "reset"]);
            BindingHardwareIntent hardware = new BindingHardwareIntent(
                Text(h, "moduleName"),
                Choice(Text(h, "kind"), "combinational", "clocked", "memory", "externalIp"),
                Text(h, "semanticId"), OptionalNumber(h, "resultWidth", 1),
                OptionalChoice(h, "signedness", "unsigned", "signed", "mixed"),
                OptionalChoice(h, "overflow", "wrap", "checked", "saturate"),
                OptionalNumber(h, "latencyCycles", 0),
                OptionalNumber(h, "initiationInterval", 1),
                OptionalText(h, "clock"), OptionalText(h, "reset"));

            JsonElement i = item.GetProperty("implementation");
            CheckObject(i, location + ".implementation", ["kind"],
                ["componentType", "providerId", "providerVersion", "moduleTop"]);
            BindingImplementationIntent implementation = new BindingImplementationIntent(
                Choice(Text(i, "kind"), "extracted", "component", "externalIp"),
                OptionalText(i, "componentType"), OptionalText(i, "providerId"),
                OptionalText(i, "providerVersion"), OptionalText(i, "moduleTop"));

            JsonElement p = item.GetProperty("policy");
            CheckObject(p, location + ".policy",
                ["languageProfile", "target", "requiredLadder"]);
            string[] ladder = Strings(Array(p, "requiredLadder", 1, 128));
            if (ladder.Distinct(StringComparer.Ordinal).Count() != ladder.Length)
                Refuse(BindingsInspectorCodes.InvalidData, "Duplicate policy ladder level.");
            BindingPolicyIntent policy = new BindingPolicyIntent(
                Text(p, "languageProfile"), Text(p, "target"), ladder);

            JsonElement evidences = Array(item, "evidence", 0, 1024);
            HashSet<string> evidenceIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (JsonElement evidence in evidences.EnumerateArray())
            {
                CheckObject(evidence, location + ".evidence",
                    ["evidenceId", "digest", "level"]);
                string evidenceId = Text(evidence, "evidenceId");
                if (!evidenceIds.Add(evidenceId))
                    Refuse(BindingsInspectorCodes.InvalidData,
                        location + ": duplicate evidenceId " + evidenceId);
                _ = Hex(Text(evidence, "digest"), 64);
                _ = Text(evidence, "level");
            }
            if (status == "verified" && evidences.GetArrayLength() == 0)
                Refuse(BindingsInspectorCodes.InvalidData,
                    "Producer authoring schema requires evidence references for verified status.");
            entries.Add(new BindingInspectorEntry(
                id, revision, status, blockReason, source, hardware, implementation,
                policy, evidences.GetArrayLength(), HashDomain("implementation", i),
                BindingLockMatch.Missing, null));
        }
        string canonical = Canonical(root, sortBindings: true);
        JsonElement toolchainCanonical = JsonSerializer.SerializeToElement(new
        {
            GeneratorTargetFramework = framework,
            SdkPin = Text(tool, "sdkPin"),
            LanguageVersion = Text(tool, "languageVersion"),
            HardwareLanguageProfile = Text(tool, "hardwareLanguageProfile"),
            Backend = Text(tool, "backend")
        }, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        return new(
            canonical, Sha256(canonical), HashDomain("toolchain", toolchainCanonical),
            framework, Text(tool, "sdkPin"), Text(tool, "languageVersion"),
            Text(tool, "hardwareLanguageProfile"), Text(tool, "backend"),
            entries.OrderBy(x => x.BindingId, StringComparer.Ordinal).ToArray());
    }

    public static BindingsLockDocument ParseLock(
        string json, CancellationToken cancellationToken = default)
    {
        using JsonDocument document = ParseJson(json);
        JsonElement root = document.RootElement;
        CheckObject(root, "$",
            ["schemaVersion", "manifestDigest", "sourceClosureDigest",
             "toolchainDigest", "targetDigest", "bindings"]);
        if (Text(root, "schemaVersion") != LockVersion)
            Refuse(BindingsInspectorCodes.InvalidSchema, "Unsupported hwbindings lock version.");
        string manifestDigest = Hex(Text(root, "manifestDigest"), 64);
        string closureDigest = Hex(Text(root, "sourceClosureDigest"), 64);
        string toolchainDigest = Hex(Text(root, "toolchainDigest"), 64);
        string targetDigest = Hex(Text(root, "targetDigest"), 64);
        JsonElement bindings = Array(root, "bindings", 1, MaxEntries);
        Dictionary<string, BindingLockDetails> map = new Dictionary<string, BindingLockDetails>(StringComparer.Ordinal);
        foreach (JsonElement entry in bindings.EnumerateArray())
        {
            cancellationToken.ThrowIfCancellationRequested();
            CheckObject(entry, "$.bindings[]",
                ["bindingId", "sourceSymbolDigest", "semanticContractDigest",
                 "implementationDigest", "status"]);
            string id = Text(entry, "bindingId");
            if (!map.TryAdd(id, new BindingLockDetails(
                Hex(Text(entry, "sourceSymbolDigest"), 64),
                Hex(Text(entry, "semanticContractDigest"), 64),
                Hex(Text(entry, "implementationDigest"), 64),
                Choice(Text(entry, "status"), "proposed", "blocked", "verified"))))
                Refuse(BindingsInspectorCodes.DuplicateBinding, "Repeated lock bindingId: " + id);
        }
        return new(manifestDigest, closureDigest, toolchainDigest, targetDigest, map);
    }

    private static JsonDocument ParseJson(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        if (Encoding.UTF8.GetByteCount(json) > MaxJsonBytes)
            Refuse(BindingsInspectorCodes.TooLarge, "JSON exceeds 4 MiB.");
        try { return JsonDocument.Parse(json, DocumentOptions); }
        catch (JsonException ex)
        {
            throw new BindingsInspectorException(BindingsInspectorCodes.InvalidData,
                "Malformed JSON: " + ex.Message);
        }
    }

    private static void CheckObject(
        JsonElement obj, string path, string[] required, string[]? optional = null)
    {
        if (obj.ValueKind != JsonValueKind.Object)
            Refuse(BindingsInspectorCodes.InvalidData, path + " must be object.");
        HashSet<string> found = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonProperty prop in obj.EnumerateObject())
        {
            if (!found.Add(prop.Name))
                Refuse(BindingsInspectorCodes.InvalidData, path + ": duplicate JSON property " + prop.Name);
            if (!required.Contains(prop.Name, StringComparer.Ordinal) &&
                !(optional?.Contains(prop.Name, StringComparer.Ordinal) ?? false))
                Refuse(BindingsInspectorCodes.InvalidSchema, path + ": unknown field " + prop.Name);
        }
        foreach (string name in required)
            if (!found.Contains(name))
                Refuse(BindingsInspectorCodes.InvalidData, path + ": missing " + name);
    }

    private static JsonElement Array(JsonElement parent, string name, int min, int max)
    {
        JsonElement value = parent.GetProperty(name);
        if (value.ValueKind != JsonValueKind.Array ||
            value.GetArrayLength() < min || value.GetArrayLength() > max)
            Refuse(BindingsInspectorCodes.InvalidData, name + ": invalid list size.");
        return value;
    }

    private static string[] Strings(JsonElement array)
    {
        List<string> list = new List<string>();
        foreach (JsonElement item in array.EnumerateArray())
            list.Add(CheckedText(item));
        return list.ToArray();
    }

    private static string Text(JsonElement parent, string name) =>
        CheckedText(parent.GetProperty(name));

    private static string CheckedText(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.String)
            Refuse(BindingsInspectorCodes.InvalidData, "Expected a nonempty JSON string.");
        string? result = value.GetString();
        if (string.IsNullOrWhiteSpace(result) ||
            result.Length > 8192 ||
            !result.IsNormalized(NormalizationForm.FormC))
            Refuse(BindingsInspectorCodes.InvalidData, "Invalid, oversized or non-NFC string.");
        return result;
    }

    private static string? OptionalText(JsonElement parent, string name) =>
        parent.TryGetProperty(name, out JsonElement element) ? CheckedText(element) : null;

    private static string Hex(string candidate, int length)
    {
        if (candidate.Length != length ||
            candidate.Any(x => x is not (>= '0' and <= '9' or >= 'a' and <= 'f')))
            Refuse(BindingsInspectorCodes.InvalidDigest,
                "Expected lowercase " + length + "-character hex digest.");
        return candidate;
    }

    private static string? OptionalHex(JsonElement parent, string name) =>
        parent.TryGetProperty(name, out JsonElement element) ? Hex(CheckedText(element), 64) : null;

    private static string RepositoryPath(string path)
    {
        if (path.StartsWith('/') || path.Contains('\\') || path.Contains(':') ||
            path.Contains('\0') ||
            path.Split('/').Any(x => x is "" or "." or ".."))
            Refuse(BindingsInspectorCodes.InvalidPath, "Source path must be relative and normalized.");
        return path;
    }

    private static int Number(JsonElement parent, string name, int minimum)
    {
        JsonElement value = parent.GetProperty(name);
        int result = 0;
        if (value.ValueKind != JsonValueKind.Number ||
            !value.TryGetInt32(out result) || result < minimum)
            Refuse(BindingsInspectorCodes.InvalidData, name + ": invalid integer.");
        return result;
    }

    private static int? OptionalNumber(JsonElement parent, string name, int min) =>
        parent.TryGetProperty(name, out _) ? Number(parent, name, min) : null;

    private static string Choice(string value, params string[] choices)
    {
        if (!choices.Contains(value, StringComparer.Ordinal))
            Refuse(BindingsInspectorCodes.InvalidData, "Unsupported enum value: " + value);
        return value;
    }

    private static string? OptionalChoice(JsonElement parent, string name, params string[] choices) =>
        parent.TryGetProperty(name, out _) ? Choice(Text(parent, name), choices) : null;

    // Mirrors HardwareManifestCodec.WriteCanonical: object keys ordinally sorted,
    // only an array named "bindings" sorted by bindingId, numeric fields int32.
    private static string Canonical(JsonElement value, bool sortBindings)
    {
        using MemoryStream stream = new MemoryStream();
        using (Utf8JsonWriter writer = new Utf8JsonWriter(stream))
            WriteCanonical(writer, value, "", sortBindings);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void WriteCanonical(
        Utf8JsonWriter writer, JsonElement value, string property, bool sortBindings)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (JsonProperty field in value.EnumerateObject().OrderBy(p => p.Name, StringComparer.Ordinal))
                {
                    writer.WritePropertyName(field.Name);
                    WriteCanonical(writer, field.Value, field.Name, sortBindings);
                }
                writer.WriteEndObject();
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                JsonElement[] items = value.EnumerateArray().ToArray();
                if (sortBindings && property == "bindings")
                    items = items.OrderBy(e => e.GetProperty("bindingId").GetString(),
                        StringComparer.Ordinal).ToArray();
                foreach (JsonElement item in items)
                    WriteCanonical(writer, item, "", sortBindings);
                writer.WriteEndArray();
                break;
            case JsonValueKind.String: writer.WriteStringValue(value.GetString()); break;
            case JsonValueKind.Number: writer.WriteNumberValue(value.GetInt32()); break;
            case JsonValueKind.True: writer.WriteBooleanValue(true); break;
            case JsonValueKind.False: writer.WriteBooleanValue(false); break;
            default:
                Refuse(BindingsInspectorCodes.InvalidData, "Null or unsupported value.");
                break;
        }
    }

    private static string HashDomain(string domain, JsonElement element) =>
        Sha256("CircuitWeave/" + domain + "/v1\n" + Canonical(element, sortBindings: false));

    private static string Sha256(string text) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();

    [DoesNotReturn]
    private static void Refuse(string code, string explanation) =>
        throw new BindingsInspectorException(code, explanation);
}
