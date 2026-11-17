using CircuitWeave.Studio.ToolProviders.External;

internal static class GraphvizRuntimeSmoke
{
    public static async Task RunAsync()
    {
        string root = Path.Combine(Path.GetTempPath(), "cw-graphviz-runtime-" + Guid.NewGuid().ToString("N"));
        string bin = Path.Combine(root, "bin");
        string pluginRoot = Path.Combine(root, "lib", "graphviz");
        string executable = Path.Combine(bin, "dot.exe");
        string binDll = Path.Combine(bin, "gvc.dll");
        string config = Path.Combine(pluginRoot, "config6");
        string pluginDll = Path.Combine(pluginRoot, "plugins", "gvplugin_core.dll");
        Directory.CreateDirectory(bin);
        Directory.CreateDirectory(Path.GetDirectoryName(pluginDll)!);
        try
        {
            string appHost = Environment.ProcessPath ?? throw new InvalidOperationException("Native smoke apphost required.");
            File.Copy(appHost, executable);
            if (OperatingSystem.IsWindows())
            {
                string systemDll = Path.Combine(Path.GetDirectoryName(Environment.ProcessPath!)!, "hostfxr.dll");
                if (!File.Exists(systemDll))
                {
                    string fxrRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet", "host", "fxr");
                    systemDll = Directory.EnumerateDirectories(fxrRoot).OrderByDescending(x => x, StringComparer.OrdinalIgnoreCase)
                        .Select(x => Path.Combine(x, "hostfxr.dll")).First(File.Exists);
                }
                File.Copy(systemDll, binDll);
                File.Copy(systemDll, pluginDll);
            }
            else
            {
                await File.WriteAllTextAsync(binDll, "fixture direct runtime dll bytes");
                await File.WriteAllTextAsync(pluginDll, "fixture plugin bytes");
            }
            await File.WriteAllTextAsync(config, "# fixture plugin index\ngvplugin_core.dll\n");

            GraphvizRuntimeSnapshot snapshot = await GraphvizRuntimeSnapshot.CaptureAsync(executable, pluginRoot);
            if (snapshot.FileSha256.Count != 4 ||
                !snapshot.FileSha256.ContainsKey("bin/dot.exe") ||
                !snapshot.FileSha256.ContainsKey("bin/gvc.dll") ||
                !snapshot.FileSha256.ContainsKey("plugins/config6") ||
                !snapshot.FileSha256.ContainsKey("plugins/plugins/gvplugin_core.dll") ||
                snapshot.IdentitySha256.Length != 64)
                throw new Exception("Graphviz runtime inventory did not bind executable, direct DLLs and plugin/config tree.");
            await snapshot.RequireCurrentAsync();
            Console.WriteLine("PASS bounded Graphviz snapshot binds dot.exe, direct-bin DLLs and config/plugin tree · identity only");

            string configBytes = await File.ReadAllTextAsync(config);
            await File.WriteAllTextAsync(config, "! fixture plugin index\ngvplugin_core.dll\n");
            await RefusesAsync(() => snapshot.RequireCurrentAsync(), "same-size Graphviz plugin/config mutation is stale");
            await File.WriteAllTextAsync(config, configBytes);
            await File.AppendAllTextAsync(config, "changed\n");
            await RefusesAsync(() => snapshot.RequireCurrentAsync(), "Graphviz plugin/config content change is stale");
            await File.WriteAllTextAsync(config, "# fixture plugin index\ngvplugin_core.dll\n");
            await File.WriteAllTextAsync(Path.Combine(pluginRoot, "plugins", "new-plugin.txt"), "new");
            await RefusesAsync(() => snapshot.RequireCurrentAsync(), "Graphviz plugin tree addition is stale");
            File.Delete(Path.Combine(pluginRoot, "plugins", "new-plugin.txt"));
            File.Delete(pluginDll);
            await RefusesAsync(() => snapshot.RequireCurrentAsync(), "Graphviz plugin removal is stale");
            File.Copy(OperatingSystem.IsWindows()
                    ? Directory.EnumerateFiles(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet", "host", "fxr"), "hostfxr.dll", SearchOption.AllDirectories).First()
                    : appHost,
                pluginDll);
            Console.WriteLine("PASS Graphviz snapshot refuses changed, added and removed plugin/config runtime bytes");

            string outsideFile = Path.Combine(Path.GetTempPath(), "cw-graphviz-link-target-" + Guid.NewGuid().ToString("N"));
            await File.WriteAllTextAsync(outsideFile, "outside target");
            string linkPath = Path.Combine(pluginRoot, "linked-config");
            try
            {
                try
                {
                    File.CreateSymbolicLink(linkPath, outsideFile);
                    await RefusesAsync(() => GraphvizRuntimeSnapshot.CaptureAsync(executable, pluginRoot),
                        "Graphviz plugin/config reparse alias is refused");
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException or PlatformNotSupportedException or IOException)
                { Console.WriteLine("SKIP Graphviz reparse alias fixture unavailable: " + ex.GetType().Name); }
            }
            finally
            {
                try { if (File.Exists(linkPath)) File.Delete(linkPath); } catch (IOException) { }
                try { if (File.Exists(outsideFile)) File.Delete(outsideFile); } catch (IOException) { }
            }

            File.Delete(config);
            await RefusesAsync(() => GraphvizRuntimeSnapshot.CaptureAsync(executable, pluginRoot),
                "Graphviz runtime without configN index is refused");
            await File.WriteAllTextAsync(config, "config");

            string outside = Path.Combine(Path.GetTempPath(), "cw-graphviz-outside-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(outside);
            try
            {
                await RefusesAsync(() => GraphvizRuntimeSnapshot.CaptureAsync(executable, outside),
                    "Graphviz plugin/config directory outside installation root is refused");
            }
            finally { Directory.Delete(outside, recursive: true); }

            string aliasExe = Path.Combine(bin, "graphviz.exe");
            File.Copy(executable, aliasExe);
            await RefusesAsync(() => GraphvizRuntimeSnapshot.CaptureAsync(aliasExe, pluginRoot),
                "Graphviz tool identity rejects executable aliases");
            File.Delete(aliasExe);

            using CancellationTokenSource cancelled = new();
            cancelled.Cancel();
            await RefusesAsync(() => GraphvizRuntimeSnapshot.CaptureAsync(executable, pluginRoot, cancelled.Token),
                "Graphviz runtime snapshot honors cancellation");
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); }
            catch (DirectoryNotFoundException) { }
        }
    }

    private static async Task RefusesAsync(Func<Task> action, string name)
    {
        try { await action(); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or OperationCanceledException)
        {
            Console.WriteLine("PASS " + name);
            return;
        }
        throw new Exception("Expected refusal: " + name);
    }
}
