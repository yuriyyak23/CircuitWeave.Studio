// Explicit Studio startup selection and remembered validated project path; never discovers or executes artifacts.
namespace CircuitWeave.Studio.Model;

/// <summary>
/// Chooses a manifest already named by the user, their process environment, or the
/// last successfully opened project. Only the existing workspace loader may admit it.
/// No recursive filesystem search and no implicit synthetic demo.
/// </summary>
public static class StudioStartupProject
{
    public const string EnvironmentVariable = "CIRCUITWEAVE_STUDIO_PROJECT";

    public static string? Resolve(IReadOnlyList<string> arguments,
        string? environmentPath, string? lastValidatedPath)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        if (arguments.Count != 0)
        {
            string value = arguments.Count switch
            {
                1 when arguments[0] != "--project" => arguments[0],
                2 when arguments[0] == "--project" => arguments[1],
                _ => throw new ArgumentException(
                    "Usage: CircuitWeave Studio [--project] <path-to-studio.project.json>.")
            };
            return Normalize(value);
        }
        // Environment and saved preferences are optional, never executable commands.
        return TryExisting(environmentPath) ?? TryExisting(lastValidatedPath);
    }

    public static string Normalize(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Length > 4096 ||
            path.Any(char.IsControl))
            throw new ArgumentException("A nonempty bounded project manifest path is required.");
        string full = Path.GetFullPath(path);
        if (!string.Equals(Path.GetFileName(full), "studio.project.json",
                StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Only studio.project.json can be opened as a Studio project.");
        return full;
    }

    private static string? TryExisting(string? path)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
                return null;
            string full = Normalize(path);
            return File.Exists(full) ? full : null;
        }
        catch (Exception e) when (e is ArgumentException or IOException
            or NotSupportedException or UnauthorizedAccessException
            or System.Security.SecurityException)
        {
            return null;
        }
    }
}

/// <summary>
/// Stores only the explicitly validated manifest path in user-local preferences.
/// Not a publisher pointer, artifact index, trust decision, or code execution route.
/// </summary>
public static class StudioRecentProjectStore
{
    private const string FileName = "last-validated-project.txt";
    private const int MaxPreferenceBytes = 8192;

    public static string? Read(string? settingsDirectory = null)
    {
        try
        {
            string file = Path.Combine(GetDirectory(settingsDirectory), FileName);
            if (!File.Exists(file)) return null;
            FileInfo info = new FileInfo(file);
            if (info.Length is <= 0 or > MaxPreferenceBytes ||
                (info.Attributes & FileAttributes.ReparsePoint) != 0)
                return null;
            string value = File.ReadAllText(file, System.Text.Encoding.UTF8);
            return StudioStartupProject.Resolve([], null, value);
        }
        catch (Exception ex) when (ex is IOException or ArgumentException
            or UnauthorizedAccessException or NotSupportedException
            or System.Security.SecurityException)
        {
            return null;
        }
    }

    /// <summary>Returns false on preference write failure; never changes the loaded project.</summary>
    public static bool TryRememberValidated(string projectPath, string? settingsDirectory = null)
    {
        string? temp = null;
        try
        {
            string full = StudioStartupProject.Normalize(projectPath);
            if (!File.Exists(full)) return false;
            string dir = GetDirectory(settingsDirectory);
            Directory.CreateDirectory(dir);
            if ((File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0)
                return false;
            string target = Path.Combine(dir, FileName);
            if (File.Exists(target) &&
                (File.GetAttributes(target) & FileAttributes.ReparsePoint) != 0)
                return false;
            temp = Path.Combine(dir, ".last-project-" + Guid.NewGuid().ToString("N") + ".tmp");
            using (FileStream stream = new FileStream(temp, FileMode.CreateNew,
                       FileAccess.Write, FileShare.None))
            {
                byte[] data = System.Text.Encoding.UTF8.GetBytes(full);
                if (data.Length > MaxPreferenceBytes) return false;
                stream.Write(data);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temp, target, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException
            or UnauthorizedAccessException or NotSupportedException
            or System.Security.SecurityException)
        {
            return false;
        }
        finally
        {
            if (temp is not null)
            {
                try { if (File.Exists(temp)) File.Delete(temp); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }

    private static string GetDirectory(string? supplied)
    {
        if (supplied is not null) return Path.GetFullPath(supplied);
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(local))
            throw new IOException("User-local preference directory is unavailable.");
        return Path.Combine(local, "CircuitWeaveStudio");
    }
}
