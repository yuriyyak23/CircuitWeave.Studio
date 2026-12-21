using CircuitWeave.Studio.ToolProviders.External;

namespace CircuitWeave.Studio.UIv2.Tooling;

/// <summary>Machine-local presentation snapshot. Not project evidence or host approval.</summary>
public sealed record ToolProfileRow(
    string Id, string Version, string ExecutablePath, string ExecutableSha256,
    ToolReadiness Readiness, string ReasonCode,
    string? RuntimeDirectory, string? RuntimeIdentity,
    IReadOnlyList<KeyValuePair<string, string>> RuntimePins,
    string? EmbeddedRuntimeSummary = null,
    string? TargetDataIdentity = null,
    IReadOnlyList<KeyValuePair<string, string>>? TargetDataPins = null,
    ToolExecutableDiagnostic? ExecutableDiagnostic = null);

public sealed record ToolProfileSnapshot(
    ExternalToolStartupSettings? Settings, ToolReadiness Readiness, string ReasonCode,
    IReadOnlyList<ToolProfileRow> Pins, string Guidance)
{
    public static ToolProfileSnapshot NotLoaded { get; } =
        new(null, ToolReadiness.NotInspected, "TOOL_NOT_RUN", [], "Open Tool Center to inspect local setup.");
    public ExternalToolStartupSettings? CurrentSettings =>
        Readiness == ToolReadiness.Stale ? null : Settings;

    // This UI has no approved-host adapter. A matching SHA never supplies consent.
    public string Approval => "NotRun";
    public bool CanApproveOrRun => false;
}

internal sealed record ToolProfileDetailsSelection(
    ExternalToolStartupSettings Settings, string ToolId, int Page = 0)
{
    public const int PageSize = 16;

    public ToolProfileRow? Resolve(ToolProfileSnapshot snapshot) =>
        ReferenceEquals(Settings, snapshot.Settings) && snapshot.Readiness != ToolReadiness.Stale
            ? snapshot.Pins.FirstOrDefault(row =>
                string.Equals(row.Id, ToolId, StringComparison.OrdinalIgnoreCase))
            : null;

    public static int LastPage(ToolProfileRow row) =>
        Math.Max(0, (row.RuntimePins.Count - 1) / PageSize);

    public static IReadOnlyList<KeyValuePair<string, string>> RuntimePage(ToolProfileRow row,
        int page) => row.RuntimePins.Skip(Math.Clamp(page, 0, LastPage(row)) * PageSize)
            .Take(PageSize).ToArray();
}

/// <summary>
/// Only projects public ToolProviders contracts. No profile JSON parsing, process,
/// host registration, filesystem traversal, or caller-supplied execution limits.
/// </summary>
public static class PassiveToolProfile
{
    public static ToolProfileSnapshot FromSettings(ExternalToolStartupSettings settings,
        bool profileFileExists)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (settings.Profile is null)
            return new(settings, profileFileExists ? ToolReadiness.Blocked : ToolReadiness.NotFound,
                profileFileExists ? "TOOL_PROFILE_REFUSED" : "TOOL_PROFILE_NOT_FOUND", [],
                ExternalToolSetupGuidance.BuildMessage(AppContext.BaseDirectory, settings));

        ToolReadiness state = settings.Problem is null
            ? ToolReadiness.Configured : ToolReadiness.Blocked;
        ToolProfileRow[] pins = settings.Profile.Tools.Take(32).Select(pin =>
        {
            (string? directory, string? identity, IReadOnlyList<KeyValuePair<string, string>> files,
                string? embeddedRuntimeSummary) =
                Runtime(settings.Profile, pin.Id);
            (string? targetDataIdentity, IReadOnlyList<KeyValuePair<string, string>>? targetDataPins) =
                TargetData(settings.Profile, pin.Id);
            return new ToolProfileRow(pin.Id, pin.Version, pin.ExecutablePath,
                pin.ExecutableSha256, state,
                settings.Problem is null ? "TOOL_PIN_CONFIGURED_NOT_INSPECTED" : "TOOL_SETUP_BLOCKED",
                directory, identity, files, embeddedRuntimeSummary,
                targetDataIdentity, targetDataPins);
        }).ToArray();
        string guidance = settings.NeedsSetup
            ? ExternalToolSetupGuidance.BuildMessage(AppContext.BaseDirectory, settings)
            : "Configured pins are only local observations; explicit SHA inspection and separate host approval are required.";
        if (settings.NextpnrRuntimeInventoryDeferred)
            guidance += " Full nextpnr runtime inventory, including embedded Python, is deferred in this view and will be revalidated before its explicit --version action.";

        return new(settings, state, settings.Problem is null
            ? "TOOL_PROFILE_CONFIGURED_NOT_APPROVED" : "TOOL_PROFILE_BLOCKED", pins,
            guidance);
    }

    public static ToolProfileSnapshot MarkStale(ToolProfileSnapshot current) =>
        current.Settings is null ? current : current with
        {
            Readiness = ToolReadiness.Stale,
            ReasonCode = "TOOL_PROFILE_REFRESH_PENDING",
            Pins = current.Pins.Select(p => p with
            {
                Readiness = ToolReadiness.Stale,
                ReasonCode = "TOOL_PIN_STALE",
                ExecutableDiagnostic = null
            }).ToArray()
        };

    public static ToolProfileSnapshot RecordInspection(ToolProfileSnapshot current,
        string id, DeclaredExecutableObservation observation)
    {
        ArgumentNullException.ThrowIfNull(observation);
        if (current.Readiness != ToolReadiness.Configured ||
            current.Settings?.Profile is not { } profile) return current;
        ToolProfileRow? row = current.Pins.SingleOrDefault(x =>
            string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase));
        ExternalToolProfileEntry? pin = profile.Tools.SingleOrDefault(x =>
            string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase));
        if (row is null || pin is null) return current;
        bool matches = observation.WindowsX64Pe &&
            ExternalToolProfileReader.MatchesObservation(pin, pin.Id, observation);
        return ReplaceRow(current, row with
        {
            Readiness = matches ? ToolReadiness.Inspected : ToolReadiness.Blocked,
            ReasonCode = matches ? "TOOL_SHA_PE_INSPECTED_NO_APPROVAL" : "TOOL_SHA_OR_PE_MISMATCH",
            ExecutableDiagnostic = ToolExecutableDiagnostic.FromObservation(pin, observation)
        });
    }

    public static ToolProfileSnapshot RefuseInspection(ToolProfileSnapshot current,
        string id, string reasonCode)
    {
        if (current.Readiness != ToolReadiness.Configured) return current;
        ToolProfileRow? row = current.Pins.SingleOrDefault(x =>
            string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase));
        return row is null ? current : ReplaceRow(current, row with
        {
            Readiness = ToolReadiness.Blocked, ReasonCode = reasonCode,
            ExecutableDiagnostic = ToolExecutableDiagnostic.Failure(row.Id,
                ToolExecutableOutcome.ReadFailed, reasonCode)
        });
    }

    private static ToolProfileSnapshot ReplaceRow(ToolProfileSnapshot snapshot, ToolProfileRow replacement) =>
        snapshot with
        {
            Pins = snapshot.Pins.Select(row =>
                string.Equals(row.Id, replacement.Id, StringComparison.OrdinalIgnoreCase)
                    ? replacement : row).ToArray()
        };

    private static (string?, string?, IReadOnlyList<KeyValuePair<string, string>>, string?) Runtime(
        ExternalToolProfile profile, string id)
    {
        // Only typed direct-DLL/profile inventories, never a guessed loader closure.
        return id.ToLowerInvariant() switch
        {
            "gtkwave" when profile.GtkWaveRuntime is { } r =>
                (r.LibraryDirectory, r.IdentitySha256, r.FileSha256.OrderBy(x => x.Key, StringComparer.Ordinal).Take(1025).ToArray(), null),
            "oss-cad-suite" when profile.YosysRuntime is { } r =>
                (r.LibraryDirectory, r.IdentitySha256, r.FileSha256.OrderBy(x => x.Key, StringComparer.Ordinal).Take(1025).ToArray(), null),
            "circt" when profile.CirctRuntime is { } r =>
                (r.LibraryDirectory, r.IdentitySha256, r.FileSha256.OrderBy(x => x.Key, StringComparer.Ordinal).Take(1025).ToArray(), null),
            "circt-firtool" when profile.CirctFirtoolRuntime is { } r =>
                (r.LibraryDirectory, r.IdentitySha256, r.FileSha256.OrderBy(x => x.Key, StringComparer.Ordinal).Take(1025).ToArray(), null),
            "graphviz" when profile.GraphvizRuntime is { } r =>
                (r.PluginDirectory, r.IdentitySha256, r.FileSha256.OrderBy(x => x.Key, StringComparer.Ordinal).Take(1025).ToArray(), null),
            "vvp" when profile.VvpRuntime is { } r =>
                (r.LibraryDirectory, r.IdentitySha256, r.FileSha256.OrderBy(x => x.Key, StringComparer.Ordinal).Take(1025).ToArray(), null),
            "iverilog" when profile.IverilogRuntime is { } r =>
                (r.SuiteRoot, r.IdentitySha256, r.FileSha256.OrderBy(x => x.Key, StringComparer.Ordinal).Take(1025).ToArray(), null),
            "verilator" when profile.VerilatorRuntime is { } r =>
                (r.LibraryDirectory, r.IdentitySha256, r.FileSha256.OrderBy(x => x.Key, StringComparer.Ordinal).Take(1025).ToArray(), null),
            "nextpnr-ice40" when profile.NextpnrIce40Runtime is { } r =>
                (r.SuiteRoot, r.IdentitySha256,
                    r.FileSha256.OrderBy(x => x.Key, StringComparer.Ordinal).Take(1025).ToArray(),
                    $"CPython 3.11 tree · {r.PythonFileCount} files · {r.PythonTotalBytes} bytes · SHA-256 {r.PythonTreeIdentitySha256}"),
            _ => (null, null, Array.Empty<KeyValuePair<string, string>>(), null)
        };
    }

    private static (string?, IReadOnlyList<KeyValuePair<string, string>>?) TargetData(
        ExternalToolProfile profile, string id)
    {
        if (!id.Equals("nextpnr-ice40", StringComparison.OrdinalIgnoreCase) ||
            profile.NextpnrIce40TargetData is not { } data)
            return (null, null);

        return (data.IdentitySha256,
            data.FileSha256.OrderBy(x => x.Key, StringComparer.Ordinal).ToArray());
    }
}


/// <summary>Passive executable evidence only, not a CLI version, loader closure or execution grant.</summary>
public enum ToolExecutableOutcome
{
    NotRun, Matched, IdentityMismatch, UnsupportedPe, NotFound,
    AccessDenied, ReadFailed, TimedOut, Cancelled
}

public sealed record ToolExecutableDiagnostic(string Id, ToolExecutableOutcome Outcome,
    string ReasonCode, DateTimeOffset? CheckedUtc, long? ObservedBytes = null,
    string? ObservedSha256 = null, bool? WindowsX64Pe = null)
{
    internal static ToolExecutableDiagnostic FromObservation(ExternalToolProfileEntry pin,
        DeclaredExecutableObservation observed)
    {
        bool identity = ExternalToolProfileReader.MatchesObservation(pin, pin.Id, observed);
        ToolExecutableOutcome outcome = !identity ? ToolExecutableOutcome.IdentityMismatch
            : !observed.WindowsX64Pe ? ToolExecutableOutcome.UnsupportedPe : ToolExecutableOutcome.Matched;
        string reason = outcome switch
        {
            ToolExecutableOutcome.IdentityMismatch => "TOOL_EXECUTABLE_IDENTITY_MISMATCH",
            ToolExecutableOutcome.UnsupportedPe => "TOOL_EXECUTABLE_NOT_WINDOWS_X64_PE",
            _ => "TOOL_EXECUTABLE_SHA_PE_MATCHED_NO_APPROVAL"
        };
        return new(pin.Id, outcome, reason, DateTimeOffset.UtcNow, observed.Bytes,
            observed.Sha256, observed.WindowsX64Pe);
    }

    internal static ToolExecutableDiagnostic Failure(string id, ToolExecutableOutcome outcome, string reason) =>
        new(id, outcome, reason, outcome == ToolExecutableOutcome.NotRun ? null : DateTimeOffset.UtcNow);
}

/// <summary>UI-thread one-shot trigger policy, not an operation owner or scheduler.
/// One automatic opportunity per foreground visit/profile epoch. Manual retries
/// remain available; cancellation and terminal results never rearm the visit.</summary>
internal sealed class PassiveToolAutoCheck
{
    private bool _visible;
    private long _profileEpoch;
    private bool _claimed;
    // Render dependency for a leave/reenter sequence coalesced into one frame.
    internal long VisitVersion { get; private set; }

    internal void Observe(bool visible, long profileEpoch)
    {
        if (_visible != visible || _profileEpoch != profileEpoch)
        {
            _claimed = false;
            VisitVersion++;
        }
        _visible = visible;
        _profileEpoch = profileEpoch;
    }

    internal bool TryClaim(bool visible, long profileEpoch, bool eligible)
    {
        Observe(visible, profileEpoch);
        if (!visible || !eligible || _claimed) return false;
        _claimed = true;
        return true;
    }
}

/// <summary>One immutable presentation state for profile epoch, loading,
/// snapshot and refresh/release wake-ups. Not operation or approval authority.</summary>
internal sealed record ToolCenterProfileState(ToolProfileSnapshot Snapshot, long Epoch = 0,
    bool Loading = false, string? SelectedProfile = null, long ReleaseVersion = 0);

/// <summary>UI-thread owner of the machine-local profile and passive batch
/// presentation. The existing ProjectLoadGate and ToolOperationCoordinator
/// still own actual request admission, cancellation, dispatch and drain.
/// No I/O, task scheduling, timers, provider launch or approval here.</summary>
internal sealed class ToolCenterProfileOwner
{
    private readonly PassiveToolAutoCheck _automatic = new();
    private PassiveToolInspectionPlan? _activePlan;
    private readonly HashSet<string> _reported = new(StringComparer.Ordinal);

    internal ToolCenterProfileState State { get; private set; } = new(ToolProfileSnapshot.NotLoaded);
    internal bool HasActiveBatch => _activePlan is not null;
    internal long VisitVersion => _automatic.VisitVersion;

    internal void ObserveVisit(bool visible) => _automatic.Observe(visible, State.Epoch);

    internal long BeginRefresh(string? selectedProfile, bool visible)
    {
        State = State with
        {
            Epoch = State.Epoch + 1,
            Loading = true,
            SelectedProfile = selectedProfile,
            Snapshot = PassiveToolProfile.MarkStale(State.Snapshot)
        };
        // Do not release an old batch; its operation still owns the lane
        // until its exact finally, even though its observations are stale.
        ObserveVisit(visible);
        return State.Epoch;
    }

    internal bool TryCompleteRefresh(long epoch, ToolProfileSnapshot snapshot)
    {
        if (epoch != State.Epoch || !State.Loading || snapshot.Readiness == ToolReadiness.Stale)
            return false;
        State = State with { Snapshot = snapshot, Loading = false };
        return true;
    }

    internal bool TryEndRefresh(long epoch)
    {
        if (epoch != State.Epoch || !State.Loading) return false;
        State = State with { Loading = false };
        return true;
    }

    internal bool Matches(long epoch, ToolProfileSnapshot snapshot) =>
        epoch == State.Epoch && !State.Loading && ReferenceEquals(snapshot, State.Snapshot);

    internal bool CanPlan(long epoch, ToolProfileSnapshot snapshot) =>
        !HasActiveBatch && Matches(epoch, snapshot) && PassiveToolInspectionPlan.Create(snapshot) is not null;

    // Caller has already checked the live operation lane and foreground
    // eligibility. Manual retry can consume, but does not require, auto claim.
    internal PassiveToolInspectionPlan? TryBeginBatch(long epoch, ToolProfileSnapshot snapshot,
        bool visible, bool automatic)
    {
        if (HasActiveBatch || !Matches(epoch, snapshot)) return null;
        PassiveToolInspectionPlan? plan = PassiveToolInspectionPlan.Create(snapshot);
        if (plan is null) return null;
        if (!_automatic.TryClaim(visible, epoch, eligible: true) && automatic) return null;
        _activePlan = plan;
        _reported.Clear();
        return plan;
    }

    internal bool OwnsBatch(long epoch, PassiveToolInspectionPlan plan) =>
        ReferenceEquals(_activePlan, plan) && Matches(epoch, plan.Snapshot);

    internal bool TryReport(long epoch, PassiveToolInspectionPlan plan,
        PassiveToolInspectionProgress progress, out int reported)
    {
        bool accepted = OwnsBatch(epoch, plan) && plan.AcceptsProgress(State.Snapshot, progress) &&
            _reported.Add(progress.Diagnostic.Id);
        reported = _reported.Count;
        return accepted;
    }

    internal bool TryApplyBatch(long epoch, PassiveToolInspectionPlan plan, PassiveToolInspectionResult result)
    {
        if (!OwnsBatch(epoch, plan) || !ReferenceEquals(result.Plan, plan) ||
            result.Cancelled || !result.IsCurrent(State.Snapshot)) return false;
        State = State with { Snapshot = PassiveToolInspectionBatch.ApplyCurrent(State.Snapshot, result) };
        return true;
    }

    internal bool ReleaseBatch(PassiveToolInspectionPlan plan)
    {
        if (!ReferenceEquals(_activePlan, plan)) return false;
        _activePlan = null;
        _reported.Clear();
        State = State with { ReleaseVersion = State.ReleaseVersion + 1 };
        return true;
    }

    internal bool TryRecordInspection(long epoch, ToolProfileSnapshot snapshot, string id,
        DeclaredExecutableObservation observation)
    {
        if (HasActiveBatch || !Matches(epoch, snapshot)) return false;
        ToolProfileSnapshot next = PassiveToolProfile.RecordInspection(snapshot, id, observation);
        if (ReferenceEquals(snapshot, next)) return false;
        State = State with { Snapshot = next };
        return true;
    }

    internal bool TryRefuseInspection(long epoch, ToolProfileSnapshot snapshot, string id, string reason)
    {
        if (HasActiveBatch || !Matches(epoch, snapshot)) return false;
        ToolProfileSnapshot next = PassiveToolProfile.RefuseInspection(snapshot, id, reason);
        if (ReferenceEquals(snapshot, next)) return false;
        State = State with { Snapshot = next };
        return true;
    }
}

/// <summary>Immutable exact-snapshot work request. The existing SHELL operation owner owns admission,
/// deduplication, epoch, dispatcher, cancellation and drain. This is not a second coordinator.</summary>
internal sealed class PassiveToolInspectionPlan
{
    internal const int MaximumPins = 32;
    internal ToolProfileSnapshot Snapshot { get; }
    internal IReadOnlyList<ExternalToolProfileEntry> Entries { get; }

    private PassiveToolInspectionPlan(ToolProfileSnapshot snapshot, ExternalToolProfileEntry[] entries)
    {
        Snapshot = snapshot;
        Entries = Array.AsReadOnly(entries);
    }

    internal bool AcceptsProgress(ToolProfileSnapshot current, PassiveToolInspectionProgress progress) =>
        ReferenceEquals(Snapshot, current) && current.Readiness != ToolReadiness.Stale &&
        ReferenceEquals(progress.Plan, this) &&
        Entries.Any(entry => PassiveToolInspectionProjection.MatchesEntry(entry, progress.Diagnostic));

    internal static PassiveToolInspectionPlan? Create(ToolProfileSnapshot snapshot, string? selectedId = null)
    {
        if (snapshot.CurrentSettings?.Profile is not { } profile ||
            snapshot.Readiness is not (ToolReadiness.Configured or ToolReadiness.Blocked) ||
            snapshot.Pins.Count is 0 or > MaximumPins || profile.Tools.Count > MaximumPins ||
            profile.Tools.Count != snapshot.Pins.Count ||
            snapshot.Pins.Select(p => p.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count() != snapshot.Pins.Count ||
            profile.Tools.Select(p => p.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count() != profile.Tools.Count)
            return null;

        List<ExternalToolProfileEntry> entries = new List<ExternalToolProfileEntry>();
        foreach (ToolProfileRow row in snapshot.Pins)
        {
            ExternalToolProfileEntry? entry = profile.Tools.SingleOrDefault(p =>
                string.Equals(p.Id, row.Id, StringComparison.OrdinalIgnoreCase));
            // Bind to exact provider-supplied pin, not a path supplied by a UI event or install report.
            if (entry is null || !string.Equals(entry.Id, row.Id, StringComparison.Ordinal) ||
                !string.Equals(entry.ExecutablePath, row.ExecutablePath, StringComparison.Ordinal) ||
                !string.Equals(entry.ExecutableSha256, row.ExecutableSha256, StringComparison.Ordinal) ||
                !string.Equals(entry.Version, row.Version, StringComparison.Ordinal) ||
                entry.ExecutableSha256 is not { Length: 64 } || !entry.ExecutableSha256.All(Uri.IsHexDigit) ||
                !Path.IsPathFullyQualified(entry.ExecutablePath))
                return null;
            if (selectedId is null || string.Equals(selectedId, row.Id, StringComparison.OrdinalIgnoreCase))
                entries.Add(entry);
        }
        return entries.Count == 0 ? null : new(snapshot, entries.ToArray());
    }
}

internal sealed record PassiveToolInspectionProgress(PassiveToolInspectionPlan Plan,
    ToolExecutableDiagnostic Diagnostic);

internal sealed record PassiveToolInspectionResult(PassiveToolInspectionPlan Plan,
    IReadOnlyList<ToolExecutableDiagnostic> Rows, bool Cancelled, bool DeadlineExpired)
{
    // Root also uses this predicate before reporting terminal completion.
    // Bind both the exact snapshot and the complete ordered result envelope.
    internal bool IsCurrent(ToolProfileSnapshot snapshot) =>
        PassiveToolInspectionProjection.IsCurrent(snapshot, this);

    internal int Completed => Rows.Count(row => row.Outcome is not
        (ToolExecutableOutcome.NotRun or ToolExecutableOutcome.Cancelled));
}

/// <summary>Bounded read-only batch body. No process APIs, profile mutation, host approval,
/// UI dispatch or detached work. Cooperative deadlines do not claim completed cleanup until await returns.</summary>
internal static class PassiveToolInspectionBatch
{
    internal const int MaximumConcurrency = 2;
    internal static readonly TimeSpan PerPinTimeout = TimeSpan.FromSeconds(30);
    internal static readonly TimeSpan BatchTimeout = TimeSpan.FromMinutes(2);

    internal static Task<PassiveToolInspectionResult> RunAsync(PassiveToolInspectionPlan plan,
        IProgress<PassiveToolInspectionProgress>? progress, CancellationToken token) =>
        RunAsync(plan, DeclaredExecutableInspector.InspectAsync, progress, token,
            PerPinTimeout, BatchTimeout);

    // Injectable passive reader and deadlines for deterministic managed tests only.
    internal static async Task<PassiveToolInspectionResult> RunAsync(PassiveToolInspectionPlan plan,
        Func<string, CancellationToken, Task<DeclaredExecutableObservation>> inspect,
        IProgress<PassiveToolInspectionProgress>? progress, CancellationToken token,
        TimeSpan pinTimeout, TimeSpan batchTimeout)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(inspect);
        using CancellationTokenSource batchDeadline = new CancellationTokenSource(batchTimeout);
        using CancellationTokenSource batchStop = CancellationTokenSource.CreateLinkedTokenSource(token, batchDeadline.Token);
        ToolExecutableDiagnostic[] rows = plan.Entries.Select(entry => ToolExecutableDiagnostic.Failure(entry.Id,
            ToolExecutableOutcome.NotRun, "TOOL_INSPECTION_NOT_RUN")).ToArray();

        // Each slot is written by exactly one worker. Do not cancel the scheduler itself:
        // return explicit NotRun rows for unstarted items and await all admitted readers.
        await Parallel.ForEachAsync(Enumerable.Range(0, rows.Length),
            new ParallelOptions { MaxDegreeOfParallelism = MaximumConcurrency },
            async (index, _) =>
            {
                if (batchStop.IsCancellationRequested) return;
                ExternalToolProfileEntry entry = plan.Entries[index];
                using CancellationTokenSource pinDeadline = new CancellationTokenSource(pinTimeout);
                using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(batchStop.Token, pinDeadline.Token);

                ToolExecutableDiagnostic Interrupted() => token.IsCancellationRequested
                    ? ToolExecutableDiagnostic.Failure(entry.Id, ToolExecutableOutcome.Cancelled, "TOOL_INSPECTION_CANCELLED")
                    : ToolExecutableDiagnostic.Failure(entry.Id, ToolExecutableOutcome.TimedOut, "TOOL_INSPECTION_TIMEOUT");
                ToolExecutableDiagnostic diagnostic;
                try
                {
                    stop.Token.ThrowIfCancellationRequested();
                    DeclaredExecutableObservation observed = await inspect(entry.ExecutablePath, stop.Token).ConfigureAwait(false);
                    diagnostic = stop.IsCancellationRequested ? Interrupted()
                        : ToolExecutableDiagnostic.FromObservation(entry, observed);
                }
                catch (OperationCanceledException) when (stop.IsCancellationRequested)
                { diagnostic = Interrupted(); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
                    System.Security.SecurityException or ArgumentException or InvalidDataException or
                    NotSupportedException or System.Security.Cryptography.CryptographicException)
                {
                    ToolExecutableOutcome outcome = ex switch
                    {
                        FileNotFoundException or DirectoryNotFoundException => ToolExecutableOutcome.NotFound,
                        UnauthorizedAccessException or System.Security.SecurityException => ToolExecutableOutcome.AccessDenied,
                        _ => ToolExecutableOutcome.ReadFailed
                    };
                    diagnostic = stop.IsCancellationRequested ? Interrupted()
                        : ToolExecutableDiagnostic.Failure(entry.Id, outcome, outcome switch
                        {
                            ToolExecutableOutcome.NotFound => "TOOL_EXECUTABLE_NOT_FOUND",
                            ToolExecutableOutcome.AccessDenied => "TOOL_EXECUTABLE_ACCESS_DENIED",
                            _ => "TOOL_EXECUTABLE_READ_REFUSED"
                        });
                }
                rows[index] = diagnostic;
                // The caller must marshal progress and reject old plan/epoch callbacks.
                progress?.Report(new(plan, diagnostic));
            }).ConfigureAwait(false);

        return new(plan, Array.AsReadOnly(rows), token.IsCancellationRequested,
            batchDeadline.IsCancellationRequested && !token.IsCancellationRequested);
    }

    // Compatibility seam for the existing root. Result admission and projection
    // no longer belong to the asynchronous file reader.
    internal static ToolProfileSnapshot ApplyCurrent(ToolProfileSnapshot current, PassiveToolInspectionResult result) =>
        PassiveToolInspectionProjection.ApplyCurrent(current, result);
}

/// <summary>Pure bounded terminal/progress projection. No operation ownership,
/// scheduling, filesystem reads, UI dispatch or approval. A complete result
/// is indexed by the exact immutable plan, not by arbitrary diagnostic IDs.</summary>
internal static class PassiveToolInspectionProjection
{
    internal static bool MatchesEntry(ExternalToolProfileEntry entry, ToolExecutableDiagnostic diagnostic)
    {
        if (diagnostic is null || !string.Equals(entry.Id, diagnostic.Id, StringComparison.Ordinal) ||
            !Enum.IsDefined(diagnostic.Outcome)) return false;
        // A matched row must carry the same pinned digest and positive PE/size
        // observation. This is only consistency checking of provider observations,
        // never a new file read, execution approval or path-custody receipt.
        return diagnostic.Outcome != ToolExecutableOutcome.Matched ||
            (diagnostic.CheckedUtc is not null && diagnostic.ObservedBytes is > 0 &&
             diagnostic.WindowsX64Pe == true &&
             string.Equals(entry.ExecutableSha256, diagnostic.ObservedSha256,
                 StringComparison.OrdinalIgnoreCase));
    }

    internal static bool IsCurrent(ToolProfileSnapshot snapshot, PassiveToolInspectionResult result)
    {
        if (!ReferenceEquals(result.Plan.Snapshot, snapshot) ||
            snapshot.Readiness == ToolReadiness.Stale ||
            result.Rows.Count != result.Plan.Entries.Count ||
            result.Rows.Count is 0 or > PassiveToolInspectionPlan.MaximumPins ||
            (result.Cancelled && result.DeadlineExpired)) return false;
        for (int i = 0; i < result.Rows.Count; i++)
        {
            ToolExecutableDiagnostic row = result.Rows[i];
            if (!MatchesEntry(result.Plan.Entries[i], row)) return false;
            if (row.Outcome == ToolExecutableOutcome.Cancelled && !result.Cancelled) return false;
            if (row.Outcome == ToolExecutableOutcome.NotRun &&
                !result.Cancelled && !result.DeadlineExpired) return false;
        }
        return true;
    }

    // Only attach diagnostic observations. A matching passive SHA never promotes existing
    // route readiness. A definitive failed recheck conservatively removes an old inspected state.
    internal static ToolProfileSnapshot ApplyCurrent(ToolProfileSnapshot current, PassiveToolInspectionResult result)
    {
        if (result.Cancelled || !IsCurrent(current, result)) return current;
        Dictionary<string, ToolExecutableDiagnostic> observations = result.Rows.ToDictionary(row => row.Id, StringComparer.Ordinal);
        return current with
        {
            Pins = current.Pins.Select(pin =>
            {
                if (!observations.TryGetValue(pin.Id, out ToolExecutableDiagnostic? diagnostic)) return pin;
                // Unstarted deadline rows must not display an old match as if
                // observed in this batch. Do not promote blocked route readiness.
                if (diagnostic.Outcome == ToolExecutableOutcome.NotRun)
                    return pin with
                    {
                        ExecutableDiagnostic = diagnostic,
                        Readiness = pin.Readiness == ToolReadiness.Inspected ? ToolReadiness.Configured : pin.Readiness,
                        ReasonCode = "TOOL_INSPECTION_NOT_RUN"
                    };
                if (diagnostic.Outcome == ToolExecutableOutcome.Cancelled) return pin;
                bool failed = diagnostic.Outcome != ToolExecutableOutcome.Matched;
                return pin with
                {
                    ExecutableDiagnostic = diagnostic,
                    Readiness = failed ? ToolReadiness.Blocked : pin.Readiness,
                    ReasonCode = failed ? diagnostic.ReasonCode : pin.Readiness == ToolReadiness.Blocked
                        ? "TOOL_RECHECK_MATCHED_ROUTE_STATE_UNCHANGED" : pin.ReasonCode
                };
            }).ToArray()
        };
    }
}
