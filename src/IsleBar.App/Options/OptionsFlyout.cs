using IsleBar.App.Interop;
using IsleBar.Core.Configuration;
using IsleBar.Core.Localization;
using IsleBar.Core.Ui;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace IsleBar.App.Options;

/// <summary>
/// Quick launch options that pop up right above the search box when ⌄ is pressed (only those pinned in settings) + gear (open settings),
/// and the timer buttons (quick timers, Pomodoro — issue #3). Settings decide which of the two groups show; with no AI only timers.
/// Closes when clicking elsewhere or pressing Esc. Same look and position as the Python version's <c>open_fly</c>.
/// </summary>
internal sealed class OptionsFlyout : Window
{
    private const int WidthDip = 300;

    private readonly IsleBarSettings _settings;
    private readonly Action _changed;
    private readonly Action _openSettings;
    private readonly ContentControl _root;   // takes the keyboard when the menu opens (TakeKeyboard)
    private (ComboBox Box, bool List)? _escapeLeftTo;   // what the last Esc was left to (EscapeOwner)
    private bool _closing;

    public OptionsFlyout(IsleBarSettings settings, LanguageStrings text, Action changed, Action openSettings,
        bool showAi, IReadOnlyList<(string Label, Action Start)> timers)
    {
        _settings = settings;
        _changed = changed;
        _openSettings = openSettings;
        Title = text.Options;
        SystemBackdrop = new DesktopAcrylicBackdrop();

        var panel = new StackPanel { Padding = new Thickness(16, 14, 16, 16), Spacing = 10 };

        // Same compact toggle as the settings window: trim the 10 dip empty rows the stock ToggleSwitch keeps above/below its
        // knob, so a pinned "remote control" switch lines up with the segmented-button rows instead of standing taller (10-01).
        panel.Resources["ToggleSwitchPreContentMargin"] = 4.0;
        panel.Resources["ToggleSwitchPostContentMargin"] = 4.0;

        // Header: "Launch options" + gear ("Timer" when the menu holds only timers)
        var head = new Grid();
        head.Children.Add(new TextBlock
        {
            Text = showAi ? text.Options : text.Timer,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
        });
        var gear = new Button
        {
            Content = new FontIcon { Glyph = "", FontSize = 14 },
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            Padding = new Thickness(6),
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        ToolTipService.SetToolTip(gear, text.Settings);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(gear, text.Settings);   // only the icon's code was read out
        gear.Click += (_, _) =>
        {
            CloseQuietly();
            _openSettings();
        };
        head.Children.Add(gear);
        panel.Children.Add(head);

        if (showAi)
        {
            var shown = settings.Quick.Where(k => OptionControls.IsShown(settings, k)).ToList();
            foreach (var key in shown)
            {
                panel.Children.Add(OptionControls.Row(settings, text, key, compact: true, changed));
            }
        }

        if (timers.Count > 0)
        {
            panel.Children.Add(TimerRow(text, timers, labelled: showAi));
        }

        // An element of the menu's own for the keyboard, as in RecentFlyout. Without one nothing in the menu had the keyboard
        // when it opened while a question was being written: no key reached the menu, and Esc did nothing — it stayed open over
        // the question until something was clicked (on-screen check 12-27, with a Korean syllable still open and through UI
        // Automation). AppFonts wrapped the panel in a control that could not take the keyboard; now this one is the content.
        _root = new ContentControl
        {
            Content = panel,
            IsTabStop = false,   // only while it holds the keyboard (TakeKeyboard): Tab does not stop on something that shows no focus
            UseSystemFocusVisuals = false,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
        };
        Content = _root;
        _root.LostFocus += (_, e) =>
        {
            if (ReferenceEquals(e.OriginalSource, _root))
            {
                _root.IsTabStop = false;
            }
        };
        PopupPlacement.KeepKeyboardInside(_root, () => _closing);
        // Esc before the controls see it: the model box, where a name can be typed, keeps every Esc for itself once it has the
        // keyboard, so after a model was picked Esc no longer closed the menu and the next letter went into the model box
        // (on-screen check 12-26).
        _root.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Windows.System.VirtualKey.Escape)
            {
                _escapeLeftTo = null;
                return;
            }

            if (e.KeyStatus.WasKeyDown)
            {
                e.Handled = true;   // still held from the press before, which took a typed name back or closed a list: once per press
                return;
            }

            // An open list closes first, and a name being typed into the model box is taken back first: that Esc is the box's.
            // Once only: if the box did nothing with it, the next one closes the menu.
            var owner = EscapeOwner(panel);
            if (owner is not null && owner != _escapeLeftTo)
            {
                _escapeLeftTo = owner;
                return;
            }

            e.Handled = true;
            CloseQuietly();
        };
        _root.AddHandler(UIElement.PointerPressedEvent, new Microsoft.UI.Xaml.Input.PointerEventHandler((_, _) => _escapeLeftTo = null), handledEventsToo: true);

        // Closes when clicking elsewhere
        Activated += (_, e) =>
        {
            if (e.WindowActivationState == WindowActivationState.Deactivated)
            {
                ClickedAway |= !_closing;   // closing it by Esc or one of its buttons deactivates it too
                CloseQuietly();
            }
            else if (_root.IsLoaded && Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(_root.XamlRoot) is null)
            {
                TakeKeyboard();   // came to the front after it was placed
            }
        };
        Closed += (_, _) => _closing = true;

        PopupPlacement.MakeToolPopup(this);
    }

    /// <summary>It closed because another window was clicked: the keyboard belongs there now (see MainWindow.AfterOptions).</summary>
    public bool ClickedAway { get; private set; }

    /// <summary>
    /// Timer buttons, styled like the option buttons (compact). Beside a "Timer" label when the AI options are above it, like an
    /// option row; on their own under the "Timer" heading otherwise. A click starts it and closes the menu. Four to a line.
    /// </summary>
    private FrameworkElement TimerRow(LanguageStrings text, IReadOnlyList<(string Label, Action Start)> timers, bool labelled)
    {
        var lines = new StackPanel { Spacing = 4, HorizontalAlignment = labelled ? HorizontalAlignment.Right : HorizontalAlignment.Left };
        StackPanel? line = null;
        for (var i = 0; i < timers.Count; i++)
        {
            if (i % 4 == 0)
            {
                line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, HorizontalAlignment = lines.HorizontalAlignment };
                lines.Children.Add(line);
            }

            var (label, start) = timers[i];
            var button = new Button
            {
                Content = label,
                FontSize = 12,
                Padding = new Thickness(7, 2, 7, 3),
                MinWidth = 0,
                MinHeight = 0,
            };
            button.Click += (_, _) =>
            {
                CloseQuietly();
                start();
            };
            line!.Children.Add(button);
        }

        if (!labelled)
        {
            return lines;
        }

        var row = new Grid { ColumnSpacing = 16 };   // same as the option rows above
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.Children.Add(new TextBlock { Text = text.Timer, VerticalAlignment = VerticalAlignment.Center });
        Grid.SetColumn(lines, 1);
        row.Children.Add(lines);
        return row;
    }

    /// <summary>Opens above the search box, centred on <paramref name="anchorX"/>, 12 above the taskbar's top edge (<paramref name="bandTop"/>).</summary>
    public void ShowAbove(int anchorX, int bandTop)
        => PopupPlacement.ShowSized(this, _root, WidthDip, anchorX, bandTop, TakeKeyboard);

    /// <summary>The keyboard goes to the menu itself, to none of its controls: Esc closes it, Tab goes to the first control.</summary>
    private void TakeKeyboard()
    {
        if (!_closing)
        {
            _root.IsTabStop = true;
            _root.Focus(FocusState.Programmatic);
        }
    }

    /// <summary>
    /// The box an Esc belongs to before the menu: one whose list is open (Esc closes the list), or the model box while a name
    /// that is not the chosen one stands typed in it (Esc takes it back). Null when Esc is the menu's.
    /// </summary>
    private (ComboBox Box, bool List)? EscapeOwner(DependencyObject under)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(under); i++)
        {
            var child = VisualTreeHelper.GetChild(under, i);
            if (child is ComboBox { IsDropDownOpen: true } open)
            {
                return (open, true);
            }

            if (EscapeOwner(child) is { } found)
            {
                return found;
            }
        }

        if (!ReferenceEquals(under, _root.Content) || Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(_root.XamlRoot) is not TextBox typed)
        {
            return null;
        }

        for (DependencyObject? at = typed; at is not null; at = VisualTreeHelper.GetParent(at))
        {
            if (at is ComboBox { IsEditable: true } box)
            {
                return string.Equals(typed.Text, box.SelectedItem as string ?? string.Empty, StringComparison.Ordinal) ? null : (box, false);
            }
        }

        return null;
    }

    /// <summary>
    /// The input box moved, or the display scale changed, under the open menu: it goes along. Not with <see cref="ShowAbove"/>, which
    /// puts the window off the screen until its content is loaded: that happens only once.
    /// </summary>
    public void MoveAbove(int anchorX, int bandTop)
    {
        if (!_closing && _root.IsLoaded)
        {
            PopupPlacement.SizeAndPlaceAbove(this, _root, WidthDip, anchorX, bandTop);
        }
    }

    private void CloseQuietly()
    {
        if (_closing)
        {
            return;
        }

        _closing = true;
        PopupPlacement.CloseCleanly(this);
    }
}

/// <summary>
/// Common handling for small windows popped up above the search box — or below it when the taskbar is at the top of the screen. Every
/// window hands in the edge it stays clear of (<c>bandTop</c>); which way it opens from there is worked out here (<see cref="Below"/>),
/// each time, so also when an open window is fitted again.
/// </summary>
internal static class PopupPlacement
{
    /// <summary>
    /// The main screen and its work area if windows open below the edge <paramref name="bandTop"/>: the taskbar is at the top, and this
    /// is its bottom edge. Null: they open above it, as with any other taskbar.
    /// </summary>
    public static (ScreenRect Screen, ScreenRect Work)? Below(int anchorX, int bandTop)
    {
        var taskbar = TaskbarHost.Edge;
        if (taskbar != TaskbarEdge.Top)
        {
            return null;
        }

        var area = DisplayArea.GetFromPoint(new Windows.Graphics.PointInt32(anchorX, bandTop), DisplayAreaFallback.Primary);
        var screen = RectOf(area.OuterBounds);
        return PopupSpot.OpensBelow(taskbar, bandTop, screen) ? (screen, RectOf(area.WorkArea)) : null;

        static ScreenRect RectOf(Windows.Graphics.RectInt32 r) => new(r.X, r.Y, r.X + r.Width, r.Y + r.Height);
    }

    /// <summary>
    /// The fill of the long-question cards (preview and compose box), over their acrylic. A text box draws its caret by inverting
    /// what XAML has drawn under it, and over a bare acrylic backdrop that is nothing — the caret came out white and vanished on a
    /// light screen once Shift+Enter opened the compose box (owner 12-09; measured: no fill or alpha 128 white caret, alpha 200
    /// dark grey, 240 near black like a native caret). The bar's own input box shows its caret because the pill is drawn under it. The preview gets the same fill so the two
    /// cards look alike.
    /// </summary>
    public static Windows.UI.Color CardFill(ElementTheme theme) => theme == ElementTheme.Dark
        ? Microsoft.UI.ColorHelper.FromArgb(240, 32, 32, 32)
        : Microsoft.UI.ColorHelper.FromArgb(240, 243, 243, 243);

    /// <summary>Paints <paramref name="panel"/> with <see cref="CardFill"/>, following the theme.</summary>
    public static void FillCard(Panel panel)
    {
        panel.Background = new SolidColorBrush(CardFill(panel.ActualTheme));
        // Loading (before the first frame), not Loaded: a window opened after a theme switch drew one frame in the old colours
        panel.Loading += static (s, _) => Retint(s);
        panel.ActualThemeChanged += static (s, _) => Retint(s);
        static void Retint(object s)
        {
            if (s is Panel p && p.Background is SolidColorBrush b)
            {
                b.Color = CardFill(p.ActualTheme);
            }
        }
    }

    /// <summary>
    /// Whether the mouse is over this popup right now. A click on a popup takes activation from the bar even with NOACTIVATE,
    /// and the bar ended typing on that — closing the popup before the click arrived (file results did nothing, a click on the
    /// long-question preview wiped the question; 10-03). The bar checks this before ending typing.
    /// </summary>
    public static bool UnderCursor(Window window)
    {
        if (!window.AppWindow.IsVisible || !NativeMethods.GetCursorPos(out var p)
            || !NativeMethods.GetWindowRect(WinRT.Interop.WindowNative.GetWindowHandle(window), out var r))
        {
            return false;
        }

        return p.X >= r.Left && p.X < r.Right && p.Y >= r.Top && p.Y < r.Bottom;
    }

    /// <summary>
    /// The keyboard stays inside a popup's content. When a mouse button is released over a label or over empty space, XAML's
    /// outer scroller — above the content — takes the keyboard for itself (as it did on the pill, 12-23), and the content's
    /// key handlers are then not on the way of a key: Esc did nothing until a control was clicked.
    /// </summary>
    public static void KeepKeyboardInside(UIElement content, Func<bool> closing)
    {
        content.LosingFocus += (_, e) =>
        {
            if (closing() || e.NewFocusedElement is not { } to)
            {
                return;
            }

            for (var above = VisualTreeHelper.GetParent(content); above is not null; above = VisualTreeHelper.GetParent(above))
            {
                if (ReferenceEquals(above, to))
                {
                    e.TryCancel();
                    return;
                }
            }
        };
    }

    /// <summary>No title bar, fixed size, topmost, hidden from taskbar buttons/Alt+Tab. Rounded corners and shadow are the system's.</summary>
    public static void MakeToolPopup(Window window)
    {
        if (window.AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.SetBorderAndTitleBar(true, false);
            presenter.IsResizable = false;
            presenter.IsMaximizable = false;
            presenter.IsMinimizable = false;
            presenter.IsAlwaysOnTop = true;
        }

        window.AppWindow.IsShownInSwitchers = false;
    }

    /// <summary>
    /// Shows it off-screen first so the controls' templates are fully built before measuring, then moves it above the search box.
    /// (Measuring before showing gives a small width because button templates don't exist yet, and buttons overlap — measured on PC 09-29)
    /// </summary>
    /// <param name="placed">Runs once the window has been put in place (under a picture of the screen until it is drawn).</param>
    /// <param name="activate">False for a window that takes the keyboard itself once it is ready for it.</param>
    public static void ShowSized(Window window, FrameworkElement content, int widthDip, int anchorX, int bandTop, Action? placed = null, bool activate = true)
    {
        window.AppWindow.Move(new Windows.Graphics.PointInt32(-32000, -32000));
        void OnLoaded(object sender, RoutedEventArgs e)
        {
            content.Loaded -= OnLoaded;
            SizeAndPlaceAbove(window, content, widthDip, anchorX, bandTop);
            placed?.Invoke();
        }

        content.Loaded += OnLoaded;
        if (activate)
        {
            window.Activate();
        }
        else
        {
            window.AppWindow.Show(activateWindow: false);
        }
    }

    /// <summary>
    /// Fits to the content height and places above the search box in one window operation. While the popup is on screen, a separate
    /// resize and move each reached the screen as their own frame — the long-question preview flickered as you typed: a tall empty
    /// frame, or a white strip at the bottom when a line wrapped (promo film 9.35 s / 9.40 s, user 11-03). Does nothing when the
    /// size and place haven't changed, which is most keystrokes.
    /// </summary>
    public static void SizeAndPlaceAbove(Window window, FrameworkElement content, int widthDip, int anchorX, int bandTop) =>
        _ = SizeAndPlace(window, content, widthDip, anchorX, bandTop);

    /// <summary><see cref="SizeAndPlaceAbove"/>, telling whether the window actually changed.</summary>
    private static bool SizeAndPlace(Window window, FrameworkElement content, int widthDip, int anchorX, int bandTop)
    {
        var app = window.AppWindow;
        var size = ContentSize(window, content, widthDip, anchorX, bandTop);
        var at = AbovePosition(size, anchorX, bandTop);
        if (app.Size.Width == size.Width && app.Size.Height == size.Height && app.Position.X == at.X && app.Position.Y == at.Y)
        {
            return false;
        }

        if (app.IsVisible && !IsWaitingForFrame(window))
        {
            // On screen, the window reaches its new size a few frames before XAML has drawn it there (a band under the old text
            // when a line wrapped; an empty outline when placed on screen for the first time) — hold a picture of the screen as
            // it is now over both places until it has been drawn. A cloaked window isn't seen, so needs none.
            int left = at.X, top = at.Y, right = at.X + size.Width, bottom = at.Y + size.Height;
            if (app.Position.X > -30000)
            {
                left = Math.Min(left, app.Position.X);
                top = Math.Min(top, app.Position.Y);
                right = Math.Max(right, app.Position.X + app.Size.Width);
                bottom = Math.Max(bottom, app.Position.Y + app.Size.Height);
            }

            var shadow = DpiSetup.Px(16);   // the system shadow around the window moves with it; the bottom edge stays put above the bar
            if (Below(anchorX, bandTop) is null)
            {
                ScreenGhost.Popup.Cover(left - shadow, top - shadow, right + shadow, bottom);
            }
            else
            {
                ScreenGhost.Popup.Cover(left - shadow, top, right + shadow, bottom + shadow);   // here the top edge stays put, below the bar
            }
        }

        // its borders have the new scale by then, so the size is worked out again too
        Place(app, new Windows.Graphics.RectInt32(at.X, at.Y, size.Width, size.Height), () => FitAbove(window, content, widthDip, anchorX, bandTop));
        return true;
    }

    /// <summary>
    /// Moves and resizes a window in one operation, and once more if it came from a screen with another scale (Settings, dragged to
    /// a second monitor; a window waiting off screen, which Windows counts to the nearest one): Windows then sizes it again for the
    /// new scale, and it came out twice as large, past the edge of the screen (12-25).
    /// </summary>
    /// <param name="again">The place for the second time, when it depends on the scale. The same one if not given.</param>
    public static void Place(AppWindow app, Windows.Graphics.RectInt32 at, Func<Windows.Graphics.RectInt32>? again = null)
    {
        app.MoveAndResize(at);
        if (app.Size.Width != at.Width || app.Size.Height != at.Height)
        {
            app.MoveAndResize(again?.Invoke() ?? at);
        }
    }

    /// <summary>
    /// Shows a window that has been put in place, without activating it. If Windows takes in the other screen's scale only now that it
    /// is shown, and sizes it for that, it is placed once more; <see cref="Place"/> had compared the sizes while it was hidden.
    /// </summary>
    /// <param name="at">The place, worked out again then.</param>
    public static void ShowInPlace(AppWindow app, Func<Windows.Graphics.RectInt32> at)
    {
        var placed = app.Size;
        app.Show(activateWindow: false);
        if (app.Size.Width != placed.Width || app.Size.Height != placed.Height)
        {
            Place(app, at(), at);
        }
    }

    /// <summary>A popup shown cloaked, waiting for its first drawn frame: its handle and how many frames have gone by.</summary>
    private sealed class Waiting(IntPtr hwnd)
    {
        public IntPtr Hwnd { get; } = hwnd;
        public int Frames { get; set; }
    }

    private static readonly Dictionary<Window, Waiting> s_waitingForFrame = new();

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    private const int DWMWA_CLOAK = 13;

    /// <summary>Cloaked, a window is shown and drawn as usual but the system doesn't put it on screen. Takes the handle, not the
    /// Window: the Window may be closed by the time it is uncloaked, and touching a closed Window throws.</summary>
    private static void Cloak(IntPtr hwnd, bool on)
    {
        var value = on ? 1 : 0;
        _ = DwmSetWindowAttribute(hwnd, DWMWA_CLOAK, ref value, sizeof(int));   // a destroyed handle just fails — nothing to do
    }

    /// <summary>
    /// Shows a no-activate popup above the search box. Already on screen, it is just resized in place. Otherwise it is shown in
    /// place but cloaked, and uncloaked once XAML has drawn it: shown straight away, the first frame was the window's empty outline
    /// or a blank box before its content appeared (the long-question preview on paste, user 11-03). Off screen didn't help —
    /// XAML only drew the content once the window was on a screen.
    /// </summary>
    public static void ShowDrawnAbove(Window window, FrameworkElement content, int widthDip, int anchorX, int bandTop)
    {
        var app = window.AppWindow;
        if (s_waitingForFrame.TryGetValue(window, out var waiting))
        {
            // Still cloaked from a moment ago. Hidden meanwhile (the preview hides and shows as the text crosses the edge) → show
            // it again; resized → wait for a frame drawn at the new size before it is uncloaked.
            if (SizeAndPlace(window, content, widthDip, anchorX, bandTop))
            {
                waiting.Frames = 0;
            }

            if (!app.IsVisible)
            {
                app.Show(activateWindow: false);
            }

            return;
        }

        if (app.IsVisible && app.Position.X > -30000)
        {
            SizeAndPlaceAbove(window, content, widthDip, anchorX, bandTop);
            return;
        }

        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(window);
        var entry = new Waiting(hwnd);
        s_waitingForFrame[window] = entry;
        Cloak(hwnd, true);
        // hidden, so the tall temporary layout isn't seen
        Place(app, FitAbove(window, content, widthDip, anchorX, bandTop), () => FitAbove(window, content, widthDip, anchorX, bandTop));
        ShowInPlace(app, () => FitAbove(window, content, widthDip, anchorX, bandTop));

        void Done()
        {
            CompositionTarget.Rendering -= OnRendering;
            window.Closed -= OnClosed;
            s_waitingForFrame.Remove(window);
            Cloak(hwnd, false);   // also when hidden meanwhile, so the next show doesn't start cloaked
        }

        void OnRendering(object? sender, object e)
        {
            if (++entry.Frames >= 3)
            {
                Done();   // a Rendering tick comes before its frame is drawn; give the first frame time to reach the screen
            }
        }

        void OnClosed(object sender, WindowEventArgs e) => Done();   // closed while waiting (results closed by Enter/Esc at once)

        window.Closed += OnClosed;
        CompositionTarget.Rendering += OnRendering;
    }

    /// <summary>Whether <paramref name="window"/> was just shown cloaked by <see cref="ShowDrawnAbove"/> and is still waiting for its first frame.</summary>
    public static bool IsWaitingForFrame(Window window) => s_waitingForFrame.ContainsKey(window);

    /// <summary>
    /// Closes a popup without its last frame: a WinUI window closed while on screen showed one blank white frame before it went
    /// (the compose box on Enter, promo film 11-03). Cloaked first, it just disappears.
    /// </summary>
    public static void CloseCleanly(Window window)
    {
        try
        {
            SetCloaked(window, true);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            // already closing: nothing to hide
        }

        window.Close();
    }

    /// <summary>Cloaks or uncloaks a window: shown and drawn as usual, but kept off the screen while cloaked.</summary>
    public static void SetCloaked(Window window, bool on) => Cloak(WinRT.Interop.WindowNative.GetWindowHandle(window), on);

    /// <summary>Where and how big the window would be above the search box for this content, without changing the window
    /// (except a hidden window's temporary layout size).</summary>
    public static Windows.Graphics.RectInt32 FitAbove(Window window, FrameworkElement content, int widthDip, int anchorX, int bandTop)
    {
        var size = ContentSize(window, content, widthDip, anchorX, bandTop);
        var at = AbovePosition(size, anchorX, bandTop);
        return new Windows.Graphics.RectInt32(at.X, at.Y, size.Width, size.Height);
    }

    /// <summary>The outer window size that fits the content (width is the larger of <paramref name="widthDip"/> and the content).</summary>
    private static Windows.Graphics.SizeInt32 ContentSize(Window window, FrameworkElement content, int widthDip, int anchorX, int bandTop)
    {
        var app = window.AppWindow;
        // Width: the larger of the unconstrained content width (the minimum where buttons don't overlap) and the default width
        content.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
        var width = Math.Ceiling(Math.Max(widthDip, content.DesiredSize.Width));
        content.Measure(new Windows.Foundation.Size(width, double.PositiveInfinity));
        var wanted = content.DesiredSize.Height;

        // Off screen (hidden, or parked at -32000 before the first show) the window may be laid out against a tall client area first,
        // so the arranged height below isn't clipped (a fixed 600px here clipped long prompts at ~13 lines; sizing to the whole screen
        // made the window flash full-height on every keystroke — user 10-01). On screen that temporary size would itself be seen,
        // so there the measured height alone decides.
        var onScreen = app.IsVisible && app.Position.X > -30000;
        if (!onScreen)
        {
            var workArea = DisplayArea.GetFromWindowId(app.Id, DisplayAreaFallback.Primary).WorkArea;
            var layoutHeight = Math.Min(workArea.Height, Math.Max(DpiSetup.Px(600), DpiSetup.Px((int)Math.Ceiling(wanted)) + DpiSetup.Px(16)));
            app.ResizeClient(new Windows.Graphics.SizeInt32(DpiSetup.Px((int)width), layoutHeight));
        }

        // Height: the height actually arranged at that width (anchored at top, so leftover space isn't included)
        content.VerticalAlignment = VerticalAlignment.Top;
        content.UpdateLayout();
        // Size by the outer size: on a window without a title bar, ResizeClient grows by the height of the nonexistent title bar (measured on PC 09-29)
        var client = app.ClientSize;
        var outer = app.Size;
        var chromeW = outer.Width - client.Width;   // sum of left and right borders
        var hasTitle = app.Presenter is OverlappedPresenter { HasTitleBar: true };
        var chromeH = hasTitle ? outer.Height - client.Height : chromeW;   // includes the title bar height if there is one
        // ActualHeight can still be clipped to the window's previous size (the resize lands asynchronously) — the long-prompt
        // compose window stayed ~100 tall under 40 lines (user 10-01) — so never go below the measured height. An arrangement at
        // another width says nothing about this one, so it only counts when the window already has this width.
        var arranged = client.Width == DpiSetup.Px((int)width) ? content.ActualHeight : 0;
        var height = DpiSetup.Px((int)Math.Ceiling(Math.Max(arranged, wanted))) + chromeH;
        var work = DisplayArea.GetFromWindowId(app.Id, DisplayAreaFallback.Primary).WorkArea;
        height = Math.Min(height, work.Height - DpiSetup.Px(24));   // keep within the work area (above the taskbar) — if it overflows, scroll inside the window
        if (Below(anchorX, bandTop) is { } main)
        {
            height = Math.Min(height, PopupSpot.RoomBelow(bandTop, main.Work, DpiSetup.Px(24)));   // an auto-hide taskbar isn't taken off the work area
        }

        return new Windows.Graphics.SizeInt32(DpiSetup.Px((int)width) + chromeW, height);
    }

    /// <summary>
    /// Tallest a popup above the search box may be, in DIP: from the top of the screen down to the taskbar, less a margin — long
    /// prompts grow up to this instead of stopping at a fixed number of lines (user 10-01: a long prompt was cut off). One that opens
    /// below the box may reach down to the bottom of the work area.
    /// </summary>
    public static double MaxHeightAbove(int anchorX, int bandTop)
    {
        if (Below(anchorX, bandTop) is { } main)
        {
            return Math.Max(120, PopupSpot.RoomBelow(bandTop, main.Work, DpiSetup.Px(12) + DpiSetup.Px(24)) / DpiSetup.Scale);
        }

        var area = DisplayArea.GetFromPoint(new Windows.Graphics.PointInt32(anchorX, bandTop - 1), DisplayAreaFallback.Primary);
        var px = bandTop - area.OuterBounds.Y - DpiSetup.Px(12) - DpiSetup.Px(24);
        return Math.Max(120, px / DpiSetup.Scale);
    }

    /// <summary>Where a window of <paramref name="size"/> goes above the search box (below it at a taskbar at the top): centred on
    /// <paramref name="anchorX"/> (the pill's centre), without going off-screen.</summary>
    private static Windows.Graphics.PointInt32 AbovePosition(Windows.Graphics.SizeInt32 size, int anchorX, int bandTop)
    {
        if (Below(anchorX, bandTop) is { } main)
        {
            var at = PopupSpot.Below(size.Width, size.Height, anchorX, bandTop, main.Screen, main.Work, gap: DpiSetup.Px(12), side: DpiSetup.Px(8));
            return new Windows.Graphics.PointInt32(at.X, at.Y);
        }

        var area = DisplayArea.GetFromPoint(new Windows.Graphics.PointInt32(anchorX, bandTop - 1), DisplayAreaFallback.Primary);
        var right = area.OuterBounds.X + area.OuterBounds.Width;
        var x = Math.Max(area.OuterBounds.X + DpiSetup.Px(8), Math.Min(anchorX - (size.Width / 2), right - size.Width - DpiSetup.Px(8)));
        var y = Math.Max(area.OuterBounds.Y, bandTop - size.Height - DpiSetup.Px(12));
        return new Windows.Graphics.PointInt32(x, y);
    }
}
