using CircuitWeave.Studio.UIv2.State;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace CircuitWeave.Studio.UIv2.Physical;

/// <summary>One view-owned modal for the currently running physical experiment.</summary>
internal sealed class PhysicalProgressDialog
{
    private FrameworkElement? _root;
    private ContentDialog? _dialog;
    private TextBlock? _operation;
    private TextBlock? _input;
    private TextBlock? _status;
    private bool _active;
    private bool _allowClose;
    private bool _cancelRequested;
    private bool _russian;
    private bool _multiple;
    private PhysicalOperationPhase? _phase;
    private Action? _cancel;
    private string _operationText = "";
    private string _inputText = "";

    internal void Attach(FrameworkElement root)
    {
        _root = root;
        root.Loaded += OnLoaded;
        ShowIfNeeded();
    }

    internal void Detach()
    {
        if (_root is not null) _root.Loaded -= OnLoaded;
        _root = null;
        Close();
    }

    private void OnLoaded(object? sender, RoutedEventArgs args) => ShowIfNeeded();

    internal void Update(bool active, string operation, string artifact, string top,
        Action? cancel, bool russian, bool multiple, PhysicalOperationPhase? phase = null)
    {
        bool wasActive = _active;
        _active = active;
        _russian = russian;
        _multiple = multiple;
        _phase = phase;
        _operationText = operation;
        _inputText = russian ? $"Выбранный артефакт: {artifact}\nВыбранный top: {top}" :
            $"Selected artifact: {artifact}\nSelected top: {top}";
        _cancel = cancel;
        if (!active)
        {
            _cancelRequested = false;
            Close();
            return;
        }
        if (!wasActive) _cancelRequested = false;
        Refresh();
        ShowIfNeeded();
    }

    private void Refresh()
    {
        if (_operation is not null) _operation.Text = _operationText;
        if (_input is not null) _input.Text = _inputText;
        if (_status is not null) _status.Text = _phase == PhysicalOperationPhase.CleaningUp
            ? (_russian ? "Завершение обработки результата." : "Finalizing the returned operation.")
            : _cancelRequested || _phase == PhysicalOperationPhase.Cancelling
                ? (_russian ? "Отмена запрошена. Ожидание завершения задачи и очистки провайдера." : "Cancellation requested. Waiting for provider task and cleanup to return.")
                : (_russian ? "Выполняется. Точный прогресс недоступен." : "Running. Exact progress is unavailable.");
        if (_dialog is not null) _dialog.CloseButtonText = _cancel is null ? "" :
            (_cancelRequested ? (_russian ? "Отмена запрошена" : "Cancellation requested") :
                (_multiple ? (_russian ? "Отменить все" : "Cancel all") : (_russian ? "Отменить" : "Cancel")));
    }

    private async void ShowIfNeeded()
    {
        if (!_active || _root?.XamlRoot is null || _dialog is not null) return;
        var progress = new ProgressBar { IsIndeterminate = true, HorizontalAlignment = HorizontalAlignment.Stretch };
        AutomationProperties.SetName(progress, _russian ? "Выполнение эксперимента" : "Experiment in progress");
        _operation = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 16 };
        _input = new TextBlock { TextWrapping = TextWrapping.Wrap };
        _status = new TextBlock { TextWrapping = TextWrapping.Wrap };
        var panel = new StackPanel { Spacing = 12, MinWidth = 360 };
        panel.Children.Add(_operation);
        panel.Children.Add(progress);
        panel.Children.Add(_status);
        panel.Children.Add(_input);
        var dialog = new ContentDialog
        {
            XamlRoot = _root.XamlRoot,
            Title = _russian ? "Выполняется физический эксперимент" : "Physical experiment in progress",
            Content = panel
        };
        _dialog = dialog;
        Refresh();
        dialog.Closing += (_, args) =>
        {
            if (_allowClose) return;
            args.Cancel = true;
            if (_cancelRequested || _cancel is null) return;
            _cancelRequested = true;
            Refresh();
            _cancel();
        };
        bool retryAfterConflict = false;
        try { await dialog.ShowAsync(); }
        catch (InvalidOperationException) { retryAfterConflict = true; /* Another modal may currently own the root. */ }
        finally
        {
            if (ReferenceEquals(_dialog, dialog))
            {
                _dialog = null;
                _allowClose = false;
                _operation = null;
                _input = null;
                _status = null;
                if (!retryAfterConflict) ShowIfNeeded();
            }
        }
        if (retryAfterConflict)
        {
            await Task.Delay(1000);
            ShowIfNeeded();
        }
    }

    private void Close()
    {
        if (_dialog is null) return;
        _allowClose = true;
        try { _dialog.Hide(); }
        catch (InvalidOperationException) { _allowClose = false; }
    }
}
