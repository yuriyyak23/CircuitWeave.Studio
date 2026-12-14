using System.Text.Json;

namespace CircuitWeave.Studio.Contracts;

/// <summary>Strict bounded reader for the Core-owned no-added-input NuGet build profile.</summary>
public static class CSharpHlsNuGetBuildEffectProfileReaderV1
{
    private const int MaximumDepth = 32;
    private const int MaximumProjectNodes = 65;

    private static readonly string[] RuleVersionPropertyNames =
    [
        "MicrosoftCodeAnalysisAnalyzersRulesVersion",
        "MicrosoftCodeAnalysisAnalyzersCorrectnessRulesVersion",
        "MicrosoftCodeAnalysisAnalyzersLibraryRulesVersion",
        "MicrosoftCodeAnalysisAnalyzersMicrosoftCodeAnalysisCompatibilityRulesVersion",
        "MicrosoftCodeAnalysisAnalyzersMicrosoftCodeAnalysisCorrectnessRulesVersion",
        "MicrosoftCodeAnalysisAnalyzersMicrosoftCodeAnalysisDesignRulesVersion",
        "MicrosoftCodeAnalysisAnalyzersMicrosoftCodeAnalysisDocumentationRulesVersion",
        "MicrosoftCodeAnalysisAnalyzersMicrosoftCodeAnalysisLocalizationRulesVersion",
        "MicrosoftCodeAnalysisAnalyzersMicrosoftCodeAnalysisPerformanceRulesVersion",
        "MicrosoftCodeAnalysisAnalyzersMicrosoftCodeAnalysisReleaseTrackingRulesVersion"
    ];

    public static bool HasProfile(JsonElement node) => Contains(node, depth: 0);

    public static void ValidateTree(JsonElement node, bool requireAtLeastOne) =>
        ValidateTree(node, requireAtLeastOne, allowNullGeneratorInputs: false);

    // Core capture v11 serializes a missing nullable generatorInputs member as
    // JSON null. Only the new-version diagnostic caller opts into that form.
    // Present profile fields, including null, still require full validation.
    public static void ValidateTree(JsonElement node, bool requireAtLeastOne, bool allowNullGeneratorInputs)
    {
        int count = 0;
        Validate(node, depth: 0, ref count, allowNullGeneratorInputs);
        if (requireAtLeastOne && count == 0)
            throw new InvalidDataException("Versioned project data is missing a pinned NuGet build-effect profile.");
    }

    private static bool Contains(JsonElement node, int depth)
    {
        if (depth > MaximumDepth || node.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Core project graph is malformed or too deep.");
        if (node.TryGetProperty("generatorInputs", out JsonElement inputs) && inputs.ValueKind == JsonValueKind.Object &&
            inputs.TryGetProperty("nuGetBuildEffects", out _)) return true;
        return ProjectReferences(node).Any(child => Contains(child, depth + 1));
    }

    private static void Validate(JsonElement node, int depth, ref int count, bool allowNullGeneratorInputs)
    {
        if (depth > MaximumDepth || node.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Core project graph is malformed or too deep.");
        RequireUnique(node, "Core project node");
        if (node.TryGetProperty("generatorInputs", out JsonElement inputs) &&
            !(allowNullGeneratorInputs && inputs.ValueKind == JsonValueKind.Null))
        {
            RequireObject(inputs, "Core generatorInputs");
            RequireUnique(inputs, "Core generatorInputs");
            if (inputs.TryGetProperty("nuGetBuildEffects", out JsonElement profile))
            {
                ValidateProfile(profile);
                if (++count > MaximumProjectNodes)
                    throw new InvalidDataException("Core request has too many NuGet build-effect profiles.");
            }
        }
        foreach (JsonElement child in ProjectReferences(node))
            Validate(child, depth + 1, ref count, allowNullGeneratorInputs);
    }

    private static void ValidateProfile(JsonElement profile)
    {
        RequireObject(profile, "NuGet build-effect profile");
        RequireExact(profile, "NuGet build-effect profile", "schema", "profileId", "packages",
            "ruleVersionProperties", "treatWarningsAsErrors", "skipGlobalAnalyzerConfigForPackage",
            "skipAddAllResxFilesAsAdditionalFiles", "embeddedResourceCount", "status",
            "addedAnalyzerConfigPaths", "addedAdditionalFilePaths");
        if (RequiredString(profile, "schema") != "circuitweave.csharp-hls-nuget-build-effects/v1" ||
            RequiredString(profile, "profileId") != "microsoft-codeanalysis-analyzers-no-added-inputs-v1" ||
            RequiredString(profile, "status") != "NoAdditionalInputs" ||
            RequiredString(profile, "treatWarningsAsErrors") != "false" ||
            RequiredStringAllowEmpty(profile, "skipGlobalAnalyzerConfigForPackage") != "" ||
            RequiredStringAllowEmpty(profile, "skipAddAllResxFilesAsAdditionalFiles") != "" ||
            !profile.TryGetProperty("embeddedResourceCount", out JsonElement resourceCount) ||
            !resourceCount.TryGetInt32(out int resources) || resources != 0)
            throw new InvalidDataException("NuGet build-effect profile does not match the exact no-added-input case.");

        JsonElement packages = RequiredArray(profile, "packages");
        if (packages.GetArrayLength() is < 1 or > 16)
            throw new InvalidDataException("NuGet build-effect profile package count is outside its bound.");
        HashSet<string> versions = new(StringComparer.Ordinal);
        foreach (JsonElement package in packages.EnumerateArray())
        {
            RequireObject(package, "NuGet build-effect package pin");
            RequireExact(package, "NuGet build-effect package pin", "packageId", "packageVersion",
                "archiveSha256", "archiveSha512", "propsSha256", "targetsSha256");
            string version = RequiredString(package, "packageVersion");
            (string archiveSha256, string archiveSha512) = version switch
            {
                "5.9.0" => ("3a1ff7ec1de65781d47c9c60742f7163a4e9ce9c09c701cd8202ded9a20d4995",
                    "ktyaB3RA4bupvge2hEB02C8aezUvLXT/JXC5Mn4O7iFGRsp4d2+em4Vt/l+rl1GGB018oZZ3uv9xJjNXqzRFwQ=="),
                "5.9.0-1.26328.17" => ("a7ef4c9b2cf403bf54e4b52eb8fb89e946a286894f148ecbe7515d81c7b0f612",
                    "i6S7Z6J2u5NSiyrjyeCyFB6QiJykwMMbtf8wupHIsVkybOW48Rc7XZO7jDXl8FhyKcW0PkD9k4CCXW6Q2WUW8w=="),
                _ => throw new InvalidDataException("NuGet build-effect profile contains an unsupported package version.")
            };
            if (RequiredString(package, "packageId") != "Microsoft.CodeAnalysis.Analyzers" ||
                RequiredString(package, "archiveSha256") != archiveSha256 ||
                RequiredString(package, "archiveSha512") != archiveSha512 ||
                RequiredString(package, "propsSha256") !=
                    "d25190a84a35458f89cf84cec195300b240062949de184bcee55fb17991b4f23" ||
                RequiredString(package, "targetsSha256") !=
                    "235e78ad1fc681ae0d8fe9da3e748a66339914c7be31a6aa39e86e51d22747ba" ||
                !versions.Add(version))
                throw new InvalidDataException("NuGet build-effect profile package identity or archive pins are invalid.");
        }

        JsonElement ruleProperties = RequiredArray(profile, "ruleVersionProperties");
        if (ruleProperties.GetArrayLength() != RuleVersionPropertyNames.Length)
            throw new InvalidDataException("NuGet build-effect rule-version property inventory is incomplete.");
        int index = 0;
        foreach (JsonElement property in ruleProperties.EnumerateArray())
        {
            RequireObject(property, "NuGet build-effect rule-version property");
            RequireExact(property, "NuGet build-effect rule-version property", "name", "value");
            if (RequiredString(property, "name") != RuleVersionPropertyNames[index++] ||
                RequiredStringAllowEmpty(property, "value") != "")
                throw new InvalidDataException("NuGet build-effect profile selected an analyzer EditorConfig rules version.");
        }
        if (RequiredArray(profile, "addedAnalyzerConfigPaths").GetArrayLength() != 0 ||
            RequiredArray(profile, "addedAdditionalFilePaths").GetArrayLength() != 0)
            throw new InvalidDataException("NuGet build-effect profile unexpectedly adds generator inputs.");
    }

    private static IEnumerable<JsonElement> ProjectReferences(JsonElement node)
    {
        if (!node.TryGetProperty("projectReferences", out JsonElement references)) yield break;
        if (references.ValueKind != JsonValueKind.Array || references.GetArrayLength() > MaximumProjectNodes)
            throw new InvalidDataException("Core projectReferences must be a bounded array.");
        foreach (JsonElement child in references.EnumerateArray())
        {
            RequireObject(child, "Core project reference");
            RequireUnique(child, "Core project reference");
            yield return child;
        }
    }

    private static JsonElement RequiredArray(JsonElement owner, string property)
    {
        if (!owner.TryGetProperty(property, out JsonElement value) || value.ValueKind != JsonValueKind.Array ||
            value.GetArrayLength() > 16)
            throw new InvalidDataException("NuGet build-effect profile is missing a bounded array " + property + ".");
        return value;
    }

    private static string RequiredString(JsonElement owner, string property) =>
        RequiredStringCore(owner, property, allowEmpty: false);

    private static string RequiredStringAllowEmpty(JsonElement owner, string property) =>
        RequiredStringCore(owner, property, allowEmpty: true);

    private static string RequiredStringCore(JsonElement owner, string property, bool allowEmpty)
    {
        if (!owner.TryGetProperty(property, out JsonElement value) || value.ValueKind != JsonValueKind.String ||
            value.GetString() is not { } text || text.Length > 256 || (!allowEmpty && string.IsNullOrWhiteSpace(text)))
            throw new InvalidDataException("NuGet build-effect profile is missing or has invalid string " + property + ".");
        return text;
    }

    private static void RequireObject(JsonElement value, string context)
    {
        if (value.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException(context + " must be a JSON object.");
    }

    private static void RequireUnique(JsonElement value, string context)
    {
        HashSet<string> seen = new(StringComparer.Ordinal);
        foreach (JsonProperty property in value.EnumerateObject())
            if (!seen.Add(property.Name))
                throw new InvalidDataException(context + " contains a duplicate property.");
    }

    private static void RequireExact(JsonElement value, string context, params string[] names)
    {
        RequireUnique(value, context);
        HashSet<string> expected = names.ToHashSet(StringComparer.Ordinal);
        if (value.EnumerateObject().Count() != expected.Count ||
            value.EnumerateObject().Any(property => !expected.Contains(property.Name)))
            throw new InvalidDataException(context + " has missing or unsupported properties.");
    }
}
