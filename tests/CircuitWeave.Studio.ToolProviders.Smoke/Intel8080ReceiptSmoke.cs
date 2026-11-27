using System.Text.Json;
using CircuitWeave.Studio.ToolProviders.External;

internal static class Intel8080ReceiptSmoke
{
    public static async Task RunAsync(string draftRoot, string resultRoot, string assemblyPin)
    {
        byte[] draft = await File.ReadAllBytesAsync(Path.Combine(draftRoot, "export-manifest.json"));
        using JsonDocument doc = JsonDocument.Parse(draft);
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (JsonElement item in doc.RootElement.GetProperty("Files").EnumerateArray())
        {
            string name = item.GetProperty("Target").GetString()!;
            files.Add(name, await File.ReadAllBytesAsync(Path.Combine(draftRoot, name)));
        }
        byte[] receipt = await File.ReadAllBytesAsync(Path.Combine(resultRoot, "draft-add-receipt.json"));
        byte[] publication = await File.ReadAllBytesAsync(Path.Combine(resultRoot, "studio", "studio.project.json"));
        byte[] preview = await File.ReadAllBytesAsync(Path.Combine(resultRoot, "studio", "hwir-preview.json"));
        byte[] canonical = await File.ReadAllBytesAsync(Path.Combine(resultRoot, "add-sum9.hwir.json"));
        Intel8080DraftReceiptValidator.Validate(receipt, draft, files, assemblyPin, publication, preview, canonical);
        void Refuse(Action action)
        {
            try { action(); } catch (InvalidDataException) { return; }
            throw new Exception("Invalid receipt was accepted.");
        }
        Refuse(() => Intel8080DraftReceiptValidator.Validate(receipt, draft, files, new string('0', 64), publication, preview, canonical));
        byte[] altered = preview.ToArray(); altered[0] ^= 1;
        Refuse(() => Intel8080DraftReceiptValidator.Validate(receipt, draft, files, assemblyPin, publication, altered, canonical));
        byte[] source = files.Values.First(); source[0] ^= 1;
        Refuse(() => Intel8080DraftReceiptValidator.Validate(receipt, draft, files, assemblyPin, publication, preview, canonical));
        Console.WriteLine("PASS Intel8080 receipt: real draft/output identities; wrong producer, HWIR and source rejected; execution remains unqualified.");
    }
}
