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
