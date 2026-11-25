using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Security.Principal;
using CircuitWeave.Studio.ToolProviders;
using CircuitWeave.Studio.ToolProviders.External;

/// <summary>Opt-in fixed-script experiment, never registered as a Studio tool action.</summary>
[SupportedOSPlatform("windows")]
internal static class YosysPluginProbe
{
    public static async Task RunAsync(YosysWindowsInstallation installation, string pluginPath)
    {
        var plugin = Path.GetFullPath(pluginPath);
        var root = Directory.CreateTempSubdirectory("cw-yosys-plugin-probe-");
        var bin = Directory.CreateDirectory(Path.Combine(root.FullName, "bin"));
        var plugins = Directory.CreateDirectory(Path.Combine(root.FullName, "share", "yosys", "plugins"));
        var sourceRoot = Directory.CreateDirectory(Path.Combine(root.FullName, "stage"));
        var sourceDir = Directory.CreateDirectory(Path.Combine(sourceRoot.FullName, "src"));
        var profile = "CircuitWeave.YosysProbe." + Guid.NewGuid().ToString("N");
        IntPtr sid = IntPtr.Zero;
        var created = false;
        try
        {
            foreach (var (name, digest) in installation.FileSha256)
            {
                var from = name == "yosys.exe" ? installation.ExecutablePath : Path.Combine(installation.LibraryDirectory, name);
                var target = Path.Combine(bin.FullName, name);
                File.Copy(from, target);
                if (!Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(target))).Equals(digest, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Copied Yosys runtime differs from the captured identity.");
            }
            if (new FileInfo(plugin).Length is < 1 or > 256L * 1024 * 1024)
                throw new InvalidDataException("Plugin size outside test policy.");
            var pluginBytes = await File.ReadAllBytesAsync(plugin);
            var pluginHash = Convert.ToHexString(SHA256.HashData(pluginBytes));
            await File.WriteAllBytesAsync(Path.Combine(plugins.FullName, "slang.so"), pluginBytes);
            var slangSource = Path.Combine(Path.GetDirectoryName(installation.ExecutablePath)!, "slang.exe");
            if (new FileInfo(slangSource).Length is < 1 or > 256L * 1024 * 1024)
                throw new InvalidDataException("Standalone slang executable size outside test policy.");
            var slangBytes = await File.ReadAllBytesAsync(slangSource);
            if (slangBytes.Length is < 1 or > 256 * 1024 * 1024)
                throw new InvalidDataException("Standalone slang executable changed size during capture.");
            var slangExe = Path.Combine(bin.FullName, "slang.exe");
            await File.WriteAllBytesAsync(slangExe, slangBytes);
            var slangHash = Convert.ToHexString(SHA256.HashData(slangBytes));
            await File.WriteAllTextAsync(Path.Combine(sourceDir.FullName, "probe.sv"),
                "module top(input a, output y); assign y = ~a; endmodule\n");
            await File.WriteAllTextAsync(Path.Combine(sourceRoot.FullName, "probe.sv"),
                "module top(input a, output y); assign y = ~a; endmodule\n");
            await File.WriteAllTextAsync(Path.Combine(sourceRoot.FullName, "probe.svh"),
                "`define CW_VALUE 1'b1\n");
            await File.WriteAllTextAsync(Path.Combine(sourceRoot.FullName, "outside.sv"),
                "`include \"C:/Windows/win.ini\"\nmodule top; endmodule\n");
            var hr = WindowsSlangAppContainerRunner.Native.CreateAppContainerProfile(profile, profile,
                "Fixed Yosys plugin test", IntPtr.Zero, 0, out sid);
            if (hr != 0) Marshal.ThrowExceptionForHR(hr);
            created = true;
            var identity = new SecurityIdentifier(sid);
            WindowsSlangAppContainerRunner.RestrictTree(root.FullName, identity);
            var exe = Path.Combine(bin.FullName, "yosys.exe");
            var launch = new ToolLaunchSpec(exe, sourceRoot.FullName, [], new Dictionary<string, string>(),
                1024 * 1024, installation.FileSha256["yosys.exe"], 1024 * 1024);
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var baseline = await WindowsSlangAppContainerRunner.RunOneShotAsync(exe,
                "-Q -T -q -p \"read_verilog -sv src/probe.sv; hierarchy -top top; proc; opt; write_json\"",
                launch, sid, deadline.Token);
            if (baseline.ExitCode != 0 || !baseline.StdoutText.Contains("$not", StringComparison.Ordinal))
                throw new InvalidDataException("Built-in frontend could not read staged file: " + baseline.StderrText);
            var slang = await WindowsSlangAppContainerRunner.RunOneShotAsync(exe,
                "-Q -T -q -m slang -p \"read_slang --top top src/probe.sv; hierarchy -top top; proc; opt; write_json\"",
                launch, sid, deadline.Token);
            var absoluteSource = Path.Combine(sourceDir.FullName, "probe.sv").Replace('\\', '/');
            if (absoluteSource.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is ':' or '/' or '_' or '-' or '.')))
                throw new InvalidDataException("Temporary probe path contains unsupported script characters.");
            var absolute = await WindowsSlangAppContainerRunner.RunOneShotAsync(exe,
                "-Q -T -q -m slang -p \"read_slang --top top " + absoluteSource + "; hierarchy -top top; proc; opt; write_json\"",
                launch, sid, deadline.Token);
            var wildcard = await WindowsSlangAppContainerRunner.RunOneShotAsync(exe,
                "-Q -T -q -m slang -p \"read_slang --top top src/*.sv; hierarchy -top top; proc; opt; write_json\"",
                launch, sid, deadline.Token);
            var verbose = await WindowsSlangAppContainerRunner.RunOneShotAsync(exe,
                "-Q -T -m slang -p \"read_slang --top top src/probe.sv\"",
                launch, sid, deadline.Token);
            var pluginStdin = await WindowsSlangAppContainerRunner.RunOneShotAsync(exe,
                "-Q -T -q -m slang -p \"read_slang --top top -; hierarchy -top top; proc; opt; write_json\"",
                launch, sid, deadline.Token,
                probeInput: System.Text.Encoding.UTF8.GetBytes("module top(input a, output y); assign y = ~a; endmodule\n"));
            var pluginPackage = await WindowsSlangAppContainerRunner.RunOneShotAsync(exe,
                "-Q -T -q -m slang -p \"read_slang --top top -; hierarchy -top top; proc; opt; write_json\"",
                launch, sid, deadline.Token,
                probeInput: System.Text.Encoding.UTF8.GetBytes("package p; typedef struct packed {logic a; logic b;} pair_t; endpackage\nmodule top(input logic a, b, output logic y); p::pair_t pair; assign pair = {a,b}; assign y = pair.a & pair.b; endmodule\n"));
            var pluginOutsideInclude = await WindowsSlangAppContainerRunner.RunOneShotAsync(exe,
                "-Q -T -q -m slang -p \"read_slang --top top -\"", launch, sid, deadline.Token,
                probeInput: System.Text.Encoding.UTF8.GetBytes("`include \"C:/Windows/win.ini\"\nmodule top; endmodule\n"));
            var builtinOutsideInclude = await WindowsSlangAppContainerRunner.RunOneShotAsync(exe,
                "-Q -T -q -p \"read_verilog -sv outside.sv\"", launch, sid, deadline.Token);
            Console.WriteLine("Ordinary AppContainer token access check:");
            var ordinaryTokenProbe = await WindowsSlangAppContainerRunner.RunOneShotAsync(exe,
                "-V", launch, sid, deadline.Token, testOnlyObserveToken: true);
            if (ordinaryTokenProbe.ExitCode != 0) throw new InvalidDataException("Ordinary token probe could not start Yosys.");
            Console.WriteLine("Requested LPAC token access checks:");
            var lpacBaseline = await WindowsSlangAppContainerRunner.RunOneShotAsync(exe,
                "-Q -T -q -p \"read_verilog -sv src/probe.sv; hierarchy -top top; proc; opt; write_json\"",
                launch, sid, deadline.Token, testOnlyLessPrivileged: true);
            var lpacOutside = await WindowsSlangAppContainerRunner.RunOneShotAsync(exe,
                "-Q -T -q -p \"read_verilog -sv outside.sv\"", launch, sid, deadline.Token,
                testOnlyLessPrivileged: true);
            var lpacPluginStdin = await WindowsSlangAppContainerRunner.RunOneShotAsync(exe,
                "-Q -T -q -m slang -p \"read_slang --top top -; hierarchy -top top; proc; opt; write_json\"",
                launch, sid, deadline.Token,
                probeInput: System.Text.Encoding.UTF8.GetBytes("module top(input a, output y); assign y = ~a; endmodule\n"),
                testOnlyLessPrivileged: true);
            var standaloneLaunch = new ToolLaunchSpec(slangExe, sourceRoot.FullName, [],
                new Dictionary<string, string>(), 1024 * 1024, slangHash, 1024 * 1024);
            var standaloneVersion = await WindowsSlangAppContainerRunner.RunOneShotAsync(slangExe,
                "--version", standaloneLaunch, sid, deadline.Token);
            var standalone = await WindowsSlangAppContainerRunner.RunOneShotAsync(slangExe,
                "--top top src/probe.sv", standaloneLaunch, sid, deadline.Token);
            var standardInput = await WindowsSlangAppContainerRunner.RunOneShotAsync(slangExe,
                "--top top -", standaloneLaunch, sid, deadline.Token,
                probeInput: System.Text.Encoding.UTF8.GetBytes("module top(input a, output y); assign y = ~a; endmodule\n"));
            var rootFile = await WindowsSlangAppContainerRunner.RunOneShotAsync(slangExe,
                "--top top probe.sv", standaloneLaunch, sid, deadline.Token);
            var stdinInclude = await WindowsSlangAppContainerRunner.RunOneShotAsync(slangExe,
                "--top top -I . -", standaloneLaunch, sid, deadline.Token,
                probeInput: System.Text.Encoding.UTF8.GetBytes("`include \"probe.svh\"\nmodule top; wire a = `CW_VALUE; endmodule\n"));
            Console.WriteLine("Plugin SHA-256=" + pluginHash);
            Console.WriteLine("Built-in exit=" + baseline.ExitCode + "; plugin exit=" + slang.ExitCode +
                "; plugin stderr=" + slang.StderrText.Trim());
            Console.WriteLine("Plugin absolute-path exit=" + absolute.ExitCode + "; stderr=" + absolute.StderrText.Trim());
            Console.WriteLine("Plugin fixed wildcard exit=" + wildcard.ExitCode + "; stderr=" + wildcard.StderrText.Trim());
            Console.WriteLine("Plugin verbose exit=" + verbose.ExitCode + "; stdout=" + verbose.StdoutText.Trim() +
                "; stderr=" + verbose.StderrText.Trim());
            Console.WriteLine("Plugin stdin exit=" + pluginStdin.ExitCode + "; expected cell=" +
                pluginStdin.StdoutText.Contains("$not", StringComparison.Ordinal) + "; stderr=" + pluginStdin.StderrText.Trim());
            Console.WriteLine("Plugin package stdin exit=" + pluginPackage.ExitCode + "; expected cell=" +
                pluginPackage.StdoutText.Contains("$and", StringComparison.Ordinal) + "; stderr=" + pluginPackage.StderrText.Trim());
            Console.WriteLine("Plugin outside include exit=" + pluginOutsideInclude.ExitCode + "; diagnostics name external file=" +
                pluginOutsideInclude.StderrText.Contains("win.ini:", StringComparison.OrdinalIgnoreCase));
            Console.WriteLine("Built-in outside include exit=" + builtinOutsideInclude.ExitCode + "; stderr=" + builtinOutsideInclude.StderrText.Trim());
            Console.WriteLine("LPAC requested: selected-file exit=" + lpacBaseline.ExitCode + "; expected cell=" +
                lpacBaseline.StdoutText.Contains("$not", StringComparison.Ordinal) + "; outside-file diagnostic=" +
                lpacOutside.StderrText.Contains("win.ini:", StringComparison.OrdinalIgnoreCase) +
                "; plugin-stdin exit=" + lpacPluginStdin.ExitCode + "; expected cell=" +
                lpacPluginStdin.StdoutText.Contains("$not", StringComparison.Ordinal));
            if (pluginStdin.ExitCode != 0 || !pluginStdin.StdoutText.Contains("$not", StringComparison.Ordinal) ||
                pluginPackage.ExitCode != 0 || !pluginPackage.StdoutText.Contains("$and", StringComparison.Ordinal))
                throw new InvalidDataException("Confined stdin plugin probe failed.");
            Console.WriteLine("Standalone slang SHA-256=" + slangHash + "; version exit=" + standaloneVersion.ExitCode +
                "; version=" + standaloneVersion.StdoutText.Trim() + "; stderr=" + standaloneVersion.StderrText.Trim());
            Console.WriteLine("Standalone slang exit=" + standalone.ExitCode + "; stdout=" + standalone.StdoutText.Trim() +
                "; stderr=" + standalone.StderrText.Trim());
            Console.WriteLine("Standalone stdin exit=" + standardInput.ExitCode + "; stdout=" + standardInput.StdoutText.Trim() +
                "; stderr=" + standardInput.StderrText.Trim());
            Console.WriteLine("Standalone root-file exit=" + rootFile.ExitCode + "; stdout=" + rootFile.StdoutText.Trim() +
                "; stderr=" + rootFile.StderrText.Trim());
            Console.WriteLine("Standalone stdin-include exit=" + stdinInclude.ExitCode + "; stdout=" + stdinInclude.StdoutText.Trim() +
                "; stderr=" + stdinInclude.StderrText.Trim());
            if (slang.ExitCode != 0 || !slang.StdoutText.Contains("$not", StringComparison.Ordinal) ||
                absolute.ExitCode != 0 || !absolute.StdoutText.Contains("$not", StringComparison.Ordinal))
                throw new InvalidDataException("Confined plugin could not produce expected netlist.");
            Console.WriteLine("PASS fixed Yosys plugin and built-in frontend read the same confined staged file");
        }
        finally
        {
            if (sid != IntPtr.Zero) WindowsSlangAppContainerRunner.Native.FreeSid(sid);
            if (created) WindowsSlangAppContainerRunner.Native.DeleteAppContainerProfile(profile);
            Directory.Delete(root.FullName, recursive: true);
        }
    }
}
