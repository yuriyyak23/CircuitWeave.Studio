using Microsoft.UI.Reactor;
using Microsoft.UI.Xaml;
using Microsoft.Windows.Storage.Pickers;
using System.Globalization;

namespace CircuitWeave.Studio.UIv2.Services;

internal static class ProjectPicker
{
    public static async Task<string?> PickStudioSolutionAsync(bool save, string suggestedName = "Studio")
    {
        Window window = ReactorApp.PrimaryWindow?.NativeWindow ??
            throw new InvalidOperationException("UIv2 main window is not ready.");
        if (!save)
        {
            FileOpenPicker open = new(window.AppWindow.Id);
            open.FileTypeFilter.Add(StudioSolutionFile.Extension);
            open.FileTypeFilter.Add(StudioSolutionFile.ProjectExtension);
            return (await open.PickSingleFileAsync())?.Path;
        }
        FileSavePicker picker = new(window.AppWindow.Id)
        {
            SuggestedFileName = suggestedName,
            DefaultFileExtension = StudioSolutionFile.Extension
        };
        picker.FileTypeChoices.Add("CircuitWeave Studio solution", new List<string> { StudioSolutionFile.Extension });
        picker.FileTypeChoices.Add("CircuitWeave Studio project", new List<string> { StudioSolutionFile.ProjectExtension });
        return (await picker.PickSaveFileAsync())?.Path;
    }

    public static async Task<string?> PickCSharpInputAsync()
    {
        Window window = ReactorApp.PrimaryWindow?.NativeWindow ??
            throw new InvalidOperationException("UIv2 main window is not ready.");
        FileOpenPicker picker = new(window.AppWindow.Id);
        foreach (string extension in new[] { ".sln", ".slnx", ".csproj" })
            picker.FileTypeFilter.Add(extension);
        string? path = (await picker.PickSingleFileAsync())?.Path;
        if (path is null) return null;
        if (!Path.IsPathFullyQualified(path) || path.Length < 3 || path[1] != ':' ||
            !picker.FileTypeFilter.Contains(Path.GetExtension(path).ToLowerInvariant()))
            throw new InvalidDataException("Choose a local .sln, .slnx or .csproj file.");
        return Path.GetFullPath(path);
    }

    // Setup-only owner-bound pickers; Cancel returns null and never alters publications.
    public static async Task<string?> PickNamedJsonAsync(string expected)
    {
        if (expected is not ("studio.project.json" or "external-tools.local.json" or "installation-report.json"))
            throw new ArgumentException("Unsupported setup file picker.");
        string? path = await PickFileAsync(".json");
        if (path is not null && (!Path.IsPathFullyQualified(path) ||
            !Path.GetFileName(path).Equals(expected, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("Selected file must be " + expected);
        return path is null ? null : Path.GetFullPath(path);
    }

    internal static async Task<string?> PickLocalInspectionFileAsync(string extension)
    {
        if (extension is not (".json" or ".cer"))
            throw new ArgumentException("Unsupported inspection file type.", nameof(extension));
        string? path = await PickFileAsync(extension);
        if (path is null) return null;
        if (!Path.IsPathFullyQualified(path) || path.Length < 3 || !char.IsAsciiLetter(path[0]) ||
            path[1] != ':' || !Path.GetExtension(path).Equals(extension, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Choose a local " + extension + " file.");
        return Path.GetFullPath(path);
    }

    private static async Task<string?> PickFileAsync(string extension)
    {
        Window window = ReactorApp.PrimaryWindow?.NativeWindow ??
            throw new InvalidOperationException("UIv2 main window is not ready.");
        FileOpenPicker picker = new FileOpenPicker(window.AppWindow.Id);
        picker.FileTypeFilter.Add(extension);
        return (await picker.PickSingleFileAsync())?.Path;
    }

    public static async Task<string?> PickInstallationRootAsync()
    {
        Window window = ReactorApp.PrimaryWindow?.NativeWindow ??
            throw new InvalidOperationException("UIv2 main window is not ready.");
        FolderPicker picker = new FolderPicker(window.AppWindow.Id);
        string? path = (await picker.PickSingleFolderAsync())?.Path;
        return path is null ? null : Path.GetFullPath(path);
    }

    public static async Task<string?> PickToolProfileAsync()
    {
        Window window = ReactorApp.PrimaryWindow?.NativeWindow ??
                     throw new InvalidOperationException("UIv2 main window is not ready.");
        FileOpenPicker picker = new FileOpenPicker(window.AppWindow.Id);
        picker.FileTypeFilter.Add(".json");
        string? path = (await picker.PickSingleFileAsync())?.Path;
        if (path is null) return null;
        if (!Path.IsPathFullyQualified(path) ||
            !Path.GetExtension(path).Equals(".json", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Choose an absolute local JSON tool profile path.");
        return Path.GetFullPath(path);
    }

    public static async Task<string?> PickGraphvizSvgOutputAsync()
    {
        Window window = ReactorApp.PrimaryWindow?.NativeWindow ??
            throw new InvalidOperationException("UIv2 main window is not ready.");
        FileSavePicker picker = new FileSavePicker(window.AppWindow.Id)
        {
            SuggestedFileName = "hwir-graph-candidate.svg",
            DefaultFileExtension = ".svg"
        };
        picker.FileTypeChoices.Add("Sanitized Graphviz SVG", new List<string> { ".svg" });
        string? path = (await picker.PickSaveFileAsync())?.Path;
        if (path is null) return null;
        if (!Path.IsPathFullyQualified(path) ||
            !Path.GetExtension(path).Equals(".svg", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Graphviz output must be saved as an SVG file.");
        return Path.GetFullPath(path);
    }

    public static async Task<string?> PickPhysicalRouteBundleOutputAsync()
    {
        Window window = ReactorApp.PrimaryWindow?.NativeWindow ??
            throw new InvalidOperationException("UIv2 main window is not ready.");
        FileSavePicker picker = new(window.AppWindow.Id)
        {
            SuggestedFileName = "openroad-route-experiment-" +
                DateTimeOffset.UtcNow.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture) + ".zip",
            DefaultFileExtension = ".zip",
            SuggestedStartLocation = PickerLocationId.Desktop,
            SettingsIdentifier = "CircuitWeaveStudio.PhysicalRouteBundle"
        };
        picker.FileTypeChoices.Add("CircuitWeave OpenROAD route bundle", new List<string> { ".zip" });
        string? path = (await picker.PickSaveFileAsync())?.Path;
        if (path is null) return null;
        if (!Path.IsPathFullyQualified(path) ||
            !Path.GetExtension(path).Equals(".zip", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Physical route bundle must be saved as a local .zip file.");
        return Path.GetFullPath(path);
    }

    public static async Task<string?> PickAsync()
    {
        Window window = ReactorApp.PrimaryWindow?.NativeWindow ??
                     throw new InvalidOperationException("UIv2 main window is not ready.");
        FileOpenPicker picker = new FileOpenPicker(window.AppWindow.Id);
        picker.FileTypeFilter.Add(".json");
        picker.FileTypeFilter.Add(".cw-ram");
        string? path = (await picker.PickSingleFileAsync())?.Path;
        if (path is null) return null;
        if (!Path.GetFileName(path).Equals("studio.project.json", StringComparison.OrdinalIgnoreCase) &&
            !Path.GetExtension(path).Equals(".cw-ram", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Choose studio.project.json or a saved .cw-ram variant.");
        return path;
    }
}

