using CircuitWeave.Studio.Integration;

namespace CircuitWeave.Studio.UIv2.Bindings;

internal enum BindingMatrixLayoutMode { Compact, Wide }

internal readonly record struct BindingWorkspaceLayout(BindingMatrixLayoutMode Matrix, bool StackTriage);

internal static class BindingMatrixLayoutProjection
{
    internal const double CompactWidthDip = 760;
    // Two 485-DIP panels, 10-DIP gap and 20-DIP margin.
    internal const double SideBySideTriageWidthDip = 1000;

    internal static BindingWorkspaceLayout ResolveWorkspace(
        double widthDip, BindingWorkspaceLayout current) =>
        double.IsFinite(widthDip) && widthDip > 0
            ? new(ResolveWidth(widthDip, current.Matrix), widthDip < SideBySideTriageWidthDip)
            : current;

    // Presentation only: these are independent declarations, not an accepted schedule.
    internal static (string Latency, string InitiationInterval) DeclaredTiming(
        int? latencyCycles, int? initiationInterval) =>
        (FormatCycles(latencyCycles), FormatCycles(initiationInterval));

    private static string FormatCycles(int? value) =>
        value?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "N/A";

    internal static BindingMatrixLayoutMode ForWidth(double widthDip) =>
        ResolveWidth(widthDip, BindingMatrixLayoutMode.Wide);

    // Keep the last measured layout during transient zero/non-finite sizes.
    // A real fractional DIP crossing is a layout transition, not resize noise.
    internal static BindingMatrixLayoutMode ResolveWidth(
        double widthDip, BindingMatrixLayoutMode currentMode) =>
        double.IsFinite(widthDip) && widthDip > 0
            ? (widthDip < CompactWidthDip
                ? BindingMatrixLayoutMode.Compact
                : BindingMatrixLayoutMode.Wide)
            : currentMode;
}

 
/// <summary>Local picker presentation only; never an artifact admission or execution grant.</summary>
internal sealed class BindingArtifactPickerSelection(
    StudioWorkspaceSession session, long revision, StudioArtifactInspection inspection)
{
    internal StudioWorkspaceSession Session { get; } = session;
    internal long Revision { get; } = revision;
    internal StudioArtifactInspection Inspection { get; } = inspection;

    // Multiple candidates have an explicit empty item at index zero.
    // Preserve the exact inspection reference, never a previous list position.
    internal static int SelectedIndex(StudioWorkspaceSession session, long revision,
        IReadOnlyList<StudioArtifactInspection> items, BindingArtifactPickerSelection? saved)
    {
        if (items.Count <= 1 || items.Count > BindingArtifactSelection.MaxSelectable ||
            saved is null || !ReferenceEquals(saved.Session, session) || saved.Revision != revision)
            return 0;

        int match = 0;
        for (int i = 0; i < items.Count; i++)
        {
            if (!ReferenceEquals(items[i], saved.Inspection)) continue;
            if (match != 0) return 0;
            match = i + 1;
        }
        return match;
    }

    internal static StudioArtifactInspection? AtIndex(
        IReadOnlyList<StudioArtifactInspection> items, int index)
    {
        if (items.Count == 1) return index == 0 ? items[0] : null;
        return items.Count <= BindingArtifactSelection.MaxSelectable &&
            index > 0 && index <= items.Count ? items[index - 1] : null;
    }
}
