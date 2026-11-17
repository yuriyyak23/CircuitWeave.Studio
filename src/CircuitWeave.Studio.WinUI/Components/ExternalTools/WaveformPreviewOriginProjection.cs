using CircuitWeave.Studio.Integration;

namespace CircuitWeave.Studio.WinUI.Components.ExternalTools;

internal sealed record WaveformPreviewOriginDisclosure(string Label, string Detail);

/// <summary>Describes where preview bytes came from without changing viewer eligibility.</summary>
internal static class WaveformPreviewOriginProjection
{
    internal static WaveformPreviewOriginDisclosure Describe(
        StudioWaveformArtifactSelection? publishedSelection, bool isDemonstrationSample)
    {
        if (publishedSelection is not null)
            return new("Published workspace artifact",
                "Project " + WorkbenchPreview.Text(publishedSelection.ProjectId, 96) +
                " · artifact " + WorkbenchPreview.Text(publishedSelection.Artifact.Id, 96) +
                " · captured waveform bytes only; RTL verification NotRun.");

        if (isDemonstrationSample)
            return new("Bundled demonstration sample",
                "This VCD is a sample, not a simulation result; RTL verification NotRun.");

        return new("Operator-selected local file",
            "Local byte identity only; producer origin and RTL verification NotRun.");
    }
}
