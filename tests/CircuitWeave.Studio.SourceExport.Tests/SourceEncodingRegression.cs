using System.Text;
using CircuitWeave.Studio.SourceExport;

internal static class SourceEncodingRegression
{
    public static void Run(string root)
    {
        string source = Directory.CreateDirectory(Path.Combine(root, "bom-input")).FullName;
        string output = Directory.CreateDirectory(Path.Combine(root, "bom-output")).FullName;
        string project = Path.Combine(source, "Bom.csproj");
        File.WriteAllText(project, "<Project Sdk=\"Microsoft.NET.Sdk\" />");
        string original = Path.Combine(source, "Mixed.cs");
        File.WriteAllText(original, "// License header\nnamespace Sample; public class Hardware { } public class Host { }", new UTF8Encoding(true));
        byte[] before = File.ReadAllBytes(original);
        var snapshot = PassiveSourceExport.Scan(project);
        var plan = PassiveSourceExport.Plan(snapshot, [snapshot.Types.Single(t => t.Name.EndsWith(".Hardware", StringComparison.Ordinal)).Id]);
        if (!plan.Preview.Files.Single().Extracted) throw new Exception("Expected mixed source extraction.");
        string result = PassiveSourceExport.WriteDraft(plan, output, null);
        byte[] exported = File.ReadAllBytes(Path.Combine(result, plan.Preview.Files.Single().Target));
        if (!exported.AsSpan().StartsWith(new byte[] { 0xef, 0xbb, 0xbf }))
            throw new Exception("Rewritten UTF-8 source lost its BOM.");
        string text = Encoding.UTF8.GetString(exported);
        if (!text.Contains("License header", StringComparison.Ordinal) || text.Contains("class Host", StringComparison.Ordinal))
            throw new Exception("Extracted source lost its header or retained the unselected type.");
        if (!before.AsSpan().SequenceEqual(File.ReadAllBytes(original)))
            throw new Exception("Export changed original source bytes.");
    }
}
