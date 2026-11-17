using Microsoft.UI.Reactor;
using CircuitWeave.Studio.WinUI.Accessibility;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.WinUI.Components;

internal sealed record WorkbenchTabsProps(
    WorkbenchNavigation Navigation, Action<string> Activate, Action<string> Close, bool Russian = false);

/// <summary>Two distinct keyboard-tab-stop actions per open view: activate and close.</summary>
internal sealed class WorkbenchTabs : Component<WorkbenchTabsProps>
{
    public override Element Render() =>
        ScrollView(HStack(6,
            TextBlock(Props.Russian ? "РАБОЧАЯ ОБЛАСТЬ" : "WORKSPACE").Bold().FontSize(12).Opacity(0.6),
            ForEach(Props.Navigation.Tabs, name =>
                HStack(2,
                    Button((Props.Navigation.ActiveTab == name ? (Props.Russian ? "Активно: " : "Active: ") : "") +
                        Ux14ShellText.Panel(name, Props.Russian),
                        () => Props.Activate(name))
                        .AutomationName((Props.Russian ? "Активировать вкладку " : "Activate tab ") +
                            Ux14ShellText.Panel(name, Props.Russian)).MinHeight(40),
                    Button(Props.Russian ? "Закрыть" : "Close", () => Props.Close(name))
                        .AutomationName((Props.Russian ? "Закрыть вкладку " : "Close tab ") +
                            Ux14ShellText.Panel(name, Props.Russian)).MinHeight(40)
                ).WithKey(name))
        ).Padding(5));
}

internal sealed record WorkbenchNavigationBarProps(
    WorkbenchNavigation Navigation, Action<string> Activate, bool Russian = false);

/// <summary>All original panels remain reachable after tab close/reopen.</summary>
internal sealed class WorkbenchNavigationBar : Component<WorkbenchNavigationBarProps>
{
    public override Element Render() =>
        ScrollView(HStack(6,
            Button(Props.Russian ? "Инженерная аналитика" : "Engineering Analytics",
                () => Props.Activate(WorkbenchNavigation.AnalyticsPanel))
                .AutomationName(Props.Russian ? "Открыть инженерную аналитику" :
                    "Open view Engineering Analytics")
                .ToolTip(Props.Russian ? "Чтение опубликованных данных; НЕ проверка оборудования" :
                    "Read-only source-aware counts and availability; NOT verification")
                .MinHeight(40),
            ForEach(WorkbenchNavigation.AvailablePanels.Where(name => name != "Settings"), name =>
                Button((Props.Navigation.ActiveTab == name ? (Props.Russian ? "Активно: " : "Active: ") : "") +
                    Ux14ShellText.Panel(name, Props.Russian), () => Props.Activate(name))
                    .ToolTip((Props.Russian ? "Открыть " : "Open ") + Ux14ShellText.Panel(name, Props.Russian))
                    .AutomationName((Props.Russian ? "Открыть представление " : "Open view ") +
                        Ux14ShellText.Panel(name, Props.Russian)).MinHeight(40)
                    .WithKey(name))
        ).Padding(5));
}
