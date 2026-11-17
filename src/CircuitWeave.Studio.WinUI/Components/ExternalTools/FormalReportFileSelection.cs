using CircuitWeave.Studio.EvidenceExplorer.External;

namespace CircuitWeave.Studio.WinUI.Components.ExternalTools;

internal sealed record FormalReportFileSelection(
    string Paths,
    NativeFormalFileCapture? Capture,
    FormalReportInspection? Report,
    string Message,
    bool Changed)
{
    internal static FormalReportFileSelection ApplyPickerResult(
        FormalReportFileSelection current, string validatedRoot, IReadOnlyList<string> selected)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(selected);
        if (selected.Count == 0)
            return current with
            {
                Message = "File selection cancelled · current report selection and captured observation unchanged.",
                Changed = false
            };

        IReadOnlyList<string> relative = NativeFormalFileCapture.MapSelectedFiles(validatedRoot, selected);
        return new FormalReportFileSelection(string.Join(';', relative), null, null,
            $"Selected {relative.Count} report files · no tool has run.", Changed: true);
    }
}
