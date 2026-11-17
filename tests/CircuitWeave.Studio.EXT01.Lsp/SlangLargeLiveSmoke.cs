using CircuitWeave.Studio.ToolProviders.External;

internal static class SlangLargeLiveSmoke
{
    public static async Task RunAsync(string executable, string sha256, int fileCount)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        var root = Directory.CreateTempSubdirectory("cw-slang-large-");
        var files = Enumerable.Range(0, fileCount).Select(i => $"unit{i}.sv").ToArray();
        try
        {
            var filler = string.Concat(Enumerable.Repeat("//" + new string('x', 101) + "\n", 10_000));
            for (var i = 0; i < files.Length; i++)
            {
                var design = i switch { 0 => "module top; leaf u_leaf(); endmodule\n", 1 => "module leaf; endmodule\n", _ => $"module unused{i}; endmodule\n" };
                await File.WriteAllTextAsync(Path.Combine(root.FullName, files[i]), design + filler);
            }
            await using var workspace = await SlangLiveWorkspace.OpenAsync(executable, "0.3.1+2ad996f",
                sha256, root.FullName, files, "top", [], new Dictionary<string, string>(), true);
            var result = await workspace.QueryAsync("unit0.sv", 1, 14, false);
            if (!result.Locations.Any(x => x.FileId == "unit1.sv"))
                throw new InvalidDataException("Large snapshot cross-file definition not found.");
            await workspace.RequireCurrentAsync();
            Console.WriteLine($"PASS real slang-server {fileCount}-file large selected snapshot and cross-file definition");
        }
        finally
        {
            foreach (var file in files) File.Delete(Path.Combine(root.FullName, file));
            root.Delete();
        }
    }
}
