using IsleBar.Core.Ui;
using Xunit;

namespace IsleBar.Core.Tests;

public class AntigravityMarkTests
{
    private static string Install(TempDir dir, string folder, params string[] files)
    {
        var media = Path.Combine(dir.Path, folder, "resources", "app", "out", "media");
        Directory.CreateDirectory(media);
        foreach (var f in files)
        {
            File.WriteAllText(Path.Combine(media, f), "<svg/>");
        }

        return Path.Combine(dir.Path, folder);
    }

    [Fact]
    public void Picks_the_theme_variant_from_the_first_install_that_has_it()
    {
        using var dir = new TempDir();
        var empty = Install(dir, "Antigravity", "code-icon.svg");
        var ide = Install(dir, "Antigravity IDE", "jetski-logo-black.svg", "jetski-logo-white.svg");

        var roots = new[] { Path.Combine(dir.Path, "missing"), empty, ide };
        Assert.Equal(Path.Combine(ide, "resources", "app", "out", "media", "jetski-logo-black.svg"), AntigravityMark.Find(roots, light: true));
        Assert.Equal(Path.Combine(ide, "resources", "app", "out", "media", "jetski-logo-white.svg"), AntigravityMark.Find(roots, light: false));
    }

    [Fact]
    public void Not_installed_gives_null()
    {
        using var dir = new TempDir();
        var other = Install(dir, "Antigravity IDE", "antigravity-gradient-logo.svg");
        Assert.Null(AntigravityMark.Find([other], light: true));
        Assert.Null(AntigravityMark.Find([], light: false));
    }

    [Fact]
    public void Default_roots_cover_per_user_and_all_users_installs()
    {
        var roots = AntigravityMark.DefaultRoots(@"C:\Users\me\AppData\Local", @"C:\Program Files");
        Assert.Contains(Path.Combine(@"C:\Users\me\AppData\Local", "Programs", "Antigravity IDE"), roots);
        Assert.Contains(Path.Combine(@"C:\Program Files", "Antigravity IDE"), roots);
    }
}
