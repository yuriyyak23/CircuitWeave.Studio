using CircuitWeave.Studio.UIv2.Import;
using CircuitWeave.Studio.UIv2.Safety;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Xaml;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Views;

internal sealed record ImportTemplatePageProps(ImportTemplateUiState State,
    Action BrowseSource, Action BrowseDestination, Action Create,
    Action Cancel, Action<ImportTemplateUiState> Save);

/// <summary>Explicit separate authoring document; never a captured source editor.</summary>
internal sealed class ImportTemplatePage : Component<ImportTemplatePageProps>
{
    public override Element Render()
    {
        ImportTemplateUiState s = Props.State;
        void Move(ImportTemplateStep step) => Props.Save(s with { Step = step, Notice = "" });
        Element source = VStack(10,
            TextBlock("1 · Choose C# source").Bold().FontSize(17),
            TextBlock("Manual local file selection; at most 512 KiB. This is NOT the accepted captured source."),
            Button("Choose .cs and scan syntax…", Props.BrowseSource).IsEnabled(!s.Busy)
                .AutomationName("Choose local C sharp file for bounded syntax-only scan"));
        Element types = VStack(9,
            TextBlock("2 · Review types and warnings").Bold().FontSize(17),
            TextBlock("Roslyn SYNTAX only; this is not compiler/semantic admission."),
            TextBlock("Source: " + UiSafetyPolicy.Preview(s.Scan?.Path ?? "", 160)),
            TextBlock("Raw local SHA-256: " + (s.Scan?.RawSha256 ?? "Not scanned")),
            ScrollView(VStack(5,
                ForEach(s.Scan?.Types ?? [], t =>
                    Border(VStack(3,
                        TextBlock(t.Kind + " " + t.Namespace + "." + t.Name +
                            " · span " + t.Start + "+" + t.Length + " · members " + t.Members).Bold(),
                        TextBlock(t.Warnings.Count == 0 ? "No syntax warnings (manual hardware review still required)"
                            : string.Join("; ", t.Warnings)).FontSize(12)
                    ).Padding(7)).Background(Theme.CardBackground)
                        .WithKey(t.Name + ":" + t.Start)),
                ForEach(s.Scan?.Diagnostics ?? [], d =>
                    TextBlock(UiSafetyPolicy.Preview(d, 256)).FontSize(12)
                        .WithKey(d))
            )).Height(230),
            HStack(8,
                Button("Select another source", () => Move(ImportTemplateStep.Source)),
                Button("Continue to manual readiness", () => Move(ImportTemplateStep.Readiness))
            ));
        Element readiness = VStack(9,
            TextBlock("3 · Manual readiness").Bold().FontSize(17),
            TextBlock("This template is NOT verified, not compiled, and does not produce HWIR or RTL. " +
                "You are responsible for reading all warnings and manually implementing hardware semantics."),
            TextBlock("No source compilation, execution, tool registry or evidence acceptance occurs."),
            HStack(8,
                Button("Back to warnings", () => Move(ImportTemplateStep.Types)),
                Button("I reviewed warnings · preview", () =>
                    Props.Save(s with { ManuallyReady = true, Step = ImportTemplateStep.Preview,
                        Notice = "" }))
                    .AutomationName("Confirm manual readiness after reviewing syntax warnings")
            ));
        Element preview = VStack(9,
            TextBlock("4 · Preview editable template").Bold().FontSize(17),
            TextBlock("TEST/authoring template JSON · not a producer publication or a verified hardware model."),
            ScrollView(TextBlock(s.Scan?.Preview ?? "").FontFamily("Cascadia Mono")
                .FontSize(12).TextWrapping(TextWrapping.NoWrap)
                .IsTextSelectionEnabled()).Height(260),
            HStack(8,
                Button("Back", () => Move(ImportTemplateStep.Readiness)),
                Button("Choose output folder…", Props.BrowseDestination)
                    .IsEnabled(s.ManuallyReady && !s.Busy)
            ));
        Element destination = VStack(10,
            TextBlock("5 · Explicit CreateNew").Bold().FontSize(17),
            TextBlock("The following is the EXACT output path. No overwrite, no publication write, " +
                "no auto-accept as hardware evidence."),
            TextBlock(s.Plan?.OutputPath ?? "No destination").Bold()
                .TextWrapping(TextWrapping.Wrap),
            TextBlock("Selected source is re-read and raw SHA-256 checked immediately before Create. " +
                "Any changed input, occupied output or unsafe destination is Blocked."),
            HStack(8,
                Button("Choose another destination…", Props.BrowseDestination).IsEnabled(!s.Busy),
                Button("Back to preview", () => Move(ImportTemplateStep.Preview)).IsEnabled(!s.Busy),
                Button("Create new template file", Props.Create)
                    .IsEnabled(s.ManuallyReady && s.Plan is not null && !s.Busy)
                    .AutomationName("Explicitly create one new local C sharp authoring template")
            ));
        Element result = VStack(10,
            TextBlock("6 · Result").Bold().FontSize(17),
            TextBlock("Outcome: " + (s.Result?.Outcome ?? "Unknown")).Bold(),
            TextBlock(UiSafetyPolicy.Preview(s.Result?.Detail ?? "", 320))
                .TextWrapping(TextWrapping.Wrap),
            TextBlock("No produced template is admitted into StudioWorkspaceSession or marked Verified."),
            Button("Start new import", () => Props.Save(ImportTemplateUiState.Initial)));
        Element current = s.Step switch
        {
            ImportTemplateStep.Source => source,
            ImportTemplateStep.Types => types,
            ImportTemplateStep.Readiness => readiness,
            ImportTemplateStep.Preview => preview,
            ImportTemplateStep.Destination => destination,
            ImportTemplateStep.Result => result,
            _ => source
        };
        return ScrollView(VStack(13,
            HStack(12,
                TextBlock("Import C# Template · local authoring only").Bold().FontSize(22),
                Button("Cancel / close", Props.Cancel)
                    .AutomationName("Cancel local C sharp template wizard, keep publication unchanged")),
            TextBlock("Separate utility document · source → types → readiness → preview → destination → Create → result")
                .FontSize(11).Opacity(0.7),
            s.Busy ? TextBlock("Working (cancel available)…").Bold() : Empty(),
            !string.IsNullOrEmpty(s.Notice)
                ? TextBlock(UiSafetyPolicy.Preview(s.Notice, 300)).TextWrapping(TextWrapping.Wrap)
                : Empty(),
            current
        ).Padding(16)).AutomationName("Explicit C sharp template import wizard");
    }
}
