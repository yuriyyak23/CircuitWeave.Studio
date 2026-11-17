using System.Text.Json;

namespace CircuitWeave.Studio.WinUI.DesignSystem;

internal sealed record StudioAppearance(StudioThemeChoice Theme, StudioDensity Density,
    string CodeFont = StudioDesignTokens.CodeFont, int CodeSize = 13, bool ReduceMotion = false)
{
    public static StudioAppearance Default { get; } =
        new(StudioThemeChoice.System, StudioDensity.Balanced);
}

/// <summary>
/// Versioned UI preferences only, never a StudioWorkspaceSession or an artifact.
/// Read once before Reactor starts; write only in a settings click callback.
/// </summary>
internal static class StudioAppearanceStore
{
    private sealed record Payload(int Version, string Theme, string Density,
        string? CodeFont = null, int? CodeSize = null, bool? ReduceMotion = null);
    // Allow only known system fonts; never deserialize a font file/path.
    private static readonly string[] AllowedFonts = ["Cascadia Mono", "Consolas", "Courier New"];
    private const int MaximumFileLength = 1024;

    internal static string PreferencesPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "CircuitWeaveStudio", "appearance-v1.json");

    internal static StudioAppearance Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json) || json.Length > MaximumFileLength)
            return StudioAppearance.Default;
        try
        {
            Payload? data = JsonSerializer.Deserialize<Payload>(json);
            if (data is null || data.Version != 1 ||
                !Enum.GetNames<StudioThemeChoice>().Contains(data.Theme, StringComparer.OrdinalIgnoreCase) ||
                !Enum.GetNames<StudioDensity>().Contains(data.Density, StringComparer.OrdinalIgnoreCase) ||
                !Enum.TryParse(data.Theme, true, out StudioThemeChoice theme) ||
                !Enum.TryParse(data.Density, true, out StudioDensity density))
                return StudioAppearance.Default;
            string codeFont = data.CodeFont ?? StudioDesignTokens.CodeFont;
            int codeSize = data.CodeSize ?? 13;
            if (!AllowedFonts.Contains(codeFont, StringComparer.Ordinal) ||
                codeSize is < 12 or > 24)
                return StudioAppearance.Default;
            return new StudioAppearance(theme, density, codeFont, codeSize,
                data.ReduceMotion ?? false);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            return StudioAppearance.Default;
        }
    }

    internal static StudioAppearance Load()
    {
        try
        {
            string path = PreferencesPath;
            if (!File.Exists(path) || new FileInfo(path).Length > MaximumFileLength)
                return StudioAppearance.Default;
            return Parse(File.ReadAllText(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
            ArgumentException or NotSupportedException or System.Security.SecurityException)
        {
            return StudioAppearance.Default;
        }
    }

    internal static bool TrySave(StudioAppearance appearance, out string? error)
    {
        string? temporary = null;
        try
        {
            string path = PreferencesPath;
            string directory = Path.GetDirectoryName(path)!;
            Directory.CreateDirectory(directory);
            string json = JsonSerializer.Serialize(new Payload(1,
                appearance.Theme.ToString(), appearance.Density.ToString(),
                appearance.CodeFont, appearance.CodeSize, appearance.ReduceMotion));
            // A failed/cancelled write cannot leave a partially written preference
            // that might later be interpreted as user consent or project state.
            temporary = Path.Combine(directory, "." + Guid.NewGuid().ToString("N") + ".tmp");
            File.WriteAllText(temporary, json);
            File.Move(temporary, path, overwrite: true);
            temporary = null;
            error = null;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
            ArgumentException or NotSupportedException or System.Security.SecurityException)
        {
            error = ex.GetType().Name;
            return false;
        }
        finally
        {
            if (temporary is not null)
            {
                try { File.Delete(temporary); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
                    ArgumentException or System.Security.SecurityException) { }
            }
        }
    }
}
