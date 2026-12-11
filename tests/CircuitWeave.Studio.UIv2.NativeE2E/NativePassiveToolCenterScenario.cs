using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Automation;

namespace CircuitWeave.Studio.UIv2.NativeE2E;

// F5 / V2-UX1 / NATIVE-01 D-only. BASE owns explicit opt-in pinned Launch,
// passive Tools menu navigation and orderly exit. No tool probe, consent
// action, picker, process start, profile change, or file write by this test.
internal static class NativePassiveToolCenterScenario
{
    private const string Title = "HybridCPU Studio examples — NOT VERIFIED";
    private const string Trust = "Structural only · not verified";
    private const string SearchName = "Search Tool Center inventory";
    private const string RefreshName = "Refresh local tool setup without starting processes";
    private const string CancelName = "Cancel executable SHA inspection; no approval is granted";
    private const string CountSuffix = " component rows · missing pin is not proof of missing installation";
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(15);

    internal static void Run(AutomationElement shell, Process ownedProcess, bool disposableAccountConfirmed,
        string apphostPath, string apphostSha256, string manifestPath, string manifestSha256,
        string profilePath, string profileSha256, string expectedReadiness, string expectedReason,
        Action openToolCenter, Func<HashSet<string>> captureKnownProcesses)
    {
        if (!OperatingSystem.IsWindows() || !Environment.UserInteractive || !disposableAccountConfirmed)
            throw new InvalidOperationException("Confirmed dedicated interactive Windows desktop required.");
        ArgumentNullException.ThrowIfNull(openToolCenter);
        ArgumentNullException.ThrowIfNull(captureKnownProcesses);
        if (expectedReadiness is not ("Configured" or "Blocked") ||
            !Regex.IsMatch(expectedReason ?? "", @"\A[A-Za-z0-9_-]{1,100}\z", RegexOptions.CultureInvariant))
            throw new ArgumentException("Independently established configured/blocked profile state and reason required.");
        string profile = Path.GetFullPath(profilePath);
        if (profile.Length > 200)
            throw new ArgumentException("Use an independently pinned short profile path; long path case is separate.");
        _ = ownedProcess.Handle;
        int pid = ownedProcess.Id;
        DateTime started = ownedProcess.StartTime.ToUniversalTime();
        IntPtr hwnd = new(shell.Current.NativeWindowHandle);
        string run = Guid.NewGuid().ToString("N");

        void Owner()
        {
            ownedProcess.Refresh();
            if (ownedProcess.HasExited || ownedProcess.StartTime.ToUniversalTime() != started ||
                hwnd == IntPtr.Zero || ownedProcess.MainWindowHandle != hwnd ||
                new IntPtr(shell.Current.NativeWindowHandle) != hwnd || shell.Current.ProcessId != pid ||
                GetForegroundWindow() != hwnd || GetWindowThreadProcessId(hwnd, out uint windowPid) == 0 ||
                windowPid != (uint)pid)
                throw new InvalidOperationException("Lost original foreground shell/process.");
            if (captureKnownProcesses().Count != 0)
                throw new InvalidOperationException("Known EDA process observed during passive tool-center case.");
        }

        void Pins()
        {
            Owner();
            string image = ownedProcess.MainModule?.FileName ??
                throw new InvalidOperationException("Cannot inspect owned image.");
            if (!Path.GetFullPath(image).Equals(Path.GetFullPath(apphostPath), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Owned image differs from pinned apphost.");
            Pin(image, apphostSha256);
            Pin(manifestPath, manifestSha256);
            Pin(profile, profileSha256);
        }

        AutomationElement[] Find(AutomationElement root, ControlType type) =>
            root.FindAll(TreeScope.Descendants, new AndCondition(Automation.ControlViewCondition,
                new PropertyCondition(AutomationElement.ControlTypeProperty, type)))
                .Cast<AutomationElement>().Where(e => e.Current.ProcessId == pid).ToArray();
        AutomationElement? Unique(IEnumerable<AutomationElement> items, string name)
        {
            AutomationElement[] matches = items.Take(2).ToArray();
            if (matches.Length > 1) throw new InvalidOperationException("Ambiguous native control: " + name);
            return matches.SingleOrDefault();
        }
        AutomationElement? Named(ControlType type, string name) =>
            Unique(Find(shell, type).Where(e => e.Current.Name == name), name);
        string[] Labels() => Find(shell, ControlType.Text).Select(e => e.Current.Name).ToArray();
        bool SelectedTab(string expected)
        {
            AutomationElement? tab = Named(ControlType.Tab, "Engineering document tabs");
            if (tab is null) return false;
            AutomationElement[] selected = Find(tab, ControlType.TabItem).Where(e =>
                e.TryGetCurrentPattern(SelectionItemPattern.Pattern, out object pattern) &&
                ((SelectionItemPattern)pattern).Current.IsSelected).ToArray();
            return selected.Length == 1 && selected[0].Current.Name == expected;
        }

        bool Snapshot(string[] labels)
        {
            if (labels.Any(n => n == "STALE" || n.StartsWith("REFUSED:", StringComparison.Ordinal) ||
                n.Contains("STALE · previous accepted snapshot", StringComparison.Ordinal)))
                throw new InvalidOperationException("Accepted sample became stale or refused.");
            string[] revisions = labels.Where(n => n.StartsWith("Snapshot ", StringComparison.Ordinal)).ToArray();
            if (revisions.Length > 1 || revisions.Length == 1 && revisions[0] != "Snapshot 1")
                throw new InvalidOperationException("Expected unambiguous original Snapshot 1.");
            return revisions.Length == 1 && labels.Contains(Title) && labels.Contains(Trust) &&
                !labels.Contains("Loading");
        }

        string? ProfileStatus(string[] labels)
        {
            string[] status = labels.Where(n => n.StartsWith("Profile: ", StringComparison.Ordinal) &&
                n.Contains(" · approval ", StringComparison.Ordinal)).ToArray();
            if (status.Length > 1) throw new InvalidOperationException("Ambiguous profile status.");
            if (status.Length == 1 && !status[0].Contains(" · approval NotRun", StringComparison.Ordinal))
                throw new InvalidOperationException("Passive inspection displayed unexpected approval.");
            return status.SingleOrDefault();
        }

        (int Visible, int Total)? Catalog(string[] labels)
        {
            string[] counts = labels.Where(n => n.StartsWith("Showing ", StringComparison.Ordinal) &&
                n.EndsWith(CountSuffix, StringComparison.Ordinal)).ToArray();
            if (counts.Length > 1) throw new InvalidOperationException("Ambiguous catalog count.");
            if (counts.Length == 0) return null;
            Match match = Regex.Match(counts[0], @"\AShowing ([0-9]+) of ([0-9]+) component rows",
                RegexOptions.CultureInvariant);
            if (!match.Success || !int.TryParse(match.Groups[1].Value, out int visible) ||
                !int.TryParse(match.Groups[2].Value, out int total) || total <= 0 ||
                visible < 0 || visible > total)
                throw new InvalidOperationException("Invalid bounded catalog count observation.");
            return (visible, total);
        }

        string expected = "Profile: " + expectedReadiness + " · " + expectedReason + " · approval NotRun";
        bool Idle(string[] labels) => Snapshot(labels) && SelectedTab("Tool Center") &&
            ProfileStatus(labels) == expected &&
            labels.Contains("Profile JSON (local, not project): " + profile) &&
            Named(ControlType.Button, RefreshName)?.Current.IsEnabled == true &&
            Named(ControlType.Button, CancelName)?.Current.IsEnabled == false;

        void Wait(Func<bool> observation, string description)
        {
            Stopwatch timer = Stopwatch.StartNew();
            while (timer.Elapsed < Limit)
            {
                Owner();
                try { if (observation() && timer.Elapsed < Limit) return; }
                catch (ElementNotAvailableException) { }
                catch (COMException) { }
                Thread.Sleep(100);
            }
            throw new TimeoutException("Native observation not established: " + description);
        }

        ValuePattern Search()
        {
            AutomationElement edit = Named(ControlType.Edit, SearchName) ??
                throw new InvalidOperationException("Missing catalog search.");
            if (!edit.Current.IsEnabled || edit.Current.IsOffscreen ||
                !edit.TryGetCurrentPattern(ValuePattern.Pattern, out object pattern) ||
                ((ValuePattern)pattern).Current.IsReadOnly)
                throw new InvalidOperationException("Catalog search UIA value is unavailable.");
            return (ValuePattern)pattern;
        }

        Pins();
        Wait(() => Snapshot(Labels()) && SelectedTab("Project Overview"), "fresh admitted Overview");
        openToolCenter();
        Wait(() => Idle(Labels()) && Catalog(Labels()) is { } rows && rows.Visible == rows.Total,
            "idle passive profile and unfiltered positive catalog");
        Pins();
        int total = Catalog(Labels())?.Total ?? throw new InvalidOperationException("Catalog disappeared.");
        if (Search().Current.Value != "") throw new InvalidOperationException("Expected empty initial search.");
        Emit(new { kind = "passive-tool-center-start", run, pid, started, expectedReadiness, expectedReason,
            apphostSha256, manifestSha256, profileSha256, catalogRows = total });

        // Negative search is deliberately not a tool name; require the explicit
        // empty state and unchanged inventory total, then restore exact baseline.
        const string noMatch = "qa-no-catalog-match-7dc49f9d1c5b";
        Owner();
        Search().SetValue(noMatch);
        Wait(() =>
        {
            string[] labels = Labels();
            return Idle(labels) && Search().Current.Value == noMatch &&
                Catalog(labels) == (0, total) &&
                labels.Contains("No matching inventory rows. Clear the search or filter.");
        }, "negative search and unchanged total");
        Pins();
        Owner();
        Search().SetValue("");
        Wait(() => Idle(Labels()) && Search().Current.Value == "" &&
            Catalog(Labels()) == (total, total), "restored unfiltered catalog");
        Pins();
        Emit(new { kind = "passive-tool-center-search", run, total, noMatchObserved = true,
            restored = true, approval = "NotRun" });

        // Do not infer completion of a refresh merely from unchanged labels.
        // Observe an actual busy checkpoint when available; a fast refresh can
        // complete between samples, which leaves this lifecycle case NotRun.
        Owner();
        AutomationElement refresh = Named(ControlType.Button, RefreshName) ??
            throw new InvalidOperationException("Missing passive refresh action.");
        if (!refresh.Current.IsEnabled || refresh.Current.IsOffscreen ||
            !refresh.TryGetCurrentPattern(InvokePattern.Pattern, out object invoke))
            throw new InvalidOperationException("Passive refresh action unavailable.");
        ((InvokePattern)invoke).Invoke();
        bool busyObserved = false;
        Wait(() =>
        {
            string[] labels = Labels();
            if (!Snapshot(labels) || !SelectedTab("Tool Center")) return false;
            string? state = ProfileStatus(labels);
            if (state?.EndsWith(" · reading…", StringComparison.Ordinal) == true &&
                Named(ControlType.Button, RefreshName)?.Current.IsEnabled == false)
                busyObserved = true;
            return Idle(labels) && Catalog(labels) == (total, total) && Search().Current.Value == "";
        }, "return to expected passive profile/catalog");
        Pins();
        if (!Idle(Labels()) || Catalog(Labels()) != (total, total))
            throw new InvalidOperationException("Final profile/catalog observation changed.");
        Emit(new { kind = "passive-tool-center-refresh", run, busyObserved,
            lifecycle = busyObserved ? "ObservedBusyThenIdle" : "NotRun",
            finalPassiveStateObserved = true, catalogRows = total, approval = "NotRun",
            acceptance = "NotEstablished" });
        // BASE caller owns orderly exit, post-close pins, known process checks
        // and raw receipt. Point samples do not prove continuous no-launch.
        // Missing profile, damaged file, profile changes, cancel, active probe
        // refusal, catalog membership completeness and native release separate.
    }

    private static void Pin(string path, string expected)
    {
        if (expected.Length != 64 || !expected.All(Uri.IsHexDigit))
            throw new ArgumentException("Independent SHA-256 required.");
        using FileStream stream = File.OpenRead(path);
        if (!Convert.ToHexString(SHA256.HashData(stream)).Equals(expected, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Pinned file identity mismatch.");
    }

    private static void Emit<T>(T record) => Console.WriteLine(JsonSerializer.Serialize(record));
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
}
