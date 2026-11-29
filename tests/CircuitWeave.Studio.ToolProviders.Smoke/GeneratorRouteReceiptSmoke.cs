using System.Text;
using System.Text.Json.Nodes;
using CircuitWeave.Studio.ToolProviders.External;

internal static class GeneratorRouteReceiptSmoke
{
    public static void Run()
    {
        string capture = Digest('a');
        string childAttached = Digest('b');
        string attached = Digest('c');
        string request = Digest('d');
        string producerImage = Digest('e');
        string producerSource = Digest('f');
        string hostPins = Digest('1');
        string trustedKey = Digest('2');
        CSharpHlsGeneratorRouteProfile profile = new(
            CSharpHlsGeneratorRouteHost.ProfileSchema, "Ubuntu", "C:\\runtime", "C:\\lock.json",
            Digest('3'), Digest('4'), "C:\\pins.json", hostPins, "C:\\key.pem", trustedKey,
            "test-key", "/sys/fs/cgroup", "/root/work", "/etc/circuitweave", "/root/signing-key.pem");

        JsonObject valid = CreateReceipt();
        CSharpHlsGeneratorRouteReceipt parsed = Parse(valid);
        if (parsed.Steps.Count != 2 || parsed.FinalHlsRequestSha256 != request)
            throw new Exception("Valid two-node generator route receipt was not preserved.");

        Refuse("reordered child/root steps", receipt =>
        {
            JsonArray steps = receipt["steps"]!.AsArray();
            JsonNode child = steps[0]!.DeepClone();
            JsonNode root = steps[1]!.DeepClone();
            steps.Clear();
            steps.Add(root);
            steps.Add(child);
        });
        Refuse("broken per-node capture SHA chain", receipt =>
            receipt["steps"]![1]!["inputCaptureSha256"] = Digest('9'));
        Refuse("missing zero-output observation", receipt =>
            receipt["steps"]![0]!.AsObject().Remove("zeroOutputObserved"));
        Refuse("missing graph node receipt", receipt => receipt["steps"]!.AsArray().RemoveAt(0));
        Refuse("mismatched final request SHA", receipt => receipt["finalHlsRequestSha256"] = Digest('8'));

        Console.WriteLine("PASS generator route receipt accepts exact child-first lineage and refuses reordered steps, broken SHA chain, missing observation/node, and mismatched final request SHA");

        CSharpHlsGeneratorRouteReceipt Parse(JsonObject receipt) =>
            CSharpHlsGeneratorRouteHost.ParseAndValidateReceipt(Encoding.UTF8.GetBytes(receipt.ToJsonString()),
                capture, ["child", null], profile, producerImage, producerSource, attached, request);

        void Refuse(string scenario, Action<JsonObject> mutate)
        {
            JsonObject receipt = CreateReceipt();
            mutate(receipt);
            try
            {
                _ = Parse(receipt);
            }
            catch (InvalidDataException)
            {
                return;
            }
            throw new Exception("Generator route receipt validator accepted " + scenario + ".");
        }

        JsonObject CreateReceipt() => new()
        {
            ["schema"] = CSharpHlsGeneratorRouteHost.ReceiptSchema,
            ["status"] = "Ready",
            ["captureSha256"] = capture,
            ["hostPinsSha256"] = hostPins,
            ["attestationKeyId"] = "test-key",
            ["trustedPublicKeySha256"] = trustedKey,
            ["steps"] = new JsonArray(
                CreateStep("child", capture, childAttached),
                CreateStep(null, childAttached, attached)),
            ["attachedCaptureSha256"] = attached,
            ["finalHlsRequestSha256"] = request,
            ["producerImageSha256"] = producerImage,
            ["producerSourceSnapshotSha256"] = producerSource
        };

        static JsonObject CreateStep(string? projectId, string inputCapture, string attachedCapture) => new()
        {
            ["projectId"] = projectId,
            ["inputCaptureSha256"] = inputCapture,
            ["generatorRequestSha256"] = Digest('5'),
            ["requestDigest"] = Digest('6'),
            ["inputSnapshotSha256"] = Digest('7'),
            ["manifestSha256"] = Digest('8'),
            ["attestationSha256"] = Digest('9'),
            ["hostBudgetAttestationSha256"] = Digest('a'),
            ["isolationReceiptSha256"] = Digest('b'),
            ["generatedSourceCount"] = 0,
            ["zeroOutputObserved"] = true,
            ["evidence"] = "StructuralOnly",
            ["execution"] = "NotEstablished",
            ["attachedCaptureSha256"] = attachedCapture
        };

        static string Digest(char value) => new(value, 64);
    }
}
