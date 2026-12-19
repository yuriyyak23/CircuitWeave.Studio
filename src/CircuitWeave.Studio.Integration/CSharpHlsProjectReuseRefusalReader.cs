using System.Text.Json;

namespace CircuitWeave.Studio.Integration;

public sealed record CSharpHlsProjectReuseRefusal(string ReasonCode);

/// <summary>Reads Core reuse diagnostics only. A refusal cannot authorize publication.</summary>
public static class CSharpHlsProjectReuseRefusalReader
{
    public static CSharpHlsProjectReuseRefusal Read(ReadOnlyMemory<byte> bytes)
    {
        if (bytes.Length is < 1 or > 65536) throw new InvalidDataException("Invalid reuse response size.");
        using var doc = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 3, AllowDuplicateProperties = false });
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Invalid reuse response.");
        var fields = root.EnumerateObject().Select(p => p.Name).ToArray();
        string[] required = ["schema", "status", "code", "reasonCode", "hasFreshCscEvidence", "publication", "verification"];
        if (fields.Length != required.Length || !fields.ToHashSet(StringComparer.Ordinal).SetEquals(required) ||
            root.GetProperty("schema").GetString() != "circuitweave.project-reuse-refusal/v1" ||
            root.GetProperty("status").GetString() != "Refused" ||
            root.GetProperty("code").GetString() != "CWHLS3001" ||
            root.GetProperty("hasFreshCscEvidence").ValueKind != JsonValueKind.False ||
            root.GetProperty("publication").GetString() != "NotRun" ||
            root.GetProperty("verification").GetString() != "NotRun" ||
            root.GetProperty("reasonCode").GetString() is not { } reason ||
            reason is not ("Stale" or "Missing" or "Untrusted" or "Incompatible" or "FreshRunRequired" or "AuthorityUnavailable"))
            throw new InvalidDataException("Unsupported reuse refusal.");
        return new(reason);
    }
}
