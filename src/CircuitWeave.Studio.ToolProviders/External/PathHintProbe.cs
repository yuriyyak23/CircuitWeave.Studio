namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>Distinguishes a missing hint from a path whose metadata is inaccessible.</summary>
internal static class PathHintProbe
{
    internal static bool ExistsOrInaccessible(string path,
        Func<string, FileAttributes>? getAttributes = null)
    {
        try
        {
            _ = (getAttributes ?? File.GetAttributes)(path);
            return true;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return false;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException or
            ArgumentException or NotSupportedException)
        {
            // Keep the selected path so the reader can report a blocked/unavailable file.
            // Falling through to a lower-priority profile would hide ACL and I/O failures.
            return true;
        }
    }
}
