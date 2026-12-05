namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>Provider cleanup did not establish removal of the owned resource.
/// This is not a hardware result and must not be hidden by cancellation.
/// </summary>
public sealed class WslCleanupUnconfirmedException : InvalidOperationException
{
    public WslCleanupUnconfirmedException(string message, Exception? inner = null)
        : base(message, inner) { }
}
