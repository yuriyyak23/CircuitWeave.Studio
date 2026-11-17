using Microsoft.UI.Reactor;
using Microsoft.UI.Xaml;
using Microsoft.Windows.Storage.Pickers;

namespace CircuitWeave.Studio.UIv2.Services;

internal static class ProjectPicker
{
    public static Task<string?> PickAsync() => PickNamedJsonAsync("studio.project.json");

    public static async Task<string?> PickNamedJsonAsync(string expectedFile)
    {
        if (expectedFile is not ("studio.project.json" or "external-tools.local.json" or
            "installation-report.json"))
            throw new ArgumentException("Unsupported picker request.", nameof(expectedFile));
        Window window = ReactorApp.PrimaryWindow?.NativeWindow ??
                     throw new InvalidOperationException("UIv2 main window is not ready.");
        FileOpenPicker picker = new FileOpenPicker(window.AppWindow.Id);
        picker.FileTypeFilter.Add(".json");
        string? path = (await picker.PickSingleFileAsync())?.Path;
        if (path is null) return null;
        if (!Path.GetFileName(path).Equals(expectedFile, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Selected file must be " + expectedFile + ".");
        return Path.GetFullPath(path);
    }

    public static async Task<string?> PickInstallationRootAsync()
    {
        Window window = ReactorApp.PrimaryWindow?.NativeWindow ??
            throw new InvalidOperationException("UIv2 main window is not ready.");
        FolderPicker picker = new FolderPicker(window.AppWindow.Id);
        string? path = (await picker.PickSingleFolderAsync())?.Path;
        return path is null ? null : Path.GetFullPath(path);
    }
}

