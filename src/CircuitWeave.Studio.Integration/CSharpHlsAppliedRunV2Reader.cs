using System.Collections.Immutable;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CircuitWeave.Studio.Integration;

public sealed record StudioAppliedRunV2Documents(
    ReadOnlyMemory<byte> Policy, ReadOnlyMemory<byte> Session, ReadOnlyMemory<byte> Execution,
    ReadOnlyMemory<byte> Result, ReadOnlyMemory<byte> Manifest, ReadOnlyMemory<byte> Commit);

public sealed record StudioAppliedRunV2DocumentPins(
    string Policy, string Session, string Execution, string Result, string Manifest, string Commit);

public sealed record StudioAppliedRunV2Selection(StudioCSharpHlsValidationMode Mode, string Profile,
    string RequirementsVersion, ImmutableArray<string> ProviderIds);

/// <summary>Values issued by the trusted host after verifying the live scope, inventory and receipt.
/// The caller also checks the outer workspace manifest and keeps the admission lease live through UI commit.</summary>
public sealed record StudioAppliedRunV2ExpectedContext(
    StudioAppliedRunV2DocumentPins Documents, Guid InvocationId, Guid AttemptId, Guid ClaimId,
    StudioAppliedRunV2Selection Requested, string RequestSha256, string SnapshotSha256,
    string SemanticProfile, string ProducerImageSha256, string ProducerSourceSnapshotSha256,
    string RuntimeInventorySha256, string CompilationSha256, string IsolationReceiptSha256, string DesignSetSha256,
    string WorkspaceManifestSha256, string? PredecessorManifestSha256,
    DateTimeOffset DeadlineUtc, string LedgerSha256, long Generation,
    string AuthorityScope, bool CommitConfirmed);

public enum StudioAppliedRunV2CheckOutcome { Passed, Failed, NotRun }
public enum StudioAppliedRunV2Evidence { Complete, Incomplete }
public enum StudioAppliedRunV2Qualification { NotRequested, NotRun }

public sealed record StudioAppliedRunV2Check(string Id, StudioAppliedRunV2CheckOutcome Outcome, string? ReasonCode);

public sealed record StudioAppliedRunV2(
    StudioAppliedRunV2ExpectedContext Binding, StudioAppliedRunV2Selection Applied,
    StudioAppliedRunV2Evidence Evidence, StudioAppliedRunV2Qualification Qualification,
    ImmutableArray<StudioAppliedRunV2Check> Checks)
{
    public StudioAppliedRunV2Selection Requested => Binding.Requested;
    public string Authority => "Local";
    public string Compilation => "CandidateOnly";
    public string Verification => "Passed";
    public string Publication => "Committed";
}

/// <summary>Reads an exact draft 1 bundle. A successful read does not grant publication or workspace admission.</summary>
internal static class CSharpHlsAppliedRunV2Reader
{
    private const int MaximumBytes = 65_536;
    private const int MaximumDepth = 16;
    private const int MaximumRows = 128;
    private static readonly ImmutableArray<string> LocalRequiredChecks =
        ["csharp-semantics", "cfg-ssa-bir", "types-widths", "effect-order", "alias",
         "scheduling", "allocation", "interfaces", "identity", "integrity", "reuse",
         "cancellation", "isolation", "freshness"];
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public static bool TryRead(StudioAppliedRunV2Documents documents, string admittedWorkspaceManifestSha256,
        StudioAppliedRunV2ExpectedContext expected,
        CancellationToken token, out StudioAppliedRunV2? appliedRun)
    {
        ArgumentNullException.ThrowIfNull(documents);
        ArgumentNullException.ThrowIfNull(expected);
        appliedRun = null;
        token.ThrowIfCancellationRequested();
        if (expected.Documents is not { } pins || expected.Requested is null || !expected.CommitConfirmed ||
            expected.AuthorityScope != "Local" || expected.DeadlineUtc <= DateTimeOffset.UtcNow ||
            !CSharpHlsRunPolicyCompatibility.IsLowerSha256(admittedWorkspaceManifestSha256) ||
            admittedWorkspaceManifestSha256 != expected.WorkspaceManifestSha256 ||
            expected.InvocationId == Guid.Empty || expected.AttemptId == Guid.Empty || expected.ClaimId == Guid.Empty)
            return false;

        ReadOnlyMemory<byte>[] supplied = [documents.Policy, documents.Session, documents.Execution,
            documents.Result, documents.Manifest, documents.Commit];
        string[] digests = [pins.Policy, pins.Session, pins.Execution, pins.Result, pins.Manifest, pins.Commit];
        if (supplied.Any(item => item.Length is < 2 or > MaximumBytes))
            return false;
        byte[][] owned = supplied.Select(item => item.ToArray()).ToArray();
        for (int i = 0; i < owned.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            if (Convert.ToHexStringLower(SHA256.HashData(owned[i])) != digests[i])
                return false;
        }

        try
        {
            using JsonDocument policyDocument = Parse(owned[0]);
            using JsonDocument sessionDocument = Parse(owned[1]);
            using JsonDocument executionDocument = Parse(owned[2]);
            using JsonDocument resultDocument = Parse(owned[3]);
            using JsonDocument manifestDocument = Parse(owned[4]);
            using JsonDocument commitDocument = Parse(owned[5]);

            JsonElement policy = policyDocument.RootElement;
            Fields(policy, "schema", "mode", "profile", "requirementsVersion", "providerIds",
                "requiredChecks", "declaredObservations");
            Schema(policy, "policy");
            StudioAppliedRunV2Selection resolved = Selection(policy);
            ImmutableArray<string> required = Identifiers(policy.GetProperty("requiredChecks"));
            ImmutableArray<string> observations = Identifiers(policy.GetProperty("declaredObservations"));
            // Match the admitted Local draft 1 policy before assessing the claimed outcome.
            Require(required.SequenceEqual(LocalRequiredChecks) &&
                (resolved.Profile != "Standard" || observations.IsEmpty));
            Require(resolved.ProviderIds.IsEmpty && expected.Requested.ProviderIds.IsDefaultOrEmpty &&
                resolved.Mode == expected.Requested.Mode && resolved.Profile == expected.Requested.Profile &&
                resolved.RequirementsVersion == expected.Requested.RequirementsVersion);

            CheckSession(sessionDocument.RootElement, expected);
            ImmutableArray<StudioAppliedRunV2Check> checks = ReadExecution(executionDocument.RootElement, expected);
            StudioAppliedRunV2Evidence evidence = AssessChecks(checks, required, observations);
            StudioAppliedRunV2Qualification qualification = CheckResult(resultDocument.RootElement, pins, resolved, evidence);
            CheckManifest(manifestDocument.RootElement, expected);
            CheckCommit(commitDocument.RootElement, expected);

            token.ThrowIfCancellationRequested();
            if (expected.DeadlineUtc <= DateTimeOffset.UtcNow)
                return false;
            appliedRun = new(expected, resolved, evidence, qualification, checks);
            return true;
        }
        catch (Exception ex) when (ex is JsonException or DecoderFallbackException or InvalidDataException or InvalidOperationException)
        {
            return false;
        }
    }

    private static JsonDocument Parse(byte[] bytes)
    {
        // With the byte bound in place, validate UTF-8 before interpreting any JSON properties.
        Require(bytes[0] == (byte)'{' && bytes[^1] == (byte)'}');
        _ = StrictUtf8.GetCharCount(bytes);
        return JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = MaximumDepth });
    }

    private static void CheckSession(JsonElement session, StudioAppliedRunV2ExpectedContext expected)
    {
        Fields(session, "schema", "invocationId", "attemptId", "requestSha256", "snapshotSha256",
            "semanticProfile", "producerImageSha256", "producerSourceSnapshotSha256",
            "runtimeInventorySha256", "predecessorManifestSha256", "deadlineUtc", "policySha256", "requested");
        Schema(session, "session");
        Require(Text(session, "invocationId") == expected.InvocationId.ToString("N") &&
            Text(session, "attemptId") == expected.AttemptId.ToString("N") &&
            Text(session, "semanticProfile") == expected.SemanticProfile &&
            Text(session, "deadlineUtc") == expected.DeadlineUtc.UtcDateTime.ToString(
                "yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture) &&
            Pin(session, "requestSha256") == expected.RequestSha256 &&
            Pin(session, "snapshotSha256") == expected.SnapshotSha256 &&
            Pin(session, "producerImageSha256") == expected.ProducerImageSha256 &&
            Pin(session, "producerSourceSnapshotSha256") == expected.ProducerSourceSnapshotSha256 &&
            Pin(session, "runtimeInventorySha256") == expected.RuntimeInventorySha256 &&
            NullablePin(session, "predecessorManifestSha256") == expected.PredecessorManifestSha256 &&
            Pin(session, "policySha256") == expected.Documents.Policy);
        CheckSelection(session.GetProperty("requested"), expected.Requested);
    }

    private static ImmutableArray<StudioAppliedRunV2Check> ReadExecution(JsonElement execution,
        StudioAppliedRunV2ExpectedContext expected)
    {
        Fields(execution, "schema", "sessionSha256", "runtimeInventorySha256", "compilationSha256",
            "isolationReceiptSha256", "checks");
        Schema(execution, "execution");
        Require(Pin(execution, "sessionSha256") == expected.Documents.Session &&
            Pin(execution, "runtimeInventorySha256") == expected.RuntimeInventorySha256 &&
            Pin(execution, "compilationSha256") == expected.CompilationSha256 &&
            Pin(execution, "isolationReceiptSha256") == expected.IsolationReceiptSha256);
        JsonElement list = execution.GetProperty("checks");
        Require(list.ValueKind == JsonValueKind.Array && list.GetArrayLength() <= MaximumRows);
        ImmutableArray<StudioAppliedRunV2Check>.Builder checks =
            ImmutableArray.CreateBuilder<StudioAppliedRunV2Check>(list.GetArrayLength());
        HashSet<string> ids = new(StringComparer.Ordinal);
        foreach (JsonElement row in list.EnumerateArray())
        {
            Fields(row, "id", "outcome", "reasonCode");
            string id = Text(row, "id");
            StudioAppliedRunV2CheckOutcome outcome = Text(row, "outcome") switch
            {
                "Passed" => StudioAppliedRunV2CheckOutcome.Passed,
                "Failed" => StudioAppliedRunV2CheckOutcome.Failed,
                "NotRun" => StudioAppliedRunV2CheckOutcome.NotRun,
                _ => throw new InvalidDataException()
            };
            string? reason = row.GetProperty("reasonCode").ValueKind == JsonValueKind.Null
                ? null : Text(row, "reasonCode");
            Require(ids.Add(id) && (outcome == StudioAppliedRunV2CheckOutcome.Passed) == (reason is null));
            checks.Add(new(id, outcome, reason));
        }
        return checks.MoveToImmutable();
    }

    private static StudioAppliedRunV2Evidence AssessChecks(ImmutableArray<StudioAppliedRunV2Check> checks,
        ImmutableArray<string> required, ImmutableArray<string> observations)
    {
        Dictionary<string, StudioAppliedRunV2CheckOutcome> outcomes =
            checks.ToDictionary(check => check.Id, check => check.Outcome, StringComparer.Ordinal);
        HashSet<string> declared = new(required, StringComparer.Ordinal);
        declared.UnionWith(observations);
        Require(declared.SetEquals(outcomes.Keys) && required.All(id => outcomes[id] == StudioAppliedRunV2CheckOutcome.Passed));
        return observations.Any(id => outcomes[id] != StudioAppliedRunV2CheckOutcome.Passed)
            ? StudioAppliedRunV2Evidence.Incomplete : StudioAppliedRunV2Evidence.Complete;
    }

    private static StudioAppliedRunV2Qualification CheckResult(JsonElement result, StudioAppliedRunV2DocumentPins pins,
        StudioAppliedRunV2Selection resolved, StudioAppliedRunV2Evidence evidence)
    {
        Fields(result, "schema", "executionSha256", "applied", "authority", "compilation", "verification",
            "publication", "evidence", "qualification");
        Schema(result, "result");
        CheckSelection(result.GetProperty("applied"), resolved);
        Require(Pin(result, "executionSha256") == pins.Execution && Text(result, "authority") == "Local" &&
            Text(result, "compilation") == "CandidateOnly" && Text(result, "verification") == "Passed" &&
            Text(result, "publication") == "PendingCommit" && Text(result, "evidence") == evidence.ToString());
        var qualification = resolved.Mode == StudioCSharpHlsValidationMode.Qualification
            ? StudioAppliedRunV2Qualification.NotRun
            : StudioAppliedRunV2Qualification.NotRequested;
        Require(Text(result, "qualification") == qualification.ToString());
        return qualification;
    }

    private static void CheckManifest(JsonElement manifest, StudioAppliedRunV2ExpectedContext expected)
    {
        Fields(manifest, "schema", "sessionSha256", "policySha256", "executionSha256", "resultSha256",
            "runtimeInventorySha256", "designSetSha256");
        Schema(manifest, "manifest");
        StudioAppliedRunV2DocumentPins pins = expected.Documents;
        Require(Pin(manifest, "sessionSha256") == pins.Session && Pin(manifest, "policySha256") == pins.Policy &&
            Pin(manifest, "executionSha256") == pins.Execution && Pin(manifest, "resultSha256") == pins.Result &&
            Pin(manifest, "runtimeInventorySha256") == expected.RuntimeInventorySha256 &&
            Pin(manifest, "designSetSha256") == expected.DesignSetSha256);
    }

    private static void CheckCommit(JsonElement commit, StudioAppliedRunV2ExpectedContext expected)
    {
        Fields(commit, "schema", "attemptId", "claimId", "predecessorManifestSha256", "manifestSha256",
            "generation", "ledgerSha256");
        Schema(commit, "commit");
        Require(Text(commit, "attemptId") == expected.AttemptId.ToString("N") &&
            Text(commit, "claimId") == expected.ClaimId.ToString("N") &&
            NullablePin(commit, "predecessorManifestSha256") == expected.PredecessorManifestSha256 &&
            Pin(commit, "manifestSha256") == expected.Documents.Manifest && Pin(commit, "ledgerSha256") == expected.LedgerSha256 &&
            commit.GetProperty("generation").TryGetInt64(out long generation) && generation > 0 && generation == expected.Generation);
    }

    private static StudioAppliedRunV2Selection Selection(JsonElement value)
    {
        StudioCSharpHlsValidationMode mode = Text(value, "mode") switch
        {
            "Prototype" => StudioCSharpHlsValidationMode.Prototype,
            "Engineering" => StudioCSharpHlsValidationMode.Engineering,
            "Qualification" => StudioCSharpHlsValidationMode.Qualification,
            _ => throw new InvalidDataException()
        };
        string profile = Text(value, "profile");
        Require(profile is "Standard" or "ExtendedLocal");
        string version = Text(value, "requirementsVersion");
        Require(version == "1");
        return new(mode, profile, version, Identifiers(value.GetProperty("providerIds")));
    }

    private static void CheckSelection(JsonElement element, StudioAppliedRunV2Selection expected)
    {
        Fields(element, "mode", "profile", "requirementsVersion", "providerIds");
        StudioAppliedRunV2Selection selection = Selection(element);
        Require(selection.Mode == expected.Mode && selection.Profile == expected.Profile &&
            selection.RequirementsVersion == expected.RequirementsVersion &&
            selection.ProviderIds.SequenceEqual(expected.ProviderIds.IsDefault ? [] : expected.ProviderIds));
    }

    private static ImmutableArray<string> Identifiers(JsonElement list)
    {
        Require(list.ValueKind == JsonValueKind.Array && list.GetArrayLength() <= MaximumRows);
        ImmutableArray<string> values = list.EnumerateArray().Select(Text).ToImmutableArray();
        Require(values.Distinct(StringComparer.Ordinal).Count() == values.Length);
        return values;
    }

    private static void Fields(JsonElement element, params string[] fields)
    {
        Require(element.ValueKind == JsonValueKind.Object);
        HashSet<string> remaining = new(fields, StringComparer.Ordinal);
        foreach (JsonProperty property in element.EnumerateObject())
            Require(remaining.Remove(property.Name));
        Require(remaining.Count == 0);
    }

    private static void Schema(JsonElement element, string name) =>
        Require(Text(element, "schema") == $"circuitweave.csharp-hls-applied-run-{name}/v2");

    private static string Text(JsonElement element, string name) => Text(element.GetProperty(name));

    private static string Text(JsonElement element) =>
        element.ValueKind == JsonValueKind.String && element.GetString() is { Length: > 0 and <= 256 } value
            ? value : throw new InvalidDataException();

    private static string Pin(JsonElement element, string name)
    {
        string pin = Text(element, name);
        Require(CSharpHlsRunPolicyCompatibility.IsLowerSha256(pin));
        return pin;
    }

    private static string? NullablePin(JsonElement element, string name) =>
        element.GetProperty(name).ValueKind == JsonValueKind.Null ? null : Pin(element, name);

    private static void Require(bool condition)
    {
        if (!condition)
            throw new InvalidDataException("Invalid applied-run/v2 draft 1 bundle.");
    }
}
