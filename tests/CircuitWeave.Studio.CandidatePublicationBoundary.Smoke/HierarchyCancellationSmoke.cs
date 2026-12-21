using System.Text.Json;
using CircuitWeave.Studio.Integration;

internal static class HierarchyCancellationSmoke
{
    internal static void Run(Action<bool, string> check)
    {
        using var token = new CancellationTokenSource();
        token.Cancel();
        using var malformed = JsonDocument.Parse("{}");
        bool cancelled = false;
        try { StudioHierarchyValidator.Validate(null!, malformed.RootElement, token.Token); }
        catch (OperationCanceledException ex) when (ex.CancellationToken == token.Token) { cancelled = true; }
        check(cancelled, "hierarchy validation observes cancellation before reading inputs");
    }
}
