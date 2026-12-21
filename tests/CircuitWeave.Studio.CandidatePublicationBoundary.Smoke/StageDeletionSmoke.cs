using System.Reflection;
using Microsoft.Win32.SafeHandles;
using CircuitWeave.Studio.ToolProviders.External;

internal static class StageDeletionSmoke
{
    public static void Run(Action<bool, string> check)
    {
        if (!OperatingSystem.IsWindows()) return;
        var assembly = typeof(CSharpHlsProducerHost).Assembly;
        var stage = assembly.GetType("CircuitWeave.Studio.ToolProviders.External.PrivateWindowsToolStage")!;
        var runtime = assembly.GetType("CircuitWeave.Studio.ToolProviders.External.PinnedRuntimeLease")!;
        const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
        var create = stage.GetMethod("CreateLeased", flags)!;
        var remove = stage.GetMethod("RemoveLeasedDirectory", flags)!;
        var observe = runtime.GetMethod("ObserveCatalogMove", flags)!;
        var delete = runtime.GetMethod("DeleteEmptyStageRoot", flags)!;
        var requireIdentity = runtime.GetMethod("RequireCatalogDestination", flags)!;
        object?[] firstArgs = ["cw-qa-delete-", false, null];
        object?[] secondArgs = ["cw-qa-other-", false, null];
        var first = (DirectoryInfo)create.Invoke(null, firstArgs)!;
        using var firstLease = (SafeFileHandle)firstArgs[2]!;
        var second = (DirectoryInfo)create.Invoke(null, secondArgs)!;
        using var secondLease = (SafeFileHandle)secondArgs[2]!;
        try
        {
            using (var witness = (SafeFileHandle)observe.Invoke(null, [first.FullName])!)
            {
                using SafeFileHandle installed = (SafeFileHandle)observe.Invoke(null, [first.FullName])!;
                requireIdentity.Invoke(null, [witness, installed]);
                check(true, "same moved directory witness and destination identity are accepted");
                using SafeFileHandle foreign = (SafeFileHandle)observe.Invoke(null, [second.FullName])!;
                bool identityRefused = false;
                try { requireIdentity.Invoke(null, [witness, foreign]); }
                catch (TargetInvocationException e) when (e.InnerException is InvalidDataException) { identityRefused = true; }
                check(identityRefused, "byte-distinct foreign stage directory fails witness identity verification");
                bool refused = false;
                try { delete.Invoke(null, [second.FullName, witness]); }
                catch (TargetInvocationException e) when (e.InnerException is IOException or UnauthorizedAccessException) { refused = true; }
                check(refused && Directory.Exists(second.FullName), "foreign stage identity cannot be deleted with another witness");
            }
            File.WriteAllText(Path.Combine(first.FullName, "synthetic.txt"), "not empty");
            using (var witness = (SafeFileHandle)observe.Invoke(null, [first.FullName])!)
            {
                bool refused = false;
                try { delete.Invoke(null, [first.FullName, witness]); }
                catch (TargetInvocationException e) when (e.InnerException is IOException or UnauthorizedAccessException) { refused = true; }
                check(refused && File.Exists(Path.Combine(first.FullName, "synthetic.txt")), "nonempty stage survives deletion refusal");
            }
        }
        finally
        {
            if (!firstLease.IsClosed) remove.Invoke(null, [first.FullName, firstLease]);
            if (!secondLease.IsClosed) remove.Invoke(null, [second.FullName, secondLease]);
        }
    }
}
