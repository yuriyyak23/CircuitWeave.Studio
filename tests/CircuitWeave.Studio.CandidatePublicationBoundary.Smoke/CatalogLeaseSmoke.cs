using System.Reflection;
using Microsoft.Win32.SafeHandles;
using CircuitWeave.Studio.ToolProviders.External;

internal static class CatalogLeaseSmoke
{
    public static void Run(Action<bool, string> check)
    {
        if (!OperatingSystem.IsWindows()) return;
        Type stage = typeof(CSharpHlsProducerHost).Assembly.GetType(
            "CircuitWeave.Studio.ToolProviders.External.PrivateWindowsToolStage")!;
        const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
        var create = stage.GetMethod("CreateLeased", flags)!;
        var remove = stage.GetMethod("RemoveLeasedDirectory", flags)!;
        object?[] args = ["cw-qa-catalog-", false, null];
        var directory = (DirectoryInfo)create.Invoke(null, args)!;
        using var lease = (SafeFileHandle)args[2]!;
        string path = directory.FullName;
        try
        {
            File.WriteAllText(Path.Combine(path, "synthetic.txt"), "catalog fixture");
            remove.Invoke(null, [path, lease]);
            check(lease.IsClosed && !Directory.Exists(path), "catalog cleanup releases ownership and removes owned stage");
            bool refused = false;
            try { remove.Invoke(null, [path, lease]); }
            catch (TargetInvocationException e) when (e.InnerException is UnauthorizedAccessException) { refused = true; }
            check(refused, "catalog cleanup refuses a released lease");
        }
        finally
        {
            lease.Dispose();
            if (Directory.Exists(path)) Directory.Delete(path, true);
        }
    }
}
