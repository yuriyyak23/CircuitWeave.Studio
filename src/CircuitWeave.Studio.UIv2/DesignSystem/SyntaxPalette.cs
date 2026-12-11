namespace CircuitWeave.Studio.UIv2.DesignSystem;

/// <summary>Presentation only; lexical classifiers remain owned by each editor.</summary>
public enum SyntaxColorRole { Plain, Keyword, Comment, Literal, Symbol, Type, Number, Other }

/// <summary>Native includes High Contrast, unknown theme and unavailable monitoring.</summary>
public enum SyntaxColorTheme { Native, Light, Dark }

/// <summary>Retain exact existing editor shades until reviewed native contrast evidence.</summary>
public enum SyntaxPaletteProfile { CSharpAndMlir, SystemVerilog }

/// <summary>
/// Shared, pure syntax foreground resolver. Null means use the native foreground;
/// no brushes, WinUI objects, I/O, allocation of palettes or semantic classification.
/// The caller maps its own tokens and uses Native when the theme observer returns null.
/// </summary>
public static class SyntaxPalette
{
    public static string? Foreground(SyntaxPaletteProfile profile, SyntaxColorRole role,
        SyntaxColorTheme theme)
    {
        if (theme is not (SyntaxColorTheme.Light or SyntaxColorTheme.Dark)) return null;
        bool dark = theme == SyntaxColorTheme.Dark;
        return (profile, role) switch
        {
            (SyntaxPaletteProfile.CSharpAndMlir, SyntaxColorRole.Keyword) => dark ? "#88BBFF" : "#17569C",
            (SyntaxPaletteProfile.CSharpAndMlir, SyntaxColorRole.Comment) => dark ? "#A2B78B" : "#456037",
            (SyntaxPaletteProfile.CSharpAndMlir, SyntaxColorRole.Literal) => dark ? "#F7AC94" : "#9B321C",
            (SyntaxPaletteProfile.CSharpAndMlir, SyntaxColorRole.Symbol) => dark ? "#E9BBF7" : "#7A288F",
            (SyntaxPaletteProfile.CSharpAndMlir, SyntaxColorRole.Type) => dark ? "#89DDD3" : "#0F655B",
            (SyntaxPaletteProfile.CSharpAndMlir, SyntaxColorRole.Other) => dark ? "#F8CF80" : "#79521A",
            (SyntaxPaletteProfile.SystemVerilog, SyntaxColorRole.Keyword) => dark ? "#8CC8FF" : "#004785",
            (SyntaxPaletteProfile.SystemVerilog, SyntaxColorRole.Number) => dark ? "#C6DC9E" : "#365B15",
            (SyntaxPaletteProfile.SystemVerilog, SyntaxColorRole.Literal) => dark ? "#FFC49F" : "#922E05",
            (SyntaxPaletteProfile.SystemVerilog, SyntaxColorRole.Comment) => dark ? "#A1C99F" : "#3C6335",
            (SyntaxPaletteProfile.SystemVerilog, SyntaxColorRole.Symbol) => dark ? "#DDB5FF" : "#633086",
            _ => null
        };
    }
}
