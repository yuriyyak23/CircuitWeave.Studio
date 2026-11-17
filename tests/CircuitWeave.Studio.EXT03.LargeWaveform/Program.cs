using System.Diagnostics;
using System.Text;
using CircuitWeave.Studio.ToolProviders.External;
using CircuitWeave.Studio.Traces.VcdIndex;
using CircuitWeave.Studio.WaveformViewers;

if (!OperatingSystem.IsWindows() || args.Length != 1)
    throw new ArgumentException("Windows only: pass the absolute path to an operator-pinned external-tools profile.");
var externalProfile = await ExternalToolProfileReader.ReadAsync(args[0]);
var gtkWavePin = externalProfile.Tools.SingleOrDefault(tool =>
    tool.Id.Equals("gtkwave", StringComparison.OrdinalIgnoreCase))
    ?? throw new InvalidDataException("The selected local profile has no GTKWave executable pin.");
if (externalProfile.GtkWaveRuntime is null)
    throw new InvalidDataException("The selected local profile has no GTKWave runtime pin.");
var root = Directory.CreateTempSubdirectory("cw-large-vcd-benchmark-");
var wave = Path.Combine(root.FullName, "synthetic.vcd");
Process? process = null;
string? stagedPath = null;
try
{
    var generation = Stopwatch.StartNew();
    await using (var file = new FileStream(wave, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 20, FileOptions.Asynchronous))
    await using (var writer = new StreamWriter(file, new UTF8Encoding(false), 1 << 20))
    {
        await writer.WriteAsync("$version CircuitWeave synthetic benchmark $end\n$timescale 1 ns $end\n$scope module top $end\n$var wire 2048 ! data $end\n$var wire 2048 ! alias $end\n$upscope $end\n$enddefinitions $end\n");
        var values = new[] { new string('0', 2048), new string('1', 2048), new string('x', 2048), new string('z', 2048) };
        for (var i = 0; i < 525000; i++)
        {
            await writer.WriteAsync("#" + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\nb");
            await writer.WriteAsync(values[i % values.Length]);
            await writer.WriteAsync(" !\n");
        }
    }
    var bytes = new FileInfo(wave).Length;
    if (bytes <= 1024L * 1024 * 1024) throw new Exception("Fixture is below 1 GiB.");
    Console.WriteLine($"Synthetic VCD bytes={bytes} events=525000 width=2048 values=0,1,x,z alias=1 timescale=1ns generation_ms={generation.ElapsedMilliseconds}");
    var fallback = await new VcdIndexedReader().BuildIndexAsync(wave);
    if (fallback.Value is not null) throw new Exception("Bounded VCD index unexpectedly accepted >1 GiB.");
    Console.WriteLine("PASS bounded VCD fallback refuses file above its limit");
    var capture = Stopwatch.StartNew();
    ExternalToolHostSession hostSession = ExternalToolHostSession.Create(externalProfile, root.FullName);
    var profile = new ApprovedViewerProfile("benchmark", ViewerKind.GtkWave,
        gtkWavePin.ExecutablePath, gtkWavePin.ExecutableSha256, true);
    var adapter = new WaveformViewerAdapter(new Profile(profile), new Deny(), new NoRunner());
    var preview = (await adapter.PreviewAsync(new ViewerOpenRequest(ViewerKind.GtkWave, wave))).Preview
        ?? throw new Exception("Large waveform preview refused.");
    Console.WriteLine($"Runtime capture and preview ms={capture.ElapsedMilliseconds} sha256={preview.WaveformSha256}");
    var before = Process.GetProcessesByName("gtkwave").Select(p => { using (p) return p.Id; }).ToHashSet();
    var launch = Stopwatch.StartNew();
    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(90));
    var opened = await new GtkWaveApprovedHandoff().OpenAsync(hostSession, preview,
        userApproved: true, token: deadline.Token);
    if (opened.Status != ViewerStatus.Launched) throw new Exception("Handoff failed: " + opened.Diagnostic);
    var candidates = Process.GetProcessesByName("gtkwave").Where(p => !before.Contains(p.Id)).ToArray();
    if (candidates.Length != 1) { foreach (var p in candidates) p.Dispose(); throw new Exception("Expected exactly one new GTKWave process."); }
    process = candidates[0];
    var handoffMs = launch.ElapsedMilliseconds;
    while (launch.Elapsed < TimeSpan.FromSeconds(120))
    {
        process.Refresh();
        if (process.HasExited) throw new Exception("GTKWave exited before displaying the waveform.");
        if (process.MainWindowTitle.Contains("waveform.vcd", StringComparison.OrdinalIgnoreCase)) break;
        await Task.Delay(200);
    }
    if (!process.MainWindowTitle.Contains("waveform.vcd", StringComparison.OrdinalIgnoreCase))
        throw new TimeoutException("GTKWave window did not report the staged file in 120 seconds.");
    process.Refresh();
    var markerIndex = process.MainWindowTitle.IndexOf("cw-gtkwave-home-", StringComparison.OrdinalIgnoreCase);
    if (markerIndex < 0) throw new Exception("Expected GTKWave temporary snapshot path in the title.");
    stagedPath = Path.Combine(Path.GetTempPath(), process.MainWindowTitle[markerIndex..].Trim());
    if (!File.Exists(stagedPath)) throw new Exception("Expected temporary waveform copy is missing.");
    Console.WriteLine($"GTKWave handoff_ms={handoffMs} window_ms={launch.ElapsedMilliseconds} peak_working_set_bytes={process.PeakWorkingSet64} working_set_bytes={process.WorkingSet64}");
    Console.WriteLine("OBSERVATION: window title only; signal values, aliases, cursor fidelity and cross-viewer parity NOT VERIFIED.");
}
finally
{
    if (process is not null)
    {
        try
        {
            if (!process.HasExited)
            {
                process.CloseMainWindow();
                try { await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10)); }
                catch (TimeoutException) { process.Kill(entireProcessTree: true); await process.WaitForExitAsync(); }
            }
        }
        finally { process.Dispose(); }
    }
    if (stagedPath is not null)
    {
        var cleanupDeadline = DateTime.UtcNow.AddSeconds(10);
        while (File.Exists(stagedPath) && DateTime.UtcNow < cleanupDeadline) await Task.Delay(100);
        if (File.Exists(stagedPath)) Console.WriteLine("WARNING: staged waveform remains after viewer exit: " + stagedPath);
        else Console.WriteLine("PASS staged waveform removed after viewer exit");
    }
    File.Delete(wave);
    root.Delete();
}

sealed class Profile(ApprovedViewerProfile profile) : IApprovedViewerProfileSource
{
    public ValueTask<ApprovedViewerProfile?> FindAsync(ViewerKind viewer, CancellationToken token) => ValueTask.FromResult<ApprovedViewerProfile?>(profile);
}
sealed class Deny : IViewerUserConsent { public ValueTask<bool> ConfirmAsync(ViewerLaunchPreview preview, CancellationToken token) => ValueTask.FromResult(false); }
sealed class NoRunner : IViewerProcessRunner { public Task<ViewerProcessOutcome> RunAsync(ViewerProcessInvocation invocation, CancellationToken token) => throw new InvalidOperationException(); }
