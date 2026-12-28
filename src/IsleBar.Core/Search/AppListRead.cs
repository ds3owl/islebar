namespace IsleBar.Core.Search;

/// <summary>
/// What a read of the Start menu's app list is worth, and when the next one is due. Windows always has some apps: a list that comes back
/// empty is a failed read. It used to count as a good one, and file search showed no app for two minutes.
/// </summary>
public static class AppListRead
{
    /// <summary>A good list is read again after this long (an app may have been installed).</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(2);

    /// <summary>A failed read is tried again after this long: soon, but not on every key.</summary>
    public static readonly TimeSpan RetryAfter = TimeSpan.FromSeconds(30);

    /// <param name="count">How many apps the read gave. Null = it failed with an error.</param>
    public static bool IsGood(int? count) => count > 0;

    /// <summary>How long until the list is read again, counted from the end of this read.</summary>
    /// <param name="count">See <see cref="IsGood"/>.</param>
    public static TimeSpan NextIn(int? count) => IsGood(count) ? MaxAge : RetryAfter;
}
