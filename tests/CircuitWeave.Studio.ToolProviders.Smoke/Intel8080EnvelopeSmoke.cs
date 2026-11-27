using System.Text.Json;
using CircuitWeave.Studio.ToolProviders.External;

internal static class Intel8080EnvelopeSmoke
{
    public static async Task RunAsync(string outputPath, string draftRoot, string assemblySha)
    {
        byte[] output = await File.ReadAllBytesAsync(outputPath);
        var result = Intel8080BridgeOutputEnvelope.Read(output, false);
        byte[] draft = await File.ReadAllBytesAsync(Path.Combine(draftRoot, "export-manifest.json"));
        using var document = JsonDocument.Parse(draft);
        var inputs = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var row in document.RootElement.GetProperty("Files").EnumerateArray())
        {
            string target = row.GetProperty("Target").GetString()!;
            inputs.Add(target, await File.ReadAllBytesAsync(Path.Combine(draftRoot, target)));
        }
        Intel8080DraftReceiptValidator.Validate(result["draft-add-receipt.json"], draft, inputs, assemblySha,
            result["studio/studio.project.json"], result["studio/hwir-preview.json"], result["add-sum9.hwir.json"]);
        void Refuse(Action action)
        {
            try { action(); } catch (Exception ex) when (ex is InvalidDataException or JsonException) { return; }
            throw new Exception("Invalid envelope accepted.");
        }
        Refuse(() => Intel8080BridgeOutputEnvelope.Read(output, true));
        Refuse(() => Intel8080BridgeOutputEnvelope.Read(System.Text.Encoding.UTF8.GetBytes("CW8080_RESULT_V1:{}"), false));
        Refuse(() => Intel8080BridgeOutputEnvelope.Read(output.Concat(output).ToArray(), false));
        Console.WriteLine("PASS real 8080 output envelope + receipt; truncation, missing files and duplicate envelope refused.");
    }
}
