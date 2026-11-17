using System.Security.Cryptography;
using System.Text;
using CircuitWeave.IP;
using CircuitWeave.IP.External;
using CircuitWeave.IP.External.FuseSoc;

if (args.Length != 2) throw new ArgumentException("Pass the explicit local common_cells.core and axi.core paths.");
var roots = new[] { "pulp-platform.org::common_cells:2.0.0", "pulp-platform.org::axi:0.39.11" };
for (var i = 0; i < args.Length; i++)
{
    var bytes = await File.ReadAllBytesAsync(args[i]);
    var text = new UTF8Encoding(false, true).GetString(bytes);
    var sha = Convert.ToHexStringLower(SHA256.HashData(bytes));
    var snapshot = new OfflineFuseSocSnapshot(roots[i], "default", new Dictionary<string, string>(),
        [new OfflineFuseSocCore(text, sha, [])]);
    try
    {
        _ = new OfflineFuseSocCatalogReader(snapshot);
        throw new Exception("The producer unexpectedly accepted the partial local snapshot.");
    }
    catch (IpQualificationException ex)
    {
        if (!ex.Message.Contains("Unsupported YAML/remote hook construct", StringComparison.Ordinal))
            throw new InvalidDataException("Producer rejected for a different reason: " + ex.Message, ex);
        Console.WriteLine("EXPECTED REFUSAL " + Path.GetFileName(args[i]) + ": " + ex.Message);
    }
}
Console.WriteLine("No dependencies were resolved and no FuseSoC, Edalize or project hook was executed.");
