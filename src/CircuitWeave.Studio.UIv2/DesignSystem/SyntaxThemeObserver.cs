using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Windows.UI.ViewManagement;

namespace CircuitWeave.Studio.UIv2.DesignSystem;

// Bind to the realized control: component effects can run before an ElementRef is populated.
// Attach/Detach and Loaded/Unloaded are UI-thread operations. HighContrastChanged may
// arrive on another thread; each loaded lifetime owns its queued update and subscriptions.
internal sealed class SyntaxThemeObserver
{
    private FrameworkElement? _element;
    private Action<ElementTheme?>? _changed;
    private Observation? _observation;

    public void Attach(FrameworkElement element, Action<ElementTheme?> changed)
    {
        if (ReferenceEquals(_element, element))
        {
            if (_changed != changed)
            {
                _changed = changed;
                if (_observation is { } current)
                {
                    current.HasTheme = false;
                    QueueUpdate(current);
                }
            }
            return;
        }

        Detach();
        _element = element;
        _changed = changed;
        element.Loaded += Loaded;
        element.Unloaded += Unloaded;
        if (element.IsLoaded) StartObserving(element);
    }

    private void Loaded(object sender, RoutedEventArgs args)
    {
        if (ReferenceEquals(sender, _element) && _element is { } element)
            StartObserving(element);
    }

    private void Unloaded(object sender, RoutedEventArgs args)
    {
        // A temporary unload is not a Reactor unmount. Keep the Loaded handler
        // so the same control can resume observing on reattachment.
        if (ReferenceEquals(sender, _element)) StopObserving();
    }

    private void StartObserving(FrameworkElement element)
    {
        if (_observation is not null) return;

        Observation observation = new Observation(this, element);
        Volatile.Write(ref _observation, observation);
        element.ActualThemeChanged += observation.ThemeChanged;

        try
        {
            observation.Accessibility = new AccessibilitySettings();
            try
            {
                observation.Accessibility.HighContrastChanged += observation.ContrastChanged;
                observation.ContrastSubscribed = true;
            }
            catch (COMException)
            {
                // Some Windows sessions cannot register the WinRT event.
                // Keep one bounded dispatcher timer for the loaded lifetime.
                DispatcherQueueTimer timer = observation.Queue.CreateTimer();
                observation.ContrastTimer = timer;
                timer.Interval = TimeSpan.FromSeconds(1);
                timer.Tick += observation.TimerTick;
                timer.Start();
                observation.ContrastTimerStarted = true;
            }
        }
        catch (COMException)
        {
            // If accessibility settings are unavailable, ReadTheme returns
            // null (native foreground). Never assume High Contrast is off.
            // A timer that could not start is retired with this observation.
        }

        QueueUpdate(observation);
    }

    private void QueueUpdate(Observation observation)
    {
        if (!ReferenceEquals(Volatile.Read(ref _observation), observation) ||
            Interlocked.Exchange(ref observation.UpdatePending, 1) != 0)
            return;

        bool enqueued = false;
        try
        {
            enqueued = observation.Queue.TryEnqueue(() =>
            {
                Interlocked.Exchange(ref observation.UpdatePending, 0);
                if (!ReferenceEquals(Volatile.Read(ref _observation), observation))
                    return;

                ElementTheme? theme = ReadTheme(observation);
                if (!observation.HasTheme || observation.LastTheme != theme)
                {
                    observation.HasTheme = true;
                    observation.LastTheme = theme;
                    _changed?.Invoke(theme);
                }
            });
        }
        catch (COMException)
        {
            // Dispatcher shutdown: do not run the UI callback inline.
        }
        finally
        {
            if (!enqueued) Interlocked.Exchange(ref observation.UpdatePending, 0);
        }
    }

    private static ElementTheme? ReadTheme(Observation observation)
    {
        try
        {
            if ((!observation.ContrastSubscribed && !observation.ContrastTimerStarted) ||
                observation.Accessibility is not { } accessibility || accessibility.HighContrast)
                return null;

            ElementTheme theme = observation.Element.ActualTheme;
            return theme is ElementTheme.Light or ElementTheme.Dark ? theme : null;
        }
        catch (COMException)
        {
            // Fail to native foreground when the system contrast cannot be read.
            return null;
        }
    }

    private void StopObserving()
    {
        // Invalidate queued callbacks before removing subscriptions. An old
        // dispatcher item cannot publish even if the same element is loaded again.
        Observation? observation = Interlocked.Exchange(ref _observation, null);
        if (observation is null) return;

        observation.Element.ActualThemeChanged -= observation.ThemeChanged;
        if (observation.ContrastTimer is { } timer)
        {
            timer.Tick -= observation.TimerTick;
            timer.Stop();
            observation.ContrastTimer = null;
        }
        if (observation.ContrastSubscribed && observation.Accessibility is { } accessibility)
            accessibility.HighContrastChanged -= observation.ContrastChanged;
    }

    public void Detach()
    {
        if (_element is { } element)
        {
            element.Loaded -= Loaded;
            element.Unloaded -= Unloaded;
        }
        _element = null;
        _changed = null;
        StopObserving();
    }

    private sealed class Observation(SyntaxThemeObserver owner, FrameworkElement element)
    {
        public FrameworkElement Element { get; } = element;
        public DispatcherQueue Queue { get; } = element.DispatcherQueue;
        public AccessibilitySettings? Accessibility;
        public DispatcherQueueTimer? ContrastTimer;
        public bool ContrastSubscribed;
        public bool ContrastTimerStarted;
        public int UpdatePending;
        public bool HasTheme;
        public ElementTheme? LastTheme;

        public void ThemeChanged(FrameworkElement sender, object args) => owner.QueueUpdate(this);
        public void ContrastChanged(AccessibilitySettings sender, object args) => owner.QueueUpdate(this);
        public void TimerTick(DispatcherQueueTimer sender, object args) => owner.QueueUpdate(this);
    }
}
