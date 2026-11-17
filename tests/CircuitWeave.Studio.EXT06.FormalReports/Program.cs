// SPDX-License-Identifier: GPL-3.0-only
// Adversarial format samples, NOT independently qualified producer evidence.
using System.Text;
using CircuitWeave.Studio.EvidenceExplorer.External;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

int passed = 0;
void Check(string name, Action test)
{
    test();
    passed++;
    Console.WriteLine("PASS " + name);
}
void Require(bool value, string message)
{
    if (!value) throw new Exception(message);
}
string D(char c) => new(c, 64);
byte[] B(string text) => Encoding.UTF8.GetBytes(text);
FormalReportScope Scope(IReadOnlyList<string>? properties = null,
    IReadOnlyList<string>? mutations = null)
{
    properties ??= ["p1", "p2"];
    return new(D('a'), D('b'), D('c'), D('d'), D('e'), "uninstalled-example-version",
        NativeFormalSnapshot.DigestIds(properties), properties,
        ["rst_high"], ["c0"], mutations ?? ["1", "2"]);
}
Dictionary<string, byte[]> Sby(string status = "PASS", bool witness = false)
{
    var files = new Dictionary<string, byte[]>(StringComparer.Ordinal)
    {
        ["status"] = B(status + "\n"),
        ["logfile.txt"] = B(witness ?
            "SBY [case] engine_0: ## Assert failed in top: p1\n" +
            "SBY [case] summary: counterexample trace: case/engine_0/trace.vcd\n" +
            "SBY [case] DONE (FAIL, rc=2)\n" : "SBY [case] DONE (PASS, rc=0)\n"),
        ["properties.ids"] = B("p1\np2\n"),
        ["assumptions.ids"] = B("rst_high\n"),
        ["coverage.ids"] = B("c0\n")
    };
    if (witness) files["case/engine_0/trace.vcd"] = B("$date\n$end\n#0\n");
    return files;
}
Dictionary<string, byte[]> Eqy(string marker = "PASS") => new(StringComparer.Ordinal)
{
    [marker] = [],
    ["strategies/p1/simple/status"] = B("PASS\n"),
    ["strategies/p2/simple/status"] = B("PASS\n"),
    ["properties.ids"] = B("p1\np2\n"),
    ["assumptions.ids"] = B("rst_high\n"),
    ["coverage.ids"] = B("c0\n")
};
Dictionary<string, byte[]> Mcy(bool queued = false) => new(StringComparer.Ordinal)
{
    ["mcy-status.txt"] = B("Database contains 2 cached results.\n" +
        "Tagged 1 mutations as \"COVERED\".\nTagged 1 mutations as \"UNCOVERED\".\n" +
        (queued ? "Queued 1 \"eq_bmc\" tests.\n" : "")),
    ["mcy-list.txt"] = B(queued ? "1: COVERED\n2: no-tags (eq_bmc)\n" :
        "1: COVERED\n2: UNCOVERED\n"),
    ["properties.ids"] = B("p1\np2\n"),
    ["assumptions.ids"] = B("rst_high\n"),
    ["coverage.ids"] = B("c0\n")
};
FormalReportInspection Audit(string tool, Dictionary<string, byte[]> files,
    FormalReportScope? scope = null, string? claimedDigest = null, string? version = null,
    string? sbyRunDirectoryName = null)
{
    var snapshot = new NativeFormalSnapshot(files);
    var chosen = scope ?? Scope();
    var request = new ExternalFormalReportRequest(claimedDigest ?? snapshot.Digest, tool,
        version ?? NativeFormalReportReader.Format, chosen.RtlDigest, chosen.PropertySetDigest)
    { SbyRunDirectoryName = sbyRunDirectoryName };
    return NativeFormalReportReader.Inspect(request, snapshot, chosen);
}
bool Has(FormalReportInspection x, string issue) => x.Diagnostics.Contains(issue);

Check("Native SBY PASS is never accepted", () =>
{
    var x = Audit("sby", Sby());
    Require(x.State == FormalReportState.Unqualified && x.RawVerdict == "PASS", "PASS promoted");
    Require(Has(x, "UntrustedNativeVerdict"), "No trust boundary");
    Require(x.Items.Any(i => i.Kind == FormalItemKind.Property &&
        i.Id == "p2" && i.RawStatus == "DECLARED"), "Declared property navigation omitted");
    Require(x.Items.Any(i => i.Kind == FormalItemKind.Assumption &&
        i.Id == "rst_high" && i.RawStatus == "DECLARED"), "Assumption ID lost");
    Require(x.Items.Any(i => i.Kind == FormalItemKind.Coverage &&
        i.Id == "c0" && i.RawStatus == "DECLARED"), "Coverage ID lost");
    Require(!Enum.GetNames<FormalReportState>().Contains("Verified"), "Unsafe state type");
});
Check("producer JSON preview cannot masquerade as a supported native formal file set", () =>
{
    var report = Audit("sby", new Dictionary<string, byte[]>
    {
        ["producer-report.json"] = B("{\"toolId\":\"sby\",\"proofScopeId\":\"scope_1\",\"status\":\"PASS\"}")
    });
    Require(report.State == FormalReportState.Blocked && report.RawVerdict == "NOT_RUN" &&
            Has(report, "UnsupportedNativeReportFileSet"),
        "arbitrary producer JSON must remain bounded raw text and outside native SBY interpretation");
});
Check("SBY native status timing fields are parsed without granting authority", () =>
{
    var files = Sby();
    files["status"] = B("PASS 0 0\n");
    var x = Audit("sby", files);
    Require(x.RawVerdict == "PASS" && x.State == FormalReportState.Unqualified, "Native SBY status was not recognized safely");
    files["status"] = B("PASS 0 forged\n");
    x = Audit("sby", files);
    Require(x.State == FormalReportState.Blocked && Has(x, "MalformedSbyStatus"), "Malformed SBY status accepted");
});
Check("SBY FAIL with real-format witness path and property identity", () =>
{
    var x = Audit("sby", Sby("FAIL", witness: true));
    Require(x.State == FormalReportState.Failed, "FAIL hidden");
    Require(x.Items.Any(y => y.Id == "p1" && y.RawStatus == "FAIL"), "Property ID lost");
    Require(x.Witnesses.Count == 1 && x.Witnesses[0].RelativePath == "case/engine_0/trace.vcd",
        "Native VCD link lost");
    Require(x.Witnesses[0].Selection.EvidenceArtifactDigest == x.ArtifactDigest, "Scope lost");
    Require(x.Witnesses[0].Selection.SourceReferenceDigest == Scope().SourceDigest, "Source anchor lost");
});
Check("Real SBY failure summary maps exact property and VCD", () =>
{
    const string id = "dut._witness_.check_fail_sv_1_assert_2";
    var files = new Dictionary<string, byte[]>(StringComparer.Ordinal)
    {
        ["status"] = B("FAIL 2 0\n"),
        ["logfile.txt"] = B("SBY [failed] engine_0: Assert failed in dut: fail.sv:1.46-1.56 (_witness_.check_fail_sv_1_assert_2)\n" +
            "SBY [failed] engine_0: Writing trace to VCD file: engine_0/trace.vcd\n" +
            "SBY [failed] summary:   failed assertion " + id + " at fail.sv:1.46-1.56 step 1\n" +
            "SBY [failed] DONE (FAIL, rc=2)\n"),
        ["engine_0/trace.vcd"] = B("$date\n$end\n#0\n")
    };
    var x = Audit("sby", files, Scope([id]));
    Require(x.State == FormalReportState.Failed && x.Witnesses.Count == 1 &&
            x.Witnesses[0].PropertyId == id, "Native assertion identity or trace was lost: " + x.State + " " + string.Join(",", x.Diagnostics) + " witnesses=" + x.Witnesses.Count);
    var wrong = Audit("sby", files, Scope(["other"]));
    Require(wrong.State == FormalReportState.Blocked && Has(wrong, "UnexpectedProperty"), "Wrong property scope accepted");
});
Check("Counterexample is an identity-only waveform handoff", () =>
{
    var x = Audit("sby", Sby("FAIL", true));
    var nav = new BoundFormalWitnessNavigator(x);
    var witness = x.Witnesses.Single();
    var found = nav.LocateAsync(witness.Sha256, "p1", default).GetAwaiter().GetResult();
    Require(found.Count == 1 && found[0].TimeTick is null, "Fabricated time values");
    Require(nav.LocateAsync(D('f'), "p1", default).Result.Count == 0, "Wrong digest navigated");
    Require(nav.LocateAsync(witness.Sha256, "p2", default).Result.Count == 0, "Wrong property navigated");
});
Check("Windows SBY trace path is rooted to the selected run directory", () =>
{
    var files = Sby("FAIL", true);
    files.Remove("case/engine_0/trace.vcd");
    files["logfile.txt"] = B("SBY [cw-ext05] engine_0: Assert failed in top: p1\n" +
        "SBY [cw-ext05] summary: counterexample trace: cw-ext05\\engine_0\\trace.vcd\n" +
        "SBY [cw-ext05] DONE (FAIL, rc=2)\n");
    files.Remove("case/engine_0/trace.vcd");
    files["engine_0/trace.vcd"] = B("$date\n$end\n#0\n");
    files["properties.ids"] = B("p1\n");
    var x = Audit("sby", files, Scope(["p1"]), sbyRunDirectoryName: "cw-ext05");
    Require(x.State == FormalReportState.Failed && x.Witnesses.Count == 1 &&
        x.Witnesses[0].RelativePath == "engine_0/trace.vcd" && x.Witnesses[0].PropertyId == "p1",
        "Windows SBY run prefix/backslashes did not bind to the selected VCD: " + string.Join(",", x.Diagnostics));
});
Check("SBY summary assertion IDs parse without a step suffix", () =>
{
    const string id = "dut._witness_.check_check_fail_sv_4_assert_2";
    var files = Sby("FAIL", true);
    files["logfile.txt"] = B("SBY [run] Assert failed in dut: check_fail.sv:4.15-4.33 (_witness_.check_check_fail_sv_4_assert_2)\n" +
        $"SBY [run] summary: failed assertion {id} at check_fail.sv:4.15-4.33\n" +
        "SBY [run] summary: counterexample trace: run\\engine_0\\trace.vcd\nSBY [run] DONE (FAIL, rc=2)\n");
    files["properties.ids"] = B(id + "\n");
    files["engine_0/trace.vcd"] = B("$date\n$end\n#0\n");
    var x = Audit("sby", files, Scope([id]), sbyRunDirectoryName: "run");
    Require(x.State == FormalReportState.Failed && x.Witnesses.Single().PropertyId == id,
        "No-step SBY summary assertion ID was not retained: " + string.Join(",", x.Diagnostics));
});
Check("Missing SBY witness blocks navigation", () =>
{
    var input = Sby("FAIL", true);
    input.Remove("case/engine_0/trace.vcd");
    var x = Audit("sby", input);
    Require(x.State == FormalReportState.Blocked && Has(x, "MissingWitness") &&
        x.Witnesses.Count == 0, "Missing witness was accepted");
});
Check("SBY failure without property is blocked", () =>
{
    var x = Audit("sby", Sby("FAIL"));
    Require(x.State == FormalReportState.Blocked && Has(x, "FailureWithoutProperty"), "No property");
});
Check("SBY timeout remains blocked", () =>
{
    var x = Audit("sby", Sby("TIMEOUT"));
    Require(x.RawVerdict == "TIMEOUT" && x.State == FormalReportState.Blocked, "Timeout lost");
});
Check("SBY unknown remains blocked", () =>
{
    var x = Audit("sby", Sby("UNKNOWN"));
    Require(x.RawVerdict == "UNKNOWN" && x.State == FormalReportState.Blocked, "Unknown lost");
});
Check("Empty SBY snapshot means NotRun", () =>
{
    var input = new Dictionary<string, byte[]>(StringComparer.Ordinal);
    Require(Audit("sby", input).State == FormalReportState.NotRun, "NotRun claimed");
});
Check("Forged PASS stays unqualified", () =>
{
    var input = Sby();
    input["logfile.txt"] = B("SBY [fake] DONE (PASS, rc=0)\n");
    var x = Audit("sby", input);
    Require(x.RawVerdict == "PASS" && x.State == FormalReportState.Unqualified, "Forged PASS promoted");
});
Check("Changed native bytes mismatch stale artifact digest", () =>
{
    var input = Sby();
    var old = new NativeFormalSnapshot(input).Digest;
    input["status"] = B("PASS\nforged");
    var x = Audit("sby", input, claimedDigest: old);
    Require(x.State == FormalReportState.Blocked && Has(x, "ArtifactDigestMismatch"),
        "Stale digest accepted");
});
Check("Independent RTL digest mismatch blocks", () =>
{
    var snapshot = new NativeFormalSnapshot(Sby());
    var scope = Scope();
    var req = new ExternalFormalReportRequest(snapshot.Digest, "sby",
        NativeFormalReportReader.Format, D('f'), scope.PropertySetDigest);
    var x = NativeFormalReportReader.Inspect(req, snapshot, scope);
    Require(x.State == FormalReportState.Blocked && Has(x, "RtlDigestMismatch"), "RTL identity not anchored");
});
Check("Changed property index blocks", () =>
{
    var files = Sby();
    files["properties.ids"] = B("p1\nmissing\n");
    var x = Audit("sby", files);
    Require(x.State == FormalReportState.Blocked && Has(x, "PropertySetMismatch"), "Wrong property set");
});
Check("Changed caller property set digest blocks", () =>
{
    var x = Audit("sby", Sby(), Scope() with { PropertySetDigest = D('0') });
    Require(x.State == FormalReportState.Blocked && Has(x, "PropertySetContentMismatch"),
        "Fake property digest");
});
Check("Unknown SBY property blocks", () =>
{
    var files = Sby("FAIL", true);
    files["logfile.txt"] = B("SBY [case] engine_0: ## Assert failed in top: unexpected\n");
    var x = Audit("sby", files);
    Require(x.State == FormalReportState.Blocked && Has(x, "UnexpectedProperty"), "Undeclared property");
});
Check("Native EQY PASS strategy coverage remains unqualified", () =>
{
    var x = Audit("eqy", Eqy());
    Require(x.State == FormalReportState.Unqualified && x.Items.Count(i => i.Kind == FormalItemKind.Property) == 2,
        "EQY strategy matrix lost");
});
Check("EQY strategy status rejects contradictory or malformed suffixes", () =>
{
    foreach (var malformed in new[] { "PASS\nFAIL\n", "PASS 0 forged\n", "PASS 0\n", "PASS 0 0 extra\n" })
    {
        var files = Eqy();
        files["strategies/p1/simple/status"] = B(malformed);
        var result = Audit("eqy", files);
        Require(result.State == FormalReportState.Blocked && Has(result, "MalformedEqyStrategyStatus"),
            "Malformed EQY status accepted: " + malformed);
    }
    var timed = Eqy();
    timed["strategies/p1/simple/status"] = B("PASS 3 2\n");
    Require(Audit("eqy", timed).State == FormalReportState.Unqualified,
        "Valid bounded status timing fields were lost");
    timed["strategies/p1/simple/status"] = B("TIMEOUT 3 2\n");
    var timeout = Audit("eqy", timed);
    Require(timeout.State == FormalReportState.Blocked && Has(timeout, "InconclusiveEqyStrategy"),
        "EQY strategy timeout was not blocked");
});
Check("Native EQY FAIL is retained as Failed", () =>
{
    var files = Eqy("FAIL");
    files["strategies/p2/simple/status"] = B("FAIL\n");
    var x = Audit("eqy", files);
    Require(x.State == FormalReportState.Failed && x.RawVerdict == "FAIL", "EQY failure promoted");
});
Check("EQY missing partition blocks", () =>
{
    var files = Eqy();
    files.Remove("strategies/p2/simple/status");
    var x = Audit("eqy", files);
    Require(x.State == FormalReportState.Blocked && Has(x, "EqyPartitionSetMismatch"),
        "Incomplete partition set");
});
Check("EQY PASS with FAIL strategy blocks", () =>
{
    var files = Eqy();
    files["strategies/p1/simple/status"] = B("FAIL\n");
    Require(Has(Audit("eqy", files), "InconsistentEqyPass"), "Forged EQY PASS");
});
Check("EQY conflicting root markers block", () =>
{
    var files = Eqy();
    files["FAIL"] = [];
    Require(Has(Audit("eqy", files), "ConflictingEqyMarkers"), "Ambiguous EQY status");
});
Check("EQY PASS and PARTIAL root markers block", () =>
{
    var files = Eqy();
    files["PARTIAL"] = [];
    var result = Audit("eqy", files);
    Require(result.State == FormalReportState.Blocked && result.RawVerdict == "INVALID" &&
        Has(result, "ConflictingEqyMarkers"), "EQY PASS overrode a PARTIAL marker");
});
Check("EQY PARTIAL root marker alone remains Blocked", () =>
{
    var files = Eqy("PARTIAL");
    var result = Audit("eqy", files);
    Require(result.State == FormalReportState.Blocked && result.RawVerdict == "NOT_RUN" &&
        Has(result, "PartialEqyCapture"), "EQY PARTIAL marker was treated as an empty report");
});
Check("Complete MCY mutation campaign still unqualified", () =>
{
    var x = Audit("mcy", Mcy());
    Require(x.State == FormalReportState.Unqualified && x.RawVerdict == "CAMPAIGN",
        "MCY result marked as proof");
    Require(x.Items.Count(y => y.Kind == FormalItemKind.Mutation) == 2, "MCY mutation IDs lost");
});
Check("Queued incomplete MCY campaign blocked", () =>
{
    var x = Audit("mcy", Mcy(true));
    Require(x.State == FormalReportState.Blocked && Has(x, "IncompleteMutationCampaign"),
        "Queued mutations accepted");
});
Check("Missing MCY mutation is blocked", () =>
{
    var files = Mcy();
    files["mcy-list.txt"] = B("1: COVERED\n");
    Require(Has(Audit("mcy", files), "MutationSetMismatch"), "Incomplete mutations accepted");
});
Check("Malformed MCY mutation list blocked", () =>
{
    var files = Mcy();
    files["mcy-list.txt"] = B("1: COVERED\n2: UNCOVERED\n2: COVERED\n");
    Require(Has(Audit("mcy", files), "DuplicateMutation"), "Duplicate mutation accepted");
});
Check("Empty MCY snapshot reports NotRun", () =>
{
    var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
    Require(Audit("mcy", files).State == FormalReportState.NotRun, "No status invented");
});
Check("Unsafe traversal paths rejected before import", () =>
{
    try {
        _ = new NativeFormalSnapshot(new Dictionary<string, byte[]> { ["../pwn.vcd"] = B("bad") });
        throw new Exception("Traversal accepted");
    } catch (ArgumentException) { }
});
Check("Captured formal text preview is bounded and refuses binary or unselected files", () =>
{
    var snapshot = new NativeFormalSnapshot(new Dictionary<string, byte[]> {
        ["status"] = B("PASS\n"), ["logfile.txt"] = B("abcdef😀z"), ["trace.vcd"] = B("$date x $end"),
        ["producer-report.json"] = B("{\"toolId\":\"sby\",\"proofScopeId\":\"scope_1\"}"),
        ["bad.log"] = [0xff], ["control.log"] = [0, 1] });
    Require(snapshot.PreviewText("status") == "PASS\n", "captured status preview");
    Require(snapshot.PreviewText("producer-report.json") == "{\"toolId\":\"sby\",\"proofScopeId\":\"scope_1\"}" &&
            snapshot.ByteLength("producer-report.json") == B("{\"toolId\":\"sby\",\"proofScopeId\":\"scope_1\"}").Length,
        "manifest-selected producer JSON report is available as bounded raw text with exact captured length");
    var preview = snapshot.PreviewText("logfile.txt", 7);
    Require(preview.StartsWith("abcdef\n", StringComparison.Ordinal) && preview.Contains("truncated"), "surrogate-safe truncation");
    var first = snapshot.PreviewTextPage("logfile.txt", 0, 7);
    var next = snapshot.PreviewTextPage("logfile.txt", first.NextOffset!.Value, 7);
    Require(first.Text == "abcdef" && next.Text == "😀z" && next.NextOffset is null,
        "paged report preserves surrogate pair and complete text");
    try { snapshot.PreviewTextPage("logfile.txt", 7, 7); throw new Exception("Surrogate interior accepted"); }
    catch (ArgumentOutOfRangeException) { }
    var longText = new string('x', 16383) + "😀tail";
    var longSnapshot = new NativeFormalSnapshot(new Dictionary<string, byte[]> { ["logfile.txt"] = B(longText) });
    var longFirst = longSnapshot.PreviewTextPage("logfile.txt", 0);
    var longNext = longSnapshot.PreviewTextPage("logfile.txt", longFirst.NextOffset!.Value);
    Require(longFirst.Text + longNext.Text == longText && longNext.NextOffset is null,
        "default-size pages preserve long report and UTF-16 boundary");
    foreach (var path in new[] { "trace.vcd", "missing.txt", "bad.log", "control.log" })
    {
        try { snapshot.PreviewText(path); throw new Exception("Unsafe preview accepted: " + path); }
        catch (InvalidDataException) { }
    }
    foreach (var marker in new[] { '\u061c', '\u200e', '\u200f', '\u202a', '\u202e', '\u2066', '\u2069', '\u2028', '\u2029' })
    {
        var deceptive = new NativeFormalSnapshot(new Dictionary<string, byte[]> {
            ["logfile.txt"] = B(new string('a', 16384) + marker + "PASS") });
        try { deceptive.PreviewTextPage("logfile.txt", 0); throw new Exception("Unsafe Unicode formatting accepted"); }
        catch (InvalidDataException) { }
    }
    var unicode = new NativeFormalSnapshot(new Dictionary<string, byte[]> {
        ["logfile.txt"] = B("ошибка 😀\n") });
    Require(unicode.PreviewText("logfile.txt") == "ошибка 😀\n", "ordinary Unicode remains readable");
});
Check("Windows device aliases and trailing dots rejected portably", () =>
{
    foreach (var path in new[] { "CON", "logs/nul.txt", "LPT1.vcd", "logs/com9.log", "status.", "foo./status" })
    {
        try
        {
            _ = new NativeFormalSnapshot(new Dictionary<string, byte[]> { [path] = B("bad") });
            throw new Exception("Unsafe path accepted: " + path);
        }
        catch (ArgumentException) { }
    }
    _ = new NativeFormalSnapshot(new Dictionary<string, byte[]> { ["logs/console.log"] = B("ok"), ["COM0.txt"] = B("ok") });
});
Check("Oversized input rejected before import", () =>
{
    try {
        _ = new NativeFormalSnapshot(new Dictionary<string, byte[]> {
            ["status"] = new byte[NativeFormalSnapshot.MaxFileBytes + 1] });
        throw new Exception("Large input accepted");
    } catch (ArgumentException) { }
});
Check("Invalid UTF8 is blocked", () =>
{
    var files = Sby();
    files["status"] = [0xff, 0xfe];
    Require(Has(Audit("sby", files), "InvalidUtf8"), "Invalid UTF8 accepted");
});
Check("Snapshot clones source arrays", () =>
{
    var files = Sby();
    var snapshot = new NativeFormalSnapshot(files);
    var digest = snapshot.Digest;
    files["status"][0] = (byte)'F';
    Require(snapshot.Digest == digest, "Mutable snapshot digest");
    var scope = Scope();
    var req = new ExternalFormalReportRequest(digest, "sby", NativeFormalReportReader.Format,
        scope.RtlDigest, scope.PropertySetDigest);
    Require(NativeFormalReportReader.Inspect(req, snapshot, scope).RawVerdict == "PASS",
        "Immutable snapshot bytes mutated");
});
Check("Existing interface adapter reports untrusted raw result", () =>
{
    var snapshot = new NativeFormalSnapshot(Sby());
    var scope = Scope();
    IExternalFormalReportReader reader = new BoundNativeFormalReportReader(snapshot, scope);
    var request = new ExternalFormalReportRequest(snapshot.Digest, "sby",
        NativeFormalReportReader.Format, scope.RtlDigest, scope.PropertySetDigest);
    var obs = reader.ReadAsync(request, default).Result;
    Require(obs.RawVerdict == "PASS" && obs.DiagnosticCodes.Contains("UntrustedNativeVerdict"),
        "Interface adapter accepted PASS");
});
Check("Cancellation honoured", () =>
{
    using var cts = new CancellationTokenSource();
    cts.Cancel();
    var snap = new NativeFormalSnapshot(Sby());
    var scope = Scope();
    try {
        _ = NativeFormalReportReader.Inspect(new ExternalFormalReportRequest(snap.Digest, "sby",
            NativeFormalReportReader.Format, scope.RtlDigest, scope.PropertySetDigest),
            snap, scope, cts.Token);
        throw new Exception("Ignored cancellation");
    } catch (OperationCanceledException) { }
});

Check("SBY PASS contradicted by assertion failure is blocked", () =>
{
    var files = Sby();
    files["logfile.txt"] = B("SBY [fake] engine_0: ## Assert failed in top: p1\n");
    Require(Has(Audit("sby", files), "InconsistentSbyPass"), "Forged PASS with fail log accepted");
});
Check("EQY unknown strategy is blocked even when root FAIL", () =>
{
    var files = Eqy("FAIL");
    files["strategies/p2/simple/status"] = B("UNKNOWN\n");
    Require(Has(Audit("eqy", files), "InconclusiveEqyStrategy"), "Unknown EQY strategy accepted");
});
Check("Malformed MCY queued count blocks", () =>
{
    var files = Mcy();
    files["mcy-status.txt"] = B("Database contains 2 cached results.\nQueued 999999999999999999999999999999 \"eq_bmc\" tests.\n");
    Require(Has(Audit("mcy", files), "MalformedMcyStatistics"), "Overflow queued count accepted");
});
Check("Tool version control characters rejected", () =>
{
    var x = Audit("sby", Sby(), Scope() with { ToolVersion = "native\ninjected" });
    Require(x.State == FormalReportState.Blocked && Has(x, "MissingToolPin"), "Malicious tool pin accepted");
});

Check("Multiple failed SBY properties cannot share an invented witness mapping", () =>
{
    var files = Sby("FAIL", witness: true);
    files["logfile.txt"] = B(
        "SBY [case] engine_0: ## Assert failed in top: p1\n" +
        "SBY [case] engine_0: ## Assert failed in top: p2\n" +
        "SBY [case] summary: counterexample trace: case/engine_0/trace.vcd\n");
    var x = Audit("sby", files);
    Require(x.State == FormalReportState.Blocked && Has(x, "AmbiguousWitnessProperty"),
        "Ambiguous failed properties accepted");
    Require(x.Witnesses.Count == 0, "Ambiguous witness assigned to guessed property");
});
Check("Blocked artifact may not export witness digest via legacy observation adapter", () =>
{
    var files = Sby("FAIL", witness: true);
    var snapshot = new NativeFormalSnapshot(files);
    var scope = Scope();
    var request = new ExternalFormalReportRequest(D('0'), "sby",
        NativeFormalReportReader.Format, scope.RtlDigest, scope.PropertySetDigest);
    var x = NativeFormalReportReader.Inspect(request, snapshot, scope);
    Require(x.State == FormalReportState.Blocked && x.Witnesses.Count == 1,
        "Expected fail-closed stale identity");
    Require(x.AsObservation().WitnessDigest is null, "Blocked witness exposed by legacy interface");
    Require(new BoundFormalWitnessNavigator(x).LocateAsync(x.Witnesses[0].Sha256, "p1",
        default).Result.Count == 0, "Blocked counterexample navigable");
});
Check("Partial SBY logfile without status is Blocked", () =>
{
    var files = Sby();
    files.Remove("status");
    var x = Audit("sby", files);
    Require(x.State == FormalReportState.Blocked && Has(x, "PartialSbyCapture"),
        "Partial SBY falsely displayed NotRun");
});
Check("Partial EQY strategies without root marker are Blocked", () =>
{
    var files = Eqy();
    files.Remove("PASS");
    var x = Audit("eqy", files);
    Require(x.State == FormalReportState.Blocked && Has(x, "PartialEqyCapture"),
        "Partial EQY falsely displayed NotRun");
});
Check("Incomplete EQY partition output without marker is Blocked", () =>
{
    var files = new Dictionary<string, byte[]>(StringComparer.Ordinal)
    {
        ["partition.list"] = B("dut dut.y : y[0]\n"),
        ["summary_targets.list"] = B("strategies/dut.y/simple/status\n"),
        ["logfile.txt"] = B("ERROR: A problem occurred during equivalence check.\n")
    };
    var x = Audit("eqy", files, Scope(["dut.y"]));
    Require(x.State == FormalReportState.Blocked && x.RawVerdict == "NOT_RUN" && Has(x, "PartialEqyCapture"),
        "Incomplete real-format EQY report treated as a completed result");
});
Check("Partial MCY status without list is Blocked", () =>
{
    var files = Mcy();
    files.Remove("mcy-list.txt");
    var x = Audit("mcy", files);
    Require(x.State == FormalReportState.Blocked && Has(x, "PartialMcyCapture"),
        "Partial MCY falsely displayed NotRun");
});
Check("MCY malformed pending queue cannot be silently ignored", () =>
{
    var files = Mcy();
    files["mcy-status.txt"] = B("Database contains 2 cached results.\n" +
        "Tagged 1 mutations as \"COVERED\".\nTagged 1 mutations as \"UNCOVERED\".\n" +
        "Queued 1 tests without a test name.\n");
    var x = Audit("mcy", files);
    Require(x.State == FormalReportState.Blocked && Has(x, "MalformedMcyStatistics"),
        "Malformed queued tests ignored");
});
Check("MCY impossible running count is Blocked", () =>
{
    var files = Mcy();
    files["mcy-status.txt"] = B("Database contains 2 cached results.\n" +
        "Tagged 1 mutations as \"COVERED\".\nTagged 1 mutations as \"UNCOVERED\".\n" +
        "Queued 0 \"eq_bmc\" tests, 1 running.\n");
    var x = Audit("mcy", files);
    Require(x.State == FormalReportState.Blocked && Has(x, "MalformedMcyStatistics"),
        "Impossible running count ignored");
});
Check("MCY incorrect tag statistics are Blocked", () =>
{
    var files = Mcy();
    files["mcy-status.txt"] = B("Database contains 2 cached results.\n" +
        "Tagged 2 mutations as \"COVERED\".\nTagged 1 mutations as \"UNCOVERED\".\n");
    var x = Audit("mcy", files);
    Require(x.State == FormalReportState.Blocked && Has(x, "McyTagCountMismatch"),
        "Forged tag summary accepted");
});
Check("MCY missing tag count for observed COVERED must be Blocked", () =>
{
    var files = Mcy();
    files["mcy-status.txt"] = B("Database contains 2 cached results.\n");
    var x = Audit("mcy", files);
    Require(x.State == FormalReportState.Blocked && Has(x, "McyTagCountMismatch"),
        "Missing mutation statistics accepted");
});
Check("MCY insufficient cached evidence cannot claim complete campaign", () =>
{
    var files = Mcy();
    files["mcy-status.txt"] = B("Database contains 1 cached results.\n" +
        "Tagged 1 mutations as \"COVERED\".\nTagged 1 mutations as \"UNCOVERED\".\n");
    var x = Audit("mcy", files);
    Require(x.State == FormalReportState.Blocked && Has(x, "InsufficientMcyResults"),
        "Insufficient cached results accepted");
});
Check("MCY duplicate cached total is Blocked", () =>
{
    var files = Mcy();
    files["mcy-status.txt"] = B("Database contains 2 cached results.\n" +
        "Database contains 2 cached results.\n" +
        "Tagged 1 mutations as \"COVERED\".\nTagged 1 mutations as \"UNCOVERED\".\n");
    Require(Has(Audit("mcy", files), "MalformedMcyStatistics"), "Duplicate totals accepted");
});
Check("MCY valid per-test cached statistics are supported", () =>
{
    var files = Mcy();
    files["mcy-status.txt"] = B("Database contains 2 cached results.\n" +
        "Database contains 1 cached \"PASS\" results for \"sim\".\n" +
        "Database contains 1 cached \"FAIL\" results for \"eq\".\n" +
        "Tagged 1 mutations as \"COVERED\".\nTagged 1 mutations as \"UNCOVERED\".\n");
    var x = Audit("mcy", files);
    Require(x.State == FormalReportState.Unqualified, "Valid MCY detailed statistics rejected");
});
Check("MCY unresolved custom tag cannot imply complete campaign", () =>
{
    var files = Mcy();
    files["mcy-list.txt"] = B("1: COVERED\n2: UNCOVERED NOC\n");
    Require(Has(Audit("mcy", files), "IncompleteMutationCampaign"),
        "Unreviewed mutation tag silently treated as complete");
});
Check("MCY both COVERED and UNCOVERED on one mutation blocked", () =>
{
    var files = Mcy();
    files["mcy-list.txt"] = B("1: COVERED UNCOVERED\n2: UNCOVERED\n");
    Require(Has(Audit("mcy", files), "IncompleteMutationCampaign"),
        "Contradictory mutation tags accepted");
});

Check("Oversized selected-ID array is Blocked before cloning", () =>
{
    var files = Sby();
    var excessive = Enumerable.Range(0, 513).Select(x => "p" + x).ToArray();
    var x = Audit("sby", files, Scope() with { PropertyIds = excessive });
    Require(x.State == FormalReportState.Blocked && Has(x, "TooManySelectedIds"),
        "Oversized selected IDs were copied or trusted");
    Require(x.Scope.PropertyIds.Count == 0, "Oversized input retained in UI result");
});

Check("SBY root PASS disagrees with native DONE FAIL summary", () =>
{
    var files = Sby();
    files["logfile.txt"] = B("SBY [case] DONE (FAIL, rc=2)\n");
    var x = Audit("sby", files);
    Require(x.State == FormalReportState.Blocked && Has(x, "SbyLogStatusMismatch"),
        "Contradictory SBY summary was ignored");
});
Check("SBY PASS with a truncated logfile and no DONE is Blocked", () =>
{
    var files = Sby();
    files["logfile.txt"] = B("SBY [case] engine_0: Starting bounded model check\n");
    var x = Audit("sby", files);
    Require(x.RawVerdict == "PASS" && x.State == FormalReportState.Blocked && Has(x, "MissingSbyDone"),
        "Incomplete SBY log retained an unqualified PASS");
});
Check("SBY duplicate terminal DONE records are Blocked", () =>
{
    var files = Sby();
    files["logfile.txt"] = B("SBY [case] DONE (PASS, rc=0)\nSBY [case] DONE (PASS, rc=0)\n");
    var x = Audit("sby", files);
    Require(x.State == FormalReportState.Blocked && Has(x, "DuplicateSbyDone"),
        "Composite SBY terminal log was accepted");
});
Check("SBY truncated terminal record is Blocked", () =>
{
    var files = Sby();
    files["logfile.txt"] = B("SBY [case] DONE (PASS, rc=");
    var x = Audit("sby", files);
    Require(x.State == FormalReportState.Blocked && Has(x, "MalformedSbyDone"),
        "Truncated terminal record was accepted");
});
Check("SBY valid and malformed terminal records are Blocked", () =>
{
    var files = Sby();
    files["logfile.txt"] = B("SBY [case] DONE (PASS, rc=0)\nSBY [case] DONE (FAIL,\n");
    var x = Audit("sby", files);
    Require(x.State == FormalReportState.Blocked && Has(x, "MalformedSbyDone"),
        "Malformed additional terminal record was ignored");
});
Check("MCY cached result detail subtotal must equal total when present", () =>
{
    var files = Mcy();
    files["mcy-status.txt"] = B("Database contains 2 cached results.\n" +
        "Database contains 1 cached \"PASS\" results for \"sim\".\n" +
        "Tagged 1 mutations as \"COVERED\".\nTagged 1 mutations as \"UNCOVERED\".\n");
    var x = Audit("mcy", files);
    Require(x.State == FormalReportState.Blocked && Has(x, "McyResultCountMismatch"),
        "MCY truncated cached statistics accepted");
});

Check("Case-folded artifact aliases are rejected consistently across OS", () =>
{
    var files = Sby();
    files["STATUS"] = B("FAIL\n");
    try
    {
        _ = new NativeFormalSnapshot(files);
        throw new Exception("Case-fold collision accepted");
    }
    catch (ArgumentException) { }
});
var localReport = Directory.CreateTempSubdirectory("cw-formal-capture-");
try
{
    await File.WriteAllTextAsync(Path.Combine(localReport.FullName, "status"), "PASS\n");
    await File.WriteAllTextAsync(Path.Combine(localReport.FullName, "logfile.txt"), "SBY [case] DONE (PASS, rc=0)\n");
    var statusPath = Path.Combine(localReport.FullName, "status");
    var logPath = Path.Combine(localReport.FullName, "logfile.txt");
    Require(NativeFormalFileCapture.MapSelectedFiles(localReport.FullName, [logPath, statusPath])
        .SequenceEqual(new[] { "logfile.txt", "status" }), "Picker mapping lost selected order");
    try { NativeFormalFileCapture.MapSelectedFiles(localReport.FullName, [statusPath, statusPath]); throw new Exception("Duplicate picker selection accepted"); }
    catch (InvalidDataException) { }
    try { NativeFormalFileCapture.MapSelectedFiles(localReport.FullName, [Path.Combine(Path.GetTempPath(), "outside-status")]); throw new Exception("Outside picker selection accepted"); }
    catch (InvalidDataException) { }
    var capture = await NativeFormalFileCapture.LoadAsync(localReport.FullName, ["status", "logfile.txt"]);
    var mutablePaths = new List<string> { "status", "logfile.txt" };
    var pendingCapture = NativeFormalFileCapture.LoadAsync(localReport.FullName, mutablePaths);
    mutablePaths.Clear(); mutablePaths.Add("../outside");
    var frozenCapture = await pendingCapture;
    Require(frozenCapture.FileSha256.Keys.OrderBy(x => x, StringComparer.Ordinal)
        .SequenceEqual(new[] { "logfile.txt", "status" }), "captured report selection changed during async read");
    var unscoped = capture.InspectWithoutScope("sby");
    Require(unscoped.State == FormalReportState.Blocked && unscoped.RawVerdict == "PASS" &&
            unscoped.Diagnostics.Contains("InvalidAnchor:RTL"), "Unscoped PASS gained trust");
    await capture.RequireCurrentAsync();
    Require(await capture.PreviewCurrentTextAsync("status") == "PASS\n", "current captured preview");
    Require((await capture.PreviewCurrentTextPageAsync("status", 0)).Text == "PASS\n", "current captured page");
    using var monitor = await CircuitWeave.Studio.Schematic.External.YosysObservationMonitor.StartAsync(
        localReport.FullName, capture.FileSha256.Keys.ToArray(), ct => capture.RequireCurrentAsync(ct));
    await File.WriteAllTextAsync(Path.Combine(localReport.FullName, "unrelated.txt"), "unrelated");
    await Task.Delay(200);
    Require(!monitor.Completion.IsCompleted, "Unselected report file invalidated capture");
    await File.WriteAllTextAsync(Path.Combine(localReport.FullName, "status"), "FAIL\n");
    Require((await monitor.Completion.WaitAsync(TimeSpan.FromSeconds(5))).Kind ==
            CircuitWeave.Studio.Schematic.External.YosysObservationCompletionKind.Stale,
        "Changed selected report did not invalidate capture");
    File.Delete(Path.Combine(localReport.FullName, "unrelated.txt"));
    try { await capture.RequireCurrentAsync(); throw new Exception("Stale report accepted"); }
    catch (InvalidDataException) { }
    try { await capture.PreviewCurrentTextAsync("logfile.txt"); throw new Exception("Preview accepted stale sibling"); }
    catch (InvalidDataException) { }
    try { await capture.PreviewCurrentTextPageAsync("logfile.txt", 0); throw new Exception("Paged preview accepted stale sibling"); }
    catch (InvalidDataException) { }
    try { await NativeFormalFileCapture.LoadAsync(localReport.FullName, ["../status"]); throw new Exception("Traversal accepted"); }
    catch (ArgumentException) { }
    try { await NativeFormalFileCapture.LoadAsync(localReport.FullName, ["status", "STATUS"]); throw new Exception("Alias accepted"); }
    catch (ArgumentException) { }
    using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
    try { await NativeFormalFileCapture.LoadAsync(localReport.FullName, ["status"], cancelled.Token); throw new Exception("Cancellation ignored"); }
    catch (OperationCanceledException) { }
    Console.WriteLine("PASS explicit file capture, unscoped PASS blocked, stale, traversal, alias and cancellation");

#if DEBUG
    if (OperatingSystem.IsWindows())
    {
        var raceRoot = Directory.CreateTempSubdirectory("cw-formal-race-root-");
        var raceOutside = Directory.CreateTempSubdirectory("cw-formal-race-outside-");
        string selectedDirectory = Path.Combine(raceRoot.FullName, "selected");
        string movedDirectory = Path.Combine(raceRoot.FullName, "selected-original");
        string junctionPath = selectedDirectory;
        string outsideFile = Path.Combine(raceOutside.FullName, "status");
        string selectedFile = Path.Combine(selectedDirectory, "status");
        try
        {
            Directory.CreateDirectory(selectedDirectory);
            await File.WriteAllTextAsync(selectedFile, "inside\n");
            await File.WriteAllTextAsync(outsideFile, "outside\n");
            var positiveRaceRead = await NativeFormalFileCapture.LoadAsync(raceRoot.FullName, ["selected/status"]);
            Require(positiveRaceRead.Snapshot.PreviewText("selected/status") == "inside\n",
                "normal in-root formal report read failed before race control");
        }
        catch
        {
            raceRoot.Delete(recursive: true);
            raceOutside.Delete(recursive: true);
            throw;
        }
        bool writerDenied = false;
        try
        {
            NativeFormalFileCapture.AfterOpenProbe = _ =>
            {
                NativeFormalFileCapture.AfterOpenProbe = null;
                try
                {
                    using var writer = new FileStream(selectedFile, FileMode.Open, FileAccess.Write,
                        FileShare.ReadWrite | FileShare.Delete);
                    throw new Exception("A competing writer opened while the formal capture held its read handle.");
                }
                catch (IOException) { writerDenied = true; }
            };
            _ = await NativeFormalFileCapture.LoadAsync(raceRoot.FullName, ["selected/status"]);
            NativeFormalFileCapture.AfterOpenProbe = null;
            Require(writerDenied, "Windows formal capture did not exclude a competing writer.");
            Console.WriteLine("PASS Windows formal capture read handle denies a competing writer open");
            passed++;
        }
        catch
        {
            NativeFormalFileCapture.AfterOpenProbe = null;
            raceRoot.Delete(recursive: true);
            raceOutside.Delete(recursive: true);
            throw;
        }
        bool swapped = false;
        bool directoryMoved = false;
        bool junctionCreated = false;
        NativeFormalFileCapture.BeforeOpenProbe = path =>
        {
            if (!string.Equals(path, selectedFile, StringComparison.OrdinalIgnoreCase) || swapped) return;
            Directory.Move(selectedDirectory, movedDirectory);
            directoryMoved = true;
            JunctionFixture.Create(selectedDirectory, raceOutside.FullName);
            junctionCreated = true;
            swapped = true;
        };
        try
        {
            try
            {
                await NativeFormalFileCapture.LoadAsync(raceRoot.FullName, ["selected/status"]);
                throw new Exception("Formal capture followed a directory junction swapped after path validation");
            }
            catch (IOException ex) when (swapped &&
                ex.Message.Contains("resolved to a different path", StringComparison.Ordinal))
            {
                Console.WriteLine("PASS Windows formal capture detects an outside directory junction replaced after preflight");
                passed++;
            }
        }
        finally
        {
            NativeFormalFileCapture.BeforeOpenProbe = null;
            if (junctionCreated)
            {
                Require(JunctionFixture.IsJunctionTo(junctionPath, raceOutside.FullName),
                    "formal capture race junction target changed; fixture retained");
                Directory.Delete(junctionPath);
            }
            if (directoryMoved) Directory.Move(movedDirectory, selectedDirectory);

            string movedFile = selectedFile + ".original";
            bool fileMoved = false;
            bool hardLinkCreated = false;
            bool hardLinkAttempted = false;
            NativeFormalFileCapture.BeforeOpenProbe = path =>
            {
                if (!string.Equals(path, selectedFile, StringComparison.OrdinalIgnoreCase) || hardLinkAttempted) return;
                hardLinkAttempted = true;
                File.Move(selectedFile, movedFile);
                fileMoved = true;
                if (!JunctionFixture.CreateHardLink(selectedFile, outsideFile, IntPtr.Zero))
                    throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(), "Could not create the in-volume report hardlink race fixture.");
                hardLinkCreated = true;
            };
            try
            {
                try
                {
                    await NativeFormalFileCapture.LoadAsync(raceRoot.FullName, ["selected/status"]);
                    throw new Exception("Formal capture accepted a hardlink substituted after path validation");
                }
                catch (IOException ex) when (hardLinkCreated &&
                    ex.Message.Contains("multiple hard links", StringComparison.Ordinal))
                {
                    Console.WriteLine("PASS Windows formal capture rejects an outside hardlink substituted after preflight");
                    passed++;
                }
            }
            finally
            {
                NativeFormalFileCapture.BeforeOpenProbe = null;
                if (hardLinkCreated) File.Delete(selectedFile);
                if (fileMoved) File.Move(movedFile, selectedFile);
            }
            raceRoot.Delete(recursive: true);
            raceOutside.Delete(recursive: true);
        }
    }
#endif
}
finally { localReport.Delete(recursive: true); }
Console.WriteLine($"EXT06 passed {passed} cases plus file capture (native-format fixtures; no EDA tool executed).");

if (args.Length == 1 && args[0] == "--release-no-race-seam")
{
    const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic;
    if (typeof(NativeFormalFileCapture).GetProperty("BeforeOpenProbe", flags) is not null ||
        typeof(NativeFormalFileCapture).GetProperty("AfterOpenProbe", flags) is not null)
        throw new Exception("Debug-only formal-capture race probe leaked into Release.");
    Console.WriteLine("PASS Release assembly omits the Debug-only formal-capture race probe");
}
else if (args.Length == 2 && args[0] == "--real-sby-report")
{
    var capture = await NativeFormalFileCapture.LoadAsync(Path.GetFullPath(args[1]), ["status", "logfile.txt"]);
    var result = capture.InspectWithoutScope("sby");
    Require(result.RawVerdict == "PASS" && result.State == FormalReportState.Blocked &&
            !result.Diagnostics.Contains("MalformedSbyStatus") && result.Diagnostics.Contains("InvalidAnchor:RTL"),
        "Real SBY report was not recognized as an unscoped blocked PASS.");
    await capture.RequireCurrentAsync();
    Console.WriteLine("PASS real SBY status/log captured; unscoped PASS remains BLOCKED");
}
else if (args.Length == 3 && args[0] == "--real-sby-fail")
{
    string id = args[2];
    if (id.Length is < 1 or > 192 || id.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '_' or '.' or '$' or ':' or '/' or '[' or ']' or '-')))
        throw new ArgumentException("Supply one expected native property ID captured independently for this test.");
    var capture = await NativeFormalFileCapture.LoadAsync(Path.GetFullPath(args[1]), ["status", "logfile.txt", "engine_0/trace.vcd"]);
    var unscoped = capture.InspectWithoutScope("sby");
    Require(unscoped.RawVerdict == "FAIL" && unscoped.State == FormalReportState.Blocked &&
        unscoped.Diagnostics.Contains("InvalidAnchor:RTL"), "Real FAIL was not blocked without scope");
    var scope = Scope([id]); // Synthetic test anchors only, never producer evidence.
    var request = new ExternalFormalReportRequest(capture.Snapshot.Digest, "sby", NativeFormalReportReader.Format,
        scope.RtlDigest, scope.PropertySetDigest) { SbyRunDirectoryName = capture.ReportDirectoryName };
    var observed = NativeFormalReportReader.Inspect(request, capture.Snapshot, scope);
    Require(observed.State == FormalReportState.Failed && observed.Witnesses.Count == 1 &&
        observed.Witnesses[0].PropertyId == id && observed.Witnesses[0].RelativePath == "engine_0/trace.vcd",
        "Real FAIL property or VCD was not mapped: " + string.Join(",", observed.Diagnostics));
    await capture.RequireCurrentAsync();
    Console.WriteLine("PASS real SBY FAIL and VCD: synthetic scope only; unscoped result BLOCKED");
}
else if (args.Length == 2 && args[0] == "--real-eqy-partial")
{
    var capture = await NativeFormalFileCapture.LoadAsync(Path.GetFullPath(args[1]),
        ["partition.list", "summary_targets.list", "logfile.txt"]);
    var result = capture.InspectWithoutScope("eqy");
    Require(result.State == FormalReportState.Blocked && result.RawVerdict == "NOT_RUN" &&
        result.Diagnostics.Contains("PartialEqyCapture"), "Real incomplete EQY run was not identified as partial");
    await capture.RequireCurrentAsync();
    Console.WriteLine("PASS real incomplete EQY report remains BLOCKED as partial capture");
}
else if (args.Length == 2 && args[0] == "--real-mcy-incomplete")
{
    var capture = await NativeFormalFileCapture.LoadAsync(Path.GetFullPath(args[1]), ["mcy-status.txt", "mcy-list.txt"]);
    var scope = Scope(mutations: ["1", "2", "3", "4"]); // Synthetic test anchors only.
    var request = new ExternalFormalReportRequest(capture.Snapshot.Digest, "mcy", NativeFormalReportReader.Format,
        scope.RtlDigest, scope.PropertySetDigest);
    var observed = NativeFormalReportReader.Inspect(request, capture.Snapshot, scope);
    Require(observed.State == FormalReportState.Blocked && observed.RawVerdict == "CAMPAIGN" &&
        observed.Diagnostics.Contains("InsufficientMcyResults") &&
        observed.Items.Count(x => x.Kind == FormalItemKind.Mutation) == 4,
        "Real untested MCY mutations were not blocked: " + string.Join(",", observed.Diagnostics));
    var unscoped = capture.InspectWithoutScope("mcy");
    Require(unscoped.State == FormalReportState.Blocked && unscoped.Diagnostics.Contains("InvalidAnchor:RTL"),
        "Unscoped MCY report gained trust");
    await capture.RequireCurrentAsync();
    Console.WriteLine("PASS real MCY tags with zero test results remain BLOCKED; synthetic scope only");
}
else if (args.Length != 0) throw new ArgumentException("Use --real-sby-report <dir>, --real-sby-fail <dir> <expected property ID>, --real-eqy-partial <dir>, or --real-mcy-incomplete <dir>.");

static class JunctionFixture
{
    internal static void Create(string linkPath, string targetPath)
    {
        Directory.CreateDirectory(linkPath);
        try
        {
            using SafeFileHandle handle = OpenReparsePoint(linkPath, 0x40000000);
            string substitute = @"\??\" + Path.GetFullPath(targetPath);
            string print = Path.GetFullPath(targetPath);
            byte[] substituteBytes = Encoding.Unicode.GetBytes(substitute);
            byte[] printBytes = Encoding.Unicode.GetBytes(print);
            byte[] pathBuffer = new byte[substituteBytes.Length + sizeof(char) + printBytes.Length + sizeof(char)];
            Buffer.BlockCopy(substituteBytes, 0, pathBuffer, 0, substituteBytes.Length);
            Buffer.BlockCopy(printBytes, 0, pathBuffer, substituteBytes.Length + sizeof(char), printBytes.Length);
            ushort dataLength = checked((ushort)(8 + pathBuffer.Length));
            byte[] buffer = new byte[8 + dataLength];
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(0, 4), 0xA0000003);
            System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(4, 2), dataLength);
            System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(10, 2), (ushort)substituteBytes.Length);
            System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(12, 2), (ushort)(substituteBytes.Length + sizeof(char)));
            System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(14, 2), (ushort)printBytes.Length);
            Buffer.BlockCopy(pathBuffer, 0, buffer, 16, pathBuffer.Length);
            if (!DeviceIoControl(handle, 0x000900A4, buffer, (uint)buffer.Length, IntPtr.Zero, 0, out _, IntPtr.Zero))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(), "Could not create formal-capture race junction.");
        }
        catch
        {
            try { Directory.Delete(linkPath); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            throw;
        }
    }

    internal static bool IsJunctionTo(string linkPath, string targetPath)
    {
        using SafeFileHandle handle = OpenReparsePoint(linkPath, 0x80000000);
        byte[] buffer = new byte[16 * 1024];
        if (!DeviceIoControl(handle, 0x000900A8, Array.Empty<byte>(), 0, buffer, (uint)buffer.Length, out uint returned, IntPtr.Zero) || returned < 16)
            return false;
        if (System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(0, 4)) != 0xA0000003) return false;
        ushort offset = System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(buffer.AsSpan(8, 2));
        ushort length = System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(buffer.AsSpan(10, 2));
        string substitute = Encoding.Unicode.GetString(buffer, 16 + offset, length);
        string expected = @"\??\" + Path.GetFullPath(targetPath);
        return string.Equals(substitute.TrimEnd('\\'), expected.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
    }

    private static SafeFileHandle OpenReparsePoint(string path, uint access)
    {
        SafeFileHandle handle = CreateFileW(path, access, 7, IntPtr.Zero, 3,
            0x02000000 | 0x00200000, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            int error = Marshal.GetLastWin32Error();
            handle.Dispose();
            throw new System.ComponentModel.Win32Exception(error, "Could not open formal-capture test reparse point.");
        }
        return handle;
    }

    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string path, uint desiredAccess, uint shareMode,
        IntPtr securityAttributes, uint creationDisposition, uint flagsAndAttributes, IntPtr templateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(SafeFileHandle device, uint controlCode, byte[] input,
        uint inputLength, IntPtr output, uint outputLength, out uint bytesReturned, IntPtr overlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(SafeFileHandle device, uint controlCode, byte[] input,
        uint inputLength, [Out] byte[] output, uint outputLength, out uint bytesReturned, IntPtr overlapped);

    [DllImport("kernel32.dll", EntryPoint = "CreateHardLinkW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool CreateHardLink(string newLinkName, string existingFileName, IntPtr securityAttributes);
}
