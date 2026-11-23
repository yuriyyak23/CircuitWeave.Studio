using System.Security;
using System.Text.Json;
using CircuitWeave.Studio.UIv2.DesignSystem;
using CircuitWeave.Studio.UIv2.Localization;

namespace CircuitWeave.Studio.UIv2.Settings;

public enum UiThemeChoice { System, Light, Dark }

/// <summary>Only UI preferences and untrusted path hints. No tool pins or approval.</summary>
public sealed record UiUserPreferences(
    UiLanguage Language, UiThemeChoice Theme, VisualDensity Density, bool ReducedMotion,
    string? ProfilePath = null, string? ReportPath = null, string? InstallRoot = null)
{
    public IReadOnlyList<string> Recent { get; init; } = [];
    public static UiUserPreferences Default { get; } =
        new(UiLanguage.English, UiThemeChoice.System, VisualDensity.Balanced, true);
}

/// <summary>
/// One bounded, versioned user-local document. Never called from Render.
/// A rejected read returns safe defaults; a failed write leaves the old file alone.
/// </summary>
public static class UiPreferenceStore
{
    public const int MaxRecent = 6;
    public const int MaxBytes = 16 * 1024;
    private sealed record Payload(int Version, string Language, string Theme, string Density,
        bool ReducedMotion, string? ProfilePath, string? ReportPath, string? InstallRoot,
        string[]? Recent);

    public static string LocalPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "CircuitWeaveStudio", "uiv2-preferences.v1.json");

    public static UiUserPreferences Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json) || json.Length > MaxBytes) return UiUserPreferences.Default;
        try
        {
            Payload? p = JsonSerializer.Deserialize<Payload>(json);
            if (p is null || p.Version != 1 ||
                !Enum.TryParse(p.Language, false, out UiLanguage language) ||
                !Enum.IsDefined(language) ||
                !Enum.TryParse(p.Theme, false, out UiThemeChoice theme) ||
                !Enum.IsDefined(theme) ||
                !Enum.TryParse(p.Density, false, out VisualDensity density) ||
                !Enum.IsDefined(density) ||
                p.Recent is null || p.Recent.Length > MaxRecent ||
                !ValidHint(p.ProfilePath, "external-tools.local.json") ||
                !ValidHint(p.ReportPath, "installation-report.json") ||
                !ValidHint(p.InstallRoot, null) ||
                p.Recent.Any(r => string.IsNullOrWhiteSpace(r) || !ValidHint(r, "studio.project.json")))
                return UiUserPreferences.Default;
            return new UiUserPreferences(language, theme, density, p.ReducedMotion,
                p.ProfilePath, p.ReportPath, p.InstallRoot)
            {
                Recent = p.Recent.Distinct(StringComparer.OrdinalIgnoreCase).Take(MaxRecent).ToArray()
            };
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or ArgumentException)
        { return UiUserPreferences.Default; }
    }

    internal static UiUserPreferences? StagePickedPath(
        UiUserPreferences draft, string kind, string? path, bool isCurrent)
    {
        if (!isCurrent || path is null) return null;
        return kind switch
        {
            "profile" when ValidHint(path, "external-tools.local.json") => draft with { ProfilePath = path },
            "report" when ValidHint(path, "installation-report.json") => draft with { ReportPath = path },
            "root" when ValidHint(path, null) => draft with { InstallRoot = path },
            _ => null
        };
    }

    /// <summary>
    /// A Tool Center profile selection is committed immediately. Preserve that
    /// confirmed hint if an older Settings draft remains open, without replacing
    /// any other staged UI choices.
    /// </summary>
    internal static UiUserPreferences ReconcileProfileSelection(
        UiUserPreferences setupDraft, UiUserPreferences currentPreferences) =>
        setupDraft with { ProfilePath = currentPreferences.ProfilePath };

    private static bool ValidHint(string? path, string? fileName) =>
        path is null || (path.Length is > 0 and <= 4096 &&
            Path.IsPathFullyQualified(path) &&
            (fileName is null || Path.GetFileName(path).Equals(fileName, StringComparison.OrdinalIgnoreCase)));

    private static bool NoLinksInExistingComponents(string path)
    {
        string full = Path.GetFullPath(path);
        string? root = Path.GetPathRoot(full);
        if (string.IsNullOrEmpty(root)) return false;
        string current = root;
        foreach (string part in full[root.Length..].Split(Path.DirectorySeparatorChar,
            StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, part);
            if ((File.Exists(current) || Directory.Exists(current)) &&
                (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                return false;
        }
        return true;
    }

    public static UiUserPreferences Load(string? file = null)
    {
        try
        {
            string path = file ?? LocalPath;
            if (!Path.IsPathFullyQualified(path) || !NoLinksInExistingComponents(path) ||
                !File.Exists(path)) return UiUserPreferences.Default;
            using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length is <= 0 or > MaxBytes) return UiUserPreferences.Default;
            byte[] bytes = new byte[(int)stream.Length];
            stream.ReadExactly(bytes);
            if (stream.ReadByte() != -1) return UiUserPreferences.Default;
            return Parse(System.Text.Encoding.UTF8.GetString(bytes));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException
            or ArgumentException or NotSupportedException)
        { return UiUserPreferences.Default; }
    }

    public static UiUserPreferences RememberAccepted(UiUserPreferences current, string path)
    {
        if (!ValidHint(path, "studio.project.json")) return current;
        return current with
        {
            Recent = new[] { path }.Concat(current.Recent)
                .Distinct(StringComparer.OrdinalIgnoreCase).Take(MaxRecent).ToArray()
        };
    }

    public static bool TrySave(UiUserPreferences value, out string reason, string? file = null)
    {
        string? temporary = null;
        try
        {
            if (value is null) throw new InvalidDataException("Missing local settings.");
            string[] recent = value.Recent?.ToArray() ??
                throw new InvalidDataException("Missing Recent list.");
            if (!Enum.IsDefined(value.Language) || !Enum.IsDefined(value.Theme) ||
                !Enum.IsDefined(value.Density) ||
                recent.Length > MaxRecent ||
                !ValidHint(value.ProfilePath, "external-tools.local.json") ||
                !ValidHint(value.ReportPath, "installation-report.json") ||
                !ValidHint(value.InstallRoot, null) ||
                recent.Any(p => string.IsNullOrWhiteSpace(p) || !ValidHint(p, "studio.project.json")))
                throw new InvalidDataException("Invalid local preference path hint.");
            string path = file ?? LocalPath;
            string directory = Path.GetDirectoryName(path) ?? throw new InvalidDataException();
            if (!NoLinksInExistingComponents(directory)) throw new InvalidDataException();
            Directory.CreateDirectory(directory);
            if (!NoLinksInExistingComponents(path)) throw new InvalidDataException();
            byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(new Payload(1,
                value.Language.ToString(), value.Theme.ToString(), value.Density.ToString(),
                value.ReducedMotion, value.ProfilePath, value.ReportPath, value.InstallRoot,
                recent));
            if (bytes.Length > MaxBytes) throw new InvalidDataException();
            temporary = Path.Combine(directory, ".uiv2-" + Guid.NewGuid().ToString("N") + ".tmp");
            using (FileStream stream = new(temporary, FileMode.CreateNew, FileAccess.Write,
                FileShare.None, 4096, FileOptions.WriteThrough))
            {
                stream.Write(bytes);
                stream.Flush(true);
            }
            if (!NoLinksInExistingComponents(path)) throw new InvalidDataException();
            File.Move(temporary, path, overwrite: true);
            temporary = null;
            reason = "";
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException
            or ArgumentException or NotSupportedException or JsonException or InvalidDataException)
        {
            reason = ex is UnauthorizedAccessException or SecurityException ? "Access denied" :
                ex is InvalidDataException or JsonException ? "Invalid local settings" :
                "Local settings unavailable";
            return false;
        }
        finally
        {
            if (temporary is not null)
            {
                try { File.Delete(temporary); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        }
    }
}
