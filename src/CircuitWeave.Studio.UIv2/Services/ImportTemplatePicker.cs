using Microsoft.UI.Xaml;
using Microsoft.Windows.Storage.Pickers;

namespace CircuitWeave.Studio.UIv2.Services;

/// <summary>
/// Each call receives the owning native WinUI window explicitly. No static
/// OwnerWindow or reuse of the publication-only picker across windows.
/// </summary>
internal static class ImportTemplatePicker
{
    public static async Task<string?> PickSourceAsync(Window owner)
    {
        FileOpenPicker picker = new FileOpenPicker(owner.AppWindow.Id);
        picker.FileTypeFilter.Add(".cs");
        return (await picker.PickSingleFileAsync())?.Path;
    }

    public static async Task<string?> PickDestinationAsync(Window owner)
    {
        FolderPicker picker = new FolderPicker(owner.AppWindow.Id);
        return (await picker.PickSingleFolderAsync())?.Path;
    }
}
