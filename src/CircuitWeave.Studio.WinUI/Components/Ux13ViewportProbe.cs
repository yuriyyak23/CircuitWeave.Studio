using System.Diagnostics;
using Microsoft.UI.Reactor;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Controls;

namespace CircuitWeave.Studio.WinUI.Components;

/// <summary>
/// Explicit Windows-only snapshot of the *native* realized viewport and process
/// counters. Not a benchmark run automatically, not an estimate of 10k controls.
/// Use after a settled real scroll, repeat for 10/100/884/10k publications.
/// </summary>
internal static class Ux13ViewportProbe
{
    // This measures dispatcher queuing, NOT full mouse/keyboard-to-render latency.
    // A real input p50/p95, layout passes and teardown deltas require Windows UI QA.
    public static async Task<string> MeasureDispatchAsync(
        int samples = 50, CancellationToken cancellationToken = default)
    {
        if (samples is < 1 or > 200)
            return "NotRun: sample count must be 1–200.";
        if (ReactorApp.UIDispatcher is null)
            return "NotRun: WinUI dispatcher unavailable.";
        double[] times = new double[samples];
        for (int i = 0; i < times.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            long start = Stopwatch.GetTimestamp();
            TaskCompletionSource<double> pending = new TaskCompletionSource<double>(
                TaskCreationOptions.RunContinuationsAsynchronously);
            if (ReactorApp.UIDispatcher?.TryEnqueue(() =>
                    pending.TrySetResult(Stopwatch.GetElapsedTime(start).TotalMilliseconds)) != true)
                return "NotRun: WinUI dispatcher refused sampling.";
            // A shutdown dispatcher can accept a queue item that never runs.
            // Never leave a dangling task across tab/project teardown.
            times[i] = await pending.Task.WaitAsync(TimeSpan.FromSeconds(2), cancellationToken);
        }
        Array.Sort(times);
        double p50 = times[(int)Math.Ceiling(samples * 0.50) - 1];
        double p95 = times[(int)Math.Ceiling(samples * 0.95) - 1];
        return $"Windows dispatcher queue proxy: n={samples} p50={p50:F3} ms p95={p95:F3} ms. " +
            "This is NOT complete input-to-render latency; collect that in Windows Performance Analyzer.";
    }

    /// <summary>
    /// Never realize an item just to satisfy focus. Only use the already
    /// recycled/native row when the list has scrolled it into view.
    /// </summary>
    public static bool TryFocusRealized(ItemsRepeater? repeater, int index)
    {
        try
        {
        if (repeater?.TryGetElement(index) is not UIElement root) return false;
            Queue<DependencyObject> queue = new Queue<DependencyObject>();
        queue.Enqueue(root);
        int inspected = 0;
        while (queue.Count != 0 && inspected++ < 64)
        {
            DependencyObject element = queue.Dequeue();
            if (element is Control { IsEnabled: true } control &&
                control.Focus(FocusState.Programmatic))
                return true;
            int count = VisualTreeHelper.GetChildrenCount(element);
            for (int i = 0; i < count && i < 16; ++i)
                queue.Enqueue(VisualTreeHelper.GetChild(element, i));
        }
        return false;
        }
        catch (Exception)
        {
            // Focus is UI affordance only. Never fail the snapshot or force a row
            // to materialize while a concurrent view/filter change is pending.
            return false;
        }
    }

    public static string Capture(DependencyObject? repeater, int admitted, int filtered)
    {
        try
        {
        if (repeater is null)
            return "NotRun: no mounted WinUI ItemsRepeater to inspect.";

        const int maximumVisits = 20_000; // bounded inspection; excess reported, not hidden
        int visited = 0;
        int realizedDirectChildren = VisualTreeHelper.GetChildrenCount(repeater);
            Stack<DependencyObject> pending = new Stack<DependencyObject>();
        pending.Push(repeater);
        while (pending.Count != 0 && visited < maximumVisits)
        {
            DependencyObject current = pending.Pop();
            visited++;
            int count = VisualTreeHelper.GetChildrenCount(current);
            for (int i = count - 1; i >= 0; i--)
                pending.Push(VisualTreeHelper.GetChild(current, i));
        }

        using Process process = Process.GetCurrentProcess();
        process.Refresh();
        long managed = GC.GetTotalMemory(forceFullCollection: false);
        return "MEASURED on this Windows session (NOT proof of recycling): " +
            "admitted=" + admitted + " filtered=" + filtered +
            " · native realized direct children=" + realizedDirectChildren +
            " · descendant visual elements under repeater=" + visited +
            (pending.Count > 0 ? "+ (inspection truncated at 20,000)" : "") +
            " · managed heap=" + managed + " B" +
            " · process working set=" + process.WorkingSet64 + " B" +
            " · private bytes=" + process.PrivateMemorySize64 + " B. " +
            "Capture before/after scroll and teardown; layout passes/input p95 require UI profiler.";
        }
        catch (Exception ex)
        {
            // Optional profiling must never tear down the trusted read-only Workbench.
            return "NotRun: native viewport capture unavailable: " +
                WorkbenchPreview.Text(ex.Message, 160);
        }
    }
}
