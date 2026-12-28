using System.Runtime.InteropServices;
using Interop.UIAutomationClient;
using IsleBar.App.Interop;
using IsleBar.Core.Ui;
using static IsleBar.App.Interop.NativeMethods;

namespace IsleBar.App.Tracking;

/// <summary>Where the real Windows search box is.</summary>
/// <param name="Mode">Whether to cover it, sit to its left, or hide.</param>
/// <param name="X">Screen x where our window goes (physical pixels).</param>
/// <param name="Y">Screen y where our window goes.</param>
/// <param name="TrayLeft">Where the taskbar window was (screen) when X and Y were read, in the same pass — the pill is placed
/// relative to it. Read later on the UI thread instead, it disagreed while an auto-hide taskbar slid in or out, and the pill
/// jumped or sat off its spot (review 11-03).</param>
/// <param name="TrayTop">See <paramref name="TrayLeft"/>.</param>
/// <param name="Width">The width the pill takes there where that isn't its own: on a low taskbar (Settings: taskbar size "Small")
/// the real search box's — see <see cref="PillSize"/>. X and Y are for that size.</param>
/// <param name="Height">See <paramref name="Width"/>.</param>
internal sealed record BarPlacement(PlacementMode Mode, int X, int Y, int? TrayLeft = null, int? TrayTop = null,
    int? Width = null, int? Height = null)
{
    public static readonly BarPlacement Hidden = new(PlacementMode.Hide, 0, 0);
}

internal enum PlacementMode
{
    /// <summary>Cover exactly over the real search box (the best case).</summary>
    OverRealSearchBox,

    /// <summary>Search box off and taskbar left-aligned → we would cover icons, so hide.</summary>
    Hide,

    /// <summary>Search box off and center-aligned → sit in the empty space at the left edge.</summary>
    TaskbarLeftEdge,
}

/// <summary>
/// Follows the position of the real search box (Settings: "Search box", SearchboxTaskbarMode=2, UIA AutomationId <c>SearchButton</c>).
/// Windows reserves that spot, so when icons are added Windows moves them aside itself,
/// and we just keep covering it and follow along.
///
/// <b>Always runs on a background MTA thread.</b> Querying Explorer via UIA from the UI thread
/// makes both wait on each other and Explorer hangs — actually happened on 09-29 as AppHangXProcB1.
/// The UI thread only reads <see cref="Current"/>.
///
/// UIA uses <b>COM <c>IUIAutomation</c></b>, not WPF's <c>System.Windows.Automation</c>
/// (WinUI has no WPF side; same API as the Python version: CUIAutomation · TreeScope_Descendants ·
/// UIA_AutomationIdPropertyId). NuGet <c>Interop.UIAutomationClient</c>.
///
/// <b>This file has never been built. Needs phase-0 verification on PC.</b>
/// </summary>
internal sealed class SearchBoxTracker : IDisposable
{
    private const string SearchBoxAutomationId = "SearchButton";
    private const string StartButtonAutomationId = "StartButton";
    private const string WidgetsButtonAutomationId = "WidgetsButton";

    private const int SM_CXSCREEN = 0;   // the main screen's width; the taskbar's window is always on that screen, which starts at 0,0

    /// <summary>Wait before searching again when the search box wasn't found (searching often keeps Explorer busy).</summary>
    private static readonly TimeSpan NotFoundDelay = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan FastPoll = TimeSpan.FromMilliseconds(30);      // while the taskbar is reflowing, track closely
    private static readonly TimeSpan FastWindow = TimeSpan.FromMilliseconds(650);   // ...for this long after the last change, then back to the idle poll

    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(250);

    private volatile int _barWidth;
    private volatile int _barHeight;
    private readonly double _barWidthDip;   // the pill's width at 100 %, whatever scale it has now
    private readonly double _barHeightDip;
    private readonly CancellationTokenSource _stop = new();
    private Thread? _thread;
    private PlacementMode? _loggedMode;

    public SearchBoxTracker(int barWidth, int barHeight)
    {
        _barWidth = barWidth;
        _barHeight = barHeight;
        _barWidthDip = barWidth / DpiSetup.Scale;
        _barHeightDip = barHeight / DpiSetup.Scale;
        Current = BarPlacement.Hidden;
    }

    /// <summary>The pill's own size is another from now on (another scale): the next look places it for that.</summary>
    public void Resize(int barWidth, int barHeight) => (_barWidth, _barHeight) = (barWidth, barHeight);

    /// <summary>
    /// Latest position found by the background thread. The UI thread reads only this.
    /// (Reference assignment is atomic, so torn values are never seen.)
    /// </summary>
    public BarPlacement Current { get; private set; }

    /// <summary>Fired (on the tracker thread) the moment the position changes, so the UI can move the pill without waiting for its next poll — no lag when the taskbar reflows.</summary>
    public Action? OnChanged { get; set; }

    private DateTime _lastChangeUtc = DateTime.MinValue;

    private void SetCurrent(BarPlacement placement)
    {
        if (placement != Current)
        {
            Current = placement;
            _lastChangeUtc = DateTime.UtcNow;   // start a short fast-poll burst so a taskbar reflow is tracked smoothly, not in one 250ms jump
            OnChanged?.Invoke();
        }
    }

    public void Start()
    {
        if (_thread is not null)
        {
            return;
        }

        _thread = new Thread(Loop)
        {
            IsBackground = true,
            Name = "IsleBar UIA tracker",
        };

        // MTA: calling UIA from the same apartment as the UI thread (STA) makes them wait on each other
        _thread.SetApartmentState(ApartmentState.MTA);
        _thread.Start();
    }

    private void Loop()
    {
        // an unexpected error used to end tracking for good — the pill stopped following the taskbar until a restart (review 10-03)
        while (true)
        {
            try
            {
                LoopCore();
                return;   // stopped
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                TaskbarHost.Log($"tracker error, starting over: {ex.GetType().Name} {ex.Message}");
                try
                {
                    if (_stop.IsCancellationRequested || _stop.Token.WaitHandle.WaitOne(TimeSpan.FromSeconds(2)))
                    {
                        return;
                    }
                }
                catch (ObjectDisposedException)
                {
                    return;
                }
            }
        }
    }

    private void LoopCore()
    {
        var automation = (IUIAutomation)new CUIAutomation();
        IUIAutomationElement? searchBox = null;
        var (bandTop, bandHeight) = TaskbarBand();

        while (!_stop.IsCancellationRequested)
        {
            var delay = DateTime.UtcNow - _lastChangeUtc < FastWindow ? FastPoll : PollInterval;
            try
            {
                var tray = TaskbarHost.FindTaskbar();
                if (tray == IntPtr.Zero)
                {
                    searchBox = null;      // Explorer is restarting
                }
                else
                {
                    searchBox ??= FindDescendant(automation, tray, SearchBoxAutomationId);

                    var rect = searchBox is null ? default : searchBox.CurrentBoundingRectangle;
                    var trayRect = default(RECT);
                    var trayKnown = GetWindowRect(tray, out trayRect);
                    var dpi = GetDpiForWindow(tray);
                    var scale = (dpi == 0 ? DpiSetup.LaidOutDpi : dpi) / 96.0;   // the taskbar's own
                    // At the left or right of the screen the taskbar is a narrow column: the pill doesn't fit into it, and placed there
                    // it was never seen
                    var upright = trayKnown && TaskbarEdges.Of(
                        new ScreenRect(trayRect.Left, trayRect.Top, trayRect.Right, trayRect.Bottom),
                        new ScreenRect(0, 0, GetSystemMetrics(SM_CXSCREEN), GetSystemMetrics(SM_CYSCREEN))) is TaskbarEdge.Left or TaskbarEdge.Right;
                    // "Search icon only" / "icon and label": the button is far narrower than the pill, and centring the pill on it
                    // covered the Start button and the icons beside it (review 10-03) — treat it like no search box
                    if (!upright && BarSpot.IsFullBox(rect.right - rect.left, _barWidthDip, dpi == 0 ? DpiSetup.LaidOutDpi : dpi))
                    {
                        // On a low taskbar (taskbar size "Small") the box is lower and narrower than the pill, which reached
                        // over the Start button and the first app button at its own size (seen 12-27): it takes the box's.
                        // On the usual taskbar there is nothing fitted, and the pill is placed as ever.
                        var fitted = PillSize.OverBox(rect.right - rect.left, rect.bottom - rect.top,
                            trayKnown ? trayRect.Bottom - trayRect.Top : 0, _barWidthDip * scale, _barHeightDip * scale);
                        int width = fitted?.Width ?? _barWidth, height = fitted?.Height ?? _barHeight;
                        SetCurrent(new BarPlacement(
                            PlacementMode.OverRealSearchBox,
                            rect.left + ((rect.right - rect.left - width) / 2),
                            rect.top + ((rect.bottom - rect.top - height) / 2),
                            trayKnown ? trayRect.Left : null,
                            trayKnown ? trayRect.Top : null,
                            fitted?.Width,
                            fitted?.Height));
                    }
                    else
                    {
                        // No search box (turned off, or only an icon). Pick a spot that doesn't cover anything: with the icons
                        // centred, the free stretch left of the Start button — after the Widgets button when it's there (it sits at
                        // the left edge by default; the pill used to cover it — review 10-03). Not enough room → hide.
                        searchBox = null;
                        var start = FindDescendant(automation, tray, StartButtonAutomationId);
                        var startX = start?.CurrentBoundingRectangle.left ?? 0;
                        var widgets = FindDescendant(automation, tray, WidgetsButtonAutomationId);
                        var widgetsRect = widgets is null ? default : widgets.CurrentBoundingRectangle;
                        var left = DpiSetup.Px(12);
                        if (widgetsRect.right > widgetsRect.left && widgetsRect.left < startX)
                        {
                            left = widgetsRect.right + DpiSetup.Px(8);
                        }

                        // The taskbar window itself where it can be read: the work-area guess is wrong for an auto-hide taskbar
                        // (the work area then reaches the screen bottom) and left the pill off the band, unseen (review 11-03)
                        (bandTop, bandHeight) = trayKnown && trayRect.Bottom > trayRect.Top
                            ? (trayRect.Top, trayRect.Bottom - trayRect.Top)
                            : TaskbarBand();
                        // a low taskbar is as high as the pill itself: lowered there, to stand in it as the search box would
                        var fitted = PillSize.InBand(bandHeight, _barWidthDip * scale, _barHeightDip * scale, scale);
                        int width = fitted?.Width ?? _barWidth, height = fitted?.Height ?? _barHeight;
                        SetCurrent(!upright && startX > DpiSetup.Px(300) && left + width <= startX - DpiSetup.Px(8)
                            ? new BarPlacement(
                                PlacementMode.TaskbarLeftEdge,
                                left,
                                bandTop + ((bandHeight - height) / 2),
                                trayKnown ? trayRect.Left : null,
                                trayKnown ? trayRect.Top : null,
                                fitted?.Width,
                                fitted?.Height)
                            : BarPlacement.Hidden);
                        delay = NotFoundDelay;
                    }
                }
            }
            catch (COMException ex)
            {
                TaskbarHost.Log($"UIA error: {ex.Message}");
                searchBox = null;     // Explorer restarted → find it again on the next pass
            }
            catch (Exception ex) when (ex is InvalidOperationException or TimeoutException)
            {
                searchBox = null;
            }

            if (Current.Mode != _loggedMode)
            {
                _loggedMode = Current.Mode;
                TaskbarHost.Log($"placement: {Current.Mode} x={Current.X} y={Current.Y}");
            }

            if (_stop.Token.WaitHandle.WaitOne(delay))
            {
                return;
            }
        }
    }

    private static IUIAutomationElement? FindDescendant(IUIAutomation automation, IntPtr trayWindow, string automationId)
    {
        var tray = automation.ElementFromHandle(trayWindow);
        if (tray is null)
        {
            return null;
        }

        using var condition = new ConditionScope(
            automation.CreatePropertyCondition(UIA_PropertyIds.UIA_AutomationIdPropertyId, automationId));
        return tray.FindFirst(TreeScope.TreeScope_Descendants, condition.Condition);
    }

    /// <summary>Taskbar strip = the screen bottom minus the work area.</summary>
    private static (int Top, int Height) TaskbarBand()
    {
        var work = default(RECT);
        var screenHeight = GetSystemMetrics(SM_CYSCREEN);
        if (!SystemParametersInfo(SPI_GETWORKAREA, 0, ref work, 0) || work.Bottom >= screenHeight)
        {
            var guess = DpiSetup.Px(48);
            return (screenHeight - guess, guess);
        }

        return (work.Bottom, screenHeight - work.Bottom);
    }

    public void Dispose()
    {
        _stop.Cancel();
        _thread?.Join(TimeSpan.FromSeconds(2));
        _stop.Dispose();
    }

    /// <summary>To release condition objects reliably (piled-up COM references make Explorer sluggish).</summary>
    private readonly struct ConditionScope(IUIAutomationCondition condition) : IDisposable
    {
        public IUIAutomationCondition Condition { get; } = condition;

        public void Dispose()
        {
            if (Condition is not null && Marshal.IsComObject(Condition))
            {
                Marshal.ReleaseComObject(Condition);
            }
        }
    }
}
