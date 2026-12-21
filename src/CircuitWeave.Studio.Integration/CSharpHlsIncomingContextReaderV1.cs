using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Integration;

// Independently frozen expected identities. The hashes identify original bytes,
// not JSON reserialization. This pair does not establish a compilation grant.
public sealed record StudioCSharpHlsIncomingContextExpectedV1(
    string CaptureBytesSha256, string RequestBytesSha256, string ProjectSha256,
    string Configuration, string TargetFramework, string SdkVersion, string GraphRoot, string ProfileId);

public sealed record StudioCSharpHlsIncomingContextV1(
    string CaptureBytesSha256, string RequestBytesSha256, string ProfileId,
    IReadOnlyList<CSharpHlsIncomingProjectEdgeV1> Edges)
{
    public bool CanAuthorizeExecution => false;
    public const string EvidenceBoundary = "Incoming project-edge structural agreement only. Generator attestation, complete compiler inputs, producer capability and approval are not established.";
}

// D-stage adapter: exact capture v11 + direct request v17. Explicit transition
// wrapper has its own outer/inner identity and must not enter this direct path.
public static class CSharpHlsIncomingContextReaderV1
{
    public const string CaptureSchema = "circuitweave.csharp-hls-sdk-project-capture/v11";
    public const string RequestSchema = "circuitweave.csharp-hls-request/v17";
    public const int MaximumBytes = StudioCSharpHlsRequestCaptureScope.MaximumRequestBytes;

    // No paths opened or request rewrites. Existing legacy execution guards
    // intentionally still reject these versions.
    public static StudioCSharpHlsIncomingContextV1 Read(
        ReadOnlyMemory<byte> captureBytes, ReadOnlyMemory<byte> requestBytes,
        StudioCSharpHlsIncomingContextExpectedV1 expected)
    {
        ArgumentNullException.ThrowIfNull(expected);
        if (!Digest(expected.CaptureBytesSha256) || !Digest(expected.RequestBytesSha256) ||
            !Digest(expected.ProjectSha256) || expected.Configuration is not ("Debug" or "Release") ||
            expected.TargetFramework is not ("net10.0" or "net11.0") ||
            !Identity(expected.SdkVersion, 64) || !Identity(expected.GraphRoot, 4096) ||
            expected.ProfileId is not ("hwp-scalar-v1" or "hwp-packed-transition-v1"))
            throw new InvalidDataException("Invalid independently pinned incoming context.");
        if (captureBytes.Length is < 1 or > MaximumBytes || requestBytes.Length is < 1 or > MaximumBytes)
            throw new InvalidDataException("Incoming context exceeds its byte bound.");
        captureBytes = captureBytes.ToArray();
        requestBytes = requestBytes.ToArray();
        VerifyBytes(captureBytes, expected.CaptureBytesSha256);
        VerifyBytes(requestBytes, expected.RequestBytesSha256);
        try
        {
            using JsonDocument captureDoc = Parse(captureBytes);
            using JsonDocument requestDoc = Parse(requestBytes);
            JsonElement capture = captureDoc.RootElement, request = requestDoc.RootElement;
            Match(Text(capture, "schemaVersion"), CaptureSchema);
            Match(Text(request, "schemaVersion"), RequestSchema);
            Match(Text(capture, "status"), "CapturedSdkEvaluatedCompileItems");
            Match(Text(capture, "coverage"), "ProjectEvaluated");
            Match(Text(capture, "configuration"), expected.Configuration);
            Match(Text(capture, "targetFramework"), expected.TargetFramework);
            Match(Text(capture, "sdkVersion"), expected.SdkVersion);
            Match(Text(capture, "projectSha256"), expected.ProjectSha256);
            Match(Text(capture, "graphRoot"), expected.GraphRoot);
            if (capture.GetProperty("useSdkRoslynForCompanion").ValueKind != JsonValueKind.False)
                throw new InvalidDataException("Capture v11 must pin useSdkRoslynForCompanion=false.");
            Match(Text(request, "configuration"), expected.Configuration);
            Match(Text(request, "captureSha256"), expected.CaptureBytesSha256);
            Match(Text(request.GetProperty("toolchain"), "sdkVersion"), expected.SdkVersion);
            string profile = Text(request, "profileId");
            Match(profile, expected.ProfileId);
            IReadOnlyList<CSharpHlsIncomingProjectEdgeV1> captured = CSharpHlsIncomingGlobalPropertiesReaderV1.Read(capture, requireNonemptyEdge: true);
            IReadOnlyList<CSharpHlsIncomingProjectEdgeV1> requested = CSharpHlsIncomingGlobalPropertiesReaderV1.Read(request, requireNonemptyEdge: false);
            ValidateSnapshot(capture, expected);
            ValidateSnapshot(request, expected);
            if (captured.Count != requested.Count)
                throw new InvalidDataException("Incoming project graph size differs between capture and request.");
            // Compare by exact project identity rather than relying on traversal
            // order; parent identity and ordered typed property rows must match.
            Dictionary<string, CSharpHlsIncomingProjectEdgeV1> byId = captured.ToDictionary(row => row.ProjectId, StringComparer.Ordinal);
            foreach (CSharpHlsIncomingProjectEdgeV1 edge in requested)
            {
                if (!byId.TryGetValue(edge.ProjectId, out CSharpHlsIncomingProjectEdgeV1? other) ||
                    edge.ParentProjectId != other.ParentProjectId || edge.ProjectSha256 != other.ProjectSha256 ||
                    edge.TargetFramework != other.TargetFramework || !edge.RemovedProperties.SequenceEqual(other.RemovedProperties, StringComparer.Ordinal) ||
                    !edge.Properties.SequenceEqual(other.Properties))
                    throw new InvalidDataException("Incoming project edge differs between capture and request.");
            }
            return new(expected.CaptureBytesSha256, expected.RequestBytesSha256, profile, requested);
        }
        catch (JsonException ex) { throw new InvalidDataException("Malformed incoming context JSON.", ex); }
        catch (InvalidOperationException ex) { throw new InvalidDataException("Malformed incoming context field.", ex); }
        catch (KeyNotFoundException ex) { throw new InvalidDataException("Missing incoming context field.", ex); }
    }

    private static void ValidateSnapshot(JsonElement envelope, StudioCSharpHlsIncomingContextExpectedV1 expected)
    {
        JsonElement snapshot = envelope.GetProperty("snapshot");
        Match(Text(snapshot, "coverage"), "ProjectEvaluated");
        Match(Text(snapshot, "targetFramework"), expected.TargetFramework);
        Match(Text(snapshot, "projectSha256"), expected.ProjectSha256);
        StudioCSharpHlsRequestCaptureScope.ValidateIncomingVersionSnapshot(envelope, snapshot);
        ValidateCompilerModes(snapshot, expected.Configuration, root: true);
    }

    private static void ValidateCompilerModes(JsonElement node, string configuration, bool root)
    {
        if (Text(node, "nullableMode") is not ("enable" or "disable") ||
            Text(node, "implicitUsingsMode") is not ("enable" or "disable") ||
            Text(node, "compileItemMode") is not ("ExplicitIncludes" or "SdkDefaults") ||
            (!root && Text(node, "configuration") != configuration))
            throw new InvalidDataException("Incoming version project compiler profile is unsupported.");
        foreach (JsonElement child in node.GetProperty("projectReferences").EnumerateArray())
            ValidateCompilerModes(child, configuration, root: false);
    }

    private static JsonDocument Parse(ReadOnlyMemory<byte> bytes) => JsonDocument.Parse(bytes,
        new JsonDocumentOptions { MaxDepth = 16, AllowDuplicateProperties = false,
            AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });

    private static void VerifyBytes(ReadOnlyMemory<byte> bytes, string pin)
    {
        if (bytes.Length is < 1 or > MaximumBytes ||
            Convert.ToHexStringLower(SHA256.HashData(bytes.Span)) != pin)
            throw new InvalidDataException("Incoming context original byte pin mismatch.");
    }
    private static string Text(JsonElement element, string key) =>
        element.GetProperty(key).GetString() ?? throw new InvalidDataException("Null incoming context field: " + key);
    private static void Match(string actual, string expected)
    {
        if (!string.Equals(actual, expected, StringComparison.Ordinal))
            throw new InvalidDataException("Incoming context identity mismatch.");
    }
    private static bool Identity(string? value, int limit) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= limit && !value.Any(char.IsControl);
    private static bool Digest(string? value) => value is { Length: 64 } &&
        value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
}
