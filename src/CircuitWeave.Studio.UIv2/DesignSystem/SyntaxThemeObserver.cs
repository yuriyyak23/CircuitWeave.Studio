using Microsoft.UI.Xaml;
using Windows.UI.ViewManagement;

namespace CircuitWeave.Studio.UIv2.DesignSystem;

// Bind to the realized control: component effects can run before an ElementRef is populated.
internal sealed class SyntaxThemeObserver
{
    private FrameworkElement? _element;
    private AccessibilitySettings? _accessibility;
    private Action<ElementTheme?>? _changed;
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _contrastTimer;
    private bool _contrastSubscribed;
    private ElementTheme? _lastTheme;
    private bool _hasTheme;

    public void Attach(FrameworkElement element, Action<ElementTheme?> changed)
    {
        _changed = changed;
        if (ReferenceEquals(_element, element)) return;
        Detach();
        _changed = changed;
        _element = element;
        _accessibility = new AccessibilitySettings();
        element.Loaded += Loaded;
        element.Unloaded += Unloaded;
        element.ActualThemeChanged += ThemeChanged;
        try
        {
            _accessibility.HighContrastChanged += ContrastChanged;
            _contrastSubscribed = true;
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            // Some Windows sessions cannot register this WinRT event. Continue to
            // observe the setting without launching processes or polling the file system.
            _contrastTimer = element.DispatcherQueue.CreateTimer();
            _contrastTimer.Interval = TimeSpan.FromSeconds(1);
            _contrastTimer.Tick += TimerTick;
            _contrastTimer.Start();
        }
        QueueUpdate(element);
    }

    private void Loaded(object sender, RoutedEventArgs args) => QueueUpdate((FrameworkElement)sender);
    private void ThemeChanged(FrameworkElement sender, object args) => QueueUpdate(sender);
    private void TimerTick(Microsoft.UI.Dispatching.DispatcherQueueTimer sender, object args)
    {
        if (_element is { } element) QueueUpdate(element);
    }
    private void ContrastChanged(AccessibilitySettings sender, object args)
    {
        if (_element is { } element) QueueUpdate(element);
    }
    private void Unloaded(object sender, RoutedEventArgs args) => Detach();

    private void QueueUpdate(FrameworkElement element) => element.DispatcherQueue.TryEnqueue(() =>
    {
        if (ReferenceEquals(_element, element) && _accessibility is { } accessibility)
        {
            ElementTheme? theme = accessibility.HighContrast ? null : element.ActualTheme;
            if (!_hasTheme || _lastTheme != theme)
            {
                _hasTheme = true;
                _lastTheme = theme;
                _changed?.Invoke(theme);
            }
        }
    });

    public void Detach()
    {
        if (_element is { } element)
        {
            element.Loaded -= Loaded;
            element.Unloaded -= Unloaded;
            element.ActualThemeChanged -= ThemeChanged;
        }
        if (_contrastTimer is { } timer)
        {
            timer.Stop();
            timer.Tick -= TimerTick;
            _contrastTimer = null;
        }
        if (_contrastSubscribed && _accessibility is { } accessibility)
            accessibility.HighContrastChanged -= ContrastChanged;
        _contrastSubscribed = false;
        _hasTheme = false;
        _element = null;
        _accessibility = null;
        _changed = null;
    }
}
