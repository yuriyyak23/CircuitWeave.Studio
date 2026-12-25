using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json;

namespace CircuitWeave.Studio.Integration;

/// <summary>Independent Host pins for the capture-only external EditorConfig sidecar.</summary>
public sealed record StudioExternalEditorConfigExpectedV1(
    int InputOrdinal, string Path, string ScopeDirectory, string WorkingDirectoryRelativeToScope,
    long ByteLength, string Sha256);

public sealed record StudioExternalEditorConfigCaptureExpectedV1(
    string ResponseSha256, string WorkingDirectory,
    IReadOnlyList<StudioExternalEditorConfigExpectedV1> OrderedConfigs);

public sealed record StudioExternalEditorConfigV1(
    int InputOrdinal, string Path, string ScopeDirectory, string WorkingDirectoryRelativeToScope,
    long ByteLength, string Sha256, ImmutableArray<byte> Bytes);

/// <summary>
/// A structurally pinned raw-input capture. Acceptance does not stage or execute the inputs,
/// establish compiler consumption, or grant admission/publication authority.
/// </summary>
public sealed record StudioExternalEditorConfigCaptureV1(
    string WorkingDirectory, string ResponseSha256,
    ImmutableArray<StudioExternalEditorConfigV1> Configs, string CaptureBytesSha256)
{
    public const string EvidenceBoundary =
        "Raw external EditorConfig capture only; scoped staging, compiler consumption, admission and publication are not established.";
}

/// <summary>Strict reader for HardwareBridge hardwarebridge/external-editorconfig-capture/v1.</summary>
public static class ExternalEditorConfigCaptureV1Reader
{
    public const string Schema = "hardwarebridge/external-editorconfig-capture/v1";
    public const int MaximumConfigCount = 256;
    public const int MaximumConfigBytes = 4 * 1024 * 1024;
    public const long MaximumAggregateConfigBytes = 4L * 1024 * 1024;
    public const int MaximumDocumentBytes = 8 * 1024 * 1024;
    private const int MaximumPathLength = 4096;
    private const int MaximumInputOrdinal = 511;

    /// <summary>
    /// Reads one bounded sidecar only when its response, working directory and every ordered
    /// config tuple match independently supplied pins. Original bytes are returned unchanged.
    /// </summary>
    public static StudioExternalEditorConfigCaptureV1 Read(
        ReadOnlyMemory<byte> documentBytes, StudioExternalEditorConfigCaptureExpectedV1 expected)
    {
        ArgumentNullException.ThrowIfNull(expected);
        ValidateExpected(expected);
        if (documentBytes.Length is < 1 or > MaximumDocumentBytes)
            throw Refuse("External EditorConfig capture is missing or outside its document byte bound.");

        byte[] frozen = documentBytes.ToArray();
        string captureSha256 = Sha(frozen);
        try
        {
            using JsonDocument document = JsonDocument.Parse(frozen, new JsonDocumentOptions
            {
                MaxDepth = 5,
                AllowDuplicateProperties = false,
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow
            });
            JsonElement root = document.RootElement;
            Exact(root, "schema", "workingDirectory", "responseSha256", "configs");
            Match(Text(root, "schema", 128), Schema, "schema");
            string workingDirectory = AbsolutePath(Text(root, "workingDirectory", MaximumPathLength), "working directory");
            MatchPath(workingDirectory, expected.WorkingDirectory, "working directory");
            string responseSha256 = Hash(root, "responseSha256");
            Match(responseSha256, expected.ResponseSha256, "response SHA-256");

            JsonElement rows = Get(root, "configs");
            if (rows.ValueKind != JsonValueKind.Array || rows.GetArrayLength() is < 1 or > MaximumConfigCount ||
                rows.GetArrayLength() != expected.OrderedConfigs.Count)
                throw Refuse("External EditorConfig row count differs from the independently pinned inventory.");

            var configs = ImmutableArray.CreateBuilder<StudioExternalEditorConfigV1>(rows.GetArrayLength());
            long aggregateBytes = 0;
            int priorOrdinal = -1;
            int rowIndex = 0;
            foreach (JsonElement row in rows.EnumerateArray())
            {
                Exact(row, "inputOrdinal", "path", "scopeDirectory", "workingDirectoryRelativeToScope",
                    "bytes", "sha256", "base64");
                StudioExternalEditorConfigExpectedV1 pin = expected.OrderedConfigs[rowIndex++];
                long ordinalValue = Integer(row, "inputOrdinal");
                if (ordinalValue > MaximumInputOrdinal || ordinalValue <= priorOrdinal)
                    throw Refuse("External EditorConfig operands are not in unique response order.");
                int ordinal = checked((int)ordinalValue);
                if (ordinal != pin.InputOrdinal)
                    throw Refuse("External EditorConfig response input ordinal differs from its independent pin.");
                priorOrdinal = ordinal;

                string path = AbsolutePath(Text(row, "path", MaximumPathLength), "EditorConfig path");
                MatchPath(path, pin.Path, "EditorConfig path");
                if (!FileName(path).Equals(".editorconfig", StringComparison.OrdinalIgnoreCase))
                    throw Refuse("Captured external config is not an .editorconfig file.");

                string scopeDirectory = AbsolutePath(Text(row, "scopeDirectory", MaximumPathLength), "scope directory");
                MatchPath(scopeDirectory, pin.ScopeDirectory, "scope directory");
                string actualParent = ParentDirectory(path);
                MatchPath(scopeDirectory, actualParent, "EditorConfig parent scope");
                if (IsWithin(workingDirectory, path) || !IsWithinOrEqual(scopeDirectory, workingDirectory))
                    throw Refuse("External EditorConfig is not an ancestor-scoped input for the pinned working directory.");

                string relative = Text(row, "workingDirectoryRelativeToScope", MaximumPathLength);
                string computedRelative = RelativeDescendant(scopeDirectory, workingDirectory).Replace('\\', '/');
                if (relative.Contains('\\') || relative.StartsWith("/", StringComparison.Ordinal) ||
                    !string.Equals(relative, computedRelative, StringComparison.Ordinal))
                    throw Refuse("EditorConfig scope-relative working directory is not canonical.");
                Match(relative, pin.WorkingDirectoryRelativeToScope, "scope-relative working directory");

                long declaredLength = Integer(row, "bytes");
                if (declaredLength > MaximumConfigBytes || declaredLength > MaximumAggregateConfigBytes - aggregateBytes)
                    throw Refuse("External EditorConfig bytes exceed the per-file or aggregate bound.");
                string sha256 = Hash(row, "sha256");
                string base64 = TextAllowEmpty(row, "base64", checked((MaximumConfigBytes + 2) / 3 * 4));
                byte[] bytes;
                try { bytes = Convert.FromBase64String(base64); }
                catch (FormatException ex) { throw Refuse("External EditorConfig base64 is malformed.", ex); }
                if (bytes.Length != declaredLength || Convert.ToBase64String(bytes) != base64 || Sha(bytes) != sha256)
                    throw Refuse("External EditorConfig raw length, canonical base64 or SHA-256 differs.");
                if (declaredLength != pin.ByteLength)
                    throw Refuse("External EditorConfig length differs from its independent pin.");
                Match(sha256, pin.Sha256, "raw EditorConfig SHA-256");
                aggregateBytes += declaredLength;
                configs.Add(new(ordinal, path, scopeDirectory, relative, declaredLength, sha256,
                    ImmutableArray.CreateRange(bytes)));
            }

            return new(workingDirectory, responseSha256, configs.MoveToImmutable(), captureSha256);
        }
        catch (InvalidDataException) { throw; }
        catch (JsonException ex) { throw Refuse("External EditorConfig capture JSON is malformed.", ex); }
        catch (Exception ex) when (ex is FormatException or OverflowException or ArgumentException or NotSupportedException)
        { throw Refuse("External EditorConfig capture contains an invalid path, pin or value.", ex); }
    }

    private static void ValidateExpected(StudioExternalEditorConfigCaptureExpectedV1 expected)
    {
        if (!Digest(expected.ResponseSha256)) throw Refuse("Expected response SHA-256 is invalid.");
        string workingDirectory = AbsolutePath(expected.WorkingDirectory, "expected working directory");
        if (!PathEquals(workingDirectory, expected.WorkingDirectory))
            throw Refuse("Expected working directory is not canonical.");
        ArgumentNullException.ThrowIfNull(expected.OrderedConfigs);
        if (expected.OrderedConfigs.Count is < 1 or > MaximumConfigCount)
            throw Refuse("Expected external EditorConfig inventory is outside its count bound.");

        int previous = -1;
        long total = 0;
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (StudioExternalEditorConfigExpectedV1 pin in expected.OrderedConfigs)
        {
            if (pin is null || pin.InputOrdinal is < 0 or > MaximumInputOrdinal || pin.InputOrdinal <= previous ||
                pin.ByteLength is < 0 or > MaximumConfigBytes || !Digest(pin.Sha256))
                throw Refuse("Expected external EditorConfig tuple is invalid or unordered.");
            previous = pin.InputOrdinal;
            total += pin.ByteLength;
            if (total > MaximumAggregateConfigBytes)
                throw Refuse("Expected external EditorConfig aggregate exceeds its byte bound.");

            string path = AbsolutePath(pin.Path, "expected EditorConfig path");
            string scope = AbsolutePath(pin.ScopeDirectory, "expected scope directory");
            if (!PathEquals(path, pin.Path) || !PathEquals(scope, pin.ScopeDirectory) || !paths.Add(path) ||
                !FileName(path).Equals(".editorconfig", StringComparison.OrdinalIgnoreCase) ||
                !PathEquals(ParentDirectory(path), scope))
                throw Refuse("Expected external EditorConfig path or scope is not canonical.");
            if (IsWithin(workingDirectory, path) || !IsWithinOrEqual(scope, workingDirectory))
                throw Refuse("Expected EditorConfig does not have ancestor scope over the working directory.");
            string relative = RelativeDescendant(scope, workingDirectory).Replace('\\', '/');
            if (pin.WorkingDirectoryRelativeToScope != relative)
                throw Refuse("Expected scope-relative working directory is inconsistent.");
        }
    }

    private static void Exact(JsonElement element, params string[] names)
    {
        if (element.ValueKind != JsonValueKind.Object || element.EnumerateObject().Count() != names.Length ||
            element.EnumerateObject().Select(property => property.Name).Distinct(StringComparer.Ordinal).Count() != names.Length ||
            names.Any(name => !element.TryGetProperty(name, out _)))
            throw Refuse("External EditorConfig object has missing, duplicate or unknown fields.");
    }

    private static JsonElement Get(JsonElement parent, string name) => parent.TryGetProperty(name, out JsonElement value)
        ? value : throw Refuse("Missing external EditorConfig property " + name + ".");

    private static string Text(JsonElement parent, string name, int maximumLength)
    {
        JsonElement value = Get(parent, name);
        if (value.ValueKind != JsonValueKind.String) throw Refuse("Invalid external EditorConfig text property " + name + ".");
        string? text = value.GetString();
        if (text is null || text.Length is < 1 || text.Length > maximumLength || text.Any(char.IsControl))
            throw Refuse("External EditorConfig text property is empty or outside its bound: " + name + ".");
        return text;
    }

    private static string TextAllowEmpty(JsonElement parent, string name, int maximumLength)
    {
        JsonElement value = Get(parent, name);
        if (value.ValueKind != JsonValueKind.String) throw Refuse("Invalid external EditorConfig text property " + name + ".");
        string? text = value.GetString();
        if (text is null || text.Length > maximumLength || text.Any(char.IsControl))
            throw Refuse("External EditorConfig text property is outside its bound: " + name + ".");
        return text;
    }

    private static long Integer(JsonElement parent, string name) =>
        Get(parent, name).TryGetInt64(out long value) && value >= 0
            ? value : throw Refuse("Invalid non-negative integer property " + name + ".");

    private static string Hash(JsonElement parent, string name)
    {
        string value = Text(parent, name, 64);
        if (!Digest(value)) throw Refuse("Invalid SHA-256 property " + name + ".");
        return value;
    }

    private static string AbsolutePath(string value, string label)
    {
        if (value.Length is < 3 or > MaximumPathLength || !char.IsAsciiLetter(value[0]) || value[1] != ':' ||
            value[2] != '\\' || value.Contains('/') || value.IndexOfAny([';', ',', '*', '?', '\0']) >= 0 ||
            value.Any(char.IsControl) || value.AsSpan(2).Contains(':'))
            throw Refuse("Invalid absolute " + label + ".");
        string[] components = value[3..].Split('\\');
        bool root = components.Length == 1 && components[0].Length == 0;
        if (!root && components.Any(component => component.Length == 0 || component is "." or ".." ||
                component.EndsWith('.') || component.EndsWith(' ')))
            throw Refuse("Noncanonical absolute " + label + ".");
        return value;
    }

    private static bool IsWithin(string root, string path)
    {
        string prefix = root.EndsWith('\\') ? root : root + "\\";
        return path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsWithinOrEqual(string root, string path) =>
        PathEquals(root, path) || IsWithin(root, path);

    private static bool PathEquals(string left, string right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private static string ParentDirectory(string path)
    {
        int separator = path.LastIndexOf('\\');
        if (separator < 2) throw Refuse("Windows input path has no parent directory.");
        return separator == 2 ? path[..3] : path[..separator];
    }

    private static string FileName(string path) => path[(path.LastIndexOf('\\') + 1)..];

    private static string RelativeDescendant(string ancestor, string descendant)
    {
        if (PathEquals(ancestor, descendant)) return ".";
        string prefix = ancestor.EndsWith('\\') ? ancestor : ancestor + "\\";
        if (!descendant.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            throw Refuse("Working directory is not beneath the pinned EditorConfig scope.");
        return descendant[prefix.Length..];
    }

    private static bool Digest(string? value) => value is { Length: 64 } &&
        value.All(character => character is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    private static void Match(string actual, string expected, string label)
    {
        if (!string.Equals(actual, expected, StringComparison.Ordinal))
            throw Refuse("Pinned external EditorConfig " + label + " differs.");
    }

    private static void MatchPath(string actual, string expected, string label)
    {
        string canonicalExpected = AbsolutePath(expected, "expected " + label);
        if (!PathEquals(actual, canonicalExpected))
            throw Refuse("Pinned external EditorConfig " + label + " differs.");
    }

    private static InvalidDataException Refuse(string message) => new(message);
    private static InvalidDataException Refuse(string message, Exception inner) => new(message, inner);
}
