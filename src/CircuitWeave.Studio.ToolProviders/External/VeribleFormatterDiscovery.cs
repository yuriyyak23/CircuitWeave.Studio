namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>Explicit read-only observation of the conventional sibling formatter.</summary>
public static class VeribleFormatterDiscovery
{
    public static async Task<DeclaredExecutableObservation> InspectSiblingAsync(string lintPath,
        CancellationToken cancellationToken = default)
    {
        string path = SafeToolPaths.RequireCanonicalAbsolute(lintPath);
        if (!string.Equals(Path.GetFileName(path), "verible-verilog-lint.exe", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Select the Verible lint executable first.");
        SafeToolPaths.CheckComponentsNoLinks(path, directory: false);
        string candidate = Path.Combine(Path.GetDirectoryName(path)!, "verible-verilog-format.exe");
        return await DeclaredExecutableInspector.InspectAsync(candidate, cancellationToken);
    }
}
