using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CircuitWeave.Studio.Integration;

public sealed record StudioAppliedRunV2Capability(
    string Schema, string Status, bool WriterReady, bool Integrated, string Authority,
    StudioCSharpHlsValidationMode Mode, string Profile, string RequirementsVersion,
    Guid InvocationId, Guid AttemptId, Guid ClaimId, long Generation, string LedgerSha256,
    string WorkspaceManifestSha256, StudioAppliedRunV2DocumentPins Documents,
    string CoreRevision, string HardwareBridgeRevision, string StudioRevision,
    string Configuration, string[] Commands, DateTimeOffset IssuedUtc)
{
    public const string CapabilitySchema = "circuitweave.csharp-hls-applied-run-capability/v1";

    public static (StudioAppliedRunV2Capability Capability, byte[] Bytes, string Sha256) Create(
        StudioAppliedRunV2 applied, string coreRevision, string hardwareBridgeRevision,
        string studioRevision, string configuration, IReadOnlyList<string> commands,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(applied);
        if (applied.Authority != "Local" || applied.Publication != "Committed" ||
            !applied.Binding.CommitConfirmed || applied.Binding.Generation <= 0 ||
            applied.Binding.DeadlineUtc <= now || !Sha(applied.Binding.LedgerSha256) ||
            !Sha(applied.Binding.WorkspaceManifestSha256) ||
            !Sha(applied.Binding.Documents.Policy) || !Sha(applied.Binding.Documents.Session) ||
            !Sha(applied.Binding.Documents.Execution) || !Sha(applied.Binding.Documents.Result) ||
            !Sha(applied.Binding.Documents.Manifest) || !Sha(applied.Binding.Documents.Commit) ||
            !Text(coreRevision) || !Text(hardwareBridgeRevision) || !Text(studioRevision) ||
            !Text(configuration) || commands is null || commands.Count is < 1 or > 32 ||
            commands.Any(command => !Text(command)))
            throw new InvalidDataException("Applied-run evidence is insufficient for capability publication.");

        var capability = new StudioAppliedRunV2Capability(
            CapabilitySchema, "Integrated", true, true, applied.Authority,
            applied.Applied.Mode, applied.Applied.Profile, applied.Applied.RequirementsVersion,
            applied.Binding.InvocationId, applied.Binding.AttemptId, applied.Binding.ClaimId,
            applied.Binding.Generation, applied.Binding.LedgerSha256,
            applied.Binding.WorkspaceManifestSha256, applied.Binding.Documents,
            coreRevision, hardwareBridgeRevision, studioRevision, configuration,
            commands.ToArray(), now);
        var options = new JsonSerializerOptions(JsonSerializerOptions.Web);
        options.Converters.Add(new JsonStringEnumConverter());
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(capability, options);
        if (bytes.Length is < 2 or > 65_536)
            throw new InvalidDataException("Published capability exceeds its bound.");
        return (capability, bytes, Convert.ToHexStringLower(SHA256.HashData(bytes)));
    }

    private static bool Text(string? value) => value is { Length: > 0 and <= 256 } &&
        value == value.Trim() && !value.Any(char.IsControl);

    private static bool Sha(string? value) => value is { Length: 64 } &&
        value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
}
