using System.Text.Json;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Integration;

/// <summary>Bounded request-scope summary for the one-use Core producer approval UI.</summary>
public static class StudioCSharpHlsRequestCaptureScope
{
    public const int MaximumRequestBytes = 384 * 1024 * 1024;
    // The legacy scope reader stops at v16. Frozen host previews additionally
    // require incoming-edge validation for v17. Neither reader grants execution.
    internal static int RequestVersion(string schema)
    {
        const string prefix = "circuitweave.csharp-hls-request/v";
        if (!schema.StartsWith(prefix, StringComparison.Ordinal) ||
            !int.TryParse(schema.AsSpan(prefix.Length), System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out int version) ||
            version is < 2 or > 17 || schema != prefix + version.ToString(System.Globalization.CultureInfo.InvariantCulture))
            throw new InvalidDataException("Unsupported C# HLS request schema.");
        return version;
    }

    private const int MaximumRows = 1_000_000;

    public static string Describe(ReadOnlyMemory<byte> requestBytes) => Describe(requestBytes, false);

    public static string DescribeApproval(ReadOnlyMemory<byte> requestBytes) => Describe(requestBytes, true);

    private static string Describe(ReadOnlyMemory<byte> requestBytes, bool approval)
    {
        if (requestBytes.Length is < 1 or > MaximumRequestBytes)
            throw new InvalidDataException("Core request is empty or exceeds the capture-scope reader bound.");

        using JsonDocument document = JsonDocument.Parse(requestBytes,
            new JsonDocumentOptions { MaxDepth = 32, AllowDuplicateProperties = false, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
        JsonElement root = document.RootElement;
        string scope = DescribeScope(root, approval);
        if (!approval) return scope;

        JsonElement intent = RequiredObject(root, "intent", "Core request");
        JsonElement companion = RequiredObject(root, "companion", "Core request");
        JsonElement snapshot = RequiredObject(root, "snapshot", "Core request");
        static string Field(JsonElement owner, string name) => RequiredString(owner, name, "Core request");
        return $"Frozen Core request · {Field(root, "schemaVersion")} · {Field(root, "profileId")} · {Field(root, "configuration")}\n" +
            $"{scope}\nTarget framework · {Field(snapshot, "targetFramework")}\nSource root · {Field(snapshot, "sourceRoot")}\n" +
            $"Requested component · {DescribeComponent(root)} · module {Field(intent, "moduleName")}\n" +
            $"Semantic ID · {Field(intent, "semanticId")}\nCompanion SHA-256 · {Field(companion, "sha256")}";
    }

    public static string DescribeComponent(JsonElement root)
    {
        JsonElement selector = RequiredObject(root, "root", "Core request");
        if (!selector.TryGetProperty("parameterTypes", out JsonElement parameters) ||
            parameters.ValueKind != JsonValueKind.Array || parameters.GetArrayLength() > 16 ||
            selector.TryGetProperty("genericArity", out JsonElement arity) &&
                (arity.ValueKind != JsonValueKind.Number || !arity.TryGetInt32(out int count) || count != 0))
            throw new InvalidDataException("A non-generic Core component with at most 16 parameters is required.");
        static string Name(JsonElement value, int limit) =>
            value.ValueKind == JsonValueKind.String && value.GetString() is { } name &&
            !string.IsNullOrWhiteSpace(name) && name.Length <= limit && !name.Any(char.IsControl)
                ? name : throw new InvalidDataException("Invalid Core component signature.");
        string Part(string field, int limit) =>
            Name(selector.TryGetProperty(field, out JsonElement value) ? value : default, limit);
        string arguments = string.Join(", ", parameters.EnumerateArray().Select(value => Name(value, 256)));
        return $"{Part("metadataType", 512)}.{Part("member", 512)}({arguments}) → {Part("returnType", 256)}";
    }

    private static string DescribeScope(JsonElement root, bool approval)
    {
        RequireObject(root, "Core request");
        RequireUniqueProperties(root, "Core request");
        string schema = RequiredString(root, "schemaVersion", "Core request");
        int version = RequestVersion(schema);
        if (version > 16 && !approval)
            throw new InvalidDataException("Request v17 requires incoming project-edge admission. The current capture approval route supports v2–v16 only.");
        // Core assigns incoming global additions to v17 only, including field presence with null.
        // Do not summarize an older request as if its unsupported compilation context were captured.
        if (version != 17 && ContainsIncomingGlobalProperties(root))
            throw new InvalidDataException("Incoming ProjectReference globalPropertiesToAdd requires request v17.");
        string captureIdentity = "";
        if (version >= 10)
        {
            if (!root.TryGetProperty("captureSha256", out JsonElement captureShaValue) ||
                captureShaValue.ValueKind != JsonValueKind.String || captureShaValue.GetString() is not { Length: 64 } captureSha ||
                !captureSha.All(Uri.IsHexDigit))
                throw new InvalidDataException("Core request v10+ is missing its exact capture SHA-256 identity.");
            captureIdentity = " · capture " + captureSha.ToLowerInvariant();
        }

        JsonElement snapshot = RequiredObject(root, "snapshot", "Core request");
        RequireUniqueProperties(snapshot, "Core request snapshot");
        if (version == 17)
        {
            IReadOnlyList<CSharpHlsIncomingProjectEdgeV1> edges = CSharpHlsIncomingGlobalPropertiesReaderV1.Read(root, requireNonemptyEdge: false);
            ValidateIncomingVersionSnapshot(root, snapshot);
            captureIdentity += $" · {edges.Count} incoming edges · {edges.Sum(edge => edge.Properties.Count)} global additions";
        }
        else ValidateLegacySnapshot(root, snapshot, version);
        return DescribeCoverage(snapshot, captureIdentity);
    }

    private static void ValidateLegacySnapshot(JsonElement root, JsonElement snapshot, int version)
    {
        if (version >= 12)
            ValidateLanguageVersions(snapshot, depth: 0);
        else if (ContainsLanguageVersion(snapshot, depth: 0))
            throw new InvalidDataException("Project languageVersion is supported only by request v12.");
        if (version >= 13)
            ValidateProjectOutputTypes(snapshot, depth: 0);
        else if (ContainsProjectOutputType(snapshot, depth: 0))
            throw new InvalidDataException("Project outputType is supported only by request v13 or later.");
        if (version is 14 or 15 or 16)
        {
            // v14 identifies a NuGet-effect capture; v15/v16 identify later graph features instead.
            CSharpHlsNuGetBuildEffectProfileReaderV1.ValidateTree(snapshot, requireAtLeastOne: version == 14);
            RequireProfileLocation(root, snapshot, "nuGetBuildEffects", generatorInputs: true);
        }
        else if (CSharpHlsNuGetBuildEffectProfileReaderV1.HasProfile(snapshot) ||
            CountProfileFields(root, "nuGetBuildEffects") != 0)
            throw new InvalidDataException("NuGet build-effect profiles are supported only by request v14 or later.");
        if (version == 16)
        {
            // Profile is required per netstandard2.0 node, not for unrelated .NET nodes.
            CSharpHlsFrameworkReferenceProfileReaderV1.ValidateTree(snapshot, requireAtLeastOne: false);
            RequireProfileLocation(root, snapshot, "frameworkReferenceProfile", generatorInputs: false);
        }
        else if (CSharpHlsFrameworkReferenceProfileReaderV1.HasProfileTree(snapshot) ||
            CountProfileFields(root, "frameworkReferenceProfile") != 0)
            throw new InvalidDataException("Framework-reference profiles are supported only by request v16.");
        if (version >= 15)
        {
            if (!snapshot.TryGetProperty("projectReferences", out JsonElement children) ||
                children.ValueKind != JsonValueKind.Array || children.GetArrayLength() is < 1 or > 64)
                throw new InvalidDataException("Request v15+ requires a non-empty bounded ProjectReference graph.");
            ValidateProjectNodeTfmsAndEdges(snapshot, root: true, depth: 0);
        }
        else if (ContainsProjectNodeTfmsOrEdges(snapshot, depth: 0))
            throw new InvalidDataException("Per-node targetFramework and globalPropertiesToRemove require request v15.");
        else
            ValidateLegacyProjectNodeTfms(snapshot, RequiredString(snapshot, "targetFramework", "Core request snapshot"), 0);
    }

    private static string DescribeCoverage(JsonElement snapshot, string captureIdentity)
    {
        string coverage = RequiredString(snapshot, "coverage", "Core request snapshot");
        int sourceFiles = CountArrayRecursively(snapshot, "sources", depth: 0);
        int metadataReferences = CountArrayRecursively(snapshot, "metadataReferences", depth: 0);
        int projectNodes = CountProjectNodes(snapshot, depth: 0);

        if (coverage == "ProjectEvaluated")
        {
            string compileItemMode = RequiredString(snapshot, "compileItemMode", "ProjectEvaluated snapshot");
            if (compileItemMode is not ("ExplicitIncludes" or "SdkDefaults"))
                throw new InvalidDataException("ProjectEvaluated request has an unsupported Compile item mode.");
            return "Capture scope: ProjectEvaluated · " + compileItemMode + " · " +
                projectNodes.ToString(System.Globalization.CultureInfo.InvariantCulture) + " project node(s) · " +
                sourceFiles.ToString(System.Globalization.CultureInfo.InvariantCulture) + " source file(s) · " +
                metadataReferences.ToString(System.Globalization.CultureInfo.InvariantCulture) +
                " metadata reference(s)" + captureIdentity + ". Core's bounded SDK evaluation profile; this is not an unrestricted full .NET build.";
        }

        if (coverage == "ExplicitFilesOnly")
        {
            if (snapshot.TryGetProperty("compileItemMode", out JsonElement mode) && mode.ValueKind != JsonValueKind.Null)
                throw new InvalidDataException("ExplicitFilesOnly request must not claim an evaluated Compile item mode.");
            return "Capture scope: ExplicitFilesOnly · " +
                sourceFiles.ToString(System.Globalization.CultureInfo.InvariantCulture) +
                " explicitly listed source file(s)" + captureIdentity + ". SDK project evaluation and ProjectReference closure are not captured.";
        }

        throw new InvalidDataException("Core request capture coverage is unsupported.");
    }

    // New-version diagnostic readers share the existing inherited profile checks.
    // Describe() above remains the legacy execution/approval summary and refuses v17.
    internal static void ValidateIncomingVersionSnapshot(JsonElement envelope, JsonElement snapshot)
    {
        ValidateLanguageVersions(snapshot, depth: 0);
        ValidateProjectOutputTypes(snapshot, depth: 0);
        CSharpHlsNuGetBuildEffectProfileReaderV1.ValidateTree(snapshot, requireAtLeastOne: false,
            allowNullGeneratorInputs: true);
        RequireProfileLocation(envelope, snapshot, "nuGetBuildEffects", generatorInputs: true);
        CSharpHlsFrameworkReferenceProfileReaderV1.ValidateTree(snapshot, requireAtLeastOne: false);
        RequireProfileLocation(envelope, snapshot, "frameworkReferenceProfile", generatorInputs: false);
        ValidateProjectNodeTfmsAndEdges(snapshot, root: true, depth: 0);
    }

    private static bool ContainsIncomingGlobalProperties(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (JsonProperty property in element.EnumerateObject())
                if (property.NameEquals("globalPropertiesToAdd") || ContainsIncomingGlobalProperties(property.Value))
                    return true;
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in element.EnumerateArray())
                if (ContainsIncomingGlobalProperties(item)) return true;
        }
        return false;
    }

    // Count exact field occurrences, including null and fields at unrecognized locations.
    // The version-specific profile readers validate their own admitted shapes and byte pins.
    private static int CountProfileFields(JsonElement element, string name)
    {
        int count = 0;
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (JsonProperty property in element.EnumerateObject())
                count += (property.NameEquals(name) ? 1 : 0) + CountProfileFields(property.Value, name);
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in element.EnumerateArray())
                count += CountProfileFields(item, name);
        }
        return count;
    }

    private static int CountProjectProfileFields(JsonElement node, string name, bool generatorInputs)
    {
        if (node.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Core project node must be an object.");
        JsonElement owner = node;
        if (generatorInputs && !node.TryGetProperty("generatorInputs", out owner))
            owner = default;
        int count = owner.ValueKind == JsonValueKind.Object && owner.TryGetProperty(name, out _) ? 1 : 0;
        if (!node.TryGetProperty("projectReferences", out JsonElement children)) return count;
        if (children.ValueKind != JsonValueKind.Array || children.GetArrayLength() > 64)
            throw new InvalidDataException("Core projectReferences is outside its bound.");
        foreach (JsonElement child in children.EnumerateArray())
            count += CountProjectProfileFields(child, name, generatorInputs);
        return count;
    }

    private static void RequireProfileLocation(JsonElement envelope, JsonElement snapshot, string name, bool generatorInputs)
    {
        if (CountProfileFields(envelope, name) != CountProjectProfileFields(snapshot, name, generatorInputs))
            throw new InvalidDataException(name + " appears outside its versioned project-node location.");
    }

    private static void ValidateProjectNodeTfmsAndEdges(JsonElement node, bool root, int depth)
    {
        if (depth > 32) throw new InvalidDataException("Core project graph exceeds its depth bound.");
        RequireUniqueProperties(node, root ? "Core request snapshot" : "Core project node");
        string tfm = RequiredString(node, "targetFramework", root ? "Core request snapshot" : "Core project node");
        if (tfm is not ("net10.0" or "net11.0" or "netstandard2.0") || (root && tfm == "netstandard2.0"))
            throw new InvalidDataException("Core project targetFramework is unsupported.");
        if (!root)
        {
            JsonElement removals = RequiredArray(node, "globalPropertiesToRemove", "Core project node");
            if (removals.GetArrayLength() > 32)
                throw new InvalidDataException("globalPropertiesToRemove exceeds its 32-entry bound.");
            string[] names = removals.EnumerateArray().Select(value =>
            {
                if (value.ValueKind != JsonValueKind.String || value.GetString() is not { Length: > 0 and <= 128 } name ||
                    !(char.IsAsciiLetter(name[0]) || name[0] == '_') ||
                    name.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_'))
                    throw new InvalidDataException("globalPropertiesToRemove contains a noncanonical property name.");
                return name;
            }).ToArray();
            if (!names.SequenceEqual(names.Order(StringComparer.Ordinal), StringComparer.Ordinal) ||
                names.Distinct(StringComparer.Ordinal).Count() != names.Length)
                throw new InvalidDataException("globalPropertiesToRemove must be sorted and unique.");
        }
        if (!node.TryGetProperty("metadataReferences", out JsonElement references) ||
            references.ValueKind != JsonValueKind.Array || references.GetArrayLength() > MaximumRows)
            throw new InvalidDataException("Core project metadataReferences must be a bounded array.");
        foreach (JsonElement reference in references.EnumerateArray())
        {
            RequireObject(reference, "Core project metadata reference");
            string path = RequiredString(reference, "path", "Core project metadata reference");
            if (!path.StartsWith("refs/" + tfm + "/", StringComparison.Ordinal) &&
                !path.StartsWith("refs/project/", StringComparison.Ordinal) &&
                !path.StartsWith("refs/packages/", StringComparison.Ordinal))
                throw new InvalidDataException("Core project metadata reference path does not match its targetFramework.");
        }
        foreach (JsonElement child in ProjectReferences(node))
            ValidateProjectNodeTfmsAndEdges(child, root: false, depth + 1);
    }

    private static bool ContainsProjectNodeTfmsOrEdges(JsonElement node, int depth)
    {
        if (depth > 32) throw new InvalidDataException("Core project graph exceeds its depth bound.");
        if (node.TryGetProperty("globalPropertiesToRemove", out _)) return true;
        return ProjectReferences(node).Any(child => ContainsProjectNodeTfmsOrEdges(child, depth + 1));
    }

    private static void ValidateLegacyProjectNodeTfms(JsonElement node, string rootTfm, int depth)
    {
        if (depth > 32) throw new InvalidDataException("Core project graph exceeds its depth bound.");
        foreach (JsonElement child in ProjectReferences(node))
        {
            if (RequiredString(child, "targetFramework", "Legacy Core project node") != rootTfm)
                throw new InvalidDataException("Before request v15, every ProjectReference node must use the root targetFramework.");
            ValidateLegacyProjectNodeTfms(child, rootTfm, depth + 1);
        }
    }

    private static void ValidateProjectOutputTypes(JsonElement node, int depth)
    {
        if (depth > 32) throw new InvalidDataException("Core project graph exceeds its depth bound.");
        RequireUniqueProperties(node, "Core project node");
        string outputType = RequiredString(node, "outputType", "Core project node");
        if (outputType is not ("Library" or "Exe"))
            throw new InvalidDataException("Core project outputType must be Library or Exe.");
        foreach (JsonElement child in ProjectReferences(node))
            ValidateProjectOutputTypes(child, depth + 1);
    }

    private static bool ContainsProjectOutputType(JsonElement node, int depth)
    {
        if (depth > 32) throw new InvalidDataException("Core project graph exceeds its depth bound.");
        if (node.TryGetProperty("outputType", out _)) return true;
        return ProjectReferences(node).Any(child => ContainsProjectOutputType(child, depth + 1));
    }

    private static void ValidateLanguageVersions(JsonElement node, int depth)
    {
        if (depth > 32) throw new InvalidDataException("Core project graph exceeds its depth bound.");
        RequireUniqueProperties(node, "Core project node");
        string languageVersion = RequiredString(node, "languageVersion", "Core project node");
        if (languageVersion is not ("13.0" or "15.0"))
            throw new InvalidDataException("Core project languageVersion must be 13.0 or 15.0.");
        foreach (JsonElement child in ProjectReferences(node))
            ValidateLanguageVersions(child, depth + 1);
    }

    private static bool ContainsLanguageVersion(JsonElement node, int depth)
    {
        if (depth > 32) throw new InvalidDataException("Core project graph exceeds its depth bound.");
        if (node.TryGetProperty("languageVersion", out _)) return true;
        return ProjectReferences(node).Any(child => ContainsLanguageVersion(child, depth + 1));
    }

    private static int CountProjectNodes(JsonElement node, int depth)
    {
        if (depth > 32) throw new InvalidDataException("Core project graph exceeds its depth bound.");
        int count = 1;
        foreach (JsonElement child in ProjectReferences(node))
            count = AddBounded(count, CountProjectNodes(child, depth + 1));
        return count;
    }

    private static int CountArrayRecursively(JsonElement node, string propertyName, int depth)
    {
        if (depth > 32) throw new InvalidDataException("Core project graph exceeds its depth bound.");
        int count = RequiredArray(node, propertyName, "Core project node").GetArrayLength();
        foreach (JsonElement child in ProjectReferences(node))
            count = AddBounded(count, CountArrayRecursively(child, propertyName, depth + 1));
        return count;
    }

    private static IEnumerable<JsonElement> ProjectReferences(JsonElement node)
    {
        if (!node.TryGetProperty("projectReferences", out JsonElement references)) yield break;
        if (references.ValueKind != JsonValueKind.Array || references.GetArrayLength() > MaximumRows)
            throw new InvalidDataException("Core projectReferences must be a bounded array.");
        foreach (JsonElement child in references.EnumerateArray())
        {
            RequireObject(child, "Core project reference");
            RequireUniqueProperties(child, "Core project reference");
            yield return child;
        }
    }

    private static int AddBounded(int left, int right)
    {
        if (right < 0 || left > MaximumRows - right)
            throw new InvalidDataException("Core capture inventory exceeds its row bound.");
        return left + right;
    }

    private static JsonElement RequiredObject(JsonElement owner, string property, string context)
    {
        if (!owner.TryGetProperty(property, out JsonElement value) || value.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException(context + " is missing object " + property + ".");
        return value;
    }

    private static JsonElement RequiredArray(JsonElement owner, string property, string context)
    {
        if (!owner.TryGetProperty(property, out JsonElement value) || value.ValueKind != JsonValueKind.Array ||
            value.GetArrayLength() > MaximumRows)
            throw new InvalidDataException(context + " is missing a bounded array " + property + ".");
        return value;
    }

    private static string RequiredString(JsonElement owner, string property, string context)
    {
        if (!owner.TryGetProperty(property, out JsonElement value) || value.ValueKind != JsonValueKind.String ||
            string.IsNullOrWhiteSpace(value.GetString()))
            throw new InvalidDataException(context + " is missing string " + property + ".");
        return value.GetString()!;
    }

    private static void RequireObject(JsonElement value, string context)
    {
        if (value.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException(context + " must be a JSON object.");
    }

    private static void RequireUniqueProperties(JsonElement value, string context)
    {
        HashSet<string> seen = new(StringComparer.Ordinal);
        foreach (JsonProperty property in value.EnumerateObject())
            if (!seen.Add(property.Name))
                throw new InvalidDataException(context + " contains a duplicate property.");
    }
}
