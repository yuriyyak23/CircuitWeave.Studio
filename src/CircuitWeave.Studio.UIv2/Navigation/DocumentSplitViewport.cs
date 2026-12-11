namespace CircuitWeave.Studio.UIv2.Navigation;

/// <summary>Ephemeral document viewport coordinates in DIP, not persisted layout or identity.</summary>
internal static class DocumentSplitViewport
{
    internal const int MinimumHostWidth = 760;
    internal const int MinimumPaneWidth = 320;
    internal const int DefaultPercent = 50;
    internal const int StepPercent = 5;

    internal sealed record Layout(bool Fits, int PrimaryWidth, int EffectivePercent,
        int MinimumPercent, int MaximumPercent);

    internal static int Measure(double width) =>
        double.IsFinite(width) && width > 0
            ? (int)Math.Min(int.MaxValue, Math.Floor(width)) : 0;

    internal static Layout Resolve(int width, int preferredPercent)
    {
        if (width < MinimumHostWidth) return new(false, 0, DefaultPercent, 50, 50);
        int minimum = Math.Max(30, (int)Math.Ceiling(MinimumPaneWidth * 100.0 / width));
        int maximum = 100 - minimum;
        int percent = Math.Clamp(preferredPercent, minimum, maximum);
        int primary = (int)((long)width * percent / 100);
        return new(true, primary, percent, minimum, maximum);
    }
}
