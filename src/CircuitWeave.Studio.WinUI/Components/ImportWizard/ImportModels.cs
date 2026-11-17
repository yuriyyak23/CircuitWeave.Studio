using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CircuitWeave.Studio.WinUI.Components.ImportWizard;

// TextSha256 covers the exact decoded text used for this syntax snapshot.
 // It is a UI-local change detector, NOT an admitted source-byte identity or proof.
internal sealed record SourceFile(string Path, bool Selected, string? Error = null, string? TextSha256 = null);
internal sealed record SourceType(string Name, string Kind, string Namespace, string File,
    string Declaration, IReadOnlyList<string> Members, IReadOnlyList<string> Dependencies,
    IReadOnlyList<string> Warnings, bool Selected, int StartOffset = 0);

internal static class SourceAnalyzer
{
    public static string HashDecodedText(string source) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(source)));
    public static string BuildReport(IReadOnlyList<SourceFile> files, IReadOnlyList<SourceType> types)
    {
        List<string> lines = new List<string> { "# C# import analysis", "", "Syntactic analysis only. Sources were neither compiled nor executed.",
            "Selected files: " + files.Count, "Types found: " + types.Count, "", "## Files" };
        lines.AddRange(files.Select(f => $"- `{f.Path}`" + (f.Error is null ? " · read" : " · ERROR: " + f.Error)));
        lines.AddRange(new[] { "", "## Types and observed references" });
        foreach (SourceType t in types)
        {
            lines.Add($"### {t.Kind} `{t.Namespace}.{t.Name}`");
            lines.Add($"Source: `{t.File}`");
            lines.Add("Members: " + (t.Members.Count == 0 ? "none recognized" : string.Join("; ", t.Members)));
            lines.Add("Syntactic references (not verified connectivity): " + (t.Dependencies.Count == 0 ? "none" : string.Join(", ", t.Dependencies)));
            lines.Add("Warnings: " + (t.Warnings.Count == 0 ? "semantic and hardware review still required" : string.Join("; ", t.Warnings)));
            lines.Add("");
        }
        lines.AddRange(new[] { "## Hardware status",
            "Manually authored partial SystemVerilog is present in artifacts/8080/rtl/cw8080_subset_cpu.sv and cw8080_add.sv.",
            "cw8080_subset_cpu connects instruction fetch, ADD/ADC register and (HL) operands, MVI A, ADI, HLT, DI/EI and the approved memory handshake. It remains a partial, unverified CPU subset.",
            "The emulator dispatch table maps only ADD opcodes 80, 81, 82, 87 and ADC opcodes 88, 89, 8B-8E; RTL decodes the full 80-8F arithmetic pattern, so 83-86, 8A and 8F are manual RTL additions, not observed emulator mappings.",
            "Memory request/ready is implemented for fetch, immediate bytes and (HL) reads. I/O has no supported instructions; IRQ injection/EI delay are implemented only for the documented subset and lack simulation.",
            "No MLIR is generated. HDL simulation was not performed unless a separate simulator log states otherwise.",
            "This report is syntactic source analysis, not a functional verification result." });
        return string.Join(Environment.NewLine, lines);
    }

    public static object BuildHardwareModel(IReadOnlyList<SourceType> types) => new
    {
        format = "CircuitWeave.Template.v1", status = "editable partial hardware model; instruction subset is unverified SystemVerilog",
        manualImplementationRequired = true,
        blocks = new[] { "registers_flags", "instruction_control", "execution", "memory", "io_interrupt" },
        clockReset = new { clock = "clk; rising edge", reset = "active-high synchronous reset" },
        widths = new { addressBits = 16, dataBits = 8, ioPortBits = 8 },
        agreedInterfaces = new
        {
            memory = new { protocol = "synchronous request/ready single-beat", signals = new[] { "mem_req", "mem_write", "mem_addr[15:0]", "mem_wdata[7:0]", "mem_ready", "mem_rdata[7:0]" }, completion = "rising edge when mem_req && mem_ready; request and payload stable until completion", implementation = "TODO" },
            io = new { protocol = "separate request/ready channel", signals = new[] { "io_req", "io_write", "io_port[7:0]", "io_wdata[7:0]", "io_ready", "io_rdata[7:0]" }, completion = "rising edge when io_req && io_ready", implementation = "TODO; source IN_D8/OUT need manual semantic completion" },
            interrupt = new { protocol = "single level-sensitive irq with injected opcode", signals = new[] { "irq", "irq_ack", "irq_opcode[7:0]" }, acceptance = "instruction boundary while enabled; one-cycle acknowledge", enable = "reset disables; DI immediate; EI after following instruction", implementation = "TODO; emulator queue behavior is ambiguous" }
        },
        implementedSubset = new
        {
            status = "manual integrated partial CPU subset; not a complete or verified processor",
            opcodes = new[] { "0x80-0x87 ADD r/(HL)", "0x88-0x8F ADC r/(HL)", "0x3E MVI A,imm", "0xC6 ADI imm", "0x76 HLT" },
            sourceMappedOpcodes = new[] { "0x80 ADD_B", "0x81 ADD_C", "0x82 ADD_D", "0x87 ADD_A", "0x88 ADC_B", "0x89 ADC_C", "0x8B ADC_E", "0x8C ADC_H", "0x8D ADC_L", "0x8E ADC_M", "0x3E MVI_A", "0xC6 ADI", "0x76 HLT" },
            manualRtlOnlyOpcodes = new[] { "0x83 ADD_E", "0x84 ADD_H", "0x85 ADD_L", "0x86 ADD_M", "0x8A ADC_D", "0x8F ADC_A" },
            sourceMapping = new[]
            {
                new { type = "emu8080.Core.Cpu", file = types.FirstOrDefault(t => t.Name == "Cpu")?.File, methods = new[] { "Step", "ProcessOp" }, detail = "dispatch dictionary contains 166 mappings; absent keys use fallback behavior" },
                new { type = "emu8080.Core.Ops", file = types.FirstOrDefault(t => t.Name == "Ops")?.File, methods = new[] { "ADD_B", "ADD_C", "ADD_D", "ADD_A", "ADC_B", "ADC_C", "ADC_E", "ADC_H", "ADC_L", "ADC_M", "MVI_A", "ADI", "HLT" }, detail = "opcode coverage in sourceMappedOpcodes; six standard ADD/ADC encodings are manual RTL additions" },
                new { type = "emu8080.Core.Flags", file = types.FirstOrDefault(t => t.Name == "Flags")?.File, methods = new[] { "CalcSZPC", "CalcAuxCarryFlag" }, detail = "mapped S/Z/P/C and auxiliary carry behavior requires per-operation review" },
                new { type = "emu8080.Core.Registers", file = types.FirstOrDefault(t => t.Name == "Registers")?.File, methods = new[] { "A", "Flags", "ProgramCounter" }, detail = "RTL only includes accumulator/flag slice and isolated immediate sequencer" }
            },
            rtl = new[] { "rtl/cw8080_subset_cpu.sv", "rtl/cw8080_add.sv" },
            verification = "Integrated subset testbench authored; not run because no HDL simulator is installed"
        },
        selectedTypes = types.Select(t => new { t.Name, t.Namespace, t.File, t.Members, t.Dependencies, t.Warnings }).ToArray(),
        validation = new { csharpAnalysis = "Roslyn syntax only; no compilation or execution of imported sources", mlir = "not generated", systemVerilog = "not simulated or formally verified" }
    };

    private static readonly HashSet<string> Excluded = new(StringComparer.OrdinalIgnoreCase)
        { ".git", ".vs", "bin", "obj", "packages", "node_modules" };

    public static IReadOnlyList<string> FindFiles(string root, CancellationToken token)
    {
        List<string> result = new List<string>();
        Stack<string> pending = new Stack<string>();
        string scanRoot = Path.GetFullPath(root);
        // Never recurse through source junctions/symlinks: the importer only
        // inventories the explicitly chosen local source tree.
        if ((File.GetAttributes(scanRoot) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Source root is a reparse point; select a real directory.");
        pending.Push(scanRoot);
        while (pending.Count > 0)
        {
            token.ThrowIfCancellationRequested();
            string directory = pending.Pop();
            foreach (string file in Directory.EnumerateFiles(directory, "*.cs"))
            {
                token.ThrowIfCancellationRequested();
                if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) == 0)
                    result.Add(file);
            }
            foreach (string child in Directory.EnumerateDirectories(directory))
            {
                token.ThrowIfCancellationRequested();
                if (!Excluded.Contains(Path.GetFileName(child)) &&
                    (File.GetAttributes(child) & FileAttributes.ReparsePoint) == 0)
                    pending.Push(child);
            }
        }
        return result.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public static async Task<(IReadOnlyList<SourceFile> Files, IReadOnlyList<SourceType> Types)> AnalyzeAsync(
        IReadOnlyList<string> paths, CancellationToken token, IProgress<int>? progress = null)
    {
        List<SourceFile> files = new List<SourceFile>(); List<SourceType> types = new List<SourceType>(); int done = 0;
        foreach (string path in paths)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                string source = await File.ReadAllTextAsync(path, token).ConfigureAwait(false);
                SyntaxTree tree = CSharpSyntaxTree.ParseText(source, cancellationToken: token);
                CompilationUnitSyntax unit = await tree.GetRootAsync(token).ConfigureAwait(false) as CompilationUnitSyntax
                    ?? throw new InvalidDataException("Не удалось разобрать синтаксическое дерево.");
                string[] parseIssues = tree.GetDiagnostics(token).Where(d => d.Severity == DiagnosticSeverity.Error)
                    .Take(8).Select(d => "Ошибка синтаксиса: " + d.GetMessage(System.Globalization.CultureInfo.CurrentUICulture)).ToArray();
                files.Add(new(path, true, TextSha256: HashDecodedText(source)));
                foreach (BaseTypeDeclarationSyntax declaration in unit.DescendantNodes().OfType<BaseTypeDeclarationSyntax>())
                {
                    token.ThrowIfCancellationRequested();
                    string kind = declaration switch { ClassDeclarationSyntax => "Класс", StructDeclarationSyntax => "Структура", InterfaceDeclarationSyntax => "Интерфейс", EnumDeclarationSyntax => "Перечисление", _ => "Тип" };
                    string ns = declaration.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().FirstOrDefault()?.Name.ToString() ?? "(глобальное пространство)";
                    string[] members = declaration switch
                    {
                        TypeDeclarationSyntax type => type.Members.Select(MemberDescription).ToArray(),
                        EnumDeclarationSyntax e => e.Members.Select(x => "значение " + x.Identifier.ValueText).ToArray(),
                        _ => Array.Empty<string>()
                    };
                    List<string> warnings = new List<string>();
                    warnings.AddRange(parseIssues);
                    if (declaration.Modifiers.Any(SyntaxKind.PartialKeyword)) warnings.Add("Объявлен как partial: шаблон отражает только выбранный файл.");
                    if (declaration.DescendantNodes().Any(n => n is PointerTypeSyntax or UnsafeStatementSyntax)) warnings.Add("Есть unsafe/pointer конструкция.");
                    if (declaration.DescendantNodes().Any(n => n is AwaitExpressionSyntax or YieldStatementSyntax or LockStatementSyntax)) warnings.Add("Асинхронность, iterator или lock требуют ручной реализации.");
                    if (declaration.DescendantNodes().Any(n => n is ArrayTypeSyntax or ArrayCreationExpressionSyntax)) warnings.Add("Массив/память: необходим выбор аппаратной организации и протокола.");
                    if (declaration.DescendantNodes().Any(n => n is EventFieldDeclarationSyntax or EventDeclarationSyntax)) warnings.Add("События требуют ручного отображения в сигналы.");
                    if (declaration.DescendantNodes().OfType<IdentifierNameSyntax>().Any(n => n.Identifier.ValueText is "Dictionary" or "ConcurrentQueue" or "ILogger")) warnings.Add("Коллекция, очередь или логирование требуют ручного переноса.");
                    if (declaration.DescendantNodes().Any(n => n is InvocationExpressionSyntax)) warnings.Add("Вызовы методов требуют ручной оценки аппаратного поведения.");
                    if (declaration.DescendantNodes().Any(n => n is PropertyDeclarationSyntax p && (p.AccessorList?.Accessors.Any(a => a.Body is not null || a.ExpressionBody is not null) ?? false))) warnings.Add("Свойства с логикой требуют ручного анализа.");
                    string[] dependencies = declaration.DescendantNodes().OfType<ObjectCreationExpressionSyntax>().Select(x => x.Type.ToString())
                        .Concat(declaration.DescendantNodes().OfType<IdentifierNameSyntax>().Where(x => x.Parent is TypeSyntax).Select(x => x.Identifier.ValueText))
                        .Where(x => x != declaration.Identifier.ValueText).Distinct().Take(30).ToArray();
                    types.Add(new(declaration.Identifier.ValueText, kind, ns, path, declaration.ToFullString(), members, dependencies, warnings, true, declaration.SpanStart));
                }
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or InvalidDataException)
            { files.Add(new(path, true, ex.Message)); }
            progress?.Report(++done);
        }
        return (files, types);
    }

    private static string MemberDescription(MemberDeclarationSyntax member) => member switch
    {
        FieldDeclarationSyntax f => "поле " + f.Declaration.Type + " " + string.Join(", ", f.Declaration.Variables.Select(v => v.Identifier.ValueText)),
        PropertyDeclarationSyntax p => "свойство " + p.Type + " " + p.Identifier.ValueText,
        MethodDeclarationSyntax m => "метод " + m.ReturnType + " " + m.Identifier.ValueText + "(" + string.Join(", ", m.ParameterList.Parameters.Select(p => p.ToString())) + ")",
        ConstructorDeclarationSyntax c => "конструктор " + c.Identifier.ValueText,
        EventFieldDeclarationSyntax e => "событие " + e.Declaration.Type,
        _ => "член " + member.Kind().ToString()
    };
}

