// UX12 fallback to the baseline wizard until Windows native click-through/QA passes.
// The existing writer and 8080 example documentation live in ImportWizardWindow.cs.
using System.Text.Json;
using CircuitWeave.Studio.WinUI.Components.ImportWizard;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Xaml;
using Windows.Storage.Pickers;
using WinRT.Interop;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.WinUI.Components;

internal sealed class LegacyImportWizardWindow : Component
{
    public static Window? OwnerWindow => ImportWizardWindow.OwnerWindow;
    public static Action<string>? OpenTemplateInStudio => ImportWizardWindow.OpenTemplateInStudio;
    private CancellationTokenSource? _operation;
    private bool _operationRunning;
    private bool _pickerOpen;
    private static readonly string[] Steps = ["Исходники", "Типы", "Готовность", "Шаблоны", "Итог"];

    public override Element Render()
    {
        ReactorWindow? wizardHost = UseWindow();
        (int step, Action<int>? setStep) = UseState(0);
        (string? path, Action<string>? setPath) = UseState("");
        (string? destination, Action<string>? setDestination) = UseState<string?>(null);
        (string query, Action<string>? setQuery) = UseState("");
        (IReadOnlyList<SourceFile> files, Action<IReadOnlyList<SourceFile>>? setFiles) = UseState<IReadOnlyList<SourceFile>>(Array.Empty<SourceFile>());
        (IReadOnlyList<SourceType> types, Action<IReadOnlyList<SourceType>>? setTypes) = UseState<IReadOnlyList<SourceType>>(Array.Empty<SourceType>());
        (IReadOnlyList<string> results, Action<IReadOnlyList<string>>? setResults) = UseState<IReadOnlyList<string>>(Array.Empty<string>());
        (string? modelTargetPath, Action<string>? setModelTargetPath) = UseState<string?>(null);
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
                Windows.Storage.StorageFolder? selected = await picker.PickSingleFolderAsync();
                if (selected is null)
                { setStatus("Выбор папки отменён. Текущее назначение не изменено."); return; }
                setDestination(Path.GetFullPath(selected.Path));
                setStatus("Папка вывода выбрана. Нажмите «Создать шаблоны», чтобы записать новые файлы.");
            }
            catch (Exception ex) when (ex is InvalidOperationException or UnauthorizedAccessException or System.Security.SecurityException or IOException or ArgumentException or System.Runtime.InteropServices.COMException)
            { setStatus("Не удалось выбрать локальную папку вывода: " + ex.Message); }
            finally { _pickerOpen = false; setBusy(false); }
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
                setFiles(found.Select(x => new SourceFile(x, true)).ToArray());
                setStatus(found.Count == 0 ? "В папке не найдено файлов .cs." : $"Найдено файлов: {found.Count}. Будут прочитаны только выбранные .cs.");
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
                IReadOnlyList<Windows.Storage.StorageFile>? selected = await picker.PickMultipleFilesAsync();
                if (selected is null)
                { setStatus("Выбор файлов отменён. Текущий список не изменён."); return; }
                SourceFile[] merged = files.Concat(selected.Select(x => new SourceFile(x.Path, true)))
                    .GroupBy(x => x.Path, StringComparer.OrdinalIgnoreCase).Select(g => g.Last()).ToArray();
                setFiles(merged); setStatus($"Выбрано файлов: {merged.Length}. Анализируется только содержимое .cs.");
            }
            catch (Exception ex) when (ex is InvalidOperationException or UnauthorizedAccessException or System.Security.SecurityException or IOException or ArgumentException or System.Runtime.InteropServices.COMException)
            { setStatus("Не удалось выбрать файлы: " + ex.Message); }
            finally { _pickerOpen = false; setBusy(false); }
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
                setFiles(files.Where(f => !f.Selected).Concat(analyzed.Files).ToArray()); setTypes(analyzed.Types);
                setStatus($"Разобрано файлов: {analyzed.Files.Count(f => f.Error is null)}; ошибок чтения: {analyzed.Files.Count(f => f.Error is not null)}; типов: {analyzed.Types.Count}. Компиляция не запускалась.");
                setStep(1);
            }
            catch (OperationCanceledException) { setStatus("Анализ отменён. Исходники не изменены."); }
            catch (Exception ex) { setStatus("Ошибка анализа: " + ex.Message); }
            finally { _operationRunning = false; setBusy(false); }
        }
        async Task CreateTemplates()
        {
            if (_pickerOpen || _operationRunning) return;
            SourceType[] chosen = types.Where(t => t.Selected).ToArray();
            if (chosen.Length == 0) { setStatus("Выберите хотя бы один тип."); return; }
            if (string.IsNullOrWhiteSpace(destination)) { setStatus("Сначала выберите локальную папку вывода."); return; }
            string outputDirectory;
            try
            {
                outputDirectory = Path.GetFullPath(destination);
                string? driveRoot = Path.GetPathRoot(outputDirectory);
                if (driveRoot is null || new DriveInfo(driveRoot).DriveType != DriveType.Fixed || !Directory.Exists(outputDirectory))
                { setStatus("Запись разрешена только в существующую локальную папку на fixed drive."); return; }
            }
            catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or System.Security.SecurityException)
            { setStatus("Неверная папка вывода: " + ex.Message); return; }
            // Refuse redirections in every existing path component before writing.
            for (DirectoryInfo? part = new DirectoryInfo(outputDirectory); part is not null; part = part.Parent)
                if (part.Exists && (part.Attributes & FileAttributes.ReparsePoint) != 0)
                { setStatus("Запись запрещена: путь содержит ссылку или точку повторной обработки: " + part.FullName); return; }
            _operationRunning = true;
            _operation?.Cancel(); _operation?.Dispose(); _operation = new CancellationTokenSource();
            CancellationToken token = _operation.Token;
            setBusy(true); setProgress(0); List<string> written = new List<string>(); List<string> failures = new List<string>();
            try
            {
                await Task.Run(async () =>
                {
                    Directory.CreateDirectory(outputDirectory);
                    string report = SourceAnalyzer.BuildReport(files.Where(f => f.Selected).ToArray(), chosen);
                    await ImportArtifactWriter.WriteNewFileAsync(ImportArtifactWriter.AvailablePath(outputDirectory, "analysis-8080-import.md"), report, token, written, failures);
                    object model = SourceAnalyzer.BuildHardwareModel(chosen);
                    string modelTarget = ImportArtifactWriter.AvailablePath(outputDirectory, "hardware-model-8080-agreed.cwtemplate.json");
                    setModelTargetPath(modelTarget);
                    await ImportArtifactWriter.WriteNewFileAsync(modelTarget,
                        JsonSerializer.Serialize(model, new JsonSerializerOptions { WriteIndented = true }), token, written, failures);
                    await ImportArtifactWriter.WriteNewFileAsync(ImportArtifactWriter.AvailablePath(outputDirectory, "interface-decisions-agreed.md"),
                        InterfaceDecisionDocument.Text, token, written, failures);
                    foreach (SourceType? type in chosen)
                    {
                        token.ThrowIfCancellationRequested();
                        string safeName = string.Concat(type.Name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
                        string target = ImportArtifactWriter.AvailablePath(outputDirectory, safeName + ".cwtemplate.json");
                        try
                        {
                            var payload = new { format = "CircuitWeave.Template.v1", generatedAtUtc = DateTimeOffset.UtcNow,
                                origin = new { file = type.File, @namespace = type.Namespace, type = type.Name }, kind = type.Kind,
                                members = type.Members, dependencies = type.Dependencies, warnings = type.Warnings,
                                manualImplementationRequired = true, sourceDeclaration = type.Declaration };
                            byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(payload, new JsonSerializerOptions { WriteIndented = true });
                            string temporary = Path.Combine(outputDirectory, "." + Guid.NewGuid().ToString("N") + ".tmp");
                            try
                            {
                                await using (FileStream stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                                {
                                    await stream.WriteAsync(bytes, token);
                                    await stream.FlushAsync(token);
                                }
                                token.ThrowIfCancellationRequested();
                                File.Move(temporary, target, overwrite: false);
                            }
                            finally
                            {
                                try { if (File.Exists(temporary)) File.Delete(temporary); }
                                catch (IOException) { }
                                catch (UnauthorizedAccessException) { }
                            }
                            lock (written) written.Add(target);
                        }
                        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
                        catch (IOException ex) { lock (failures) failures.Add(Path.GetFileName(target) + ": " + (File.Exists(target) ? "файл уже существует, пропущен" : ex.Message)); }
                        catch (UnauthorizedAccessException ex) { lock (failures) failures.Add(Path.GetFileName(target) + ": " + ex.Message); }
                        setProgress(written.Count + failures.Count);
                    }
                });
        setResults(written); setStep(4);
                setStatus(failures.Count == 0 ? $"Создано файлов: {written.Count}." : $"Создано: {written.Count}; ошибок/конфликтов: {failures.Count}. Импорт завершён с ошибками.");
                if (failures.Count > 0) setResults(written.Concat(failures.Select(x => "ПРОПУЩЕНО/ОШИБКА: " + x)).ToArray());
            }
            catch (OperationCanceledException) { setStatus($"Запись отменена. Создано файлов: {written.Count}; созданные файлы сохранены, существующие не перезаписаны."); setResults(written); setStep(4); }
            catch (Exception ex) { setStatus("Сбой записи: " + ex.Message + $" Создано файлов: {written.Count}."); setResults(written); setStep(4); }
            finally { _operationRunning = false; setBusy(false); }
        }
        void Cancel() { _operation?.Cancel(); setStatus("Операция отменяется… исходники остаются без изменений."); }
        void ToggleFile(string target) => setFiles(files.Select(f => f.Path == target ? f with { Selected = !f.Selected } : f).ToArray());
        void ToggleType(string target) => setTypes(types.Select(t => t.File + "|" + t.Name == target ? t with { Selected = !t.Selected } : t).ToArray());
        SourceFile[] filteredFiles = files.Where(f => f.Path.Contains(query, StringComparison.OrdinalIgnoreCase)).ToArray();
        Element body = step == 0 ? LegacyWizardSourceStep.Render(path, setPath, files, filteredFiles, query, setQuery, busy, progress, status, ScanFolder, PickFiles, ToggleFile, Analyze) :
            step == 1 ? LegacyWizardTypesStep.Render(types, ToggleType, () => setStep(2), () => setStep(0)) :
            step == 2 ? LegacyWizardReadinessStep.Render(types.Where(t => t.Selected).ToArray(), () => setStep(1), () => setStep(3)) :
            step == 3 ? LegacyWizardTemplateStep.Render(types.Where(t => t.Selected).ToArray(), destination, PickDestination, () => setStep(2), CreateTemplates, busy) :
            LegacyWizardResultStep.Render(results, status, () => { setStep(0); setResults(Array.Empty<string>()); },
                templatePath => OpenTemplateInStudio?.Invoke(templatePath),
                () => OpenTemplateInStudio?.Invoke(modelTargetPath ?? Path.Combine(destination ?? "", "hardware-model-8080-agreed.cwtemplate.json")));

        return Grid(columns: [GridSize.Star()], rows: [GridSize.Px(76), GridSize.Star(), GridSize.Px(58)],
            Border(VStack(6, TextBlock("Импорт пользовательского процессора").Bold().FontSize(21),
                TextBlock(string.Join("   ›   ", Steps.Select((s, i) => (i == step ? "● " : i < step ? "✓ " : "○ ") + (i + 1) + " " + s))).AutomationName("Шаги мастера")))
                .Padding(18).Background(Theme.LayerFill).Grid(row: 0, column: 0),
            ScrollView(Border(body).Background(Theme.LayerFill)).Grid(row: 1, column: 0),
            Border(HStack(8, TextBlock(status).FontSize(12).Opacity(0.8), busy ? ProgressIndeterminate() : Empty(),
                Button("Отмена", Cancel).IsEnabled(_operationRunning).AutomationName("Отменить чтение или анализ")))
                .Padding(12).Background(Theme.LayerFill).Grid(row: 2, column: 0)).RequestedTheme(ElementTheme.Light);
    }
}

internal static class LegacyWizardSourceStep
{
    public static Element Render(string path, Action<string>? setPath, IReadOnlyList<SourceFile> files, IReadOnlyList<SourceFile> filtered,
        string query, Action<string>? setQuery, bool busy, int progress, string status, Func<Task> scan, Func<Task> pick,
        Action<string> toggle, Func<Task> analyze) => VStack(14,
        TextBlock("1 · Выберите исходники").Bold().FontSize(24),
        TextBlock("Мастер читает только выбранные .cs-файлы. Файлы решения и проекта не открываются; сборка и запуск пользовательского кода не выполняются."),
        HStack(8, TextBox(path, setPath, placeholderText: "Путь к папке с исходниками C#").AutomationName("Папка исходников C#").Width(520),
            Button("Найти .cs в папке", () => _ = scan()).IsEnabled(!busy), Button("Добавить файлы…", () => _ = pick()).IsEnabled(!busy)),
        HStack(8, TextBox(query, setQuery, placeholderText: "Поиск файла").AutomationName("Поиск среди исходников").Width(360),
            TextBlock($"Выбрано: {files.Count(f => f.Selected)} / {files.Count}")),
        files.Count == 0 ? TextBlock("Список пуст. Выберите папку или добавьте файлы.").Opacity(0.7) :
            ScrollView(VStack(5, ForEach(filtered, f => Button((f.Selected ? "☑  " : "☐  ") + f.Path + (f.Error is null ? "" : " · ОШИБКА: " + f.Error), () => toggle(f.Path))
                .AutomationName("Файл исходника " + f.Path).ToolTip(f.Error ?? "Будет прочитан только этот файл.").WithKey(f.Path)))),
        busy ? HStack(8, ProgressIndeterminate(), TextBlock("Обработано файлов: " + progress)) : Empty(),
        Button("Анализировать выбранные файлы →", () => _ = analyze()).IsEnabled(!busy && files.Any(f => f.Selected)).AutomationName("Анализировать выбранные C sharp файлы")
    ).Padding(24);
}

internal static class LegacyWizardTypesStep
{
    public static Element Render(IReadOnlyList<SourceType> types, Action<string> toggle, Action next, Action back) => VStack(12,
        TextBlock("2 · Обзор типов").Bold().FontSize(24),
        TextBlock("Синтаксический обзор по выбранным файлам. Это не компиляция; связи — найденные синтаксические упоминания и могут быть неполными."),
        types.Count == 0 ? TextBlock("Объявления типов не найдены. Вернитесь и проверьте список файлов.") :
        ScrollView(VStack(8, ForEach(types, t => Border(HStack(12,
            Button((t.Selected ? "☑ " : "☐ ") + t.Kind + " " + t.Name, () => toggle(t.File + "|" + t.Name)).AutomationName("Выбрать тип " + t.Name),
            VStack(3, TextBlock(t.Namespace).Bold(), TextBlock(t.File).FontSize(12).Opacity(0.7),
                TextBlock(t.Members.Count + " членов · зависимости: " + (t.Dependencies.Count == 0 ? "не обнаружены" : string.Join(", ", t.Dependencies.Take(6)))),
            TextBlock(t.Warnings.Count == 0 ? "Синтаксические предупреждения не обнаружены; готовность не подтверждена." : string.Join(" · ", t.Warnings)).Opacity(0.8)))
            .Padding(12).Background(Theme.CardBackground).WithKey(t.File + "|" + t.Name))))),
        HStack(8, Button("← К исходникам", back), Button("К оценке готовности →", next).IsEnabled(types.Any(t => t.Selected)))
    ).Padding(24);
}

internal static class LegacyWizardReadinessStep
{
    public static Element Render(IReadOnlyList<SourceType> selected, Action back, Action next) => VStack(12,
        TextBlock("3 · Оценка готовности").Bold().FontSize(24),
        TextBlock("Предварительная эвристическая оценка по синтаксису. Она не доказывает корректность или возможность автоматического преобразования в HDL."),
        ScrollView(VStack(8, ForEach(selected, t => Border(VStack(5, TextBlock(t.Kind + " " + t.Name + " · " + t.Namespace).Bold(),
            TextBlock("Поля/свойства/методы: " + (t.Members.Count == 0 ? "не распознаны" : string.Join("; ", t.Members))),
            TextBlock("Связи: " + (t.Dependencies.Count == 0 ? "синтаксически не обнаружены" : string.Join(", ", t.Dependencies))),
            TextBlock(t.Warnings.Count == 0 ? "⚠ Требует ручной проверки: семантика, временные характеристики, ограничения аппаратной платформы." : "⚠ " + string.Join("\n⚠ ", t.Warnings) + "\n⚠ Семантика и аппаратная реализуемость требуют ручной проверки."))
            .Padding(12).Background(Theme.CardBackground).WithKey(t.File + "|" + t.Name))))),
        HStack(8, Button("← Типы", back), Button("Настроить шаблоны →", next).AutomationName("Подтвердить выбранные типы и перейти к параметрам шаблона"))
    ).Padding(24);
}

internal static class LegacyWizardTemplateStep
{
    public static Element Render(IReadOnlyList<SourceType> selected, string? destination, Func<Task> pickDestination, Action back, Func<Task> create, bool busy)
    {
        bool hasDestination = !string.IsNullOrWhiteSpace(destination);
        string outputDirectory = hasDestination ? Path.GetFullPath(destination!) : "";
        Element fileList = hasDestination
            ? ForEach(selected, t => TextBlock("• " + ImportArtifactWriter.AvailablePath(outputDirectory, t.Name + ".cwtemplate.json") + "  ←  " + t.File + " / " + t.Name).WithKey(t.File + "|" + t.Name))
            : TextBlock("Пока не выбрана. Выберите существующую локальную папку на fixed drive.");
        return VStack(12,
        TextBlock("4 · Создание шаблонов").Bold().FontSize(24),
        TextBlock("Проверьте назначение и список. Запись создаёт новые файлы и не перезаписывает существующие."),
        HStack(8, Button("Выбрать папку вывода…", () => _ = pickDestination()).IsEnabled(!busy).AutomationName("Выбрать локальную папку для новых артефактов"),
            TextBlock(hasDestination ? outputDirectory : "Папка не выбрана")),
        TextBlock("Будут созданы файлы:").Bold(),
        fileList,
        TextBlock("Шаблон содержит происхождение, распознанные члены и синтаксическое объявление. Ручная реализация обязательна; исходные .cs не меняются."),
        TextBlock("Согласованный контракт: rising-edge clk, active-high synchronous reset; память и отдельный I/O по request/ready; IRQ с injected opcode и EI delay. Точные соглашения записываются в interface-decisions-agreed.md. Эти интерфейсы пока не реализованы в RTL."),
        TextBlock(hasDestination ? "Также будут записаны: " + ImportArtifactWriter.AvailablePath(outputDirectory, "analysis-8080-import.md") + "; " + ImportArtifactWriter.AvailablePath(outputDirectory, "hardware-model-8080-agreed.cwtemplate.json") + "; " + ImportArtifactWriter.AvailablePath(outputDirectory, "interface-decisions-agreed.md") + ". При конфликте выбираются новые имена; существующие файлы сохраняются." : "Создание недоступно, пока папка вывода не выбрана."),
        HStack(8, Button("← Готовность", back), Button("Создать шаблоны", () => _ = create()).IsEnabled(!busy && selected.Count > 0 && hasDestination).AutomationName("Подтвердить и создать шаблоны"))
    ).Padding(24);
    }
}

internal static class LegacyWizardResultStep
{
    public static Element Render(IReadOnlyList<string> results, string status, Action restart, Action<string> openInStudio, Action editModel) => VStack(12,
        TextBlock("5 · Результат").Bold().FontSize(24), TextBlock(status).Bold(),
        TextBlock("Созданные файлы и результаты записи"), ScrollView(VStack(6, ForEach(results, x => Border(HStack(10,
            TextBlock(x).FontSize(12),
            !x.StartsWith("ПРОПУЩЕНО/ОШИБКА:", StringComparison.Ordinal) && (x.EndsWith(".cwtemplate.json", StringComparison.OrdinalIgnoreCase) || x.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
                ? Button("Открыть в Studio", () => openInStudio(x)).AutomationName("Открыть артефакт в Studio")
                : Empty()).WithKey(x))))),
        TextBlock("Следующий шаг: откройте шаблоны в Studio и вручную уточните аппаратную семантику. Результат этого мастера не является аппаратной верификацией."),
        Button("Открыть аппаратную модель в редакторе Studio", editModel).AutomationName("Редактировать аппаратную модель в Studio"),
        Button("Импортировать ещё", restart)
    ).Padding(24);
}
