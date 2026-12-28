using System.Text;
using System.Text.Json;

namespace IsleBar.Core.SystemWatch;

/// <summary>
/// "Show Windows notifications only on the bar" (user 10-01: a Windows banner and the bar's card arrived together). Windows keeps a
/// per-app "show notification banners" switch (HKCU\…\Notifications\Settings\{app}\ShowBanner); turning it off hides the pop-up but
/// the notification still lands in the notification center — and in the database the bar reads — so it still shows on the bar
/// (measured on PC 10-01). This decides which apps to switch and remembers each app's original value (a ledger) so turning the
/// option off, or quitting the bar, puts every app back exactly as it was.
/// </summary>
public static class ToastBannerPlan
{
    /// <summary>
    /// Apps whose banners still show (<paramref name="current"/>: app → ShowBanner value, null = not set = shown) and aren't in the
    /// ledger yet, with the value to restore later. Apps the user already silenced (0) are left alone and not recorded.
    /// </summary>
    public static IReadOnlyDictionary<string, int?> ToHide(IReadOnlyDictionary<string, int?> current, IReadOnlyDictionary<string, int?> ledger)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(ledger);
        var known = new HashSet<string>(ledger.Keys, StringComparer.OrdinalIgnoreCase);   // registry key names ignore case
        var hide = new Dictionary<string, int?>(StringComparer.OrdinalIgnoreCase);
        foreach (var (app, value) in current)
        {
            if (value != 0 && !known.Contains(app))
            {
                hide[app] = value;
            }
        }

        return hide;
    }

    /// <summary>
    /// Whether to put an app back: only if it is still silenced the way we left it — if the user changed it in Windows Settings
    /// meanwhile, their choice wins.
    /// </summary>
    public static bool ShouldRestore(int? now) => now == 0;

    /// <summary>Ledger file contents (app → original value, null = the value wasn't set).</summary>
    public static string Serialize(IReadOnlyDictionary<string, int?> ledger)
        => JsonSerializer.Serialize(ledger.OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase).ToDictionary(p => p.Key, p => p.Value));

    /// <summary>
    /// Reads a ledger (null = no file yet = empty). False when the file isn't a whole ledger — cut off by a full disk or a power cut,
    /// or something else altogether; <paramref name="ledger"/> then holds the entries before the damage. Broken is not the same as
    /// empty: read as empty, the banners it knew about stayed off for good (review 12-25). See <see cref="Recover"/>.
    /// </summary>
    public static bool TryParse(string? json, out Dictionary<string, int?> ledger)
    {
        ledger = new Dictionary<string, int?>(StringComparer.OrdinalIgnoreCase);
        if (json is null)
        {
            return true;
        }

        try
        {
            var reader = new Utf8JsonReader(Encoding.UTF8.GetBytes(json));
            if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
            {
                return false;
            }

            while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
            {
                var app = reader.GetString()!;
                if (!reader.Read())
                {
                    return false;
                }

                if (reader.TokenType == JsonTokenType.Null)
                {
                    ledger[app] = null;
                }
                else if (reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out var value))
                {
                    ledger[app] = value;
                }
                else
                {
                    return false;
                }
            }

            return reader.TokenType == JsonTokenType.EndObject && !reader.Read();
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)   // InvalidOperation: a name with half an emoji
        {
            return false;
        }
    }

    /// <summary>
    /// A whole ledger again from a broken one: the entries that could still be read, and every other app that is silent now as "wasn't
    /// set" (= shown, Windows' own default). Which of those the person silenced themselves is lost with the file; showing a banner
    /// too many is seen and switched off at once, while a missed message is not seen at all.
    /// </summary>
    public static Dictionary<string, int?> Recover(IReadOnlyDictionary<string, int?> readable, IReadOnlyDictionary<string, int?> current)
    {
        ArgumentNullException.ThrowIfNull(readable);
        ArgumentNullException.ThrowIfNull(current);
        var ledger = new Dictionary<string, int?>(readable, StringComparer.OrdinalIgnoreCase);
        foreach (var (app, value) in current)
        {
            if (value == 0)
            {
                ledger.TryAdd(app, null);
            }
        }

        return ledger;
    }
}
