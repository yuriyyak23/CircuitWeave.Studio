using CircuitWeave.Studio.UIv2.Localization;
using CircuitWeave.Studio.UIv2.Safety;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Xaml;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Shell;

internal sealed record StatusBarProps(string Project, long Revision, bool HasProject,
    bool Loading, string? Message, string? RunPolicyLabel = null,
    UiLanguage Language = UiLanguage.English, string? RequestedModeLabel = null, bool Stale = false);

internal sealed class StatusBar : Component<StatusBarProps>
{
    public override Element Render()
    {
        UiLanguage language = Props.Language;
        string T(string en, string ru) => UiStrings.Label(en, ru, language);
        string project = Props.HasProject ? UiSafetyPolicy.Preview(Props.Project, 40) : UiStrings.NoProject(language);
        string scope = !Props.HasProject ? UiStrings.NoPublication(language)
            : Props.Stale ? T("Stale · retained snapshot", "Устаревший · сохранённый снимок")
            : UiStrings.StructuralOnlyNotVerified(language);
        Element activity = Props.Loading
            ? TextBlock(UiStrings.Loading(language)).FontSize(12).TextWrapping(TextWrapping.Wrap)
            : TextBlock(UiSafetyPolicy.Preview(Props.Message, 140)).FontSize(12).Opacity(0.65)
                .TextWrapping(TextWrapping.Wrap);
        // Keep individual accessible labels (including invariant Snapshot N)
        // and give long localized fields bounded columns with wrapping.
        return Border(VStack(2,
            Grid(columns: [GridSize.Star(), GridSize.Auto, GridSize.Star()], rows: [GridSize.Auto],
                TextBlock(project).FontSize(12).TextWrapping(TextWrapping.Wrap).Grid(row:0,column:0),
                TextBlock(Props.HasProject ? UiStrings.SnapshotRevision(Props.Revision, language) : "—")
                    .FontSize(12).Grid(row:0,column:1),
                TextBlock(scope).FontSize(12).TextWrapping(TextWrapping.Wrap).Grid(row:0,column:2)),
            Grid(columns: [GridSize.Star(), GridSize.Star(), GridSize.Star()], rows: [GridSize.Auto],
                TextBlock(Props.RequestedModeLabel ?? "").FontSize(12).TextWrapping(TextWrapping.Wrap).Grid(row:0,column:0),
                TextBlock(Props.RunPolicyLabel ?? "").FontSize(12).TextWrapping(TextWrapping.Wrap).Grid(row:0,column:1),
                activity.Grid(row:0,column:2))
        ).Padding(6)).Background(Theme.LayerFill);
    }
}
