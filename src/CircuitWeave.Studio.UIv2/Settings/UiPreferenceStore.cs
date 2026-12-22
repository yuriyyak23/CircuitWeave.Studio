using System.Security;
using System.Text.Json;
using CircuitWeave.Studio.UIv2.DesignSystem;
using CircuitWeave.Studio.UIv2.Localization;

namespace CircuitWeave.Studio.UIv2.Settings;

public enum UiThemeChoice { System, Light, Dark }
public enum UiCSharpHlsModePreference { LegacyStrict, Prototype, Engineering, Qualification, Invalid }
public enum UiEvidenceProfile { Standard, ExtendedLocal }

public sealed record QualificationProviderReferences(string? LocalAuthority = null,
    string? IndependentProvider = null, string? Transport = null, string? CredentialStore = null,
    string? TrustRoots = null, string? DeploymentManifest = null, string? Observer = null)
{
    public const int MaximumIdentifierLength = 128;

    internal bool IsValid() =>
        new[] { LocalAuthority, IndependentProvider, Transport, CredentialStore, TrustRoots, DeploymentManifest, Observer }
            .All(value => value is null || value.Length is > 0 and <= MaximumIdentifierLength &&
                value.All(character => char.IsAsciiLetterOrDigit(character) || character is '.' or '_' or '-'));
}

public sealed record UiQualificationTrustPreferences(UiEvidenceProfile DefaultProfile)
{
    public const int Version = 2;
    public const string RequirementsVersion = "1";
    public QualificationProviderReferences? References { get; init; }
    public static UiQualificationTrustPreferences Default { get; } = new(UiEvidenceProfile.Standard);

    internal bool IsCompatible(UiCSharpHlsModePreference mode) =>
        Enum.IsDefined(DefaultProfile) && (References is null || References.IsValid()) &&
        (DefaultProfile == UiEvidenceProfile.Standard ||
            mode is UiCSharpHlsModePreference.Prototype or UiCSharpHlsModePreference.Engineering
                or UiCSharpHlsModePreference.Qualification);
}

/// <summary>Only UI preferences and untrusted path hints. No tool pins or approval.</summary>
public sealed record UiUserPreferences(
    UiLanguage Language, UiThemeChoice Theme, VisualDensity Density, bool ReducedMotion,
    string? ProfilePath = null, string? ReportPath = null, string? InstallRoot = null)
{
    public IReadOnlyList<string> Recent { get; init; } = [];
    public UiCSharpHlsModePreference CSharpHlsRequestedMode { get; init; } = UiCSharpHlsModePreference.LegacyStrict;
    public UiQualificationTrustPreferences QualificationTrust { get; init; } = UiQualificationTrustPreferences.Default;
    internal bool UnsupportedPreferenceVersion { get; init; }
    public static UiUserPreferences Default { get; } =
        new(UiLanguage.English, UiThemeChoice.System, VisualDensity.Balanced, true);
}

/// <summary>
/// One bounded, versioned user-local document. Never called from Render.
/// A rejected read returns safe defaults; a failed write leaves the old file alone.
/// </summary>
public static class UiPreferenceStore
{
    public const int MaxRecent = 6;
    public const int MaxBytes = 16 * 1024;
    private sealed record Payload(int Version, string Language, string Theme, string Density,
        bool ReducedMotion, string? ProfilePath, string? ReportPath, string? InstallRoot,
        string[]? Recent, string? CSharpHlsRequestedMode = null, QualificationPayload? QualificationTrust = null);

    private sealed record QualificationPayload(int Version, string DefaultProfile, string RequirementsVersion,
        QualificationProviderReferences? References = null);

    public static string LocalPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "CircuitWeaveStudio", "uiv2-preferences.v1.json");

    public static UiUserPreferences Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return UiUserPreferences.Default with
            { CSharpHlsRequestedMode = UiCSharpHlsModePreference.Invalid };
        if (json.Length > MaxBytes) return UiUserPreferences.Default with
            { CSharpHlsRequestedMode = UiCSharpHlsModePreference.Invalid };
        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return RefusedPreference();
            var versions = root.EnumerateObject()
                .Where(property => property.Name.Equals(nameof(Payload.Version), StringComparison.OrdinalIgnoreCase))
                .ToArray();
            if (versions.Length != 1 || versions[0].Name != nameof(Payload.Version) ||
                versions[0].Value.ValueKind != JsonValueKind.Number ||
                !versions[0].Value.TryGetInt32(out int savedVersion) || savedVersion is not (1 or 2 or 3))
                return RefusedPreference() with { UnsupportedPreferenceVersion = true };
            UiQualificationTrustPreferences? qualification = ParseQualificationTrust(root, savedVersion);
            if (qualification is null)
                return RefusedPreference() with { UnsupportedPreferenceVersion = true };
            Payload? p = document.RootElement.Deserialize<Payload>();
            if (p is null || p.Version is not (1 or 2 or 3) ||
                !Enum.TryParse(p.Language, false, out UiLanguage language) ||
                !Enum.IsDefined(language) ||
                !Enum.TryParse(p.Theme, false, out UiThemeChoice theme) ||
                !Enum.IsDefined(theme) ||
                !Enum.TryParse(p.Density, false, out VisualDensity density) ||
                !Enum.IsDefined(density) ||
                p.Recent is null || p.Recent.Length > MaxRecent ||
                !ValidHint(p.ProfilePath, "external-tools.local.json") ||
                !ValidHint(p.ReportPath, "installation-report.json") ||
                !ValidHint(p.InstallRoot, null) ||
                p.Recent.Any(r => string.IsNullOrWhiteSpace(r) || !ValidHint(r, "studio.project.json")))
                return UiUserPreferences.Default with
                    { CSharpHlsRequestedMode = UiCSharpHlsModePreference.Invalid };
            UiCSharpHlsModePreference requestedMode = ParseRequestedMode(
                root, p.Version, p.CSharpHlsRequestedMode);
            if (!qualification.IsCompatible(requestedMode))
                return RefusedPreference() with { UnsupportedPreferenceVersion = true };
            return new UiUserPreferences(language, theme, density, p.ReducedMotion,
                p.ProfilePath, p.ReportPath, p.InstallRoot)
            {
                CSharpHlsRequestedMode = requestedMode,
                QualificationTrust = qualification,
                Recent = p.Recent.Distinct(StringComparer.OrdinalIgnoreCase).Take(MaxRecent).ToArray()
            };
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or ArgumentException)
        { return UiUserPreferences.Default with { CSharpHlsRequestedMode = UiCSharpHlsModePreference.Invalid }; }
    }

    private static UiQualificationTrustPreferences? ParseQualificationTrust(JsonElement root, int version)
    {
        const string name = nameof(Payload.QualificationTrust);
        JsonProperty[] entries = root.EnumerateObject()
            .Where(item => item.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (version < 3)
            return entries.Length == 0 ? UiQualificationTrustPreferences.Default : null;
        if (entries.Length != 1 || entries[0].Name != name || entries[0].Value.ValueKind != JsonValueKind.Object)
            return null;
        JsonElement section = entries[0].Value;
        if (!section.TryGetProperty(nameof(QualificationPayload.Version), out JsonElement schema) ||
            schema.ValueKind != JsonValueKind.Number || !schema.TryGetInt32(out int schemaVersion) ||
            schemaVersion is not (1 or UiQualificationTrustPreferences.Version))
            return null;
        HashSet<string> expected = [nameof(QualificationPayload.Version), nameof(QualificationPayload.DefaultProfile),
            nameof(QualificationPayload.RequirementsVersion)];
        if (schemaVersion == UiQualificationTrustPreferences.Version)
            expected.Add(nameof(QualificationPayload.References));
        foreach (JsonProperty property in entries[0].Value.EnumerateObject())
            if (!expected.Remove(property.Name)) return null;
        if (expected.Count != 0) return null;
        if (schemaVersion == UiQualificationTrustPreferences.Version &&
            !ValidReferenceFields(section.GetProperty(nameof(QualificationPayload.References))))
            return null;
        QualificationPayload? value;
        try { value = section.Deserialize<QualificationPayload>(); }
        catch (JsonException) { return null; }
        if (value is null || value.RequirementsVersion != UiQualificationTrustPreferences.RequirementsVersion)
            return null;
        return value.DefaultProfile switch
        {
            "Standard" => new(UiEvidenceProfile.Standard) { References = value.References },
            "ExtendedLocal" => new(UiEvidenceProfile.ExtendedLocal) { References = value.References },
            _ => null
        };
    }

    private static bool ValidReferenceFields(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Null) return true;
        if (element.ValueKind != JsonValueKind.Object) return false;
        HashSet<string> fields = [nameof(QualificationProviderReferences.LocalAuthority),
            nameof(QualificationProviderReferences.IndependentProvider), nameof(QualificationProviderReferences.Transport),
            nameof(QualificationProviderReferences.CredentialStore), nameof(QualificationProviderReferences.TrustRoots),
            nameof(QualificationProviderReferences.DeploymentManifest), nameof(QualificationProviderReferences.Observer)];
        foreach (JsonProperty property in element.EnumerateObject())
            if (!fields.Remove(property.Name) || property.Value.ValueKind is not (JsonValueKind.String or JsonValueKind.Null))
                return false;
        return fields.Count == 0;
    }

    // Only the canonical property and values can express a requested route.
    // In v1, omission (not explicit null, an alias or a duplicate) is legacy intent.
    private static UiCSharpHlsModePreference ParseRequestedMode(
        JsonElement root, int version, string? value)
    {
        const string modeName = nameof(Payload.CSharpHlsRequestedMode);
        const string versionName = nameof(Payload.Version);
        bool hasMode = false;
        bool hasVersion = false;
        foreach (JsonProperty property in root.EnumerateObject())
        {
            if (property.Name.Equals(versionName, StringComparison.OrdinalIgnoreCase))
            {
                if (hasVersion || property.Name != versionName)
                    return UiCSharpHlsModePreference.Invalid;
                hasVersion = true;
            }
            if (!property.Name.Equals(modeName, StringComparison.OrdinalIgnoreCase))
                continue;
            if (hasMode || property.Name != modeName)
                return UiCSharpHlsModePreference.Invalid;
            hasMode = true;
        }

        if (version == 1)
            return hasMode ? UiCSharpHlsModePreference.Invalid : UiCSharpHlsModePreference.LegacyStrict;

        return value switch
        {
            "LegacyStrict" => UiCSharpHlsModePreference.LegacyStrict,
            "Prototype" => UiCSharpHlsModePreference.Prototype,
            "Engineering" => UiCSharpHlsModePreference.Engineering,
            "Qualification" => UiCSharpHlsModePreference.Qualification,
            // Includes the persisted "Invalid" diagnostic marker, missing and null.
            _ => UiCSharpHlsModePreference.Invalid
        };
    }

    internal static UiUserPreferences? StagePickedPath(
        UiUserPreferences draft, string kind, string? path, bool isCurrent)
    {
        if (!isCurrent || path is null) return null;
        return kind switch
        {
            "profile" when ValidHint(path, "external-tools.local.json") => draft with { ProfilePath = path },
            "report" when ValidHint(path, "installation-report.json") => draft with { ReportPath = path },
            "root" when ValidHint(path, null) => draft with { InstallRoot = path },
            _ => null
        };
    }

    /// <summary>
    /// A Tool Center profile selection is committed immediately. Preserve that
    /// confirmed hint if an older Settings draft remains open, without replacing
    /// any other staged UI choices.
    /// </summary>
    internal static UiUserPreferences ReconcileProfileSelection(
        UiUserPreferences setupDraft, UiUserPreferences currentPreferences) =>
        setupDraft with { ProfilePath = currentPreferences.ProfilePath };

    private static bool ValidHint(string? path, string? fileName) =>
        path is null || (path.Length is > 0 and <= 4096 &&
            Path.IsPathFullyQualified(path) &&
            (fileName is null || Path.GetFileName(path).Equals(fileName, StringComparison.OrdinalIgnoreCase)));

    internal static bool NoLinksInExistingComponents(string path)
    {
        string full = Path.GetFullPath(path);
        string? root = Path.GetPathRoot(full);
        if (string.IsNullOrEmpty(root)) return false;
        string current = root;
        foreach (string part in full[root.Length..].Split(Path.DirectorySeparatorChar,
            StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, part);
            if (!TryGetReparsePoint(current, out bool isReparsePoint) || isReparsePoint)
                return false;
        }
        return true;
    }

    private static bool TryGetReparsePoint(string path, out bool isReparsePoint)
    {
        try
        {
            isReparsePoint = (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
            return true;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            // ResolveLinkTarget(false) inspects the link itself and returns it even when
            // its target is absent; File.Exists/Directory.Exists do not provide that fact.
            try
            {
                isReparsePoint = new FileInfo(path).ResolveLinkTarget(returnFinalTarget: false) is not null ||
                    new DirectoryInfo(path).ResolveLinkTarget(returnFinalTarget: false) is not null;
                return true;
            }
            catch (Exception linkEx) when (linkEx is FileNotFoundException or DirectoryNotFoundException)
            {
                isReparsePoint = false;
                return true;
            }
            catch (Exception linkEx) when (linkEx is IOException or UnauthorizedAccessException or
                ArgumentException or NotSupportedException)
            {
                isReparsePoint = false;
                return false;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
            ArgumentException or NotSupportedException)
        {
            isReparsePoint = false;
            return false;
        }
    }

    public static UiUserPreferences Load(string? file = null)
    {
        try
        {
            string path = file ?? LocalPath;
            if (!Path.IsPathFullyQualified(path)) return RefusedPreference();
            if (!NoLinksInExistingComponents(path)) return RefusedPreference();
            if (!File.Exists(path)) return UiUserPreferences.Default;
            using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length is <= 0 or > MaxBytes) return RefusedPreference();
            byte[] bytes = new byte[(int)stream.Length];
            stream.ReadExactly(bytes);
            if (stream.ReadByte() != -1) return RefusedPreference();
            return Parse(System.Text.Encoding.UTF8.GetString(bytes));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException
            or ArgumentException or NotSupportedException)
        { return RefusedPreference(); }
    }

    private static UiUserPreferences RefusedPreference() => UiUserPreferences.Default with
        { CSharpHlsRequestedMode = UiCSharpHlsModePreference.Invalid };

    public static UiUserPreferences RememberAccepted(UiUserPreferences current, string path)
    {
        if (!ValidHint(path, "studio.project.json")) return current;
        return current with
        {
            Recent = new[] { path }.Concat(current.Recent)
                .Distinct(StringComparer.OrdinalIgnoreCase).Take(MaxRecent).ToArray()
        };
    }

    public static bool TrySave(UiUserPreferences value, out string reason, string? file = null)
    {
        string? temporary = null;
        try
        {
            if (value is null) throw new InvalidDataException("Missing local settings.");
            if (value.UnsupportedPreferenceVersion || value.QualificationTrust is null ||
                !value.QualificationTrust.IsCompatible(value.CSharpHlsRequestedMode))
            {
                reason = "Incompatible qualification settings";
                return false;
            }
            string[] recent = value.Recent?.ToArray() ??
                throw new InvalidDataException("Missing Recent list.");
            if (!Enum.IsDefined(value.Language) || !Enum.IsDefined(value.Theme) ||
                !Enum.IsDefined(value.Density) ||
                !Enum.IsDefined(value.CSharpHlsRequestedMode) ||
                recent.Length > MaxRecent ||
                !ValidHint(value.ProfilePath, "external-tools.local.json") ||
                !ValidHint(value.ReportPath, "installation-report.json") ||
                !ValidHint(value.InstallRoot, null) ||
                recent.Any(p => string.IsNullOrWhiteSpace(p) || !ValidHint(p, "studio.project.json")))
                throw new InvalidDataException("Invalid local preference path hint.");
            string path = file ?? LocalPath;
            string directory = Path.GetDirectoryName(path) ?? throw new InvalidDataException();
            if (!NoLinksInExistingComponents(directory)) throw new InvalidDataException();
            Directory.CreateDirectory(directory);
            if (!NoLinksInExistingComponents(path)) throw new InvalidDataException();
            if (File.Exists(path) && Load(path).UnsupportedPreferenceVersion)
            {
                reason = "Unsupported local preference version";
                return false;
            }
            byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(new Payload(3,
                value.Language.ToString(), value.Theme.ToString(), value.Density.ToString(),
                value.ReducedMotion, value.ProfilePath, value.ReportPath, value.InstallRoot,
                recent, value.CSharpHlsRequestedMode.ToString(),
                new QualificationPayload(UiQualificationTrustPreferences.Version,
                    value.QualificationTrust.DefaultProfile.ToString(), UiQualificationTrustPreferences.RequirementsVersion,
                    value.QualificationTrust.References)));
            if (bytes.Length > MaxBytes) throw new InvalidDataException();
            temporary = Path.Combine(directory, ".uiv2-" + Guid.NewGuid().ToString("N") + ".tmp");
            using (FileStream stream = new(temporary, FileMode.CreateNew, FileAccess.Write,
                FileShare.None, 4096, FileOptions.WriteThrough))
            {
                stream.Write(bytes);
                stream.Flush(true);
            }
            if (!NoLinksInExistingComponents(path)) throw new InvalidDataException();
            File.Move(temporary, path, overwrite: true);
            temporary = null;
            reason = "";
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException
            or ArgumentException or NotSupportedException or JsonException or InvalidDataException)
        {
            reason = ex is UnauthorizedAccessException or SecurityException ? "Access denied" :
                ex is InvalidDataException or JsonException ? "Invalid local settings" :
                "Local settings unavailable";
            return false;
        }
        finally
        {
            if (temporary is not null)
            {
                try { File.Delete(temporary); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        }
    }
}
