using IsleBar.Core.Search;
using IsleBar.Core.Supervisor;
using IsleBar.Core.Ui;
using Xunit;

namespace IsleBar.Core.Tests;

/// <summary>
/// Pure calculations that were buried inside the app (WinUI) are moved to Core and checked here.
/// WinUI can't be built on the server, so before the move these were <b>things we could only learn by going to the PC</b>.
/// </summary>
public sealed class UiLogicTests
{
    // ---------- Choosing the text colour ----------

    [Fact]
    public void Brightness_is_the_average()
    {
        Assert.Equal(0, ThemePalette.Brightness(new Rgb(0, 0, 0)));
        Assert.Equal(255, ThemePalette.Brightness(new Rgb(255, 255, 255)));
        Assert.Equal(100, ThemePalette.Brightness(new Rgb(50, 100, 150)));
    }

    [Theory]
    [InlineData(255, 255, 255, true)]   // white background → dark text
    [InlineData(0, 0, 0, false)]        // black background → light text
    [InlineData(141, 141, 141, true)]   // just above the threshold
    [InlineData(140, 140, 140, false)]  // the threshold itself is not included
    public void Lightness_is_decided_by_actual_background_brightness(byte r, byte g, byte b, bool light)
        => Assert.Equal(light, ThemePalette.IsLightBackground(new Rgb(r, g, b)));

    [Fact]
    public void Light_background_gets_dark_text()
    {
        var accent = new Rgb(0, 0x78, 0xD4);
        var set = ThemePalette.ForBackground(new Rgb(0xF3, 0xF3, 0xF3), accent);

        Assert.True(set.Light);
        Assert.Equal(accent, set.Accent);
        // Text must be darker than the background to be visible — if this flips, the text disappears
        Assert.True(ThemePalette.Brightness(set.Foreground) < ThemePalette.Brightness(new Rgb(0xF3, 0xF3, 0xF3)));
    }

    [Fact]
    public void Default_blue_accent_is_lightened_on_dark_and_kept_on_light()
    {
        var blue = new Rgb(0, 0x78, 0xD4);   // Windows default accent — hard to see on the dark pill (design check 10-01)
        Assert.Equal(blue, ThemePalette.For(true, blue).Accent);
        var dark = ThemePalette.For(false, blue).Accent;
        Assert.True(ThemePalette.Brightness(dark) >= 150);
        Assert.True(dark.B > dark.R);   // still blue, just lighter
        var pale = new Rgb(0xF0, 0xE0, 0x90);
        Assert.True(ThemePalette.Brightness(ThemePalette.For(true, pale).Accent) <= 150);   // too light for the light pill → darkened
        Assert.Equal(pale, ThemePalette.For(false, pale).Accent);
    }

    [Fact]
    public void Dark_background_gets_light_text()
    {
        var bg = new Rgb(0x20, 0x20, 0x20);
        var set = ThemePalette.ForBackground(bg, new Rgb(0, 0x78, 0xD4));

        Assert.False(set.Light);
        Assert.True(ThemePalette.Brightness(set.Foreground) > ThemePalette.Brightness(bg));
    }

    [Fact]
    public void Text_never_blends_into_any_background()
    {
        // Sweep 0–255 and check there's no range where the contrast flips
        for (var v = 0; v <= 255; v += 5)
        {
            var bg = new Rgb((byte)v, (byte)v, (byte)v);
            var set = ThemePalette.ForBackground(bg, new Rgb(0, 0x78, 0xD4));
            var gap = Math.Abs(ThemePalette.Brightness(set.Foreground) - ThemePalette.Brightness(bg));
            Assert.True(gap > 60, $"at brightness {v} text and background are too similar (gap {gap:F0})");
        }
    }

    [Fact]
    public void Accent_colour_is_read_as_reversed_ABGR()
    {
        // 0xFFD47800 → B=0x00, G=0x78, R=0xD4
        var c = ThemePalette.AccentFromDwm(ThemePalette.DefaultAccentValue);
        Assert.Equal(new Rgb(0x00, 0x78, 0xD4), c);
    }

    // ---------- Cutting the pill shape ----------

    [Theory]
    [InlineData(1.0, 2)]     // 1.5 → rounds to 2
    [InlineData(1.25, 2)]    // 1.875 → 2
    [InlineData(1.5, 2)]     // 2.25 → 2
    [InlineData(2.0, 3)]     // 3.0 → 3
    [InlineData(0.5, 2)]     // 0.75 → minimum 2
    public void Inset_follows_scale_with_minimum_of_2(double scale, int expected)
        => Assert.Equal(expected, PillGeometry.EdgeInset(scale));

    [Fact]
    public void Normal_size_gives_a_pill()
    {
        var r = PillGeometry.TryCompute(width: 300, height: 32, scale: 1.0);

        Assert.NotNull(r);
        Assert.Equal(2, r!.Value.Left);
        Assert.Equal(2, r.Value.Top);
        Assert.Equal(299, r.Value.Right);    // 300 - 2 + 1
        Assert.Equal(31, r.Value.Bottom);    // 32 - 2 + 1
        Assert.Equal(28, r.Value.Diameter);  // 32 - 4
    }

    [Theory]
    [InlineData(300, 4)]    // height equals twice the inset → diameter 0
    [InlineData(300, 2)]    // smaller → negative
    [InlineData(4, 32)]     // width equals twice the inset
    [InlineData(0, 0)]
    [InlineData(-10, -10)]
    public void Too_small_is_not_cut(int width, int height)
        => Assert.Null(PillGeometry.TryCompute(width, height, scale: 1.0));

    [Fact]
    public void Diameter_never_goes_negative_at_high_scale()
    {
        // High scale + short window = the combination that broke the old code
        var r = PillGeometry.TryCompute(width: 200, height: 8, scale: 3.0);
        Assert.Null(r);   // inset 5 → diameter -2 → must not cut
    }

    // ---------- The pill's size on a low taskbar (taskbar size "Small", measured 12-27 at 200 %) ----------

    [Theory]
    [InlineData(440, 64, 2.0)]    // the usual taskbar at 200 %: the box is the pill's own size
    [InlineData(220, 32, 1.0)]
    [InlineData(330, 48, 1.5)]
    [InlineData(275, 40, 1.25)]
    [InlineData(242, 35, 1.1)]    // an odd scale: the pill's own height is 35.2, the box a pixel off
    [InlineData(242, 34, 1.1)]
    [InlineData(500, 72, 2.0)]    // a box larger than the pill: the pill is centred in it, as before
    [InlineData(440, 72, 2.0)]    // a higher box (some builds draw it four higher)
    public void On_the_usual_taskbar_the_pill_keeps_its_own_size(int boxWidth, int boxHeight, double scale)
        => Assert.Null(PillSize.OverBox(boxWidth, boxHeight, (int)(48 * scale), 220 * scale, 32 * scale));

    [Theory]
    [InlineData(320, 52, 2.0)]    // measured: (1581,2102)-(1901,2154)
    [InlineData(160, 26, 1.0)]
    [InlineData(240, 39, 1.5)]
    [InlineData(200, 32, 1.25)]   // 32.5 rounded down
    [InlineData(200, 33, 1.25)]   // or up
    [InlineData(280, 46, 1.75)]
    public void On_a_low_taskbar_the_pill_takes_the_search_boxs_size(int boxWidth, int boxHeight, double scale)
        => Assert.Equal((boxWidth, boxHeight), PillSize.OverBox(boxWidth, boxHeight, (int)(32 * scale), 220 * scale, 32 * scale));

    [Theory]
    [InlineData(96)]   // the usual taskbar
    [InlineData(90)]   // 1.4 times the pill's 64 is 89.6
    [InlineData(0)]    // not read
    [InlineData(-8)]
    public void A_low_reading_of_the_box_changes_nothing_unless_the_taskbar_is_low_itself(int bandHeight)
        => Assert.Null(PillSize.OverBox(320, 52, bandHeight, 440, 64));

    [Theory]
    [InlineData(89)]
    [InlineData(64)]
    [InlineData(52)]
    public void In_a_low_taskbar_the_low_box_is_taken(int bandHeight)
        => Assert.Equal((320, 52), PillSize.OverBox(320, 52, bandHeight, 440, 64));

    [Fact]
    public void A_low_box_wider_than_the_pill_gives_the_pills_width()
        => Assert.Equal((440, 52), PillSize.OverBox(600, 52, 64, 440, 64));

    [Theory]
    [InlineData(0, 52)]
    [InlineData(320, 0)]
    [InlineData(-5, 52)]
    [InlineData(320, 31)]   // under half the pill's height: no place for it
    [InlineData(320, 10)]
    public void Nothing_is_fitted_to_a_box_that_isnt_there_or_is_far_too_low(int boxWidth, int boxHeight)
        => Assert.Null(PillSize.OverBox(boxWidth, boxHeight, 64, 440, 64));

    [Fact]
    public void A_box_just_at_half_the_pills_height_is_still_fitted()
        => Assert.Equal((320, 32), PillSize.OverBox(320, 32, 64, 440, 64));

    [Fact]
    public void Height_is_what_decides_not_width()
    {
        // as high as the pill and narrower (still the full box by BarSpot.IsFullBox): the pill stays as it was, centred
        Assert.Null(PillSize.OverBox(300, 64, 64, 440, 64));
        Assert.Null(PillSize.OverBox(300, 59, 64, 440, 64));    // 0.92 of 64 is 58.9
        Assert.Equal((300, 58), PillSize.OverBox(300, 58, 64, 440, 64));
    }

    [Fact]
    public void The_fitted_pill_stays_clear_of_the_buttons_beside_it()
    {
        // measured at 200 % with the small taskbar: Start ends at 1569, the box is 1581..1901, the first app begins at 1913
        var (width, _) = PillSize.OverBox(1901 - 1581, 2154 - 2102, 2160 - 2096, 440, 64)!.Value;
        var left = 1581 + ((1901 - 1581 - width) / 2);

        Assert.True(left >= 1569);
        Assert.True(left + width <= 1913);
        // at its own size it was not: 48 over each
        Assert.Equal(1569 - 48, 1581 + ((1901 - 1581 - 440) / 2));
    }

    [Theory]
    [InlineData(96, 2.0)]    // the usual taskbar: 48 at 100 %
    [InlineData(48, 1.0)]
    [InlineData(72, 1.5)]
    [InlineData(60, 1.25)]
    [InlineData(0, 2.0)]     // not read
    [InlineData(20, 2.0)]    // far too low
    public void With_no_search_box_the_pill_keeps_its_own_size_in_the_usual_taskbar(int bandHeight, double scale)
        => Assert.Null(PillSize.InBand(bandHeight, 220 * scale, 32 * scale, scale));

    [Theory]
    [InlineData(64, 2.0, 357, 52)]   // the small taskbar: 32 at 100 % — as high as the search box would be there
    [InlineData(32, 1.0, 178, 26)]
    [InlineData(48, 1.5, 268, 39)]
    public void With_no_search_box_the_pill_is_lowered_in_a_low_taskbar(int bandHeight, double scale, int width, int height)
        => Assert.Equal((width, height), PillSize.InBand(bandHeight, 220 * scale, 32 * scale, scale));

    [Theory]
    [InlineData(32, 32, 1.0)]
    [InlineData(40, 32, 1.0)]       // a window higher than the pill: never drawn larger
    [InlineData(26, 32, 0.8125)]
    [InlineData(24, 32, 0.75)]
    [InlineData(0, 32, 1.0)]
    [InlineData(-3, 32, 1.0)]
    [InlineData(26, 0, 1.0)]
    public void Content_is_drawn_smaller_only_in_a_lower_window(double windowHeight, double pillHeight, double drawn)
        => Assert.Equal(drawn, PillSize.Drawn(windowHeight, pillHeight), 6);

    [Theory]
    [InlineData(100, 120, 14, 11, 14.0)]    // it fits: its own size
    [InlineData(120, 120, 14, 11, 14.0)]
    [InlineData(120, 100, 14, 11, 11.5)]    // 14 × 100 / 120 = 11.67, in half steps
    [InlineData(130, 123, 14, 11, 13.0)]    // the timer question in the small taskbar's box: one letter too long
    [InlineData(200, 100, 14, 11, 11.0)]    // never below the least size
    [InlineData(120, 100, 10, 11, 10.0)]    // a text already smaller than that keeps its size
    [InlineData(120, 0, 14, 11, 14.0)]      // nothing known about the room: as it is
    [InlineData(120, -5, 14, 11, 14.0)]
    [InlineData(0, 100, 14, 11, 14.0)]
    [InlineData(120, 100, 0, 11, 0.0)]
    public void A_hint_text_too_long_for_its_room_is_written_smaller(double textWidth, double room, double size, double least, double want)
        => Assert.Equal(want, PillSize.HintSize(textWidth, room, size, least), 6);

    [Fact]
    public void A_hint_text_written_smaller_fits()
    {
        for (var width = 101.0; width < 140; width += 0.7)
        {
            var size = PillSize.HintSize(width, 100, 14, 11);
            Assert.True(size == 11 || width * size / 14 <= 100, $"{width} at {size}");
            Assert.True(size <= 14 && size >= 11);
        }
    }

    [Fact]
    public void Drawn_smaller_the_content_fills_the_window()
    {
        // the small taskbar's box, 160×26 at 100 %: laid out 32 high, the content is this wide before it is scaled
        var drawn = PillSize.Drawn(26, 32);
        var laidOut = 160 / drawn;

        Assert.Equal(196.92, laidOut, 2);
        Assert.Equal(160, laidOut * drawn, 6);
        Assert.Equal(26, 32 * drawn, 6);
    }

    [Theory]
    [InlineData(320, 52, 2.0, 1.5, 240, 39)]
    [InlineData(320, 52, 2.0, 1.0, 160, 26)]
    [InlineData(240, 39, 1.5, 2.0, 320, 52)]
    [InlineData(230, 45, 1.75, 1.75, 230, 45)]   // 230 / 1.75 * 1.75 is 229.99999999999997 on a computer
    [InlineData(357, 52, 2.0, 1.75, 312, 45)]
    public void A_fitted_pill_keeps_its_size_at_another_scale(int width, int height, double was, double now, int newWidth, int newHeight)
    {
        var fit = PillFit.Find(now, was, now, width / was, height / was, Rect(1000, 2100, width, height), settling: true);

        if (was == now)
        {
            Assert.Null(fit);   // the size it has is the right one: nothing to put right
            return;
        }

        Assert.NotNull(fit);
        Assert.Equal((newWidth, newHeight), (fit!.Value.Width, fit.Value.Height));
        Assert.True(fit.Value.Rescaled);
    }

    [Fact]
    public void Dividing_by_the_scale_and_multiplying_again_really_loses_a_hair()
        => Assert.True((230 / 1.75) * 1.75 < 230);   // what the case above stands on

    [Theory]
    [InlineData(1581, 320, 320, 1581)]   // the size the place is for: where the place says
    [InlineData(1437, 440, 440, 1437)]
    [InlineData(1581, 320, 440, 1521)]   // still its own size over a low taskbar's box: 60 further left, the same middle
    [InlineData(1437, 440, 320, 1497)]   // still the low size where the place is for its own again
    [InlineData(2102, 52, 64, 2096)]
    [InlineData(790, 160, 320, 710)]     // typing at 200 %, the place already read at 100 %
    [InlineData(100, 51, 52, 100)]       // a pixel of difference moves nothing
    public void A_pill_of_another_size_than_its_place_stands_around_the_same_middle(int at, int placeSize, int size, int begins)
    {
        Assert.Equal(begins, BarSpot.Around(at, placeSize, size));
        Assert.True(Math.Abs((at + (placeSize / 2.0)) - (begins + (size / 2.0))) <= 0.5);
    }

    // ---------- Fitting the pill's window to a scale that changed while typing (0.3.4) ----------

    private static ScreenRect Rect(int x, int y, int width, int height) => new(x, y, x + width, y + height);

    private static PillFitting? Fit(double drawnAt, double laidOutFor, double screen, ScreenRect window, bool settling = false)
        => PillFit.Find(drawnAt, laidOutFor, screen, width: 220, height: 32, window, settling);

    [Theory]
    [InlineData(1.0, 2.0)]
    [InlineData(2.0, 1.0)]
    [InlineData(1.5, 1.25)]
    [InlineData(1.25, 1.75)]
    public void Pill_takes_the_scale_its_content_is_drawn_at_and_keeps_its_middle(double before, double now)
    {
        int w = (int)(220 * before), h = (int)(32 * before);
        var window = Rect(800, 1000, w, h);
        var fit = Fit(drawnAt: now, laidOutFor: before, screen: now, window)!.Value;

        Assert.True(fit.Rescaled);
        Assert.Equal(now, fit.Scale);
        Assert.Equal(((int)(220 * now), (int)(32 * now)), (fit.Width, fit.Height));
        Assert.InRange((fit.X * 2) + fit.Width - (window.Left + window.Right), -1, 1);
        Assert.InRange((fit.Y * 2) + fit.Height - (window.Top + window.Bottom), -1, 1);
    }

    [Fact]
    public void Pill_that_fits_is_left_alone()
    {
        Assert.Null(Fit(2.0, 2.0, 2.0, Rect(800, 1000, 440, 64)));
        Assert.Null(Fit(2.0, 2.0, 2.0, Rect(800, 1000, 440, 64), settling: true));
        Assert.Null(Fit(2.0, 2.0, 2.0, Rect(800, 1000, 300, 64)));   // no scale change around: whoever sized it so meant it
        Assert.Null(Fit(0, 2.0, 2.0, Rect(800, 1000, 440, 64)));     // not drawn yet
        Assert.Null(Fit(1.004, 1.0, 1.0, Rect(800, 1000, 220, 32), settling: true));
    }

    [Fact]
    public void Unknown_screen_scale_follows_the_content()
        => Assert.Equal(1.5, Fit(1.5, 2.0, screen: 0, Rect(800, 1000, 440, 64))!.Value.Scale);

    [Fact]
    public void Scale_left_over_from_another_screen_is_not_fitted_to()
    {
        // started on a 100 % screen, taskbar on a 200 % one: fitted to 100 %, the bar would start again after every typing
        Assert.Null(Fit(drawnAt: 1.0, laidOutFor: 2.0, screen: 2.0, Rect(800, 1000, 440, 64)));
        Assert.Null(Fit(drawnAt: 1.0, laidOutFor: 2.0, screen: 2.0, Rect(800, 1000, 440, 64), settling: true));
    }

    [Theory]
    [InlineData("scale, suggestion, resize")]
    [InlineData("suggestion, scale, resize")]
    [InlineData("suggestion, resize, scale")]
    public void Any_order_of_a_scale_change_ends_at_the_right_size(string order)
    {
        // 200 % → 100 % while typing. WinUI resizes the window to what Windows suggests: its size at that moment, halved.
        const double screen = 1.0;
        double drawnAt = 2.0, laidOutFor = 2.0;
        var settling = false;
        (int Width, int Height) window = (440, 64), suggestion = default;

        void Changed()   // XamlRoot.Changed, or a tick
        {
            if (Fit(drawnAt, laidOutFor, screen, Rect(0, 0, window.Width, window.Height), settling) is { } fit)
            {
                window = (fit.Width, fit.Height);
                settling |= fit.Rescaled;
                laidOutFor = fit.Scale;
            }
        }

        foreach (var step in order.Split(", "))
        {
            switch (step)
            {
                case "scale": drawnAt = 1.0; break;
                case "suggestion": suggestion = (window.Width / 2, window.Height / 2); break;
                default: window = suggestion; break;
            }

            Changed();
        }

        Assert.Equal((220, 32), window);
        Assert.Equal(1.0, laidOutFor);
    }

    [Theory]
    [InlineData(1.5, 1.5, 1.5, true, null)]
    [InlineData(1.5, 1.0, 1.5, false, true)]     // the scale changed just before or while typing
    [InlineData(1.5, 1.0, 1.5, true, true)]      // the same, before the window or the taskbar was resized for it
    [InlineData(2.0, 2.0, 2.0, false, false)]    // laid out first, then Windows' suggested size came on top
    [InlineData(1.0, 1.0, 2.0, false, null)]     // Windows' size came first: WinUI is about to draw at 2.0
    [InlineData(2.0, 1.0, 1.0, true, null)]      // left over from another screen: would restart after every typing
    [InlineData(1.0417, 1.0416666, 1.0417, true, null)]   // a custom scale, rounded
    public void The_pill_follows_the_scale_it_is_drawn_at(double drawnAt, double laidOutFor, double screen, bool sizeRight, bool? rescaled)
    {
        int w = (int)(220 * laidOutFor), h = (int)(32 * laidOutFor);
        var window = sizeRight ? Rect(800, 1000, w, h) : Rect(800, 1000, w * 2, h * 2);
        Assert.Equal(rescaled, Fit(drawnAt, laidOutFor, screen, window, settling: true)?.Rescaled);
    }

    // ---------- Where the pill and the windows above it go ----------

    private static readonly ScreenRect Screen = new(0, 0, 1920, 1080);

    [Theory]
    [InlineData(1032, 1040)]   // out
    [InlineData(1078, 1086)]   // slid away; its buttons reported where they slid to
    [InlineData(1078, 1040)]   // slid away; reported where they come back to
    [InlineData(1055, 1063)]   // on its way
    [InlineData(1080, 1088)]   // slid away altogether
    public void Input_box_opens_where_the_taskbar_comes_out_and_nothing_covers_it(int taskbarTop, int pillY)
    {
        var (x, y) = BarSpot.OnScreen(500, pillY, 220, 32, taskbarTop, taskbarTop + 48, Screen);
        Assert.Equal((500, 1040), (x, y));

        var edge = BarSpot.PopupEdge(BarSpot.TaskbarTop(taskbarTop, taskbarTop + 48, Screen), y);
        Assert.Equal(1032, edge);
        Assert.True(edge <= y);   // a window above the pill ends above this edge
    }

    [Theory]
    [InlineData(1078, 1080, 1086)]   // a hidden taskbar reported as the strip left of it
    [InlineData(1032, 1080, 1086)]   // reported as out, its buttons not
    [InlineData(0, 0, 1086)]         // no taskbar right now
    public void Input_box_is_whole_on_the_screen_whatever_is_reported(int taskbarTop, int taskbarBottom, int pillY)
    {
        var (_, y) = BarSpot.OnScreen(500, pillY, 220, 32, taskbarTop, taskbarBottom, Screen);
        Assert.InRange(y, Screen.Top, Screen.Bottom - 32);
        Assert.True(BarSpot.PopupEdge(BarSpot.TaskbarTop(taskbarTop, taskbarBottom, Screen), y) <= y);
    }

    [Fact]
    public void Windows_open_above_a_pill_that_has_no_place_on_the_taskbar()
        => Assert.Equal(988, BarSpot.PopupEdge(taskbarTop: 1032, pillTop: 988));   // it sits over the taskbar then, and they covered it

    [Fact]
    public void Pill_still_at_the_old_scale_stays_on_the_new_screen()
        => Assert.Equal((490, 1016), BarSpot.OnScreen(490, 1024, 440, 64, 1032, 1080, Screen));

    [Theory]
    [InlineData(220, 96u, true)]
    [InlineData(440, 192u, true)]
    [InlineData(330, 144u, true)]
    [InlineData(44, 96u, false)]    // only an icon
    [InlineData(100, 96u, false)]   // icon and label
    [InlineData(200, 192u, false)]  // the same at 200 %, wide enough for a pill still at 100 %
    [InlineData(0, 96u, false)]
    public void Full_search_box_is_told_by_the_taskbars_own_scale(int boxWidth, uint taskbarDpi, bool full)
        => Assert.Equal(full, BarSpot.IsFullBox(boxWidth, pillWidth: 220, taskbarDpi));

    [Fact]
    public void Pill_moves_while_typing_only_after_the_main_screen_changed()
    {
        var here = Rect(500, 1040, 220, 32);
        var left = Rect(2500, 2100, 440, 64);   // on the screen that was the main one
        Assert.False(BarSpot.MovesWhileTyping(hasPlace: true, screenChanged: false, left, Screen));
        Assert.True(BarSpot.MovesWhileTyping(hasPlace: true, screenChanged: true, here, Screen));
        Assert.True(BarSpot.MovesWhileTyping(hasPlace: false, screenChanged: true, left, Screen));    // it used to stay behind
        Assert.False(BarSpot.MovesWhileTyping(hasPlace: false, screenChanged: true, here, Screen));   // nowhere better to go
    }

    [Fact]
    public void Pill_partly_off_the_screen_after_a_larger_scale_moves_also_without_a_place()
    {
        // at the left edge of the taskbar, 100 % → 200 %: it grows around its middle, which is still on the screen
        var fit = Fit(drawnAt: 2.0, laidOutFor: 1.0, screen: 2.0, Rect(12, 1040, 220, 32))!.Value;
        var pill = Rect(fit.X, fit.Y, fit.Width, fit.Height);
        Assert.True(pill.Left < 0);
        Assert.True(BarSpot.MovesWhileTyping(hasPlace: false, screenChanged: true, pill, Screen));

        // where it goes then: whole on the screen, so it isn't moved again
        var (x, y) = BarSpot.OnScreen((1920 - 440) / 2, 1080 - 96 - 64 - 24, 440, 64, 984, 1080, Screen);
        Assert.False(BarSpot.MovesWhileTyping(hasPlace: false, screenChanged: true, Rect(x, y, 440, 64), Screen));
        Assert.False(BarSpot.MovesWhileTyping(hasPlace: false, screenChanged: true, Rect(1480, 1016, 440, 64), Screen));   // flush in the corner is whole
    }

    // ---------- The same with the taskbar at the top of the screen ----------

    [Theory]
    [InlineData(0, 8)]       // out
    [InlineData(-46, -38)]   // slid away; its buttons reported where they slid to
    [InlineData(-46, 8)]     // slid away; reported where they come back to
    [InlineData(-23, -15)]   // on its way
    [InlineData(-48, -40)]   // slid away altogether
    public void Input_box_opens_where_a_taskbar_at_the_top_comes_out_and_nothing_covers_it(int taskbarTop, int pillY)
    {
        var (x, y) = BarSpot.OnScreen(500, pillY, 220, 32, taskbarTop, taskbarTop + 48, Screen, TaskbarEdge.Top);
        Assert.Equal((500, 8), (x, y));

        var edge = BarSpot.PopupEdgeBelow(BarSpot.TaskbarBottom(taskbarTop, taskbarTop + 48, Screen), y + 32);
        Assert.Equal(48, edge);
        Assert.True(PopupSpot.OpensBelow(TaskbarEdge.Top, edge, Screen));
        Assert.True(PopupSpot.Below(480, 396, 610, edge, Screen, Screen, gap: 12, side: 8).Y >= y + 32);
    }

    [Fact]
    public void Windows_open_below_a_pill_that_reaches_below_the_taskbar_at_the_top()
        => Assert.Equal(64, BarSpot.PopupEdgeBelow(taskbarBottom: 48, pillBottom: 64));   // still at the old scale

    [Fact]
    public void Input_box_is_whole_on_the_screen_when_only_a_strip_of_a_hidden_taskbar_at_the_top_is_reported()
    {
        var (_, y) = BarSpot.OnScreen(500, -38, 220, 32, 0, 2, Screen, TaskbarEdge.Top);
        Assert.Equal(0, y);
        Assert.Equal(32, BarSpot.PopupEdgeBelow(BarSpot.TaskbarBottom(0, 2, Screen), y + 32));
    }

    [Theory]
    [InlineData(TaskbarEdge.Top, 0, 48)]
    [InlineData(TaskbarEdge.Left, 0, 1080)]
    [InlineData(TaskbarEdge.Right, 0, 1080)]
    public void Input_box_at_the_bottom_of_the_screen_stays_there_with_the_taskbar_elsewhere(TaskbarEdge taskbar, int taskbarTop, int taskbarBottom)
        => Assert.Equal((850, 1036), BarSpot.OnScreen(850, 1036, 220, 32, taskbarTop, taskbarBottom, Screen, taskbar));

    // ---------- Which result Enter opens ----------

    [Fact]
    public void Enter_opens_the_selected_row_only_of_the_list_for_this_text()
    {
        Assert.True(ResultChoice.Answers("abc", "abc"));
        Assert.False(ResultChoice.Answers("ab", "abc"));
        Assert.False(ResultChoice.Answers(null, "abc"));
    }

    [Fact]
    public void Enter_before_the_results_opens_the_first_of_the_text_it_was_pressed_on()
    {
        Assert.True(ResultChoice.OpensFirst(enterFor: "abc", resultsFor: "abc", typed: "abc"));
        Assert.False(ResultChoice.OpensFirst("abc", "abcd", "abcd"));   // typed on: the longer text's first result opened by itself
        Assert.False(ResultChoice.OpensFirst("abc", "abc", "abcd"));
        Assert.False(ResultChoice.OpensFirst("abc", "ab", "abc"));
        Assert.False(ResultChoice.StillWanted("abc", "abcd"));
    }

    [Theory]
    [InlineData(2, true, 3)]    // moved to c: stays on c, one further down now
    [InlineData(1, true, 2)]
    [InlineData(0, true, 1)]    // not moved: a stays highlighted, below the app that came in on top
    [InlineData(2, false, 0)]   // another text
    [InlineData(7, true, 0)]
    public void Filled_again_for_the_same_text_the_list_keeps_the_highlighted_item(int selected, bool sameText, int expected)
        => Assert.Equal(expected, ResultChoice.Selected([@"C:\a", @"C:\b", @"C:\c"], selected, ["app|x", @"C:\a", @"c:\B", @"C:\c"], sameText));

    [Fact]
    public void Row_whose_item_is_gone_goes_back_to_the_first()
        => Assert.Equal(0, ResultChoice.Selected(["a", "b"], 1, ["a", "c"], sameText: true));

    // ---------- Deciding whether to exit on its own ----------

    [Fact]
    public void Does_nothing_when_healthy()
    {
        var v = HealthCheck.Check(windowAlive: true, attachedTaskbar: 10, currentTaskbar: 10,
            startedLight: true, nowLight: true);

        Assert.True(v.Healthy);
        Assert.Equal(HealthProblem.None, v.Problem);
    }

    [Fact]
    public void Window_gone_is_abnormal_exit()
    {
        var v = HealthCheck.Check(false, 10, 10, true, true);

        Assert.Equal(HealthProblem.WindowGone, v.Problem);
        Assert.Equal(ExitCodes.Abnormal, v.ExitCode);
        Assert.True(ExitCodes.ShouldRelaunch(v.ExitCode));
        Assert.Equal(TimeSpan.Zero, v.SettleDelay);
    }

    [Fact]
    public void Explorer_restart_is_abnormal_exit()
    {
        var v = HealthCheck.Check(true, attachedTaskbar: 10, currentTaskbar: 99, startedLight: true, nowLight: true);

        Assert.Equal(HealthProblem.ExplorerRestarted, v.Problem);
        Assert.Equal(ExitCodes.Abnormal, v.ExitCode);
    }

    [Fact]
    public void Different_taskbar_is_ignored_before_attaching()
    {
        // attachedTaskbar 0 = not attached yet. Exiting here would kill it right after launch
        var v = HealthCheck.Check(true, attachedTaskbar: 0, currentTaskbar: 99, startedLight: true, nowLight: true);
        Assert.True(v.Healthy);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void Theme_change_restarts_after_waiting_2_seconds(bool started, bool now)
    {
        var v = HealthCheck.Check(true, 10, 10, started, now);

        Assert.Equal(HealthProblem.ThemeChanged, v.Problem);
        Assert.Equal(ExitCodes.RestartRequested, v.ExitCode);
        Assert.Equal(TimeSpan.FromSeconds(2), v.SettleDelay);   // launching before the colours finish changing locks in the wrong colours
    }

    [Fact]
    public void Display_scale_change_restarts_after_waiting()
    {
        var v = HealthCheck.Check(true, 10, 10, true, true, startedDpi: 192, nowDpi: 168);
        Assert.Equal(HealthProblem.DpiChanged, v.Problem);
        Assert.Equal(ExitCodes.RestartRequested, v.ExitCode);
        Assert.Equal(TimeSpan.FromSeconds(2), v.SettleDelay);
    }

    [Theory]
    [InlineData(192u, 144u, 144u, false)]   // fitted to the new scale while typing: the restart still has to come
    [InlineData(192u, 192u, 144u, false)]   // the scale is back, the pill still fitted to the one in between
    [InlineData(192u, 192u, 192u, true)]
    [InlineData(192u, 0u, 144u, true)]      // no taskbar right now
    public void A_pill_fitted_while_typing_is_laid_out_again(uint started, uint now, uint laidOut, bool healthy)
        => Assert.Equal(healthy, HealthCheck.Check(true, 10, 10, true, true, started, now, laidOut).Healthy);

    [Theory]
    [InlineData(0u, 168u)]   // DPI unknown at start (no taskbar yet) — nothing to compare
    [InlineData(192u, 0u)]   // taskbar momentarily gone — the Explorer check handles that
    [InlineData(192u, 192u)]
    public void Unknown_or_same_scale_is_healthy(uint started, uint now)
        => Assert.True(HealthCheck.Check(true, 10, 10, true, true, started, now).Healthy);

    [Fact]
    public void Window_gone_takes_precedence_over_theme_change()
    {
        // Even if both apply, a missing window comes first
        var v = HealthCheck.Check(windowAlive: false, 10, 99, startedLight: true, nowLight: false);
        Assert.Equal(HealthProblem.WindowGone, v.Problem);
    }

    [Theory]
    [InlineData(ExitCodes.UserQuit, false)]
    [InlineData(ExitCodes.Abnormal, true)]
    [InlineData(ExitCodes.RestartRequested, true)]
    [InlineData(ExitCodes.AlreadyRunning, false)]
    [InlineData(-1073741189, true)]   // 0xC000027B — died from an exception WinUI couldn't handle
    [InlineData(1, true)]
    public void Relaunches_except_when_quit_or_already_running(int code, bool relaunch)
        => Assert.Equal(relaunch, ExitCodes.ShouldRelaunch(code));
}
