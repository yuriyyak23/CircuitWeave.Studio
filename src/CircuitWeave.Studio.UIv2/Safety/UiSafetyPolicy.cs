namespace CircuitWeave.Studio.UIv2.Safety;

/// <summary>
/// Executable permissions are never inferred from routes, project metadata,
/// downloaded package declarations, file extension, UI tabs or snapshots.
/// </summary>
public static class UiSafetyPolicy
{
    public const bool CanExecuteExternalTools = false;
    public const bool CanCompileSources = false;
    public const bool CanVerifyHardware = false;

    public static bool CanNavigate(string? name) =>
        !string.IsNullOrWhiteSpace(name) && name.Length <= 128;

    public static string Preview(string? input, int max = 500)
    {
        if (input is null) return "Unavailable";
        if (max < 16) throw new ArgumentOutOfRangeException(nameof(max));
        string safe = new(input.Where(c => !char.IsControl(c) || c is '\n' or '\t').ToArray());
        return safe.Length <= max ? safe : safe[..max] + "… [preview truncated]";
    }
}

