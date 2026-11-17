using System.Security;
using CircuitWeave.Studio.WinUI.Components;

namespace CircuitWeave.Studio.WinUI.Components.ExternalTools;

/// <summary>Safe, testable UI projection shared by bounded local-file readers.</summary>
internal static class LocalReaderPanelUi
{
    internal static bool CanRead(bool busy, string? path) => !busy && !string.IsNullOrWhiteSpace(path);

    internal static string SelectionPrompt(string selection) =>
        $"Select {selection} before reading · NotRun.";

    internal static string Failure(Exception exception) => exception is IOException or UnauthorizedAccessException or
        SecurityException or System.Runtime.InteropServices.COMException
        ? "Blocked · The selected local file could not be accessed. Check its permissions or choose another file."
        : "Blocked · " + WorkbenchPreview.Text(exception.Message, 512);
}
