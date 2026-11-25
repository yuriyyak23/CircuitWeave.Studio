using System.Diagnostics;
using System.IO;
using System.Windows.Automation;

bool viaSampleCmd = args.Length == 4 && args[0] == "--sample-cmd";
if (args.Length != 3 && !viaSampleCmd)
{
    Console.Error.WriteLine("Usage: NativeE2E <UIv2.exe> <studio.project.json> <external-tools.local.json>\n" +
        "   or: NativeE2E --sample-cmd <Open-HybridCPU-UIv2.cmd> <studio.project.json> <external-tools.local.json>");
    return 2;
}

string appPath = viaSampleCmd ? string.Empty : Path.GetFullPath(args[0]);
string sampleCmdPath = viaSampleCmd ? Path.GetFullPath(args[1]) : string.Empty;
string projectPath = Path.GetFullPath(args[viaSampleCmd ? 2 : 1]);
string profilePath = Path.GetFullPath(args[viaSampleCmd ? 3 : 2]);
HashSet<int> wslPidsBefore = Process.GetProcessesByName("wsl").Select(process => process.Id).ToHashSet();
HashSet<int> uiPidsBefore = Process.GetProcessesByName("CircuitWeave.Studio.UIv2")
    .Select(process => process.Id).ToHashSet();
foreach (string required in new[] { viaSampleCmd ? sampleCmdPath : appPath, projectPath, profilePath })
    if (!File.Exists(required)) throw new FileNotFoundException("Native UI E2E input is missing.", required);

Process? app = null;
Process? sampleLauncher = null;

try
{
    if (viaSampleCmd)
    {
        string cmd = Environment.GetEnvironmentVariable("ComSpec") ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.System), "cmd.exe");
        ProcessStartInfo launchSample = new(cmd)
        {
            WorkingDirectory = Path.GetDirectoryName(sampleCmdPath)!,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            Arguments = "/d /c call " + Quote(sampleCmdPath)
        };
        sampleLauncher = Process.Start(launchSample) ??
            throw new InvalidOperationException("Sample CMD launcher did not start.");
        sampleLauncher.OutputDataReceived += (_, _) => { };
        sampleLauncher.ErrorDataReceived += (_, _) => { };
        sampleLauncher.BeginOutputReadLine();
        sampleLauncher.BeginErrorReadLine();
        app = WaitForNewUiProcess(uiPidsBefore, sampleLauncher, TimeSpan.FromSeconds(120));
    }
    else
    {
        app = Process.Start(new ProcessStartInfo
        {
            FileName = appPath,
            WorkingDirectory = Path.GetDirectoryName(appPath)!,
            UseShellExecute = false,
            Arguments = "--project " + Quote(projectPath) + " --external-tools-profile " + Quote(profilePath)
        }) ?? throw new InvalidOperationException("UIv2 apphost did not start.");
    }

    AutomationElement window = WaitForWindow(app, TimeSpan.FromSeconds(45));
    Console.WriteLine(viaSampleCmd
        ? "PASS sample CMD opened its configured publication/profile; opening is passive."
        : "PASS sample apphost opened with explicit publication/profile; opening is passive.");

    InvokeAny(window, ["Open workspace Physical Design", "Открыть рабочую область «Физический этап»"],
        TimeSpan.FromSeconds(20));
    SetValueAny(window, ["Top module", "Верхний модуль"], "scalar_addw_preview", TimeSpan.FromSeconds(10));
    int[] startupWslProcesses = Process.GetProcessesByName("wsl")
        .Select(process => process.Id).Where(pid => !wslPidsBefore.Contains(pid)).ToArray();
    if (startupWslProcesses.Length > 0)
        throw new InvalidOperationException("Opening the publication/profile launched WSL before explicit EDA consent: " +
            string.Join(",", startupWslProcesses));
    Console.WriteLine("PASS Physical Design opened and explicit sample top was selected.");

    InvokeAny(window, ["Explicitly synthesize the accepted RTL for the pinned iCE40 HX-family Yosys flow",
            "Явно синтезировать принятый RTL закреплённым сценарием Yosys для семейства iCE40 HX"],
        TimeSpan.FromSeconds(20));
    string hx = WaitForText(window, text => text.Contains("iCE40 HX-family mapped cells:", StringComparison.Ordinal) &&
        text.Contains("SB_LUT4=32", StringComparison.Ordinal) && text.Contains("SB_CARRY=31", StringComparison.Ordinal),
        TimeSpan.FromSeconds(45));
    RequireContains(hx,
        "DDA2DA1CF022C84A18C56BA05DBB85DFBCB8372ACB9110C3537878133D3F4ED4",
        "30AA795BEC7533DAC08BAD56309EDB6AC70DD33F017C28082D3C1DAE1012112F",
        "E3FC71E404BC3CE5C67B6B5E0A45381096D691B9F1B5EF72FFF25D78D82B7180",
        "9A6EF59E476E80A7BFA074A978A69125CADE4F7B4DC08C8777461AB6138C2289",
        "WSL cgroup v2 · RAM≤4096 MiB · swap=0 · PIDs≤64 · CPU≤2 cores");
    Console.WriteLine("PASS explicit Yosys HX action rendered its mapped-cell result.");

    InvokeAny(window, ["Explicitly synthesize the accepted RTL for the pinned iCE40 HX-family Yosys flow",
            "Явно синтезировать принятый RTL закреплённым сценарием Yosys для семейства iCE40 HX"],
        TimeSpan.FromSeconds(20));
    string repeatedHx = WaitForText(window, text => text.Contains("iCE40 HX-family mapped cells:", StringComparison.Ordinal) &&
        text.Contains("SB_LUT4=32", StringComparison.Ordinal) && text.Contains("SB_CARRY=31", StringComparison.Ordinal),
        TimeSpan.FromSeconds(45));
    RequireContains(repeatedHx, "DDA2DA1CF022C84A18C56BA05DBB85DFBCB8372ACB9110C3537878133D3F4ED4",
        "E3FC71E404BC3CE5C67B6B5E0A45381096D691B9F1B5EF72FFF25D78D82B7180",
        "9A6EF59E476E80A7BFA074A978A69125CADE4F7B4DC08C8777461AB6138C2289",
        "WSL cgroup v2 · RAM≤4096 MiB · swap=0 · PIDs≤64 · CPU≤2 cores");
    if (!hx.Contains("CompletedUnqualified", StringComparison.Ordinal) ||
        !repeatedHx.Contains("CompletedUnqualified", StringComparison.Ordinal))
        throw new InvalidOperationException("Repeated HX runs did not render CompletedUnqualified.");
    Console.WriteLine("PASS repeated explicit Yosys HX action rendered the same unqualified result.");

    string[] nextpnrAction = ["Explicitly run pinned nextpnr on the current exact Yosys HX netlist"];
    InvokeAny(window, nextpnrAction, TimeSpan.FromSeconds(20));
    bool cancelledInFlight = TryInvokeEnabledAny(window,
        ["Cancel the active isolated nextpnr experiment"], TimeSpan.FromSeconds(3));
    if (cancelledInFlight)
    {
        string cancelled = WaitForText(window,
            text => text.Contains("Cancelled", StringComparison.Ordinal) &&
                    !text.Contains("candidate utilization:", StringComparison.Ordinal),
            TimeSpan.FromSeconds(20));
        RequireContains(cancelled, "Cancelled");
        if (!HasUnavailableValue(cancelled, "P&R source SHA") ||
            !HasUnavailableValue(cancelled, "ASC SHA-256") ||
            !HasUnavailableValue(cancelled, "Report SHA-256"))
            throw new InvalidOperationException("Cancelled nextpnr retained an output artifact identity.");
        Console.WriteLine("PASS explicit nextpnr UI Cancel rendered Cancelled without utilization output.");
        InvokeAny(window, nextpnrAction, TimeSpan.FromSeconds(20));
    }
    else
    {
        Console.WriteLine("NotRun: UIA did not observe the active nextpnr Cancel button before completion.");
    }

    string pnr = WaitForText(window, text => text.Contains("candidate utilization:", StringComparison.Ordinal) &&
        text.Contains("CompletedUnqualified", StringComparison.Ordinal) &&
        text.Contains("ICESTORM_LC=34/7680", StringComparison.Ordinal) &&
        text.Contains("SB_IO=128/256", StringComparison.Ordinal), TimeSpan.FromSeconds(60));
    RequireContains(pnr,
        "DDA2DA1CF022C84A18C56BA05DBB85DFBCB8372ACB9110C3537878133D3F4ED4",
        "9A6EF59E476E80A7BFA074A978A69125CADE4F7B4DC08C8777461AB6138C2289",
        "996ED85E63096226880937E18FE967C6B6E3B6C0813A111279D4CB053A0DCAC9",
        "665162EF831BEB63FEC57CC1FABF026D4F584BEF9914E9F35F6D481AB29813CB",
        "E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855",
        "60784FEC96BF04EE1042F94BF13239CB1DCF8B6E6EE871E06578F8459724676F",
        "C23CD3C134AFAAB4EE30AA73463C7102B4691B77A7C13D6A82D32AB68BEEF291",
        "WSL cgroup v2 · RAM≤4096 MiB · swap=0 · PIDs≤64 · CPU≤2 cores");
    if (!pnr.Contains("CompletedUnqualified", StringComparison.Ordinal) ||
        !pnr.Contains("lineage Unmapped", StringComparison.Ordinal))
        throw new InvalidOperationException("nextpnr result did not preserve its unqualified status/lineage.");
    InvokeAny(window, nextpnrAction, TimeSpan.FromSeconds(20));
    string repeatedPnr = WaitForText(window, text => text.Contains("candidate utilization:", StringComparison.Ordinal) &&
        text.Contains("CompletedUnqualified", StringComparison.Ordinal) &&
        text.Contains("ICESTORM_LC=34/7680", StringComparison.Ordinal) &&
        text.Contains("SB_IO=128/256", StringComparison.Ordinal), TimeSpan.FromSeconds(60));
    RequireContains(repeatedPnr, "DDA2DA1CF022C84A18C56BA05DBB85DFBCB8372ACB9110C3537878133D3F4ED4",
        "9A6EF59E476E80A7BFA074A978A69125CADE4F7B4DC08C8777461AB6138C2289",
        "60784FEC96BF04EE1042F94BF13239CB1DCF8B6E6EE871E06578F8459724676F",
        "C23CD3C134AFAAB4EE30AA73463C7102B4691B77A7C13D6A82D32AB68BEEF291");
    Console.WriteLine("PASS explicit nextpnr action and repeat rendered pinned candidate utilization and Unmapped lineage.");

    string[] sky130Action = [
        "Explicitly map the accepted RTL to the pinned SKY130 HD Liberty library for a pre-placement area estimate",
        "Явно отобразить принятый RTL на закреплённую библиотеку SKY130 HD Liberty для оценки площади до размещения"];
    InvokeAny(window, sky130Action, TimeSpan.FromSeconds(20));
    string area = WaitForText(window, text => text.Contains("SKY130 HD TT 0.25 °C / 1.80 V mapped standard-cell area=982.192 µm²",
        StringComparison.Ordinal) && text.Contains("CompletedUnqualified", StringComparison.Ordinal), TimeSpan.FromSeconds(60));
    RequireContains(area, "DDA2DA1CF022C84A18C56BA05DBB85DFBCB8372ACB9110C3537878133D3F4ED4",
        "EC0E1067A35C8BF20B11E58D1E8AC53326067E4DAC84A125CC1B917A3518D0D9",
        "BEA40DBD6918942D0FFD669F0FEF1F5E0DF6439D9232B93FF2B7086DA76A7966",
        "13DE98C9BCA2135D1C1D459F45170067B1A5EAF64A3C8D422FAA8D22695856C0",
        "constraints/timing/power/P&R/signoff NotRun", "lineage Unmapped");
    InvokeAny(window, sky130Action, TimeSpan.FromSeconds(20));
    string repeatedArea = WaitForText(window, text => text.Contains("SKY130 HD TT 0.25 °C / 1.80 V mapped standard-cell area=982.192 µm²",
        StringComparison.Ordinal) && text.Contains("CompletedUnqualified", StringComparison.Ordinal), TimeSpan.FromSeconds(60));
    RequireContains(repeatedArea, "EC0E1067A35C8BF20B11E58D1E8AC53326067E4DAC84A125CC1B917A3518D0D9",
        "13DE98C9BCA2135D1C1D459F45170067B1A5EAF64A3C8D422FAA8D22695856C0",
        "constraints/timing/power/P&R/signoff NotRun", "lineage Unmapped");
    Console.WriteLine("PASS explicit SKY130 HD Liberty mapping and repeat rendered the same pinned pre-placement area.");

    return 0;
}
finally
{
    if (app is not null)
    {
        try
        {
            if (!app.HasExited)
            {
                app.CloseMainWindow();
                if (!app.WaitForExit(5000)) app.Kill(entireProcessTree: true);
            }
        }
        catch (InvalidOperationException) { }
        app.Dispose();
    }
    if (sampleLauncher is not null)
    {
        try
        {
            if (!sampleLauncher.WaitForExit(30000)) sampleLauncher.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException) { }
        sampleLauncher.Dispose();
    }
}

static string Quote(string value) => "\"" + value.Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";

static AutomationElement WaitForWindow(Process process, TimeSpan timeout)
{
    Stopwatch timer = Stopwatch.StartNew();
    while (timer.Elapsed < timeout)
    {
        process.Refresh();
        if (process.HasExited)
            throw new InvalidOperationException("UIv2 exited before creating its native window (" + process.ExitCode + ").");
        if (process.MainWindowHandle != IntPtr.Zero)
        {
            AutomationElement? found = AutomationElement.FromHandle(process.MainWindowHandle);
            if (found is not null) return found;
        }
        Thread.Sleep(200);
    }
    throw new TimeoutException("UIv2 native window did not appear within " + timeout + ".");
}

static Process WaitForNewUiProcess(HashSet<int> existingPids, Process launcher, TimeSpan timeout)
{
    Stopwatch timer = Stopwatch.StartNew();
    while (timer.Elapsed < timeout)
    {
        launcher.Refresh();
        if (launcher.HasExited)
            throw new InvalidOperationException("Sample CMD exited before UIv2 opened (exit " + launcher.ExitCode + ").");
        foreach (Process candidate in Process.GetProcessesByName("CircuitWeave.Studio.UIv2"))
        {
            if (existingPids.Contains(candidate.Id)) { candidate.Dispose(); continue; }
            candidate.Refresh();
            if (candidate.MainWindowHandle != IntPtr.Zero) return candidate;
            candidate.Dispose();
        }
        Thread.Sleep(250);
    }
    throw new TimeoutException("Sample CMD did not create a native UIv2 window within " + timeout + ".");
}

static AutomationElement FindAny(AutomationElement root, string[] names, TimeSpan timeout)
{
    Stopwatch timer = Stopwatch.StartNew();
    while (timer.Elapsed < timeout)
    {
        foreach (string name in names)
        {
            try
            {
                AutomationElement? element = root.FindFirst(TreeScope.Descendants,
                    new PropertyCondition(AutomationElement.NameProperty, name));
                if (element is not null) return element;
            }
            catch (ElementNotAvailableException) { }
        }
        Thread.Sleep(100);
    }
    throw new TimeoutException("None of the UIA elements appeared: " + string.Join(" | ", names));
}

static void InvokeAny(AutomationElement root, string[] names, TimeSpan timeout)
{
    AutomationElement element = FindEnabledAny(root, names, timeout);
    if (element.TryGetCurrentPattern(InvokePattern.Pattern, out object invoke))
    {
        ((InvokePattern)invoke).Invoke();
        return;
    }
    if (element.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out object expand))
    {
        ((ExpandCollapsePattern)expand).Expand();
        return;
    }
    throw new InvalidOperationException("UIA element exposes neither InvokePattern nor ExpandCollapsePattern: " +
        element.Current.Name);
}

static bool TryInvokeEnabledAny(AutomationElement root, string[] names, TimeSpan timeout)
{
    Stopwatch timer = Stopwatch.StartNew();
    while (timer.Elapsed < timeout)
    {
        foreach (string name in names)
        {
            try
            {
                AutomationElement? element = root.FindFirst(TreeScope.Descendants,
                    new PropertyCondition(AutomationElement.NameProperty, name));
                if (element is null || !element.Current.IsEnabled) continue;
                if (!element.TryGetCurrentPattern(InvokePattern.Pattern, out object pattern)) return false;
                ((InvokePattern)pattern).Invoke();
                return true;
            }
            catch (ElementNotAvailableException) { }
        }
        Thread.Sleep(50);
    }
    return false;
}

static AutomationElement FindEnabledAny(AutomationElement root, string[] names, TimeSpan timeout)
{
    Stopwatch timer = Stopwatch.StartNew();
    while (timer.Elapsed < timeout)
    {
        foreach (string name in names)
        {
            try
            {
                AutomationElement? element = root.FindFirst(TreeScope.Descendants,
                    new PropertyCondition(AutomationElement.NameProperty, name));
                if (element is not null && element.Current.IsOffscreen &&
                    element.TryGetCurrentPattern(ScrollItemPattern.Pattern, out object scrollPattern))
                    ((ScrollItemPattern)scrollPattern).ScrollIntoView();
                if (element is not null && element.Current.IsEnabled) return element;
            }
            catch (ElementNotAvailableException) { }
        }
        Thread.Sleep(100);
    }
    string[] observations = names.Select(name =>
    {
        try
        {
            AutomationElement? element = root.FindFirst(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.NameProperty, name));
            return element is null ? name + "=(missing)" : name + "=(enabled=" + element.Current.IsEnabled +
                ", offscreen=" + element.Current.IsOffscreen + ", help=" + element.Current.HelpText + ")";
        }
        catch (ElementNotAvailableException) { return name + "=(unavailable)"; }
    }).ToArray();
    throw new TimeoutException("None of the UIA elements became enabled: " + string.Join(" | ", observations));
}

static void SetValueAny(AutomationElement root, string[] names, string value, TimeSpan timeout)
{
    AutomationElement element = FindAny(root, names, timeout);
    if (!element.TryGetCurrentPattern(ValuePattern.Pattern, out object pattern))
        throw new InvalidOperationException("UIA element does not expose ValuePattern: " + element.Current.Name);
    ((ValuePattern)pattern).SetValue(value);
}

static string WaitForText(AutomationElement root, Func<string, bool> predicate, TimeSpan timeout)
{
    Stopwatch timer = Stopwatch.StartNew();
    string last = "(no accessible text elements)";
    while (timer.Elapsed < timeout)
    {
        try
        {
            AutomationElementCollection elements = root.FindAll(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text));
            string combined = string.Join("\n", elements.Cast<AutomationElement>()
                .Select(ReadText).Where(name => name.Length > 0));
            last = combined;
            if (predicate(combined)) return combined;
        }
        catch (ElementNotAvailableException) { }
        Thread.Sleep(250);
    }
    throw new TimeoutException("Expected native result text did not render within " + timeout +
        ". Last accessible text snapshot:\n" + last[..Math.Min(last.Length, 4000)]);
}

static string SafeName(AutomationElement element)
{
    try { return element.Current.Name; }
    catch (ElementNotAvailableException) { return string.Empty; }
}

static string ReadText(AutomationElement element)
{
    try
    {
        if (element.TryGetCurrentPattern(TextPattern.Pattern, out object pattern))
            return ((TextPattern)pattern).DocumentRange.GetText(10000);
    }
    catch (ElementNotAvailableException) { return string.Empty; }
    catch (InvalidOperationException) { }
    return SafeName(element);
}

static void RequireContains(string value, params string[] pins)
{
    string[] missing = pins.Where(pin => !value.Contains(pin, StringComparison.OrdinalIgnoreCase)).ToArray();
    if (missing.Length > 0)
        throw new InvalidOperationException("Native result omitted expected exact pin(s): " +
            string.Join(",", missing) + " · visible text=" + value[..Math.Min(value.Length, 2600)]);
}

static bool HasUnavailableValue(string text, string label)
{
    int labelAt = text.IndexOf(label, StringComparison.OrdinalIgnoreCase);
    if (labelAt < 0) return false;
    int nextLabel = text.IndexOf(" SHA", labelAt + label.Length, StringComparison.OrdinalIgnoreCase);
    int unavailable = text.IndexOf("Unavailable", labelAt + label.Length, StringComparison.OrdinalIgnoreCase);
    return unavailable >= 0 && (nextLabel < 0 || unavailable < nextLabel);
}
