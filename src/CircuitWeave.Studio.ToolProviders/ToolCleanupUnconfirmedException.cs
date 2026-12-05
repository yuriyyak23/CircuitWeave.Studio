namespace CircuitWeave.Studio.ToolProviders;

/// <summary>Provider cleanup refused or unconfirmed. Keep distinct from ordinary
/// input/I/O refusal so adapters cannot silently reclassify a live resource.</summary>
public sealed class ToolCleanupUnconfirmedException : Exception
{
    public ToolCleanupUnconfirmedException(string message, Exception? inner = null) : base(message, inner) { }
}
