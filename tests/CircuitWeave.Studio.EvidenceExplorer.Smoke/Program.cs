using System.Text;
using System.Text.Json.Nodes;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.EvidenceExplorer;

int passed = 0;
void Check(string name, Action assertion)
{
    assertion();
    Console.WriteLine("PASS " + name);
    passed++;
}
void Expect(bool condition, string reason)
{
    if (!condition) throw new InvalidOperationException(reason);
}
bool Has(EvidenceInspectionResult r, string code) => r.Diagnostics.Any(d => d.Code == code);
string D(char digit) => new(digit, 64);
var now = new DateTimeOffset(2026, 11, 10, 12, 0, 0, TimeSpan.Zero);
var expected = new EvidenceInspectionContext(
    now, ExpectedTarget: "rv32-test", ExpectedSmtContext: "smt-0",
    SourceDigest: D('a'), BindingsLockDigest: D('b'), HwirDigest: D('c'),
    RtlDigest: D('d'), TargetDigest: D('e'), ToolchainDigest: D('f'))
{
    EvidenceDigest = D('0'),
    ExpectedDesign = "candidate-cpu",
    ExpectedOracle = "self-declared-oracle",
    ExpectedProperties = ["retire-order", "pc-sequence"],
    ExpectedCycleStart = 0,
    ExpectedCycleEnd = 128
};

byte[] Fixture(Action<JsonObject>? change = null)
{
    var json = new JsonObject
    {
        ["schemaVersion"] = EvidenceMetadataExplorer.MetadataSchema,
        ["reportId"] = "report-001",
        ["declaredStatus"] = "PASSED",
        ["createdUtc"] = "2026-11-10T09:00:00Z",
        ["scope"] = new JsonObject
        {
            ["design"] = "candidate-cpu",
            ["target"] = "rv32-test",
            ["smtContext"] = "smt-0",
            ["oracle"] = "self-declared-oracle",
            ["properties"] = new JsonArray("retire-order", "pc-sequence"),
            ["cycleStart"] = 0,
            ["cycleEnd"] = 128
        },
        ["toolchain"] = new JsonObject
        {
            ["name"] = "pinned-example-provider",
            ["expiresUtc"] = "2027-01-01T00:00:00Z"
        },
        ["provenance"] = new JsonObject
        {
            ["sourceDigest"] = D('a'),
            ["bindingsLockDigest"] = D('b'),
            ["hwirDigest"] = D('c'),
            ["rtlDigest"] = D('d'),
            ["targetDigest"] = D('e'),
            ["toolchainDigest"] = D('f'),
            ["evidenceDigest"] = D('0')
        }
    };
    change?.Invoke(json);
    return Encoding.UTF8.GetBytes(json.ToJsonString());
}
EvidenceInspectionResult Audit(Action<JsonObject>? change = null,
    EvidenceInspectionContext? context = null) =>
    EvidenceMetadataExplorer.Inspect(Fixture(change), context ?? expected);

Check("Candidate PASSED is unqualified, not VerifiedEvidence", () =>
{
    var r = Audit();
    Expect(r.Disposition == EvidenceDisposition.Unqualified, "Candidate must be UNQUALIFIED");
    Expect(r.Trust == StudioDocumentTrust.Untrusted, "Trust must not be upgraded");
    Expect(Has(r, "UntrustedVerdict") && Has(r, "NoIndependentVerifier"), "Missing trust diagnostics");
    Expect(r.DeclaredStatus == "PASSED" && r.Scope.CycleEnd == 128, "Declared scope not preserved");
    Expect(r.Scope.Properties.SequenceEqual(["retire-order", "pc-sequence"]), "Properties not preserved");
    Expect(r.Nodes.Count == 7 && r.Links.Count == 6, "Incomplete provenance chain");
    Expect(r.Nodes.All(n => n.State == EvidenceNodeState.Declared), "Expected declared nodes");
    Expect(r.Links.Any(l => l.FromId == "toolchain" && l.ToId == "evidence"), "Toolchain edge missing");
});
Check("Deterministic graph regardless of JSON property order", () =>
{
    var original = JsonNode.Parse(Fixture())!.AsObject();
    var reordered = new JsonObject();
    foreach (var pair in original.Reverse())
        reordered[pair.Key] = pair.Value?.DeepClone();
    var a = Audit();
    var b = EvidenceMetadataExplorer.Inspect(Encoding.UTF8.GetBytes(reordered.ToJsonString()), expected);
    Expect(a.Nodes.SequenceEqual(b.Nodes) && a.Links.SequenceEqual(b.Links), "Graph depends on JSON key order");
    Expect(a.Diagnostics.SequenceEqual(b.Diagnostics), "Diagnostics depend on JSON key order");
});
Check("Missing input is NOT RUN with missing graph nodes", () =>
{
    var r = EvidenceMetadataExplorer.Inspect(ReadOnlyMemory<byte>.Empty, expected);
    Expect(r.Disposition == EvidenceDisposition.NotRun && Has(r, "NotRun"), "Missing input must be NotRun");
    Expect(r.Nodes.All(n => n.State == EvidenceNodeState.Missing), "Missing chain nodes not explicit");
});
Check("Missing digest explicitly blocked", () =>
{
    var r = Audit(j => j["provenance"]!["evidenceDigest"] = null);
    Expect(r.Disposition == EvidenceDisposition.Blocked && Has(r, "MissingDigest:evidence"), "Missing evidence digest");
    Expect(r.Nodes.Single(n => n.Id == "evidence").State == EvidenceNodeState.Missing, "Evidence node not missing");
});
Check("Source, HWIR and RTL mismatches blocked independently", () =>
{
    var r = Audit(j =>
    {
        j["provenance"]!["sourceDigest"] = D('1');
        j["provenance"]!["hwirDigest"] = D('2');
        j["provenance"]!["rtlDigest"] = D('3');
    });
    Expect(r.Disposition == EvidenceDisposition.Blocked, "Mismatch must block");
    foreach (var id in new[] { "source", "hwir", "rtl" })
    {
        Expect(Has(r, "DigestMismatch:" + id), "Missing mismatch for " + id);
        Expect(r.Nodes.Single(n => n.Id == id).State == EvidenceNodeState.Mismatched, "Graph not marked " + id);
    }
});
Check("Fake claimed signature cannot elevate trust", () =>
{
    var r = Audit(j => j["claimedSignature"] = new JsonObject
    {
        ["signer"] = "fake-root",
        ["signature"] = "definitely-not-verifiable"
    });
    Expect(r.Disposition == EvidenceDisposition.Unqualified && Has(r, "UntrustedSignature"), "Fake signature promoted");
    Expect(r.Trust != StudioDocumentTrust.VerifiedEvidence, "Forged evidence accepted");
});
Check("Self-declared Verified cannot elevate trust", () =>
{
    var r = Audit(j => j["declaredStatus"] = "Verified");
    Expect(r.Disposition == EvidenceDisposition.Unqualified &&
           r.Trust == StudioDocumentTrust.Untrusted, "Self-declared Verified accepted");
});
Check("Unknown report schema rejected", () =>
{
    var r = Audit(j => j["schemaVersion"] = "cwstudio.evidence-metadata/v2");
    Expect(r.Disposition == EvidenceDisposition.Blocked && Has(r, "UnknownSchema"), "Unknown schema not blocked");
});
Check("Incomplete proof scope blocked", () =>
{
    var r = Audit(j => j["scope"]!["properties"] = new JsonArray());
    Expect(r.Disposition == EvidenceDisposition.Blocked && Has(r, "IncompleteScope"), "Incomplete scope accepted");
});
Check("Wrong SMT context blocked", () =>
{
    var r = Audit(j => j["scope"]!["smtContext"] = "smt-1");
    Expect(r.Disposition == EvidenceDisposition.Blocked && Has(r, "SmtContextMismatch"), "Wrong SMT accepted");
});
Check("Mismatched target blocked", () =>
{
    var r = Audit(j => j["scope"]!["target"] = "wrong-target");
    Expect(r.Disposition == EvidenceDisposition.Blocked && Has(r, "TargetMismatch"), "Wrong target accepted");
});
Check("Absent oracle blocked", () =>
{
    var r = Audit(j => j["scope"]!["oracle"] = null);
    Expect(r.Disposition == EvidenceDisposition.Blocked && Has(r, "MissingOracle"), "Missing oracle accepted");
});
Check("Expired toolchain blocked", () =>
{
    var r = Audit(j => j["toolchain"]!["expiresUtc"] = "2026-01-01T00:00:00Z");
    Expect(r.Disposition == EvidenceDisposition.Blocked && Has(r, "ExpiredToolchain"), "Stale toolchain accepted");
});
Check("No independently selected target blocks", () =>
{
    var r = Audit(context: expected with { ExpectedTarget = null });
    Expect(r.Disposition == EvidenceDisposition.Blocked && Has(r, "UnanchoredTarget"), "Target without anchor accepted");
});
Check("Invalid hex is not artifact integrity", () =>
{
    var r = Audit(j => j["provenance"]!["rtlDigest"] = "not-sha256");
    Expect(r.Disposition == EvidenceDisposition.Blocked && Has(r, "InvalidDigest:rtl"), "Invalid digest accepted");
});
Check("Unknown property fails closed", () =>
{
    var r = Audit(j => j["command"] = "never execute me");
    Expect(r.Disposition == EvidenceDisposition.Blocked && Has(r, "MalformedMetadata"), "Unexpected metadata accepted");
});
Check("Duplicate JSON keys fail closed", () =>
{
    var bytes = Encoding.UTF8.GetBytes("{\"schemaVersion\":\"cwstudio.evidence-metadata/v1\",\"schemaVersion\":\"cwstudio.evidence-metadata/v1\"}");
    var r = EvidenceMetadataExplorer.Inspect(bytes, expected);
    Expect(r.Disposition == EvidenceDisposition.Blocked && Has(r, "MalformedMetadata"), "Duplicate JSON key accepted");
});
Check("Oversized payload blocked", () =>
{
    var r = EvidenceMetadataExplorer.Inspect(new byte[EvidenceMetadataExplorer.MaxReportBytes + 1], expected);
    Expect(r.Disposition == EvidenceDisposition.Blocked && Has(r, "ReportTooLarge"), "Size limit bypassed");
});
Check("Pre-cancelled inspect throws cancellation", () =>
{
    using var cancel = new CancellationTokenSource();
    cancel.Cancel();
    try
    {
        _ = EvidenceMetadataExplorer.Inspect(Fixture(), expected, cancel.Token);
        throw new InvalidOperationException("Cancellation ignored");
    }
    catch (OperationCanceledException) { }
});
Check("Streaming input remains read-only and unqualified", () =>
{
    using var input = new MemoryStream(Fixture());
    var r = EvidenceMetadataExplorer.InspectAsync(input, expected).GetAwaiter().GetResult();
    Expect(r.Disposition == EvidenceDisposition.Unqualified && Has(r, "NoIndependentVerifier"), "Stream elevated trust");
});
Check("Stream byte bound enforced", () =>
{
    using var input = new MemoryStream(new byte[EvidenceMetadataExplorer.MaxReportBytes + 1]);
    var r = EvidenceMetadataExplorer.InspectAsync(input, expected).GetAwaiter().GetResult();
    Expect(r.Disposition == EvidenceDisposition.Blocked && Has(r, "ReportTooLarge"), "Stream size limit bypassed");
});

Check("All seven digests must have external anchors", () =>
{
    var r = Audit(context: expected with { EvidenceDigest = null, SourceDigest = null });
    Expect(r.Disposition == EvidenceDisposition.Blocked, "Unanchored evidence cannot be unqualified");
    Expect(Has(r, "MissingAnchor:source") && Has(r, "MissingAnchor:evidence"), "Missing independent anchor diagnostics");
    Expect(r.Nodes.Single(n => n.Id == "source").State == EvidenceNodeState.Unanchored, "Source shown as anchored");
    Expect(r.Nodes.Single(n => n.Id == "evidence").State == EvidenceNodeState.Unanchored, "Evidence shown as anchored");
});
Check("Invalid external digest anchor is blocked", () =>
{
    var r = Audit(context: expected with { HwirDigest = "invalid" });
    Expect(r.Disposition == EvidenceDisposition.Blocked && Has(r, "InvalidAnchor:hwir"), "Malformed external anchor accepted");
});
Check("Evidence digest mismatch is blocked", () =>
{
    var r = Audit(j => j["provenance"]!["evidenceDigest"] = D('1'));
    Expect(r.Disposition == EvidenceDisposition.Blocked && Has(r, "DigestMismatch:evidence"),
           "Evidence artifact mismatch accepted");
});
Check("Digest comparison is case-insensitive and never proof", () =>
{
    var r = Audit(j => j["provenance"]!["sourceDigest"] = D('A'));
    Expect(r.Disposition == EvidenceDisposition.Unqualified &&
           r.Trust == StudioDocumentTrust.Untrusted, "Matching digest promoted or blocked");
});
Check("Wrong design scope blocked", () =>
{
    var r = Audit(j => j["scope"]!["design"] = "another-design");
    Expect(r.Disposition == EvidenceDisposition.Blocked && Has(r, "DesignMismatch"), "Wrong design accepted");
});
Check("Wrong oracle identity blocked", () =>
{
    var r = Audit(j => j["scope"]!["oracle"] = "different-oracle");
    Expect(r.Disposition == EvidenceDisposition.Blocked && Has(r, "OracleMismatch"), "Wrong oracle accepted");
});
Check("Wrong proof property set blocked", () =>
{
    var r = Audit(j => j["scope"]!["properties"] = new JsonArray("retire-order"));
    Expect(r.Disposition == EvidenceDisposition.Blocked && Has(r, "ProofPropertiesMismatch"),
           "Incomplete property set accepted as full scope");
});
Check("Proof property order is not part of the set", () =>
{
    var r = Audit(j => j["scope"]!["properties"] = new JsonArray("pc-sequence", "retire-order"));
    Expect(r.Disposition == EvidenceDisposition.Unqualified, "Equivalent property set should remain unqualified");
});
Check("Wrong cycle interval blocked", () =>
{
    var r = Audit(j => j["scope"]!["cycleEnd"] = 127);
    Expect(r.Disposition == EvidenceDisposition.Blocked && Has(r, "CycleScopeMismatch"), "Narrowed cycle range accepted");
});
Check("Missing selected scope anchors blocked", () =>
{
    var r = Audit(context: expected with
    {
        ExpectedDesign = null,
        ExpectedOracle = null,
        ExpectedProperties = null,
        ExpectedCycleStart = null
    });
    Expect(r.Disposition == EvidenceDisposition.Blocked &&
           Has(r, "UnanchoredDesign") && Has(r, "UnanchoredOracle") &&
           Has(r, "UnanchoredProperties") && Has(r, "UnanchoredCycleBounds"),
           "Missing selected proof scope silently accepted");
});
Check("Toolchain unknown properties fail closed", () =>
{
    var r = Audit(j => j["toolchain"]!["command"] = "untrusted command");
    Expect(r.Disposition == EvidenceDisposition.Blocked && Has(r, "MalformedMetadata"),
           "Unexpected toolchain executable field accepted");
});
Check("Toolchain duplicate property fails closed", () =>
{
    var body = Encoding.UTF8.GetString(Fixture());
    var malformed = body.Replace("\"name\":\"pinned-example-provider\"",
        "\"name\":\"pinned-example-provider\",\"name\":\"forged\"",
        StringComparison.Ordinal);
    Expect(malformed != body, "Test did not inject duplicate key");
    var r = EvidenceMetadataExplorer.Inspect(Encoding.UTF8.GetBytes(malformed), expected);
    Expect(r.Disposition == EvidenceDisposition.Blocked && Has(r, "MalformedMetadata"),
        "Duplicate toolchain key accepted");
});
Check("Noncanonical UTC timestamps fail closed", () =>
{
    foreach (var timestamp in new[] { "2026-11-10Z", "2026-11-10T09:00:00+00:00", "2026-11-10 09:00:00Z" })
    {
        var r = Audit(j => j["createdUtc"] = timestamp);
        Expect(r.Disposition == EvidenceDisposition.Blocked && Has(r, "MalformedMetadata"),
            "Ambiguous timestamp accepted: " + timestamp);
    }
});
Check("Fractional UTC timestamp stays exact", () =>
{
    var r = Audit(j => j["createdUtc"] = "2026-11-10T09:00:00.1234567Z");
    Expect(r.Disposition == EvidenceDisposition.Unqualified &&
           r.CreatedUtc == new DateTimeOffset(2026, 11, 10, 9, 0, 0, TimeSpan.Zero).AddTicks(1234567),
           "Fractional UTC timestamp changed or rejected");
});
Check("Declared failure and non-run cannot look unqualified", () =>
{
    foreach (var claim in new[] { "Failed", "Blocked", "NotRun", "Unknown" })
    {
        var r = Audit(j => j["declaredStatus"] = claim);
        Expect(r.Disposition == EvidenceDisposition.Blocked && Has(r, "DeclaredNonPass"),
            "Negative verdict displayed as unqualified: " + claim);
    }
});
Check("Missing and unsupported declared statuses blocked", () =>
{
    var missing = Audit(j => j["declaredStatus"] = null);
    var unknown = Audit(j => j["declaredStatus"] = "magically-verified");
    Expect(missing.Disposition == EvidenceDisposition.Blocked && Has(missing, "MissingDeclaredStatus"),
        "Missing claim was accepted");
    Expect(unknown.Disposition == EvidenceDisposition.Blocked && Has(unknown, "UnsupportedDeclaredStatus"),
        "Unexpected claim was accepted");
});
Check("Future report creation time blocked", () =>
{
    var r = Audit(j => j["createdUtc"] = "2026-11-11T09:00:00Z");
    Expect(r.Disposition == EvidenceDisposition.Blocked && Has(r, "FutureTimestamp"),
        "Future proof metadata accepted");
});
Console.WriteLine($"S14 evidence smoke: {passed} checks passed; no hardware proof claimed.");
