using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using CircuitWeave.Studio.ToolProviders.External;

internal static class PublicationSessionSmoke
{
    public static async Task Run(Action<bool, string> check)
    {
        string root = Directory.CreateTempSubdirectory("cw-publication-session-").FullName;
        try
        {
            // The public memory views must never expose the admitted backing arrays.
            foreach (string version in new[] { "v5", "v6", "v7" })
            {
                byte[] response = [1, 2, 3];
                byte[] receipt = [4, 5, 6];
                var hostReceipt = new CSharpHlsHostReceipt(version, "nonce", "request", "producer", "image",
                    "source", "system", "runtime", "firtool", "boundary", 0, "stdout", "stderr", "manifest", []);
                var constructor = typeof(CSharpHlsProducerRun).GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic).Single();
                var run = (CSharpHlsProducerRun)constructor.Invoke([root, root, receipt.ToArray(), response.ToArray(), null, hostReceipt]);
                var exposed = run.ProducerResponse;
                check(MemoryMarshal.TryGetArray(exposed, out ArraySegment<byte> segment), "response view can be inspected");
                segment.Array![segment.Offset] = 99;
                check(run.ProducerResponse.Span.SequenceEqual(response), version + " response remains unchanged after caller mutation");
                check(MemoryMarshal.TryGetArray(run.ProducerReceipt, out ArraySegment<byte> receiptSegment), "receipt view can be inspected");
                receiptSegment.Array![receiptSegment.Offset] = 99;
                check(run.ProducerReceipt.Span.SequenceEqual(receipt), version + " receipt remains unchanged after caller mutation");
            }
            using (var ordering = new CSharpHlsPublicationSession())
            {
                var constructor = typeof(CSharpHlsProducerRunPreview).GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic).Single();
                CSharpHlsProducerRunPreview Preview()
                {
                    var preview = (CSharpHlsProducerRunPreview)constructor.Invoke([root, Array.Empty<byte>(), new string('a', 64), null,
                        new string('b', 64), new string('c', 64), new string('d', 64), null, new string('e', 64),
                        new string('f', 64), new string('1', 64), null, null, null, null, null]);
                    preview.BindPublicationSession(ordering);
                    preview.ApproveOnce();
                    return preview;
                }
                var a = Preview();
                var b = Preview();
                var transfer = typeof(CSharpHlsPublicationSession).GetMethod("TryTransferResult", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .CreateDelegate<Func<long, CancellationToken, bool>>(ordering);
                long Order(CSharpHlsProducerRunPreview p) => (long)typeof(CSharpHlsProducerRunPreview)
                    .GetProperty("PublicationApprovalOrder", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(p)!;
                check(transfer(Order(b), default) && !transfer(Order(a), default), "older approval cannot transfer after newer result");
                using var cancelled = new CancellationTokenSource();
                cancelled.Cancel();
                bool refused = false;
                try { transfer(Order(b), cancelled.Token); } catch (OperationCanceledException) { refused = true; }
                check(refused, "cancelled transfer does not acquire result");
            }
            using var session = new CSharpHlsPublicationSession();
            (object Attempt, string Nonce) CreateAttempt(string name)
            {
                var stageType = typeof(CSharpHlsProducerHost).Assembly.GetType(
                    "CircuitWeave.Studio.ToolProviders.External.PrivateWindowsToolStage")!;
                string stage = ((DirectoryInfo)stageType.GetMethod("CreateOwned", BindingFlags.Static |
                    BindingFlags.NonPublic)!.Invoke(null, ["cw-session-smoke-", false])!).FullName;
                string workspace = Directory.CreateDirectory(Path.Combine(stage, "publication", "workspace")).FullName;
                byte[] pointer = ("pointer-" + name).Select(c => (byte)c).ToArray();
                File.WriteAllBytes(Path.Combine(workspace, "studio.project.json"), pointer);
                var previewConstructor = typeof(CSharpHlsProducerRunPreview).GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic).Single();
                object?[] values = [stage, Array.Empty<byte>(), new string('a', 64), null, new string('b', 64),
                    new string('c', 64), new string('d', 64), null, new string('e', 64), new string('f', 64),
                    new string('1', 64), null, null, null, null, null];
                object preview = previewConstructor.Invoke(values);
                ((CSharpHlsProducerRunPreview)preview).BindPublicationSession(session);
                var approval = ((CSharpHlsProducerRunPreview)preview).ApproveOnce();
                var attemptType = typeof(CSharpHlsPublicationSession).GetNestedType("Attempt", BindingFlags.NonPublic)!;
                return (Activator.CreateInstance(attemptType, BindingFlags.Instance | BindingFlags.NonPublic,
                    null, [preview, approval], null)!, approval.Nonce);
            }
            void Retain(object attempt) => typeof(CSharpHlsPublicationSession).GetMethod("Retain",
                BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(session, [attempt]);
            var first = CreateAttempt("first");
            Retain(first.Attempt);
            check(session.HoldsAttempt(first.Nonce) && !session.HoldsAttempt("foreign"),
                "publication session retains exact nonce");
            bool canceled = false;
            using (var cancellation = new CancellationTokenSource())
            {
                cancellation.Cancel();
                try { await session.ObserveOnceAsync(first.Nonce, cancellation.Token); }
                catch (OperationCanceledException) { canceled = true; }
            }
            check(canceled, "cancel before observation leaves claim available");
            check(await session.ObserveOnceAsync("wrong-nonce", CancellationToken.None) is null,
                "foreign nonce cannot observe publication");
            var observed = await session.ObserveOnceAsync(first.Nonce, CancellationToken.None);
            check(observed is { State: CSharpHlsPublicationPointerState.Observed } &&
                observed.RequestSha256 == new string('a', 64) &&
                observed.CurrentSha256 == Convert.ToHexStringLower(SHA256.HashData("pointer-first"u8)),
                "one-use observation returns exact request and pointer digest");
            check(await session.ObserveOnceAsync(first.Nonce, CancellationToken.None) is null,
                "observation cannot repeat");
            string firstStage = Path.Combine(root, "first");
            var second = CreateAttempt("second");
            Retain(second.Attempt);
            check(!Directory.Exists(firstStage) && session.HoldsAttempt(second.Nonce),
                "superseded unread attempt releases stage once");
            check(await session.ObserveOnceAsync(first.Nonce, CancellationToken.None) is null,
                "superseded nonce cannot observe newer attempt");
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); }
    }
}
