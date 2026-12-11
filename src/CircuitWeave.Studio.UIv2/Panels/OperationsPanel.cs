using CircuitWeave.Studio.UIv2.Localization;
using CircuitWeave.Studio.UIv2.State;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Panels;

internal sealed record OperationsProps(OperationsView Snapshot,
    Action<OperationDisplayRow>? RequestCancel, UiLanguage Language);

/// <summary>Passive view of owner-supplied states. No task, token, launch, or cleanup ownership.</summary>
internal sealed class OperationsPanel : Component<OperationsProps>
{
    public override Element Render()
    {
        OperationsView snapshot = Props.Snapshot;
        string L(string en, string ru) => UiStrings.Label(en, ru, Props.Language);
        string Phase(OperationDisplayRow row) => row.Phase switch
        {
            OperationPhase.Starting => L("Starting", "Подготовка"),
            OperationPhase.Running => L("Running", "Выполняется"),
            OperationPhase.Cancelling => L("Cancellation requested", "Отмена запрошена"),
            OperationPhase.CleaningUp => L("Finalizing returned operation", "Обработка возвращённой операции"),
            OperationPhase.Terminal => row.Outcome?.ToString() ?? L("Outcome unavailable", "Итог недоступен"),
            _ => row.Phase.ToString()
        };
        bool IsActive(OperationDisplayRow row) =>
            row.Phase is OperationPhase.Starting or OperationPhase.Running or
                OperationPhase.Cancelling or OperationPhase.CleaningUp;

        int active = snapshot.Rows.Count(IsActive);
        int retained = snapshot.Rows.Count - active;
        return VStack(4,
            TextBlock(L("OPERATIONS / LANE OBSERVATIONS", "ОПЕРАЦИИ / СОСТОЯНИЯ")).Bold().FontSize(12),
            TextBlock(L("Active: ", "Активные: ") + active + " · " +
                L("Retained outcomes: ", "Сохранённые итоги: ") + retained).FontSize(11)
                .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
            snapshot.Rows.Count == 0
                ? TextBlock(L("No observed tool or physical operation.", "Нет наблюдаемых инструментальных операций."))
                : VStack(3, ForEach(snapshot.Rows.OrderByDescending(IsActive).ToArray(), row =>
                {
                    bool canCancel = row.CanRequestCancel && Props.RequestCancel is not null;
                    string subject = DiagnosticPresentation.Preview(row.Subject ?? "", 100);
                    string top = DiagnosticPresentation.Preview(row.Top ?? "", 100);
                    string label = row.Lane + " / " + row.Kind + " · #" + row.RunId;
                    return VStack(2,
                        HStack(4,
                            TextBlock(label + " · " + Phase(row)).FontSize(12)
                                .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                            canCancel ? Button(L("Cancel", "Отмена"), () =>
                            {
                                // The owner also checks current lane/state identity at delivery.
                                if (ReferenceEquals(snapshot, Props.Snapshot))
                                    Props.RequestCancel?.Invoke(row);
                            }).AutomationName(L("Cancel operation ", "Отменить операцию ") + label) : Empty()),
                        subject.Length == 0 && top.Length == 0 ? Empty() :
                            TextBlock(subject + (top.Length == 0 ? "" : " · top: " + top))
                                .FontSize(11).TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                        IsActive(row) ? TextBlock(L("Progress indeterminate", "Точный прогресс неизвестен")).FontSize(11) : Empty(),
                        row.CancelReason != OperationCancelReason.None ?
                            TextBlock(L("Cancel reason: ", "Причина отмены: ") + row.CancelReason).FontSize(11) : Empty(),
                        row.CancelReason == OperationCancelReason.ContextChanged ?
                            TextBlock(L("Context retired; do not apply result to current workspace.",
                                "Контекст сменён; результат не относится к текущей рабочей области."))
                                .FontSize(11).TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap) : Empty(),
                        row.Phase == OperationPhase.Terminal ?
                            TextBlock(L("Last observed lane outcome; not current publication evidence.",
                                "Последний итог операции; не доказательство текущей публикации."))
                                .FontSize(11).TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap) : Empty(),
                        row.HandedOff ? TextBlock(L("Viewer handed off; exit/cleanup not established.",
                            "Viewer передан владельцу; выход и очистка не подтверждены."))
                            .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap).FontSize(11) : Empty(),
                        row.Outcome == CircuitWeave.Studio.ToolProviders.ToolRunStatus.CleanupUnconfirmed ?
                            TextBlock(L("Cleanup unconfirmed; inspect host. No retry grant.",
                                "Очистка не подтверждена; проверьте хост. Повторный запуск не разрешён."))
                                .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap).FontSize(11) : Empty())
                        .WithKey(row.Lane.ToString());
                })),
            TextBlock(L("Lane observations only; no publication or qualification claim.",
                "Только состояния операций; без утверждения о публикации или квалификации."))
                .FontSize(11).TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap));
    }
}
