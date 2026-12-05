namespace CircuitWeave.Studio.UIv2.Import;

/// <summary>Commits a C# HLS publication to the import flow only after Studio accepts it.</summary>
internal static class CSharpHlsPublicationHandoff
{
    internal static async Task<bool> OpenAndKeepAsync(
        Func<CancellationToken, Task<bool>> openPublication,
        CancellationToken actionToken,
        Action keepPublication)
    {
        ArgumentNullException.ThrowIfNull(openPublication);
        ArgumentNullException.ThrowIfNull(keepPublication);

        if (actionToken.IsCancellationRequested) return false;

        bool accepted;
        try
        {
            accepted = await openPublication(actionToken);
        }
        catch (OperationCanceledException) when (actionToken.IsCancellationRequested)
        {
            return false;
        }

        // A true result means Studio has already committed the accepted session. Do not
        // re-check cancellation here: a late cancel must not delete its committed publication.
        if (!accepted) return false;

        keepPublication();
        return true;
    }
}
