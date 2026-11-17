namespace CircuitWeave.Studio.UIv2.DesignSystem;

public enum VisualDensity { Comfortable, Balanced, Compact }

public sealed record AppearancePreferences(
    VisualDensity Density, bool FollowSystemTheme, bool ReduceMotion)
{
    public static AppearancePreferences Default { get; } =
        new(VisualDensity.Balanced, FollowSystemTheme: true, ReduceMotion: true);
}

