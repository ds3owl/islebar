using IsleBar.Core.SystemWatch;
using Xunit;

namespace IsleBar.Core.Tests;

/// <summary>
/// A copy masked because a password manager made it stays masked when Windows reports the same text again
/// (on-screen check 12-27: the six digits showed in clear when the program that copied them closed).
/// </summary>
public sealed class MaskedCopyTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_same_text_reported_again_stays_masked_each_time(bool owned)
    {
        var masked = new MaskedCopy();
        masked.Remember("715204");

        Assert.True(masked.StillMasked("715204", owned));
        Assert.True(masked.StillMasked("715204", owned));   // the program exits, then a clipboard tool writes it once more
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Other_text_is_shown_and_ends_the_remembering(bool owned)
    {
        var masked = new MaskedCopy();
        masked.Remember("715204");

        Assert.False(masked.StillMasked("a line from a page", owned));
        Assert.False(masked.StillMasked("715204", owned));   // copied again later from somewhere else: an ordinary copy, as before
    }

    [Theory]
    [InlineData("715204 ")]
    [InlineData("71520")]
    [InlineData("7152040")]
    public void Text_that_only_looks_alike_is_other_text(string other)
    {
        var masked = new MaskedCopy();
        masked.Remember("715204");

        Assert.False(masked.StillMasked(other, owned: false));
    }

    [Fact]
    public void Nothing_is_masked_before_anything_was_remembered()
    {
        var masked = new MaskedCopy();

        Assert.False(masked.StillMasked("715204", owned: false));
        Assert.False(masked.StillMasked("715204", owned: true));
        Assert.False(masked.StillMasked(null, owned: false));
        Assert.False(masked.StillMasked(string.Empty, owned: false));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void A_masked_copy_without_text_remembers_nothing(string? text)
    {
        var masked = new MaskedCopy();
        masked.Remember("715204");
        masked.Remember(text);   // the password manager copied a picture or files, or emptied the clipboard

        Assert.False(masked.StillMasked("715204", owned: false));
        Assert.False(masked.StillMasked(text, owned: false));
    }

    [Fact]
    public void A_picture_or_files_copied_afterwards_end_the_remembering()
    {
        var masked = new MaskedCopy();
        masked.Remember("715204");

        Assert.False(masked.StillMasked(null, owned: true));   // no text on the clipboard now
        Assert.False(masked.StillMasked("715204", owned: false));
    }

    [Fact]
    public void Forget_ends_the_remembering()
    {
        var masked = new MaskedCopy();
        masked.Remember("715204");
        masked.Forget();

        Assert.False(masked.StillMasked("715204", owned: false));

        masked.RememberUnread();
        masked.Forget();

        Assert.False(masked.StillMasked("715204", owned: false));
    }

    [Fact]
    public void Each_bar_remembers_for_itself()
    {
        var one = new MaskedCopy();
        var other = new MaskedCopy();
        one.Remember("715204");

        Assert.False(other.StillMasked("715204", owned: false));
        Assert.True(one.StillMasked("715204", owned: false));
    }

    // ---- a password manager's copy whose text could not be read (the clipboard could not be opened)

    [Fact]
    public void After_an_unread_masked_copy_the_text_that_nobody_owns_is_masked_and_stays_so()
    {
        var masked = new MaskedCopy();
        masked.RememberUnread();

        Assert.True(masked.StillMasked("715204", owned: false));   // the report when the program exits
        Assert.True(masked.StillMasked("715204", owned: false));
        Assert.True(masked.StillMasked("715204", owned: true));    // a clipboard tool writes it once more
        Assert.False(masked.StillMasked("something else", owned: false));
        Assert.False(masked.StillMasked("715204", owned: false));
    }

    [Fact]
    public void After_an_unread_masked_copy_a_copy_by_a_program_is_an_ordinary_copy()
    {
        var masked = new MaskedCopy();
        masked.RememberUnread();

        Assert.False(masked.StillMasked("a line from a page", owned: true));
        Assert.False(masked.StillMasked("715204", owned: false));   // the unread copy is no longer on the clipboard
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void After_an_unread_masked_copy_a_clipboard_without_text_ends_it(string? text)
    {
        var masked = new MaskedCopy();
        masked.RememberUnread();

        Assert.False(masked.StillMasked(text, owned: false));   // emptied, or a picture
        Assert.False(masked.StillMasked("715204", owned: false));
    }

    [Fact]
    public void A_read_copy_replaces_an_unread_one_and_the_other_way_round()
    {
        var masked = new MaskedCopy();
        masked.RememberUnread();
        masked.Remember("715204");

        Assert.False(masked.StillMasked("something else", owned: false));   // not "the next text nobody owns" any more

        masked.Remember("715204");
        masked.RememberUnread();

        Assert.False(masked.StillMasked("715204", owned: true));   // the known text is forgotten too
    }
}
