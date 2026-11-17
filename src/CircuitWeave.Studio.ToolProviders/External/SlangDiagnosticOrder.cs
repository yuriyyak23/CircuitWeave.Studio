namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>Accept only strictly newer diagnostic observations from one persistent session.</summary>
public sealed class SlangDiagnosticOrder
{
    private long last;

    public bool TryAccept(long sequence)
    {
        long observed = Volatile.Read(ref last);
        while (sequence > observed)
        {
            long previous = Interlocked.CompareExchange(ref last, sequence, observed);
            if (previous == observed) return true;
            observed = previous;
        }
        return false;
    }
}
