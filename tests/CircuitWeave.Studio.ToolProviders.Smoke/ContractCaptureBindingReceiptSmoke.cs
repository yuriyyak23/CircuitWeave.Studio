using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CircuitWeave.Studio.Integration;

// Synthetic wire/domain vectors only. No HB execution or live capture evidence.
internal static class ContractCaptureBindingReceiptSmoke
{
    private static string Pin(char value) => new(value, 64);
    private static byte[] Bytes(string value) => Encoding.UTF8.GetBytes(value);
    private static string Sha(ReadOnlySpan<byte> value) => Convert.ToHexStringLower(SHA256.HashData(value));

    public static void Run()
    {
        foreach (var form in Enum.GetValues<StudioCSharpHlsCaptureRequestForm>())
        {
            string profile = form == StudioCSharpHlsCaptureRequestForm.DirectPacked ? "hwp-packed-transition-v1" : "hwp-scalar-v1";
            string snapshot = $$"""{"projectSha256":"{{Pin('a')}}","targetFramework":"net11.0"}""";
            string tool = """{"sdkVersion":"11.0.101","languageVersion":"15.0","roslynVersion":"5.0","backendId":"circt","circtExecutablePath":null,"circtExecutableSha256":null}""";
            string source = $$"""{"repository":"repo","commit":"{{new string('b', 40)}}"}""";
            string inner = $$"""{"schemaVersion":"circuitweave.csharp-hls-request/v17","profileId":"{{profile}}","configuration":"Release","captureSha256":"{{Pin('c')}}","snapshot":{{snapshot}},"toolchain":{{tool}},"sourceIdentity":{{source}}}""";
            string innerSha = Sha(Bytes(inner));
            bool wrapped = form == StudioCSharpHlsCaptureRequestForm.ExplicitTransition;
            byte[] request = Bytes(wrapped ? $$"""{"schemaVersion":"circuitweave.csharp-hls-transition-request/v1","transition":{},"requestSha256":"{{innerSha}}","request":{{inner}}}""" : inner);
            // Independently constructed expected canonical bytes; not the production helper.
            string identity = $$$"""{"domain":"hardwarebridge/core-hls-compilation-snapshot/v1","schema":"circuitweave.csharp-hls-request/v17","profile":"{{{profile}}}","configuration":"Release","captureSha256":"{{{Pin('c')}}}","projectSha256":"{{{Pin('a')}}}","snapshot":{{{snapshot}}},"toolchain":{"SdkVersion":"11.0.101","LanguageVersion":"15.0","RoslynVersion":"5.0","BackendId":"circt","CirctExecutablePath":null,"CirctExecutableSha256":null},"sourceIdentity":{"Repository":"repo","Commit":"{{{new string('b', 40)}}}"}}""";
            StudioCSharpHlsCaptureBindingExpectedV1 expected = new(form, new string('d', 32), Pin('c'),
                Sha(Bytes(identity)), Sha(request), wrapped ? innerSha : null,
                Pin('e'), Pin('f'), Pin('1'), Pin('2'), Pin('a'), "Release", "net11.0", "11.0.101", "build", "node");
            JsonObject row = new()
            {
                ["schema"] = "hardwarebridge/csc-request-binding-receipt/v1",
                ["runId"] = expected.RunId, ["captureSha256"] = expected.CaptureSha256,
                ["snapshotSha256"] = expected.SnapshotSha256, ["requestSha256"] = expected.RequestSha256,
                ["scalarRequestSha256"] = expected.ScalarRequestSha256, ["cscLogSha256"] = expected.CscLogSha256,
                ["compilerSha256"] = expected.CompilerSha256, ["responseSha256"] = expected.ResponseSha256,
                ["targetInputReceiptSha256"] = expected.TargetInputReceiptSha256, ["projectSha256"] = expected.ProjectSha256,
                ["configuration"] = expected.Configuration, ["targetFramework"] = expected.TargetFramework,
                ["sdkVersion"] = expected.SdkVersion, ["buildRunId"] = expected.BuildRunId, ["nodeKey"] = expected.NodeKey
            };
            byte[] receipt = Seal(row);
            string pin = Sha(receipt);
            var valid = CSharpHlsCaptureBindingReceiptReaderV1.Read(receipt, pin, request, expected, true);
            Check(valid.Status == StudioCSharpHlsCaptureBindingStatus.StructuralBindingMatched &&
                valid.Receipt?.SnapshotSha256 == expected.SnapshotSha256 && valid.ReceiptBytesSha256 == pin,
                "exact wire and HB snapshot binding");
            Check(CSharpHlsCaptureBindingReceiptReaderV1.Read([], null, request, expected, false).Status ==
                StudioCSharpHlsCaptureBindingStatus.NotEstablished, "optional absent");
            Refuse([], null, request, expected, true);
            Refuse([], pin, request, expected, false);
            Refuse(receipt, null, request, expected, false);
            Refuse(receipt, Pin('0'), request, expected, true);
            Refuse(receipt, pin, [.. request, (byte)' '], expected, true);
            Refuse(new byte[CSharpHlsCaptureBindingReceiptReaderV1.MaximumReceiptBytes + 1], pin, request, expected, true);
            // Recompute external and internal receipt pins after every field mutation:
            // a self-consistent forgery still cannot match independently frozen context.
            foreach (string field in row.Select(x => x.Key).Where(x => x != "receiptSha256").ToArray())
            {
                JsonObject changed = (JsonObject)row.DeepClone();
                changed[field] = field.EndsWith("Sha256", StringComparison.Ordinal) ? Pin('9') :
                    field == "runId" ? new string('9', 32) : "other";
                byte[] forged = Seal(changed);
                Refuse(forged, Sha(forged), request, expected, true);
            }
            JsonObject bad = (JsonObject)row.DeepClone();
            bad["receiptSha256"] = Pin('0');
            byte[] badDigest = Bytes(bad.ToJsonString());
            Refuse(badDigest, Sha(badDigest), request, expected, true);
            string json = Encoding.UTF8.GetString(receipt);
            byte[] duplicate = Bytes(json[..^1] + ",\"runId\":\"other\"}");
            Refuse(duplicate, Sha(duplicate), request, expected, true);
            bad = (JsonObject)row.DeepClone(); bad.Remove("scalarRequestSha256");
            byte[] missing = Bytes(bad.ToJsonString());
            Refuse(missing, Sha(missing), request, expected, true);
            bad = (JsonObject)row.DeepClone(); bad["extra"] = "ignored";
            byte[] unknown = Bytes(bad.ToJsonString());
            Refuse(unknown, Sha(unknown), request, expected, true);
            // Self-consistent receipt + expected snapshot substitution still fails
            // against the actual independently pinned request's HB domain.
            bad = (JsonObject)row.DeepClone(); bad["snapshotSha256"] = Pin('0');
            byte[] wrongSnapshot = Seal(bad);
            Refuse(wrongSnapshot, Sha(wrongSnapshot), request, expected with { SnapshotSha256 = Pin('0') }, true);
            // A direct packed request must never be treated as an outer wrapper.
            var wrongForm = wrapped ? StudioCSharpHlsCaptureRequestForm.Scalar : StudioCSharpHlsCaptureRequestForm.ExplicitTransition;
            Refuse(receipt, pin, request, expected with { RequestForm = wrongForm }, true);
            if (wrapped)
            {
                byte[] changedRequest = Bytes(Encoding.UTF8.GetString(request).Replace(innerSha, Pin('8'), StringComparison.Ordinal));
                bad = (JsonObject)row.DeepClone(); bad["requestSha256"] = Sha(changedRequest);
                byte[] wrongInner = Seal(bad);
                Refuse(wrongInner, Sha(wrongInner), changedRequest, expected with { RequestSha256 = Sha(changedRequest) }, true);
            }
        }
        Console.WriteLine("PASS managed ContractCaptureBindingReceiptSmoke (synthetic wire and domain controls; no live capture).");
    }

    private static byte[] Seal(JsonObject row)
    {
        // Upstream default PascalCase serialization, exact declared order, including null.
        string[] fields = ["schema", "runId", "captureSha256", "snapshotSha256", "requestSha256",
            "scalarRequestSha256", "cscLogSha256", "compilerSha256", "responseSha256", "targetInputReceiptSha256",
            "projectSha256", "configuration", "targetFramework", "sdkVersion", "buildRunId", "nodeKey"];
        JsonObject content = new();
        foreach (string field in fields)
            content[char.ToUpperInvariant(field[0]) + field[1..]] = row[field]?.DeepClone();
        row["receiptSha256"] = Sha(Bytes(content.ToJsonString()));
        return Bytes(row.ToJsonString());
    }

    private static void Refuse(byte[] receipt, string? pin, byte[] request, StudioCSharpHlsCaptureBindingExpectedV1 expected, bool required)
    {
        try { _ = CSharpHlsCaptureBindingReceiptReaderV1.Read(receipt, pin, request, expected, required); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("Capture binding negative control was accepted.");
    }

    private static void Check(bool value, string message)
    {
        if (!value) throw new InvalidOperationException("Capture binding smoke: " + message);
    }
}
