using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CircuitWeave.Studio.WebContentSecurity;

/// <summary>
/// An integration contract, NOT a WebView2 control or automatic permission grant.
/// Host must bind the virtual host exclusively to immutable, packaged assets and
/// block all other WebView2 navigations, resource requests, popups and downloads.
/// </summary>
public static class WebContentIsolationPolicy
{
    public const string VirtualHost = "cwstudio-assets.example";
    public const string Origin = "https://" + VirtualHost;
    public const string EntryUrl = Origin + "/index.html";
    public const string MessageSchema = "cwstudio.webview-message/v1";

    // Also embedded verbatim in Assets/index.html. No inline/eval, networking, images or frames.
    public const string ContentSecurityPolicy =
        "default-src 'none'; base-uri 'none'; form-action 'none'; " +
        "script-src 'self'; style-src 'self'; img-src 'none'; font-src 'none'; " +
        "connect-src 'none'; object-src 'none'; frame-src 'none'; worker-src 'none'; " +
        "media-src 'none'; navigate-to 'none'";

    /// <summary>Deterministic CSP builder: never accepts user-supplied origins or directives.</summary>
    public static string BuildContentSecurityPolicy() => ContentSecurityPolicy;

    private static readonly HashSet<string> AssetPaths = new(StringComparer.Ordinal)
    {
        "index.html", "viewer.js", "viewer.css"
    };

    public static bool IsAllowedOrigin(string? origin) =>
        string.Equals(origin, Origin, StringComparison.Ordinal);

    public static bool IsAllowedDocumentSource(string? source) =>
        string.Equals(source, EntryUrl, StringComparison.Ordinal);

    public static bool IsAllowedNavigation(string? url) =>
        IsAllowedDocumentSource(url);

    public static bool IsAllowedResourceRequest(string? url) =>
        url is not null && AssetPaths.Any(path =>
            string.Equals(url, Origin + "/" + path, StringComparison.Ordinal));

    /// <summary>Read only known embedded assets; never resolve paths from project metadata.</summary>
    public static byte[]? ReadBundledAsset(string? path)
    {
        if (path is null || !AssetPaths.Contains(path)) return null;
        var resource = typeof(WebContentIsolationPolicy).Assembly.GetManifestResourceStream(
            "CircuitWeave.Studio.WebContentSecurity.Assets." + path);
        if (resource is null) return null;
        using (resource)
        using (var destination = new MemoryStream())
        {
            resource.CopyTo(destination);
            if (destination.Length > 64 * 1024) return null;
            return destination.ToArray();
        }
    }

    /// <summary>Host -> bundled viewer. Accepts only a SanitizedSvg capability.</summary>
    public static string CreateRenderMessage(SanitizedSvg document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return JsonSerializer.Serialize(new
        {
            schemaVersion = MessageSchema,
            type = "renderSvg",
            svg = document.Markup
        });
    }
}

/// <summary>
/// Validate a WebView2 WebMessageReceived.Source URL, not merely a caller-supplied
/// origin claim inside JSON. Only selected, previously sanitized node IDs may cross.
/// </summary>
public static class WebViewMessageValidator
{
    private const int MaxMessageBytes = 4096;
    private static readonly Regex NodeId = new(
        @"\A[A-Za-z_][A-Za-z0-9_.:-]{0,127}\z",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromMilliseconds(100));

    public static bool TryValidateSelection(
        string? documentSource, string? messageJson, SanitizedSvg? document,
        out string? graphNodeId)
    {
        graphNodeId = null;
        if (!WebContentIsolationPolicy.IsAllowedDocumentSource(documentSource) ||
            messageJson is null || document is null || messageJson.Length > MaxMessageBytes)
            return false;

        try
        {
            if (new UTF8Encoding(false, true).GetByteCount(messageJson) > MaxMessageBytes)
                return false;
            using var json = JsonDocument.Parse(messageJson, new JsonDocumentOptions
            {
                MaxDepth = 4, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow
            });
            if (json.RootElement.ValueKind != JsonValueKind.Object) return false;

            string? schema = null, type = null, id = null;
            int fields = 0;
            foreach (var property in json.RootElement.EnumerateObject())
            {
                if (++fields > 3 || property.Value.ValueKind != JsonValueKind.String)
                    return false;
                switch (property.Name)
                {
                    case "schemaVersion" when schema is null: schema = property.Value.GetString(); break;
                    case "type" when type is null: type = property.Value.GetString(); break;
                    case "graphNodeId" when id is null: id = property.Value.GetString(); break;
                    default: return false; // duplicate or unknown JSON keys
                }
            }
            if (fields != 3 || schema != WebContentIsolationPolicy.MessageSchema ||
                type != "graphNodeSelected" || id is null || !NodeId.IsMatch(id) ||
                !document.GraphNodeIds.Contains(id))
                return false;

            graphNodeId = id;
            return true;
        }
        catch (JsonException) { return false; }
        catch (ArgumentException) { return false; }
    }
}
