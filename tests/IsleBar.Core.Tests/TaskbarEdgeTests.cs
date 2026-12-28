using IsleBar.Core.Ui;
using Xunit;

namespace IsleBar.Core.Tests;

/// <summary>The edge of the screen the taskbar is at, and where windows open when that is the top one.</summary>
public class TaskbarEdgeTests
{
    private static readonly ScreenRect Main = new(0, 0, 1920, 1080);
    private static readonly ScreenRect Main4K = new(0, 0, 3840, 2160);           // 200 %
    private static readonly ScreenRect Second = new(-2560, -400, 0, 1040);       // left of the main one and higher, 100 %
    private static readonly ScreenRect Second4K = new(-3840, -1080, 0, 1080);    // the same at 200 %

    public static TheoryData<ScreenRect, int> Monitors => new()
    {
        { Main, 48 },
        { Main4K, 96 },
        { Second, 48 },
        { Second4K, 96 },
    };

    /// <summary>The taskbar at an edge of the monitor, slid past that edge by so many pixels.</summary>
    private static ScreenRect Bar(TaskbarEdge edge, ScreenRect m, int thickness, int slid) => edge switch
    {
        TaskbarEdge.Top => new(m.Left, m.Top - slid, m.Right, m.Top - slid + thickness),
        TaskbarEdge.Left => new(m.Left - slid, m.Top, m.Left - slid + thickness, m.Bottom),
        TaskbarEdge.Right => new(m.Right + slid - thickness, m.Top, m.Right + slid, m.Bottom),
        _ => new(m.Left, m.Bottom + slid - thickness, m.Right, m.Bottom + slid),
    };

    [Theory]
    [MemberData(nameof(Monitors))]
    public void Edge_is_told_with_the_taskbar_out_sliding_and_hidden(ScreenRect monitor, int thickness)
    {
        foreach (var edge in Enum.GetValues<TaskbarEdge>())
        {
            foreach (var slid in new[] { 0, thickness / 2, thickness - 2, thickness })   // hidden, a strip of 2 pixels stays
            {
                Assert.Equal(edge, TaskbarEdges.Of(Bar(edge, monitor, thickness, slid), monitor));
            }
        }
    }

    [Theory]
    [MemberData(nameof(Monitors))]
    public void Edge_is_told_when_only_the_strip_of_a_hidden_taskbar_is_reported(ScreenRect monitor, int thickness)
    {
        _ = thickness;
        foreach (var edge in Enum.GetValues<TaskbarEdge>())
        {
            Assert.Equal(edge, TaskbarEdges.Of(Bar(edge, monitor, thickness: 2, slid: 0), monitor));
        }
    }

    [Fact]
    public void Portrait_screen()
    {
        var portrait = new ScreenRect(0, 0, 1080, 1920);
        foreach (var edge in Enum.GetValues<TaskbarEdge>())
        {
            Assert.Equal(edge, TaskbarEdges.Of(Bar(edge, portrait, 48, 0), portrait));
        }
    }

    [Theory]
    [InlineData(0, 0, 0, 0)]            // Explorer is starting
    [InlineData(0, 0, 1920, 0)]
    [InlineData(0, 1032, 1920, 1080)]   // the main screen has just become a larger one: in its upper half for a moment
    [InlineData(0, 2112, 3840, 2160)]
    public void Taskbar_that_is_not_laid_out_yet_counts_as_at_the_bottom(int left, int top, int right, int bottom)
        => Assert.Equal(TaskbarEdge.Bottom, TaskbarEdges.Of(new ScreenRect(left, top, right, bottom), Main4K));

    [Theory]
    [InlineData(TaskbarEdge.Top, 48, true)]        // the pill is in the taskbar
    [InlineData(TaskbarEdge.Top, 1036, false)]     // no place there: it opens at the bottom of the screen, its windows above it
    [InlineData(TaskbarEdge.Top, 1080, false)]
    [InlineData(TaskbarEdge.Bottom, 1032, false)]
    [InlineData(TaskbarEdge.Bottom, 48, false)]    // with the taskbar at the bottom never, wherever the pill is
    [InlineData(TaskbarEdge.Left, 1036, false)]
    [InlineData(TaskbarEdge.Right, 1036, false)]
    public void Windows_open_below_only_with_the_pill_in_a_taskbar_at_the_top(TaskbarEdge taskbar, int edge, bool below)
        => Assert.Equal(below, PopupSpot.OpensBelow(taskbar, edge, Main));

    [Fact]
    public void Windows_open_below_on_a_screen_above_or_beside_the_main_one_too()
    {
        Assert.True(PopupSpot.OpensBelow(TaskbarEdge.Top, Second.Top + 48, Second));
        Assert.False(PopupSpot.OpensBelow(TaskbarEdge.Top, Second.Bottom - 44, Second));
    }

    [Theory]
    [InlineData(480, 396, 610, 370, 60)]      // centred, as far from the taskbar as above one at the bottom
    [InlineData(480, 396, 20, 8, 60)]         // the pill at the left end
    [InlineData(480, 396, 1900, 1432, 60)]    // and at the right end
    [InlineData(480, 1030, 610, 370, 50)]     // too tall: whole on the screen
    [InlineData(480, 2000, 610, 370, 0)]
    public void Window_below_the_taskbar(int width, int height, int anchorX, int x, int y)
        => Assert.Equal((x, y), PopupSpot.Below(width, height, anchorX, edge: 48, Main, work: new ScreenRect(0, 48, 1920, 1080), gap: 12, side: 8));

    [Theory]
    [InlineData(48)]    // the taskbar takes its room off the work area
    [InlineData(0)]     // an auto-hide one doesn't
    public void Window_may_reach_down_to_the_bottom_of_the_work_area(int workTop)
    {
        var work = new ScreenRect(0, workTop, 1920, 1080);
        var room = PopupSpot.RoomBelow(edge: 48, work, margin: 24);
        Assert.Equal(1008, room);

        var at = PopupSpot.Below(480, room, 610, edge: 48, Main, work, gap: 12, side: 8);
        Assert.Equal(60, at.Y);                       // nothing had to move it up over the taskbar
        Assert.True(at.Y + room <= work.Bottom);
    }

    [Fact]
    public void No_room_below_is_none_not_less()
        => Assert.Equal(0, PopupSpot.RoomBelow(edge: 1070, Main, margin: 24));

    [Theory]
    [InlineData(8, 396, 8)]
    [InlineData(8, 383.6, 8)]     // rounded by the layout
    [InlineData(8, 380, 7)]       // the last one would be cut off
    [InlineData(8, 200, 4)]
    [InlineData(8, 20, 1)]        // the first one always
    [InlineData(0, 200, 0)]
    public void Rows_that_would_be_cut_off_are_left_out(int rows, double room, int whole)
        => Assert.Equal(whole, PopupSpot.WholeRows([.. Enumerable.Repeat(48.0, rows)], room));
}
