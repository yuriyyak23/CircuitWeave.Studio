using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.UIv2.Services;

/// <summary>Never parse/guess publications in UIv2; delegate to the existing admitted loader.</summary>
internal sealed class ReadOnlyProjectGateway
{
    private readonly StudioWorkspaceLoader _loader = new();

    public Task<StudioLoadResult<StudioWorkspaceSession>> OpenAsync(
        string path, CancellationToken token)
    {
        if (!Path.IsPathFullyQualified(path) ||
            !Path.GetFileName(path).Equals("studio.project.json", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Choose an absolute studio.project.json", nameof(path));
        return _loader.OpenAsync(path, token);
    }
}

