using Microsoft.UI.Reactor;
using Microsoft.UI.Xaml;
using Microsoft.Windows.Storage.Pickers;

namespace CircuitWeave.Studio.UIv2.Services;

internal static class ProjectPicker
{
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

    public static async Task<string?> PickAsync()
    {
        Window window = ReactorApp.PrimaryWindow?.NativeWindow ??
                     throw new InvalidOperationException("UIv2 main window is not ready.");
        FileOpenPicker picker = new FileOpenPicker(window.AppWindow.Id);
        picker.FileTypeFilter.Add(".json");
        string? path = (await picker.PickSingleFileAsync())?.Path;
        if (path is null) return null;
        if (!Path.GetFileName(path).Equals("studio.project.json", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Only studio.project.json can be opened.");
        return path;
    }
}

