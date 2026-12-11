using System;
using CircuitWeave.Studio.UIv2.DesignSystem;

internal static class SyntaxPaletteChecks
{
    // BASE links this file and the pure SyntaxPalette.cs into the existing smoke project.
    public static int Run()
    {
        int checks = 0;
        void Check(bool condition, string name)
        {
            if (!condition) throw new InvalidOperationException("Syntax palette: " + name);
            checks++;
        }
        var rows = new (SyntaxPaletteProfile Profile, SyntaxColorRole Role, string Light, string Dark)[]
        {
            (SyntaxPaletteProfile.CSharpAndMlir, SyntaxColorRole.Keyword, "#17569C", "#88BBFF"),
            (SyntaxPaletteProfile.CSharpAndMlir, SyntaxColorRole.Comment, "#456037", "#A2B78B"),
            (SyntaxPaletteProfile.CSharpAndMlir, SyntaxColorRole.Literal, "#9B321C", "#F7AC94"),
            (SyntaxPaletteProfile.CSharpAndMlir, SyntaxColorRole.Symbol, "#7A288F", "#E9BBF7"),
            (SyntaxPaletteProfile.CSharpAndMlir, SyntaxColorRole.Type, "#0F655B", "#89DDD3"),
            (SyntaxPaletteProfile.CSharpAndMlir, SyntaxColorRole.Other, "#79521A", "#F8CF80"),
            (SyntaxPaletteProfile.SystemVerilog, SyntaxColorRole.Keyword, "#004785", "#8CC8FF"),
            (SyntaxPaletteProfile.SystemVerilog, SyntaxColorRole.Number, "#365B15", "#C6DC9E"),
            (SyntaxPaletteProfile.SystemVerilog, SyntaxColorRole.Literal, "#922E05", "#FFC49F"),
            (SyntaxPaletteProfile.SystemVerilog, SyntaxColorRole.Comment, "#3C6335", "#A1C99F"),
            (SyntaxPaletteProfile.SystemVerilog, SyntaxColorRole.Symbol, "#633086", "#DDB5FF")
        };
        foreach (var profile in Enum.GetValues<SyntaxPaletteProfile>())
        foreach (var role in Enum.GetValues<SyntaxColorRole>())
        {
            string? light = null, dark = null;
            foreach (var row in rows)
                if (row.Profile == profile && row.Role == role)
                {
                    light = row.Light;
                    dark = row.Dark;
                    break;
                }
            Check(SyntaxPalette.Foreground(profile, role, SyntaxColorTheme.Light) == light,
                $"{profile}/{role}/light");
            Check(SyntaxPalette.Foreground(profile, role, SyntaxColorTheme.Dark) == dark,
                $"{profile}/{role}/dark");
            Check(SyntaxPalette.Foreground(profile, role, SyntaxColorTheme.Native) is null,
                $"{profile}/{role}/native");
            Check(SyntaxPalette.Foreground(profile, role, (SyntaxColorTheme)12345) is null,
                $"{profile}/{role}/unknown theme");
        }
        foreach (var theme in Enum.GetValues<SyntaxColorTheme>())
        {
            Check(SyntaxPalette.Foreground((SyntaxPaletteProfile)12345, SyntaxColorRole.Keyword, theme) is null,
                "Unknown profile");
            Check(SyntaxPalette.Foreground(SyntaxPaletteProfile.CSharpAndMlir, (SyntaxColorRole)12345, theme) is null,
                "Unknown role");
        }
        return checks;
    }
}
