using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.WinUI.Components;

int checks = 0;
void Check(bool truth, string label)
{
    checks++;
    if (!truth) throw new Exception("FAIL UX05: " + label);
    Console.WriteLine("PASS UX05: " + label);
}

var mixed = CodeDocumentModel.Create("  a  \r\nxXZ\nz\r");
Check(mixed.Lines.Count == 4 && mixed.Lines[0].Visible == "  a  " &&
      mixed.Lines[1].Visible == "xXZ" && mixed.Lines[3].Visible == "",
    "decoded spaces, X/Z, trailing empty line");
Check(mixed.CopyDisplayedLines(1, 3) == "  a  \r\nxXZ\nz\r" &&
      mixed.EolDescription.Contains("CRLF") && mixed.EolDescription.Contains("LF") &&
      mixed.EolDescription.Contains("CR"), "copy line range retains all original decoded EOL variants");
Check(mixed.ContainsPublishedPosition(new CodePublishedPosition(1, 4, "inside")) &&
      !mixed.ContainsPublishedPosition(new CodePublishedPosition(1, 99, "out-of-line")) &&
      !mixed.ContainsPublishedPosition(new CodePublishedPosition(99, 1, "out-of-file")),
    "published coordinate cannot navigate past displayed text");
Check(mixed.TryGoToLine("2", out int destination) && destination == 2 &&
      !mixed.TryGoToLine("0", out _) && !mixed.TryGoToLine("5", out _) &&
      !mixed.TryGoToLine("-1", out _) && !mixed.TryGoToLine("x", out _),
    "go-to-line validates captured boundaries and input");
Check(mixed.Search("xz").Count == 1 && mixed.Search("xz")[0].Line == 2 &&
      mixed.CopyDisplayedLines(1, 3).Contains("xXZ"),
    "bounded case-insensitive find does not mutate original decoded text");
Check(mixed.CopyDisplayedLines(4, 3) == "" &&
      mixed.CopyDisplayedLines(1, 5) == "", "invalid copy ranges fail closed");

var empty = CodeDocumentModel.Create("");
var missing = CodeDocumentModel.Create(null);
Check(empty.Lines.Count == 1 && missing.Lines.Count == 0 &&
      missing.EolDescription == "not available",
    "empty published file distinct from unavailable input");

var large = CodeDocumentModel.Create(new string('A', CodeDocumentModel.CharacterLimit + 4000));
Check(large.IsPartial && large.Lines.Count == 1 &&
      large.Lines[0].Visible.Length == CodeDocumentModel.LineCharacterLimit &&
      large.Lines[0].IsPartial &&
      large.CopyDisplayedLines(1, 1).Length == CodeDocumentModel.LineCharacterLimit,
    "large single line is PARTIAL; clipboard copies displayed projection only");
var hiddenTail = CodeDocumentModel.Create(new string('v', CodeDocumentModel.LineCharacterLimit + 13) + "\r\nNEXT");
Check(hiddenTail.ContainsPublishedPosition(new CodePublishedPosition(1, 2048, "inside")) &&
      !hiddenTail.ContainsPublishedPosition(new CodePublishedPosition(1, 2049, "hidden")),
    "truncated lines reject published columns in omitted suffix");
Check(hiddenTail.Lines[0].IsPartial && hiddenTail.CopyDisplayedLines(1, 1) ==
      new string('v', CodeDocumentModel.LineCharacterLimit) &&
      hiddenTail.CopyDisplayedLines(1, 2) == "",
    "partial line cannot synthesize adjacency to original EOL or next line");
var clipEnd = CodeDocumentModel.Create(new string('q', CodeDocumentModel.CharacterLimit - 200) +
    "\n" + new string('R', 250));
Check(clipEnd.IsPartial && clipEnd.CapturedLength <= CodeDocumentModel.CharacterLimit &&
      clipEnd.Lines[^1].IsPartial && clipEnd.CopyDisplayedLines(2, 2).Length == 199,
    "capture limit mid-line marks partial even with fewer than 2048 visible units");
Check(mixed.CapturedLength == mixed.DecodedLength &&
      mixed.CopyDisplayedLines(1, 2) == "  a  \r\nxXZ\n",
    "complete captured lines continue to copy actual decoded EOLs");


var manyLines = CodeDocumentModel.Create(string.Concat(Enumerable.Repeat("z\n", 6000)));
Check(manyLines.IsPartial && manyLines.Lines.Count <= CodeDocumentModel.LineLimit &&
      manyLines.Segment(0).Count <= CodeDocumentModel.SegmentLines &&
      manyLines.Segment(999999).Count <= CodeDocumentModel.SegmentLines,
    "too many lines and viewport segments stay bounded");
var terminalEol = CodeDocumentModel.Create(
    string.Concat(Enumerable.Repeat("a\n", CodeDocumentModel.LineLimit)));
Check(terminalEol.Lines.Count == CodeDocumentModel.LineLimit && terminalEol.IsPartial &&
      terminalEol.CapturedLength == terminalEol.DecodedLength,
    "line budget marks omitted terminal decoded empty line Partial");


var surrogate = CodeDocumentModel.Create(new string('q', CodeDocumentModel.CharacterLimit - 1) + "🚀abc");
Check(surrogate.IsPartial && surrogate.Lines[0].Visible.All(c => !char.IsSurrogate(c)),
    "UTF-16 surrogate never split at capture limit");
var crlfBoundary = CodeDocumentModel.Create(new string('q', CodeDocumentModel.CharacterLimit - 1) + "\r\nend");
Check(crlfBoundary.IsPartial &&
      !crlfBoundary.CopyDisplayedLines(1, 1).EndsWith("\r"),
    "CRLF separator never cut between CR and LF");

var repeated = CodeDocumentModel.Create(string.Concat(Enumerable.Repeat("token\n", 250)));
Check(repeated.Search("TOKEN").Count == CodeDocumentModel.SearchLimit &&
      repeated.Search(new string('Q', 129)).Count == 0,
    "search results and query size are bounded");
var lexer = CodeDocumentModel.Create("module Demo;\nwire x;\nendmodule\n// module fake\n");
Check(lexer.LexicalHeadings("SystemVerilog").Count == 1 &&
      lexer.LexicalFoldEnd(1, "SystemVerilog") == 3 &&
      lexer.LexicalFoldEnd(2, "SystemVerilog") is null,
    "lexical module marker and best-effort fold only");
Check(CodeDocumentModel.Create("module M;\nwire x;")
        .LexicalFoldEnd(1, "SystemVerilog") is null,
    "unterminated scope cannot be folded heuristically");

const string exactPath = "C:\\captured\\Demo.cs";
string fileDigest = new string('a', 64);
string captureDigest = new string('b', 64);
var inventory = new StudioSourceInventory("project", "Debug", "unqualified",
    new[] { new StudioSourceInventorySymbol("D:Demo", "a", "class", 1,
        new[] { new StudioSourceInventoryDeclaration(exactPath, 4, 7, 1) }) },
    CapturedSourceFiles: new[] { new StudioCapturedSourceFile(exactPath, fileDigest, 120) },
    SourceCaptureSha256: captureDigest);
var project = new StudioProjectManifest(StudioContractVersions.Project, "P", "demo",
    Array.Empty<StudioArtifactReference>());
var graph = new StudioGraphSnapshot(StudioContractVersions.Graph, "revA", "top",
    "demo", Array.Empty<StudioGraphNode>(), Array.Empty<StudioGraphEdge>());
var session = new StudioWorkspaceSession("p", project, graph,
    Array.Empty<StudioArtifactInspection>(), null, null, null, null, Array.Empty<string>(),
    SourceInventory: inventory,
    CapturedSourceTexts: new Dictionary<string, string> {
        [exactPath] = "// captured\nnamespace example;\n// declaration follows\nclass Demo {}" });
var docs = CodeViewerCatalog.From(session);
Check(docs.Count == 1 && docs[0].Sha256 == fileDigest &&
      docs[0].Origin.Contains("unqualified") &&
      CodeViewerCatalog.Positions(session, docs[0]).Count == 1,
    "same-file published declaration is navigable locally but unqualified");
Check(CodeViewerCatalog.Positions(session, docs[0], stale: true).Count == 0,
    "stale accepted snapshot disables even locally reported declaration links");
var ambiguousPaths = session with { CapturedSourceTexts = new Dictionary<string, string>(
    StringComparer.Ordinal) { [exactPath] = "class Demo {}", [exactPath.ToUpperInvariant()] = "class Demo {}" } };
Check(CodeViewerCatalog.Positions(ambiguousPaths, docs[0]).Count == 0,
    "case-colliding captured path identities block source coordinate jumps");
var foreign = docs[0] with { Path = "C:\\elsewhere\\Demo.cs" };
Check(CodeViewerCatalog.Positions(session, foreign).Count == 0,
    "same declaration name at foreign path does not create cross-probe");
var wrongDigest = docs[0] with { Sha256 = new string('c', 64) };
Check(CodeViewerCatalog.Positions(session, wrongDigest).Count == 0,
    "foreign source digest never enables declaration navigation");
var malformedMetadata = session with
{
    SourceInventory = inventory with
    {
        CapturedSourceFiles = new[] { new StudioCapturedSourceFile(exactPath, "not-a-sha", 120) }
    }
};
Check(CodeViewerCatalog.From(malformedMetadata)[0].Sha256 is null &&
      CodeViewerCatalog.Positions(malformedMetadata,
          CodeViewerCatalog.From(malformedMetadata)[0]).Count == 0,
    "corrupt producer SHA is not displayed as SHA-256 or used for navigation");
var unbound = session with { SourceInventory = inventory with { SourceCaptureSha256 = null } };
Check(CodeViewerCatalog.Positions(unbound, docs[0]).Count == 0,
    "missing source capture digest fails closed even when path and symbol names match");
var unavailable = session with { CapturedSourceTexts = null };
Check(CodeViewerCatalog.Positions(unavailable, docs[0]).Count == 0,
    "unavailable captured source never enables declaration links");
Check(CodeViewerCatalog.From(session with { CapturedSourceTexts = null }).Count == 0,
    "no captured data means no fictional code tab");

Console.WriteLine("UX05 pure projection smoke: " + checks + " checks PASS");
