using System.Security.Cryptography;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace CircuitWeave.Studio.BindingsExplorer;

/// <summary>Declared values only; no dependency resolution or qualification is implied.</summary>
public sealed record IpBindingExampleObservation(string Path, string Sha256, string SemanticId,
    string Provider, string Version, string Top, string License, string Target, string? SourceDigest,
    int PortCount, int? LatencyCycles, int? InitiationInterval, IReadOnlyList<string> Dependencies)
{
    /// <summary>Bounded raw source JSON for the first 100 typed declarations; never qualification.</summary>
    public IReadOnlyList<string> PortDeclarations { get; init; } = Array.Empty<string>();
    /// <summary>Bounded typed declarations; interface/protocol labels remain producer claims.</summary>
    public IReadOnlyList<IpBindingPortDeclaration> Ports { get; init; } = Array.Empty<IpBindingPortDeclaration>();
}

public sealed record IpBindingPortDeclaration(string Name, string Direction, int Width, bool Signed,
    string? Interface, string? Protocol);

/// <summary>Conservative read-only projection of CircuitWeave's ip-binding.v0.1 example shape.</summary>
public sealed class IpBindingExampleInspection
{
    private const int Limit = 1024 * 1024;
    private static readonly HashSet<string> RootFields = new(StringComparer.Ordinal)
        { "semanticId", "provider", "version", "top", "license", "ports", "timing", "target", "sourceDigest", "dependencies" };

    public async Task<IpBindingExampleObservation> LoadAsync(string path, CancellationToken token = default)
    {
        byte[] bytes = await ReadLocalBytesAsync(path, token);
        using JsonDocument json = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 16 });
        JsonElement root = json.RootElement;
        RequireObject(root, RootFields);
        string Field(string name, bool required = true)
        {
            if (!root.TryGetProperty(name, out JsonElement v))
            { if (!required) return ""; throw new InvalidDataException("Missing field: " + name); }
            return Text(v, name);
        }
        if (!root.TryGetProperty("ports", out JsonElement ports) || ports.ValueKind != JsonValueKind.Array || ports.GetArrayLength() > 4096)
            throw new InvalidDataException("Invalid ports array.");
        if (!root.TryGetProperty("timing", out JsonElement timing)) throw new InvalidDataException("Missing timing.");
        RequireObject(timing, new HashSet<string>(StringComparer.Ordinal) { "latencyCycles", "initiationInterval" });
        int? Number(string name)
        {
            if (!timing.TryGetProperty(name, out JsonElement v) || v.ValueKind == JsonValueKind.Null) return null;
            if (v.ValueKind != JsonValueKind.Number || !v.TryGetInt32(out int n) || n < 0)
                throw new InvalidDataException("Invalid timing value: " + name);
            return n;
        }
        List<string> dependencies = new List<string>();
        if (root.TryGetProperty("dependencies", out JsonElement deps))
        {
            if (deps.ValueKind != JsonValueKind.Array || deps.GetArrayLength() > 512) throw new InvalidDataException("Invalid dependencies.");
            foreach (JsonElement item in deps.EnumerateArray()) dependencies.Add(Text(item, "dependency"));
        }
        List<string> portDeclarations = new List<string>();
        List<IpBindingPortDeclaration> typedPorts = new List<IpBindingPortDeclaration>();
        HashSet<string> portNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (JsonElement port in ports.EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            RequireObject(port, new HashSet<string>(StringComparer.Ordinal)
                { "name", "direction", "width", "signed", "interface", "protocol" });
            if (!port.TryGetProperty("name", out JsonElement nameValue) || nameValue.ValueKind != JsonValueKind.String)
                throw new InvalidDataException("Port name is required.");
            string name = nameValue.GetString()!;
            if (!System.Text.RegularExpressions.Regex.IsMatch(name, "\\A[A-Za-z_][A-Za-z0-9_$]{0,127}\\z",
                    System.Text.RegularExpressions.RegexOptions.CultureInvariant) || !portNames.Add(name))
                throw new InvalidDataException("Port name is invalid or duplicated.");
            if (!port.TryGetProperty("direction", out JsonElement directionValue) || directionValue.ValueKind != JsonValueKind.String ||
                directionValue.GetString() is not ("input" or "output" or "inout"))
                throw new InvalidDataException("Port direction must be input, output or inout.");
            if (!port.TryGetProperty("width", out JsonElement widthValue) || widthValue.ValueKind != JsonValueKind.Number ||
                !widthValue.TryGetInt32(out int width) || width is < 1 or > 65536)
                throw new InvalidDataException("Port width must be in 1..65536.");
            bool signed = false;
            if (port.TryGetProperty("signed", out JsonElement signedValue))
            {
                if (signedValue.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                    throw new InvalidDataException("Port signed must be boolean.");
                signed = signedValue.GetBoolean();
            }
            string? OptionalLabel(string field)
            {
                if (!port.TryGetProperty(field, out JsonElement value)) return null;
                if (value.ValueKind != JsonValueKind.String || value.GetString() is not { Length: > 0 and <= 128 } label ||
                    !System.Text.RegularExpressions.Regex.IsMatch(label, "\\A[A-Za-z0-9_.:/+-]+\\z",
                        System.Text.RegularExpressions.RegexOptions.CultureInvariant))
                    throw new InvalidDataException("Invalid port " + field + ".");
                return label;
            }
            IpBindingPortDeclaration typed = new IpBindingPortDeclaration(name, directionValue.GetString()!, width, signed,
                OptionalLabel("interface"), OptionalLabel("protocol"));
            string raw = port.GetRawText();
            if (UnsafeDisplayText(raw)) throw new InvalidDataException("Unsafe display character in port declaration.");
            if (typedPorts.Count < 100)
            {
                typedPorts.Add(typed);
                portDeclarations.Add(raw.Length > 1024 ? raw[..1024] + "…" : raw);
            }
        }
        string digest = Convert.ToHexString(SHA256.HashData(bytes));
        IpBindingExampleObservation result = new IpBindingExampleObservation(path, digest, Field("semanticId"), Field("provider"),
            Field("version"), Field("top"), Field("license"), Field("target"), Field("sourceDigest", false),
            ports.GetArrayLength(), Number("latencyCycles"), Number("initiationInterval"), dependencies.AsReadOnly())
            { PortDeclarations = portDeclarations.AsReadOnly(), Ports = typedPorts.AsReadOnly() };
        if (!await IsCurrentAsync(result, token)) throw new InvalidDataException("STALE: IP binding changed while reading.");
        return result;
    }

    public async Task<bool> IsCurrentAsync(IpBindingExampleObservation observation, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(observation);
        string? digest = observation.Sha256;
        if (digest is not { Length: 64 } || !digest.All(Uri.IsHexDigit)) return false;
        byte[] expected;
        try { expected = Convert.FromHexString(digest); }
        catch (FormatException) { return false; }
        byte[] bytes = await ReadLocalBytesAsync(observation.Path, token);
        return CryptographicOperations.FixedTimeEquals(SHA256.HashData(bytes), expected);
    }

    private static void RequireObject(JsonElement value, HashSet<string> allowed)
    {
        if (value.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Expected JSON object.");
        HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonProperty property in value.EnumerateObject())
            if (!allowed.Contains(property.Name) || !seen.Add(property.Name))
                throw new InvalidDataException("Unknown or duplicate property: " + property.Name);
    }
    private static string Text(JsonElement value, string name)
    {
        if (value.ValueKind != JsonValueKind.String) throw new InvalidDataException("Expected text: " + name);
        string text = value.GetString()!;
        if (text.Length is < 1 or > 512 || text.Any(char.IsControl) || UnsafeDisplayText(text))
            throw new InvalidDataException("Invalid text: " + name);
        return text;
    }
    internal static async Task<byte[]> ReadLocalBytesAsync(string path, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) ||
            (OperatingSystem.IsWindows() && path.StartsWith(@"\\", StringComparison.Ordinal)))
            throw new ArgumentException("Choose an absolute local file.");
        string full = Path.GetFullPath(path);
        if (!string.Equals(path, full, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            throw new ArgumentException("Path must be canonical.");
        string root = Path.GetPathRoot(full)!;
        if (OperatingSystem.IsWindows() && full.AsSpan(root.Length).Contains(':'))
            throw new ArgumentException("Alternate data streams are not supported.");
        if (OperatingSystem.IsWindows() && new DriveInfo(root).DriveType == DriveType.Network)
            throw new IOException("Network paths are not supported.");
        if (OperatingSystem.IsWindows())
            return WindowsNoFollowFileReader.Read(full, Limit, token);
        string current = root;
        foreach (string part in full[root.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, part);
            if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0) throw new IOException("Links and junctions are rejected.");
        }
        await using FileStream file = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.Read, 65536,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (file.Length is < 1 or > Limit) throw new InvalidDataException("Selected file must be 1 byte to 1 MiB.");
        byte[] bytes = new byte[(int)file.Length];
        await file.ReadExactlyAsync(bytes, token);
        if (file.ReadByte() != -1) throw new InvalidDataException("File changed while reading.");
        return bytes;
    }

    internal static bool UnsafeDisplayText(string text) => text.EnumerateRunes().Any(rune =>
        (Rune.GetUnicodeCategory(rune) is UnicodeCategory.Control or UnicodeCategory.Format or
            UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator) &&
        rune.Value is not ('\r' or '\n' or '\t'));
}
