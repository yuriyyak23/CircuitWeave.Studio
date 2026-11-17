using Windows.ApplicationModel.DataTransfer;

namespace CircuitWeave.Studio.WinUI.Components;

/// <summary>Explicit UI-only clipboard action. Never write published snapshots.</summary>
internal static class Ux03Clipboard
{
    internal static void Copy(string? value)
    {
        if (value is null) return;
        DataPackage package = new DataPackage();
        package.SetText(value);
        Clipboard.SetContent(package);
    }
}
