using CircuitWeave.Studio.Integration;

namespace CircuitWeave.Studio.ToolProviders.External;

public static partial class CSharpHlsProducerHost
{
    /// <summary>
    /// Delivers a verified packed CandidateOnly stage to the Host's in-process decision callback.
    /// This path does not admit a Local store item and does not create an applied-run/v2 publication.
    /// </summary>
    public static bool DeliverPackedCandidateForHost(
        StudioPackedTransitionCandidateV1Documents documents,
        StudioPackedTransitionCandidateV1ExpectedContext expected,
        Action revalidateHost,
        Func<StudioPackedTransitionCandidateV1, bool> decide,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(documents);
        ArgumentNullException.ThrowIfNull(expected);
        ArgumentNullException.ThrowIfNull(revalidateHost);
        ArgumentNullException.ThrowIfNull(decide);

        CheckDeadline();
        bool readerAccepted = StudioPackedTransitionCandidateV1Reader.TryRead(documents, expected, token,
            out StudioPackedTransitionCandidateV1? candidate, out string? refusalCode);
        CheckDeadline();
        if (!readerAccepted || candidate is null)
            throw new CSharpHlsHostException(CSharpHlsHostFailure.Refused,
                $"Studio rejected packed CandidateOnly material ({refusalCode ?? "reader_refused"}).");

        revalidateHost();
        CheckDeadline();
        bool accepted = decide(candidate);
        CheckDeadline();
        revalidateHost();
        CheckDeadline();
        return accepted;

        void CheckDeadline()
        {
            token.ThrowIfCancellationRequested();
            if (expected.DeadlineUtc.Offset != TimeSpan.Zero || expected.DeadlineUtc <= DateTimeOffset.UtcNow)
                throw new CSharpHlsHostException(CSharpHlsHostFailure.Refused,
                    "Packed CandidateOnly Host delivery expired or has an invalid deadline.");
        }
    }
}
