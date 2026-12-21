using System.Text.Json;
using System.Text.Json.Nodes;
using CircuitWeave.Studio.Integration;

internal static class PolicyV3SyntheticSmoke
{
    public static void Run(Action<bool, string> check)
    {
        string request = new('a', 64), image = new('c', 64), source = new('d', 64);
        foreach (string mode in new[] { "Prototype", "Engineering", "Qualification" })
        {
            string path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "PolicyV3Synthetic",
                "synthetic-policy-v3-" + mode + ".json");
            byte[] bytes = File.ReadAllBytes(path);
            using var document = JsonDocument.Parse(bytes);
            var result = StudioPolicyRefusal.Read(document.RootElement, request, image, source);
            check(result.EffectiveMode is null && result.PublicationOutcome == "NotRun" &&
                result.MissingAuthorities.Count == (mode == "Prototype" ? 1 : mode == "Engineering" ? 2 : 3),
                "Core synthetic policy v3 refusal " + mode);
            void Reject(byte[] input, string expectedRequest)
            {
                bool refused = false;
                try
                {
                    using var json = JsonDocument.Parse(input);
                    _ = StudioPolicyRefusal.Read(json.RootElement, expectedRequest, image, source);
                }
                catch (InvalidDataException) { refused = true; }
                check(refused, "policy v3 rejects altered identity or evidence " + mode);
            }
            Reject(bytes, new string('e', 64));
            var changed = JsonNode.Parse(bytes)!;
            changed["missingAuthorities"]!.AsArray().Add("UnexpectedAuthority");
            Reject(JsonSerializer.SerializeToUtf8Bytes(changed), request);
        }
    }
}
