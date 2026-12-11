using CircuitWeave.Studio.UIv2.Commands;
using CircuitWeave.Studio.UIv2.DesignSystem;
using CircuitWeave.Studio.UIv2.Localization;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hooks;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Shell;

internal sealed record MainToolbarProps(Action Open, Action? ImportCSharp, Action Refresh, Action Cancel,
    bool HasProject, bool Loading, UiLanguage Language, VisualDensity Density);

/// <summary>One compact command surface, using the existing shell callbacks and guards.</summary>
internal sealed class MainToolbar : Component<MainToolbarProps>
{
    public override Element Render()
    {
        (double width, Action<double> setWidth) = UseState(double.PositiveInfinity);
        int gap = DensityMetrics.For(Props.Density).Gap;
        int padding = DensityMetrics.For(Props.Density).Padding / 2;
        bool narrow = double.IsFinite(width) && width < 440;
        string T(string en, string ru) => UiStrings.Label(en, ru, Props.Language);
        bool Enabled(StudioCommandId command) =>
            CommandPaletteIndex.IsPresentationEnabled(command, Props.HasProject, Props.Loading);

        Element open = Button(T("Open…", "Открыть…"), Props.Open)
            .IsEnabled(Enabled(StudioCommandId.OpenPublication))
            .AutomationName(UiStrings.OpenValidatedPublication(Props.Language));
        Element import = Button(T("Import C#…", "Импорт C#…"), () => Props.ImportCSharp?.Invoke())
            .IsEnabled(Props.ImportCSharp is not null)
            .AutomationName(T("Open C# project import draft", "Открыть черновик импорта проекта C#"));
        Element refresh = Button(T("Refresh", "Обновить"), Props.Refresh)
            .IsEnabled(Enabled(StudioCommandId.RefreshPublication))
            .AutomationName(T("Revalidate current publication", "Повторно проверить текущую публикацию"));
        Element cancel = Button(T("Cancel", "Отмена"), Props.Cancel)
            .IsEnabled(Enabled(StudioCommandId.CancelLoad))
            .AutomationName(T("Cancel publication loading", "Отменить загрузку публикации"));

        // The status bar owns project/run information. Reflow only at small widths.
        return Border((narrow
                ? VStack(gap, HStack(gap, open, import), HStack(gap, refresh, cancel))
                : HStack(gap, open, import, refresh, cancel)).Padding(padding))
            .Background(Theme.LayerFill)
            .AutomationName(T("Studio context toolbar", "Контекстная панель Studio"))
            .OnSizeChanged((_, args) =>
            {
                double next = args.NewSize.Width;
                if (double.IsFinite(next) && Math.Abs(next - width) >= 1)
                    setWidth(next);
            });
    }
}
