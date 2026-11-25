using System.Text.Json;
using CircuitWeave.Studio.ToolProviders.External;

internal static class ExternalToolExampleSmoke
{
    public static int Run()
    {
        using JsonDocument document = JsonDocument.Parse(File.ReadAllBytes(
            Path.Combine(AppContext.BaseDirectory, "external-tools.example.json")));
        JsonElement root = document.RootElement;
        int checks = 0;
        void Check(bool condition, string description)
        {
            checks++;
            if (!condition) throw new InvalidDataException("External tool example profile: " + description);
            Console.WriteLine("PASS example profile: " + description);
        }

        string[] toolIds = root.GetProperty("tools").EnumerateArray()
            .Select(x => x.GetProperty("id").GetString() ?? "").ToArray();
        string[] expectedToolIds =
        [
            "circt", "circt-firtool", "graphviz", "gtkwave", "iverilog", "oss-cad-suite",
            "slang-server", "verible", "verible-format", "verilator", "vvp"
        ];
        Check(expectedToolIds.All(x => toolIds.Contains(x, StringComparer.Ordinal)) &&
              toolIds.Distinct(StringComparer.Ordinal).Count() == toolIds.Length,
            "lists the current tool IDs without duplicate pins");

        string[] limits = root.GetProperty("executionLimits").EnumerateObject()
            .Select(x => x.Name).OrderBy(x => x, StringComparer.Ordinal).ToArray();
        string[] expectedLimits = ExternalToolExecutionLimitDefaults.Create().Keys
            .OrderBy(x => x, StringComparer.Ordinal).ToArray();
        Check(limits.SequenceEqual(expectedLimits, StringComparer.Ordinal),
            "documents every compiled per-tool limit key");

        JsonElement nextpnrLimits = root.GetProperty("executionLimits").GetProperty("nextpnr-ice40");
        Check(nextpnrLimits.GetProperty("maximumDurationMilliseconds").GetInt32() == 15_000 &&
              nextpnrLimits.GetProperty("maximumOutputBytesPerStream").GetInt32() == 16_384 &&
              nextpnrLimits.GetProperty("maximumInputBytes").GetInt32() == 1_024 &&
              nextpnrLimits.GetProperty("maximumArtifactBytes").GetInt32() == 1_048_576,
            "declares explicit limits for the fixed nextpnr identity action");

        string[] requiredRuntimeSections =
        ["circtRuntime", "circtFirtoolRuntime", "graphvizRuntime", "gtkWaveRuntime",
            "iverilogRuntime", "verilatorRuntime", "vvpRuntime", "yosysRuntime"];
        Check(requiredRuntimeSections.All(x => root.TryGetProperty(x, out _)),
            "documents every currently supported runtime-map section");

        JsonElement circtFiles = root.GetProperty("circtRuntime").GetProperty("fileSha256");
        Check(circtFiles.TryGetProperty("circt-opt.exe", out _),
            "CIRCT runtime map binds the pinned circt-opt executable");

        JsonElement iverilog = root.GetProperty("iverilogRuntime");
        JsonElement iverilogFiles = iverilog.GetProperty("fileSha256");
        string[] requiredIverilog =
        [
            "bin/iverilog.exe",
            "lib/ivl/blif-s.conf", "lib/ivl/blif.conf", "lib/ivl/blif.tgt",
            "lib/ivl/flow-s.conf", "lib/ivl/flow.conf", "lib/ivl/flow.tgt",
            "lib/ivl/include/constants.vams", "lib/ivl/include/disciplines.vams",
            "lib/ivl/ivl.exe", "lib/ivl/ivlpp.exe", "lib/ivl/vhdlpp.exe",
            "lib/ivl/null-s.conf", "lib/ivl/null.conf", "lib/ivl/null.tgt",
            "lib/ivl/pcb-s.conf", "lib/ivl/pcb.conf", "lib/ivl/pcb.tgt",
            "lib/ivl/sizer-s.conf", "lib/ivl/sizer.conf", "lib/ivl/sizer.tgt",
            "lib/ivl/stub-s.conf", "lib/ivl/stub.conf", "lib/ivl/stub.tgt",
            "lib/ivl/system.vpi", "lib/ivl/v2005_math.vpi", "lib/ivl/v2009.vpi",
            "lib/ivl/va_math.vpi", "lib/ivl/vhdl_sys.vpi", "lib/ivl/vhdl_textio.vpi",
            "lib/ivl/vhdl-s.conf", "lib/ivl/vhdl.conf", "lib/ivl/vhdl.tgt",
            "lib/ivl/vpi_debug.vpi", "lib/ivl/vvp-s.conf", "lib/ivl/vvp.conf",
            "lib/ivl/vvp.tgt", "lib/ivl/vlog95-s.conf", "lib/ivl/vlog95.conf",
            "lib/ivl/vlog95.tgt", "lib/libgcc_s_seh-1.dll", "lib/libstdc++-6.dll",
            "lib/libwinpthread-1.dll"
        ];
        Check(iverilog.TryGetProperty("suiteRoot", out _) &&
              iverilog.TryGetProperty("expectedVersion", out _) &&
              iverilogFiles.EnumerateObject().Count() == requiredIverilog.Length &&
              requiredIverilog.All(x => iverilogFiles.TryGetProperty(x, out _)),
            "Icarus example lists the complete pinned 43-file package support map");
        return checks;
    }
}
