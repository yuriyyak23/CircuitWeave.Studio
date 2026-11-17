// SPDX-License-Identifier: GPL-3.0-only
using System.Text;
using System.Text.Json;
using CircuitWeave.Studio.WebContentSecurity;
using CircuitWeave.Studio.WebContentSecurity.External;
using CircuitWeave.Studio.WebContentSecurity.External.OfflineHost;

static class Program
{
    private static int _checks;
    private const string GoodSvg = """
        <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 50 30">
          <g id="alu_0" class="node"><rect width="25" height="20" fill="white"/></g>
          <g id="edge_0" class="edge"><path d="M0 0L10 10"/></g>
        </svg>
        """;
    private static readonly string Snapshot = new('a', 64);

    static int Main()
    {
        var sanitizer = new SvgSanitizer();
        var clean = sanitizer.TrySanitize(GoodSvg);
        Check(clean.Accepted && clean.Document is not null, "safe SVG accepted");

        foreach (var hostile in new[]
        {
            "<svg xmlns=\"http://www.w3.org/2000/svg\"><script>alert(1)</script></svg>",
            "<svg xmlns=\"http://www.w3.org/2000/svg\"><foreignObject/></svg>",
            "<svg xmlns=\"http://www.w3.org/2000/svg\" onload=\"alert(1)\"/>",
            "<svg xmlns=\"http://www.w3.org/2000/svg\"><a href=\"https://evil.invalid\"/></svg>",
            "<svg xmlns=\"http://www.w3.org/2000/svg\"><g style=\"background:url(https://evil.invalid)\"/></svg>",
            "<!DOCTYPE svg [<!ENTITY x SYSTEM \"file:///etc/passwd\">]><svg xmlns=\"http://www.w3.org/2000/svg\"/>"
        })
            Check(!sanitizer.TrySanitize(hostile).Accepted, "XSS, SVG and XML injection rejected");

        Throws<InvalidOperationException>(() =>
            OfflineViewerSession.OpenApproved(clean.Document!, Snapshot, false),
            "no automatic host launch");
        Throws<ArgumentException>(() =>
            OfflineViewerSession.OpenApproved(clean.Document!, "PASS", true),
            "no arbitrary snapshot digest");
        using var session = OfflineViewerSession.OpenApproved(clean.Document!, Snapshot, true);
        Check(session.AssetDigest.Length == 64 && session.ArtifactDigest.Length == 64,
            "bundle and artifact digests are bound");
        Check(session.RequiredProfileName == "cwstudio-offline-" + session.SessionId &&
              session.RequiredProfileName.Length <= 64,
            "session-bound InPrivate profile name is valid and bounded");
        Check(!OfflineWebView2Host.HasApprovedProfile(null, session.RequiredProfileName) &&
              !OfflineWebView2Host.HasApprovedProfile(new object(), session.RequiredProfileName),
            "missing or uninspectable browser profile refused");
        Check(!OfflineWebView2Host.HasApprovedProfile(new FakeProfile
            { ProfileName = session.RequiredProfileName, IsInPrivateModeEnabled = false },
            session.RequiredProfileName), "persistent browser profile refused");
        Check(!OfflineWebView2Host.HasApprovedProfile(new FakeProfile
            { ProfileName = "cwstudio-offline-other", IsInPrivateModeEnabled = true },
            session.RequiredProfileName), "cross-session InPrivate profile refused");
        Check(OfflineWebView2Host.HasApprovedProfile(new FakeProfile
            { ProfileName = session.RequiredProfileName, IsInPrivateModeEnabled = true },
            session.RequiredProfileName), "matching session-bound InPrivate profile admission");
        Check(session.EntryUrl != WebContentIsolationPolicy.EntryUrl,
            "separate origin is not globally approved");
        Check(WebContentIsolationPolicy.BuildContentSecurityPolicy().Contains("connect-src 'none'"),
            "global CSP remains strict");
        Check(OfflineViewerAssets.ContentSecurityPolicy.Contains("connect-src 'none'") &&
              OfflineViewerAssets.ContentSecurityPolicy.Contains("script-src 'self'") &&
              !OfflineViewerAssets.ContentSecurityPolicy.Contains("unsafe-inline") &&
              !OfflineViewerAssets.ContentSecurityPolicy.Contains("unsafe-eval") &&
              OfflineViewerAssets.ContentSecurityPolicy.Contains("frame-ancestors 'none'") &&
              !OfflineViewerAssets.ContentSecurityPolicy.Contains("http:") &&
              !OfflineViewerAssets.ContentSecurityPolicy.Contains("https:"),
            "no CSP expansion/eval/network");

        var goodResponse = session.Respond(session.EntryUrl, "GET");
        Check(goodResponse.Allowed && goodResponse.StatusCode == 200 &&
              goodResponse.Headers.Contains("Content-Security-Policy: ") &&
              goodResponse.Headers.Contains("X-Content-Type-Options: nosniff") &&
              goodResponse.Headers.Contains("Cache-Control: no-store"),
            "HTML served with security headers");
        var html = ReadBody(goodResponse);
        Check(html.Contains("data-session-id=\"" + session.SessionId) &&
              html.Contains("data-snapshot-digest=\"" + Snapshot) &&
              html.Contains("data-asset-digest=\"" + session.AssetDigest) &&
              html.Contains("alu_0") &&
              !html.Contains("evil.invalid"),
            "HTML includes exact approved snapshot and clean content");
        Check(session.Respond(OfflineViewerAssets.ScriptUrl, "GET").Allowed &&
              session.Respond(OfflineViewerAssets.StyleUrl, "GET").Allowed,
            "only the authored script and CSS are served");

        var forbiddenUrls = new[]
        {
            "https://evil.invalid/", "http://cwstudio-offline.example/index.html",
            "file:///C:/Windows/win.ini", "data:text/html,<script>alert(1)</script>",
            "javascript:alert(1)", "about:blank", "https://cwstudio-offline.example/",
            "https://cwstudio-offline.example/../secret",
            "https://cwstudio-offline.example/%69ndex.html",
            "https://cwstudio-offline.example/index.html?x=1",
            "https://cwstudio-offline.example/index.html#frag",
            "https://cwstudio-offline.example/secret",
            "https://cwstudio-offline.example/viewer.js/../index.html",
            "https://cwstudio-offline.example:443/index.html",
            "https://CWSTUDIO-OFFLINE.EXAMPLE/index.html",
            "\\\\server\\share\\evil.svg", "/etc/passwd"
        };
        foreach (var url in forbiddenUrls)
        {
            Check(!session.AllowsTopLevelNavigation(url), "foreign navigation blocked: " + url);
            var blocked = session.Respond(url, "GET");
            Check(!blocked.Allowed && blocked.StatusCode == 403 &&
                  blocked.OpenBody().Length == 0,
                "foreign or untrusted resource blocked: " + url);
        }
        foreach (var method in new[] { "POST", "HEAD", "OPTIONS", "get", "" })
            Check(!session.Respond(session.EntryUrl, method).Allowed,
                "non-exact GET denied");
        Check(!session.AllowsFrameNavigation(session.EntryUrl) &&
              !session.AllowsPopup(session.EntryUrl) &&
              !session.AllowsDownload(session.EntryUrl) &&
              !session.AllowsPermission("clipboard-read"),
            "frame/popup/download/permissions closed");

        string Message(string id = "alu_0", string? schema = null,
            string? asset = null, string? snapshot = null, string? artifact = null,
            string? token = null, string? viewer = null) => JsonSerializer.Serialize(new
        {
            schemaVersion = schema ?? OfflineViewerAssets.MessageSchema,
            viewerId = viewer ?? OfflineViewerAssets.ViewerId,
            snapshotDigest = snapshot ?? Snapshot,
            artifactDigest = artifact ?? session.ArtifactDigest,
            assetDigest = asset ?? session.AssetDigest,
            sessionId = token ?? session.SessionId,
            elementId = id
        });

        Check(session.TryReceiveSelection(session.EntryUrl, Message(), Snapshot, out var allowed) &&
              allowed?.ElementId == "alu_0" && allowed.SessionId == session.SessionId,
            "exact graph selection accepted");
        var verifier = new OfflineViewerMessageVerifier(session);
        Check(allowed is not null &&
              verifier.IsAllowed(allowed, session.EntryUrl, Snapshot),
            "scaffold verifier bound to session");
        Check(!verifier.IsAllowed(allowed!, OfflineViewerAssets.Origin, Snapshot),
            "origin string alone is not a document source");

        void Refuse(string label, string? src, string? json, string? current = null)
        {
            Check(!session.TryReceiveSelection(src, json, current ?? Snapshot, out var result) &&
                  result is null, label);
        }

        Refuse("forged selection ID", session.EntryUrl, Message(id: "nonexistent"));
        Refuse("edge is not node", session.EntryUrl, Message(id: "edge_0"));
        Refuse("XSS element ID", session.EntryUrl, Message(id: "<img onerror=alert(1)>"));
        Refuse("foreign event Source", "https://evil.invalid/index.html", Message());
        Refuse("different same-origin document", OfflineViewerAssets.ScriptUrl, Message());
        Refuse("missing source", null, Message());
        Refuse("stale current snapshot", session.EntryUrl, Message(), new string('b', 64));
        Refuse("forged JSON snapshot", session.EntryUrl, Message(snapshot: new string('b', 64)));
        Refuse("forged artifact digest", session.EntryUrl, Message(artifact: new string('f', 64)));
        Refuse("forged asset digest", session.EntryUrl, Message(asset: new string('f', 64)));
        Refuse("forged session token", session.EntryUrl, Message(token: new string('0', 32)));
        Refuse("viewer substitution", session.EntryUrl, Message(viewer: "rohd-wave"));
        Refuse("schema substitution", session.EntryUrl, Message(schema: "v0"));
        Refuse("oversized postMessage", session.EntryUrl, new string('x', 1025));
        Refuse("unicode bytes oversized", session.EntryUrl, "\"" + new string('界', 600) + "\"");
        Refuse("malformed json", session.EntryUrl, "{");
        Refuse("array payload", session.EntryUrl, "[]");
        Refuse("unexpected extra field", session.EntryUrl,
            Message().Replace("}", ",\"approved\":true}"));
        Refuse("duplicate field", session.EntryUrl,
            Message().Replace("}", ",\"elementId\":\"alu_0\"}"));
        Refuse("type confusion", session.EntryUrl,
            Message().Replace("\"elementId\":\"alu_0\"", "\"elementId\":42"));
        Refuse("trailing comma", session.EntryUrl, Message().Replace("}", ",}"));
        Refuse("JSON comments", session.EntryUrl, Message() + "/* spoof */");
        Throws<NotSupportedException>(() => OfflineWebView2Host.Attach(
            new object(), session, () => Snapshot, _ => { },
            new string('0', 64), "0.0.0", true),
            "untrusted WebView2 facade refused");
        Throws<InvalidOperationException>(() => OfflineWebView2Host.Attach(
            new object(), session, () => Snapshot, _ => { },
            new string('0', 64), "0.0.0", false),
            "WebView2 approval refused");

        session.Close(); // project/snapshot switched
        Refuse("replayed selection after close", session.EntryUrl, Message());
        Check(!session.Respond(session.EntryUrl, "GET").Allowed &&
              !session.AllowsTopLevelNavigation(session.EntryUrl) &&
              !verifier.IsAllowed(allowed!, session.EntryUrl, Snapshot),
            "closed session never serves content nor selects");
        Throws<InvalidOperationException>(() => OfflineViewerAssets.DocumentBytes(session),
            "closed session cannot bypass HTTP denial by requesting HTML bytes directly");
        Console.WriteLine("EXT09 offline security smoke PASS: " + _checks +
            " assertions; real WinUI WebView2 integration NOT RUN.");
        return 0;
    }

    private sealed class FakeProfile
    {
        public bool IsInPrivateModeEnabled { get; init; }
        public string ProfileName { get; init; } = string.Empty;
    }

    private static string ReadBody(OfflineWebResponse response)
    {
        using var body = response.OpenBody();
        using var reader = new StreamReader(body, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static void Check(bool passed, string label)
    {
        _checks++;
        if (!passed) throw new Exception("EXT09 FAIL: " + label);
    }

    private static void Throws<T>(Action action, string label) where T : Exception
    {
        try { action(); }
        catch (T) { Check(true, label); return; }
        throw new Exception("EXT09 FAIL: " + label);
    }
}
