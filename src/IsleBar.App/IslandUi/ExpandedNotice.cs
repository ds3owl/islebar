using System.Linq;
using System.Numerics;
using IsleBar.App.Interop;
using IsleBar.App.Options;
using IsleBar.Core.Ui;
using Microsoft.UI;
using Microsoft.UI.Composition;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.UI;
using static IsleBar.App.Interop.NativeMethods;

namespace IsleBar.App.IslandUi;

/// <summary>
/// The island's expanded presentation for messages (Windows notifications, KakaoTalk): a card that grows out of the pill,
/// shows the sender, message and the app's own icon, then shrinks back into the pill. A tap opens the app.
/// <para>
/// One card at a time: a newer message takes the card's place. The cards no longer stack up as a deck with the earlier ones
/// peeking out behind (user 12-06: the recent-notices list already shows them all spread out, so the deck isn't needed).
/// </para>
/// Never takes focus.
/// </summary>
internal sealed class ExpandedNotice : Window
{
    /// <summary>Closes the card (a hidden window kept the app from ending by itself — review 10-03).</summary>
    public void CloseAll()
    {
        _stayTimer?.Stop();
        _open = false;
        _closed = true;   // a present still queued for a burst must not show the closed window
        _dismissing++;   // a fade still running must not call Hide on the closed window
        UnhookOutsideClick();   // its system-wide mouse hook otherwise stayed until the process ended
        Close();
    }

    private const uint WS_EX_NOACTIVATE = 0x08000000;
    private const int CardWidthDip = 380;
    private const int Radius = 12;
    private static readonly TimeSpan Stay = TimeSpan.FromSeconds(6);

    private readonly Canvas _root;
    private readonly IntPtr _card;          // this window's handle, for the hook thread
    private readonly Microsoft.UI.Dispatching.DispatcherQueue _ui = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
    private Message? _current;              // the message on the card (the newest one fed)
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _stayTimer;
    private Windows.Graphics.RectInt32 _cardRect;
    private Windows.Graphics.RectInt32 _pill;
    private FrameworkElement? _frontIcon;   // the card's icon slot, for the flow-into-place animation on open
    private bool _open;
    /// <summary>The running outside-click hook thread; it owns its hook handle and delegate.</summary>
    private HookThread? _hook;

    private sealed class HookThread
    {
        public uint Id;
        public readonly ManualResetEventSlim Ready = new();
    }

    public ExpandedNotice()
    {
        PopupPlacement.MakeToolPopup(this);
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.SetBorderAndTitleBar(false, false);
        }

        _root = new Canvas();
        Content = _root;

        // The window is clipped to the card shape with SetWindowRgn (in ApplyRegion), so the desktop shows around/between the
        // cards — a true transparent WinUI window (DwmExtendFrameIntoClientArea) only rendered an opaque white box here (user 09-30).
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        var ex = Unsigned32(GetWindowLong(hwnd, GWL_EXSTYLE));
        SetWindowLong(hwnd, GWL_EXSTYLE, Signed32(ex | WS_EX_NOACTIVATE));
        _card = hwnd;
        AppWindow.Move(new Windows.Graphics.PointInt32(-32000, -32000));
    }

    /// <summary>One message on the card. <see cref="Open"/> is what to launch when tapped; <see cref="AppId"/> is the AUMID for the app's real icon.</summary>
    private readonly record struct Message(string Glyph, string Title, string? Body, string? App, string? Open, string? AppId);

    /// <summary>Show a message growing out of <paramref name="pill"/> (screen pixels); a newer one takes the open card's place, and it shrinks back by itself.</summary>
    public void Show(Windows.Graphics.RectInt32 pill, string glyph, string title, string? message, string? source, string? open, string? appId)
    {
        _pill = pill;
        _current = new Message(glyph, title, message, source, open, appId);
        _dismissing++;   // a fade-out under way must not hide this new message when it finishes
        _stayTimer?.Stop();

        // Present once per burst, not once per message: the bar feeds several messages in one callback, and presenting each
        // one moved, resized and reshaped the windows several times in a row at different heights, and turned the second
        // message's grow-out into a bump (review 11-03). Low priority runs after the rest of this callback has fed its messages.
        if (_presentQueued)
        {
            return;
        }

        _presentQueued = true;
        if (!_ui.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, PresentQueued))
        {
            PresentQueued();   // the queue is shutting down; show it now rather than drop it
        }
    }

    /// <summary>A present is queued for the messages fed since the last one.</summary>
    private bool _presentQueued;

    /// <summary>Set by <see cref="CloseAll"/>: a present still queued must not touch the closed windows.</summary>
    private bool _closed;

    /// <summary>Builds and presents the card once for the newest message <see cref="Show"/> took since the last present.</summary>
    private void PresentQueued()
    {
        _presentQueued = false;
        if (_closed || _current is not { } message)
        {
            return;
        }

        try
        {
            _dismissing++;   // a click-away that started a fade between Show and now must not hide the card this brings back
            _stayTimer?.Stop();
            Present(BuildCard(message), firstGrow: !_open);
            ArmDismiss(Stay);
            _open = true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // runs on its own dispatcher turn, outside the bar's guard around Show: a card that fails must not take the app down
            AppLog.Write($"expanded notice: {ex.Message}");
        }
    }

    /// <summary>
    /// Places the card window just above the pill (below it at a taskbar at the top of the screen) and springs it in. It is a single
    /// DWM-rounded window, so its corners are anti-aliased with no white fringe.
    /// </summary>
    private void Present(int frontHeightDip, bool firstGrow)
    {
        var w = DpiSetup.Px(CardWidthDip);
        var h = DpiSetup.Px(frontHeightDip);
        // Within the screen: with search as an icon the pill can sit at the very left, and the card's icon and first letters
        // were cut off (review 12-25)
        var screen = DisplayArea.GetFromPoint(new Windows.Graphics.PointInt32(_pill.X + (_pill.Width / 2), _pill.Y - 1), DisplayAreaFallback.Primary).OuterBounds;
        var left = screen.X + DpiSetup.Px(8);
        var next = new Windows.Graphics.RectInt32(
            Math.Max(left, Math.Min(_pill.X + ((_pill.Width - w) / 2), screen.X + screen.Width - w - DpiSetup.Px(8))),
            _pill.Y - h - DpiSetup.Px(10),
            w,
            h);
        var below = PopupPlacement.Below(_pill.X + (_pill.Width / 2), _pill.Y + _pill.Height);
        if (below is { } main)
        {
            (next.X, next.Y) = PopupSpot.Below(w, h, _pill.X + (_pill.Width / 2), _pill.Y + _pill.Height, main.Screen, main.Work,
                gap: DpiSetup.Px(10), side: DpiSetup.Px(8));
        }

        var grows = below is null ? 1 : -1;   // up out of the pill, or down out of it
        var covered = CoverResize(next, below is not null);
        // Under the picture the first frames aren't seen, so the motion starts once it has gone (or it would play unseen)
        var delay = covered ? GhostTime : TimeSpan.Zero;
        _cardRect = next;
        PopupPlacement.Place(AppWindow, _cardRect);
        ApplyRegion();
        _root.Width = CardWidthDip;
        _root.Height = frontHeightDip;
        _root.UpdateLayout();

        var visual = ElementCompositionPreview.GetElementVisual(_root);
        visual.CenterPoint = new Vector3(CardWidthDip / 2f, below is null ? frontHeightDip : 0, 0);   // scale from the bottom, where the pill is (or the top)
        if (firstGrow)
        {
            visual.Opacity = 0;
            visual.Scale = new Vector3(0.86f, 0.86f, 1);
            visual.Offset = new Vector3(0, 16 * grows, 0);
            PopupPlacement.ShowInPlace(AppWindow, () => _cardRect);
            SpringVector(visual, "Scale", Vector3.One, delay);
            SpringVector(visual, "Offset", Vector3.Zero, delay);
            FadeTo(visual, 1f, 0.14, delay);

            // Matched-geometry feel (research #3): the icon starts small and low — as if it's the little icon from the pill —
            // and springs up into its slot a beat after the card opens, so it reads as the same icon flowing from the bar into the card.
            if (_frontIcon is { } icon)
            {
                var iv = ElementCompositionPreview.GetElementVisual(icon);
                iv.CenterPoint = new Vector3((float)(icon.ActualWidth <= 0 ? 13 : icon.ActualWidth / 2), (float)(icon.ActualHeight <= 0 ? 13 : icon.ActualHeight / 2), 0);
                iv.Scale = new Vector3(0.45f, 0.45f, 1);
                iv.Offset = new Vector3(0, 26 * grows, 0);
                DelayedSpring(iv, "Scale", Vector3.One, delay);
                DelayedSpring(iv, "Offset", Vector3.Zero, delay);
            }
        }
        else
        {
            visual.Opacity = 1;
            visual.Offset = Vector3.Zero;
            visual.Scale = new Vector3(0.97f, 0.97f, 1);
            SpringVector(visual, "Scale", Vector3.One, delay);
        }

        RaiseCard();
        ScreenGhost.Notice.Raise();   // raising the card put it over the picture; the picture stays on top until it goes
        HookOutsideClick();   // the card is non-activating, so a global mouse hook (not WinUI pointer events) handles taps on it and clicks away
    }

    /// <summary>About how long <see cref="ScreenGhost.Popup"/> stays up (6 frames at 60 Hz); motion under it starts this late.</summary>
    private static readonly TimeSpan GhostTime = TimeSpan.FromMilliseconds(100);

    /// <summary>
    /// Before the card on screen is moved or resized to <paramref name="next"/>, lays a picture of the screen over the old and new
    /// places: resized while on screen, the window reached its new size a frame or more before XAML had drawn it there, a white
    /// or empty strip when a second message of another height came in (review 11-03). Returns whether it covered anything.
    /// </summary>
    /// <param name="below">The card is below the pill.</param>
    private bool CoverResize(Windows.Graphics.RectInt32 next, bool below)
    {
        var app = AppWindow;
        if (!app.IsVisible || app.Position.X <= -30000)
        {
            return false;   // not on screen: nothing seen to cover (the first grow starts hidden)
        }

        if (app.Position.X == next.X && app.Position.Y == next.Y && app.Size.Width == next.Width && app.Size.Height == next.Height)
        {
            return false;   // same place and size: the new content is drawn in place
        }

        var topNow = app.Position.Y;
        var topNext = next.Y;
        var shadow = DpiSetup.Px(16);   // the system shadow around the windows moves with them; the bottom edge stays put above the pill
        ScreenGhost.Notice.Cover(
            Math.Min(app.Position.X, next.X) - shadow,
            Math.Min(topNow, topNext) - (below ? 0 : shadow),   // below the pill it is the top edge that stays put
            Math.Max(app.Position.X + app.Size.Width, next.X + next.Width) + shadow,
            Math.Max(app.Position.Y + app.Size.Height, next.Y + next.Height) + (below ? shadow : 0));
        return true;
    }

    /// <summary>Raises the card to the top of the topmost band, over the bar.</summary>
    private void RaiseCard()
    {
        var card = WinRT.Interop.WindowNative.GetWindowHandle(this);
        SetWindowPos(card, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
    }

    /// <summary>Lays out the card for <paramref name="message"/> and returns its height (DIP).</summary>
    private int BuildCard(Message message)
    {
        var dark = IsDark;
        _root.Children.Clear();

        var content = MessageRow(message, dark);
        content.Width = CardWidthDip;
        content.Measure(new Windows.Foundation.Size(CardWidthDip, double.PositiveInfinity));
        var frontH = (int)Math.Ceiling(content.DesiredSize.Height);

        var frontColor = CardColor(dark);
        _root.Background = new SolidColorBrush(frontColor);   // fills the window; DWM rounds its corners (anti-aliased)
        var front = new Border
        {
            Width = CardWidthDip,
            Height = frontH,
            CornerRadius = new CornerRadius(Radius),
            Background = new SolidColorBrush(frontColor),
            Child = content,
        };
        Canvas.SetLeft(front, 0);
        Canvas.SetTop(front, 0);
        _root.Children.Add(front);
        _frontIcon = content.Tag as FrameworkElement;
        return frontH;
    }

    /// <summary>One message's content: the app's real icon (glyph until it loads), sender, message, app name.</summary>
    private static Grid MessageRow(Message m, bool dark)
    {
        var grid = new Grid
        {
            Padding = new Thickness(16, 14, 16, 14),
            RequestedTheme = dark ? ElementTheme.Dark : ElementTheme.Light,
        };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var iconSlot = new Grid { Width = 26, Height = 26, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 12, 0) };
        var glyph = new FontIcon
        {
            FontFamily = new FontFamily("Segoe Fluent Icons"),
            FontSize = 22,
            Glyph = string.IsNullOrEmpty(m.Glyph) ? "" : m.Glyph,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var image = new Image { Width = 26, Height = 26, Visibility = Visibility.Collapsed };
        iconSlot.Children.Add(glyph);
        iconSlot.Children.Add(image);
        grid.Children.Add(iconSlot);

        AppIcon.Resolve(m.AppId, source =>
        {
            image.Source = source;
            image.Visibility = Visibility.Visible;
            glyph.Visibility = Visibility.Collapsed;
            var iconVisual = ElementCompositionPreview.GetElementVisual(image);
            iconVisual.Opacity = 0;
            FadeTo(iconVisual, 1f, 0.18);
        });

        var text = new StackPanel();
        text.Children.Add(new TextBlock
        {
            Text = m.Title,
            FontSize = 15,
            FontWeight = Microsoft.UI.Text.FontWeights.Medium,
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        if (!string.IsNullOrWhiteSpace(m.Body))
        {
            text.Children.Add(new TextBlock
            {
                Text = m.Body,
                FontSize = 14,
                TextWrapping = TextWrapping.Wrap,
                MaxLines = 4,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 2, 0, 0),
            });
        }

        if (!string.IsNullOrWhiteSpace(m.App))
        {
            text.Children.Add(new TextBlock { Text = m.App, FontSize = 12, Opacity = 0.55, Margin = new Thickness(0, 6, 0, 0) });
        }

        Grid.SetColumn(text, 1);
        grid.Children.Add(text);
        grid.Tag = iconSlot;   // so the deck can animate the icon flowing into place when the card grows (matched-geometry feel, research #3)
        return grid;
    }

    /// <summary>Restart the auto-dismiss countdown.</summary>
    private void ArmDismiss(TimeSpan stay)
    {
        _stayTimer?.Stop();
        _stayTimer = _ui.CreateTimer();
        _stayTimer.Interval = stay;
        _stayTimer.IsRepeating = false;
        _stayTimer.Tick += (_, _) => Dismiss();
        _stayTimer.Start();
    }

    /// <summary>Scale down and fade out, then hide the card.</summary>
    private void Dismiss()
    {
        var generation = ++_dismissing;
        _open = false;   // a message arriving during the fade re-grows the card instead of joining one about to hide (review 10-03)
        var visual = ElementCompositionPreview.GetElementVisual(_root);
        var batch = visual.Compositor.CreateScopedBatch(CompositionBatchTypes.Animation);
        FadeTo(visual, 0f, 0.16);
        var scale = visual.Compositor.CreateVector3KeyFrameAnimation();
        scale.InsertKeyFrame(1f, new Vector3(0.92f, 0.92f, 1));
        scale.Duration = TimeSpan.FromSeconds(0.16);
        visual.StartAnimation("Scale", scale);
        batch.End();
        batch.Completed += (_, _) =>
        {
            if (generation == _dismissing)
            {
                Hide();
            }
        };
    }

    /// <summary>Bumped by every dismiss and every new message: a fade-out only hides the card if nothing came in meanwhile.</summary>
    private int _dismissing;

    private void LaunchAndDismiss(string open)
    {
        try
        {
            if (open == SystemWatch.Updater.Command)
            {
                SystemWatch.Updater.Start();   // the "update available" card installs it (10-01)
            }
            else if (open == Interop.HookConnector.Command)
            {
                Task.Run(() => Interop.HookConnector.Set(true));   // the Store build's "connect Claude Code / Codex" card
            }
            else if (open == SystemWatch.ToastWatcher.OpenNotificationCentre)
            {
                // a notice whose app can't be opened: Windows' notification centre, where it still is (Win+N — the
                // "ms-actioncenter:" link did nothing on Windows 11, so tapping these cards did nothing — review 10-03)
                Interop.NativeMethods.keybd_event(Interop.NativeMethods.VK_LWIN, 0, 0, IntPtr.Zero);
                Interop.NativeMethods.keybd_event((byte)'N', 0, 0, IntPtr.Zero);
                Interop.NativeMethods.keybd_event((byte)'N', 0, Interop.NativeMethods.KEYEVENTF_KEYUP, IntPtr.Zero);
                Interop.NativeMethods.keybd_event(Interop.NativeMethods.VK_LWIN, 0, Interop.NativeMethods.KEYEVENTF_KEYUP, IntPtr.Zero);
            }
            else
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(open) { UseShellExecute = true });
            }
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
        }

        _stayTimer?.Stop();
        Hide();
    }

    private void Hide()
    {
        UnhookOutsideClick();
        AppWindow.Hide();
        _open = false;
        _current = null;   // the next message grows a card of its own; the recent-notices list keeps the ones that went by
    }

    // ---- close when the user clicks anywhere outside the card (the card never takes focus, so a global mouse hook is the way) ----
    // The hook runs on its OWN thread with its own message loop, not the UI thread: a low-level mouse hook is called for every
    // mouse event, and on the UI thread (busy rendering the list) that made the whole cursor lag (user 09-30: "the list lags").

    private void HookOutsideClick()
    {
        if (_hook is not null)
        {
            return;
        }

        var owner = new HookThread();
        var thread = new Thread(() =>
        {
            owner.Id = GetCurrentThreadId();
            HookProc proc = MouseProc;   // local and kept alive below: the delegate must outlive the hook
            var handle = SetWindowsHookEx(WH_MOUSE_LL, proc, GetModuleHandle(null), 0);
            owner.Ready.Set();
            while (GetMessage(out var msg, IntPtr.Zero, 0, 0) > 0)
            {
                TranslateMessage(ref msg);
                DispatchMessage(ref msg);
            }

            if (handle != IntPtr.Zero)
            {
                UnhookWindowsHookEx(handle);
            }

            GC.KeepAlive(proc);
        })
        { IsBackground = true, Name = "IsleBar outside-click" };
        _hook = owner;
        thread.Start();
    }

    private void UnhookOutsideClick()
    {
        if (_hook is not { } owner)
        {
            return;
        }

        _hook = null;
        owner.Ready.Wait(TimeSpan.FromSeconds(1));   // its thread id is known once the hook is in (posting before that left the thread running)
        PostThreadMessage(owner.Id, WM_QUIT, IntPtr.Zero, IntPtr.Zero);   // ends the hook thread's message loop → it unhooks
    }

    private IntPtr MouseProc(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code >= 0 && (wParam == WM_LBUTTONDOWN || wParam == WM_RBUTTONDOWN))
        {
            var pt = System.Runtime.InteropServices.Marshal.PtrToStructure<POINT>(lParam);   // MSLLHOOKSTRUCT starts with the screen POINT
            var r = _cardRect;
            // On the card itself, not on a window over it: a click on the Start menu there opened the message's app too (review 12-25)
            var inside = pt.X >= r.X && pt.X < r.X + r.Width && pt.Y >= r.Y && pt.Y < r.Y + r.Height
                         && WindowFromPoint(new NativeMethods.POINT { X = pt.X, Y = pt.Y }) is var hit && (hit == _card || IsChild(_card, hit));
            var left = wParam == WM_LBUTTONDOWN;
            // A global hook handles the clicks because the card is a non-activating window — WinUI never routes its own pointer
            // events, so a tap on the card itself does nothing (user 10-01). Inside → open the app; outside → dismiss.
            if (_open)
            {
                _ui.TryEnqueue(() =>
                {
                    if (!_open)
                    {
                        return;
                    }

                    if (!inside)
                    {
                        Dismiss();   // click away closes the card; the click still reaches whatever is underneath
                    }
                    else if (left && _current?.Open is { } link && !string.IsNullOrWhiteSpace(link))
                    {
                        LaunchAndDismiss(link);   // tap the message → open its app
                    }
                });
            }
        }

        return CallNextHookEx(IntPtr.Zero, code, wParam, lParam);   // the hook handle argument is ignored
    }

    private const int WH_MOUSE_LL = 14;
    private const uint WM_QUIT = 0x0012;
    private static readonly IntPtr WM_LBUTTONDOWN = 0x0201;
    private static readonly IntPtr WM_RBUTTONDOWN = 0x0204;

    private delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct MSG
    {
        public IntPtr Hwnd;
        public uint Message;
        public IntPtr WParam;
        public IntPtr LParam;
        public uint Time;
        public POINT Point;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookExW(int idHook, HookProc lpfn, IntPtr hMod, uint dwThreadId);

    private static IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint dwThreadId) => SetWindowsHookExW(idHook, lpfn, hMod, dwThreadId);

    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hhk, int code, IntPtr wParam, IntPtr lParam);

    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string? name);

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern int GetMessage(out MSG msg, IntPtr hwnd, uint min, uint max);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool TranslateMessage(ref MSG msg);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr DispatchMessage(ref MSG msg);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool PostThreadMessage(uint threadId, uint msg, IntPtr wParam, IntPtr lParam);

    /// <summary>
    /// Shapes the window: a plain rounded rectangle the system rounds (anti-aliased) with a hairline border colour, so no
    /// window background leaks as a white edge.
    /// </summary>
    private void ApplyRegion()
    {
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        var dark = IsDark;
        SetWindowRgn(hwnd, IntPtr.Zero, redraw: true);
        var round = DWMWCP_ROUND;
        DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int));
        var border = dark ? 0x00505055u : 0x00D8D8DEu;
        DwmSetWindowAttributeUInt(hwnd, DWMWA_BORDER_COLOR, ref border, sizeof(uint));
    }

    private static bool IsDark => Application.Current.RequestedTheme == ApplicationTheme.Dark;

    private static Color CardColor(bool dark) => dark ? Color.FromArgb(255, 44, 44, 48) : Color.FromArgb(255, 255, 255, 255);

    /// <param name="delay">Held at its start value this long first (while a picture of the screen covers the card).</param>
    private static void SpringVector(Visual visual, string property, Vector3 to, TimeSpan delay = default)
    {
        var spring = visual.Compositor.CreateSpringVector3Animation();
        spring.FinalValue = to;
        spring.DampingRatio = 0.8f;   // research (MS Composition Scale/Size rec): damping ~0.8, less wobble than 0.72 = a crisper open
        spring.Period = TimeSpan.FromMilliseconds(48);
        if (delay > TimeSpan.Zero)
        {
            spring.DelayTime = delay;
            spring.DelayBehavior = Microsoft.UI.Composition.AnimationDelayBehavior.SetInitialValueBeforeDelay;
        }

        visual.StartAnimation(property, spring);
    }

    /// <summary>A slightly livelier spring that starts a beat late, so the icon visibly flows into place after the card has opened.</summary>
    private static void DelayedSpring(Visual visual, string property, Vector3 to, TimeSpan extraDelay = default)
    {
        var spring = visual.Compositor.CreateSpringVector3Animation();
        spring.FinalValue = to;
        spring.DampingRatio = 0.7f;
        spring.Period = TimeSpan.FromMilliseconds(58);
        spring.DelayTime = TimeSpan.FromMilliseconds(70) + extraDelay;
        spring.DelayBehavior = Microsoft.UI.Composition.AnimationDelayBehavior.SetInitialValueBeforeDelay;
        visual.StartAnimation(property, spring);
    }

    private static void FadeTo(Visual visual, float to, double seconds, TimeSpan delay = default)
    {
        var fade = visual.Compositor.CreateScalarKeyFrameAnimation();
        fade.InsertKeyFrame(1f, to);
        fade.Duration = TimeSpan.FromSeconds(seconds);
        if (delay > TimeSpan.Zero)
        {
            fade.DelayTime = delay;
            fade.DelayBehavior = Microsoft.UI.Composition.AnimationDelayBehavior.SetInitialValueBeforeDelay;
        }

        visual.StartAnimation("Opacity", fade);
    }
}
