using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using System.Text.Json;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.WinUI.Components;

internal sealed record TemplatePreviewPanelProps(string Path, Action Back, Action<string> OpenSelected);

internal sealed class TemplatePreviewPanel : Component<TemplatePreviewPanelProps>
{
    private CancellationTokenSource? _operation;
    private bool _operationRunning;
    private bool _pickerOpen;

    public override Element Render()
    {
        (string text, Action<string>? setText) = UseState("Чтение артефакта…");
        (string message, Action<string>? setMessage) = UseState("");
        (string sourcePath, Action<string>? setSourcePath) = UseState(Props.Path);
        (string? editedPath, Action<string?>? setEditedPath) = UseState<string?>(null);
        (bool busy, Action<bool>? setBusy) = UseState(false);
        (string operationPhase, Action<string>? setOperationPhase) = UseState("");

        bool TryBegin(CancellationTokenSource operation)
        {
            if (_operationRunning) return false;
            _operationRunning = true;
            _operation = operation;
            setBusy(true);
            return true;
        }
        bool Owns(CancellationTokenSource operation) => ReferenceEquals(_operation, operation);
        void Finish(CancellationTokenSource operation)
        {
            if (Owns(operation))
            {
                _operation = null;
                _operationRunning = false;
                setOperationPhase("");
                setBusy(false);
            }
            operation.Dispose();
        }

        UseEffect(() => () =>
        {
            _pickerOpen = false;
            _operationRunning = false;
            CancellationTokenSource? operation = _operation;
            _operation = null;
            operation?.Cancel();
        }, Array.Empty<object>());
        UseEffect(() =>
        {
            setSourcePath(Props.Path);
            CancellationTokenSource operation = new CancellationTokenSource();
            if (!TryBegin(operation))
            {
                operation.Dispose();
                setMessage("Предыдущая операция ещё выполняется.");
                return () => { };
            }
            setOperationPhase("loading");
            setMessage("Чтение шаблона…");
            _ = LoadSourceAsync(Props.Path, operation);
            return () =>
            {
                if (Owns(operation))
                {
                    _operation = null;
                    _operationRunning = false;
                    operation.Cancel();
                }
            };
        }, Props.Path);
        bool editable = IsSafeLocalTemplatePath(sourcePath);

        async Task LoadSourceAsync(string path, CancellationTokenSource operation)
        {
            try
            {
                bool loaded = await LoadAsync(path, setText, operation.Token, setMessage, showReadFailure: true);
                if (!loaded && operation.IsCancellationRequested && Owns(operation))
                {
                    setText("Чтение отменено.");
                    setMessage("Чтение шаблона отменено.");
                }
                else if (loaded && Owns(operation)) setMessage("");
            }
            finally { Finish(operation); }
        }

        async Task OpenTemplateAsync()
        {
            if (_operationRunning) return;
            CancellationTokenSource operation = new CancellationTokenSource();
            if (!TryBegin(operation)) { operation.Dispose(); return; }
            try
            {
                _pickerOpen = true;
                setOperationPhase("picker");
                setMessage("Выберите шаблон или закройте диалог, чтобы оставить текущий.");
                string? selected = await StudioFilePicker.PickCircuitWeaveTemplateAsync();
                _pickerOpen = false;
                operation.Token.ThrowIfCancellationRequested();
                if (selected is null)
                { setMessage("Выбор отменён. Текущий шаблон и его изменения сохранены."); return; }
                setOperationPhase("loading");
                setMessage("Чтение выбранного шаблона…");
                bool loaded = await LoadAsync(selected, setText, operation.Token, setMessage, showReadFailure: false);
                if (operation.IsCancellationRequested)
                { if (Owns(operation)) setMessage("Чтение отменено. Текущий шаблон и его изменения сохранены."); return; }
                if (!loaded) return;
                setEditedPath?.Invoke(null);
                setSourcePath(selected);
                setMessage("Шаблон прочитан. Открываю его в Studio…");
                Props.OpenSelected(selected);
            }
            catch (OperationCanceledException)
            { if (Owns(operation)) setMessage("Открытие отменено. Текущий шаблон и его изменения сохранены."); }
            catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
            { if (Owns(operation)) setMessage("Не удалось открыть шаблон: " + ex.Message); }
            finally
            {
                _pickerOpen = false;
                Finish(operation);
            }
        }

        async Task SaveAsync()
        {
            if (_operationRunning) return;
            CancellationTokenSource operation = new CancellationTokenSource();
            if (!TryBegin(operation)) { operation.Dispose(); return; }
            try
            {
                setOperationPhase("saving");
                setMessage("Сохранение новой версии модели…");
                if (!IsSafeLocalTemplatePath(sourcePath))
                { setMessage("Сохранение доступно только для шаблона на локальном fixed drive без reparse-пути."); return; }
                using JsonDocument json = System.Text.Json.JsonDocument.Parse(text);
                string candidate = sourcePath;
                if (editedPath is not null) candidate = editedPath;
                else if (File.Exists(candidate))
                {
                    string extension = candidate.EndsWith(".cwtemplate.json", StringComparison.OrdinalIgnoreCase)
                        ? ".cwtemplate.json" : Path.GetExtension(candidate);
                    string stem = extension.Length == 0 ? candidate : candidate[..^extension.Length];
                    string directory = Path.GetDirectoryName(candidate)!;
                    int version = 2;
                    do { candidate = Path.Combine(directory, $"{stem}.edited-{version++}{extension}"); }
                    while (File.Exists(candidate) || Directory.Exists(candidate));
                }
                if (!IsSafeLocalTemplatePath(candidate))
                { setMessage("Сохранение отменено: целевой путь небезопасен или не находится на локальном fixed drive."); return; }
                string serialized = System.Text.Json.JsonSerializer.Serialize(json.RootElement,
                    new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
                if (editedPath is not null && string.Equals(candidate, editedPath, StringComparison.OrdinalIgnoreCase))
                    await File.WriteAllTextAsync(candidate, serialized, new System.Text.UTF8Encoding(false));
                else
                {
                    await using FileStream output = new FileStream(candidate, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                    await output.WriteAsync(System.Text.Encoding.UTF8.GetBytes(serialized));
                }
                if (Owns(operation))
                {
                    setEditedPath?.Invoke(candidate);
                    setMessage("Сохранено: " + candidate);
                }
            }
            catch (System.Text.Json.JsonException ex) { if (Owns(operation)) setMessage("JSON не сохранён: " + ex.Message); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or System.Security.SecurityException)
            { if (Owns(operation)) setMessage("Ошибка сохранения: " + ex.Message); }
            finally { Finish(operation); }
        }

        void CancelRead()
        {
            if (!_operationRunning || _pickerOpen || operationPhase != "loading") return;
            _operation?.Cancel();
            setMessage("Отмена чтения… текущий шаблон останется без изменений.");
        }

        return ScrollView(VStack(12,
            Button("← Назад к проекту", Props.Back).AutomationName("Вернуться к проекту").IsEnabled(!busy),
            Button("Открыть шаблон…", () => _ = OpenTemplateAsync()).AutomationName("Выбрать шаблон аппаратной модели").IsEnabled(!busy),
            TextBlock("Артефакт CircuitWeave").Bold().FontSize(24),
            TextBlock(sourcePath).FontSize(12).Opacity(0.7),
            TextBlock("Синтаксический анализ не подтверждает аппаратную корректность или выполнение HDL."),
            editable ? TextBox(text, value => setText(value), placeholderText: "JSON аппаратной модели").AutomationName("Редактор JSON модели").IsEnabled(!busy)
                .AcceptsReturn(true).TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap).MinHeight(420) :
                Border(TextBlock(text).FontFamily("Consolas").FontSize(13).TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap))
                    .Padding(16).Background(Theme.CardBackground),
            editable ? Button("Сохранить новую версию модели", () => _ = SaveAsync()).AutomationName("Сохранить JSON модель").IsEnabled(!busy) : Empty(),
            Button("Отменить чтение", CancelRead).AutomationName("Отменить чтение шаблона").IsEnabled(busy && operationPhase == "loading"),
            TextBlock(message).AutomationName("Статус шаблона")
        ).Padding(24));
    }

    private static bool IsSafeLocalTemplatePath(string path)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path) || !path.EndsWith(".cwtemplate.json", StringComparison.OrdinalIgnoreCase)) return false;
            string fullPath = Path.GetFullPath(path);
            string? driveRoot = Path.GetPathRoot(fullPath);
            if (driveRoot is null || new DriveInfo(driveRoot).DriveType != DriveType.Fixed) return false;
            if (File.Exists(fullPath) && (File.GetAttributes(fullPath) & FileAttributes.ReparsePoint) != 0) return false;
            DirectoryInfo? parent = new(Path.GetDirectoryName(fullPath)!);
            if (parent is null || !parent.Exists) return false;
            for (DirectoryInfo? part = parent; part is not null; part = part.Parent)
                if (part.Exists && (part.Attributes & FileAttributes.ReparsePoint) != 0) return false;
            return true;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or System.Security.SecurityException)
        { return false; }
    }

    private static async Task<bool> LoadAsync(string path, Action<string>? setText,
        CancellationToken token, Action<string>? setMessage, bool showReadFailure)
    {
        try
        {
            string content = await File.ReadAllTextAsync(path, token);
            token.ThrowIfCancellationRequested();
            setText?.Invoke(content.Length > 30000 ? content[..30000] + "\n… (показаны первые 30 000 символов)" : content);
            return true;
        }
        catch (OperationCanceledException) { return false; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or System.Security.SecurityException)
        {
            if (!token.IsCancellationRequested)
            {
                string error = "Не удалось прочитать шаблон: " + ex.Message;
                if (showReadFailure) setText?.Invoke(error);
                setMessage?.Invoke(error);
            }
            return false;
        }
    }
}
