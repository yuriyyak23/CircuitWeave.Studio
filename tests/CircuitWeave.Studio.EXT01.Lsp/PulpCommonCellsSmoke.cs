using CircuitWeave.Studio.ToolProviders.External;

/// <summary>Read-only opt-in real third-party source navigation; no IP qualification implied.</summary>
internal static class PulpCommonCellsSmoke
{
    public static async Task RunAsync(string executable, string sha256, string sourceRoot)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("AppContainer test requires Windows.");
        var root = Path.GetFullPath(sourceRoot);
        var topPath = Path.Combine(root, "src", "cc_boxcar.sv");
        var lines = await File.ReadAllLinesAsync(topPath);
        var row = Array.FindIndex(lines, line => line.TrimStart().StartsWith("cc_heaviside #", StringComparison.Ordinal));
        if (row < 0) throw new InvalidDataException("Expected cc_heaviside instance was not found.");
        var column = lines[row].IndexOf("cc_heaviside", StringComparison.Ordinal) + 1;
        await using var workspace = await SlangLiveWorkspace.OpenAsync(executable, "0.3.1+2ad996f", sha256,
            root, ["src/cc_pkg.sv", "src/cc_heaviside.sv", "src/cc_boxcar.sv"], "cc_boxcar", [],
            new Dictionary<string, string>(), true);
        var definition = await workspace.QueryAsync("src/cc_boxcar.sv", row + 1, column, false);
        var location = definition.Locations.FirstOrDefault(x => x.FileId == "src/cc_heaviside.sv")
            ?? throw new InvalidDataException("No cross-file PULP definition returned.");
        var excerpt = await workspace.ReadExcerptAsync(location);
        if (!excerpt.Lines.Any(line => line.Text.Contains("module cc_heaviside", StringComparison.Ordinal)))
            throw new InvalidDataException("Definition excerpt did not contain the expected declaration.");
        var references = await workspace.QueryAsync(location.FileId, location.Line, location.Column, true);
        if (!references.Locations.Any(x => x.FileId == "src/cc_boxcar.sv" && x.Line == row + 1))
            throw new InvalidDataException("No cross-file PULP reference returned for the declaration.");
        await workspace.RequireCurrentAsync();
        Console.WriteLine("PASS real PULP common_cells cross-file definition, reference and pinned source excerpt; UNQUALIFIED / verification NOT RUN");
        await CheckIncludeAsync(executable, sha256, root);
    }

    private static async Task CheckIncludeAsync(string executable, string sha256, string root)
    {
        var lines = await File.ReadAllLinesAsync(Path.Combine(root, "src", "cc_fifo.sv"));
        var row = Array.FindIndex(lines, line => line.Contains("`FFARNC(", StringComparison.Ordinal));
        if (row < 0) throw new InvalidDataException("Expected FFARNC macro usage was not found.");
        var column = lines[row].IndexOf("`FFARNC", StringComparison.Ordinal) + 2;
        await using var workspace = await SlangLiveWorkspace.OpenAsync(executable, "0.3.1+2ad996f", sha256,
            root, ["include/common_cells/assertions.svh", "include/common_cells/registers.svh", "src/cc_fifo.sv"],
            "cc_fifo", ["include"], new Dictionary<string, string>(), true);
        var result = await workspace.QueryAsync("src/cc_fifo.sv", row + 1, column, false);
        var location = result.Locations.FirstOrDefault(x => x.FileId == "include/common_cells/registers.svh")
            ?? throw new InvalidDataException("No PULP FFARNC macro definition returned.");
        var excerpt = await workspace.ReadExcerptAsync(location);
        if (!excerpt.Lines.Any(x => x.Text.Contains("`define FFARNC", StringComparison.Ordinal)))
            throw new InvalidDataException("Macro definition excerpt was not returned.");
        await workspace.RequireCurrentAsync();
        Console.WriteLine("PASS real PULP cc_fifo macro navigation into selected registers.svh; UNQUALIFIED / verification NOT RUN");
    }
}
