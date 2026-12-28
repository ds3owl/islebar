using IsleBar.Core.Localization;
using IsleBar.Core.SystemWatch;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace IsleBar.App.Options;

/// <summary>
/// The recent-notices list above the search box (issue #5): every notice since the bar started, newest first, scrolling when
/// there are more than fit (user 12-06: with a scroll the count doesn't matter), and a Clear button that forgets them. Opened from the right-click menu (mouse or keyboard) it takes focus: Esc or clicking elsewhere closes it.
/// Opened by resting the mouse on the pill it does not take focus and closes when the mouse leaves (the bar watches that);
/// a click inside makes it a normal focused list.
/// </summary>
internal sealed class RecentFlyout : Window
{
    private const int WidthDip = 320;
    private const int ScrollLaneDip = 16;       // the right padding, same as the left: the bar runs down its middle
    private const int ThumbWidthDip = 4;        // at rest: a slim bar that stays out of the way (user 12-07: "thinner")
    private const int ThumbHoverWidthDip = 6;   // a little wider under the mouse or while dragged, so it is easy to grab
    private const int ThumbMinHeightDip = 28;
    private const int MaxRowsHeightDip = 440;   // the rows scroll past this (and never past the screen top)

    private readonly RecentNotices _recent;
    private readonly LanguageStrings _text;
    private readonly StackPanel _panel;
    private readonly StackPanel _rows = new() { Spacing = 8 };
    private readonly ScrollViewer _scroller;
    private readonly Border _thumb;
    private bool _thumbHover;
    private double? _dragFromY;      // where a drag on the scroll bar started (pointer Y), and the offset then
    private double _dragFromOffset;
    private readonly Button _clear;
    private readonly ContentControl _root;   // takes the focus when Clear can't (empty list): Esc then still closes it
    private int _anchorX;
    private int _bandTop;
    private int _shownVersion = -1;
    private bool _activated;
    private bool _closing;

    public RecentFlyout(RecentNotices recent, LanguageStrings text, bool hover)
    {
        _recent = recent;
        _text = text;
        HoverMode = hover;
        Title = text.RecentNotices;
        SystemBackdrop = new DesktopAcrylicBackdrop();

        _panel = new StackPanel { Padding = new Thickness(16, 14, 16, 12), Spacing = 10 };
        _root = new ContentControl
        {
            Content = _panel,
            IsTabStop = true,
            UseSystemFocusVisuals = false,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
            // The window takes the width its content asks for when that is more than its own (PopupPlacement.ContentSize), and a
            // row asks for its whole text on one line: one long notification made the list about 890 DIP wide (on-screen check
            // 12-27). Held to its width, the rows cut the text off with "…", as they were written to.
            MaxWidth = WidthDip,
        };
        _panel.Children.Add(new TextBlock { Text = text.RecentNotices, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        // Our own scroll bar: the system one was drawn over the times and shrank to a hairline when the mouse wasn't on it
        // (user 12-07: "overlaps the text", "too thin"). It is a slim rounded bar in its own lane, shown only when the list
        // is longer than fits; the wheel, touch and dragging in the lane scroll the list. Where it sits was tuned by eye
        // (user 12-07): the text ends 16 DIP in, as on the left, and the bar runs down the middle of that right padding —
        // as much room on its one side as on the other (off centre it looked lopsided or pushed out; a wider strip left
        // too much room on the right). It widens about its middle, and the text never moves when it comes or goes.
        _scroller = new ScrollViewer
        {
            Content = _rows,
            MaxHeight = MaxRowsHeightDip,
            VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,   // still scrolls; the bar below is drawn instead
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollMode = ScrollMode.Enabled,
            IsTabStop = false,
        };
        _thumb = new Border
        {
            Width = ThumbWidthDip,
            CornerRadius = new CornerRadius(ThumbWidthDip / 2.0),
            HorizontalAlignment = HorizontalAlignment.Center,   // centred in its strip, and widens evenly under the mouse
            VerticalAlignment = VerticalAlignment.Top,
            Visibility = Visibility.Collapsed,
        };
        var lane = new Grid { Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent) };   // hit-testable for dragging
        lane.Children.Add(_thumb);
        var scrollArea = new Grid { Margin = new Thickness(0, 0, -ScrollLaneDip, 0) };   // reaches through the right padding to the edge
        scrollArea.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        scrollArea.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(ScrollLaneDip) });
        scrollArea.Children.Add(_scroller);
        Grid.SetColumn(lane, 1);
        scrollArea.Children.Add(lane);
        _panel.Children.Add(scrollArea);
        _scroller.ViewChanged += (_, _) => UpdateThumb();
        _scroller.SizeChanged += (_, _) => UpdateThumb();
        _rows.SizeChanged += (_, _) => UpdateThumb();
        lane.PointerEntered += (_, _) => { _thumbHover = true; PaintThumb(); };
        lane.PointerExited += (_, _) => { _thumbHover = false; PaintThumb(); };
        lane.PointerPressed += (_, e) =>
        {
            _dragFromY = e.GetCurrentPoint(lane).Position.Y;
            _dragFromOffset = _scroller.VerticalOffset;
            lane.CapturePointer(e.Pointer);
            PaintThumb();
            e.Handled = true;
        };
        lane.PointerMoved += (_, e) =>
        {
            if (_dragFromY is not { } from)
            {
                return;
            }

            var room = _scroller.ViewportHeight - _thumb.Height;   // how far the bar can travel
            if (room > 0)
            {
                var dy = e.GetCurrentPoint(lane).Position.Y - from;
                _scroller.ChangeView(null, _dragFromOffset + (dy / room * _scroller.ScrollableHeight), null, true);
            }
        };
        void EndDrag(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e)
        {
            _dragFromY = null;
            lane.ReleasePointerCaptures();
            PaintThumb();
        }

        lane.PointerReleased += EndDrag;
        lane.PointerCaptureLost += EndDrag;
        _clear = new Button { Content = text.ClearList, HorizontalAlignment = HorizontalAlignment.Right, Padding = new Thickness(10, 3, 10, 4) };
        _clear.Click += (_, _) =>
        {
            _recent.Clear();
            Refresh();
            _root.Focus(FocusState.Programmatic);   // Clear is now disabled and lost the focus (Esc did nothing, PC 12-02)
        };
        _panel.Children.Add(_clear);
        Fill();
        Content = _root;
        PopupPlacement.KeepKeyboardInside(_root, () => _closing);

        _root.KeyDown += (_, e) =>
        {
            if (e.Key == Windows.System.VirtualKey.Escape)
            {
                CloseQuietly();
            }
        };
        Activated += (_, e) =>
        {
            if (e.WindowActivationState == WindowActivationState.Deactivated)
            {
                if (_activated)
                {
                    CloseQuietly();   // clicked elsewhere
                }
            }
            else
            {
                _activated = true;
                HoverMode = false;    // clicked into a hover list: now it stays until clicked away, like the menu-opened one
            }
        };
        Closed += (_, _) => _closing = true;
        PopupPlacement.MakeToolPopup(this);
    }

    /// <summary>Opened by hovering and not clicked into yet: the bar closes it when the mouse leaves the pill and the list.</summary>
    public bool HoverMode { get; private set; }

    /// <summary>Shows it above the search box — focused when opened from the menu, without focus when opened by hovering.</summary>
    public void ShowAbove(int anchorX, int bandTop)
    {
        _anchorX = anchorX;
        _bandTop = bandTop;
        // the title and the Clear button take about 90 DIP; the rows get the rest of the height above the bar
        _scroller.MaxHeight = Math.Max(120, Math.Min(MaxRowsHeightDip, PopupPlacement.MaxHeightAbove(anchorX, bandTop) - 90));
        if (HoverMode)
        {
            PopupPlacement.ShowDrawnAbove(this, _root, WidthDip, anchorX, bandTop);
        }
        else
        {
            PopupPlacement.ShowSized(this, _root, WidthDip, anchorX, bandTop,
                () => (_clear.IsEnabled ? (Control)_clear : _root).Focus(FocusState.Programmatic));
        }
    }

    /// <summary>Redraws if the remembered notices changed (a new notice while it is open, or Clear).</summary>
    public void Refresh()
    {
        if (_closing || _shownVersion == _recent.Version)
        {
            return;
        }

        Fill();
        PopupPlacement.SizeAndPlaceAbove(this, _root, WidthDip, _anchorX, _bandTop);
    }

    public void CloseQuietly()
    {
        if (_closing)
        {
            return;
        }

        _closing = true;
        PopupPlacement.CloseCleanly(this);
    }

    private void Fill()
    {
        _shownVersion = _recent.Version;
        _rows.Children.Clear();
        var items = _recent.Items;
        _clear.IsEnabled = items.Count > 0;
        if (items.Count == 0)
        {
            _rows.Children.Add(new TextBlock { Text = _text.RecentEmpty, Opacity = 0.6 });
            return;
        }

        foreach (var item in items)
        {
            _rows.Children.Add(Row(item));
        }
    }

    /// <summary>Sizes and places the scroll bar for what is in view; hidden when everything fits.</summary>
    private void UpdateThumb()
    {
        var viewport = _scroller.ViewportHeight;
        var extent = _scroller.ExtentHeight;
        if (viewport <= 0 || extent <= viewport + 0.5)
        {
            _thumb.Visibility = Visibility.Collapsed;
            return;
        }

        var height = Math.Max(ThumbMinHeightDip, viewport * viewport / extent);
        _thumb.Height = height;
        _thumb.Margin = new Thickness(0, (viewport - height) * (_scroller.VerticalOffset / _scroller.ScrollableHeight), 0, 0);
        _thumb.Visibility = Visibility.Visible;
        PaintThumb();
    }

    /// <summary>A soft grey that reads on the light and the dark backdrop; wider and darker while the mouse is on it or it is dragged.</summary>
    private void PaintThumb()
    {
        var active = _thumbHover || _dragFromY is not null;
        var width = active ? ThumbHoverWidthDip : ThumbWidthDip;
        _thumb.Width = width;
        _thumb.CornerRadius = new CornerRadius(width / 2.0);
        _thumb.Background = new SolidColorBrush(Windows.UI.Color.FromArgb((byte)(active ? 0xA0 : 0x5C), 0x8A, 0x8A, 0x8E));
    }

    /// <summary>Icon · title (and the dim second line) · time it came.</summary>
    private static FrameworkElement Row(RecentNotices.Item item)
    {
        var row = new Grid { ColumnSpacing = 10 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        row.Children.Add(new FontIcon
        {
            Glyph = string.IsNullOrEmpty(item.Glyph) ? "\uEA8F" : item.Glyph,   // a message from an app has no glyph: bell (Ringer)
            FontSize = 14,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 3, 0, 0),
        });

        var texts = new StackPanel();
        texts.Children.Add(new TextBlock { Text = item.Title, TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap });
        if (!string.IsNullOrWhiteSpace(item.Msg))
        {
            texts.Children.Add(new TextBlock
            {
                Text = item.Msg,
                FontSize = 12,
                Opacity = 0.65,
                TextTrimming = TextTrimming.CharacterEllipsis,
                TextWrapping = TextWrapping.NoWrap,
            });
        }

        Grid.SetColumn(texts, 1);
        row.Children.Add(texts);

        var time = new TextBlock
        {
            Text = item.At.ToLocalTime().ToString("t", System.Globalization.CultureInfo.CurrentCulture),
            FontSize = 12,
            Opacity = 0.55,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 2, 0, 0),
        };
        Grid.SetColumn(time, 2);
        row.Children.Add(time);
        return row;
    }
}
