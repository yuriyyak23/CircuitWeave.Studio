using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Studio.ToolProviders.External;

internal static class HostReceiptV6Smoke
{
    public static void Run(Action<bool, string> check)
    {
        static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
        string challenge = new('a', 64), request = new('b', 64), manifest = new('c', 64);
        byte[] response = "{\"status\":\"CandidateOnly\"}\n"u8.ToArray();
        string digest = Hash(response), empty = Hash([]);
        byte[] frame = [.. Encoding.ASCII.GetBytes($"CW-COMMITTED/1 {challenge} {request} {manifest} {digest}\n"), .. response];
        CSharpHlsHostReceipt receipt = new(CSharpHlsProducerHost.RecoveredReceiptSchema, "synthetic",
            request, new string('d', 64), new string('e', 64), new string('f', 64), new string('1', 64),
            new string('2', 64), new string('3', 64), "synthetic", 0, empty, Hash(frame), manifest, [])
        { Delivery = new("stderr/v1", challenge, digest) };
        check(receipt.MatchesResponse(response), "v6 stderr response binds exact frame");
        var file = receipt with { StandardErrorSha256 = empty, Delivery = new("private-file/v2", challenge, digest) };
        check(file.MatchesResponse(response), "v6 private file binds response and empty streams");
        check(!(file with { StandardOutputSha256 = digest }).MatchesResponse(response), "v6 rejects nonempty stdout");
        check(!(file with { StandardErrorSha256 = digest }).MatchesResponse(response), "v6 file rejects nonempty stderr");
        check(!(receipt with { ManifestSha256 = new string('d', 64) }).MatchesResponse(response), "v6 stderr rejects changed manifest");
        check(!(receipt with { Delivery = new("stderr/v1", new string('d', 64), digest) }).MatchesResponse(response),
            "v6 stderr rejects changed challenge");
        check(!file.MatchesResponse("{\"status\":\"Other\"}\n"u8), "v6 rejects changed response");
        check(!(file with { Delivery = new("unknown", challenge, digest) }).MatchesResponse(response), "v6 rejects unknown channel");
        check(!(file with { Schema = "unknown" }).MatchesResponse(response), "unknown host schema rejected");
        var legacy = receipt with { Schema = CSharpHlsProducerHost.HostReceiptSchema, Delivery = null,
            StandardOutputSha256 = digest, StandardErrorSha256 = empty };
        check(legacy.MatchesResponse(response), "v5 ordinary stdout remains compatible");
        check(!(legacy with { Delivery = file.Delivery }).MatchesResponse(response) &&
            !(file with { Delivery = null }).MatchesResponse(response), "v5/v6 delivery fields cannot be mixed");
        check(!(file with { ExitCode = 2 }).MatchesResponse(response), "v6 nonzero exit refused");
    }

    public static void RunInventory(Action<bool, string> check)
    {
        string root = Directory.CreateTempSubdirectory("cw-openroad-synthetic-").FullName;
        try
        {
            var method = typeof(OpenRoadWslRuntimeSnapshot).GetMethod("EnumerateRegularFiles",
                BindingFlags.NonPublic | BindingFlags.Static)!;
            IEnumerable<string> Enumerate(CancellationToken token) =>
                (IEnumerable<string>)method.Invoke(null, [root, token])!;
            for (int i = 0; i < 4096; i++) File.WriteAllBytes(Path.Combine(root, i + ".bin"), []);
            check(Enumerate(default).Count() == 4096 && OpenRoadWslRuntimeSnapshot.MaximumFileCount == 512,
                "inventory accepts 4096 entries at enumeration boundary");
            File.WriteAllBytes(Path.Combine(root, "overflow.bin"), []);
            bool refused = false;
            try { _ = Enumerate(default).Count(); } catch (InvalidDataException) { refused = true; }
            check(refused, "inventory rejects entry 4097");
            refused = false;
            using var cancel = new CancellationTokenSource();
            using var iterator = Enumerate(cancel.Token).GetEnumerator();
            check(iterator.MoveNext(), "inventory begins before cancellation");
            cancel.Cancel();
            // Cancellation is checked between directory entries.
            try { iterator.MoveNext(); } catch (OperationCanceledException) { refused = true; }
            check(refused, "inventory stops during traversal on cancellation");
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
