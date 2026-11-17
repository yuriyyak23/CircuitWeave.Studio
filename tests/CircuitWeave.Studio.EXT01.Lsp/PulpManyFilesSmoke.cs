using System.Text.RegularExpressions;
using CircuitWeave.Studio.ToolProviders.External;

/// <summary>Opt-in local test only; not a FuseSoC parser, resolver or dependency qualification.</summary>
internal static class PulpManyFilesSmoke
{
    public static async Task RunAsync(string executable, string sha256, string sourceRoot)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        var root = Path.GetFullPath(sourceRoot);
        var core = await File.ReadAllLinesAsync(Path.Combine(root, "common_cells.core"));
        // Fixture-specific selection only: no YAML, expressions, hooks or dependencies are evaluated.
        var files = core.Select(line => Regex.Match(line, @"^\s*-\s*((?:src|include)/[^\s:]+)"))
            .Where(match => match.Success).Select(match => match.Groups[1].Value).ToArray();
        if (files.Length is < 65 or > 128 || files.Distinct(StringComparer.OrdinalIgnoreCase).Count() != files.Length)
            throw new InvalidDataException("Expected 65..128 distinct PULP fixture paths.");
        var lines = await File.ReadAllLinesAsync(Path.Combine(root, "src", "cc_boxcar.sv"));
        var row = Array.FindIndex(lines, line => line.TrimStart().StartsWith("cc_heaviside #", StringComparison.Ordinal));
        if (row < 0) throw new InvalidDataException("Expected cc_heaviside instance not found.");
        var column = lines[row].IndexOf("cc_heaviside", StringComparison.Ordinal) + 1;
        await using var workspace = await SlangLiveWorkspace.OpenAsync(executable, "0.3.1+2ad996f", sha256,
            root, files, "cc_boxcar", ["include"], new Dictionary<string, string>(), true);
        var definition = await workspace.QueryAsync("src/cc_boxcar.sv", row + 1, column, false);
        if (!definition.Locations.Any(x => x.FileId == "src/cc_heaviside.sv"))
            throw new InvalidDataException("PULP many-file cross-file definition not found.");
        await workspace.RequireCurrentAsync();
        Console.WriteLine($"PASS {files.Length} explicitly selected PULP files, cross-file slang definition · UNQUALIFIED / verification NOT RUN");
    }
}
