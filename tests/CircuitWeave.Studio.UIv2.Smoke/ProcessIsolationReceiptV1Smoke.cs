using CircuitWeave.Studio.Integration;

internal static class ProcessIsolationReceiptV1Smoke
{
    internal static int Run()
    {
        int checks = 0;
        void Check(bool ok, string name) { checks++; if (!ok) throw new InvalidOperationException("Process-isolation receipt v1 smoke: " + name); }
        string fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures");
        byte[] positive = File.ReadAllBytes(Path.Combine(fixtures, "positive-candidate.json"));
        var expected = new CSharpHlsProcessIsolationExpectedV1(
            "csharp-hls-produce-v1-" + new string('1', 64), "Prototype", "Prototype", new string('1', 64), new string('2', 64), new string('7', 64),
            "csharp-hls-produce-v1:" + new string('3', 64) + ":" + new string('4', 64), new string('3', 64), new string('4', 64),
            new string('5', 64), new string('6', 64), 4242, 134095968000000000,
            new string('8', 64), new string('9', 64), 8, 536870912, 180000,
            new string('b', 64), new string('c', 64), "3a84151845d357dcbab13aa779e4d963f6f65931190551aec6c7ff85a553f181",
            [new("hwir", "hardwareIr", 3, new string('e', 64))]);
        var read = CSharpHlsProcessIsolationReceiptReaderV1.Read(positive, expected);
        Check(read.Status == CSharpHlsProcessIsolationReceiptStatusV1.StructuralBindingMatched && read.Receipt is not null, "positive fixture structurally binds");
        Check(read.Receipt!.ArtifactCount == 1 && !read.LiveRunAuthenticated && read.Reason == CSharpHlsProcessIsolationReceiptReadResultV1.AuthenticationNotice, "structural match does not authenticate live run");
        Check(read.Receipt.EffectiveMode == "Prototype", "explicit Prototype mode echoed");
        Check(CSharpHlsProcessIsolationReceiptReaderV1.ComputeArtifactSetSha256(expected.Artifacts) == expected.ArtifactSetSha256, "canonical artifact-set digest matches fixture");
        string positiveText = System.Text.Encoding.UTF8.GetString(positive);
        string maximumIsolation = positiveText
            .Replace("\"jobMemoryLimitBytes\": 536870912", "\"jobMemoryLimitBytes\": 8589934592", StringComparison.Ordinal)
            .Replace("\"timeoutMilliseconds\": 180000", "\"timeoutMilliseconds\": 1800000", StringComparison.Ordinal);
        var maximumExpected = expected with { JobMemoryLimitBytes = 8L * 1024 * 1024 * 1024, TimeoutMilliseconds = 1_800_000 };
        Check(CSharpHlsProcessIsolationReceiptReaderV1.Read(System.Text.Encoding.UTF8.GetBytes(maximumIsolation), maximumExpected).Status == CSharpHlsProcessIsolationReceiptStatusV1.StructuralBindingMatched,
            "schema and Core maximum isolation limits accepted");
        string overMemory = maximumIsolation.Replace("\"jobMemoryLimitBytes\": 8589934592", "\"jobMemoryLimitBytes\": 8589934593", StringComparison.Ordinal);
        Check(CSharpHlsProcessIsolationReceiptReaderV1.Read(System.Text.Encoding.UTF8.GetBytes(overMemory), maximumExpected).Status == CSharpHlsProcessIsolationReceiptStatusV1.NotAdmitted,
            "job memory above schema maximum refused");
        string overTimeout = maximumIsolation.Replace("\"timeoutMilliseconds\": 1800000", "\"timeoutMilliseconds\": 1800001", StringComparison.Ordinal);
        Check(CSharpHlsProcessIsolationReceiptReaderV1.Read(System.Text.Encoding.UTF8.GetBytes(overTimeout), maximumExpected).Status == CSharpHlsProcessIsolationReceiptStatusV1.NotAdmitted,
            "timeout above schema maximum refused");
        foreach (string file in Directory.GetFiles(Path.Combine(fixtures, "compat-negative"), "*.json"))
            Check(CSharpHlsProcessIsolationReceiptReaderV1.Read(File.ReadAllBytes(file), expected).Status == CSharpHlsProcessIsolationReceiptStatusV1.NotAdmitted, Path.GetFileName(file) + " refused");
        Check(CSharpHlsProcessIsolationReceiptReaderV1.Read(positive.Concat(" {}"u8.ToArray()).ToArray(), expected).Status == CSharpHlsProcessIsolationReceiptStatusV1.NotAdmitted, "trailing root content refused");
        string duplicate = System.Text.Encoding.UTF8.GetString(positive).Replace("\"disposition\": \"CandidateOnly\",", "\"disposition\": \"CandidateOnly\",\n  \"disposition\": \"CandidateOnly\",", StringComparison.Ordinal);
        Check(CSharpHlsProcessIsolationReceiptReaderV1.Read(System.Text.Encoding.UTF8.GetBytes(duplicate), expected).Status == CSharpHlsProcessIsolationReceiptStatusV1.NotAdmitted, "duplicate member refused");
        Check(CSharpHlsProcessIsolationReceiptReaderV1.Read(positive, expected with { ProcessId = 4243 }).Status == CSharpHlsProcessIsolationReceiptStatusV1.NotAdmitted, "external process pin mismatch refused");
        string wrongDigest = System.Text.Encoding.UTF8.GetString(positive).Replace(expected.ArtifactSetSha256, new string('0', 64), StringComparison.Ordinal);
        Check(CSharpHlsProcessIsolationReceiptReaderV1.Read(System.Text.Encoding.UTF8.GetBytes(wrongDigest), expected).Status == CSharpHlsProcessIsolationReceiptStatusV1.NotAdmitted, "artifact-set digest mismatch refused");
        var changedArtifacts = new[] { expected.Artifacts[0] with { Sha256 = new string('f', 64) } };
        string recomputed = CSharpHlsProcessIsolationReceiptReaderV1.ComputeArtifactSetSha256(changedArtifacts);
        string recomputedReceipt = System.Text.Encoding.UTF8.GetString(positive)
            .Replace(expected.ArtifactSetSha256, recomputed, StringComparison.Ordinal)
            .Replace(new string('e', 64), new string('f', 64), StringComparison.Ordinal);
        Check(CSharpHlsProcessIsolationReceiptReaderV1.Read(System.Text.Encoding.UTF8.GetBytes(recomputedReceipt), expected).Status == CSharpHlsProcessIsolationReceiptStatusV1.NotAdmitted, "recomputed changed artifact rows still fail independent pins");
        return checks;
    }
}
