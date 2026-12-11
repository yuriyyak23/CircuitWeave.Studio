namespace CircuitWeave.Studio.UIv2.Source;

internal static class SourceWorkspaceLayoutProjection
{
    internal const double CompactWidthDip = 760;
    internal const double DefaultOutlineWidthDip = 258;
    internal const double MinOutlineWidthDip = 200;
    internal const double MaxOutlineWidthDip = 600;
    internal const double SplitterWidthDip = 8;
    internal const double MinEditorWidthDip = 320;

    internal static bool IsCompact(double widthDip) =>
        double.IsFinite(widthDip) && widthDip < CompactWidthDip;

    // A compact outline and editor share one area. Switch only after the
    // requested exact file/member was opened, not on metadata-only or refused selection.
    internal static bool ShouldRevealEditorAfterOpen(double widthDip,
        string? requestedDocumentKey, string? activeDocumentKey,
        string requestedEntryKey, string? selectedEntryKey) =>
        IsCompact(widthDip) && !string.IsNullOrEmpty(requestedDocumentKey) &&
        string.Equals(requestedDocumentKey, activeDocumentKey, StringComparison.Ordinal) &&
        !string.IsNullOrEmpty(requestedEntryKey) &&
        string.Equals(requestedEntryKey, selectedEntryKey, StringComparison.Ordinal);

    // The compact layout hides the divider. A temporary narrow viewport must not
    // overwrite the user's preferred width, which can be restored when it grows.
    internal static double OutlineMaximumWidthDip(double viewportWidthDip) =>
        double.IsFinite(viewportWidthDip)
            ? Math.Clamp(viewportWidthDip - SplitterWidthDip - MinEditorWidthDip,
                MinOutlineWidthDip, MaxOutlineWidthDip)
            : MaxOutlineWidthDip;

    // Persist only an actual visible resize. A temporarily constrained viewport,
    // a saturated keyboard step or a zero-distance pointer release must not
    // replace the wider preferred width with the transient rendered value.
    internal static bool TryResizePreference(double preferredWidthDip, double desiredWidthDip,
        double viewportWidthDip, out double next)
    {
        next = preferredWidthDip;
        if (!double.IsFinite(desiredWidthDip) || !double.IsFinite(viewportWidthDip) ||
            IsCompact(viewportWidthDip))
            return false;
        double current = ClampOutlineWidth(preferredWidthDip, viewportWidthDip);
        double candidate = ClampOutlineWidth(desiredWidthDip, viewportWidthDip);
        if (Math.Abs(candidate - current) < 0.5)
            return false;
        next = candidate;
        return true;
    }

    internal static double ClampOutlineWidth(double desiredWidthDip, double viewportWidthDip)
    {
        double desired = double.IsFinite(desiredWidthDip) ? desiredWidthDip : DefaultOutlineWidthDip;
        return Math.Clamp(desired, MinOutlineWidthDip, OutlineMaximumWidthDip(viewportWidthDip));
    }
}
