using System.Text.Json;

namespace CircuitWeave.Studio.WinUI.Shell;

/// <summary>
/// Local visual preferences, never part of an admitted workspace, tool receipt or
/// verification result. No file paths, pane payloads or executable identifiers.
/// </summary>
internal enum ShellPreset { Explore, Debug, Waveform, Verification, Fullscreen }

internal sealed record ShellLayoutState(
    ShellPreset Preset,
    bool ExplorerVisible,
    bool InspectorVisible,
    bool BottomVisible,
    double ExplorerWidth,
    double InspectorWidth,
    double BottomHeight,
    bool Focused = false,
    ShellLayoutState? RestorePoint = null)
{
    internal const double MinSide = 180;
    internal const double MaxSide = 360;
    internal const double MinBottom = 72;
    internal const double MaxBottom = 260;

    internal static ShellLayoutState Default => ForPreset(ShellPreset.Explore);

    internal static ShellLayoutState ForPreset(ShellPreset preset) => preset switch
    {
        ShellPreset.Debug => new(preset, true, true, true, 240, 280, 150),
        ShellPreset.Waveform => new(preset, true, false, true, 230, 280, 180),
        ShellPreset.Verification => new(preset, true, true, true, 220, 300, 180),
        _ => new(ShellPreset.Explore, true, true, false, 240, 270, 112)
    };

    internal ShellLayoutState Apply(ShellPreset preset)
    {
        // Selecting a different preset while focused must never save a focused
        // layout as the Restore target: that would strand the user in fullscreen.
        ShellLayoutState prior = Focused ? Restore() : this;
        return preset == ShellPreset.Fullscreen ? prior.EnterFocus()
            : ForPreset(preset) with { RestorePoint = prior with { RestorePoint = null } };
    }

    internal ShellLayoutState EnterFocus() => Focused ? this :
        this with
        {
            Preset = ShellPreset.Fullscreen,
            Focused = true,
            RestorePoint = this with { RestorePoint = null }
        };

    internal ShellLayoutState Restore() => RestorePoint is { Focused: false } old
        ? old with { RestorePoint = null }
        : Default;

    internal ShellLayoutState ResizeExplorer(double size) => this with
    {
        ExplorerWidth = Clamp(size, MinSide, MaxSide)
    };

    internal ShellLayoutState ResizeInspector(double size) => this with
    {
        InspectorWidth = Clamp(size, MinSide, MaxSide)
    };

    internal ShellLayoutState ResizeBottom(double size) => this with
    {
        BottomHeight = Clamp(size, MinBottom, MaxBottom)
    };

    internal static double Clamp(double value, double min, double max) =>
        double.IsFinite(value) ? Math.Clamp(value, min, max) : min;

    internal bool IsValid =>
        Enum.IsDefined(Preset) && Preset != ShellPreset.Fullscreen &&
        ExplorerWidth is >= MinSide and <= MaxSide &&
        InspectorWidth is >= MinSide and <= MaxSide &&
        BottomHeight is >= MinBottom and <= MaxBottom &&
        !Focused && RestorePoint is null;
}

/// <summary>
/// Bounded, versioned, UI-only preferences. Load before Reactor starts; save
/// from explicit user actions, never during Render or watcher callbacks.
/// Unknown versions/values fail closed without reading referenced artifacts.
/// </summary>
internal static class ShellLayoutStore
{
    private sealed record Payload(int Version, string Preset,
        bool Explorer, bool Inspector, bool Bottom,
        double ExplorerWidth, double InspectorWidth, double BottomHeight);
    private const int MaxBytes = 2048;

    internal static string PreferencesPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "CircuitWeaveStudio", "ux01-shell-v1.json");

    internal static ShellLayoutState Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json) || json.Length > MaxBytes)
            return ShellLayoutState.Default;
        try
        {
            // Require the complete, exact v1 shape. Unknown future properties,
            // widget identifiers and executable references must fail closed.
            using JsonDocument document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
                return ShellLayoutState.Default;
            string[] expected =
            [
                "Version", "Preset", "Explorer", "Inspector", "Bottom",
                "ExplorerWidth", "InspectorWidth", "BottomHeight"
            ];
            string[] found = document.RootElement.EnumerateObject()
                .Select(p => p.Name).ToArray();
            if (found.Length != expected.Length ||
                expected.Any(name => found.Count(p => p == name) != 1))
                return ShellLayoutState.Default;

            Payload? data = JsonSerializer.Deserialize<Payload>(json);
            if (data is null || data.Version != 1 ||
                !Enum.GetNames<ShellPreset>().Contains(data.Preset, StringComparer.Ordinal) ||
                !Enum.TryParse<ShellPreset>(data.Preset, false, out ShellPreset preset) ||
                !Enum.IsDefined(preset) || preset == ShellPreset.Fullscreen ||
                !double.IsFinite(data.ExplorerWidth) ||
                !double.IsFinite(data.InspectorWidth) ||
                !double.IsFinite(data.BottomHeight))
                return ShellLayoutState.Default;
            return new ShellLayoutState(preset, data.Explorer, data.Inspector,
                data.Bottom, ShellLayoutState.Clamp(data.ExplorerWidth,
                    ShellLayoutState.MinSide, ShellLayoutState.MaxSide),
                ShellLayoutState.Clamp(data.InspectorWidth,
                    ShellLayoutState.MinSide, ShellLayoutState.MaxSide),
                ShellLayoutState.Clamp(data.BottomHeight,
                    ShellLayoutState.MinBottom, ShellLayoutState.MaxBottom));
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            return ShellLayoutState.Default;
        }
    }

    internal static ShellLayoutState Load()
    {
        try
        {
            string path = PreferencesPath;
            if (IsReparsePoint(Path.GetDirectoryName(path)!) ||
                IsReparsePoint(path) ||
                !File.Exists(path) || new FileInfo(path).Length > MaxBytes)
                return ShellLayoutState.Default;
            return Parse(File.ReadAllText(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
            or ArgumentException or NotSupportedException or System.Security.SecurityException)
        {
            return ShellLayoutState.Default;
        }
    }

    internal static bool TrySave(ShellLayoutState state, out string? error)
    {
        // A focused view must never be auto-restored from disk: reopening a
        // workspace must not trigger an action or hide the system navigation.
        ShellLayoutState persisted = (state.Focused ? state.Restore() : state) with { RestorePoint = null };
        if (!persisted.IsValid)
        {
            error = "Invalid UI-only layout";
            return false;
        }
        string? temporary = null;
        try
        {
            string path = PreferencesPath;
            string directory = Path.GetDirectoryName(path)!;
            Directory.CreateDirectory(directory);
            // UI preferences cannot follow an existing link to a published artifact.
            if (IsReparsePoint(directory) || IsReparsePoint(path))
            {
                error = "Preference path is a reparse point";
                return false;
            }
            string json = JsonSerializer.Serialize(new Payload(1,
                persisted.Preset.ToString(), persisted.ExplorerVisible,
                persisted.InspectorVisible, persisted.BottomVisible,
                persisted.ExplorerWidth, persisted.InspectorWidth,
                persisted.BottomHeight));
            if (System.Text.Encoding.UTF8.GetByteCount(json) > MaxBytes)
            {
                error = "Preference exceeds permitted size";
                return false;
            }
            // Atomic same-directory replace avoids partial local UI preferences;
            // snapshot bytes and paths never participate in this write.
            temporary = Path.Combine(directory,
                "ux01-shell-" + Guid.NewGuid().ToString("N") + ".tmp");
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
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
                    or System.Security.SecurityException) { /* best-effort cleanup */ }
            }
        }
    }
    private static bool IsReparsePoint(string path)
    {
        try { return File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint); }
        catch (FileNotFoundException) { return false; }
        catch (DirectoryNotFoundException) { return false; }
    }

}
