using CircuitWeave.Studio.ToolProviders.External;

internal static class SelectedHdlPathsSmoke
{
    public static async Task RunAsync()
    {
        var root = Directory.CreateTempSubdirectory("cw-hdl-selection-test-");
        var source = Directory.CreateDirectory(Path.Combine(root.FullName, "src"));
        var nested = Directory.CreateDirectory(Path.Combine(source.FullName, "rtl"));
        var leaf = Path.Combine(nested.FullName, "leaf.sv");
        var top = Path.Combine(source.FullName, "top.sv");
        var invalid = Path.Combine(source.FullName, "bad name.sv");
        var outside = Path.Combine(root.FullName, "outside.sv");
        var list = Path.Combine(root.FullName, "files.txt");
        try
        {
            await File.WriteAllTextAsync(leaf, "module leaf; endmodule\n");
            await File.WriteAllTextAsync(top, "module top; endmodule\n");
            await File.WriteAllTextAsync(invalid, "module x; endmodule\n");
            await File.WriteAllTextAsync(outside, "module x; endmodule\n");
            var selected = SelectedHdlPaths.FromAbsolutePaths(source.FullName, [top, leaf]);
            if (!selected.SequenceEqual(new[] { "top.sv", "rtl/leaf.sv" }, StringComparer.Ordinal))
                throw new Exception("Selected order or relative paths changed.");
            var mutableFiles = new List<string> { "top.sv", "rtl/leaf.sv" };
            var mutableIncludes = new List<string> { "rtl" };
            var mutableDefines = new Dictionary<string, string> { ["WIDTH"] = "2" };
            var staging = SlangSourceStage.CreateAsync(source.FullName, mutableFiles, "top", mutableIncludes, mutableDefines);
            mutableFiles.Clear(); mutableFiles.Add("../outside.sv");
            mutableIncludes.Clear(); mutableIncludes.Add("../outside");
            mutableDefines["WIDTH"] = "3";
            using (var staged = await staging)
            {
                if (!staged.Workspace.Source.SourceFiles.SequenceEqual(new[] { "top.sv", "rtl/leaf.sv" }) ||
                    !staged.Workspace.Source.IncludeDirectories.SequenceEqual(new[] { "rtl" }) ||
                    staged.Workspace.Source.Defines["WIDTH"] != "2")
                    throw new Exception("Caller mutation changed staged source context.");
                await staged.RequireCurrentAsync();
            }
            await File.WriteAllTextAsync(list, "top.sv\r\nrtl/leaf.sv\r\n");
            var imported = await SelectedHdlPaths.FromPlainListAsync(source.FullName, list);
            if (!imported.SequenceEqual(selected, StringComparer.Ordinal))
                throw new Exception("Plain list did not preserve source order.");
            async Task RefuseList(string content)
            {
                await File.WriteAllTextAsync(list, content);
                try { await SelectedHdlPaths.FromPlainListAsync(source.FullName, list); }
                catch (Exception ex) when (ex is ArgumentException or InvalidDataException or IOException) { return; }
                throw new Exception("Unsafe plain list was accepted.");
            }
            await RefuseList("-f nested.f\n");
            await RefuseList("../outside.sv\n");
            await RefuseList("$ROOT/top.sv\n");
            await RefuseList("// comment\ntop.sv\n");
            await RefuseList("top.sv\ntop.sv\n");
            await RefuseList("missing.sv\n");
            await RefuseList(new string('x', 65537));
            using (var cancelled = new CancellationTokenSource())
            {
                cancelled.Cancel();
                try { await SelectedHdlPaths.FromPlainListAsync(source.FullName, list, cancelled.Token); throw new Exception("Cancellation ignored."); }
                catch (OperationCanceledException) { }
            }
            static void Refuse(Action action)
            {
                try { action(); }
                catch (Exception ex) when (ex is ArgumentException or InvalidDataException or IOException) { return; }
                throw new Exception("Unsafe selection was accepted.");
            }
            Refuse(() => SelectedHdlPaths.FromAbsolutePaths(source.FullName, [top, outside]));
            Refuse(() => SelectedHdlPaths.FromAbsolutePaths(source.FullName, [top, top]));
            Refuse(() => SelectedHdlPaths.FromAbsolutePaths(source.FullName, [invalid]));
            Refuse(() => SelectedHdlPaths.FromAbsolutePaths(source.FullName, []));
            Refuse(() => SelectedHdlPaths.FromAbsolutePaths(source.FullName, Enumerable.Repeat(top, 129).ToArray()));
            Refuse(() => SelectedHdlPaths.FromAbsolutePaths(source.FullName, ["relative.sv"]));
            Refuse(() => SelectedHdlPaths.ValidateSourceRoot("relative"));
            Refuse(() => SelectedHdlPaths.ValidateSourceRoot(Path.Combine(root.FullName, "missing")));
            if (SelectedHdlPaths.ValidateSourceRoot(source.FullName) != source.FullName)
                throw new Exception("Source root changed during validation.");
        }
        finally
        {
            File.Delete(leaf); File.Delete(top); File.Delete(invalid); File.Delete(outside); File.Delete(list);
            nested.Delete(); source.Delete(); root.Delete();
        }
    }
}
