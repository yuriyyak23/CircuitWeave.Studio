namespace CircuitWeave.Studio.UIv2.Bindings;

internal enum BindingMatrixLayoutMode { Compact, Wide }

internal static class BindingMatrixLayoutProjection
{
    internal const double CompactWidthDip = 760;

    internal static BindingMatrixLayoutMode ForWidth(double widthDip) =>
        double.IsFinite(widthDip) && widthDip < CompactWidthDip
            ? BindingMatrixLayoutMode.Compact
            : BindingMatrixLayoutMode.Wide;
}
