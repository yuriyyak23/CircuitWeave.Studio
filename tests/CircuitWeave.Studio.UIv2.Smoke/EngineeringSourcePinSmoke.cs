using CircuitWeave.Studio.UIv2.Source;
using System.Security.Cryptography;
using System.Text;

/// <summary>Test-only display pins, never execution locks or admitted hardware evidence.</summary>
internal static class EngineeringSourcePinSmoke
{
    public static int Run()
    {
        int count = 0;
        void Check(bool condition, string name)
        {
            count++;
            if (!condition) throw new InvalidOperationException("E source pin: " + name);
        }
        const string file = "test.cs";
        static string Hash(string text) => Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
        static SourceComparisonPin Pin(string text, long revision)
        {
            var identity = new SourceDocumentIdentity(SourceDocumentIdentity.CurrentSchema,
                "test-project", revision, "inventory", new string('a', 64),
                "capture", new string('b', 64), "test.cs", Hash(text),
                Encoding.UTF8.GetByteCount(text), "assembly", "type", "member", "entry");
            return SourceComparisonPin.Capture(identity,
                SourceDocumentModel.Create("test.cs", Hash(text), text))!;
        }

        var a = Pin("a", 1);
        var b = Pin("b", 2);
        Check(SourceComparisonResult.Compare(a, b).Changed == 1, "changed captured text");
        Check(!SourceComparisonResult.Compare(a, b with { Document = a.Document }).Comparable,
            "swapped document refused");
        Check(!SourceComparisonResult.Compare(a, b with {
            Identity = b.Identity with { InventoryArtifactSha256 = "bad" }
        }).Comparable, "malformed container pin refused");
        Check(!SourceComparisonResult.Compare(a, b with {
            Identity = b.Identity with { Schema = "unknown" }
        }).Comparable, "unsupported identity schema refused");
        Check(SourceComparisonPin.Capture(b.Identity with { RawByteLength = -1 }, b.Document) is null,
            "invalid raw byte length refused at capture");
        Check(!SourceComparisonResult.Compare(a, a with {
            Identity = a.Identity with { Revision = 2, RawByteLength = 9 }
        }).Comparable, "equal raw pins with contradictory lengths refused");
        Check(!SourceComparisonResult.Compare(a, a with {
            Identity = a.Identity with { Revision = 2 },
            Document = SourceDocumentModel.Create(file, a.Identity.RawCapturedFileSha256, "other")
        }).Comparable, "equal raw pin with different decoded digest refused");
        Check(SourceComparisonResult.Compare(a, a with {
            Identity = a.Identity with { Revision = 2 }
        }).Comparable, "consistent read-only digest comparison");
        var largeA = Pin(string.Concat(Enumerable.Repeat("a\n", 12001)), 1);
        var largeB = Pin(string.Concat(Enumerable.Repeat("b\n", 12001)), 2);
        var result = SourceComparisonResult.Compare(largeA, largeB);
        Check(result.Comparable && result.Partial &&
            result.ComparedBefore == SourceComparisonResult.MaxComparedLines &&
            result.ComparedAfter == SourceComparisonResult.MaxComparedLines &&
            result.Rows.Count <= SourceComparisonResult.MaxDisplayedChanges,
            "actual high-cardinality fixture remains bounded and partial");
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        bool cancelled = false;
        try { _ = SourceComparisonResult.Compare(largeA, largeB, cts.Token); }
        catch (OperationCanceledException) { cancelled = true; }
        Check(cancelled, "cancel before compare");
        return count;
    }
}
