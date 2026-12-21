using System.Reflection;
using System.Security.Cryptography;
using CircuitWeave.Studio.ToolProviders.External;

internal static class PublicationSessionSmoke
{
    public static async Task Run(Action<bool, string> check)
    {
        string root = Directory.CreateTempSubdirectory("cw-publication-session-").FullName;
        try
        {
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
