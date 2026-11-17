using CircuitWeave.Studio.Traces;
using CircuitWeave.Studio.UIv2.Pages;
using CircuitWeave.Studio.UIv2.Safety;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Views;

internal sealed class SimulationWorkspacePage : Component<SessionPageProps>
{
    public override Element Render()
    {
        StudioVcdTimeline? timeline = Props.Session?.Timeline;
        StudioSignalCatalog? catalog = Props.Session?.Signals;
        var signals = catalog?.Signals.Take(8).ToArray() ?? [];
        return VStack(8,
            WorkspaceChrome.Header("Simulation · Waveforms", "Recorded VCD only · no inferred edges", Props.Stale),
            timeline is null || signals.Length == 0
                ? WorkspaceChrome.Empty("No published waveform preview",
                    "Open an admitted VCD publication; a waveform viewer cannot manufacture simulation results.")
                : VStack(8,
                    HStack(12,
                        TextBlock($"VCD tick range: 0–{timeline.LastTimestamp}").Bold(),
                        TextBlock($"{catalog?.Signals.Count} declared signals"),
                        TextBlock(timeline.Truncated ? "Bounded / truncated" : "Bounded preview").Opacity(0.7)),
                    // Content-first: signal rows are first, long explanations below in evidence.
                    Border(ScrollView(VStack(3,
                        ForEach(signals, signal =>
                        {
                            var samples = timeline.Transitions
                                .Where(e => e.VcdCode == signal.VcdCode).Take(12).ToArray();
                            return HStack(8,
                                TextBlock(UiSafetyPolicy.Preview(signal.HierarchicalName, 60))
                                    .Width(245).FontFamily("Cascadia Mono"),
                                TextBlock(samples.Length == 0 ? "No observed transitions" :
                                    string.Join("   ", samples.Select(e =>
                                        $"{e.Timestamp}:{UiSafetyPolicy.Preview(e.Value, 16)}")))
                                    .FontFamily("Cascadia Mono").FontSize(12)
                            ).Padding(10).WithKey(signal.HierarchicalName + "|" + signal.VcdCode);
                        })
                    )).Height(380)).Background(Theme.CardBackground),
                    TextBlock("Transition rows are exact observed samples, not reconstructed signals. " +
                        "Full timeline plotting and indexed scrolling are pending in UIv2; use approved external viewer in the existing Studio.")
                        .FontSize(12).Opacity(0.65),
                    WorkspaceChrome.Disclaimer()
                ).Padding(8)
        );
    }
}

