using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using IsleBar.Core.Localization;

namespace IsleBar.Core.History;

/// <summary>
/// Questions being written that are not in a box right now, kept in a file while the bar restarts itself (another display scale,
/// Explorer restarted). They were only in memory: closing the long-question box let the waiting restart go ahead, and the text went
/// with it a few seconds later (review 12-25).
/// </summary>
/// <param name="Box">Goes back into the input box when typing starts, by the rules of <see cref="TextKeeper"/>.</param>
/// <param name="Compose">Goes back into the long-question box the next time it opens.</param>
public sealed record UnsentText(KeptText? Box, string? Compose)
{
    /// <summary>Writes the file, or removes it when there is nothing to keep. False if it couldn't.</summary>
    public bool Save(string path, DateTimeOffset now)
    {
        try
        {
            var box = string.IsNullOrWhiteSpace(Box?.Text) ? null : Box;
            if (box is null && string.IsNullOrWhiteSpace(Compose))
            {
                File.Delete(path);
            }
            else
            {
                var file = new JsonObject { ["at"] = Stamp(now), ["compose"] = Compose };
                if (box is not null)
                {
                    file["box"] = box.Text;
                    file["mode"] = BarModes.Key(box.Mode);
                    file["boxAt"] = Stamp(box.At);   // its own time: a restart must not make it younger
                }

                File.WriteAllText(path, file.ToJsonString());
            }

            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// What the bar before this one left, once: the file is removed. Both null if there is none, if it can't be read, or if it is
    /// older than <see cref="TextKeeper.Limit"/> or doesn't say when it was written. A restart takes seconds; an older file means
    /// the PC was switched off in between, or the file could not be removed and its text may have been sent long ago.
    /// </summary>
    public static UnsentText Take(string path, DateTimeOffset now)
    {
        var nothing = new UnsentText(null, null);
        try
        {
            if (!File.Exists(path))
            {
                return nothing;
            }

            var json = File.ReadAllText(path);
            try
            {
                File.Delete(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // held by another program for a moment: the text still comes back, and what stays behind is soon too old to count
            }

            if (JsonNode.Parse(json) is not JsonObject saved || ReadTime(saved, "at") is not { } at || !TextKeeper.IsRecent(at, now))
            {
                return nothing;
            }

            var box = Read(saved, "box") is { } text && BarModes.Parse(Read(saved, "mode")) is { } mode && ReadTime(saved, "boxAt") is { } boxAt
                ? new KeptText(text, mode, boxAt)
                : null;
            return new UnsentText(box, Read(saved, "compose"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            return nothing;
        }
    }

    private static string Stamp(DateTimeOffset time) => time.ToString("o", CultureInfo.InvariantCulture);

    private static DateTimeOffset? ReadTime(JsonObject saved, string key)
        => DateTimeOffset.TryParse(Read(saved, key), CultureInfo.InvariantCulture, DateTimeStyles.None, out var time) ? time : null;

    private static string? Read(JsonObject saved, string key)
        => saved[key] is JsonValue value && value.TryGetValue<string>(out var text) && !string.IsNullOrWhiteSpace(text) ? text : null;
}
