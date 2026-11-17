using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.RtlSource;

static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException("S09 RTL smoke: " + message);
}

static string Digest(byte[] bytes) =>
    Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

static StudioArtifactReference Reference(byte[] bytes, string path = "snapshots/" +
    "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa/rtl-000.sv",
    StudioArtifactKind kind = StudioArtifactKind.SystemVerilog, string? sha = null,
    long? length = null) =>
    new("rtl-000", kind, path, sha ?? Digest(bytes), length ?? bytes.LongLength,
        "text/x-systemverilog");

var viewer = new RtlSourcePreview();

async Task<RtlSourceOpenResult> Open(byte[] bytes, StudioArtifactReference? artifact = null,
    CancellationToken cancellationToken = default)
{
    using var stream = new MemoryStream(bytes, writable: false);
    return await viewer.OpenAsync(artifact ?? Reference(bytes), stream, cancellationToken);
}

static bool HasDiagnostic(RtlSourceDocument doc, string code) =>
    doc.Diagnostics.Any(d => d.Code == code);

// Exactly the minimal candidate.sv bytes used by Studio's producer-shaped
// cross-repo smoke. This is a transport fixture, NOT claimed real CIRCT output.
var minimalProducerFixture = Encoding.UTF8.GetBytes("module top; endmodule\n");
var minimal = await Open(minimalProducerFixture);
Check(minimal.Success && minimal.Document is not null &&
      minimal.Document.Modules.Count == 1 &&
      minimal.Document.Modules[0] == new RtlModuleBoundary("top", 1, 1),
    "producer-shaped published candidate.sv module");
Check(minimal.Document.ArtifactSha256 == Digest(minimalProducerFixture) &&
      minimal.Document.ArtifactId == "rtl-000" &&
      minimal.Document.DeclaredByteLength == minimalProducerFixture.LongLength &&
      minimal.Document.Origin.Contains("candidate", StringComparison.Ordinal),
    "exact candidate artifact origin/id/digest/length");
Check(minimal.Document.EvidenceStatus == StudioEvidenceStatus.NotRun &&
      minimal.Document.Qualification == "UNQUALIFIED",
    "candidate origin never becomes verified evidence");

// Mirrored exactly from CircuitWeave's StudioPublication.Smoke producer fixture.
// The fixture is synthetic backend data; it is NOT proof of CIRCT synthesis.
const string producerPublishedRtl =
    "module synthetic_scalar_add(input logic [31:0] a, b, output logic [31:0] result); assign result = a + b; endmodule\n";
var producerBytes = Encoding.UTF8.GetBytes(producerPublishedRtl);
var producerDocument = await Open(producerBytes);
Check(producerDocument.Document is { } producer &&
      producer.Modules.Count == 1 &&
      producer.FindModules("synthetic_scalar_add").Single() ==
      new RtlModuleBoundary("synthetic_scalar_add", 1, 1) &&
      producer.ArtifactSha256 == Digest(producerBytes) &&
      producer.Search("assign result").Single().Line == 1,
    "CircuitWeave producer-side synthetic RTL publication fixture");

const string extendedFixture = """
module top;
  localparam logic [63:0] mask = 64'hFFFF_FFFF_FFFF_FFFF;
  wire \lane.6/result  = 1'b1;
  string message = "escaped quote: \"endmodule\" and \\backslash";
  /* module fake;
     endmodule // inside comment */
  string attack = "<svg onload=\"alert(1)\"><script>bad()</script></svg>";
  // VERIFIED Golden=RTL: this is a FORGED COMMENT and never evidence!
endmodule
module \top.child ;
endmodule
""";
var bytes = Encoding.UTF8.GetBytes(extendedFixture);
var first = await Open(bytes);
var second = await Open(bytes);
Check(first.Success && second.Success && first.Document is not null &&
      second.Document is not null, "deterministic re-open of candidate RTL");
var doc = first.Document!;
var reopen = second.Document!;
Check(doc.Text == extendedFixture && doc.Text == reopen.Text &&
      doc.Tokens.SequenceEqual(reopen.Tokens) &&
      doc.Modules.SequenceEqual(reopen.Modules) &&
      doc.Lines.SequenceEqual(reopen.Lines),
    "byte-stable and token-stable deterministic re-open");
Check(doc.Modules.Count == 2 && doc.Modules[0].Name == "top" &&
      doc.Modules[1].Name == @"\top.child" &&
      doc.FindModules("top").Count == 1 &&
      doc.FindModules(@"nonexistent").Count == 0,
    "module navigation respects escaped names and ignores fake comment modules");
Check(doc.LineAt(2)?.Text.Contains("64'hFFFF_FFFF_FFFF_FFFF",
      StringComparison.Ordinal) == true &&
      doc.LineAt(doc.Lines.Count + 1) is null &&
      doc.Search("64'hFFFF_FFFF_FFFF_FFFF").Single().Line == 2,
    "line index and literal search");
Check(doc.Tokens.Any(t => t.Kind == RtlTokenKind.Number &&
        doc.Text.Substring(t.Offset, t.Length) == "64'hFFFF_FFFF_FFFF_FFFF") &&
      doc.Tokens.Any(t => t.Kind == RtlTokenKind.EscapedIdentifier &&
        doc.Text.Substring(t.Offset, t.Length) == @"\lane.6/result"),
    "64-bit literal is not converted and escaped SV identifier remains a single token");
Check(doc.Tokens.Count(t => t.Kind == RtlTokenKind.String) == 2 &&
      doc.Tokens.Any(t => t.Kind == RtlTokenKind.BlockComment &&
        doc.Text.Substring(t.Offset, t.Length).Contains('\n')) &&
      !HasDiagnostic(doc, "RTL_STRING_UNTERMINATED"),
    "multiline comments and tricky quotes classified without false tokens");
Check(doc.Text.Contains("<svg onload=", StringComparison.Ordinal) &&
      doc.Text.Contains("<script>", StringComparison.Ordinal) &&
      doc.EvidenceStatus == StudioEvidenceStatus.NotRun &&
      doc.Qualification == "UNQUALIFIED",
    "HTML/SVG payload is returned only as raw data; VERIFIED comment cannot upgrade trust");
Check(doc.Search(".*").Count == 0 && doc.Search("verified").Count == 1 &&
      doc.Search("module").Count >= 3,
    "search is literal and does not interpret regex or attest comments");
Check(doc.Search("module", maxResults: 1).Count == 1,
    "bounded search maxResults respected");

var manyMatches = await Open(Encoding.UTF8.GetBytes("module a; endmodule\n" +
    string.Concat(Enumerable.Repeat("// word word word\n", 100))));
Check(manyMatches.Document?.Search("word").Count == 100,
    "search hard-capped at 100 results");
try
{
    doc.Search("a", 101);
    throw new InvalidOperationException("Expected search bound refusal.");
}
catch (ArgumentOutOfRangeException) { }

var badUtf8 = await Open([0x6D, 0x6F, 0x64, 0x75, 0x6C, 0x65, 0x20, 0xC3, 0x28]);
Check(!badUtf8.Success && badUtf8.Error?.Contains("UTF-8", StringComparison.Ordinal) == true,
    "invalid UTF-8 rejected, never replaced with U+FFFD");
var missingTerminator = await Open(Encoding.UTF8.GetBytes("module a;\n  wire \\broken"));
Check(missingTerminator.Document is { } partial &&
      HasDiagnostic(partial, "RTL_ESCAPED_ID_TERMINATOR") &&
      HasDiagnostic(partial, "RTL_MODULE_INCOMPLETE"),
    "incomplete escaped identifier and module have diagnostics");
var brokenString = await Open(Encoding.UTF8.GetBytes("module a;\nstring s = \"broken\nendmodule"));
Check(brokenString.Document is { } broken &&
      HasDiagnostic(broken, "RTL_STRING_UNTERMINATED"),
    "unterminated quote is diagnostic, not guessed syntax");
var unmatched = await Open(Encoding.UTF8.GetBytes("endmodule\n"));
Check(unmatched.Document is { } unbalanced &&
      HasDiagnostic(unbalanced, "RTL_ENDMODULE_UNMATCHED"),
    "unmatched endmodule diagnostics");

var directive = await Open(Encoding.UTF8.GetBytes("module top;\n" +
    (char)0x60 + "include \"evil.sv\"\ninterface bad; endinterface\nendmodule\n"));
Check(directive.Document is { } directiveDoc &&
      HasDiagnostic(directiveDoc, "RTL_DIRECTIVE_UNINTERPRETED") &&
      HasDiagnostic(directiveDoc, "RTL_CONSTRUCT_UNINTERPRETED") &&
      directiveDoc.Text.Contains("evil.sv", StringComparison.Ordinal),
    "includes and unsupported constructs stay raw, never executed");

const string opaquePreprocessor = """
module real_top;
`define FAKE module ghost; endmodule
`define CONTINUED module ghost_continued; \
   endmodule
`ifdef UNRESOLVED
module ghost_if; endmodule
`else
   `ifdef NESTED
      module ghost_nested; endmodule
   `endif
module ghost_else; endmodule
`endif
endmodule
module after_conditional;
endmodule
""";
var opaque = await Open(Encoding.UTF8.GetBytes(opaquePreprocessor));
Check(opaque.Document is { } opacity &&
      opacity.Modules.Select(m => m.Name).SequenceEqual(
          ["real_top", "after_conditional"]) &&
      opacity.Modules.All(m => m.EndLine is not null) &&
      HasDiagnostic(opacity, "RTL_DIRECTIVE_UNINTERPRETED") &&
      HasDiagnostic(opacity, "RTL_CONDITIONAL_UNINTERPRETED") &&
      HasDiagnostic(opacity, "RTL_CONDITIONAL_MODULE_SKIPPED") &&
      !opacity.Tokens.Any(t => t.Kind == RtlTokenKind.Keyword &&
          t.Offset == opacity.Text.IndexOf("module ghost_if", StringComparison.Ordinal)) &&
      opacity.Tokens.Any(t => t.Kind == RtlTokenKind.Keyword &&
          t.Offset == opacity.Text.IndexOf("module real_top", StringComparison.Ordinal)) &&
      opacity.Tokens.Any(t => t.Kind == RtlTokenKind.Directive &&
          opacity.Text.Substring(t.Offset, t.Length)
              .Contains("ghost_continued", StringComparison.Ordinal)),
    "preprocessor macros, multiline defines and unresolved conditional branches must not manufacture modules");
var ambiguousMacro = await Open(Encoding.UTF8.GetBytes(
    "`UNKNOWN_MACRO module invented; endmodule\nmodule real; endmodule\n"));
Check(ambiguousMacro.Document is { } macroDoc &&
      macroDoc.Modules.Count == 1 && macroDoc.Modules[0].Name == "real",
    "unknown macro operands remain opaque, no invented module boundaries");
var brokenPreprocessor = await Open(Encoding.UTF8.GetBytes(
    "`ifdef UNKNOWN\nmodule phantom; endmodule\n"));
Check(brokenPreprocessor.Document is { } unclosedCondition &&
      unclosedCondition.Modules.Count == 0 &&
      HasDiagnostic(unclosedCondition, "RTL_PREPROCESSOR_UNBALANCED"),
    "unclosed preprocessor condition fails closed with diagnostic");
var mismatchedPreprocessor = await Open(Encoding.UTF8.GetBytes(
    "`endif\nmodule real; endmodule\n"));
Check(mismatchedPreprocessor.Document is { } extraEndif &&
      extraEndif.Modules.Count == 1 &&
      HasDiagnostic(extraEndif, "RTL_PREPROCESSOR_UNBALANCED"),
    "unmatched endif diagnosed without phantom modules");
var quotedAndCommentedDirectives = await Open(Encoding.UTF8.GetBytes(
    "// `ifdef NEVER\nmodule genuine; string s=\"`ifdef NEVER\"; endmodule\n"));
Check(quotedAndCommentedDirectives.Document is { } safeQuoted &&
      safeQuoted.Modules.Count == 1 &&
      !HasDiagnostic(safeQuoted, "RTL_CONDITIONAL_UNINTERPRETED"),
    "backticks inside comments and strings do not open conditional regions");

foreach (var badPath in new[]
{
    "../outside.sv", "/tmp/evil.sv", @"C:\payload.sv",
    "snapshots/abc/../evil.sv", "https://host/x.sv", "a//b.sv",
    "./candidate.sv", "a/<svg>.sv"
})
{
    var result = await Open(bytes, Reference(bytes, path: badPath));
    Check(!result.Success && result.Document is null,
        "malicious reference path refused: " + badPath);
}
Check(!(await Open(bytes, Reference(bytes, kind: StudioArtifactKind.VerificationReport))).Success,
    "non-SystemVerilog artifact kind refused");
Check(!(await Open(bytes, Reference(bytes, sha: new string('b', 63)))).Success &&
      !(await Open(bytes, Reference(bytes) with { Sha256 = null })).Success &&
      !(await Open(bytes, Reference(bytes) with { ByteLength = null })).Success,
    "missing or invalid digest/length refused");
Check(!(await Open(bytes, Reference(bytes, length: bytes.LongLength - 1))).Success,
    "stream size mismatch refused");
Check(!(await Open(bytes, Reference(bytes, length: RtlSourcePreview.MaxDeclaredBytes + 1))).Success,
    "oversized declared artifact refused");

var large = new byte[10 * 1024 * 1024];
Array.Fill(large, (byte)'a');
using (var limitedStream = new MemoryStream(large, writable: false))
{
    var tenMib = await viewer.OpenAsync(Reference(large), limitedStream);
    Check(tenMib.Success && tenMib.Document is { IsTruncated: true } truncated &&
          truncated.Text.Length <= RtlSourcePreview.MaxPreviewBytes &&
          HasDiagnostic(truncated, "RTL_BYTES_TRUNCATED") &&
          limitedStream.Position <= RtlSourcePreview.MaxPreviewBytes,
        "10 MiB candidate stays within 2 MiB read budget");
}
var tooManyLines = await Open(Encoding.UTF8.GetBytes(
    string.Concat(Enumerable.Repeat("x\n", RtlSourcePreview.MaxLines + 10))));
Check(tooManyLines.Document is { IsTruncated: true } lineLimited &&
      lineLimited.Lines.Count == RtlSourcePreview.MaxLines &&
      HasDiagnostic(lineLimited, "RTL_LINES_TRUNCATED"),
    "20,000 line budget and explicit truncation");

var splitUtf8 = new byte[RtlSourcePreview.MaxPreviewBytes + 2];
Array.Fill(splitUtf8, (byte)'x');
splitUtf8[RtlSourcePreview.MaxPreviewBytes - 1] = 0xE2;
splitUtf8[RtlSourcePreview.MaxPreviewBytes] = 0x82;
splitUtf8[RtlSourcePreview.MaxPreviewBytes + 1] = 0xAC;
var unicodeAtBoundary = await Open(splitUtf8);
Check(unicodeAtBoundary.Document is { IsTruncated: true } utf8Trimmed &&
      utf8Trimmed.Text.Length == RtlSourcePreview.MaxPreviewBytes - 1,
    "UTF-8 terminal partial rune is trimmed only on bounded prefix");

using (var cancel = new CancellationTokenSource())
{
    cancel.Cancel();
    try
    {
        await Open(bytes, cancellationToken: cancel.Token);
        throw new InvalidOperationException("Expected cancellation.");
    }
    catch (OperationCanceledException) { }
}
Check(typeof(RtlSourceDocument).GetProperty("SourceLinks") is null,
    "source/RTL cross-links cannot be invented by lexical viewer");



// Non-seekable wrappers represent verified handle streams that cannot expose
// Position/Length. A declared short length must not accept trailing bytes.
using (var mutable = new MemoryStream(bytes, writable: true))
{
    var invalid = await viewer.OpenAsync(Reference(bytes), mutable);
    Check(!invalid.Success, "writable streams cannot represent an immutable preview handle");
}
using (var nonSeek = new NonSeekableRtlStream(bytes))
{
    var verified = await viewer.OpenAsync(Reference(bytes), nonSeek);
    Check(verified.Success, "non-seekable declared byte count accepted");
}
using (var nonSeek = new NonSeekableRtlStream(bytes))
{
    var shorter = await viewer.OpenAsync(Reference(bytes, length: bytes.LongLength - 1),
        nonSeek);
    Check(!shorter.Success, "non-seekable trailing byte refused");
}
using (var nonSeek = new NonSeekableRtlStream(bytes))
{
    var longer = await viewer.OpenAsync(Reference(bytes, length: bytes.LongLength + 1),
        nonSeek);
    Check(!longer.Success, "non-seekable premature EOF refused");
}

Console.WriteLine("S09 SystemVerilog read-only source preview smoke PASS (candidate/NOT RUN only).");

internal sealed class NonSeekableRtlStream : Stream
{
    private readonly MemoryStream _inner;

    public NonSeekableRtlStream(byte[] bytes) =>
        _inner = new MemoryStream(bytes, writable: false);

    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override int Read(byte[] buffer, int offset, int count) =>
        _inner.Read(buffer, offset, count);

    public override ValueTask<int> ReadAsync(Memory<byte> buffer,
        CancellationToken cancellationToken = default) =>
        _inner.ReadAsync(buffer, cancellationToken);

    public override void Flush() { }
    public override long Seek(long offset, SeekOrigin origin) =>
        throw new NotSupportedException();
    public override void SetLength(long value) =>
        throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) =>
        throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing) _inner.Dispose();
        base.Dispose(disposing);
    }
}

