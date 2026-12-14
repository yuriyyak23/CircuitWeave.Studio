using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows.Automation;
using CircuitWeave.Studio.UIv2.NativeE2E;

if (args.Length > 0 && args[0] == "--mode-preference")
    return RunModePreferenceScenario(args);

bool viaSampleCmd = args.Length >= 4 && args[0] == "--sample-cmd";
bool coreCandidateProject = args.Length is 7 or 8 && args[0] == "--candidate-project";
bool emptyPhysicalPrerequisite = args.Length == 4 && args[3] == "--empty-physical-prerequisite";
bool workspaceRetention = args.Length == 4 && args[3] == "--workspace-retention";
bool corePowerOnly = coreCandidateProject && args.Any(arg => arg is "--power-only" or "--power-cancel" or "--power-missing-activity");
bool corePowerCancel = coreCandidateProject && args.Contains("--power-cancel", StringComparer.Ordinal);
bool corePowerMissingActivity = coreCandidateProject && args.Contains("--power-missing-activity", StringComparer.Ordinal);
bool coreNextpnrOnly = coreCandidateProject && args.Contains("--nextpnr-only", StringComparer.Ordinal);
bool coreOpenRoadOnly = coreCandidateProject && args.Contains("--openroad-only", StringComparer.Ordinal);
bool openRoadSaveOnly = args.Contains("--openroad-save-only", StringComparer.Ordinal);
bool openRoadOnly = args.Contains("--openroad-only", StringComparer.Ordinal) || openRoadSaveOnly;
bool openStaOnly = args.Contains("--opensta-only", StringComparer.Ordinal);
bool openRoadStaleRuntime = args.Contains("--openroad-stale-runtime", StringComparer.Ordinal);
string? openRoadProfileFailureMode = args.FirstOrDefault(arg =>
    arg is "--openroad-missing-runtime" or "--openroad-mismatched-pin");
if ((!viaSampleCmd && !coreCandidateProject && args.Length != 3 &&
        !(args.Length == 4 && (openRoadProfileFailureMode is not null || emptyPhysicalPrerequisite || workspaceRetention))) ||
    (viaSampleCmd && args.Length is not (4 or 5)) ||
    (coreCandidateProject && (args.Length != 7 && !(args.Length == 8 &&
        (corePowerOnly || corePowerMissingActivity || coreNextpnrOnly || coreOpenRoadOnly)))) ||
    (!viaSampleCmd && !coreCandidateProject && args.Length is not (3 or 4)))
{
    Console.Error.WriteLine("Usage: NativeE2E <UIv2.exe> <studio.project.json> <external-tools.local.json>\n" +
        "   or: NativeE2E --sample-cmd <Open-HybridCPU-UIv2.cmd> <studio.project.json> <external-tools.local.json>\n" +
        "   or: NativeE2E <UIv2.exe> <studio.project.json> <external-tools.local.json> --empty-physical-prerequisite\n" +
        "   or: NativeE2E <UIv2.exe> <HybridCPU sample studio.project.json> <external-tools.local.json> --workspace-retention\n" +
        "   or: NativeE2E --candidate-project <UIv2.exe> <studio.project.json> <external-tools.local.json> <artifact-id> <source-sha256> <top>");
    return 2;
}

string appPath = viaSampleCmd ? string.Empty : Path.GetFullPath(args[coreCandidateProject ? 1 : 0]);
string sampleCmdPath = viaSampleCmd ? Path.GetFullPath(args[1]) : string.Empty;
string projectPath = Path.GetFullPath(args[viaSampleCmd ? 2 : coreCandidateProject ? 2 : 1]);
string profilePath = Path.GetFullPath(args[viaSampleCmd ? 3 : coreCandidateProject ? 3 : 2]);
string candidateArtifactId = coreCandidateProject ? args[4] : string.Empty;
string candidateSourceSha = coreCandidateProject ? args[5] : string.Empty;
string candidateTop = coreCandidateProject ? args[6] : string.Empty;
string? profileFixtureRoot = null;
string? staleRuntimeFile = null;
byte[]? staleRuntimeOriginalBytes = null;
if (corePowerMissingActivity)
{
    profileFixtureRoot = Directory.CreateTempSubdirectory("cw-power-missing-activity-").FullName;
    JsonObject document = JsonNode.Parse(await File.ReadAllTextAsync(profilePath))?.AsObject() ??
        throw new InvalidDataException("Power missing-activity fixture could not parse the source profile.");
    JsonObject activity = document["openroadPowerActivity"]?.AsObject() ??
        throw new InvalidDataException("Power missing-activity fixture requires the activity profile.");
    activity["activityVcdPath"] = Path.Combine(profileFixtureRoot, "missing-activity.vcd");
    profilePath = Path.Combine(profileFixtureRoot, "external-tools.local.json");
    await File.WriteAllTextAsync(profilePath, document.ToJsonString());
}
if (openRoadStaleRuntime)
{
    if (!viaSampleCmd || args.Length != 5 || openRoadOnly || openRoadProfileFailureMode is not null)
        throw new ArgumentException("--openroad-stale-runtime requires --sample-cmd and cannot be combined with other OpenROAD test modes.");
    JsonObject document = JsonNode.Parse(await File.ReadAllTextAsync(profilePath))?.AsObject() ??
        throw new InvalidDataException("OpenROAD stale-runtime test could not parse the active profile.");
    JsonObject runtime = document["openroadWslRuntime"]?.AsObject() ??
        throw new InvalidDataException("OpenROAD stale-runtime test requires a pinned runtime profile.");
    string runtimeDirectory = runtime["runtimeDirectory"]?.GetValue<string>() ??
        throw new InvalidDataException("OpenROAD stale-runtime profile has no runtime directory.");
    string lockFile = runtime["lockFilePath"]?.GetValue<string>() ??
        throw new InvalidDataException("OpenROAD stale-runtime profile has no runtime lock file.");
    profileFixtureRoot = Directory.CreateTempSubdirectory("cw-openroad-stale-runtime-").FullName;
    string isolatedRuntimeDirectory = Path.Combine(profileFixtureRoot, "runtime");
    Directory.CreateDirectory(isolatedRuntimeDirectory);
    foreach (string directory in Directory.EnumerateDirectories(runtimeDirectory, "*", SearchOption.AllDirectories))
    {
        if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("OpenROAD stale-runtime fixture refuses a reparse directory.");
        Directory.CreateDirectory(Path.Combine(isolatedRuntimeDirectory,
            Path.GetRelativePath(runtimeDirectory, directory)));
    }
    foreach (string file in Directory.EnumerateFiles(runtimeDirectory, "*", SearchOption.AllDirectories))
    {
        if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("OpenROAD stale-runtime fixture refuses a reparse file.");
        File.Copy(file, Path.Combine(isolatedRuntimeDirectory, Path.GetRelativePath(runtimeDirectory, file)));
    }
    runtime["runtimeDirectory"] = isolatedRuntimeDirectory;
    profilePath = Path.Combine(profileFixtureRoot, "external-tools.local.json");
    await File.WriteAllTextAsync(profilePath, document.ToJsonString());
    using JsonDocument lockDocument = JsonDocument.Parse(await File.ReadAllBytesAsync(lockFile));
    JsonElement pin = lockDocument.RootElement.GetProperty("files").EnumerateArray()
        .Single(entry => entry.GetProperty("path").GetString() == "lib/x86_64-linux-gnu/libGL.so.1");
    staleRuntimeFile = Path.Combine(runtimeDirectory, "lib", "x86_64-linux-gnu", "libGL.so.1");
    staleRuntimeOriginalBytes = await File.ReadAllBytesAsync(staleRuntimeFile);
    if (staleRuntimeOriginalBytes.LongLength != pin.GetProperty("length").GetInt64() ||
        !Convert.ToHexString(SHA256.HashData(staleRuntimeOriginalBytes)).Equals(
            pin.GetProperty("sha256").GetString(), StringComparison.OrdinalIgnoreCase))
        throw new InvalidDataException("OpenROAD stale-runtime fixture does not match its current lock pin.");
}
if (openRoadProfileFailureMode is not null)
{
    profileFixtureRoot = Directory.CreateTempSubdirectory("cw-openroad-profile-refusal-").FullName;
    try
    {
        JsonObject document = JsonNode.Parse(await File.ReadAllTextAsync(profilePath))?.AsObject() ??
            throw new InvalidDataException("OpenROAD profile refusal fixture could not parse the source profile.");
        JsonObject runtime = document["openroadWslRuntime"]?.AsObject() ??
            throw new InvalidDataException("OpenROAD profile refusal fixture has no runtime profile.");
        if (openRoadProfileFailureMode == "--openroad-missing-runtime")
            runtime["runtimeDirectory"] = Path.Combine(profileFixtureRoot, "missing-runtime");
        else
            runtime["identitySha256"] = new string('0', 64);
        profilePath = Path.Combine(profileFixtureRoot, "external-tools.local.json");
        await File.WriteAllTextAsync(profilePath, document.ToJsonString());
    }
    catch
    {
        Directory.Delete(profileFixtureRoot, recursive: true);
        throw;
    }
}
HashSet<string> edaProcessInstancesBefore = CaptureKnownEdaProcessInstances();
HashSet<int> uiPidsBefore = Process.GetProcessesByName("CircuitWeave.Studio.UIv2")
    .Select(process => process.Id).ToHashSet();
foreach (string required in new[] { viaSampleCmd ? sampleCmdPath : appPath, projectPath, profilePath })
    if (!File.Exists(required)) throw new FileNotFoundException("Native UI E2E input is missing.", required);

Process? app = null;
Process? sampleLauncher = null;
string? retentionFixtureRoot = null;
string? retentionBadPath = null;
string? retentionNextPath = null;

try
{
    if (workspaceRetention)
    {
        retentionFixtureRoot = Directory.CreateTempSubdirectory("cw-native-state01-").FullName;
        string original = projectPath;
        static string HashFile(string path)
        {
            using var stream = File.OpenRead(path);
            return Convert.ToHexString(SHA256.HashData(stream));
        }
        Console.WriteLine($"INFO native retention host: {Environment.OSVersion}; x64 OS={Environment.Is64BitOperatingSystem}; interactive={Environment.UserInteractive}; runtime={Environment.Version}");
        Console.WriteLine($"INFO apphost SHA-256={HashFile(appPath)}; source manifest SHA-256={HashFile(original)}; explicit profile SHA-256={HashFile(profilePath)}");
        projectPath = CopyRetentionSample(original, Path.Combine(retentionFixtureRoot, "A"));
        retentionNextPath = CopyRetentionSample(original, Path.Combine(retentionFixtureRoot, "C"));
        string badRoot = Path.Combine(retentionFixtureRoot, "B");
        Directory.CreateDirectory(badRoot);
        retentionBadPath = Path.Combine(badRoot, "studio.project.json");
        await File.WriteAllTextAsync(retentionBadPath, "{ TEST-ONLY malformed publication");
    }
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
    if (app.MainWindowHandle != IntPtr.Zero)
    {
        _ = SetForegroundWindow(app.MainWindowHandle);
        window.SetFocus();
    }
    Console.WriteLine(workspaceRetention
        ? "INFO native retention apphost launched; awaiting observed admission and passive checks."
        : viaSampleCmd
        ? "PASS sample CMD opened its configured publication/profile; opening is passive."
        : coreCandidateProject
            ? "PASS direct apphost opened the explicit Core publication/profile; opening is passive."
            : "PASS sample apphost opened with explicit publication/profile; opening is passive.");

    if (workspaceRetention)
    {
        string[] startWatch = ["Start watching accepted studio.project.json; never reload automatically",
            "Начать наблюдение за принятым studio.project.json; автоматической перезагрузки нет"];
        string[] stopWatch = ["Stop watching accepted studio.project.json",
            "Остановить наблюдение за принятым studio.project.json"];
        string first = WaitForText(window, text => text.Contains("Snapshot 1", StringComparison.Ordinal) &&
            text.Contains("HybridCPU Studio examples", StringComparison.Ordinal) &&
            !text.Contains("STALE · previous accepted snapshot", StringComparison.Ordinal), TimeSpan.FromSeconds(45));
        RequireContains(first, "Structural only · not verified");
        InvokeAny(window, startWatch, TimeSpan.FromSeconds(10));
        _ = FindEnabledAny(window, stopWatch, TimeSpan.FromSeconds(10));

        OpenRetentionPicker(window, retentionBadPath!);
        string denied = WaitForText(window, text => text.Contains("REFUSED:", StringComparison.Ordinal) &&
            text.Contains("Snapshot 1", StringComparison.Ordinal), TimeSpan.FromSeconds(30));
        if (denied.Contains("STALE · previous accepted snapshot", StringComparison.Ordinal))
            throw new InvalidOperationException("Unrelated B refusal incorrectly made A stale.");
        RequireContains(denied, "HybridCPU Studio examples", "Structural only · not verified");
        _ = FindEnabledAny(window, stopWatch, TimeSpan.FromSeconds(10));
        Console.WriteLine("PASS native unrelated B refusal retained A revision, title, trust and live watcher.");

        OpenRetentionPicker(window, null);
        _ = FindEnabledAny(window, stopWatch, TimeSpan.FromSeconds(10));
        _ = WaitForText(window, text => text.Contains("Snapshot 1", StringComparison.Ordinal) &&
            !text.Contains("STALE · previous accepted snapshot", StringComparison.Ordinal), TimeSpan.FromSeconds(10));
        Console.WriteLine("PASS native picker cancellation retained A and its watcher (not a pending-loader cancellation claim).");

        // Change only our disposable A manifest, not the repository sample.
        await File.AppendAllTextAsync(projectPath, " \n");
        string staleA = WaitForText(window, text => text.Contains("Snapshot 1", StringComparison.Ordinal) &&
            text.Contains("STALE · previous accepted snapshot", StringComparison.Ordinal), TimeSpan.FromSeconds(30));
        RequireContains(staleA, "HybridCPU Studio examples");
        Console.WriteLine("PASS native A watcher survived B refusal and marks actual A manifest change stale.");

        // Exercise the real reload route, not a second picker admission.
        // Fail a current-path revalidation, retain the previous stale snapshot,
        // restore the disposable manifest, then explicitly refresh.
        byte[] recoverableManifest = await File.ReadAllBytesAsync(projectPath);
        await File.WriteAllTextAsync(projectPath, "{ TEST-ONLY malformed current publication");
        InvokeAny(window, ["File", "Файл"], TimeSpan.FromSeconds(10));
        InvokeAny(window, ["Refresh validated publication"], TimeSpan.FromSeconds(10));
        string deniedReload = WaitForText(window, text => text.Contains("REFUSED:", StringComparison.Ordinal) &&
            text.Contains("Snapshot 1", StringComparison.Ordinal) &&
            text.Contains("STALE · previous accepted snapshot", StringComparison.Ordinal), TimeSpan.FromSeconds(30));
        RequireContains(deniedReload, "HybridCPU Studio examples");
        Console.WriteLine("PASS native current-path Refresh refused; previous A snapshot retained stale.");
        await File.WriteAllBytesAsync(projectPath, recoverableManifest);
        InvokeAny(window, ["File", "Файл"], TimeSpan.FromSeconds(10));
        InvokeAny(window, ["Refresh validated publication"], TimeSpan.FromSeconds(10));
        _ = WaitForText(window, text => text.Contains("Snapshot 2", StringComparison.Ordinal) &&
            !text.Contains("STALE · previous accepted snapshot", StringComparison.Ordinal), TimeSpan.FromSeconds(30));
        InvokeAny(window, startWatch, TimeSpan.FromSeconds(10));
        _ = FindEnabledAny(window, stopWatch, TimeSpan.FromSeconds(10));
        OpenRetentionPicker(window, retentionNextPath!);
        _ = WaitForText(window, text => text.Contains("Snapshot 3", StringComparison.Ordinal) &&
            !text.Contains("STALE · previous accepted snapshot", StringComparison.Ordinal), TimeSpan.FromSeconds(30));
        _ = FindEnabledAny(window, startWatch, TimeSpan.FromSeconds(10));
        await File.AppendAllTextAsync(projectPath, " \n");
        // Bounded negative observation, not a proof of absence of all future callbacks.
        for (int i = 0; i < 10; i++)
        {
            _ = WaitForText(window, text => text.Contains("Snapshot 3", StringComparison.Ordinal) &&
                !text.Contains("STALE · previous accepted snapshot", StringComparison.Ordinal), TimeSpan.FromSeconds(1));
            await Task.Delay(150);
        }
        if (FindNewKnownEdaProcessInstances(edaProcessInstancesBefore).Length > 0)
            throw new InvalidOperationException("Passive retention scenario observed a new known EDA process.");
        if (!app.CloseMainWindow() || !app.WaitForExit(15000))
            throw new InvalidOperationException("Retention scenario did not observe orderly native close.");
        Console.WriteLine("PASS native explicit reload and separate C commit; former A watch retired, no new known EDA process at final observation, orderly idle close.");
        Console.WriteLine("NotRun: native timed cancellation during actual preparation/commit, active close, in-flight tool-result/selection retention and cleanup uncertainty; managed regressions do not establish native timing or provider cleanup. Controlled host required.");
        return 0;
    }

    if (emptyPhysicalPrerequisite)
    {
        InvokeAny(window, ["08 Physical Design", "08  Physical Design", "08 · Physical Design", "08 Физический этап",
                "Open Physical Design workspace", "Открыть рабочую область «Физический этап»"],
            TimeSpan.FromSeconds(20));
        string overview = WaitForText(window,
            text => text.Contains("Physical Design · report workbench", StringComparison.Ordinal) ||
                    text.Contains("Physical Design · рабочая область отчётов", StringComparison.Ordinal),
            TimeSpan.FromSeconds(20));
        RequireContains(overview, "Unsupported · no admitted physical report",
            "no physical run receipt admitted", "0 закреплено / 0 кандидат(ов)");
        AutomationElementCollection buttons = window.FindAll(TreeScope.Descendants,
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button));
        string[] enabledActions = buttons.Cast<AutomationElement>()
            .Where(button => button.Current.IsEnabled &&
                (button.Current.Name.Contains("Yosys", StringComparison.OrdinalIgnoreCase) ||
                 button.Current.Name.Contains("nextpnr", StringComparison.OrdinalIgnoreCase) ||
                 button.Current.Name.Contains("OpenROAD", StringComparison.OrdinalIgnoreCase) ||
                 button.Current.Name.Contains("синтез", StringComparison.OrdinalIgnoreCase) ||
                 button.Current.Name.Contains("энергопотреб", StringComparison.OrdinalIgnoreCase)) &&
                !button.Current.Name.Contains("version", StringComparison.OrdinalIgnoreCase) &&
                !button.Current.Name.Contains("--version", StringComparison.OrdinalIgnoreCase) &&
                !button.Current.Name.Contains("проверить", StringComparison.OrdinalIgnoreCase))
            .Select(button => button.Current.Name).ToArray();
        if (enabledActions.Length > 0)
            throw new InvalidOperationException("Fresh no-RTL publication exposed enabled EDA actions: " +
                string.Join("; ", enabledActions));
        string[] noRtlStartupEdaProcesses = FindNewKnownEdaProcessInstances(edaProcessInstancesBefore);
        if (noRtlStartupEdaProcesses.Length > 0)
            throw new InvalidOperationException("Opening fresh no-RTL publication launched known EDA processes: " +
                string.Join(",", noRtlStartupEdaProcesses));
        Console.WriteLine("PASS fresh no-RTL publication opened Physical Design as Unsupported/no admitted report or run receipt; no enabled EDA action or new EDA process observed.");
        return 0;
    }
    if (coreCandidateProject)
    {
        InvokeAny(window, ["08 Physical Design", "08  Physical Design", "08 · Physical Design", "08 Физический этап",
                "Open Physical Design workspace", "Открыть рабочую область «Физический этап»"],
            TimeSpan.FromSeconds(20));
        // Publication-specific UI restoration can leave the overview card action
        // focused on an inactive stage document. Re-activate Physical Design via
        // the persistent stage navigator before treating the candidate as absent.
        try
        {
            _ = WaitForText(window, text => text.Contains(candidateArtifactId, StringComparison.Ordinal) &&
                text.Contains(candidateSourceSha, StringComparison.OrdinalIgnoreCase), TimeSpan.FromSeconds(5));
        }
        catch (TimeoutException)
        {
            InvokeAny(window, ["08 Physical Design", "08  Physical Design", "08 · Physical Design", "08 Физический этап"],
                TimeSpan.FromSeconds(10));
        }
    }
    else
    {
        InvokeAny(window, ["08 Physical Design", "08  Physical Design", "08 · Physical Design", "08 Физический этап",
                "Open Physical Design workspace", "Открыть рабочую область «Физический этап»"],
            TimeSpan.FromSeconds(20));
    }
    InvokeAny(window, ["Show technical evidence"], TimeSpan.FromSeconds(10));
    if (coreCandidateProject)
        _ = WaitForText(window, text => text.Contains(candidateArtifactId, StringComparison.Ordinal) &&
            text.Contains(candidateSourceSha, StringComparison.OrdinalIgnoreCase), TimeSpan.FromSeconds(45));
    SetValueAny(window, ["Top module", "Верхний модуль"],
        coreCandidateProject ? candidateTop : "scalar_addw_preview", TimeSpan.FromSeconds(10));
    string[] startupEdaProcesses = FindNewKnownEdaProcessInstances(edaProcessInstancesBefore);
    if (startupEdaProcesses.Length > 0)
        throw new InvalidOperationException("Opening the publication/profile launched known EDA processes before explicit consent: " +
            string.Join(",", startupEdaProcesses));
    Console.WriteLine("PASS Physical Design opened and explicit top was selected; no known EDA process was added at startup.");

    if (openStaOnly)
    {
        if (!viaSampleCmd) throw new ArgumentException("--opensta-only requires the sample CMD profile.");
        string[] action = [
            "Explicitly run the pinned standalone OpenSTA experiment on the exact sample source, mapped netlist, Liberty and SDC",
            "Явно запустить закреплённый standalone OpenSTA для точного sample source, mapped netlist, Liberty и SDC"];
        InvokeAny(window, action, TimeSpan.FromSeconds(20));
        bool cancelled = TryInvokeEnabledAny(window,
            ["Cancel the active isolated standalone OpenSTA experiment", "Отменить текущий изолированный standalone OpenSTA эксперимент"],
            TimeSpan.FromSeconds(3));
        if (cancelled)
        {
            string result = WaitForText(window, text => text.Contains("Cancelled", StringComparison.Ordinal) &&
                text.Contains("OpenSTA report SHA", StringComparison.Ordinal), TimeSpan.FromSeconds(30));
            if (!HasUnavailableValue(result, "OpenSTA report SHA"))
                throw new InvalidOperationException("Cancelled OpenSTA action retained report identity:\n" + result);
            Console.WriteLine("PASS explicit OpenSTA UI cancellation withheld result identities.");
        }
        else Console.WriteLine("NotRun: UIA did not observe the OpenSTA Cancel control before its first bounded run completed.");

        string first = RunOpenStaAndWait();
        string second = RunOpenStaAndWait();
        RequireContains(first, "CompletedUnqualified", "scalar_addw.sample.sv", "scalar_addw_preview",
            "DDA2DA1CF022C84A18C56BA05DBB85DFBCB8372ACB9110C3537878133D3F4ED4",
            "2FED2ACC16409746AE071B98611647775A81CDF190869AB11D02C6319A838A34",
            "EC0E1067A35C8BF20B11E58D1E8AC53326067E4DAC84A125CC1B917A3518D0D9",
            "2F10047CF7231ACFD4C7679245B9BA0B048DB832FCC20C0720A11B2A92D445A8",
            "-0.07898 ns", "b[1] → result[31]", "lineage Unmapped");
        string firstReportSha = ExtractDigestAfterLabel(first, "timing report SHA-256=");
        string secondReportSha = ExtractDigestAfterLabel(second, "timing report SHA-256=");
        if (firstReportSha != secondReportSha)
            throw new InvalidOperationException("Repeated UI OpenSTA report SHA changed: " + firstReportSha + " / " + secondReportSha);
        Console.WriteLine("PASS standalone OpenSTA explicitly ran twice in UIv2 with stable report SHA " + firstReportSha + ".");
        return 0;

        string RunOpenStaAndWait()
        {
            InvokeAny(window, action, TimeSpan.FromSeconds(20));
            string result = WaitForText(window, text => text.Contains("OpenSTA executable SHA-256", StringComparison.Ordinal) &&
                text.Contains("OpenSTA report SHA", StringComparison.Ordinal), TimeSpan.FromSeconds(120));
            if (!result.Contains("CompletedUnqualified", StringComparison.Ordinal))
                throw new InvalidOperationException("Explicit OpenSTA UI action failed:\n" + result);
            return result;
        }
    }

    if (coreCandidateProject)
    {
        if (coreOpenRoadOnly)
        {
            string[] openRoadNames = [
                "Explicitly run the pinned Yosys and OpenROAD SKY130 HD routing experiment on the selected RTL snapshot",
                "Явно запустить закреплённый эксперимент трассировки Yosys и OpenROAD SKY130 HD для выбранного снимка RTL"];
            InvokeAny(window, openRoadNames, TimeSpan.FromSeconds(20));
            bool cancelled = TryInvokeEnabledAny(window,
                ["Cancel the active isolated OpenROAD experiment", "Отменить текущий изолированный эксперимент OpenROAD"],
                TimeSpan.FromSeconds(5));
            if (cancelled)
            {
                string cancelledResult = WaitForText(window,
                    text => text.Contains("Cancelled", StringComparison.Ordinal) &&
                            text.Contains("OpenROAD artifact ID", StringComparison.Ordinal), TimeSpan.FromSeconds(30));
                if (!HasUnavailableValue(cancelledResult, "OpenROAD artifact ID") ||
                    !HasUnavailableValue(cancelledResult, "OpenROAD source SHA") ||
                    !HasUnavailableValue(cancelledResult, "OpenROAD metrics SHA"))
                    throw new InvalidOperationException("Cancelled Core OpenROAD run retained result identities:\n" + cancelledResult);
                Console.WriteLine("PASS explicit Core candidate OpenROAD Cancel withheld result identities.");
                InvokeAny(window, openRoadNames, TimeSpan.FromSeconds(20));
            }
            else Console.WriteLine("NotRun: UIA did not observe the Core candidate OpenROAD Cancel button before completion.");

            string firstOpenRoadCandidate = WaitForCoreOpenRoad(candidateArtifactId, candidateSourceSha, candidateTop);
            string secondOpenRoadCandidate = RunCoreOpenRoad(openRoadNames, candidateArtifactId, candidateSourceSha, candidateTop);
            string[] digestLabels = ["guide coverage SHA", "DRC metric SHA", "detailed wirelength report SHA"];
            foreach (string label in digestLabels)
                if (ExtractDigestAfterLabel(firstOpenRoadCandidate, label) != ExtractDigestAfterLabel(secondOpenRoadCandidate, label))
                    throw new InvalidOperationException("Repeated Core candidate OpenROAD result changed " + label + ".\nFirst:\n" +
                        firstOpenRoadCandidate + "\nSecond:\n" + secondOpenRoadCandidate);
            if (ExtractSection(firstOpenRoadCandidate, "routing metrics:", "OpenROAD router self-reported DRC metric") !=
                ExtractSection(secondOpenRoadCandidate, "routing metrics:", "OpenROAD router self-reported DRC metric"))
                throw new InvalidOperationException("Repeated Core candidate OpenROAD route measurements changed.\nFirst:\n" +
                    firstOpenRoadCandidate + "\nSecond:\n" + secondOpenRoadCandidate);
            Console.WriteLine("PASS exact Core RTL candidate explicitly routed twice in Physical Design; report hashes matched and remain CompletedUnqualified/Unmapped. " +
                "route=" + ExtractSection(firstOpenRoadCandidate, "routing metrics:", "OpenROAD router self-reported DRC metric") +
                "; coverage=" + ExtractDigestAfterLabel(firstOpenRoadCandidate, "guide coverage SHA") +
                "; drcMetric=" + ExtractDigestAfterLabel(firstOpenRoadCandidate, "DRC metric SHA") +
                "; detailedWireReport=" + ExtractDigestAfterLabel(firstOpenRoadCandidate, "detailed wirelength report SHA") +
                "; metricsJsonSha(run1/run2)=" + ExtractDigestAfterLabel(firstOpenRoadCandidate, "OpenROAD metrics SHA") + "/" +
                    ExtractDigestAfterLabel(secondOpenRoadCandidate, "OpenROAD metrics SHA"));
            return 0;

            string RunCoreOpenRoad(string[] names, string artifactId, string sourceSha, string top)
            {
                InvokeAny(window, names, TimeSpan.FromSeconds(20));
                return WaitForCoreOpenRoad(artifactId, sourceSha, top);
            }

            string WaitForCoreOpenRoad(string artifactId, string sourceSha, string top)
            {
                string result = WaitForText(window,
                    text => text.Contains("OpenROAD artifact ID", StringComparison.Ordinal) &&
                            text.Contains("OpenROAD source SHA", StringComparison.Ordinal) &&
                            text.Contains(sourceSha, StringComparison.OrdinalIgnoreCase), TimeSpan.FromSeconds(240));
                RequireContains(result, "CompletedUnqualified", artifactId, top, sourceSha,
                    "OpenROAD router self-reported DRC metric (independent DRC NotRun)", "Global route: wirelength=",
                    "detailed route: wirelength=", "OpenROAD runtime identity", "lineage Unmapped",
                    "OpenROAD DB VDD/VSS-connected tapcells=102/102",
                    "row gap filler cells (NWELL continuity experiment)=915 masters=sky130_fd_sc_hd__fill_1 sky130_fd_sc_hd__fill_2 sky130_fd_sc_hd__fill_4 sky130_fd_sc_hd__fill_8",
                    "DEF wildcard VPWR/VGND mappings=2",
                    "explicit tap PG refs in DEF SPECIALNETS=0",
                    "no target timing acceptance/PEX/signoff");
                return result;
            }
        }
        if (coreNextpnrOnly)
        {
            InvokeAny(window, ["FPGA workspace"], TimeSpan.FromSeconds(10));
            InvokeAny(window, [
                "Explicitly synthesize the accepted RTL for the pinned iCE40 HX-family Yosys flow",
                "Явно синтезировать принятый RTL закреплённым сценарием Yosys для семейства iCE40 HX"],
                TimeSpan.FromSeconds(20));
            string hxResult = WaitForText(window, text =>
                text.Contains("iCE40 HX-family mapped cells:", StringComparison.Ordinal) &&
                text.Contains(candidateSourceSha, StringComparison.OrdinalIgnoreCase) &&
                text.Contains("CompletedUnqualified", StringComparison.Ordinal), TimeSpan.FromSeconds(60));
            RequireContains(hxResult, candidateArtifactId, candidateTop, candidateSourceSha,
                "SB_LUT4=", "SB_CARRY=", "package/PCF/placement/routing/timing/power NotRun");
            string[] nextpnrNames = ["Explicitly run pinned nextpnr on the current exact Yosys HX netlist"];
            InvokeAny(window, nextpnrNames, TimeSpan.FromSeconds(20));
            bool cancelled = TryInvokeEnabledAny(window,
                ["Cancel the active isolated nextpnr experiment"], TimeSpan.FromSeconds(5));
            if (cancelled)
            {
                string cancelledResult = WaitForText(window, text =>
                    text.Contains("Cancelled", StringComparison.Ordinal) &&
                    text.Contains("P&R source SHA", StringComparison.Ordinal), TimeSpan.FromSeconds(30));
                if (!HasUnavailableValue(cancelledResult, "P&R source SHA") ||
                    !HasUnavailableValue(cancelledResult, "ASC SHA-256") ||
                    !HasUnavailableValue(cancelledResult, "Report SHA-256"))
                    throw new InvalidOperationException("Cancelled Core nextpnr run retained output identities:\n" + cancelledResult);
                Console.WriteLine("PASS explicit Core nextpnr UI Cancel rendered Cancelled and withheld source/ASC/report identities.");
                InvokeAny(window, nextpnrNames, TimeSpan.FromSeconds(20));
            }
            else Console.WriteLine("NotRun: UIA did not observe the active Core nextpnr cancellation button before completion.");
            string corePnr = WaitForText(window, text =>
                text.Contains("P&R artifact ID", StringComparison.Ordinal) &&
                text.Contains("P&R source SHA", StringComparison.Ordinal) &&
                text.Contains("candidate utilization:", StringComparison.Ordinal) &&
                text.Contains("CompletedUnqualified", StringComparison.Ordinal) &&
                text.Contains(candidateSourceSha, StringComparison.OrdinalIgnoreCase), TimeSpan.FromSeconds(180));
            RequireContains(corePnr, candidateArtifactId, candidateTop, candidateSourceSha,
                "HX8K candidate / CT256", "ICESTORM_LC=34/7680", "SB_IO=192/256",
                "all top-level ports unconstrained", "no clock/SDC", "board/timing/power/signoff NotRun", "lineage Unmapped",
                "ASC SHA-256", "Report SHA-256");
            string utilization = ExtractSection(corePnr, "candidate utilization:", "board/timing/power/signoff NotRun");
            string ascDigest = ExtractDigestAfterLabel(corePnr, "ASC SHA-256");
            string reportDigest = ExtractDigestAfterLabel(corePnr, "Report SHA-256");
            InvokeAny(window, nextpnrNames, TimeSpan.FromSeconds(20));
            string repeated = WaitForText(window, text =>
                text.Contains("P&R artifact ID", StringComparison.Ordinal) &&
                text.Contains("candidate utilization:", StringComparison.Ordinal) &&
                text.Contains("CompletedUnqualified", StringComparison.Ordinal) &&
                text.Contains(candidateSourceSha, StringComparison.OrdinalIgnoreCase), TimeSpan.FromSeconds(180));
            if (ExtractSection(repeated, "candidate utilization:", "board/timing/power/signoff NotRun") != utilization ||
                ExtractDigestAfterLabel(repeated, "ASC SHA-256") != ascDigest ||
                ExtractDigestAfterLabel(repeated, "Report SHA-256") != reportDigest)
                throw new InvalidOperationException("Repeated Core nextpnr result changed utilization or artifact identities.\nFirst:\n" + corePnr + "\nSecond:\n" + repeated);
            RequireContains(repeated, "HX8K candidate / CT256", "ICESTORM_LC=34/7680", "SB_IO=192/256",
                "all top-level ports unconstrained", "no clock/SDC", "lineage Unmapped");
            Console.WriteLine("PASS Core rtl-000 explicit Yosys HX→nextpnr-HX8K UI experiment and repeat · " + utilization +
                " · ASC=" + ascDigest + " · report=" + reportDigest + " · result remains unqualified/unmapped.");
            return 0;
        }
        if (corePowerOnly)
        {
            string[] powerNames = [
                "Explicitly run the pinned synthetic activity power experiment",
                "Явно запустить закреплённый эксперимент мощности по синтетической активности"];
            if (corePowerMissingActivity)
            {
                InvokeAny(window, powerNames, TimeSpan.FromSeconds(20));
                string refused = WaitForText(window,
                    text => text.Contains("Blocked", StringComparison.Ordinal) &&
                        (text.Contains("Activity receipt SHA", StringComparison.Ordinal) || text.Contains("SHA receipt активности", StringComparison.Ordinal)),
                    TimeSpan.FromSeconds(45));
                if ((!HasUnavailableValue(refused, "Activity receipt SHA") &&
                     !HasUnavailableValue(refused, "SHA receipt активности")) ||
                    FindNewKnownEdaProcessInstances(edaProcessInstancesBefore).Length > 0)
                    throw new InvalidOperationException("Missing activity VCD was not refused before tool launch or retained identity:\n" + refused);
                Console.WriteLine("PASS UI power action refused a missing fixed VCD before EDA launch and admitted no activity receipt identity.");
                return 0;
            }
            if (corePowerCancel)
            {
                InvokeAny(window, powerNames, TimeSpan.FromSeconds(20));
                bool cancelled = TryInvokeEnabledAny(window,
                    ["Cancel power experiment", "Отменить эксперимент мощности"], TimeSpan.FromSeconds(8));
                if (!cancelled)
                {
                    Console.WriteLine("NotRun: UIA did not observe the active power cancellation button before completion.");
                    return 0;
                }
                string cancellationResult = WaitForText(window,
                    text => text.Contains("Cancelled", StringComparison.Ordinal) &&
                        (text.Contains("Power report", StringComparison.Ordinal) || text.Contains("Отчёт мощности", StringComparison.Ordinal)),
                    TimeSpan.FromSeconds(45));
                if (!HasUnavailableValue(cancellationResult, "Activity receipt SHA") &&
                    !HasUnavailableValue(cancellationResult, "SHA receipt активности"))
                    throw new InvalidOperationException("Cancelled UI power action retained its activity receipt identity:\n" + cancellationResult);
                if (FindNewKnownEdaProcessInstances(edaProcessInstancesBefore).Length > 0)
                    throw new InvalidOperationException("Cancelled UI power action left a known EDA process running.");
                Console.WriteLine("PASS explicit UI power cancellation rendered Cancelled, withheld activity identity and left no known EDA process running.");
                return 0;
            }
            string firstPower = RunCorePower(powerNames, candidateArtifactId, candidateSourceSha, candidateTop);
            string secondPower = RunCorePower(powerNames, candidateArtifactId, candidateSourceSha, candidateTop);
            RequireContains(firstPower, "CompletedUnqualified", candidateArtifactId, candidateTop, candidateSourceSha,
            "synthetic vector activity estimate total=0.4032351 mW", "192/192 top-level bits", "505", "Activity receipt SHA", "lineage Unmapped",
                "synthetic vector activity estimate only");
            RequireContains(secondPower, "CompletedUnqualified", candidateArtifactId, candidateTop, candidateSourceSha,
            "synthetic vector activity estimate total=0.4032351 mW", "192/192 top-level bits", "505", "Activity receipt SHA", "lineage Unmapped",
                "synthetic vector activity estimate only");
            Console.WriteLine("PASS Core synthetic activity power UI action completed twice with exact source/activity/tool pins; result remains CompletedUnqualified/Unmapped.");
            return 0;
        }
        string action = "Explicitly run the pinned Yosys and OpenROAD SKY130 HD routing experiment on the selected RTL snapshot";
        string[] actionNames = [action,
            "Явно запустить закреплённый эксперимент трассировки Yosys и OpenROAD SKY130 HD для выбранного снимка RTL"];
        string first = RunCoreCandidate(actionNames, candidateArtifactId, candidateSourceSha, candidateTop);
        string second = RunCoreCandidate(actionNames, candidateArtifactId, candidateSourceSha, candidateTop);
        RequireContains(first, "AE591901EA7C48D0D2469DF073D302EC9518E5AA866321F944647DCCA5EC94FE",
            "2F10047CF7231ACFD4C7679245B9BA0B048DB832FCC20C0720A11B2A92D445A8");
        RequireContains(second, "AE591901EA7C48D0D2469DF073D302EC9518E5AA866321F944647DCCA5EC94FE",
            "2F10047CF7231ACFD4C7679245B9BA0B048DB832FCC20C0720A11B2A92D445A8");
        Console.WriteLine("PASS Core published RTL candidate explicitly analyzed twice in Physical Design; both reports remain CompletedUnqualified/Unmapped.");
        return 0;

        string RunCoreCandidate(string[] names, string artifactId, string sourceSha, string top)
        {
            InvokeAny(window, names, TimeSpan.FromSeconds(20));
            string result = WaitForText(window,
                text => text.Contains("OpenROAD artifact ID", StringComparison.Ordinal) &&
                        text.Contains("OpenROAD source SHA", StringComparison.Ordinal) &&
                        text.Contains(sourceSha, StringComparison.OrdinalIgnoreCase),
                TimeSpan.FromSeconds(180));
            RequireContains(result, "CompletedUnqualified", artifactId, top, sourceSha,
                "982.192 µm²", "placement failures=0", "lineage Unmapped",
            "inserted tapcells=102 master=sky130_fd_sc_hd__tapvpwrvgnd_1 spacing=14 µm",
            "row gap filler cells (NWELL continuity experiment)=915 masters=sky130_fd_sc_hd__fill_1 sky130_fd_sc_hd__fill_2 sky130_fd_sc_hd__fill_4 sky130_fd_sc_hd__fill_8",
            "experimental internal VDD/VSS PDN grid=2 special nets /", "stripe segments; no package/board connection",
            "OpenROAD script SHA-256=",
                "Global route: wirelength=", "detailed route: wirelength=",
                "final router-reported DRC errors=");
            return result;
        }

        string RunCorePower(string[] names, string artifactId, string sourceSha, string top)
        {
            InvokeAny(window, names, TimeSpan.FromSeconds(20));
            string result = WaitForText(window,
                text => (text.Contains("Activity receipt SHA", StringComparison.Ordinal) || text.Contains("SHA receipt активности", StringComparison.Ordinal)) &&
                        text.Contains(sourceSha, StringComparison.OrdinalIgnoreCase) &&
                        (text.Contains("Power report", StringComparison.Ordinal) || text.Contains("Отчёт мощности", StringComparison.Ordinal)), TimeSpan.FromSeconds(240));
            RequireContains(result, "CompletedUnqualified", artifactId, top, sourceSha,
                "synthetic vector activity estimate total=0.4032351 mW", "192/192 top-level bits", "505",
                "Activity VCD SHA", "SHA активности VCD", "Activity receipt SHA", "SHA receipt активности", "lineage Unmapped",
                "synthetic vector activity estimate only");
            return result;
        }
    }

    if (openRoadProfileFailureMode is not null)
    {
        string[] refusalAction = [
            "Explicitly run the pinned Yosys and OpenROAD SKY130 HD routing experiment on the selected RTL snapshot",
            "Явно запустить закреплённый эксперимент трассировки Yosys и OpenROAD SKY130 HD для выбранного снимка RTL"];
        bool actionAvailable = TryInvokeEnabledAny(window, refusalAction, TimeSpan.FromSeconds(5));
        string refused = actionAvailable
            ? WaitForText(window,
                text => text.Contains("Blocked", StringComparison.Ordinal) &&
                        text.Contains("OpenROAD artifact ID", StringComparison.Ordinal) &&
                        text.Contains("OpenROAD source SHA", StringComparison.Ordinal),
                TimeSpan.FromSeconds(45))
            : WaitForText(window,
                text => text.Contains("Profile unavailable", StringComparison.Ordinal) ||
                        text.Contains("Профиль недоступен", StringComparison.Ordinal),
                TimeSpan.FromSeconds(20));
        if (actionAvailable && (!HasUnavailableValue(refused, "OpenROAD artifact ID") ||
            !HasUnavailableValue(refused, "OpenROAD source SHA")))
            throw new InvalidOperationException("OpenROAD profile failure retained result identities:\n" + refused);
        if (!actionAvailable && !refused.Contains("Profile unavailable", StringComparison.Ordinal) &&
            !refused.Contains("Профиль недоступен", StringComparison.Ordinal))
            throw new InvalidOperationException("Unavailable OpenROAD profile did not render its blocked state:\n" + refused);
        string[] refusalEdaProcesses = FindNewKnownEdaProcessInstances(edaProcessInstancesBefore);
        if (refusalEdaProcesses.Length > 0)
            throw new InvalidOperationException("OpenROAD profile refusal launched known EDA processes: " +
                string.Join(",", refusalEdaProcesses));
        Console.WriteLine("PASS " + openRoadProfileFailureMode +
            (actionAvailable ? " rendered Blocked/no result identities" : " hid the run action and rendered Profile unavailable") +
            "; launched no known EDA process.");
        return 0;
    }

    if (openRoadStaleRuntime)
    {
        string[] staleRuntimeAction = [
            "Explicitly run the pinned Yosys and OpenROAD SKY130 HD routing experiment on the selected RTL snapshot",
            "Явно запустить закреплённый эксперимент трассировки Yosys и OpenROAD SKY130 HD для выбранного снимка RTL"];
        byte[] changed = (byte[])staleRuntimeOriginalBytes!.Clone();
        changed[0] ^= 0x01;
        await File.WriteAllBytesAsync(staleRuntimeFile!, changed);
        InvokeAny(window, staleRuntimeAction, TimeSpan.FromSeconds(20));
        string refused = WaitForText(window,
            text => text.Contains("Blocked", StringComparison.Ordinal) &&
                    text.Contains("OpenROAD artifact ID", StringComparison.Ordinal) &&
                    text.Contains("OpenROAD source SHA", StringComparison.Ordinal),
            TimeSpan.FromSeconds(45));
        if (!HasUnavailableValue(refused, "OpenROAD artifact ID") ||
            !HasUnavailableValue(refused, "OpenROAD source SHA") ||
            !refused.Contains("STALE", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("OpenROAD UI admitted a stale runtime or retained result identities:\n" + refused);
        string[] staleRuntimeEdaProcesses = FindNewKnownEdaProcessInstances(edaProcessInstancesBefore);
        if (staleRuntimeEdaProcesses.Length > 0)
            throw new InvalidOperationException("Stale OpenROAD runtime launched known EDA processes: " +
                string.Join(",", staleRuntimeEdaProcesses));
        Console.WriteLine("PASS post-startup mutation in an isolated pinned OpenROAD runtime copy rendered Blocked/no result identities and launched no known EDA process.");
        return 0;
    }

    if (openRoadSaveOnly)
    {
        string[] saveOnlyAction = [
            "Explicitly run the pinned Yosys and OpenROAD SKY130 HD routing experiment on the selected RTL snapshot",
            "Явно запустить закреплённый эксперимент трассировки Yosys и OpenROAD SKY130 HD для выбранного снимка RTL"];
        InvokeAny(window, saveOnlyAction, TimeSpan.FromSeconds(20));
        string run = WaitForText(window, text => text.Contains("OpenROAD artifact ID", StringComparison.Ordinal) &&
            text.Contains("OpenROAD source SHA", StringComparison.Ordinal), TimeSpan.FromSeconds(180));
        if (!run.Contains("CompletedUnqualified", StringComparison.Ordinal))
            throw new InvalidOperationException("Save-only OpenROAD UI action did not complete:\n" + run);
        string routeSha = WaitForAutomationNameValue(window, "Routed DEF SHA", TimeSpan.FromSeconds(10));
        CaptureUiRoutedDef(window, run, routeSha,
            "DDA2DA1CF022C84A18C56BA05DBB85DFBCB8372ACB9110C3537878133D3F4ED4", "scalar_addw.sample.sv", "scalar_addw_preview");
        SaveNativeRouteBundle(window, routeSha);
        return 0;
    }

    if (openRoadOnly)
    {
        string[] openRoadOnlyAction = [
            "Explicitly run the pinned Yosys and OpenROAD SKY130 HD routing experiment on the selected RTL snapshot",
            "Явно запустить закреплённый эксперимент трассировки Yosys и OpenROAD SKY130 HD для выбранного снимка RTL"];
        InvokeAny(window, openRoadOnlyAction, TimeSpan.FromSeconds(20));
        bool openRoadCancelledInFlight = TryInvokeEnabledAny(window,
            ["Cancel the active isolated OpenROAD experiment", "Отменить текущий изолированный эксперимент OpenROAD"],
            TimeSpan.FromSeconds(5));
        if (openRoadCancelledInFlight)
        {
            string cancelledOpenRoad = WaitForText(window,
                text => text.Contains("Cancelled", StringComparison.Ordinal) &&
                        text.Contains("OpenROAD artifact ID", StringComparison.Ordinal),
                TimeSpan.FromSeconds(20));
            if (!HasUnavailableValue(cancelledOpenRoad, "OpenROAD artifact ID") ||
                !HasUnavailableValue(cancelledOpenRoad, "OpenROAD metrics SHA"))
                throw new InvalidOperationException("Cancelled OpenROAD run retained result identities:\n" + cancelledOpenRoad);
            Console.WriteLine("PASS explicit OpenROAD UI Cancel rendered Cancelled without result identities.");
            InvokeAny(window, openRoadOnlyAction, TimeSpan.FromSeconds(20));
        }
        else
        {
            Console.WriteLine("NotRun: UIA did not observe the active OpenROAD Cancel button before completion.");
        }
        string firstOpenRoad = WaitForText(window, text => text.Contains("OpenROAD artifact ID", StringComparison.Ordinal) &&
            text.Contains("OpenROAD source SHA", StringComparison.Ordinal),
            TimeSpan.FromSeconds(180));
        if (!firstOpenRoad.Contains("CompletedUnqualified", StringComparison.Ordinal))
            throw new InvalidOperationException("OpenROAD UI action did not complete:\n" + firstOpenRoad);
        string firstRouteDefSha = WaitForAutomationNameValue(window, "Routed DEF SHA", TimeSpan.FromSeconds(10));
        CaptureUiRoutedDef(window, firstOpenRoad, firstRouteDefSha,
            "DDA2DA1CF022C84A18C56BA05DBB85DFBCB8372ACB9110C3537878133D3F4ED4", "scalar_addw.sample.sv", "scalar_addw_preview");
        string firstRecipeSha = ExtractDigestAfterLabel(firstOpenRoad, "OpenROAD script SHA-256=");
        RequireContains(firstOpenRoad, "DDA2DA1CF022C84A18C56BA05DBB85DFBCB8372ACB9110C3537878133D3F4ED4",
            "2FED2ACC16409746AE071B98611647775A81CDF190869AB11D02C6319A838A34",
            "3E470FDFCEFD4A55C7CA7C03DC4461E53C927AD1D52CFBA0ED9035531D7DA4D3",
            "982.192 µm²", "7807.49 µm²", "14.2147%", "placement failures=0", "lineage Unmapped",
            "b[1] → result[48] worst path slack=-1.454103 ns",
            "Global route: wirelength=8438 DBU", "detailed route: wirelength=6264 DBU",
            "final router-reported DRC errors=0",
            "2F10047CF7231ACFD4C7679245B9BA0B048DB832FCC20C0720A11B2A92D445A8",
            "46F4552251E396FC340B492D0634D33E4B33144C859F049F9777142D84CA7469",
            "2363C81A60167C0471DDB0CA3971B28F840633AB453856C0ECF997BDAE961555",
            "no target timing acceptance/PEX/signoff");
        InvokeAny(window, openRoadOnlyAction, TimeSpan.FromSeconds(20));
        string secondOpenRoad = WaitForText(window, text => text.Contains("OpenROAD artifact ID", StringComparison.Ordinal) &&
            text.Contains("OpenROAD source SHA", StringComparison.Ordinal),
            TimeSpan.FromSeconds(180));
        if (!secondOpenRoad.Contains("CompletedUnqualified", StringComparison.Ordinal))
            throw new InvalidOperationException("Repeated OpenROAD UI action did not complete:\n" + secondOpenRoad);
        RequireContains(secondOpenRoad, "DDA2DA1CF022C84A18C56BA05DBB85DFBCB8372ACB9110C3537878133D3F4ED4",
            "2FED2ACC16409746AE071B98611647775A81CDF190869AB11D02C6319A838A34",
            "Global route: wirelength=8438 DBU", "detailed route: wirelength=6264 DBU",
            "final router-reported DRC errors=0", "46F4552251E396FC340B492D0634D33E4B33144C859F049F9777142D84CA7469",
            "2F10047CF7231ACFD4C7679245B9BA0B048DB832FCC20C0720A11B2A92D445A8",
            "-1.454103 ns", "982.192 µm²", "7807.49 µm²", "14.2147%", "lineage Unmapped");
        string repeatedRecipeSha = ExtractDigestAfterLabel(secondOpenRoad, "OpenROAD script SHA-256=");
        if (firstRecipeSha != repeatedRecipeSha)
            throw new InvalidOperationException("Repeated sample OpenROAD runs changed the script SHA: " + firstRecipeSha + " != " + repeatedRecipeSha);
        string repeatedRouteDefSha = WaitForAutomationNameValue(window, "Routed DEF SHA", TimeSpan.FromSeconds(10));
        if (!string.Equals(firstRouteDefSha, repeatedRouteDefSha, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Repeated sample OpenROAD runs changed the routed DEF SHA: " +
                firstRouteDefSha + " != " + repeatedRouteDefSha);
        Console.WriteLine("PASS OpenROAD script SHA " + firstRecipeSha + " and routed DEF SHA were accessible; routed DEF repeated as " + firstRouteDefSha + ".");
        Console.WriteLine("PASS sample CMD OpenROAD-only UI routing repeat rendered identical pinned source/netlist/route metrics/coverage and global-route estimated STA.");
        return 0;
    }

    InvokeAny(window, ["FPGA workspace"], TimeSpan.FromSeconds(10));
    string[] yosysHxAction = ["Explicitly synthesize the accepted RTL for the pinned iCE40 HX-family Yosys flow",
        "Явно синтезировать принятый RTL закреплённым сценарием Yosys для семейства iCE40 HX"];
    InvokeAny(window, yosysHxAction, TimeSpan.FromSeconds(20));
    bool yosysCancelledInFlight = TryInvokeEnabledAny(window,
        ["Cancel the active isolated Yosys experiment"], TimeSpan.FromSeconds(8));
    string hx;
    if (yosysCancelledInFlight)
    {
        string cancelledYosys = WaitForText(window,
            text => text.Contains("Cancelled", StringComparison.Ordinal) &&
                    text.Contains("Yosys experiment cancelled", StringComparison.Ordinal), TimeSpan.FromSeconds(30));
        if (!HasUnavailableValue(cancelledYosys, "Run input SHA") ||
            !HasUnavailableValue(cancelledYosys, "Result JSON SHA"))
            throw new InvalidOperationException("Cancelled Yosys UI action retained source/JSON identities:\n" + cancelledYosys);
        Console.WriteLine("PASS explicit Yosys UI Cancel rendered Cancelled and withheld source/JSON identities.");
        InvokeAny(window, yosysHxAction, TimeSpan.FromSeconds(20));
        hx = WaitForText(window, text => text.Contains("iCE40 HX-family mapped cells:", StringComparison.Ordinal) &&
            text.Contains("SB_LUT4=32", StringComparison.Ordinal) && text.Contains("SB_CARRY=31", StringComparison.Ordinal),
            TimeSpan.FromSeconds(45));
    }
    else
    {
        Console.WriteLine("NotRun: UIA did not observe the in-flight Yosys Cancel button before the HX action completed.");
        hx = WaitForText(window, text => text.Contains("iCE40 HX-family mapped cells:", StringComparison.Ordinal) &&
            text.Contains("SB_LUT4=32", StringComparison.Ordinal) && text.Contains("SB_CARRY=31", StringComparison.Ordinal),
            TimeSpan.FromSeconds(45));
    }
    RequireContains(hx,
        "DDA2DA1CF022C84A18C56BA05DBB85DFBCB8372ACB9110C3537878133D3F4ED4",
        "30AA795BEC7533DAC08BAD56309EDB6AC70DD33F017C28082D3C1DAE1012112F",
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

    string pnr = WaitForText(window, text =>
        (text.Contains("candidate utilization:", StringComparison.Ordinal) &&
         text.Contains("CompletedUnqualified", StringComparison.Ordinal) &&
         text.Contains("ICESTORM_LC=34/7680", StringComparison.Ordinal) &&
         text.Contains("SB_IO=128/256", StringComparison.Ordinal)) ||
        text.Contains("Blocked · Pinned WSL nextpnr", StringComparison.Ordinal) ||
        text.Contains("Blocked · nextpnr experiment", StringComparison.Ordinal), TimeSpan.FromSeconds(120));
    if (pnr.Contains("Blocked", StringComparison.Ordinal))
        throw new InvalidOperationException("nextpnr UI action was blocked:\n" + pnr[^Math.Min(pnr.Length, 3000)..]);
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
    string repeatedPnr = WaitForText(window, text =>
        (text.Contains("candidate utilization:", StringComparison.Ordinal) &&
         text.Contains("CompletedUnqualified", StringComparison.Ordinal) &&
         text.Contains("ICESTORM_LC=34/7680", StringComparison.Ordinal) &&
         text.Contains("SB_IO=128/256", StringComparison.Ordinal)) ||
        text.Contains("Blocked · Pinned WSL nextpnr", StringComparison.Ordinal) ||
        text.Contains("Blocked · nextpnr experiment", StringComparison.Ordinal), TimeSpan.FromSeconds(120));
    if (repeatedPnr.Contains("Blocked", StringComparison.Ordinal))
        throw new InvalidOperationException("Repeated nextpnr UI action was blocked:\n" + repeatedPnr[^Math.Min(repeatedPnr.Length, 3000)..]);
    RequireContains(repeatedPnr, "DDA2DA1CF022C84A18C56BA05DBB85DFBCB8372ACB9110C3537878133D3F4ED4",
        "9A6EF59E476E80A7BFA074A978A69125CADE4F7B4DC08C8777461AB6138C2289",
        "60784FEC96BF04EE1042F94BF13239CB1DCF8B6E6EE871E06578F8459724676F",
        "C23CD3C134AFAAB4EE30AA73463C7102B4691B77A7C13D6A82D32AB68BEEF291");
    Console.WriteLine("PASS explicit nextpnr action and repeat rendered pinned candidate utilization and Unmapped lineage.");

    InvokeAny(window, ["ASIC workspace"], TimeSpan.FromSeconds(10));
    string[] sky130Action = [
        "Explicitly map the accepted RTL to the pinned SKY130 HD Liberty library for a pre-placement area estimate",
        "Явно отобразить принятый RTL на закреплённую библиотеку SKY130 HD Liberty для оценки площади до размещения"];
    InvokeAny(window, sky130Action, TimeSpan.FromSeconds(20));
    string area = WaitForText(window, text => text.Contains("SKY130 HD TT 0.25 °C / 1.80 V mapped standard-cell area=982.192 µm²",
        StringComparison.Ordinal) && text.Contains("CompletedUnqualified", StringComparison.Ordinal), TimeSpan.FromSeconds(60));
    RequireContains(area, "DDA2DA1CF022C84A18C56BA05DBB85DFBCB8372ACB9110C3537878133D3F4ED4",
        "EC0E1067A35C8BF20B11E58D1E8AC53326067E4DAC84A125CC1B917A3518D0D9",
        "13DE98C9BCA2135D1C1D459F45170067B1A5EAF64A3C8D422FAA8D22695856C0",
        "constraints/timing/power/P&R/signoff NotRun", "lineage Unmapped");
    InvokeAny(window, sky130Action, TimeSpan.FromSeconds(20));
    string repeatedArea = WaitForText(window, text => text.Contains("SKY130 HD TT 0.25 °C / 1.80 V mapped standard-cell area=982.192 µm²",
        StringComparison.Ordinal) && text.Contains("CompletedUnqualified", StringComparison.Ordinal), TimeSpan.FromSeconds(60));
    RequireContains(repeatedArea, "EC0E1067A35C8BF20B11E58D1E8AC53326067E4DAC84A125CC1B917A3518D0D9",
        "13DE98C9BCA2135D1C1D459F45170067B1A5EAF64A3C8D422FAA8D22695856C0",
        "constraints/timing/power/P&R/signoff NotRun", "lineage Unmapped");
    Console.WriteLine("PASS explicit SKY130 HD Liberty mapping and repeat rendered the same pinned pre-placement area.");

    string[] openRoadAction = [
        "Explicitly run the pinned Yosys and OpenROAD SKY130 HD routing experiment on the selected RTL snapshot",
        "Явно запустить закреплённый эксперимент трассировки Yosys и OpenROAD SKY130 HD для выбранного снимка RTL"];
    InvokeAny(window, openRoadAction, TimeSpan.FromSeconds(20));
    string openRoad = WaitForText(window, text => text.Contains("mapped/placed cells=150/150", StringComparison.Ordinal) &&
        text.Contains("CompletedUnqualified", StringComparison.Ordinal), TimeSpan.FromSeconds(180));
    RequireContains(openRoad, "DDA2DA1CF022C84A18C56BA05DBB85DFBCB8372ACB9110C3537878133D3F4ED4",
        "2FED2ACC16409746AE071B98611647775A81CDF190869AB11D02C6319A838A34",
        "3E470FDFCEFD4A55C7CA7C03DC4461E53C927AD1D52CFBA0ED9035531D7DA4D3",
        "EC0E1067A35C8BF20B11E58D1E8AC53326067E4DAC84A125CC1B917A3518D0D9",
        "982.192 µm²", "7807.49 µm²", "14.2147%", "placement failures=0", "lineage Unmapped",
        "b[1] → result[48] worst path slack=-1.454103 ns",
        "Global route: wirelength=8438 DBU", "detailed route: wirelength=6264 DBU",
        "final router-reported DRC errors=0",
        "46F4552251E396FC340B492D0634D33E4B33144C859F049F9777142D84CA7469",
        "C96FC0E6EFA5A182608F38F1CF96F28158078EBBC32B323D8A5275BE931E6CC4",
        "inserted tapcells=102 master=sky130_fd_sc_hd__tapvpwrvgnd_1 spacing=14 µm",
        "row gap filler cells (NWELL continuity experiment)=915 masters=sky130_fd_sc_hd__fill_1 sky130_fd_sc_hd__fill_2 sky130_fd_sc_hd__fill_4 sky130_fd_sc_hd__fill_8",
        "experimental internal VDD/VSS PDN grid=2 special nets / 327 stripe segments; no package/board connection",
        "no target timing acceptance/PEX/signoff");
    string sampleRecipeSha = ExtractDigestAfterLabel(openRoad, "OpenROAD script SHA-256=");
    string sampleFirstRouteDefSha = WaitForAutomationNameValue(window, "Routed DEF SHA", TimeSpan.FromSeconds(10));
    CaptureUiRoutedDef(window, openRoad, sampleFirstRouteDefSha,
        "DDA2DA1CF022C84A18C56BA05DBB85DFBCB8372ACB9110C3537878133D3F4ED4", "scalar_addw.sample.sv", "scalar_addw_preview");
    InvokeAny(window, openRoadAction, TimeSpan.FromSeconds(20));
    string repeatedOpenRoad = WaitForText(window,
        text => text.Contains("mapped/placed cells=150/150", StringComparison.Ordinal) &&
                text.Contains("CompletedUnqualified", StringComparison.Ordinal), TimeSpan.FromSeconds(180));
    RequireContains(repeatedOpenRoad, "DDA2DA1CF022C84A18C56BA05DBB85DFBCB8372ACB9110C3537878133D3F4ED4",
        "2FED2ACC16409746AE071B98611647775A81CDF190869AB11D02C6319A838A34",
        "Global route: wirelength=8438 DBU", "detailed route: wirelength=6264 DBU",
        "final router-reported DRC errors=0", "46F4552251E396FC340B492D0634D33E4B33144C859F049F9777142D84CA7469",
        "C96FC0E6EFA5A182608F38F1CF96F28158078EBBC32B323D8A5275BE931E6CC4",
        "inserted tapcells=102 master=sky130_fd_sc_hd__tapvpwrvgnd_1 spacing=14 µm",
        "row gap filler cells (NWELL continuity experiment)=915 masters=sky130_fd_sc_hd__fill_1 sky130_fd_sc_hd__fill_2 sky130_fd_sc_hd__fill_4 sky130_fd_sc_hd__fill_8",
        "experimental internal VDD/VSS PDN grid=2 special nets / 327 stripe segments; no package/board connection",
        "-1.454103 ns", "982.192 µm²", "7807.49 µm²", "14.2147%", "lineage Unmapped");
    string repeatedSampleRecipeSha = ExtractDigestAfterLabel(repeatedOpenRoad, "OpenROAD script SHA-256=");
    if (sampleRecipeSha != repeatedSampleRecipeSha)
        throw new InvalidOperationException("Repeated sample UI runs changed the OpenROAD script SHA: " + sampleRecipeSha + " != " + repeatedSampleRecipeSha);
    RequireAutomationNameContains(window, sampleRecipeSha, TimeSpan.FromSeconds(10));
    string sampleRepeatedRouteDefSha = WaitForAutomationNameValue(window, "Routed DEF SHA", TimeSpan.FromSeconds(10));
    if (!string.Equals(sampleFirstRouteDefSha, sampleRepeatedRouteDefSha, StringComparison.OrdinalIgnoreCase))
        throw new InvalidOperationException("Repeated sample UI runs changed the routed DEF SHA: " +
            sampleFirstRouteDefSha + " != " + sampleRepeatedRouteDefSha);
    Console.WriteLine("PASS OpenROAD script SHA " + sampleRecipeSha + " and routed DEF SHA " +
        sampleFirstRouteDefSha + " were UIA-accessible and repeat-stable.");
    Console.WriteLine("PASS explicit Yosys→OpenROAD UI routing smoke and repeat rendered identical mapped netlist, SDC, route metrics, coverage and post-route STA.");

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
    if (profileFixtureRoot is not null && Directory.Exists(profileFixtureRoot))
        Directory.Delete(profileFixtureRoot, recursive: true);
    if (retentionFixtureRoot is not null && Directory.Exists(retentionFixtureRoot))
        Directory.Delete(retentionFixtureRoot, recursive: true);
    if (staleRuntimeFile is not null && staleRuntimeOriginalBytes is not null)
    {
        await File.WriteAllBytesAsync(staleRuntimeFile, staleRuntimeOriginalBytes);
        byte[] restored = await File.ReadAllBytesAsync(staleRuntimeFile);
        if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(restored),
                SHA256.HashData(staleRuntimeOriginalBytes)))
            throw new InvalidDataException("OpenROAD stale-runtime test did not restore the pinned file bytes.");
    }
}

static string Quote(string value) => "\"" + value.Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";

static void CaptureUiRoutedDef(AutomationElement window, string uiResult, string expectedDefSha,
    string sourceSha, string artifactId, string top)
{
    string recipeSha = ExtractDigestAfterLabel(uiResult, "OpenROAD script SHA-256=");
    InvokeAny(window,
        ["Copy exact OpenROAD routed DEF for independent diagnostics", "Скопировать точный routed DEF OpenROAD для независимой диагностики"],
        TimeSpan.FromSeconds(10));
    string status = WaitForText(window,
        text => text.Contains("Exact routed DEF copied · SHA-256 " + expectedDefSha, StringComparison.OrdinalIgnoreCase),
        TimeSpan.FromSeconds(10));
    if (!status.Contains(expectedDefSha, StringComparison.OrdinalIgnoreCase))
        throw new InvalidOperationException("UI did not confirm copying the exact routed DEF.");

    string? clipboardText = null;
    Exception? clipboardFailure = null;
    Thread clipboardThread = new(() =>
    {
        try { clipboardText = System.Windows.Clipboard.GetText(); }
        catch (Exception ex) { clipboardFailure = ex; }
    });
    clipboardThread.SetApartmentState(ApartmentState.STA);
    clipboardThread.Start();
    clipboardThread.Join(TimeSpan.FromSeconds(5));
    if (clipboardThread.IsAlive || clipboardFailure is not null || clipboardText is null)
        throw new InvalidOperationException("Could not read routed DEF copied from UI clipboard.", clipboardFailure);
    string observedSha = Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(clipboardText)));
    if (!string.Equals(observedSha, expectedDefSha, StringComparison.OrdinalIgnoreCase))
        throw new InvalidDataException("Copied routed DEF SHA differs from the UI result: " + observedSha + " != " + expectedDefSha);

    string? outputPath = Environment.GetEnvironmentVariable("CW_CAPTURE_OPENROAD_DEF");
    if (string.IsNullOrWhiteSpace(outputPath))
    {
        Console.WriteLine("PASS exact routed DEF copied from UI and SHA-256 verified: " + observedSha + ".");
        return;
    }
    outputPath = Path.GetFullPath(outputPath);
    Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
    File.WriteAllText(outputPath, clipboardText, new System.Text.UTF8Encoding(false));
    string writtenSha = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(outputPath)));
    if (!string.Equals(writtenSha, expectedDefSha, StringComparison.OrdinalIgnoreCase))
        throw new InvalidDataException("Persisted routed DEF SHA differs from the UI result: " + writtenSha);
    string receiptPath = outputPath + ".receipt.json";
    var receipt = new
    {
        schema = "circuitweave.studio.openroad-sample-routing-experiment/v1",
        status = "CompletedUnqualified",
        qualification = "UIA captured exact routed DEF from explicit OpenROAD UI run; experiment only, lineage Unmapped",
        artifactId,
        top,
        sourceSha256 = sourceSha,
        openRoadScriptSha256 = recipeSha,
        mappedNetlistSha256 = ExtractDigestAfterLabel(uiResult, "mapped netlist SHA-256="),
        yosysExecutableSha256 = ExtractDigestAfterLabel(uiResult, "Yosys SHA-256="),
        yosysRuntimeIdentitySha256 = ExtractDigestAfterLabel(uiResult, "Yosys runtime SHA-256="),
        openRoadExecutableSha256 = ExtractDigestAfterLabel(uiResult, "OpenROAD SHA-256="),
        openRoadRuntimeIdentitySha256 = ExtractDigestAfterLabel(uiResult, "OpenROAD runtime SHA-256="),
        libertySha256 = ExtractDigestAfterLabel(uiResult, "Liberty SHA-256="),
        technologyLefSha256 = ExtractDigestAfterLabel(uiResult, "technology LEF SHA-256="),
        cellLefSha256 = ExtractDigestAfterLabel(uiResult, "cell LEF SHA-256="),
        metricsSha256 = ExtractDigestAfterLabel(uiResult, "metrics SHA-256="),
        routingDefSha256 = writtenSha,
        routedDefByteLength = new FileInfo(outputPath).Length,
        producerPublication = (string?)null,
        captureMethod = "NativeE2E invoked explicit Copy exact routed DEF UI action and verified clipboard text SHA against UI result label"
    };
    File.WriteAllText(receiptPath, JsonSerializer.Serialize(receipt, new JsonSerializerOptions { WriteIndented = true }) + "\n");
    Console.WriteLine("PASS exact UI-emitted routed DEF persisted: " + outputPath + " · SHA-256 " + writtenSha +
        " · capture receipt " + receiptPath + ".");
}

// Separate passive opt-in: never fall through to the existing tool-running scenarios.
static int RunModePreferenceScenario(string[] options)
{
    const string usage = "Usage: NativeE2E --mode-preference <draft|invalid|pending-picker-shutdown|reload-benchmark|startup-benchmark|hwir-benchmark|rtl-benchmark|waveform-benchmark|unmapped-f12|passive-tool-center|shell-explorer|shell-output|Prototype|Engineering|Qualification> --confirm-disposable-account <UIv2.exe> <studio.project.json> <external-tools.local.json> <apphost-sha256> <manifest-sha256> <profile-sha256> [draft: --viewport <width> <height> <dpi>] [draft: --high-contrast <on|off>] [invalid: --invalid-preference-sha256 <sha256>] [*-benchmark: --warmup-count <0..10> --sample-count <1..100>] [passive-tool-center: --expected-readiness <Configured|Blocked> --expected-reason <code>] [shell-output: --expected-diagnostic-count <0..20000>]\n" +
        "   or: NativeE2E --mode-preference no-project --confirm-disposable-account <UIv2.exe> <external-tools.local.json> <apphost-sha256> <profile-sha256>";
    bool noProject = options.Length >= 2 && options[1] == "no-project";
    if ((noProject ? options.Length != 7 : options.Length < 9) || options[2] != "--confirm-disposable-account" ||
        options[1] is not ("draft" or "invalid" or "pending-picker-shutdown" or "reload-benchmark" or
             "startup-benchmark" or "hwir-benchmark" or "rtl-benchmark" or "waveform-benchmark" or
             "unmapped-f12" or "passive-tool-center" or "shell-explorer" or "shell-output" or "no-project" or
             "Prototype" or "Engineering" or "Qualification"))
    {
        Console.Error.WriteLine(usage);
        return 2;
    }
    string scenario = options[1];
    bool disposableAccountConfirmed = options[2] == "--confirm-disposable-account";
    NativeViewportCase? viewportCase = null;
    bool? expectedHighContrast = null;
    string? invalidPreferencePin = null;
    int warmupCount = 0, sampleCount = 0;
    int expectedDiagnosticCount = 0;
    string? expectedReadiness = null, expectedReason = null;
    if (scenario is "reload-benchmark" or "startup-benchmark" or "hwir-benchmark" or
        "rtl-benchmark" or "waveform-benchmark")
    {
        if (options.Length != 13 || options[9] != "--warmup-count" || options[11] != "--sample-count" ||
            !int.TryParse(options[10], System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out warmupCount) ||
            !int.TryParse(options[12], System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out sampleCount) ||
            warmupCount is < 0 or > 10 || sampleCount is < 1 or > 100)
        {
            Console.Error.WriteLine(usage);
            return 2;
        }
    }
    else if (scenario == "passive-tool-center")
    {
        if (options.Length != 13 || options[9] != "--expected-readiness" ||
            options[10] is not ("Configured" or "Blocked") || options[11] != "--expected-reason" ||
            !System.Text.RegularExpressions.Regex.IsMatch(options[12],
                @"\A[A-Za-z0-9_-]{1,100}\z",
                System.Text.RegularExpressions.RegexOptions.CultureInvariant))
        {
            Console.Error.WriteLine(usage);
            return 2;
        }
        expectedReadiness = options[10];
        expectedReason = options[12];
    }
    else if (scenario == "shell-output")
    {
        if (options.Length != 11 || options[9] != "--expected-diagnostic-count" ||
            !int.TryParse(options[10], System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out expectedDiagnosticCount) ||
            expectedDiagnosticCount is < 0 or > 20_000)
        {
            Console.Error.WriteLine(usage);
            return 2;
        }
    }
    else if (scenario == "draft")
    {
        // Independent, optional host cases; no default state and no duplicate flags.
        for (int i = 9; i < options.Length;)
        {
            if (options[i] == "--viewport" && viewportCase is null && options.Length - i >= 4 &&
                int.TryParse(options[i + 1], out int width) && int.TryParse(options[i + 2], out int height) &&
                int.TryParse(options[i + 3], out int dpi) &&
                ((width == 1366 && height == 768) || (width == 1440 && height == 900)) &&
                dpi is 96 or 120 or 144 or 192)
            {
                viewportCase = new NativeViewportCase(width, height, dpi);
                i += 4;
            }
            else if (options[i] == "--high-contrast" && expectedHighContrast is null &&
                options.Length - i >= 2 && options[i + 1] is ("on" or "off"))
            {
                expectedHighContrast = options[i + 1] == "on";
                i += 2;
            }
            else
            {
                Console.Error.WriteLine(usage);
                return 2;
            }
        }
    }
    else if (scenario == "invalid" && options.Length == 11 && options[9] == "--invalid-preference-sha256")
        invalidPreferencePin = options[10];
    else if (!noProject && (options.Length != 9 || scenario == "invalid"))
    {
        Console.Error.WriteLine(usage);
        return 2;
    }

    if (!disposableAccountConfirmed || !OperatingSystem.IsWindows() || !Environment.UserInteractive)
        throw new InvalidOperationException("Native preference case requires a confirmed dedicated disposable interactive Windows account/desktop.");

    string executable = Path.GetFullPath(options[3]);
    // The empty-workspace grammar has no manifest argument or manifest digest.
    // These placeholders never reach a file operation or a launch argument.
    string manifest = noProject ? string.Empty : Path.GetFullPath(options[4]);
    string profile = Path.GetFullPath(options[noProject ? 4 : 5]);
    string appPin = options[noProject ? 5 : 6];
    string manifestPin = noProject ? string.Empty : options[7];
    string profilePin = options[noProject ? 6 : 8];
    static void RequirePinnedFile(string file, string pin, string label)
    {
        if (pin.Length != 64 || !pin.All(Uri.IsHexDigit))
            throw new ArgumentException("Independently recorded SHA-256 required: " + label);
        using FileStream stream = File.OpenRead(file);
        string actual = Convert.ToHexString(SHA256.HashData(stream));
        if (!actual.Equals(pin, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Native preference input SHA-256 mismatch: " + label);
        Console.WriteLine("INFO native preference " + label + " SHA-256=" + actual);
    }

    void CheckInputs()
    {
        RequirePinnedFile(executable, appPin, "apphost");
        if (!noProject) RequirePinnedFile(manifest, manifestPin, "sample manifest");
        RequirePinnedFile(profile, profilePin, "explicit profile");
    }

    // QA supplies the fixture out-of-band in this disposable account.
    // Resolve the same path once; never seed, repair or rewrite its bytes.
    string? invalidPreferencePath = invalidPreferencePin is null ? null :
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "CircuitWeaveStudio", "uiv2-preferences.v1.json");
    void CheckInvalidPreference(string checkpoint)
    {
        if (invalidPreferencePin is not null)
            RequirePinnedFile(invalidPreferencePath ??
                throw new InvalidOperationException("Missing pinned invalid preference path."),
                invalidPreferencePin, "invalid preference " + checkpoint);
    }

    CheckInputs();
    CheckInvalidPreference("before startup");
    Process[] existing = Process.GetProcessesByName("CircuitWeave.Studio.UIv2");
    try
    {
        if (existing.Length != 0)
            throw new InvalidOperationException("Close existing UIv2 processes in the dedicated test environment before this case.");
    }
    finally
    {
        foreach (Process process in existing) process.Dispose();
    }

    HashSet<string> baseline = CaptureKnownEdaProcessInstances();
    if (baseline.Count != 0)
        throw new InvalidOperationException("Dedicated passive native case requires no existing known EDA processes.");
    List<Process> owned = [];
    Process? current = null;
    void CheckPassiveCheckpoint()
    {
        if (CaptureKnownEdaProcessInstances().Any(identity => !baseline.Contains(identity)))
            throw new InvalidOperationException("Passive native case observed a new known EDA process.");
    }

    AutomationElement Launch(bool waitForAdmission = true)
    {
        CheckInputs();
        CheckPassiveCheckpoint();
        if (expectedHighContrast is bool contrast)
            NativeModeAccessibilityProbe.RequireContrast(contrast);
        ProcessStartInfo start = new(executable)
        {
            WorkingDirectory = Path.GetDirectoryName(executable)!,
            UseShellExecute = false
        };
        if (!noProject)
        {
            start.ArgumentList.Add("--project");
            start.ArgumentList.Add(manifest);
        }
        start.ArgumentList.Add("--external-tools-profile");
        start.ArgumentList.Add(profile);
        Process launched = Process.Start(start) ??
            throw new InvalidOperationException("Pinned native apphost did not start.");
        owned.Add(launched); // Track before any wait or UI assertion can fail.
        current = launched;
        _ = launched.Handle;
        AutomationElement shell = WaitForWindow(launched, TimeSpan.FromSeconds(45));
        string image = launched.MainModule?.FileName ??
            throw new InvalidOperationException("Cannot inspect the launched native apphost image.");
        if (!Path.GetFullPath(image).Equals(executable, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Launched image path differs from the pinned apphost path.");
        RequirePinnedFile(image, appPin, "process image file");
        if (shell.Current.ProcessId != launched.Id)
            throw new InvalidOperationException("Native window does not belong to the owned process.");
        _ = SetForegroundWindow(launched.MainWindowHandle);
        shell.SetFocus();
        if (GetForegroundWindow() != launched.MainWindowHandle)
            throw new InvalidOperationException("Owned native apphost is not foreground.");
        // Startup QA owns the ready observation and its timing; all other
        // callers retain the existing admitted-publication wait.
        if (waitForAdmission && !noProject)
        {
            string admitted = WaitForText(shell, text => text.Contains("Snapshot 1", StringComparison.Ordinal) &&
                text.Contains("HybridCPU Studio examples", StringComparison.Ordinal) &&
                !text.Contains("STALE · previous accepted snapshot", StringComparison.Ordinal), TimeSpan.FromSeconds(45));
            RequireContains(admitted, "Structural only · not verified");
        }
        CheckPassiveCheckpoint();
        return shell;
    }

    void CloseOrderly(Process process)
    {
        if (process.HasExited || !process.CloseMainWindow() || !process.WaitForExit(15000))
            throw new InvalidOperationException("Native preference case did not observe orderly owned idle close.");
        CheckPassiveCheckpoint();
    }

    AutomationElement Restart(AutomationElement previous)
    {
        Process oldProcess = current ?? throw new InvalidOperationException("No owned native apphost.");
        if (previous.Current.ProcessId != oldProcess.Id)
            throw new InvalidOperationException("Refusing to restart an unowned shell.");
        CloseOrderly(oldProcess);
        return Launch();
    }

    static void OpenSettings(AutomationElement shell)
    {
        InvokeAny(shell, ["File", "Файл"], TimeSpan.FromSeconds(10));
        InvokeAny(shell, ["Settings & Setup", "Настройки и мастер"], TimeSpan.FromSeconds(10));
    }

    try
    {
        if (scenario == "startup-benchmark")
        {
            // No initial unmeasured process. The existing Launch registers
            // each fresh process before waiting; the QA helper checks every exit.
            NativePassiveStartupBenchmark.Run(disposableAccountConfirmed,
                executable, appPin, manifest, manifestPin, profile, profilePin,
                warmupCount, sampleCount, () =>
                {
                    AutomationElement launchedShell = Launch(waitForAdmission: false);
                    return (current ?? throw new InvalidOperationException("No owned native apphost."), launchedShell);
                }, CloseOrderly, CaptureKnownEdaProcessInstances);
            CheckInputs();
            CheckPassiveCheckpoint();
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                kind = "startup-benchmark-completed", warmupCount, sampleCount,
                apphostSha256 = appPin, manifestSha256 = manifestPin, profileSha256 = profilePin,
                inputPinsRechecked = true, budget = "NotEvaluated", acceptance = "NotEstablished"
            }));
            return 0;
        }

        AutomationElement shell = Launch();
        if (scenario is "hwir-benchmark" or "rtl-benchmark" or "waveform-benchmark" or
            "unmapped-f12" or "passive-tool-center" or "shell-explorer" or "shell-output" or "no-project")
        {
            Process observed = current ?? throw new InvalidOperationException("No owned native apphost.");
            void Navigate(string menu, string item)
            {
                if (!ReferenceEquals(current, observed) || observed.HasExited ||
                    shell.Current.ProcessId != observed.Id || GetForegroundWindow() != observed.MainWindowHandle)
                    throw new InvalidOperationException("Passive navigation lost its owned foreground shell.");
                CheckPassiveCheckpoint();
                InvokeAny(shell, [menu], TimeSpan.FromSeconds(10));
                InvokeAny(shell, [item], TimeSpan.FromSeconds(10));
            }
            // The context helpers require a wide, actually mounted Overview.
            // Observe an existing label before deciding whether to toggle a pane.
            // Never save/reset layout, infer visibility from a preference, or retry a toggle.
            bool VisibleLabel(string name)
            {
                if (!ReferenceEquals(current, observed) || observed.HasExited ||
                    shell.Current.ProcessId != observed.Id || GetForegroundWindow() != observed.MainWindowHandle)
                    throw new InvalidOperationException("Pane observation lost its owned foreground shell.");
                CheckPassiveCheckpoint();
                AutomationElement[] matches = shell.FindAll(TreeScope.Descendants,
                    new AndCondition(Automation.ControlViewCondition,
                        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text),
                        new PropertyCondition(AutomationElement.NameProperty, name)))
                    .Cast<AutomationElement>().Where(e => e.Current.ProcessId == observed.Id &&
                        !e.Current.IsOffscreen).ToArray();
                if (matches.Length > 1)
                    throw new InvalidOperationException("Ambiguous native pane label: " + name);
                return matches.Length == 1;
            }
            void EnsurePane(string label, string menuItem)
            {
                if (!VisibleLabel(label)) Navigate("View", menuItem);
                Stopwatch timer = Stopwatch.StartNew();
                while (timer.Elapsed < TimeSpan.FromSeconds(15))
                {
                    try { if (VisibleLabel(label)) return; }
                    catch (ElementNotAvailableException) { }
                    Thread.Sleep(100);
                }
                throw new TimeoutException("Required pane was not observed: " + label);
            }
            void OpenOverview() => Navigate("File", "Project Overview");
            void OpenHwir() => Navigate("Stages", "03 · HWIR");
            switch (scenario)
            {
                case "hwir-benchmark":
                    NativeHwirStageBenchmark.Run(shell, observed, disposableAccountConfirmed,
                        executable, appPin, manifest, manifestPin, profile, profilePin,
                        warmupCount, sampleCount, OpenOverview, OpenHwir, CaptureKnownEdaProcessInstances);
                    break;
                case "rtl-benchmark":
                    NativeRtlWaveformStageBenchmark.RunRtl(shell, observed, disposableAccountConfirmed,
                        executable, appPin, manifest, manifestPin, profile, profilePin,
                        warmupCount, sampleCount, OpenOverview,
                        () => Navigate("Stages", "05 · SystemVerilog"), CaptureKnownEdaProcessInstances);
                    break;
                case "waveform-benchmark":
                    NativeRtlWaveformStageBenchmark.RunWaveform(shell, observed, disposableAccountConfirmed,
                        executable, appPin, manifest, manifestPin, profile, profilePin,
                        warmupCount, sampleCount, OpenOverview,
                        () => Navigate("Stages", "06 · Simulation"), CaptureKnownEdaProcessInstances);
                    break;
                case "unmapped-f12":
                    NativeUnmappedDefinitionScenario.Run(shell, observed, disposableAccountConfirmed,
                        manifest, manifestPin, OpenHwir, CaptureKnownEdaProcessInstances);
                    break;
                case "shell-explorer":
                    EnsurePane("PROJECT EXPLORER", "Project Explorer");
                    const string noInspector = "No object inspector for this stage. Published HWIR selection is not a selection in another stage.";
                    EnsurePane(noInspector, "Inspector");
                    if (!VisibleLabel("PROJECT EXPLORER") || !VisibleLabel(noInspector))
                        throw new InvalidOperationException("Wide Overview must expose Explorer and Inspector together.");
                    NativeShellContextScenario.RunExplorer(shell, observed, disposableAccountConfirmed,
                        executable, appPin, manifest, manifestPin, profile, profilePin,
                        () => Navigate("Window", "Close active document · Ctrl+W"),
                        CaptureKnownEdaProcessInstances);
                    break;
                case "shell-output":
                    EnsurePane("OUTPUT / DIAGNOSTICS", "Output / Diagnostics");
                    NativeShellContextScenario.RunOutput(shell, observed, disposableAccountConfirmed,
                        executable, appPin, manifest, manifestPin, profile, profilePin,
                        expectedDiagnosticCount, () => Navigate("View", "Output / Diagnostics"),
                        CaptureKnownEdaProcessInstances);
                    break;
                case "no-project":
                    NativeNoProjectScenario.Run(shell, observed, disposableAccountConfirmed,
                        executable, appPin, profile, profilePin,
                        () => Navigate("Edit", "UI Commands · Ctrl+Shift+P"),
                        CaptureKnownEdaProcessInstances);
                    break;
                case "passive-tool-center":
                    NativePassiveToolCenterScenario.Run(shell, observed, disposableAccountConfirmed,
                        executable, appPin, manifest, manifestPin, profile, profilePin,
                        expectedReadiness!, expectedReason!,
                        () => Navigate("Tools", "Tool Center · passive profile inspector"),
                        CaptureKnownEdaProcessInstances);
                    break;
            }
            if (!ReferenceEquals(current, observed) || shell.Current.ProcessId != observed.Id)
                throw new InvalidOperationException("Passive native case lost its original owned shell.");
            CloseOrderly(observed);
            if (!observed.HasExited || observed.ExitCode != 0)
                throw new InvalidOperationException("Passive native case did not observe natural zero exit.");
            CheckInputs();
            CheckPassiveCheckpoint();
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                kind = "passive-native-case-completed", scenario, pid = observed.Id,
                warmupCount, sampleCount, apphostSha256 = appPin,
                manifestSha256 = noProject ? null : manifestPin,
                projectArgumentOmitted = noProject,
                expectedDiagnosticCount = scenario == "shell-output" ? (int?)expectedDiagnosticCount : null,
                profileSha256 = profilePin, exitCode = observed.ExitCode,
                inputPinsRechecked = true, budget = "NotEvaluated", acceptance = "NotEstablished"
            }));
            return 0;
        }
        if (scenario == "reload-benchmark")
        {
            // Observe only the existing passive refresh action; the QA helper
            // owns sample timing and emits raw observations, not acceptance.
            Process benchmarkProcess = current ?? throw new InvalidOperationException("No owned native apphost.");
            NativePassiveReloadBenchmark.Run(shell, benchmarkProcess, disposableAccountConfirmed,
                executable, appPin, manifest, manifestPin, profile, profilePin,
                warmupCount, sampleCount, () =>
                {
                    InvokeAny(shell, ["File"], TimeSpan.FromSeconds(10));
                    InvokeAny(shell, ["Refresh validated publication"], TimeSpan.FromSeconds(10));
                }, CaptureKnownEdaProcessInstances);
            if (!ReferenceEquals(current, benchmarkProcess) || shell.Current.ProcessId != benchmarkProcess.Id)
                throw new InvalidOperationException("Reload benchmark lost the original owned shell.");
            CloseOrderly(benchmarkProcess);
            if (!benchmarkProcess.HasExited || benchmarkProcess.ExitCode != 0)
                throw new InvalidOperationException("Reload benchmark did not observe orderly zero-exit of the original owned apphost.");
            CheckInputs();
            CheckPassiveCheckpoint();
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                kind = "reload-benchmark-completed", pid = benchmarkProcess.Id,
                warmupCount, sampleCount, apphostSha256 = appPin, manifestSha256 = manifestPin,
                profileSha256 = profilePin, exitCode = benchmarkProcess.ExitCode,
                inputPinsRechecked = true, budget = "NotEvaluated", acceptance = "NotEstablished"
            }));
            return 0;
        }
        if (scenario == "pending-picker-shutdown")
        {
            // Terminal QA case owns the single close request while the picker
            // is pending. Never inspect a dead shell or close it a second time.
            Process terminal = current ?? throw new InvalidOperationException("No owned native apphost.");
            BlockedModePreferenceScenario.RunPendingPickerShutdown(shell, terminal,
                disposableAccountConfirmed, () => OpenSettings(shell), CaptureKnownEdaProcessInstances);
            if (!ReferenceEquals(current, terminal) || !terminal.HasExited || terminal.ExitCode != 0)
                throw new InvalidOperationException("Pending picker case did not observe natural zero-exit of the original owned apphost.");
            CheckInputs();
            CheckPassiveCheckpoint();
            Console.WriteLine("PASS native preference terminal case completed: pending-picker-shutdown; original owned process exited 0, input pins rechecked; no idle close.");
            Console.WriteLine("NotRun: live producer, continuous process/OS isolation, import/ADD control acceptance, and release acceptance.");
            return 0;
        }
        if (scenario == "draft")
            BlockedModePreferenceScenario.RunDraftCancellation(shell, disposableAccountConfirmed,
                () => OpenSettings(shell), CaptureKnownEdaProcessInstances, viewportCase, expectedHighContrast);
        else if (scenario == "invalid")
        {
            BlockedModePreferenceScenario.RunInvalidPreferenceCancellation(shell, disposableAccountConfirmed,
                () => OpenSettings(shell), CaptureKnownEdaProcessInstances);
            CheckInvalidPreference("after cancellation");
        }
        else
            shell = BlockedModePreferenceScenario.RunPersistedRestart(shell, scenario, appPin,
                disposableAccountConfirmed, OpenSettings, Restart, CaptureKnownEdaProcessInstances);

        Process final = current ?? throw new InvalidOperationException("No final owned shell.");
        if (shell.Current.ProcessId != final.Id)
            throw new InvalidOperationException("Final native shell does not match the owned process.");
        CloseOrderly(final);
        if (scenario == "invalid" && (!final.HasExited || final.ExitCode != 0))
            throw new InvalidOperationException("Invalid preference case did not observe orderly zero-exit.");
        CheckInputs();
        CheckInvalidPreference("after orderly close");
        if (scenario == "invalid")
            Console.WriteLine("PASS invalid preference pinned bytes matched before startup, after cancellation and after orderly zero-exit.");
        Console.WriteLine("PASS native preference case completed with orderly owned idle close: " + scenario);
        Console.WriteLine("NotRun: live producer, continuous process/OS isolation, import/ADD control acceptance, and release acceptance.");
        return 0;
    }
    catch (Exception error)
    {
        Console.Error.WriteLine("Native preference case failed; discard/reset the disposable account and desktop. " + error.GetType().Name);
        throw;
    }
    finally
    {
        List<Exception> cleanupFailures = [];
        foreach (Process process in owned.AsEnumerable().Reverse())
        {
            try
            {
                if (!process.HasExited)
                {
                    _ = process.CloseMainWindow();
                    if (!process.WaitForExit(5000))
                    {
                        Console.Error.WriteLine("Native preference failure cleanup: terminating owned app tree; not orderly-close evidence.");
                        process.Kill(entireProcessTree: true);
                        if (!process.WaitForExit(5000))
                            throw new InvalidOperationException("Owned app exit not confirmed.");
                    }
                }
            }
            catch (Exception error) { cleanupFailures.Add(error); }
            finally { process.Dispose(); }
        }
        if (cleanupFailures.Count != 0)
            throw new AggregateException("Native preference cleanup unconfirmed; discard/reset isolated host.", cleanupFailures);
    }
}

static HashSet<string> CaptureKnownEdaProcessInstances()
{
    string[] knownEdaProcessNames = [
        "wsl", "yosys", "yosys-abc", "nextpnr-ice40", "openroad", "opensta", "sta",
        "iverilog", "vvp", "verilator_bin", "gtkwave", "circt-opt", "firtool", "slang-server",
        "verible-verilog-lint", "verible-verilog-format"];
    HashSet<string> processes = new(StringComparer.OrdinalIgnoreCase);
    foreach (string name in knownEdaProcessNames)
    foreach (Process process in Process.GetProcessesByName(name))
    {
        using (process) processes.Add(name + ":" + process.Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }
    return processes;
}

string[] FindNewKnownEdaProcessInstances(IReadOnlySet<string> baseline) =>
    CaptureKnownEdaProcessInstances().Where(identity => !baseline.Contains(identity))
        .OrderBy(identity => identity, StringComparer.OrdinalIgnoreCase).ToArray();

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

[System.Runtime.InteropServices.DllImport("user32.dll")]
[return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
static extern bool SetForegroundWindow(IntPtr hWnd);

[System.Runtime.InteropServices.DllImport("user32.dll")]
static extern IntPtr GetForegroundWindow();

static string CopyRetentionSample(string originalManifest, string targetRoot)
{
    byte[] manifest = File.ReadAllBytes(originalManifest);
    using var document = JsonDocument.Parse(manifest);
    JsonElement project = document.RootElement;
    if (project.GetProperty("projectId").GetString() != "hybridcpu-studio-examples" ||
        project.GetProperty("artifacts").GetArrayLength() != 10)
        throw new InvalidDataException("Workspace retention mode requires the exact repository sample layout.");
    string source = Path.GetDirectoryName(originalManifest)!;
    Directory.CreateDirectory(targetRoot);
    foreach (JsonElement artifact in project.GetProperty("artifacts").EnumerateArray())
    {
        string relative = artifact.GetProperty("relativePath").GetString()!;
        if (relative.Contains('\\') || relative.Contains(':') || Path.IsPathRooted(relative) ||
            relative.Split('/').Any(part => part is "" or "." or ".."))
            throw new InvalidDataException("Retention fixture refuses non-canonical artifact paths.");
        string input = Path.Combine(source, relative);
        if ((File.GetAttributes(input) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Retention fixture refuses linked artifacts.");
        byte[] bytes = File.ReadAllBytes(input);
        if (bytes.LongLength != artifact.GetProperty("byteLength").GetInt64() ||
            !Convert.ToHexString(SHA256.HashData(bytes)).Equals(
                artifact.GetProperty("sha256").GetString(), StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Retention sample artifact differs from its manifest pin.");
        string output = Path.Combine(targetRoot, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        File.WriteAllBytes(output, bytes);
    }
    string path = Path.Combine(targetRoot, "studio.project.json");
    File.WriteAllBytes(path, manifest);
    return path;
}

static void OpenRetentionPicker(AutomationElement window, string? path)
{
    InvokeAny(window, ["File", "Файл"], TimeSpan.FromSeconds(10));
    InvokeAny(window, ["Open publication…", "Открыть публикацию…"], TimeSpan.FromSeconds(10));
    AutomationElement picker = WaitForForegroundPicker(TimeSpan.FromSeconds(15), opening: true);
    if (path is null)
    {
        InvokePickerButton(picker, ["Cancel", "Отмена"]);
        return;
    }
    // Common native file-picker filename edit; fall back only to explicit
    // localized names, never a generic arbitrary text entry.
    AutomationElement? edit = picker.FindFirst(TreeScope.Descendants,
        new AndCondition(new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit),
            new PropertyCondition(AutomationElement.AutomationIdProperty, "1148")));
    edit ??= FindAny(picker, ["File name:", "File name", "Имя файла:", "Имя файла"], TimeSpan.FromSeconds(5));
    if (!edit.TryGetCurrentPattern(ValuePattern.Pattern, out object pattern))
        throw new InvalidOperationException("Open picker filename edit does not expose ValuePattern.");
    ((ValuePattern)pattern).SetValue(path);
    InvokePickerButton(picker, ["Open", "Открыть"]);
}

static AutomationElement WaitForForegroundPicker(TimeSpan timeout, bool opening = false)
{
    Stopwatch timer = Stopwatch.StartNew();
    while (timer.Elapsed < timeout)
    {
        IntPtr handle = GetForegroundWindow();
        if (handle != IntPtr.Zero)
        {
            try
            {
                AutomationElement element = AutomationElement.FromHandle(handle);
                string name = element.Current.Name;
                if (opening
                    ? name.Equals("Open", StringComparison.OrdinalIgnoreCase) ||
                      name.Equals("Открытие", StringComparison.OrdinalIgnoreCase) ||
                      name.Equals("Открыть", StringComparison.OrdinalIgnoreCase)
                    : name.Contains("Сохран", StringComparison.OrdinalIgnoreCase) ||
                      name.Contains("Save", StringComparison.OrdinalIgnoreCase)) return element;
            }
            catch (ElementNotAvailableException) { }
        }
        Thread.Sleep(100);
    }
    throw new TimeoutException("Foreground Windows " + (opening ? "Open" : "Save") + " picker was not found.");
}

static void InvokePickerButton(AutomationElement picker, string[] buttonNames)
{
    AutomationElement? button = null;
    foreach (string name in buttonNames)
    {
        button = picker.FindFirst(TreeScope.Descendants,
            new AndCondition(new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button),
                new PropertyCondition(AutomationElement.NameProperty, name)));
        if (button is not null) break;
    }
    if (button is null || !button.TryGetCurrentPattern(InvokePattern.Pattern, out object invoke))
        throw new InvalidOperationException("Save picker button was not exposed through UIA: " + string.Join(", ", buttonNames));
    ((InvokePattern)invoke).Invoke();
}

static void SaveNativeRouteBundle(AutomationElement window, string routeSha)
{
    string[] saveAction = ["Сохранить ограниченный ZIP-пакет маршрута OpenROAD и receipt"];
    string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
    HashSet<string> existingBundles = Directory.EnumerateFiles(desktop, "openroad-route-experiment-*.zip")
        .Select(Path.GetFullPath).ToHashSet(StringComparer.OrdinalIgnoreCase);
    InvokeAny(window, saveAction, TimeSpan.FromSeconds(10));
    AutomationElement picker = WaitForForegroundPicker(TimeSpan.FromSeconds(15));
    InvokePickerButton(picker, ["Сохранить"]);
    string saved = WaitForText(window, text => text.Contains("Пакет маршрута сохранён", StringComparison.Ordinal) ||
        text.Contains("Сохранение пакета маршрута отклонено", StringComparison.Ordinal), TimeSpan.FromSeconds(15));
    string line = saved.Split('\n').LastOrDefault(value => value.Contains("Пакет маршрута сохранён", StringComparison.Ordinal) ||
        value.Contains("Сохранение пакета маршрута отклонено", StringComparison.Ordinal)) ?? "status unavailable";
    if (!line.Contains("Пакет маршрута сохранён", StringComparison.Ordinal) ||
        !line.Contains(routeSha, StringComparison.OrdinalIgnoreCase))
    {
        throw new InvalidDataException("Native route bundle save failed: " + line);
    }
    string[] fields = line.Split(" · ", StringSplitOptions.TrimEntries);
    if (fields.Length < 3) throw new InvalidDataException("Saved route bundle status did not provide its full path: " + line);
    string output = Path.GetFullPath(fields[1]);
    if (!File.Exists(output) || existingBundles.Contains(output))
        throw new InvalidDataException("UI did not create a new route ZIP at the reported path: " + output);
    using (ZipArchive archive = ZipFile.OpenRead(output))
    using (JsonDocument receipt = JsonDocument.Parse(archive.GetEntry("receipt.json")?.Open() ??
               throw new InvalidDataException("Native route bundle has no receipt.json.")))
    {
        byte[] routedDefBytes;
        using (Stream routeStream = archive.GetEntry("routed.def")?.Open() ??
                   throw new InvalidDataException("Native route bundle has no routed.def."))
        using (MemoryStream routeCopy = new())
        {
            routeStream.CopyTo(routeCopy);
            routedDefBytes = routeCopy.ToArray();
        }
        if (receipt.RootElement.GetProperty("routedDefSha256").GetString() != routeSha ||
            receipt.RootElement.GetProperty("status").GetString() != "CompletedUnqualified" ||
            Convert.ToHexString(SHA256.HashData(routedDefBytes)) != routeSha)
            throw new InvalidDataException("Native route bundle DEF/receipt does not bind the current UI route SHA/status.");
    }
    Console.WriteLine("PASS native Save picker created " + output + " with receipt bound to routed DEF SHA " + routeSha + ".");
    string bundleFileSha = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(output)));

    InvokeAny(window, saveAction, TimeSpan.FromSeconds(10));
    picker = WaitForForegroundPicker(TimeSpan.FromSeconds(15));
    InvokePickerButton(picker, ["Отмена"]);
    WaitForText(window, text => text.Contains("Сохранение пакета маршрута отменено.", StringComparison.Ordinal),
        TimeSpan.FromSeconds(10));
    if (!File.Exists(output) || Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(output))) != bundleFileSha)
        throw new InvalidDataException("Save picker cancellation changed or removed the previous route bundle.");
    Console.WriteLine("PASS native Save picker cancellation kept the prior route ZIP byte-identical.");
    if (Environment.GetEnvironmentVariable("CW_KEEP_NATIVE_ROUTE_BUNDLE") == "1")
        Console.WriteLine("KEEP verified UI route bundle for independent replay: " + output);
    else
    {
        File.Delete(output);
        if (File.Exists(output)) throw new IOException("Native route bundle test could not remove its own output.");
    }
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
                if (element.Current.IsOffscreen &&
                    element.TryGetCurrentPattern(ScrollItemPattern.Pattern, out object scrollPattern))
                    ((ScrollItemPattern)scrollPattern).ScrollIntoView();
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
                if (element is not null && element.Current.IsOffscreen)
                    ScrollIntoView(element, root);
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

static void ScrollIntoView(AutomationElement element, AutomationElement root)
{
    if (element.TryGetCurrentPattern(ScrollItemPattern.Pattern, out object itemPattern))
    {
        ((ScrollItemPattern)itemPattern).ScrollIntoView();
        return;
    }

    AutomationElement? ancestor = TreeWalker.ControlViewWalker.GetParent(element);
    while (ancestor is not null)
    {
        if (ancestor.TryGetCurrentPattern(ScrollPattern.Pattern, out object scrollPattern))
        {
            ScrollPattern scroll = (ScrollPattern)scrollPattern;
            for (int i = 0; i < 24 && element.Current.IsOffscreen; i++)
            {
                var state = scroll.Current;
                if (!state.VerticallyScrollable || state.VerticalScrollPercent >= 100) break;
                scroll.Scroll(ScrollAmount.LargeIncrement, ScrollAmount.NoAmount);
                Thread.Sleep(70);
            }
            if (!element.Current.IsOffscreen) return;
        }
        if (ancestor == root) break;
        ancestor = TreeWalker.ControlViewWalker.GetParent(ancestor);
    }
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
        catch (System.Runtime.InteropServices.COMException) { }
        Thread.Sleep(250);
    }
    throw new TimeoutException("Expected native result text did not render within " + timeout +
        ". Last accessible text snapshot (tail):\n" + last[^Math.Min(last.Length, 12000)..]);
}

static string SafeName(AutomationElement element)
{
    try { return element.Current.Name; }
    catch (ElementNotAvailableException) { return string.Empty; }
    catch (System.Runtime.InteropServices.COMException) { return SafeName(element); }
}

static void RequireAutomationNameContains(AutomationElement root, string expected, TimeSpan timeout)
{
    Stopwatch timer = Stopwatch.StartNew();
    AutomationElementCollection elements = root.FindAll(TreeScope.Descendants, Condition.TrueCondition);
    ScrollPattern[] scrollers = elements.Cast<AutomationElement>()
        .Select(element => element.TryGetCurrentPattern(ScrollPattern.Pattern, out object pattern)
            ? (ScrollPattern)pattern : null)
        .Where(pattern => pattern is not null && pattern.Current.VerticallyScrollable)
        .Cast<ScrollPattern>().ToArray();
    while (timer.Elapsed < timeout)
    {
        try
        {
            AutomationElementCollection textElements = root.FindAll(TreeScope.Descendants, Condition.TrueCondition);
            if (textElements.Cast<AutomationElement>().Any(element =>
                SafeName(element).Contains(expected, StringComparison.OrdinalIgnoreCase)))
            {
                foreach (ScrollPattern scroll in scrollers)
                    try { scroll.SetScrollPercent(ScrollPattern.NoScroll, 0); }
                    catch (InvalidOperationException) { }
                return;
            }
            foreach (ScrollPattern scroll in scrollers)
                if (scroll.Current.VerticalScrollPercent < 100)
                    scroll.ScrollVertical(ScrollAmount.LargeIncrement);
        }
        catch (ElementNotAvailableException) { }
        Thread.Sleep(250);
    }
    foreach (ScrollPattern scroll in scrollers)
        try { scroll.SetScrollPercent(ScrollPattern.NoScroll, 0); }
        catch (InvalidOperationException) { }
    string[] visibleNames = root.FindAll(TreeScope.Descendants, Condition.TrueCondition)
        .Cast<AutomationElement>().Select(SafeName).Where(name => name.Length > 0)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .Where(name => name.Contains("OpenROAD", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("script", StringComparison.OrdinalIgnoreCase) ||
            name.Contains(expected[..Math.Min(expected.Length, 12)], StringComparison.OrdinalIgnoreCase))
        .Take(80).ToArray();
    throw new InvalidOperationException("Native UIA tree omitted accessible value: " + expected +
        " · visible names: " + string.Join(" | ", visibleNames));
}

static string WaitForAutomationNameValue(AutomationElement root, string label, TimeSpan timeout)
{
    Stopwatch timer = Stopwatch.StartNew();
    AutomationElementCollection elements = root.FindAll(TreeScope.Descendants, Condition.TrueCondition);
    ScrollPattern[] scrollers = elements.Cast<AutomationElement>()
        .Select(element => element.TryGetCurrentPattern(ScrollPattern.Pattern, out object pattern)
            ? (ScrollPattern)pattern : null)
        .Where(pattern => pattern is not null && pattern.Current.VerticallyScrollable)
        .Cast<ScrollPattern>().ToArray();
    string prefix = label + ":";
    while (timer.Elapsed < timeout)
    {
        try
        {
            AutomationElementCollection descendants = root.FindAll(TreeScope.Descendants, Condition.TrueCondition);
            foreach (AutomationElement element in descendants)
            {
                string name = SafeName(element);
                if (!name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                string value = name[prefix.Length..].Trim();
                if (value.Length != 64 || !value.All(Uri.IsHexDigit)) continue;
                foreach (ScrollPattern scroll in scrollers)
                    try { scroll.SetScrollPercent(ScrollPattern.NoScroll, 0); }
                    catch (InvalidOperationException) { }
                return value.ToUpperInvariant();
            }
            foreach (ScrollPattern scroll in scrollers)
                if (scroll.Current.VerticalScrollPercent < 100)
                    scroll.ScrollVertical(ScrollAmount.LargeIncrement);
        }
        catch (ElementNotAvailableException) { }
        Thread.Sleep(250);
    }
    foreach (ScrollPattern scroll in scrollers)
        try { scroll.SetScrollPercent(ScrollPattern.NoScroll, 0); }
        catch (InvalidOperationException) { }
    throw new InvalidOperationException("Native UIA tree omitted SHA value for inspector row " + label + ".");
}

static string ReadText(AutomationElement element)
{
    try
    {
        if (element.TryGetCurrentPattern(TextPattern.Pattern, out object pattern))
            return ((TextPattern)pattern).DocumentRange.GetText(100000);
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
            string.Join(",", missing) + " · visible text=" + value[..Math.Min(value.Length, 2600)] +
            (value.Length > 2600 ? " · visible tail=" + value[^Math.Min(value.Length, 2600)..] : string.Empty));
}

static string ExtractSection(string text, string startMarker, string endMarker)
{
    int start = text.IndexOf(startMarker, StringComparison.Ordinal);
    int end = start < 0 ? -1 : text.IndexOf(endMarker, start + startMarker.Length, StringComparison.Ordinal);
    if (start < 0 || end < 0) throw new InvalidOperationException("Native result omitted section " + startMarker + ".");
    return text[(start + startMarker.Length)..end].Trim();
}

static string ExtractDigestAfterLabel(string text, string label)
{
    int labelAt = text.IndexOf(label, StringComparison.OrdinalIgnoreCase);
    if (labelAt < 0) throw new InvalidOperationException("Native result omitted digest label " + label + ".");
    int start = labelAt + label.Length;
    int runStart = -1;
    int runLength = 0;
    for (int i = start; i < Math.Min(text.Length, start + 512); i++)
    {
        char c = text[i];
        bool hex = c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F';
        if (hex)
        {
            if (runStart < 0) runStart = i;
            if (++runLength == 64) return text.Substring(runStart, 64).ToUpperInvariant();
        }
        else { runStart = -1; runLength = 0; }
    }
    throw new InvalidOperationException("Native result omitted SHA-256 value after " + label + ".");
}

static bool HasUnavailableValue(string text, string label)
{
    int labelAt = text.IndexOf(label, StringComparison.OrdinalIgnoreCase);
    if (labelAt < 0) return false;
    int nextLabel = text.IndexOf(" SHA", labelAt + label.Length, StringComparison.OrdinalIgnoreCase);
    int unavailable = text.IndexOf("Unavailable", labelAt + label.Length, StringComparison.OrdinalIgnoreCase);
    return unavailable >= 0 && (nextLabel < 0 || unavailable < nextLabel);
}
