using Microsoft.UI.Reactor.Core;

namespace CircuitWeave.Studio.WinUI.DesignSystem;

// UI-only presentation facts. Never use these values as verification evidence.
internal enum StudioThemeChoice { System, Light, Dark }
internal enum StudioDensity { Comfortable, Balanced, Compact }
internal enum StudioDisplayStatus
{
    NoProject, NoArtifact, StructuralOnly, NotRun, Unqualified, Blocked,
    Stale, Truncated, Unsupported, Unknown, Error
}

internal static class StudioDesignTokens
{
    public const string ShellFont = "Segoe UI Variable";
    public const string CodeFont = "Cascadia Mono";
    public const string IconsFont = "Segoe Fluent Icons";
    public const int MinimumTouchTarget = 40;
    public const int HeaderFontSize = 22;
    public const int BodyFontSize = 14;
    public const int CodeFontSize = 13;
    public const int SectionFontSize = 18;
    public const int PropertyFontSize = 13;
    public const int CornerRadius = 8;
    public const int SmallCornerRadius = 4;

    // Semantic role names, not evidence grades. Native Windows resources own all colors.
    public const string SelectionRole = "Selection";
    public const string WarningRole = "Warning";
    public const string ErrorRole = "Error";
    public const string BlockedRole = "Blocked";
    public const string UnqualifiedRole = "Unqualified";
    public const string SurfaceRole = "Layer";
    public const string ReadOnlyRole = "ReadOnly";
    public const string ConsentRole = "ExplicitUserAction";

    // Density changes padding/gaps, never code or body type size or hit targets.
    public static int Space(StudioDensity density) => density switch
    {
        StudioDensity.Comfortable => 16,
        StudioDensity.Compact => 8,
        _ => 12
    };

    public static int ContentPadding(StudioDensity density) => density switch
    {
        StudioDensity.Comfortable => 24,
        StudioDensity.Compact => 12,
        _ => 18
    };

    public static int RowGap(StudioDensity density) => density switch
    {
        StudioDensity.Comfortable => 12,
        StudioDensity.Compact => 4,
        _ => 8
    };

    public static int SectionGap(StudioDensity density) => density switch
    {
        StudioDensity.Comfortable => 20,
        StudioDensity.Compact => 12,
        _ => 16
    };

    public static int ButtonHeight(StudioDensity _) => MinimumTouchTarget;
}

internal sealed record StudioStatusSpec(
    string English, string Russian, string Definition, string FluentGlyph,
    StudioStatusTone Tone);

internal enum StudioStatusTone { Neutral, Information, Caution, Critical }

internal static class StudioStatusSemantics
{
    public static StudioStatusSpec Describe(StudioDisplayStatus status) => status switch
    {
        StudioDisplayStatus.NoProject => new("No project", "Нет проекта",
            "No validated published workspace is loaded.", "\uE80F", StudioStatusTone.Neutral),
        StudioDisplayStatus.NoArtifact => new("No artifact", "Нет артефакта",
            "The accepted publication does not supply this artifact.", "\uE7C3", StudioStatusTone.Neutral),
        StudioDisplayStatus.StructuralOnly => new("Structural only", "Только структура",
            "Structure is available; this is not independent hardware verification.", "\uE8A5", StudioStatusTone.Information),
        StudioDisplayStatus.NotRun => new("Not run", "Не запускалось",
            "This check or operation has not been run.", "\uE823", StudioStatusTone.Neutral),
        StudioDisplayStatus.Unqualified => new("Unqualified", "Не квалифицировано",
            "An observation or tool receipt is not independent verification.", "\uE7BA", StudioStatusTone.Caution),
        StudioDisplayStatus.Blocked => new("Blocked", "Заблокировано",
            "A prerequisite, security gate or approval prevents this operation.", "\uE72E", StudioStatusTone.Caution),
        StudioDisplayStatus.Stale => new("Stale", "Устаревший снимок",
            "The previous accepted snapshot is retained; current files are not confirmed.", "\uE895", StudioStatusTone.Caution),
        StudioDisplayStatus.Truncated => new("Truncated", "Усечено",
            "Only a bounded portion is displayed; the complete result is not implied.", "\uE7F4", StudioStatusTone.Caution),
        StudioDisplayStatus.Unsupported => new("Unsupported", "Не поддерживается",
            "The current reader has no supported representation for this input.", "\uE711", StudioStatusTone.Neutral),
        StudioDisplayStatus.Error => new("Error", "Ошибка",
            "The operation or read failed; no new accepted snapshot was committed.", "\uEA39", StudioStatusTone.Critical),
        _ => new("Unknown", "Неизвестно",
            "No supported trust classification is available; do not infer success.", "\uE946", StudioStatusTone.Neutral)
    };

    // Strict, conservative interpretation of *display* status strings.
    // Never infer VERIFIED from a tool exit code, word "pass", or "completed".
    public static StudioDisplayStatus FromReceipt(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return StudioDisplayStatus.Unknown;
        string value = raw.Trim();
        if (value.Contains("stale", StringComparison.OrdinalIgnoreCase))
            return StudioDisplayStatus.Stale;
        if (value.Contains("truncated", StringComparison.OrdinalIgnoreCase))
            return StudioDisplayStatus.Truncated;
        if (value.Contains("blocked", StringComparison.OrdinalIgnoreCase))
            return StudioDisplayStatus.Blocked;
        if (value.Contains("unqualified", StringComparison.OrdinalIgnoreCase))
            return StudioDisplayStatus.Unqualified;
        if (value.Contains("notrun", StringComparison.OrdinalIgnoreCase) ||
            value.Contains("not run", StringComparison.OrdinalIgnoreCase))
            return StudioDisplayStatus.NotRun;
        if (value.Contains("structuralonly", StringComparison.OrdinalIgnoreCase) ||
            value.Contains("structural only", StringComparison.OrdinalIgnoreCase))
            return StudioDisplayStatus.StructuralOnly;
        if (value.Contains("unsupported", StringComparison.OrdinalIgnoreCase))
            return StudioDisplayStatus.Unsupported;
        if (value.Contains("error", StringComparison.OrdinalIgnoreCase) ||
            value.Contains("failed", StringComparison.OrdinalIgnoreCase))
            return StudioDisplayStatus.Error;
        return StudioDisplayStatus.Unknown;
    }

    // No generic tool or artifact status can confer independent evidence authority.
    // Even raw text "Verified" is not sufficient without validated external scope.
    public static bool ImpliesIndependentVerification(StudioDisplayStatus _) => false;

    public static bool IsIncomplete(StudioDisplayStatus state) => state is
        StudioDisplayStatus.NotRun or StudioDisplayStatus.Unqualified or
        StudioDisplayStatus.StructuralOnly or StudioDisplayStatus.Blocked or
        StudioDisplayStatus.Stale or StudioDisplayStatus.Truncated or
        StudioDisplayStatus.Unknown or StudioDisplayStatus.NoProject or
        StudioDisplayStatus.NoArtifact or StudioDisplayStatus.Unsupported or
        StudioDisplayStatus.Error;

    public static string FormatWithRaw(StudioDisplayStatus state, string? raw)
    {
        string summary = Describe(state).English;
        return string.IsNullOrWhiteSpace(raw) ? summary : summary + " · Native receipt: " +
            (raw.Length > 256 ? raw[..256] + " … [Truncated preview]" : raw);
    }

}
