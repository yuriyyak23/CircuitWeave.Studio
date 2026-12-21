using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Studio.ToolProviders.External;

internal static class CommittedResponseSmoke
{
    private delegate (byte[] Response, string Manifest) ReadFrame(ReadOnlySpan<byte> frame, string challenge, string request);

    public static void Run(Action<bool, string> check)
    {
        var method = typeof(CSharpHlsProducerHost).GetMethod("ReadCommittedResponse", BindingFlags.NonPublic | BindingFlags.Static)!;
        var read = method.CreateDelegate<ReadFrame>();
        string challenge = new('a', 64), request = new('b', 64), manifest = new('c', 64);
        byte[] response = Encoding.UTF8.GetBytes("{\"status\":\"CandidateOnly\"}\n");
        string digest = Convert.ToHexStringLower(SHA256.HashData(response));
        byte[] frame = [.. Encoding.ASCII.GetBytes($"CW-COMMITTED/1 {challenge} {request} {manifest} {digest}\n"), .. response];
        var accepted = read(frame, challenge, request);
        check(accepted.Response.SequenceEqual(response) && accepted.Manifest == manifest, "committed frame retains response and manifest pins");
        void Refuse(byte[] bytes, string expectedChallenge, string expectedRequest, string reason)
        {
            bool refused = false;
            try { read(bytes, expectedChallenge, expectedRequest); }
            catch (InvalidDataException) { refused = true; }
            check(refused, reason);
        }
        Refuse(frame, new string('d', 64), request, "foreign challenge refused");
        Refuse(frame, challenge, new string('d', 64), "foreign request refused");
        byte[] corrupt = (byte[])frame.Clone();
        corrupt[^3] ^= 1;
        Refuse(corrupt, challenge, request, "changed response refused");
        Refuse(frame[..^1], challenge, request, "truncated frame refused");
        Refuse(new byte[512 * 1024 + 1], challenge, request, "oversized frame refused");
        Refuse(response, challenge, request, "ordinary stdout cannot serve as a recovery frame");
        if (OperatingSystem.IsWindows())
        {
            string directory = Directory.CreateTempSubdirectory("cw-synthetic-recovery-").FullName;
            try
            {
                var fileReader = typeof(CSharpHlsProducerHost).GetMethod("ReadCommittedFileAsync",
                    BindingFlags.NonPublic | BindingFlags.Static)!;
                byte[] key = RandomNumberGenerator.GetBytes(32);
                byte[] file = [.. HMACSHA256.HashData(key, frame), .. frame];
                string entry = Path.Combine(directory, "committed.v2");
                File.WriteAllBytes(entry, file);
                (byte[] Response, string Manifest) ReadFile(byte[] pin, CancellationToken token) =>
                    ((Task<(byte[], string)>)fileReader.Invoke(null, [directory, "committed.v2", pin, challenge, request, token])!)
                    .GetAwaiter().GetResult();
                var recovered = ReadFile(key, CancellationToken.None);
                check(recovered.Response.SequenceEqual(response) && recovered.Manifest == manifest,
                    "synthetic private file authenticates the live attempt");
                bool refused = false;
                try { ReadFile(new byte[32], CancellationToken.None); }
                catch (InvalidDataException) { refused = true; }
                check(refused, "private file rejects foreign key");
                byte[] badMacFile = (byte[])file.Clone();
                badMacFile[0] ^= 0x80;
                File.WriteAllBytes(Path.Combine(directory, "committed.v2"), badMacFile);
                refused = false;
                try { ReadFile(key, CancellationToken.None); }
                catch (InvalidDataException) { refused = true; }
                check(refused, "private file rejects a modified HMAC with the original synthetic attempt key");
                byte[] repinnedFrame = (byte[])frame.Clone();
                repinnedFrame[^3] ^= 1;
                byte[] authenticatedCorruption = [.. HMACSHA256.HashData(key, repinnedFrame), .. repinnedFrame];
                File.WriteAllBytes(Path.Combine(directory, "committed.v2"), authenticatedCorruption);
                refused = false;
                try { ReadFile(key, CancellationToken.None); }
                catch (InvalidDataException) { refused = true; }
                check(refused, "authenticated frame still rejects a payload that differs from its declared digest");
                File.WriteAllBytes(Path.Combine(directory, "committed.v2"), file);
                refused = false;
                using var cancelled = new CancellationTokenSource();
                cancelled.Cancel();
                try { ReadFile(key, cancelled.Token); }
                catch (OperationCanceledException) { refused = true; }
                check(refused, "private file honors cancellation");
                file[^3] ^= 1;
                File.WriteAllBytes(Path.Combine(directory, "committed.v2"), file);
                refused = false;
                try { ReadFile(key, CancellationToken.None); }
                catch (InvalidDataException) { refused = true; }
                check(refused, "private file rejects modified payload");
            }
            finally { Directory.Delete(directory, recursive: true); }
        }
    }
}
