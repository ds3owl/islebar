using IsleBar.App.Interop;
using IsleBar.App.Options;
using IsleBar.Core.Search;
using IsleBar.Core.Ui;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace IsleBar.App.Search;

/// <summary>
/// File search results list. Pops up right above the search box (same position and look as the Python version's <c>show_results</c>).
/// <b>Does not take focus</b> (NOACTIVATE) — typing must continue in the input box while the list is shown.
/// Selection (↑↓) and open (Enter) keys are received by the input box and forwarded to this window.
/// </summary>
internal sealed class ResultsWindow : Window
{
    private const int WidthDip = 480;
    private const uint WS_EX_NOACTIVATE = 0x08000000;

    private readonly StackPanel _list = new() { Padding = new Thickness(6), Spacing = 0 };
    private readonly List<Border> _rows = [];
    private IReadOnlyList<FileHit> _hits = [];
    private int _anchorX;
    private int _bandTop;
    private NativeMethods.POINT _mouseAtFill;   // where the mouse was when the list was filled
    private int _restingOn = -1;                // the row that appeared under it, until the mouse moves

    public ResultsWindow()
    {
        SystemBackdrop = new DesktopAcrylicBackdrop();
        PopupPlacement.MakeToolPopup(this);
        Content = _list;

        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        var ex = NativeMethods.Unsigned32(NativeMethods.GetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE));
        NativeMethods.SetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE, NativeMethods.Signed32(ex | WS_EX_NOACTIVATE));
    }

    /// <summary>
    /// Whether the mouse is over the list right now. A click on it still takes activation from the bar (NOACTIVATE or not), and
    /// the bar used to end typing on that — closing the list before the click arrived, so clicking a result did nothing (10-03).
    /// </summary>
    public bool UnderCursor() => PopupPlacement.UnderCursor(this);

    /// <summary>Called when a row is clicked (mouse). Argument = row index.</summary>
    public event Action<int>? RowClicked;

    /// <summary>Called when a row is pressed with another button than the left one: nothing opens.</summary>
    public event Action? OtherPress;

    public int Selected { get; private set; }

    public FileHit? SelectedHit => Selected >= 0 && Selected < _hits.Count ? _hits[Selected] : null;

    public bool HasHits => _hits.Count > 0;

    /// <summary>Shows results (or a single hint message). Starts with the first row selected.</summary>
    /// <param name="sameText">The list on screen is for the same text: the highlighted item stays selected (see <see cref="ResultChoice"/>).</param>
    public void Show(IReadOnlyList<FileHit> hits, string? note, int anchorX, int bandTop, bool sameText)
    {
        (_anchorX, _bandTop) = (anchorX, bandTop);
        _list.Children.Clear();
        _rows.Clear();
        _restingOn = -1;
        NativeMethods.GetCursorPos(out _mouseAtFill);

        for (var i = 0; i < hits.Count; i++)
        {
            _list.Children.Add(Row(hits[i], i));
        }

        if (note is not null)
        {
            _list.Children.Add(new TextBlock
            {
                Text = note,
                Opacity = 0.7,
                Margin = new Thickness(12, 10, 12, 10),
            });
        }

        _list.MaxHeight = PopupPlacement.MaxHeightAbove(_anchorX, _bandTop);   // on a low screen it would reach down over the input box
        var shown = hits.Take(DropCutOffRows()).ToList();
        var selected = ResultChoice.Selected([.. _hits.Select(IdOf)], Selected, [.. shown.Select(IdOf)], sameText);
        (_hits, Selected) = (shown, selected);
        Paint();
        _list.UpdateLayout();
        PopupPlacement.ShowDrawnAbove(this, _list, WidthDip, _anchorX, _bandTop);
    }

    public void Hide() => AppWindow.Hide();

    /// <summary>Takes the rows out of the list that would be cut off at its bottom on a low screen: ↓ must not reach what can't be seen.</summary>
    /// <returns>How many are left.</returns>
    private int DropCutOffRows()
    {
        _list.Measure(new Windows.Foundation.Size(WidthDip, double.PositiveInfinity));
        var others = _list.Children.Where(c => c is not Border).Sum(c => c.DesiredSize.Height);   // the hint under the rows
        var room = _list.MaxHeight - _list.Padding.Top - _list.Padding.Bottom - others;
        var whole = PopupSpot.WholeRows([.. _rows.Select(r => r.DesiredSize.Height)], room);
        while (_rows.Count > whole)
        {
            _list.Children.Remove(_rows[^1]);
            _rows.RemoveAt(_rows.Count - 1);
        }

        return whole;
    }

    /// <summary>Moves the selected row. False if the list is empty.</summary>
    public bool Move(int delta)
    {
        if (_hits.Count == 0)
        {
            return false;
        }

        Selected = Math.Clamp(Selected + delta, 0, _hits.Count - 1);   // a row under the resting mouse goes on waiting for it to move
        Paint();
        return true;
    }

    /// <summary>What tells this result from the others: the app's id, or the file's path.</summary>
    private static string IdOf(FileHit hit) => hit.App is { } app ? "app|" + app.Id : hit.FullPath;

    private Border Row(FileHit hit, int index)
    {
        var grid = new Grid { ColumnSpacing = 12, Padding = new Thickness(10, 7, 10, 7) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var glyph = new FontIcon
        {
            Glyph = hit.App is not null ? "" : hit.IsFolder ? "" : "",   // app / folder / document
            FontSize = 16,
            VerticalAlignment = VerticalAlignment.Center,
        };
        grid.Children.Add(glyph);
        if (hit.App is { } app)
        {
            // the app's own icon from the shell once it is read (cached per app); the glyph stays if there is none
            var icon = new Image { Width = 20, Height = 20, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
            grid.Children.Add(icon);
            AppIcon.Resolve(app.Id, source =>
            {
                icon.Source = source;
                icon.Visibility = Visibility.Visible;
                glyph.Visibility = Visibility.Collapsed;
            });
        }

        var text = new StackPanel();
        text.Children.Add(new TextBlock { Text = hit.Name, TextTrimming = TextTrimming.CharacterEllipsis });
        text.Children.Add(new TextBlock
        {
            Text = hit.Directory,
            FontSize = 11,
            Opacity = 0.65,
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);

        var row = new Border
        {
            Child = grid,
            CornerRadius = new CornerRadius(4),
            MaxWidth = WidthDip - 12,
        };
        // The mouse selects a row it moves onto. A list that opens or is filled again under a resting mouse puts a row there too: that
        // took the highlight from the best match, or from the row chosen with the arrow keys. Such a row waits for the mouse to move.
        row.PointerEntered += (_, e) =>
        {
            if (MouseRests(e))
            {
                _restingOn = index;
            }
            else
            {
                PointAt(index);
            }
        };
        row.PointerMoved += (_, e) =>
        {
            if (_restingOn == index && !MouseRests(e))
            {
                PointAt(index);
            }
        };
        row.PointerPressed += (_, e) =>
        {
            // The left button, a finger or a pen's tip. Any press used to open it: a right click for a menu ran the program (review 12-25).
            if (e.GetCurrentPoint(row).Properties.IsLeftButtonPressed)
            {
                RowClicked?.Invoke(index);
            }
            else
            {
                OtherPress?.Invoke();
            }
        };
        _rows.Add(row);
        return row;
    }

    /// <summary>Whether this comes from a mouse that hasn't moved since the list was filled.</summary>
    private bool MouseRests(PointerRoutedEventArgs e)
        => e.Pointer.PointerDeviceType == Microsoft.UI.Input.PointerDeviceType.Mouse
           && NativeMethods.GetCursorPos(out var now) && now.X == _mouseAtFill.X && now.Y == _mouseAtFill.Y;

    private void PointAt(int index)
    {
        _restingOn = -1;
        Selected = index;
        Paint();
    }

    /// <summary>Only the selected row gets a light background + left accent bar (like Windows 11 lists).</summary>
    private void Paint()
    {
        var subtle = (Brush)Application.Current.Resources["SubtleFillColorSecondaryBrush"];
        var accent = (Brush)Application.Current.Resources["AccentFillColorDefaultBrush"];
        var clear = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        for (var i = 0; i < _rows.Count; i++)
        {
            var on = i == Selected;
            _rows[i].Background = on ? subtle : clear;
            _rows[i].BorderBrush = on ? accent : clear;
            _rows[i].BorderThickness = on ? new Thickness(3, 0, 0, 0) : new Thickness(0);
        }
    }
}
