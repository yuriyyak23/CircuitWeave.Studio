// SPDX-License-Identifier: GPL-3.0-only
// First-party, source-embedded offline assets; no disk paths, Flutter build or external bundles.
using System.Security.Cryptography;
using System.Text;

namespace CircuitWeave.Studio.WebContentSecurity.External.OfflineHost;

public static class OfflineViewerAssets
{
    public const string ViewerId = "static-sanitized-svg";
    public const string MessageSchema = "cwstudio.offline-selection/v1";
    public const string Origin = "https://cwstudio-offline.example";
    public const string EntryUrl = Origin + "/index.html";
    public const string ScriptUrl = Origin + "/viewer.js";
    public const string StyleUrl = Origin + "/viewer.css";

    // The global WebContentIsolationPolicy is deliberately untouched.
    // No remote, inline, eval, wasm, workers, frames, fonts or image requests.
    public const string ContentSecurityPolicy =
        "default-src 'none'; base-uri 'none'; form-action 'none'; " +
        "script-src 'self'; style-src 'self'; img-src 'none'; font-src 'none'; " +
        "connect-src 'none'; object-src 'none'; frame-src 'none'; worker-src 'none'; " +
        "media-src 'none'; manifest-src 'none'; frame-ancestors 'none'; navigate-to 'none'";

    private const string HtmlBeforeSvg = """
        <!doctype html>
        <html lang="en"><head><meta charset="utf-8">
        <meta name="referrer" content="no-referrer">
        <meta name="viewport" content="width=device-width,initial-scale=1">
        <title>CircuitWeave — read-only SVG</title>
        <link rel="stylesheet" href="/viewer.css"></head>
        <body><main id="viewer" aria-label="Sanitized schematic" data-session-id="
        """;

    private const string HtmlAfterSvg = """
        </main><script src="/viewer.js" defer></script></body></html>
        """;

    private const string JavaScript = """
        (() => {
          "use strict";
          const root = document.getElementById("viewer");
          const bridge = globalThis.chrome?.webview;
          if (!root || !bridge || typeof bridge.postMessage !== "function") return;
          root.addEventListener("click", event => {
            const target = event.target;
            if (!(target instanceof Element)) return;
            const node = target.closest("g.node[id]");
            if (!node || !root.contains(node)) return;
            bridge.postMessage({
              schemaVersion: "cwstudio.offline-selection/v1",
              viewerId: "static-sanitized-svg",
              snapshotDigest: root.dataset.snapshotDigest,
              artifactDigest: root.dataset.artifactDigest,
              assetDigest: root.dataset.assetDigest,
              sessionId: root.dataset.sessionId,
              elementId: node.getAttribute("id")
            });
          });
        })();
        """;

    private const string Css = """
        :root { color-scheme: light dark; }
        html, body { padding: 0; margin: 0; overflow: auto; }
        main { padding: 12px; }
        svg { max-width: 100%; height: auto; }
        g.node { cursor: pointer; }
        """;

    // Digest identifies exact first-party template/script/style bytes, not external tools.
    public static string BundleSha256 { get; } = Sha256(
        HtmlBeforeSvg + "\n" + HtmlAfterSvg + "\n" + JavaScript + "\n" + Css);

    public static byte[] ScriptBytes() => Encoding.UTF8.GetBytes(JavaScript);
    public static byte[] StyleBytes() => Encoding.UTF8.GetBytes(Css);

    public static byte[] DocumentBytes(OfflineViewerSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (!session.IsActive)
            throw new InvalidOperationException("Closed offline sessions cannot expose document bytes.");
        // All interpolated fields except Markup are validated lowercase hex. Markup
        // is exclusively issued by SvgSanitizer (not an arbitrary string/HTML).
        var html = HtmlBeforeSvg + session.SessionId +
            "\" data-snapshot-digest=\"" + session.SnapshotDigest +
            "\" data-artifact-digest=\"" + session.ArtifactDigest +
            "\" data-asset-digest=\"" + BundleSha256 + "\">" +
            session.Document.Markup + HtmlAfterSvg;
        return Encoding.UTF8.GetBytes(html);
    }

    public static string Sha256(string source) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(source)))
            .ToLowerInvariant();
}
