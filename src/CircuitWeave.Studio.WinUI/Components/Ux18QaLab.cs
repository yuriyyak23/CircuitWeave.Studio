#if DEBUG
using CircuitWeave.Studio.WinUI.DesignSystem;
using CircuitWeave.Studio.WinUI.Qa;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.WinUI.Components;

/// <summary>
/// DEBUG-only presentation sandbox, not a project source, evaluator or proof.
/// Bounded paging deliberately avoids materializing 100k visual children.
/// </summary>
internal sealed class Ux18QaLab : Component
{
    public override Element Render()
    {
        (int selected, Action<int>? select) = UseState(0);
        (string exampleInput, Action<string>? setExampleInput) = UseState("");
        (int tier, Action<int>? chooseTier) = UseState(100);
        (int page, Action<int>? choosePage) = UseState(0);
        Ux18Scenario example = Ux18QaFixtures.Scenarios[selected];
        int pages = Ux18QaFixtures.PageCount(tier);

        return ScrollView(VStack(12,
            TextBlock("UX18 · developer-only UI Quality Lab").FontSize(24).Bold()
                .AutomationName("UX18 developer-only UI Quality Lab"),
            TextBlock("SYNTHETIC UI FIXTURES · NOT REAL HARDWARE · NOT VERIFIED").Bold()
                .AutomationName("Synthetic fixtures; not hardware evidence"),
            TextBlock("This page does not load or change a StudioWorkspaceSession. " +
                "Fixture labels exercise state semantics; none certify a publication."),
            StudioVisuals.SectionHeader("Fluent / Reactor token and control playground"),
            Border(VStack(8,
                TextBlock("Theme-owned brushes, bounded input and native accessible controls"),
                TextBlock("Shell font / body font / density tokens (not evidence)")
                    .FontFamily(StudioDesignTokens.ShellFont)
                    .FontSize(StudioDesignTokens.BodyFontSize),
                TextBox(exampleInput, value => setExampleInput(value.Length > 64 ? value[..64] : value),
                    placeholderText: "Synthetic UI input, max 64 characters")
                    .AutomationName("UX18 example text input limited to 64 characters"),
                TextBlock("Synthetic input length: " + exampleInput.Length)
                    .AutomationName("Synthetic input character count " + exampleInput.Length),
                StudioVisuals.EmptyState(StudioDisplayStatus.NoArtifact,
                    "Empty read-only card", "A sample Fluent card, not a published artifact.")
            )).Background(Theme.CardBackground).WithBorder(Theme.CardStroke, 1).Padding(12),
            StudioVisuals.SectionHeader("State / provenance examples"),
            ForEach(Enumerable.Range(0, Ux18QaFixtures.Scenarios.Count), i =>
                Button((selected == i ? "Selected: " : "Show: ") +
                    Ux18QaFixtures.Scenarios[i].Id, () => select(i))
                    .AutomationName("Show synthetic state " + Ux18QaFixtures.Scenarios[i].Id)
                    .WithKey(Ux18QaFixtures.Scenarios[i].Id)),
            StudioVisuals.Status(example.State),
            TextBlock(example.Id + " — " + example.Explanation)
                .IsTextSelectionEnabled()
                .AutomationName("Synthetic status " + example.Id + ". " + example.Explanation),
            StudioVisuals.SectionHeader("All current views × five required states"),
            TextBlock("Matrix below is test coverage intent, not an observed GUI pass."),
            ForEach(Ux18QaFixtures.Views, view =>
                TextBlock(view + " | NoProject | Loaded (StructuralOnly) | Stale | Blocked | Unqualified")
                    .AutomationName("QA matrix " + view + " all five states")
                    .WithKey(view)),
            StudioVisuals.SectionHeader("Bounded synthetic list tiers"),
            TextBlock("0 / 10 / 100 / 884 / 10,000 / 100,000 logical items. " +
                "Only 32 synthetic rows are ever materialized per page. This is not a 100k-item virtualization benchmark."),
            HStack(8, ForEach(Ux18QaFixtures.Tiers, n =>
                Button(n.ToString("N0"), () => { chooseTier(n); choosePage(0); })
                    .AutomationName("Set synthetic tier " + n)
                    .WithKey("tier-" + n))),
            TextBlock($"Synthetic tier {tier:N0}; page {page + 1} of {pages}; " +
                $"visible <= {Ux18QaFixtures.PageSize}").AutomationName(
                $"Synthetic tier {tier}, page {page + 1} of {pages}"),
            HStack(8,
                Button("Previous fixture page", () => choosePage(Math.Max(0, page - 1)))
                    .IsEnabled(page > 0),
                Button("Next fixture page", () => choosePage(Math.Min(pages - 1, page + 1)))
                    .IsEnabled(page + 1 < pages)),
            ForEach(Ux18QaFixtures.PageIndices(tier, page), i =>
                TextBlock($"Synthetic item {i:D6} · NoArtifact · NOT VERIFIED")
                    .AutomationName($"Synthetic item {i}, no artifact, not verified")
                    .WithKey("item-" + i)),
            TextBlock("Windows UI Automation, Narrator, DPI, screenshots and input latency " +
                "must be measured on a Windows host; this page alone does not pass those gates.")
        ).Padding(20));
    }
}
#endif
