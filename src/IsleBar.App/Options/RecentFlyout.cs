using IsleBar.Core.Localization;
using IsleBar.Core.SystemWatch;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace IsleBar.App.Options;

/// <summary>
/// The recent-notices list above the search box (issue #5): the last few notices, newest first, and a Clear button that
/// forgets them. Opened from the right-click menu (mouse or keyboard) it takes focus: Esc or clicking elsewhere closes it.
/// Opened by resting the mouse on the pill it does not take focus and closes when the mouse leaves (the bar watches that);
/// a click inside makes it a normal focused list.
/// </summary>
internal sealed class RecentFlyout : Window
{
    private const int WidthDip = 320;

    private readonly RecentNotices _recent;
    private readonly LanguageStrings _text;
    private readonly StackPanel _panel;
    private readonly StackPanel _rows = new() { Spacing = 8 };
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
        };
        _panel.Children.Add(new TextBlock { Text = text.RecentNotices, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        _panel.Children.Add(_rows);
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
