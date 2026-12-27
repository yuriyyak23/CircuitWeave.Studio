using System.Text.Json;
using System.Globalization;
using System.Text;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>Untrusted installation-report declarations; never an approval or executable pin.</summary>
public sealed record InstalledToolDeclaration(string Id, string Kind, string Status, string Version,
    string DeclaredPath, string DeclaredExecutable, string Requirements,
    string ArchiveSha256 = "", string ExecutableSha256 = "", string PackageId = "");

public static class InstallationReportReader
{
    public const int MaximumBytes = 1024 * 1024;
    /// <summary>Conventional suite layout hint only; performs no I/O and grants no trust.</summary>
    public static string? SuiteLibraryCandidate(string executable)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(executable) || executable.StartsWith(@"\\", StringComparison.Ordinal) ||
                executable.StartsWith("//", StringComparison.Ordinal) || !Path.IsPathFullyQualified(executable) ||
                !string.Equals(Path.GetFullPath(executable), executable, StringComparison.OrdinalIgnoreCase) ||
                !(Path.GetFileName(executable).Equals("yosys.exe", StringComparison.OrdinalIgnoreCase) ||
                  Path.GetFileName(executable).Equals("gtkwave.exe", StringComparison.OrdinalIgnoreCase))) return null;
            string? bin = Path.GetDirectoryName(executable);
            if (bin is null || !string.Equals(Path.GetFileName(bin), "bin", StringComparison.OrdinalIgnoreCase)) return null;
            string? suite = Path.GetDirectoryName(bin);
            return suite is null ? null : Path.Combine(suite, "lib");
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException) { return null; }
    }
    /// <summary>Returns a naming convention candidate only; no filesystem access or trust is implied.</summary>
    public static string? SuiteGtkWaveCandidate(InstalledToolDeclaration entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        try
        {
            if (entry.Id != "oss-cad-suite" ||
                !string.Equals(Path.GetFileName(entry.DeclaredExecutable), "yosys.exe", StringComparison.OrdinalIgnoreCase) ||
                !Path.IsPathFullyQualified(entry.DeclaredExecutable)) return null;
            string? directory = Path.GetDirectoryName(entry.DeclaredExecutable);
            return directory is null ? null : Path.Combine(directory, "gtkwave.exe");
        }
        catch (ArgumentException) { return null; }
    }

    public static async Task<IReadOnlyList<InstalledToolDeclaration>> ReadAsync(string reportPath, CancellationToken token = default)
    {
        string path = SafeToolPaths.RequireCanonicalAbsolute(reportPath);
        if (OperatingSystem.IsWindows() && new DriveInfo(Path.GetPathRoot(path)!).DriveType == DriveType.Network)
            throw new IOException("Network drives are not supported.");
        SafeToolPaths.CheckComponentsNoLinks(path, directory: false);
        await using FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (stream.Length is < 1 or > MaximumBytes) throw new InvalidDataException("Installation report exceeds the allowed size.");
        long expectedLength = stream.Length;
        byte[] bytes = new byte[checked((int)expectedLength)];
        await stream.ReadExactlyAsync(bytes, token);
        if (stream.Length != expectedLength || stream.ReadByte() != -1)
            throw new InvalidDataException("Installation report changed during reading.");
        using JsonDocument json = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 16 });
        if (json.RootElement.ValueKind != JsonValueKind.Object ||
            json.RootElement.EnumerateObject().Count(x => x.NameEquals("entries")) != 1 ||
            !json.RootElement.TryGetProperty("entries", out JsonElement entries) || entries.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Installation report entries are missing.");
        List<InstalledToolDeclaration> result = new List<InstalledToolDeclaration>();
        HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (JsonProperty entry in entries.EnumerateObject())
        {
            token.ThrowIfCancellationRequested();
            if (result.Count >= 128 || entry.Name.Length is < 1 or > 128 || ContainsUnsafeDisplayCharacters(entry.Name) || !names.Add(entry.Name) || entry.Value.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("Invalid or duplicate installation entry.");
            HashSet<string> fields = new HashSet<string>(StringComparer.Ordinal);
            foreach (JsonProperty field in entry.Value.EnumerateObject())
                if (!fields.Add(field.Name)) throw new InvalidDataException("Duplicate installation entry field.");
            string Get(string key)
            {
                if (!entry.Value.TryGetProperty(key, out JsonElement element)) return "";
                if (element.ValueKind != JsonValueKind.String || element.GetString() is not { Length: <= 4096 } value || ContainsUnsafeDisplayCharacters(value))
                    throw new InvalidDataException("Invalid installation report field: " + key);
                return value;
            }
            string requirements = "";
            if (entry.Value.TryGetProperty("directRequirements", out JsonElement requirementsElement))
            {
                if (requirementsElement.ValueKind != JsonValueKind.Array || requirementsElement.GetArrayLength() > 64)
                    throw new InvalidDataException("Invalid requirements list.");
                List<string> values = new List<string>();
                foreach (JsonElement item in requirementsElement.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.String || item.GetString() is not { Length: <= 256 } value || ContainsUnsafeDisplayCharacters(value))
                        throw new InvalidDataException("Invalid requirement.");
                    values.Add(value);
                }
                requirements = string.Join(", ", values);
            }
            string archiveSha256 = Get("sha256");
            string executableSha256 = Get("executableSha256");
            static bool IsSha256(string value) => value.Length is 0 or 64 && value.All(Uri.IsHexDigit);
            if (!IsSha256(archiveSha256) || !IsSha256(executableSha256))
                throw new InvalidDataException("Invalid installation report digest.");
            result.Add(new(entry.Name, Get("kind"), Get("status"), Get("version"), Get("path"),
                Get("executable") is { Length: > 0 } exe ? exe : Get("python"), requirements,
                archiveSha256, executableSha256, Get("packageId")));
        }
        return result.AsReadOnly();
    }

    private static bool ContainsUnsafeDisplayCharacters(string value)
    {
        foreach (Rune rune in value.EnumerateRunes())
        {
            UnicodeCategory category = Rune.GetUnicodeCategory(rune);
            if (category is UnicodeCategory.Control or UnicodeCategory.Format or
                UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)
                return true;
        }
        return false;
    }
}
