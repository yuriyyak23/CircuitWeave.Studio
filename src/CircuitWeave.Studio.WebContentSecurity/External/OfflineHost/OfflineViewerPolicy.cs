// SPDX-License-Identifier: GPL-3.0-only
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CircuitWeave.Studio.WebContentSecurity.External;

namespace CircuitWeave.Studio.WebContentSecurity.External.OfflineHost;

/// <summary>
/// A single user-approved, read-only, immutable snapshot/viewer capability.
/// No process, socket, workspace path or remote asset is ever opened by this class.
/// Closing it (on project/snapshot switch) invalidates every selection and response.
/// </summary>
public sealed class OfflineViewerSession : IDisposable
{
    private const int MaxMessageBytes = 1024;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private static readonly Regex DigestPattern = new(
        @"\A[a-f0-9]{64}\z", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromMilliseconds(100));
    private static readonly Regex ElementPattern = new(
        @"\A[A-Za-z_][A-Za-z0-9_.:-]{0,127}\z",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromMilliseconds(100));
    private int _closed;
    private readonly object _gate = new();

    private OfflineViewerSession(SanitizedSvg document, string snapshotDigest)
    {
        Document = document;
        SnapshotDigest = snapshotDigest;
        ArtifactDigest = OfflineViewerAssets.Sha256(document.Markup);
        SessionId = Convert.ToHexString(
            System.Security.Cryptography.RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
    }

    internal SanitizedSvg Document { get; }
    public string SnapshotDigest { get; }
    public string ArtifactDigest { get; }
    public string SessionId { get; }
    /// <summary>Unique name required of the InPrivate WebView2 profile for this session.</summary>
    public string RequiredProfileName => "cwstudio-offline-" + SessionId;
    public string AssetDigest => OfflineViewerAssets.BundleSha256;
    public string EntryUrl => OfflineViewerAssets.EntryUrl;
    public bool IsActive => System.Threading.Volatile.Read(ref _closed) == 0;

    public static OfflineViewerSession OpenApproved(
        SanitizedSvg document, string snapshotDigest, bool explicitUserApproval)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (!explicitUserApproval)
            throw new InvalidOperationException("An explicit UI approval is required.");
        if (snapshotDigest is null || !DigestPattern.IsMatch(snapshotDigest))
            throw new ArgumentException("Expected an exact lowercase SHA-256 snapshot digest.",
                nameof(snapshotDigest));
        if (Encoding.UTF8.GetByteCount(document.Markup) > 512 * 1024)
            throw new ArgumentException("SVG exceeds the approved host budget.", nameof(document));
        return new OfflineViewerSession(document, snapshotDigest);
    }

    public bool AllowsTopLevelNavigation(string? url) =>
        IsActive && string.Equals(url, EntryUrl, StringComparison.Ordinal);

    // These are closed even for same-origin URLs.
    public bool AllowsFrameNavigation(string? url) => false;
    public bool AllowsPopup(string? url) => false;
    public bool AllowsDownload(string? url) => false;
    public bool AllowsPermission(string? kind) => false;

    /// <summary>
    /// The WebResourceRequested handler must always supply this response, including
    /// for remote, file:, data:, encoded paths, query strings and unknown methods.
    /// No WebView2 virtual-folder mapping and no filesystem resource fallback.
    /// </summary>
    public OfflineWebResponse Respond(string? requestUrl, string? method)
    {
        lock (_gate)
        {
        if (!IsActive || method != "GET") return OfflineWebResponse.Denied();
        if (string.Equals(requestUrl, OfflineViewerAssets.EntryUrl, StringComparison.Ordinal))
            return OfflineWebResponse.Ok("text/html; charset=utf-8",
                OfflineViewerAssets.DocumentBytes(this), true);
        if (string.Equals(requestUrl, OfflineViewerAssets.ScriptUrl, StringComparison.Ordinal))
            return OfflineWebResponse.Ok("text/javascript; charset=utf-8",
                OfflineViewerAssets.ScriptBytes(), false);
        if (string.Equals(requestUrl, OfflineViewerAssets.StyleUrl, StringComparison.Ordinal))
            return OfflineWebResponse.Ok("text/css; charset=utf-8",
                OfflineViewerAssets.StyleBytes(), false);
        return OfflineWebResponse.Denied();
        }
    }

    /// <summary>
    /// WebMessageReceived.Source must be passed unmodified as documentSource.
    /// currentSnapshotDigest comes from the current trusted Studio snapshot, never
    /// from the received JSON or the viewer. Unknown/duplicate fields fail closed.
    /// </summary>
    public bool TryReceiveSelection(
        string? documentSource, string? messageJson, string? currentSnapshotDigest,
        out ExternalEmbeddedViewerSelection? selection)
    {
        selection = null;
        lock (_gate)
        {
        if (!IsActive || documentSource is null || currentSnapshotDigest is null ||
            !string.Equals(documentSource, EntryUrl, StringComparison.Ordinal) ||
            !string.Equals(currentSnapshotDigest, SnapshotDigest, StringComparison.Ordinal) ||
            messageJson is null || messageJson.Length > MaxMessageBytes)
            return false;

        try
        {
            if (StrictUtf8.GetByteCount(messageJson) > MaxMessageBytes) return false;
            using var data = JsonDocument.Parse(messageJson, new JsonDocumentOptions
            {
                MaxDepth = 2,
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow
            });
            if (data.RootElement.ValueKind != JsonValueKind.Object) return false;
            string? schema = null, viewer = null, snapshot = null, artifact = null;
            string? asset = null, session = null, element = null;
            var count = 0;
            foreach (var property in data.RootElement.EnumerateObject())
            {
                if (++count > 7 || property.Value.ValueKind != JsonValueKind.String)
                    return false;
                var value = property.Value.GetString();
                if (value is null) return false;
                switch (property.Name)
                {
                    case "schemaVersion" when schema is null: schema = value; break;
                    case "viewerId" when viewer is null: viewer = value; break;
                    case "snapshotDigest" when snapshot is null: snapshot = value; break;
                    case "artifactDigest" when artifact is null: artifact = value; break;
                    case "assetDigest" when asset is null: asset = value; break;
                    case "sessionId" when session is null: session = value; break;
                    case "elementId" when element is null: element = value; break;
                    default: return false;
                }
            }
            if (count != 7 || schema != OfflineViewerAssets.MessageSchema ||
                viewer != OfflineViewerAssets.ViewerId ||
                snapshot != SnapshotDigest || artifact != ArtifactDigest ||
                asset != AssetDigest || session != SessionId ||
                element is null || !ElementPattern.IsMatch(element) ||
                !Document.GraphNodeIds.Contains(element))
                return false;

            var candidate = new ExternalEmbeddedViewerSelection(
                viewer, snapshot, artifact, element, schema)
            {
                AssetDigest = asset,
                SessionId = session
            };
            if (!new OfflineViewerMessageVerifier(this).IsAllowed(
                    candidate, documentSource, currentSnapshotDigest))
                return false;
            selection = candidate;
            return true;
        }
        catch (JsonException) { return false; }
        catch (System.Text.EncoderFallbackException) { return false; }
        catch (ArgumentException) { return false; }
        catch (RegexMatchTimeoutException) { return false; }
        }
    }

    internal bool IsAllowedEnvelope(ExternalEmbeddedViewerSelection? message,
        string? documentSource, string? currentSnapshotDigest)
    {
        lock (_gate)
        {
            return IsActive && message is not null &&
                string.Equals(documentSource, EntryUrl, StringComparison.Ordinal) &&
                string.Equals(currentSnapshotDigest, SnapshotDigest, StringComparison.Ordinal) &&
                message.MessageSchemaVersion == OfflineViewerAssets.MessageSchema &&
                message.ViewerId == OfflineViewerAssets.ViewerId &&
                message.SnapshotDigest == SnapshotDigest &&
                message.ArtifactDigest == ArtifactDigest &&
                message.AssetDigest == AssetDigest &&
                message.SessionId == SessionId &&
                message.ElementId is not null &&
                ElementPattern.IsMatch(message.ElementId) &&
                Document.GraphNodeIds.Contains(message.ElementId);
        }
    }

    // Excludes concurrent response/message authorization after Close completes.
    // Delivery of an already-returned response/selection is the WebView2 owner's
    // responsibility; the host must also stop and dispose its controller.
    public void Close()
    {
        lock (_gate) System.Threading.Volatile.Write(ref _closed, 1);
    }
    public void Dispose() => Close();
}

/// <summary>Implements the existing scaffold without changing default global isolation.</summary>
public sealed class OfflineViewerMessageVerifier(OfflineViewerSession session)
    : IExternalEmbeddedViewerMessageVerifier
{
    public bool IsAllowed(ExternalEmbeddedViewerSelection message,
        string DocumentOrigin, string CurrentSnapshotDigest) =>
        session.IsAllowedEnvelope(message, DocumentOrigin, CurrentSnapshotDigest);
}

/// <summary>Immutable response properties and defensive-copy body stream.</summary>
public sealed class OfflineWebResponse
{
    private readonly byte[] _body;
    private OfflineWebResponse(bool allowed, int statusCode, string headers, byte[] body)
    {
        Allowed = allowed;
        StatusCode = statusCode;
        Headers = headers;
        _body = (byte[])body.Clone();
    }

    public bool Allowed { get; }
    public int StatusCode { get; }
    public string Headers { get; }
    public Stream OpenBody() => new MemoryStream(_body, writable: false);

    internal static OfflineWebResponse Ok(string mime, byte[] bytes, bool isDocument) =>
        new(true, 200, "Content-Type: " + mime + "\r\n" +
            "X-Content-Type-Options: nosniff\r\n" +
            "Cache-Control: no-store\r\n" +
            "Referrer-Policy: no-referrer\r\n" +
            "Cross-Origin-Resource-Policy: same-origin\r\n" +
            (isDocument ? "Content-Security-Policy: " +
                OfflineViewerAssets.ContentSecurityPolicy + "\r\n" : ""),
            bytes);

    internal static OfflineWebResponse Denied() =>
        new(false, 403,
            "Content-Type: text/plain; charset=utf-8\r\n" +
            "X-Content-Type-Options: nosniff\r\nCache-Control: no-store\r\n" +
            "Content-Security-Policy: default-src 'none'; connect-src 'none'\r\n",
            Array.Empty<byte>());
}
