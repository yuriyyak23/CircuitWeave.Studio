using System.Reflection;
using Microsoft.Win32.SafeHandles;
using CircuitWeave.Studio.ToolProviders.External;

internal static class PendingRamSaveSmoke
{
    public static async Task Run(Action<bool, string> check)
    {
        if (!OperatingSystem.IsWindows()) return;
        var root = Directory.CreateTempSubdirectory("cw-pending-ram-");
        string stage = Directory.CreateDirectory(Path.Combine(root.FullName, "stage")).FullName;
        try
        {
            var constructor = typeof(PendingRamSave).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic,
                null, [typeof(string), typeof(string), typeof(CancellationToken),
                    typeof(Func<SafeFileHandle, CancellationToken, Task<string>>)], null)!;
            int calls = 0;
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var finish = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            SafeFileHandle? observed = null;
            Task<string> Complete(SafeFileHandle handle, CancellationToken token)
            {
                calls++;
                observed = handle;
                entered.SetResult();
                return finish.Task;
            }
            using var original = new CancellationTokenSource();
            using var pending = (PendingRamSave)constructor.Invoke([root.FullName, stage, original.Token,
                (Func<SafeFileHandle, CancellationToken, Task<string>>)Complete]);
            Task<string> first = pending.ReconcileAsync(CancellationToken.None);
            await entered.Task;
            pending.Dispose();
            check(observed is { IsClosed: false }, "claimed stage stays live while reconciliation owns it");
            try { await pending.ReconcileAsync(CancellationToken.None); throw new Exception("Repeated claim succeeded."); }
            catch (InvalidOperationException) { }
            finish.SetResult(new string('a', 64));
            check(await first == new string('a', 64) && calls == 1 && observed!.IsClosed,
                "one reconciliation completes and releases the stage handle once");

            using var cancelled = new CancellationTokenSource();
            using var unclaimed = (PendingRamSave)constructor.Invoke([root.FullName, stage, cancelled.Token,
                (Func<SafeFileHandle, CancellationToken, Task<string>>)Complete]);
            cancelled.Cancel();
            try { await unclaimed.ReconcileAsync(CancellationToken.None); throw new Exception("Canceled claim succeeded."); }
            catch (OperationCanceledException) { }
            check(calls == 1, "cancellation before claim never invokes reconciliation");
        }
        finally { root.Delete(recursive: true); }
    }
}
