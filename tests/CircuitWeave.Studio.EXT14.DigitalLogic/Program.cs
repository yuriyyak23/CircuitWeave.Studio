// SPDX-License-Identifier: GPL-3.0-only
using System.Text.Json;
using CircuitWeave.Studio.WebContentSecurity;
using CircuitWeave.Studio.WebContentSecurity.External.DigitalLogic;

var adapter = new WaveJsonTimingIllustrator();
var assertions = 0;

void Check(bool condition, string label)
{
    assertions++;
    if (!condition)
        throw new InvalidOperationException("EXT14 FAIL: " + label);
}

void Deny(string? input, string label)
{
    var result = adapter.TryRender(input);
    Check(!result.Accepted, label + ": refused");
    Check(result.Svg is null, label + ": never returns partial SVG");
    Check(result.TrustLabel == "candidate illustration", label + ": trust level");
    Check(!result.IsSimulationEvidence && !result.IsLogicEquivalenceEvidence,
        label + ": no evidence");
}

var andGate = """
    {"signal":[
      {"name":"A","wave":"0011"},
      {"name":"B","wave":"0101"},
      {"name":"Y = A & B","wave":"0001"}
    ]}
    """;
var positive = adapter.TryRender(andGate);
Check(positive.Accepted && positive.Svg is not null && positive.Reason == "accepted",
    "known small AND illustration accepted");
Check(positive.TrustLabel == "candidate illustration", "accepted status is candidate");
Check(!positive.IsSimulationEvidence && !positive.IsLogicEquivalenceEvidence,
    "not simulation or equivalence");
var svg = positive.Svg!.Markup;
Check(svg.Contains("Y = A &amp; B", StringComparison.Ordinal), "text XML-escaped");
Check(svg.Contains("<svg ", StringComparison.Ordinal), "SVG created");
Check(svg.Contains("<line ", StringComparison.Ordinal), "wave segments created");
Check(!svg.Contains("<script", StringComparison.OrdinalIgnoreCase), "no script");
Check(!svg.Contains("<style", StringComparison.OrdinalIgnoreCase), "no inline styles");
Check(!svg.Contains("<use", StringComparison.OrdinalIgnoreCase), "no resource references");
Check(!svg.Contains("http://", StringComparison.OrdinalIgnoreCase) ||
      svg.Contains("http://www.w3.org/2000/svg", StringComparison.Ordinal),
      "SVG namespace only");
Check(positive.Svg.GraphNodeIds.Count == 0, "illustration grants no graph selection");
var outbound = WebContentIsolationPolicy.CreateRenderMessage(positive.Svg);
using (var packet = JsonDocument.Parse(outbound))
{
    Check(packet.RootElement.GetProperty("type").GetString() == "renderSvg",
        "compatible with existing sanitized SVG outbound transport");
    Check(packet.RootElement.GetProperty("svg").GetString() == svg,
        "transport carries precisely sanitized SVG");
}
Check(WebContentIsolationPolicy.ContentSecurityPolicy.Contains("connect-src 'none'",
    StringComparison.Ordinal), "current restrictive CSP retained");
Check(WebContentIsolationPolicy.ContentSecurityPolicy.Contains("script-src 'self'",
    StringComparison.Ordinal), "no remote scripts");

var inj = adapter.TryRender("""{"signal":[{"name":"<script>alert(1)</script>","wave":"0xz."}]}""");
Check(inj.Accepted && inj.Svg is not null, "markup-looking label is allowed only as text");
Check(inj.Svg!.Markup.Contains("&lt;script&gt;", StringComparison.Ordinal),
    "script-like content is escaped");
Check(!inj.Svg.Markup.Contains("<script>", StringComparison.Ordinal), "no raw script element");

var unknown = adapter.TryRender("""{"signal":[{"name":"B","wave":"10z.x"}]}""");
Check(unknown.Accepted && unknown.Svg is not null, "0/1/Z/X and hold supported");
Check(unknown.Svg!.Markup.Contains(">Z</text>", StringComparison.Ordinal),
    "high impedance labeled");
Check(unknown.Svg.Markup.Contains(">X</text>", StringComparison.Ordinal),
    "unknown value labeled");

// Static source truth tables are only drawn. An intentionally incorrect output
// must never be reported as formally or cycle-accurately validated.
var falseAnd = adapter.TryRender(
    """{"signal":[{"name":"A","wave":"0011"},{"name":"B","wave":"0101"},{"name":"Y (intentionally wrong)","wave":"1111"}]}""");
Check(falseAnd.Accepted && falseAnd.Svg is not null, "wrong truth table can be illustrated");
Check(!falseAnd.IsLogicEquivalenceEvidence && !falseAnd.IsSimulationEvidence,
    "false equivalence cannot be inferred from a picture");
Check(falseAnd.TrustLabel == "candidate illustration", "wrong truth table stays candidate");

Deny(null, "null");
Deny("", "empty string");
Deny("{", "malformed JSON");
Deny("""{"signal":[]}""", "empty signals");
Deny("""{"signal":[{"name":"A","wave":"0",}]}""", "trailing comma");
Deny("""{"signal":[{"name":"A","wave":"0"}]} // hi""", "comment");
Deny("""{"signal":[{"name":"A","wave":"0"}]}{}""", "trailing JSON object");
Deny("""{"signal":[{"name":"A","wave":"0"}],"verified":true}""", "fake verification flag");
Deny("""{"signal":[{"name":"A","wave":"0"}],"status":"PASS"}""", "fake PASS flag");
Deny("""{"signal":[{"name":"A","wave":"0"}],"equivalent":true}""", "equivalence flag");
Deny("""{"signal":[{"name":"A","wave":"0"}],"signal":[]}""", "duplicate root field");
Deny("""{"signal":[{"name":"A","wave":"0","wave":"1"}]}""", "duplicate signal field");
Deny("""{"signal":[{"name":"A","wave":"0","data":["bad"]}]}""", "unsupported bus data");
Deny("""{"signal":[{"name":"A","wave":"0","node":"evil"}]}""", "selection injection");
Deny("""{"signal":[{"name":"A","wave":"0"}],"edge":["a~>b"]}""", "graph edge rejected");
Deny("""{"signal":[["recursive",["nested"]]]}""", "recursive graph groups rejected");
Deny("""{"signal":[{"name":"A","wave":"0"}],"config":{"skin":"custom"}}""",
    "custom SVG skin injection rejected");
Deny("""{"signal":[{"name":"A","wave":"0"}],"assign":[{"a":"1"}]}""",
    "digital assign JavaScript rejected");
Deny("""{"signal":[{"name":"A","wave":"."}]}""", "hold at first sample rejected");
Deny("""{"signal":[{"name":"A","wave":"p."}]}""", "clock synthesis unsupported");
Deny("""{"signal":[{"name":"A","wave":"01!"}]}""", "unknown wave code rejected");
Deny("""{"signal":[{"name":"","wave":"01"}]}""", "empty name rejected");
Deny("""{"signal":[{"name":"A\nB","wave":"01"}]}""", "control code in label rejected");
Deny(new string('x', WaveJsonTimingIllustrator.MaxInputUtf8Bytes + 1),
    "huge JSON input");

var tooMany = JsonSerializer.Serialize(new
{
    signal = Enumerable.Range(0, WaveJsonTimingIllustrator.MaxSignals + 1)
        .Select(i => new { name = "s" + i, wave = "01" }).ToArray()
});
Deny(tooMany, "huge signal count");
Deny(JsonSerializer.Serialize(new
{
    signal = new[] { new { name = "a", wave = new string('0', WaveJsonTimingIllustrator.MaxTicks + 1) } }
}), "huge tick count");
Deny(JsonSerializer.Serialize(new
{
    signal = new[] { new { name = new string('A', WaveJsonTimingIllustrator.MaxSignalNameChars + 1), wave = "0" } }
}), "huge label");

var fullBudget = JsonSerializer.Serialize(new
{
    signal = Enumerable.Range(0, WaveJsonTimingIllustrator.MaxSignals)
        .Select(i => new { name = "signal" + i, wave = new string('x', WaveJsonTimingIllustrator.MaxTicks) }).ToArray()
});
var max = adapter.TryRender(fullBudget);
Check(max.Accepted && max.Svg is not null, "max bounded input still renders");
Check(max.Svg!.Markup.Length > 0, "bounded input has non-empty output");
using (var cts = new CancellationTokenSource())
{
    cts.Cancel();
    var cancelled = false;
    try { adapter.TryRender(andGate, cts.Token); }
    catch (OperationCanceledException) { cancelled = true; }
    Check(cancelled, "pre-cancelled render refused");
}

Console.WriteLine($"EXT14 PASS: {assertions} assertions; bounded WaveJSON static SVG only; " +
                  "NO RTL simulation, WebView2 runtime, or EDA tool execution was tested.");
