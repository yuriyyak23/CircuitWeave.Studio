using CircuitWeave.Studio.ToolProviders.External;

internal static class SlangIncludeLiveSmoke
{
    public static async Task RunAsync(string executable, string sha256)
    {
        if (!OperatingSystem.IsWindows()) return;
        var root = Directory.CreateTempSubdirectory("cw-slang-include-");
        var includeDir = Directory.CreateDirectory(Path.Combine(root.FullName, "include"));
        var header = Path.Combine(includeDir.FullName, "config.svh");
        var leaf = Path.Combine(root.FullName, "leaf.sv");
        var top = Path.Combine(root.FullName, "top.sv");
        var list = Path.Combine(root.FullName, "files.txt");
        try
        {
            await File.WriteAllTextAsync(header, "`define ENABLE_LEAF\n");
            await File.WriteAllTextAsync(leaf, "`include \"config.svh\"\n`ifdef ENABLE_LEAF\nmodule leaf; endmodule\n`endif\n");
            // didOpen and didSave together exceed the former shared 1 MiB quota.
            await File.WriteAllTextAsync(top, "module top; leaf u_leaf(); endmodule\n//" + new string('x', 550_000) + "\n");
            await File.WriteAllTextAsync(list, "include/config.svh\nleaf.sv\ntop.sv\n");
            var selected = await SelectedHdlPaths.FromPlainListAsync(root.FullName, list);
            await using var session = await SlangLiveWorkspace.OpenAsync(executable, "0.3.1+2ad996f", sha256,
                root.FullName, selected, "top", ["include"],
                new Dictionary<string, string>(), true);
            var leafDiagnostics = await session.QueryAsync("leaf.sv", 3, 8, false, refreshDiagnostics: true);
            var definition = await session.QueryAsync("top.sv", 1, 14, false);
            for (var attempt = 0; attempt < 10 && definition.Locations.Count == 0; attempt++)
            {
                await Task.Delay(300);
                definition = await session.QueryAsync("top.sv", 1, 14, false);
            }
            if (!definition.Locations.Any(x => x.FileId == "leaf.sv" && x.Line == 3))
                throw new InvalidDataException("No definition from the selected include and conditional source: " +
                    string.Join(", ", definition.Locations.Select(x => $"{x.FileId}:{x.Line}:{x.Column}")) +
                    "; diagnostics: " + string.Join(" | ", definition.Diagnostics.Concat(leafDiagnostics.Diagnostics).Select(x => x.Message)));
            await File.AppendAllTextAsync(header, "// changed\n");
            await session.Completion.WaitAsync(TimeSpan.FromSeconds(10));
            try
            {
                await session.QueryAsync("top.sv", 1, 14, false);
                throw new Exception("Changed include unexpectedly accepted.");
            }
            catch (InvalidDataException) { }
            catch (InvalidOperationException) { }
            Console.WriteLine("PASS real slang-server imported ordered list, selected include, >1 MiB outbound snapshot, conditional definition and header invalidation");
        }
        finally
        {
            File.Delete(header);
            File.Delete(leaf);
            File.Delete(top);
            File.Delete(list);
            includeDir.Delete();
            root.Delete();
        }
    }
}
