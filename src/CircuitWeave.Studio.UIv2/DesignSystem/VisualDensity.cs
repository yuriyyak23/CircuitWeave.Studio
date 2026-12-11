namespace CircuitWeave.Studio.UIv2.DesignSystem;

public enum VisualDensity { Comfortable, Balanced, Compact }

public sealed record AppearancePreferences(
    VisualDensity Density, bool FollowSystemTheme, bool ReduceMotion)
{
    public static AppearancePreferences Default { get; } =
        new(VisualDensity.Balanced, FollowSystemTheme: true, ReduceMotion: true);
}

/// <summary>
/// Layout spacing in DIPs, not physical pixels. Density does not change font size,
/// interactive hit targets, viewport budgets or the selected Windows theme.
/// </summary>
public readonly record struct DensityMetrics(int Gap, int Padding, int SettingsSpacing)
{
    public const int BalancedGap = 8;
    public const int BalancedPadding = 16;
    public const int BalancedSettingsSpacing = 10;

    // Balanced preserves the existing UiTokens; SettingsSpacing preserves the
    // existing Settings page values. Compact and Comfortable layout spacing
    // are proposed shared defaults, subject to native viewport acceptance.
    public static DensityMetrics For(VisualDensity density) => density switch
    {
        VisualDensity.Compact => new(4, 8, 7),
        VisualDensity.Comfortable => new(12, 24, 14),
        _ => new(BalancedGap, BalancedPadding, BalancedSettingsSpacing)
    };
}
