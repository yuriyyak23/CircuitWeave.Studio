using System.Text.Json;
using CircuitWeave.Studio.WinUI.Components.ImportWizard;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Xaml;
using Windows.Storage;
using Windows.Storage.Pickers;
using WinRT.Interop;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.WinUI.Components;

internal sealed class ImportWizardWindow : Component
{
    public static Window? OwnerWindow { get; set; }
    public static Action<string>? OpenTemplateInStudio { get; set; }
    private CancellationTokenSource? _operation;
    private bool _operationRunning;
    private bool _pickerOpen;
    private static readonly string[] Steps = ["Исходники", "Типы", "Готовность", "Шаблоны", "Итог"];

    public override Element Render()
    {
        // The picker HWND belongs to THIS Reactor window. The static OwnerWindow
        // field is retained solely for the pre-UX12 legacy fallback.
        ReactorWindow? wizardHost = UseWindow();
        (int step, Action<int>? setStep) = UseState(0);
        (string? path, Action<string>? setPath) = UseState("");
        (string? destination, Action<string>? setDestination) = UseState<string?>(null);
        (string query, Action<string>? setQuery) = UseState("");
        (IReadOnlyList<SourceFile> files, Action<IReadOnlyList<SourceFile>>? setFiles) = UseState<IReadOnlyList<SourceFile>>(Array.Empty<SourceFile>());
        (IReadOnlyList<SourceType> types, Action<IReadOnlyList<SourceType>>? setTypes) = UseState<IReadOnlyList<SourceType>>(Array.Empty<SourceType>());
        (IReadOnlyList<ImportWriteResult> results, Action<IReadOnlyList<ImportWriteResult>>? setResults) = UseState<IReadOnlyList<ImportWriteResult>>(Array.Empty<ImportWriteResult>());
        (string? modelTargetPath, Action<string>? setModelTargetPath) = UseState<string?>(null);
        (IReadOnlyList<ImportPlannedArtifact> plan, Action<IReadOnlyList<ImportPlannedArtifact>>? setPlan)
            = UseState<IReadOnlyList<ImportPlannedArtifact>>(Array.Empty<ImportPlannedArtifact>());
        (bool failedOnly, Action<bool>? setFailedOnly) = UseState(false);
        (bool warningsOnly, Action<bool>? setWarningsOnly) = UseState(false);
        (bool approved, Action<bool>? setApproved) = UseState(false);
        (IReadOnlyList<string> analyzedSelection, Action<IReadOnlyList<string>>? setAnalyzedSelection)
            = UseState<IReadOnlyList<string>>(Array.Empty<string>());
        (string? previewType, Action<string?>? setPreviewType) = UseState<string?>(null);
        (string? previewOutput, Action<string?>? setPreviewOutput) = UseState<string?>(null);
        (string status, Action<string>? setStatus) = UseState("Выберите папку или добавьте отдельные .cs-файлы. Будут прочитаны только отмеченные файлы.");
        (bool busy, Action<bool>? setBusy) = UseState(false);
        (int progress, Action<int>? setProgress) = UseState(0);
        UseEffect(() => () => { _operationRunning = false; _pickerOpen = false; _operation?.Cancel(); }, Array.Empty<object>());

        async Task PickDestination()
        {
            if (_pickerOpen || _operationRunning) return;
            _pickerOpen = true;
            setBusy(true);
            try
            {
                FolderPicker picker = new FolderPicker { SuggestedStartLocation = PickerLocationId.DocumentsLibrary };
                picker.FileTypeFilter.Add("*");
                Window owner = wizardHost?.NativeWindow ?? throw new InvalidOperationException("Окно мастера импорта недоступно.");
                InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(owner));
                StorageFolder? selected = await picker.PickSingleFolderAsync();
                if (selected is null)
                { setStatus("Выбор папки отменён. Текущее назначение не изменено."); return; }
                if (!ImportWizardWorkflow.TryValidateDestination(selected.Path, out string chosenDirectory, out string reason))
                { setStatus("Папка не принята: " + reason); return; }
                setDestination(chosenDirectory);
                setApproved(false);
                string? sourceIssue = await ImportWizardWorkflow.ValidateAnalyzedSourcesAsync(files, CancellationToken.None);
                if (sourceIssue is not null)
                {
                    setPlan(Array.Empty<ImportPlannedArtifact>());
                    setStatus("План недоступен: " + sourceIssue);
                    return;
                }
                setPlan(await Task.Run(() => ImportWizardWorkflow.Plan(chosenDirectory, types.Where(t => t.Selected).ToArray())));
                setStatus("План новых файлов обновлён. Сверьте его до подтверждения Create.");
            }
            catch (Exception ex) when (ex is InvalidOperationException or UnauthorizedAccessException or System.Security.SecurityException or IOException or ArgumentException or System.Runtime.InteropServices.COMException)
            { setStatus("Не удалось выбрать локальную папку вывода: " + ex.Message); }
            finally { _pickerOpen = false; setBusy(false); wizardHost?.Activate(); }
        }

        async Task ScanFolder()
        {
            if (_pickerOpen || _operationRunning) return;
            if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path)) { setStatus("Папка не найдена или не выбрана."); return; }
            _operationRunning = true;
            _operation?.Cancel(); _operation?.Dispose(); _operation = new(); CancellationToken token = _operation.Token;
            setBusy(true); setProgress(0); setStatus("Поиск .cs-файлов…");
            try
            {
                IReadOnlyList<string> found = await Task.Run(() => SourceAnalyzer.FindFiles(path, token), token);
                setFiles(ImportWizardWorkflow.MergeScannedFiles(files, found));
                setApproved(false);
                setPlan(Array.Empty<ImportPlannedArtifact>());
                setStatus(found.Count == 0
                    ? "В папке не найдено файлов .cs. Reparse/symlink entries не обходятся."
                    : $"Найдено файлов: {found.Count}. Существующий выбор сохранён; reparse/symlink entries исключены.");
            }
            catch (OperationCanceledException) { setStatus("Поиск отменён."); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or System.Security.SecurityException)
            { setStatus("Ошибка поиска: " + ex.Message); }
            finally { _operationRunning = false; setBusy(false); }
        }
        async Task PickFiles()
        {
            if (_pickerOpen || _operationRunning) return;
            _pickerOpen = true;
            setBusy(true);
            try
            {
                FileOpenPicker picker = new FileOpenPicker { SuggestedStartLocation = PickerLocationId.DocumentsLibrary, ViewMode = PickerViewMode.List };
                picker.FileTypeFilter.Add(".cs");
                Window owner = wizardHost?.NativeWindow ?? throw new InvalidOperationException("Окно мастера импорта недоступно.");
                InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(owner));
                IReadOnlyList<StorageFile>? selected = await picker.PickMultipleFilesAsync();
                if (selected is null || selected.Count == 0)
                { setStatus("Выбор файлов отменён. Текущий список не изменён."); return; }
                SourceFile[] merged = files.Concat(selected.Select(x => new SourceFile(x.Path, true)))
                    .GroupBy(x => x.Path, StringComparer.OrdinalIgnoreCase).Select(g => g.Last()).ToArray();
                setFiles(merged);
                setApproved(false);
                setPlan(Array.Empty<ImportPlannedArtifact>());
                setStatus($"Выбрано файлов: {merged.Length}. Анализируется только содержимое .cs.");
            }
            catch (Exception ex) when (ex is InvalidOperationException or UnauthorizedAccessException or System.Security.SecurityException or IOException or ArgumentException or System.Runtime.InteropServices.COMException)
            { setStatus("Не удалось выбрать файлы: " + ex.Message); }
            finally { _pickerOpen = false; setBusy(false); wizardHost?.Activate(); }
        }
        async Task Analyze()
        {
            if (_pickerOpen || _operationRunning) return;
            string[] selected = files.Where(f => f.Selected).Select(f => f.Path).ToArray();
            if (selected.Length == 0) { setStatus("Отметьте хотя бы один файл."); return; }
            _operationRunning = true;
            _operation?.Cancel(); _operation?.Dispose(); _operation = new(); CancellationToken token = _operation.Token;
            setBusy(true); setProgress(0); setStatus("Разбор синтаксических деревьев C#…");
            Progress<int> reporter = new Progress<int>(setProgress);
            try
            {
                (IReadOnlyList<SourceFile> Files, IReadOnlyList<SourceType> Types) analyzed = await SourceAnalyzer.AnalyzeAsync(selected, token, reporter);
                setFiles(files.Where(f => !f.Selected).Concat(analyzed.Files).ToArray());
                setAnalyzedSelection(selected);
                setApproved(false);
                setPlan(Array.Empty<ImportPlannedArtifact>());
                Dictionary<string, bool> priorTypes = types.GroupBy(ImportWizardWorkflow.SourceKey, StringComparer.Ordinal)
                    .ToDictionary(g => g.Key, g => g.First().Selected, StringComparer.Ordinal);
                setTypes(analyzed.Types.Select(t => priorTypes.TryGetValue(ImportWizardWorkflow.SourceKey(t), out bool wasSelected)
                    ? t with { Selected = wasSelected } : t).ToArray());
                setStatus($"Разобрано файлов: {analyzed.Files.Count(f => f.Error is null)}; ошибок чтения: {analyzed.Files.Count(f => f.Error is not null)}; типов: {analyzed.Types.Count}. Компиляция не запускалась.");
                setStep(1);
            }
            catch (OperationCanceledException) { setStatus("Анализ отменён. Исходники не изменены."); }
            catch (Exception ex) { setStatus("Ошибка анализа: " + ex.Message); }
            finally { _operationRunning = false; setBusy(false); }
        }
        bool SelectionMatchesAnalysis() =>
            analyzedSelection.Count != 0 &&
            new HashSet<string>(analyzedSelection, StringComparer.OrdinalIgnoreCase)
                .SetEquals(files.Where(f => f.Selected).Select(f => f.Path));
        async Task CreateTemplates()
        {
            if (_pickerOpen || _operationRunning) return;
            if (!SelectionMatchesAnalysis())
            { setStatus("Выбранные исходники изменились после анализа. Повторите синтаксический анализ перед Create."); return; }
            if (!approved) { setStatus("Подтвердите вручную создание новых файлов."); return; }
            SourceType[] chosen = types.Where(t => t.Selected).ToArray();
            if (chosen.Length == 0) { setStatus("Выберите хотя бы один тип."); return; }
            if (!ImportWizardWorkflow.TryValidateDestination(destination, out string directory, out string error))
            { setStatus("Запись недоступна: " + error); return; }
            // The exact plan shown on step four is also the list used for writing.
            ImportPlannedArtifact[] confirmed = plan.ToArray();
            if (confirmed.Length != chosen.Length + 3 ||
                chosen.Any(t => !confirmed.Any(a => a.SourceKey == ImportWizardWorkflow.SourceKey(t))) ||
                confirmed.Any(a => !string.Equals(Path.GetDirectoryName(a.Path), directory, StringComparison.OrdinalIgnoreCase)))
            { setStatus("План устарел. Вернитесь к выбору назначения и обновите Preview."); return; }
            _operationRunning = true;
            _operation?.Cancel(); _operation?.Dispose(); _operation = new CancellationTokenSource();
            CancellationToken token = _operation.Token;
            List<ImportWriteResult> completed = new List<ImportWriteResult>();
            IProgress<int> reporter = new Progress<int>(setProgress);
            setBusy(true); setProgress(0); setStatus("Проверка исходного C# непосредственно перед созданием файлов…");
            bool commitStarted = false;
            try
            {
                string? sourceIssue = await ImportWizardWorkflow.ValidateAnalyzedSourcesAsync(files, token);
                token.ThrowIfCancellationRequested();
                if (sourceIssue is not null)
                {
                    setApproved(false);
                    setPlan(Array.Empty<ImportPlannedArtifact>());
                    setStep(0);
                    setStatus("Create заблокирован: " + sourceIssue + " Ни один output не записан.");
                    return;
                }
                commitStarted = true;
                setStatus("Создание только новых файлов из подтверждённого плана…");
                await Task.Run(async () =>
                {
                    foreach (ImportPlannedArtifact artifact in confirmed)
                    {
                        token.ThrowIfCancellationRequested();
                        // Keep the original CreateNew + Move(overwrite:false) behavior.
                        List<string> written = new List<string>();
                        List<string> failures = new List<string>();
                        await ImportArtifactWriter.WriteNewFileAsync(artifact.Path,
                            ImportWizardWorkflow.ContentFor(artifact, files, chosen),
                            token, written, failures);
                        completed.Add(new ImportWriteResult(artifact.Path,
                            written.Count != 0 ? "Written" :
                            failures.Any(x => x.Contains("файл уже существует, пропущен", StringComparison.Ordinal))
                                ? "Skipped" : "Failed",
                            failures.FirstOrDefault() ?? ""));
                        reporter.Report(completed.Count);
                    }
                }, token);
                setStatus($"Written: {completed.Count(r => r.Outcome == "Written")}; Skipped: {completed.Count(r => r.Outcome == "Skipped")}; Failed: {completed.Count(r => r.Outcome == "Failed")}. No hardware was compiled or verified.");
            }
            catch (OperationCanceledException)
            { setStatus("Отмена записи: уже созданные новые файлы сохранены; остальные не создавались."); }
            catch (Exception ex)
            {
                setStatus("Ошибка записи: " + ex.Message + ". Уже созданные файлы сохранены.");
                completed.Add(new ImportWriteResult(directory, "Failed", ex.Message));
            }
            finally
            {
                if (commitStarted)
                {
                    setResults(completed.ToArray());
                    setModelTargetPath(completed.FirstOrDefault(r => r.Outcome == "Written" &&
                        r.Path.EndsWith(".cwtemplate.json", StringComparison.OrdinalIgnoreCase))?.Path);
                    setStep(4);
                }
                _operationRunning = false;
                setBusy(false);
            }
        }
        void Cancel()
        {
            if (!_operationRunning || _pickerOpen) return;
            _operation?.Cancel();
            setStatus("Операция отменяется. Новые файлы, уже записанные до отмены, сохраняются.");
        }
        void ToggleFile(string target)
        {
            setApproved(false);
            setPlan(Array.Empty<ImportPlannedArtifact>());
            setFiles(files.Select(f =>
                string.Equals(f.Path, target, StringComparison.OrdinalIgnoreCase)
                    ? f with { Selected = !f.Selected } : f).ToArray());
        }
        void ToggleType(string target)
        {
            setApproved(false);
            setTypes(types.Select(t => ImportWizardWorkflow.SourceKey(t) == target
                ? t with { Selected = !t.Selected } : t).ToArray());
        }
        async Task PrepareTemplateStep()
        {
            if (_operationRunning || _pickerOpen) return;
            if (!SelectionMatchesAnalysis())
            { setStep(0); setStatus("Выбранные исходники отличаются от последнего анализа. Повторите анализ, чтобы избежать устаревшего preview."); return; }
            _operationRunning = true;
            _operation?.Cancel(); _operation?.Dispose(); _operation = new CancellationTokenSource();
            CancellationToken token = _operation.Token;
            setApproved(false);
            setBusy(true);
            try
            {
                string? sourceIssue = await ImportWizardWorkflow.ValidateAnalyzedSourcesAsync(files, token);
                token.ThrowIfCancellationRequested();
                if (sourceIssue is not null)
                {
                    setPlan(Array.Empty<ImportPlannedArtifact>());
                    setStatus("Source intake устарел или неполон: " + sourceIssue);
                    setStep(0);
                    return;
                }
                if (!ImportWizardWorkflow.TryValidateDestination(destination, out string output, out string issue))
                {
                    setPlan(Array.Empty<ImportPlannedArtifact>());
                    setStatus("Выберите безопасную папку вывода: " + issue);
                }
                else
                {
                    SourceType[] chosen = types.Where(t => t.Selected).ToArray();
                    IReadOnlyList<ImportPlannedArtifact> newPlan = await Task.Run(() =>
                    {
                        token.ThrowIfCancellationRequested();
                        IReadOnlyList<ImportPlannedArtifact> prepared = ImportWizardWorkflow.Plan(output, chosen);
                        token.ThrowIfCancellationRequested();
                        return prepared;
                    }, token);
                    token.ThrowIfCancellationRequested();
                    setPlan(newPlan);
                }
                setStep(3);
            }
            catch (OperationCanceledException) { setStatus("Подготовка предпросмотра отменена. Файлы не создавались."); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
                or System.Security.SecurityException)
            { setPlan(Array.Empty<ImportPlannedArtifact>()); setStatus("Не удалось построить план: " + ex.Message); }
            finally { _operationRunning = false; setBusy(false); }
        }
        async Task ShowFolder()
        {
            string? written = results.FirstOrDefault(r => r.Outcome == "Written")?.Path;
            if (written is null) return;
            try
            {
                string folder = Path.GetDirectoryName(written)!;
                StorageFolder storage = await Windows.Storage.StorageFolder.GetFolderFromPathAsync(folder);
                bool opened = await Windows.System.Launcher.LaunchFolderAsync(storage);
                if (!opened) setStatus("Windows не смогла открыть папку. Файлы остаются на диске: " + folder);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
                or System.Runtime.InteropServices.COMException or System.Security.SecurityException)
            { setStatus("Не удалось показать папку: " + ex.Message); }
        }
        SourceFile[] filteredFiles = files.Where(f => f.Path.Contains(query, StringComparison.OrdinalIgnoreCase)
            && (!failedOnly || f.Error is not null)).ToArray();
        SourceType[] selectedTypes = types.Where(t => t.Selected).ToArray();
        SourceType? inspected = types.FirstOrDefault(t => ImportWizardWorkflow.SourceKey(t) == previewType);
        ImportPlannedArtifact? preview = plan.FirstOrDefault(a => a.Path == previewOutput)
            ?? plan.FirstOrDefault(a => a.JsonPreview is not null);
        Element body = step == 0
            ? WizardSourceStep.Render(path ?? "", setPath, files, filteredFiles, query, setQuery,
                failedOnly, setFailedOnly, busy, progress, ScanFolder, PickFiles, ToggleFile, Analyze)
            : step == 1
            ? WizardTypesStep.Render(types, warningsOnly, setWarningsOnly, inspected,
                ToggleType, setPreviewType, () => setStep(2), () => setStep(0))
            : step == 2
            ? WizardReadinessStep.Render(selectedTypes, () => setStep(1), () => _ = PrepareTemplateStep())
            : step == 3
            ? WizardTemplateStep.Render(selectedTypes, files, destination, plan, preview, setPreviewOutput,
                approved, setApproved, PickDestination, () => { setApproved(false); setStep(2); }, CreateTemplates, busy)
            : WizardResultStep.Render(results, status,
                () => { setStep(0); setResults(Array.Empty<ImportWriteResult>()); setPlan(Array.Empty<ImportPlannedArtifact>()); },
                templatePath => OpenTemplateInStudio?.Invoke(templatePath),
                ShowFolder);

        return Grid(columns: [GridSize.Px(190), GridSize.Star()], rows: [GridSize.Px(76), GridSize.Star(), GridSize.Px(64)],
            Border(TextBlock("Импорт C#").Bold().FontSize(21).AutomationName("Мастер C sharp"))
                .Padding(16).Background(Theme.LayerFill).Grid(row: 0, column: 0),
            Border(VStack(4, TextBlock("Source inventory → proposed template").Bold().FontSize(18),
                TextBlock("Только C# syntax intake. Ни HWIR, ни RTL, ни независимые evidence не создаются.").FontSize(12)))
                .Padding(12).Background(Theme.LayerFill).Grid(row: 0, column: 1),
            Border(VStack(12,
                TextBlock("Этапы · " + (step + 1) + " из 5").Bold().AutomationName("Положение в мастере"),
                ForEach(Enumerable.Range(0, Steps.Length), i =>
                    Border(TextBlock((i < step ? "✓ " : i == step ? "● " : "○ ") + (i + 1) + ". " + Steps[i])
                        .AutomationName("Шаг " + (i + 1) + " из 5: " + Steps[i] +
                            (i == step ? ", текущий" : i < step ? ", завершён" : ", впереди")))
                        .Padding(9).Background(i == step ? Theme.CardBackground : Theme.LayerFill)
                        .WithKey("ux12-step-" + i)),
                TextBlock("NotRun · C#→RTL").FontSize(12),
                TextBlock("Manual hardware review required").FontSize(12)))
                .Padding(12).Background(Theme.LayerFill).Grid(row: 1, column: 0),
            Border(body).Background(Theme.LayerFill).Grid(row: 1, column: 1),
            Border(TextBlock("Template-only · no Verified hardware").FontSize(12))
                .Padding(10).Background(Theme.LayerFill).Grid(row: 2, column: 0),
            Border(HStack(8, TextBlock(status).FontSize(12).Opacity(0.8).AutomationName("Статус импорта"),
                busy ? ProgressIndeterminate() : Empty(),
                Button("Отменить операцию", Cancel).IsEnabled(_operationRunning && !_pickerOpen)
                    .AutomationName("Отменить сканирование, анализ или создание файлов")))
                .Padding(10).Background(Theme.LayerFill).Grid(row: 2, column: 1));
    }
}

internal static class ImportArtifactWriter
{
    public static string AvailablePath(string directory, string fileName)
    {
        string candidate = Path.Combine(directory, fileName);
        if (!File.Exists(candidate) && !Directory.Exists(candidate)) return candidate;
        string extension = fileName.EndsWith(".cwtemplate.json", StringComparison.OrdinalIgnoreCase)
            ? ".cwtemplate.json" : Path.GetExtension(fileName);
        string stem = extension.Length == 0 ? fileName : fileName[..^extension.Length];
        for (int version = 2; ; version++)
        {
            candidate = Path.Combine(directory, $"{stem}-{version}{extension}");
            if (!File.Exists(candidate) && !Directory.Exists(candidate)) return candidate;
        }
    }

    public static async Task WriteNewFileAsync(string target, string content, CancellationToken token,
        List<string> written, List<string> failures)
    {
        string directory = Path.GetDirectoryName(target)!;
        string temporary = Path.Combine(directory, "." + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            await using (FileStream stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            await using (StreamWriter writer = new StreamWriter(stream, new System.Text.UTF8Encoding(false)))
            { await writer.WriteAsync(content.AsMemory(), token); await writer.FlushAsync(token); }
            token.ThrowIfCancellationRequested();
            File.Move(temporary, target, overwrite: false);
            lock (written) written.Add(target);
        }
                        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (IOException ex) { lock (failures) failures.Add(Path.GetFileName(target) + ": " + (File.Exists(target) ? "файл уже существует, пропущен" : ex.Message)); }
        catch (UnauthorizedAccessException ex) { lock (failures) failures.Add(Path.GetFileName(target) + ": " + ex.Message); }
        finally
        {
            try { if (File.Exists(temporary)) File.Delete(temporary); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}

internal static class InterfaceDecisionDocument
{
    public const string Text = """
# 8080 hardware interface decisions

Status: user-confirmed design decisions. These contracts are agreed for the hardware model; they are not yet implemented in the RTL.

## Clock and reset
- `clk`: one rising-edge clock.
- `reset`: synchronous, active high. Architectural state is cleared while reset is asserted.
- No instruction-cycle timing is inferred from C# source structure or emulator cycle return values.

## Memory
- Synchronous single-beat ready handshake: `mem_req`, `mem_write`, `mem_addr[15:0]`, `mem_wdata[7:0]`, `mem_ready`, `mem_rdata[7:0]`.
- Hold request, address, and write data stable until `mem_ready`.
- Transfer completes on a rising edge with request and ready high. Reads and writes transfer one byte; CPU address increments and 16-bit wrap remain to be implemented and tested.

## I/O
- Separate request/ready channel: `io_req`, `io_write`, `io_port[7:0]`, `io_wdata[7:0]`, `io_ready`, `io_rdata[7:0]`.
- Transfer completes on a rising edge with request and ready high.
- `IN_D8` and `OUT` are incomplete in the source and require manual semantic implementation before mapping.

## Interrupts
- One level-sensitive `irq`, one-cycle `irq_ack`, and external `irq_opcode[7:0]` injected at an instruction boundary.
- Accept only while enabled. Reset disables; `DI` disables immediately; `EI` enables after the following instruction.
- These are approved hardware semantics. The emulator's queued-byte behavior is ambiguous and is not treated as proof of equivalent behavior.

## Implementation status
- The SystemVerilog currently contains disconnected arithmetic and immediate-instruction modules only. The memory, I/O, interrupt, fetch/decode, and unified CPU sequencer are TODO.
- The testbench has not run because no SystemVerilog simulator is available. No processor-level or formal verification is claimed.
""";
}

internal static class WizardSourceStep
{
    public static Element Render(string path, Action<string>? setPath, IReadOnlyList<SourceFile> files,
        IReadOnlyList<SourceFile> filtered, string query, Action<string>? setQuery,
        bool failedOnly, Action<bool>? setFailedOnly, bool busy, int progress,
        Func<Task> scan, Func<Task> pick, Action<string> toggle, Func<Task> analyze)
    {
        return VStack(8,
            TextBlock("1 · Источники C#").Bold().FontSize(23),
            TextBlock("Источник читается как C# syntax only. Никакой компиляции, запуска кода, HWIR или RTL."),
            HStack(8, TextBox(path, setPath, placeholderText: "Локальная папка .cs").Width(420)
                .AutomationName("Папка исходников C sharp"),
                Button("Сканировать папку", () => _ = scan()).IsEnabled(!busy)
                    .AutomationName("Найти C sharp файлы в папке"),
                Button("Добавить .cs…", () => _ = pick()).IsEnabled(!busy)
                    .AutomationName("Выбрать файлы C sharp через Windows picker")),
            HStack(12,
                TextBox(query, setQuery, placeholderText: "Фильтр по пути").Width(300)
                    .AutomationName("Фильтр путей C sharp"),
                CheckBox(failedOnly, value => setFailedOnly?.Invoke(value), label: "Только ошибки чтения")
                    .AutomationName("Показать только файлы с ошибками чтения")),
            TextBlock($"Выбрано {files.Count(f => f.Selected)} из {files.Count}; failed reads: {files.Count(f => f.Error is not null)}; показано {filtered.Count}.")
                .AutomationName("Сводка исходных файлов"),
            HStack(12, TextBlock("Выбор").Bold().Width(90), TextBlock("Файл / полный путь").Bold(),
                TextBlock("Read status").Bold()),
            files.Count == 0
                ? TextBlock("Пока нет .cs-файлов. Используйте Windows picker или сканирование папки.")
                : filtered.Count == 0
                ? TextBlock("Совпадений нет. Сбросьте фильтр или проверьте ошибки чтения.")
                : LazyVStack<SourceFile>(filtered, f => f.Path, (f, _) =>
                    HStack(12,
                        CheckBox(f.Selected, value => toggle(f.Path), label: "")
                            .IsEnabled(!busy).AutomationName("Выбрать файл " + f.Path),
                        VStack(2, TextBlock(Path.GetFileName(f.Path)).Bold(),
                            TextBlock(f.Path).FontSize(11).Opacity(0.8)),
                        TextBlock(f.Error is null ? "Read/NotRun" : "Failed read · " + f.Error)
                            .FontSize(12).AutomationName("Статус чтения " + f.Path)))
                    .Height(275).AutomationName("Таблица выбора файлов C sharp"),
            busy ? HStack(8, ProgressIndeterminate(), TextBlock("Обработано: " + progress)) : Empty(),
            Button("Анализировать выбранные →", () => _ = analyze())
                .IsEnabled(!busy && files.Any(f => f.Selected))
                .AutomationName("Запустить ограниченный синтаксический анализ выбранных C sharp файлов")
        ).Padding(20);
    }
}

internal static class WizardTypesStep
{
    public static Element Render(IReadOnlyList<SourceType> types, bool warningsOnly,
        Action<bool>? setWarningsOnly, SourceType? inspected, Action<string> toggle,
        Action<string?>? selectPreview, Action next, Action back)
    {
        SourceType[] visible = types.Where(t => !warningsOnly || t.Warnings.Count > 0).ToArray();
        (string Key, string Message)[] issues = types.SelectMany(t => t.Warnings.Select((w, i) =>
            (Key: ImportWizardWorkflow.SourceKey(t) + "|" + i, Message: t.Name + " · " + w))).ToArray();
        string[] kinds = types.GroupBy(t => t.Kind).OrderBy(x => x.Key, StringComparer.Ordinal)
            .Select(x => x.Key + ": " + x.Count()).ToArray();
        IReadOnlyList<(string Kind, int Count)> categories = ImportWizardWorkflow.WarningSummary(types);
        return VStack(7,
            TextBlock("2 · Типы и source warnings").Bold().FontSize(23),
            TextBlock("Обнаруженные типы: " + types.Count + " · " + (kinds.Length == 0 ? "пусто" : string.Join("; ", kinds))
                + " · предупреждений: " + issues.Length).AutomationName("Сводка найденных C sharp типов"),
            TextBlock("Категории: " + (categories.Count == 0
                ? "синтаксические предупреждения не обнаружены; аппаратная корректность всё равно неизвестна"
                : string.Join("; ", categories.Select(c => c.Kind + " = " + c.Count)))),
            CheckBox(warningsOnly, value => setWarningsOnly?.Invoke(value), label: "Только типы с предупреждениями")
                .AutomationName("Фильтр типов с предупреждениями"),
            visible.Length == 0
                ? TextBlock("Типы отсутствуют или скрыты фильтром. Проверьте исходные файлы.")
                : LazyVStack<SourceType>(visible, ImportWizardWorkflow.SourceKey, (t, _) =>
                    HStack(12,
                        CheckBox(t.Selected, value => toggle(ImportWizardWorkflow.SourceKey(t)), label: t.Kind + " " + t.Name)
                            .AutomationName("Включить тип " + t.Namespace + "." + t.Name),
                        VStack(2, TextBlock(t.Namespace + " · " + Path.GetFileName(t.File)),
                            TextBlock(t.Members.Count + " членов · " + t.Warnings.Count + " warnings").FontSize(11)),
                        Button("Просмотреть C#", () => selectPreview?.Invoke(ImportWizardWorkflow.SourceKey(t)))
                            .AutomationName("Предпросмотр объявления C sharp типа " + t.Name)))
                    .Height(145).AutomationName("Список C sharp типов"),
            inspected is null
                ? TextBlock("Выберите «Просмотреть C#» для read-only декларации.")
                : VStack(4,
                    TextBlock("Read-only C# declaration · " + inspected.Namespace + "." + inspected.Name).Bold(),
                    TextBlock("Source: " + inspected.File + " · unverified syntax, manual hardware review required"),
                    ScrollView(Border(TextBlock(inspected.Declaration.Length <= 16000
                        ? inspected.Declaration : inspected.Declaration[..16000] + "\n… Preview truncated at 16,000 characters")
                        .FontFamily("Consolas").FontSize(12)
                        .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap)).Padding(8))
                        .Height(86).AutomationName("Предпросмотр исходного объявления только для чтения")),
            TextBlock("Source warnings (syntax and manual review):").Bold(),
            issues.Length == 0
                ? TextBlock("Нет синтаксических предупреждений; semantic admission не выполнялась.")
                : LazyVStack<(string Key, string Message)>(issues, x => x.Key, (w, _) =>
                    TextBlock("⚠ " + w.Message).TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap)
                        .AutomationName("Source warning")).Height(66),
            HStack(8, Button("← К файлам", back).AutomationName("Назад к исходникам"),
                Button("Оценка готовности →", next).IsEnabled(types.Any(t => t.Selected)))
        ).Padding(20);
    }
}

internal static class WizardReadinessStep
{
    public static Element Render(IReadOnlyList<SourceType> selected, Action back, Action next) => VStack(8,
        TextBlock("3 · Ручная оценка").Bold().FontSize(23),
        TextBlock("Selected types: " + selected.Count + ". Это синтаксическая инвентаризация, НЕ compiler admission."),
        TextBlock("Source inventory → proposed template → admitted HWIR → emitted RTL → independently qualified result. Мастер завершится на proposed template.")
            .AutomationName("Граница стадий и доверия"),
        TextBlock("Manual review required: времена, память, side effects, ширина сигналов, reset, platform constraints."),
        TextBlock("NotRun: C#→RTL, HWIR, simulation, formal, independent evidence. Нельзя выводить Verified по исходному C#.")
            .AutomationName("Статус аппаратной верификации NotRun"),
        selected.Count == 0 ? TextBlock("Нет выбранных типов. Вернитесь на шаг 2.") :
            LazyVStack<SourceType>(selected, ImportWizardWorkflow.SourceKey, (t, _) =>
                VStack(4,
                    TextBlock(t.Kind + " " + t.Namespace + "." + t.Name).Bold(),
                    TextBlock("Source: " + t.File),
                    TextBlock("⚠ " + (t.Warnings.Count == 0
                        ? "No syntax warnings; hardware semantics still unknown"
                        : string.Join("; ", t.Warnings.Take(4)))).FontSize(12),
                    TextBlock("Dependencies are syntactic mentions, not validated cross-layer relations.").FontSize(11)
                ).Padding(8)).Height(290).AutomationName("Список ручной проверки типов"),
        HStack(8, Button("← Назад к типам", back), Button("Предпросмотр шаблонов →", next).IsEnabled(selected.Count > 0))
    ).Padding(20);
}

internal static class WizardTemplateStep
{
    public static Element Render(IReadOnlyList<SourceType> selected, IReadOnlyList<SourceFile> files,
        string? destination, IReadOnlyList<ImportPlannedArtifact> plan, ImportPlannedArtifact? preview,
        Action<string?>? selectPreview, bool approved, Action<bool>? setApproved,
        Func<Task> pickDestination, Action back, Func<Task> create, bool busy)
    {
        bool ready = !string.IsNullOrWhiteSpace(destination) && plan.Count == selected.Count + 3;
        SourceFile[] chosenFiles = files.Where(f => f.Selected).ToArray();
        return VStack(6,
            TextBlock("4 · Preview & explicit Create").Bold().FontSize(23),
            TextBlock("Template-only · new files only · ручное подтверждение. Preview/Back/Cancel ничего не записывают."),
            HStack(10, Button("Выбрать папку…", () => _ = pickDestination()).IsEnabled(!busy)
                .AutomationName("Выбрать Windows папку для записи только новых файлов"),
                TextBlock(destination ?? "Папка вывода не выбрана")),
            TextBlock($"Source identity: локальные выбранные пути, НЕ validated digest/manifest. Selected files: {chosenFiles.Length}; types: {selected.Count}.")
                .AutomationName("C sharp source identity и выбранные файлы"),
            chosenFiles.Length == 0
                ? TextBlock("Нет выбранных файлов.")
                : LazyVStack<SourceFile>(chosenFiles, f => f.Path, (f, _) =>
                    TextBlock(f.Path + (f.Error is null ? "" : " · failed read: " + f.Error))
                        .FontSize(11)).Height(54).AutomationName("Список выбранных source files"),
            TextBlock("Planned output artifacts (exact paths at this preview; later collision → Skipped):").Bold(),
            plan.Count == 0 ? TextBlock("Выберите папку вывода для построения плана.") :
                LazyVStack<ImportPlannedArtifact>(plan, p => p.Path, (p, _) =>
                    HStack(8,
                        VStack(2, TextBlock(Path.GetFileName(p.Path)).Bold(),
                            TextBlock(p.Description).FontSize(11), TextBlock(p.Path).FontSize(11)),
                        Button("JSON preview", () => selectPreview?.Invoke(p.Path))
                            .IsEnabled(p.JsonPreview is not null).AutomationName("Просмотреть JSON " + Path.GetFileName(p.Path))
                    )).Height(115).AutomationName("Предпросмотр точных имен создаваемых файлов"),
            preview?.JsonPreview is null ? TextBlock("Выберите JSON для предпросмотра.")
                : VStack(4,
                    TextBlock("Exact JSON payload preview · " + Path.GetFileName(preview.Path)).Bold(),
                    ScrollView(Border(TextBlock(preview.JsonPreview.Length <= 18000
                        ? preview.JsonPreview : preview.JsonPreview[..18000] + "\n… Display truncated; complete JSON will be written")
                        .FontFamily("Consolas").FontSize(11).TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap))
                        .Padding(8)).Height(86).AutomationName("Предпросмотр JSON template только для чтения")),
            TextBlock("Legacy 8080 sample: analysis-8080, hardware-model-8080 и interface-decisions-agreed содержат только 8080-specific решения. Они НЕ автоматически применимы к другим C# источникам.")
                .AutomationName("Предупреждение о legacy 8080 sample"),
            CheckBox(approved, value => setApproved?.Invoke(value),
                label: "Подтверждаю ручной просмотр source identity, selected files и точного плана; Create создаёт только новые шаблоны, НЕ Verified hardware.")
                .IsEnabled(!busy && ready).AutomationName("Явное согласие пользователя на создание новых template файлов"),
            HStack(8, Button("← Ручная оценка", back).IsEnabled(!busy),
                Button("Create · только новые файлы", () => _ = create())
                    .IsEnabled(!busy && ready && approved && selected.Count > 0)
                    .AutomationName("Человеческое подтверждение Create новых файлов без перезаписи"))
        ).Padding(20);
    }
}

internal static class WizardResultStep
{
    public static Element Render(IReadOnlyList<ImportWriteResult> results, string status,
        Action restart, Action<string> openTemplate, Func<Task> showFolder)
    {
        ImportWriteResult? template = results.FirstOrDefault(r => r.Outcome == "Written" &&
            r.Path.EndsWith(".cwtemplate.json", StringComparison.OrdinalIgnoreCase));
        bool anyWritten = results.Any(r => r.Outcome == "Written");
        return VStack(8,
            TextBlock("5 · Результаты записи").Bold().FontSize(23),
            TextBlock(status).AutomationName("Результат импорта"),
            TextBlock($"Written: {results.Count(r => r.Outcome == "Written")} · Skipped: {results.Count(r => r.Outcome == "Skipped")} · Failed: {results.Count(r => r.Outcome == "Failed")}")
                .Bold().AutomationName("Итоги записи по статусам"),
            results.Count == 0 ? TextBlock("Записанных файлов нет. Никакие опубликованные артефакты не изменялись.") :
                LazyVStack<ImportWriteResult>(results, r => r.Path, (r, _) =>
                    HStack(10,
                        TextBlock(r.Outcome).Bold().Width(90).AutomationName("Статус " + r.Outcome),
                        VStack(4, TextBlock(r.Path).FontSize(12),
                            TextBlock(r.Detail).FontSize(11)),
                        r.Outcome == "Written" && r.Path.EndsWith(".cwtemplate.json", StringComparison.OrdinalIgnoreCase)
                            ? Button("Open Template", () => openTemplate(r.Path))
                                .AutomationName("Открыть созданный C sharp template в Studio")
                            : Empty())).Height(320).AutomationName("Written skipped failed результаты"),
            TextBlock("Only CircuitWeave.Template.v1 was created. Open compiled result: unavailable without a separate validated published studio.project.json manifest. No HWIR, RTL, Verified or cross-layer proof.")
                .AutomationName("Ограничение template-only результата"),
            HStack(10,
                Button("Open Template", () => { if (template is not null) openTemplate(template.Path); })
                    .IsEnabled(template is not null).AutomationName("Открыть фактически созданный шаблон"),
                Button("Show Folder", () => _ = showFolder()).IsEnabled(anyWritten)
                    .AutomationName("Показать папку фактически созданных файлов"),
                Button("Импортировать ещё", restart).AutomationName("Начать новый импорт"))
        ).Padding(20);
    }
}
