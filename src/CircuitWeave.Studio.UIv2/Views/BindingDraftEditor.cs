using System.Globalization;
using System.Text.Json.Nodes;
using CircuitWeave.Studio.BindingsExplorer;
using CircuitWeave.Studio.UIv2.Bindings;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hooks;
using Windows.ApplicationModel.DataTransfer;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Views;

internal sealed record BindingDraftProps(BindingMatrixRow Row, string CanonicalManifest);

internal sealed class BindingDraftEditor : Component<BindingDraftProps>
{
    public override Element Render()
    {
        BindingInspectorEntry entry = Props.Row.Entry;
        BindingHardwareIntent hardware = entry.Hardware;
        (bool editing, Action<bool>? edit) = UseState(false);
        (string? width, Action<string>? setWidth) = UseState(Format(hardware.ResultWidth));
        (string? latency, Action<string>? setLatency) = UseState(Format(hardware.LatencyCycles));
        (string? interval, Action<string>? setInterval) = UseState(Format(hardware.InitiationInterval));
        (string? clock, Action<string>? setClock) = UseState(hardware.Clock ?? "");
        (string? reset, Action<string>? setReset) = UseState(hardware.Reset ?? "");
        (string? notice, Action<string>? report) = UseState("");
        if (!editing)
            return Button("Edit binding draft…", () => edit(true));

        void Copy()
        {
            try
            {
                BindingsManifestDocument document = Revise(Props, width, latency, interval, clock, reset);
                DataPackage package = new DataPackage();
                package.SetText(document.CanonicalJson);
                Clipboard.SetContent(package);
                report("Copied hwbindings/v0.2 · proposed · SHA-256 " + document.ManifestDigest +
                    " · new lock and Core admission required");
            }
            catch (Exception ex) when (ex is InvalidDataException or BindingsInspectorException or OverflowException)
            {
                report("Draft refused · " + ex.Message);
            }
            catch (Exception) { report("Draft could not be copied."); }
        }

        Element Field(string label, string value, Action<string> change) =>
            VStack(2, TextBlock(label).FontSize(11),
                TextBox(value, next => { change(next); report(""); }).Width(115).AutomationName(label));
        return VStack(4,
            TextBlock($"Draft · {entry.BindingId} · revision {entry.Revision} · blank removes an optional value").FontSize(12),
            HStack(6, Field("Result width", width, setWidth), Field("Latency cycles", latency, setLatency),
                Field("Initiation interval", interval, setInterval), Field("Clock", clock, setClock),
                Field("Reset", reset, setReset)),
            HStack(6, Button("Copy revised manifest", Copy), Button("Discard", () =>
            {
                setWidth(Format(hardware.ResultWidth));
                setLatency(Format(hardware.LatencyCycles));
                setInterval(Format(hardware.InitiationInterval));
                setClock(hardware.Clock ?? "");
                setReset(hardware.Reset ?? "");
                report("");
                edit(false);
            })),
            TextBlock(notice.Length == 0 ? "Local proposal only. The accepted manifest stays unchanged. Draft resets on row change." : notice)
                .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap).FontSize(11));
    }

    private static string Format(int? value) => value?.ToString(CultureInfo.InvariantCulture) ?? "";

    private static BindingsManifestDocument Revise(BindingDraftProps props, string width, string latency,
        string interval, string clock, string reset)
    {
        BindingInspectorEntry entry = props.Row.Entry;
        JsonObject root = JsonNode.Parse(props.CanonicalManifest)!.AsObject();
        JsonObject binding = root["bindings"]!.AsArray().Single(row =>
            row!["bindingId"]!.GetValue<string>() == entry.BindingId)!.AsObject();
        if (binding["revision"]!.GetValue<int>() != entry.Revision)
            throw new InvalidDataException("Binding revision changed.");
        JsonObject h = binding["hardware"]!.AsObject();
        JsonNode original = h.DeepClone();
        void Number(string name, string text, int min)
        {
            if (text.Length == 0) { h.Remove(name); return; }
            if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int n) || n < min)
                throw new InvalidDataException($"{name} must be an integer ≥ {min}.");
            h[name] = n;
        }
        Number("resultWidth", width, 1);
        Number("latencyCycles", latency, 0);
        Number("initiationInterval", interval, 1);
        if (clock.Length == 0) h.Remove("clock"); else h["clock"] = clock;
        if (reset.Length == 0) h.Remove("reset"); else h["reset"] = reset;
        if (JsonNode.DeepEquals(original, h)) throw new InvalidDataException("No changes.");
        binding["revision"] = checked(entry.Revision + 1);
        binding["evidence"] = new JsonArray();
        if (entry.DeclaredManifestStatus != "blocked") binding["status"] = "proposed";
        return BindingsManifestInspector.ParseManifest(root.ToJsonString());
    }
}
