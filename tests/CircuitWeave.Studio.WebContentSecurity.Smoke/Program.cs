using System.Diagnostics;
using System.Text;
using CircuitWeave.Studio.WebContentSecurity;

static class Program
{
    private static int _assertions;

    private const string Graphviz = """
        <?xml version="1.0" encoding="UTF-8"?>
        <svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink"
             width="130pt" height="60pt" viewBox="0 0 130 60">
          <!-- DTD-free, Graphviz-shaped fixture -->
          <g id="graph0" class="graph" transform="scale(1 1) rotate(0)">
            <g id="node1" class="node">
              <title>alu.add</title><ellipse fill="none" stroke="black" cx="60" cy="30" rx="45" ry="20"/>
              <text x="60" y="35" font-family="Times,serif" font-size="14" text-anchor="middle">Add &amp; carry</text>
            </g>
            <g id="edge1" class="edge"><path d="M0,0 C12,3 24,3 36,0" stroke="black" fill="none"/></g>
          </g>
        </svg>
        """;

    private const string Netlistsvg = """
        <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 300 120">
          <g class="node" id="cell_alu" transform="translate(10,20)">
            <rect x="0" y="0" width="100" height="50" fill="#ffffff" stroke="#222222"/>
            <text x="8" y="27" font-family="Arial" font-size="12">ALU &lt;cell&gt;</text>
            <path d="M100 24L150 24" fill="none" stroke="blue"/>
          </g>
          <g class="node" id="net_sum"><polygon points="180,10 200,20 180,30" fill="none" stroke="black"/></g>
        </svg>
        """;

    private static void Main()
    {
        var sanitizer = new SvgSanitizer();
        var graph = Accepted(sanitizer, Graphviz, "Graphviz");
        var netlist = Accepted(sanitizer, Netlistsvg, "netlistsvg");
        Check(graph.GraphNodeIds.Contains("node1"), "graph node extracted");
        Check(!graph.GraphNodeIds.Contains("graph0"), "group not selectable");
        // Regression: IReadOnlySet over HashSet was mutable via an interface downcast.
        // Some read-only collections expose a mutating interface but throw on writes.
        // Test the security invariant, not the particular interface implementation.
        var baselineNodeCount = graph.GraphNodeIds.Count;
        if (graph.GraphNodeIds is ISet<string> mutableInterface)
        {
            try { mutableInterface.Add("forged"); }
            catch (NotSupportedException) { /* immutable implementation */ }
        }
        Check(graph.GraphNodeIds.Count == baselineNodeCount &&
              !graph.GraphNodeIds.Contains("forged"), "selection authorization cannot be mutated");
        Check(!WebViewMessageValidator.TryValidateSelection(
            WebContentIsolationPolicy.EntryUrl,
            """{"schemaVersion":"cwstudio.webview-message/v1","type":"graphNodeSelected","graphNodeId":"forged"}""",
            graph, out _), "forged node ID rejected");
        Check(netlist.GraphNodeIds.SetEquals(new[] { "cell_alu", "net_sum" }), "netlist IDs");
        var spaced = Accepted(sanitizer,
            Svg("<g id=\"tabbed\" class=\"node&#x9;highlight\"><rect width=\"2\" height=\"2\"/></g>"),
            "XML whitespace-delimited SVG class");
        Check(spaced.GraphNodeIds.Contains("tabbed"), "node class honors XML whitespace");
        Check(!graph.Markup.Contains("<!--", StringComparison.Ordinal), "comments stripped");
        Check(!graph.Markup.Contains("xmlns:xlink", StringComparison.Ordinal), "unused namespace stripped");
        Check(graph.Markup.Contains("Add &amp; carry", StringComparison.Ordinal), "safe text escape");
        Check(netlist.Markup.Contains("ALU &lt;cell&gt;", StringComparison.Ordinal), "netlist escape");

        var valid = $$"""{"schemaVersion":"{{WebContentIsolationPolicy.MessageSchema}}","type":"graphNodeSelected","graphNodeId":"node1"}""";
        Check(WebViewMessageValidator.TryValidateSelection(WebContentIsolationPolicy.EntryUrl, valid, graph, out var id)
              && id == "node1", "valid selection");
        Check(!WebViewMessageValidator.TryValidateSelection(WebContentIsolationPolicy.Origin, valid, graph, out _),
              "origin alone denied");

        var negative = new (string Label, string Xml)[]
        {
            ("script", Svg("<script>alert(1)</script>")),
            ("onload", Svg("<g onload=\"alert(1)\"/>")),
            ("foreignObject", Svg("<foreignObject/>")),
            ("xlink internal href", "<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"http://www.w3.org/1999/xlink\"><g xlink:href=\"#x\"/></svg>"),
            ("xlink remote", "<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"http://www.w3.org/1999/xlink\"><g xlink:href=\"https://evil.invalid\"/></svg>"),
            ("external href", Svg("<a href=\"https://evil.invalid\"/>")),
            ("data URI", Svg("<image href=\"data:image/svg+xml;base64,PHNjcmlwdD4=\"/>")),
            ("base64 script", Svg("<g style=\"background:url(data:text/html;base64,PHNjcmlwdD4=)\"/>")),
            ("javascript URI", Svg("<a href=\"javascript:alert(1)\"/>")),
            ("file URI", Svg("<image href=\"file:///etc/passwd\"/>")),
            ("CSS import", Svg("<style>@import url(https://evil.invalid/x.css)</style>")),
            ("CSS url", Svg("<rect width=\"3\" height=\"3\" fill=\"url(https://evil.invalid/paint)\"/>")),
            ("inline style", Svg("<g style=\"fill:red\"/>")),
            ("DTD XXE", "<!DOCTYPE svg [<!ENTITY xxe SYSTEM \"file:///etc/passwd\">]>" + Svg("<text>&xxe;</text>")),
            ("external DTD", "<!DOCTYPE svg SYSTEM \"https://evil.invalid/svg.dtd\">" + Svg("<g/>")),
            ("processing instruction", "<?xml-stylesheet href=\"https://evil.invalid/x\"?>" + Svg("<g/>")),
            ("image", Svg("<image width=\"30\" height=\"20\"/>")),
            ("use", Svg("<use href=\"#x\"/>")),
            ("animate", Svg("<animate attributeName=\"x\" values=\"0;100\"/>")),
            ("unbound prefix", Svg("<g foo:href=\"x\"/>")),
            ("different namespace", "<svg xmlns=\"http://evil.invalid\"><g/></svg>"),
            ("bad XML", Svg("<g>")),
            ("non-text content", Svg("<g>script</g>")),
            ("duplicate node id", Svg("<g class=\"node\" id=\"node1\"/><g class=\"node\" id=\"node1\"/>")),
            ("long id", Svg("<g id=\"" + new string('x', 200) + "\"/>"))
        };
        foreach (var (label, xml) in negative) Rejected(sanitizer, xml, label);

        Rejected(sanitizer, Svg(string.Concat(Enumerable.Repeat("<g>", 50)) +
                  string.Concat(Enumerable.Repeat("</g>", 50))), "deep XML");
        Rejected(sanitizer, new string('x', 512 * 1024 + 1), "oversized bytes");
        var smallBudget = new SvgSanitizer(new SvgLimits { MaxUtf8Bytes = 350 });
        var expandingCdata = Svg("<text><![CDATA[" + new string('&', 180) + "]]></text>");
        var overflow = smallBudget.TrySanitize(expandingCdata);
        Check(!overflow.Accepted && overflow.Document is null &&
              overflow.Reason == "output-byte-budget", "CDATA reserialization byte expansion denied");
        var shortCircuit = smallBudget.TrySanitize(new string('x', 10_000));
        Check(!shortCircuit.Accepted && shortCircuit.Reason == "byte-budget" &&
              shortCircuit.NodeCount == 0, "large string rejected before XML parse");
        Rejected(new SvgSanitizer(new SvgLimits { MaxNodes = 30 }),
                 Svg(string.Concat(Enumerable.Repeat("<rect x=\"1\" y=\"2\" width=\"3\" height=\"4\"/>", 50))),
                 "nodes budget");
        Rejected(new SvgSanitizer(new SvgLimits { MaxAttributesPerElement = 2 }),
                 Netlistsvg, "attribute budget");
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        bool cancelled = false;
        try { sanitizer.TrySanitize(Graphviz, cts.Token); }
        catch (OperationCanceledException) { cancelled = true; }
        Check(cancelled, "cancellation");

        var badMessages = new (string Label, string Source, string Json)[]
        {
            ("cross-origin", "https://evil.invalid/index.html", valid),
            ("lookalike", "https://cwstudio-assets.example.evil.invalid/index.html", valid),
            ("port", "https://cwstudio-assets.example:443/index.html", valid),
            ("query", WebContentIsolationPolicy.EntryUrl + "?x=1", valid),
            ("fragment", WebContentIsolationPolicy.EntryUrl + "#x", valid),
            ("unseen ID", WebContentIsolationPolicy.EntryUrl, valid.Replace("node1", "unknown", StringComparison.Ordinal)),
            ("version", WebContentIsolationPolicy.EntryUrl, valid.Replace(WebContentIsolationPolicy.MessageSchema, "v2", StringComparison.Ordinal)),
            ("type", WebContentIsolationPolicy.EntryUrl, valid.Replace("graphNodeSelected", "execute", StringComparison.Ordinal)),
            ("duplicate property", WebContentIsolationPolicy.EntryUrl, """{"schemaVersion":"cwstudio.webview-message/v1","type":"graphNodeSelected","graphNodeId":"node1","graphNodeId":"node1"}"""),
            ("extra field", WebContentIsolationPolicy.EntryUrl, """{"schemaVersion":"cwstudio.webview-message/v1","type":"graphNodeSelected","graphNodeId":"node1","cmd":"launch"}"""),
            ("non-string", WebContentIsolationPolicy.EntryUrl, """{"schemaVersion":"cwstudio.webview-message/v1","type":"graphNodeSelected","graphNodeId":5}"""),
            ("malformed", WebContentIsolationPolicy.EntryUrl, "{"),
            ("too long", WebContentIsolationPolicy.EntryUrl, new string('x', 4097)),
            ("trailing", WebContentIsolationPolicy.EntryUrl, valid + "{}")
        };
        foreach (var (label, source, json) in badMessages)
            Check(!WebViewMessageValidator.TryValidateSelection(source, json, graph, out _),
                  "bad message " + label);
        Check(!WebViewMessageValidator.TryValidateSelection(WebContentIsolationPolicy.EntryUrl, valid, netlist, out _),
              "document-bound IDs");

        Check(WebContentIsolationPolicy.IsAllowedOrigin(WebContentIsolationPolicy.Origin), "exact origin");
        Check(!WebContentIsolationPolicy.IsAllowedOrigin(WebContentIsolationPolicy.Origin + "/"), "origin slash");
        Check(!WebContentIsolationPolicy.IsAllowedOrigin("http://cwstudio-assets.example"), "http origin");
        Check(WebContentIsolationPolicy.IsAllowedNavigation(WebContentIsolationPolicy.EntryUrl), "entry URL");
        foreach (var navigation in new[] { "https://evil.invalid", "file:///x", "javascript:alert(1)",
                                          "data:text/html,x", WebContentIsolationPolicy.Origin + "/viewer.js" })
            Check(!WebContentIsolationPolicy.IsAllowedNavigation(navigation), "bad navigation");

        foreach (var asset in new[] { "index.html", "viewer.js", "viewer.css" })
        {
            Check(WebContentIsolationPolicy.IsAllowedResourceRequest(WebContentIsolationPolicy.Origin + "/" + asset), "known resource " + asset);
            Check(WebContentIsolationPolicy.ReadBundledAsset(asset) is { Length: > 0 }, "embedded " + asset);
        }
        foreach (var path in new[] { "../index.html", "/index.html", "INDEX.html", "https://evil.invalid/x", "evil.js" })
            Check(WebContentIsolationPolicy.ReadBundledAsset(path) is null, "unknown asset " + path);
        Check(!WebContentIsolationPolicy.IsAllowedResourceRequest(WebContentIsolationPolicy.Origin + "/%2e%2e/index.html"), "traversal URL");
        Check(!WebContentIsolationPolicy.IsAllowedResourceRequest(WebContentIsolationPolicy.Origin + "/viewer.js?x=1"), "resource query");
        Check(!WebContentIsolationPolicy.IsAllowedResourceRequest("https://evil.invalid/viewer.js"), "remote request");

        var html = Encoding.UTF8.GetString(WebContentIsolationPolicy.ReadBundledAsset("index.html")!);
        var js = Encoding.UTF8.GetString(WebContentIsolationPolicy.ReadBundledAsset("viewer.js")!);
        Check(html.Contains(WebContentIsolationPolicy.BuildContentSecurityPolicy(), StringComparison.Ordinal), "CSP matches bundle");
        Check(html.Contains("src=\"viewer.js\"", StringComparison.Ordinal) &&
              html.Contains("href=\"viewer.css\"", StringComparison.Ordinal), "bundled references");
        Check(!js.Contains("innerHTML", StringComparison.Ordinal), "no raw HTML insertion");
        Check(!js.Contains("eval(", StringComparison.Ordinal), "no eval");
        Check(js.Contains("document.importNode", StringComparison.Ordinal), "DOM insertion");
        Check(js.Contains("validateSvgTree(", StringComparison.Ordinal), "DOM subtree validation exists");
        Check(js.Contains("canvas.replaceChildren();", StringComparison.Ordinal),
              "render clears stale document before validation");

        var render = WebContentIsolationPolicy.CreateRenderMessage(graph);
        Check(render.Contains("renderSvg", StringComparison.Ordinal), "render packet");
        Check(!WebViewMessageValidator.TryValidateSelection(WebContentIsolationPolicy.EntryUrl, render, graph, out _),
              "outbound not accepted as inbound");

        const int iterations = 100;
        var timing = Stopwatch.StartNew();
        for (var i = 0; i < iterations; i++)
            Check(sanitizer.TrySanitize(Graphviz).Accepted, "performance fixture");
        timing.Stop();
        Console.WriteLine($"S16 smoke PASS: {_assertions} assertions. Sanitizer: " +
                          $"{timing.Elapsed.TotalMilliseconds / iterations:F3} ms/op " +
                          "(100 samples; not a WebView2 renderer benchmark).");
    }

    private static string Svg(string content) =>
        "<svg xmlns=\"http://www.w3.org/2000/svg\">" + content + "</svg>";

    private static SanitizedSvg Accepted(SvgSanitizer sanitizer, string xml, string label)
    {
        var result = sanitizer.TrySanitize(xml);
        Check(result.Accepted && result.Document is not null, label + " " + result.Reason);
        Check(result.NodeCount > 0 && result.Elapsed >= TimeSpan.Zero, label + " measured");
        return result.Document!;
    }

    private static void Rejected(SvgSanitizer sanitizer, string xml, string label)
    {
        var result = sanitizer.TrySanitize(xml);
        Check(!result.Accepted && result.Document is null, "SVG reject " + label);
    }

    private static void Check(bool condition, string label)
    {
        _assertions++;
        if (!condition) throw new InvalidOperationException("S16 assertion: " + label);
    }
}
