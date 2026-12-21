using System.Reflection;
using System.Text;
using CircuitWeave.Studio.ToolProviders;
using CircuitWeave.Studio.ToolProviders.External;

internal static class DeliveryLauncherSmoke
{
    private sealed class RecordingRunner : IToolProcessRunner
    {
        public List<(ToolLaunchSpec Launch, byte[]? Input)> Calls { get; } = [];
        public Task<ToolProcessResult> RunAsync(ToolLaunchSpec launch, CancellationToken token)
        {
            Calls.Add((launch, launch.StandardInput));
            return Task.FromResult(new ToolProcessResult(0, [], [], false));
        }
    }

    public static async Task Run(Action<bool, string> check)
    {
        var type = typeof(CSharpHlsProducerHost).Assembly.GetType(
            "CircuitWeave.Studio.ToolProviders.External.WslCgroupProcessRunner")!;
        var method = type.GetMethod("RunAsync", BindingFlags.Public | BindingFlags.Static)!;
        var descriptors = new (string, string)[] { ("/synthetic/a", new string('a', 64)), ("/synthetic/b", new string('b', 64)) };
        byte[] key = Enumerable.Range(1, 32).Select(x => (byte)x).ToArray();
        async Task Invoke(RecordingRunner runner, byte[]? secret)
        {
            var values = new Dictionary<string, object?>
            {
                ["runner"] = runner, ["wslExe"] = "synthetic-wsl", ["distribution"] = "synthetic",
                ["runtimeRootWsl"] = "/runtime", ["loaderWsl"] = "/loader", ["libraryWsl"] = "/lib",
                ["dashWsl"] = "/dash", ["guestArguments"] = new[] { "/guest" },
                ["workingDirectory"] = ".", ["environment"] = new Dictionary<string, string>(),
                ["maximumOutputBytes"] = 1024, ["wallBudget"] = TimeSpan.FromSeconds(10),
                ["token"] = CancellationToken.None, ["readOnlyBindDataSources"] = descriptors,
                ["unprivilegedLauncherWsl"] = "/launcher", ["deliveryKey"] = secret
            };
            object?[] parameters = method.GetParameters().Select(p =>
                values.TryGetValue(p.Name!, out var value) ? value : p.DefaultValue).ToArray();
            await (Task<ToolProcessResult>)method.Invoke(null, parameters)!;
        }
        try
        {
            foreach (bool pipe in new[] { false, true })
            {
                var runner = new RecordingRunner();
                await Invoke(runner, pipe ? key : null);
                var (launch, input) = runner.Calls[0];
                byte[] lines = Encoding.ASCII.GetBytes("/synthetic/a " + new string('a', 64) +
                    "\n/synthetic/b " + new string('b', 64) + "\n");
                check(input is not null && input.AsSpan().StartsWith(lines) &&
                    (pipe ? input.AsSpan(lines.Length).SequenceEqual(key) : input.Length == lines.Length),
                    "bind-data stdin has exact descriptors and optional 32-byte suffix");
                check(launch.Arguments.Last().Contains(pipe ? "--bind-data-stdin-delivery-v1" : "--bind-data-stdin ") &&
                    !launch.Arguments.Any(x => x.Contains(Convert.ToHexString(key))) && launch.Environment.Count == 0,
                    "launcher selects transport without placing key in arguments or environment");
                check(runner.Calls.Count == 2 && runner.Calls[1].Input is null, "cleanup receives no delivery key");
                if (pipe) check(launch.StandardInput!.All(b => b == 0), "delivery input cleared after launch");
                if (input is not null) System.Security.Cryptography.CryptographicOperations.ZeroMemory(input);
            }
            var invalid = new RecordingRunner();
            bool refused = false;
            try { await Invoke(invalid, new byte[31]); } catch (InvalidDataException) { refused = true; }
            check(refused && invalid.Calls.Count == 0, "invalid key rejected before launch");
        }
        finally { System.Security.Cryptography.CryptographicOperations.ZeroMemory(key); }
    }
}
