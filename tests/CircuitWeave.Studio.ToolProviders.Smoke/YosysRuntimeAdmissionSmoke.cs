using CircuitWeave.Studio.ToolProviders.External;

internal static class YosysRuntimeAdmissionSmoke
{
    internal static async Task RunAsync()
    {
        if (!OperatingSystem.IsWindows() || System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture != System.Runtime.InteropServices.Architecture.X64)
            return;
        var root = Directory.CreateTempSubdirectory("cw-synthetic-yosys-");
        try
        {
            // Synthetic pins exercise admission only. No runtime is executed.
            var pins = YosysWslRuntimeSnapshot.RequiredFileKeys.ToDictionary(k => k, _ => new string('a', 64));
            var profile = new YosysWslRuntimeProfile("Ubuntu", root.FullName,
                "Yosys 0.52 (git sha1 " + new string('a', 40) + ")", pins,
                YosysWslRuntimeSnapshot.ComputeIdentity(pins));
            async Task Expect<T>(Func<Task> action) where T : Exception
            {
                try { await action(); }
                catch (T) { return; }
                throw new InvalidOperationException("Expected " + typeof(T).Name);
            }
            await Expect<FileNotFoundException>(() => YosysWslRuntimeSnapshot.CaptureAsync(profile));
            await Expect<InvalidDataException>(() => YosysWslRuntimeSnapshot.CaptureAsync(profile, includeSky130HdLiberty: true));
            await Expect<InvalidDataException>(() => YosysWslRuntimeSnapshot.CaptureAsync(profile with { IdentitySha256 = new string('b', 64) }));
            using var cancel = new CancellationTokenSource();
            cancel.Cancel();
            await Expect<OperationCanceledException>(() => YosysWslRuntimeSnapshot.CaptureAsync(profile, cancel.Token));
        }
        finally { root.Delete(); }
    }
}
