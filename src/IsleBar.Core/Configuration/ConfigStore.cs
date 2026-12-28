using System.Text.Json;
using System.Text.Json.Nodes;

namespace IsleBar.Core.Configuration;

/// <summary>
/// Reads/writes the settings file. A port of the Python version's <c>_read_cfg</c>/<c>_write_cfg</c>
/// with cross-process locking added (the search bar, islebar push and the supervisor all use it).
///
/// Rules
///  - Broken JSON, text in it that can't be decoded, or JSON that is not an object → all defaults. Before the first save over it, the
///    broken file is kept as <c>islebar.json.broken-yyyyMMdd-HHmmss</c> — otherwise that save replaced every setting and the history
///    with defaults for good (found in a corrupted-file test 10-01).
///  - Defaults handed out because the file couldn't be used never replace what is in it: <see cref="Save"/> then writes only what
///    was changed on them (<see cref="IsleBarSettings.LastInFile"/>).
///  - If one key has the wrong type, only that key falls back to default; the rest are kept.
///  - Keys we do not know are preserved as-is.
///  - Saving is lock → temp file → atomic swap. No half-written file is ever left behind.
/// </summary>
public sealed class ConfigStore
{
    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly JsonDocumentOptions ReadOptions = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip,
    };

    private readonly object _gate = new();

    public ConfigStore(string path)
    {
        Path = path ?? throw new ArgumentNullException(nameof(path));
        LockPath = path + ".lock";
    }

    public string Path { get; }

    private string LockPath { get; }

    /// <summary>How long to wait for the lock. We do not get stuck here even if another process dies.</summary>
    public TimeSpan LockTimeout { get; init; } = TimeSpan.FromSeconds(3);

    /// <summary>
    /// Settings read from the file and shape-checked. Defaults on failure — which then know that they are only that. The mark is on
    /// the settings and not on the store: the model list check reading through the same store lifted it from the bar's defaults, or
    /// put it on the bar's real settings (review 12-25).
    /// </summary>
    public IsleBarSettings Load()
    {
        lock (_gate)
        {
            var settings = SettingsCodec.FromJson(ReadRawNoLock(out var broken, out var unreadable));
            settings.HoldsDefaultsForUnreadableFile = unreadable;
            settings.LastInFile = broken || unreadable ? settings.Clone() : null;
            return settings;
        }
    }

    /// <summary>The settings, or null when the file exists but can't be read right now (locked, no access).</summary>
    public IsleBarSettings? TryLoad() => Load() is { HoldsDefaultsForUnreadableFile: false } settings ? settings : null;

    /// <summary>The file's raw JSON object. Empty object if missing or broken.</summary>
    public JsonObject LoadRaw()
    {
        lock (_gate)
        {
            return ReadRawNoLock(out _, out _);
        }
    }

    private JsonObject ReadRawNoLock(out bool broken, out bool unreadable)
    {
        broken = false;
        unreadable = false;
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                using var stream = new FileStream(Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                var node = JsonNode.Parse(stream, documentOptions: ReadOptions);
                broken = node is not JsonObject;
                if (node is JsonObject obj)
                {
                    Touch(obj);   // a repeated key or undecodable text only throws when first used — find out here, nested ones too (review 10-03, 11-03, 12-25)
                    return obj;
                }

                return [];
            }
            catch (FileNotFoundException) { return []; }
            catch (DirectoryNotFoundException) { return []; }
            catch (JsonException) { broken = true; return []; }          // broken JSON → defaults
            catch (ArgumentException) { broken = true; return []; }      // a key written twice (hand edit) — crashed at start before
            catch (InvalidOperationException) { broken = true; return []; }   // text in another code page, half of an emoji (review 12-25)
            catch (IOException) when (attempt < 10)        // collided with the swap at that instant, or briefly locked (up to ~0.5 s)
            {
                Thread.Sleep(attempt < 4 ? 20 : 80);
            }
            catch (IOException) { unreadable = true; return []; }
            catch (UnauthorizedAccessException) { unreadable = true; return []; }
        }
    }

    /// <summary>Saves the settings (unknown keys preserved). True on success.</summary>
    public bool Save(IsleBarSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (settings.LastInFile is { } before)
        {
            // these are only the defaults we fell back to: what was changed on them goes into the file, the rest of it stays
            if (!Update(current => SettingsCodec.ApplyChanges(settings, before, current)))
            {
                return false;   // still locked — the change goes with the next save
            }

            settings.LastInFile = null;
            settings.LastInFile = settings.Clone();
            return true;
        }

        return Update(current =>
        {
            SettingsCodec.Apply(settings, current);
            return true;
        });
    }

    /// <summary>
    /// Does read → modify → write within a single lock. Even when called from several places at once
    /// they do not overwrite each other's changes. If <paramref name="mutate"/> returns false, nothing is written and true is returned.
    /// </summary>
    public bool Update(Func<JsonObject, bool> mutate)
    {
        ArgumentNullException.ThrowIfNull(mutate);
        lock (_gate)
        {
            using var fileLock = FileLock.Acquire(LockPath, LockTimeout);
            var raw = ReadRawNoLock(out var broken, out var unreadable);
            if (unreadable)
            {
                return false;   // couldn't read it: writing now would replace every setting with the defaults (review 10-03)
            }

            if (!mutate(raw))
            {
                return true;
            }

            if (broken && !KeepBrokenCopy())
            {
                return false;   // it would be gone for good (review 12-25)
            }

            return WriteAtomic(raw);
        }
    }

    /// <summary>Strongly typed version of <see cref="Update(Func{JsonObject,bool})"/>.</summary>
    public bool Update(Func<IsleBarSettings, bool> mutate)
    {
        ArgumentNullException.ThrowIfNull(mutate);
        return Update(raw =>
        {
            var settings = SettingsCodec.FromJson(raw);
            if (!mutate(settings))
            {
                return false;
            }

            SettingsCodec.Apply(settings, raw);
            return true;
        });
    }

    /// <summary>Copies a broken settings file aside before it's overwritten, so a hand edit gone wrong can be recovered. False = no copy.</summary>
    private bool KeepBrokenCopy()
    {
        try
        {
            File.Copy(Path, Path + ".broken-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture), overwrite: true);
            return true;
        }
        catch (FileNotFoundException)
        {
            return true;   // removed just now: nothing left to keep
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private bool WriteAtomic(JsonObject raw)
    {
        var dir = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(Path))!;
        var tmp = System.IO.Path.Combine(dir, System.IO.Path.GetFileName(Path) + ".tmp-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            Directory.CreateDirectory(dir);
            var text = raw.ToJsonString(WriteOptions);
            using (var stream = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(stream, new System.Text.UTF8Encoding(false)))
            {
                writer.Write(text);
                writer.Flush();
                stream.Flush(flushToDisk: true);   // so no half-written file is left even if power is lost
            }

            // atomic swap; a reader without delete sharing (a sync client, antivirus) can hold the file for a moment — retry briefly
            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    File.Move(tmp, Path, overwrite: true);
                    return true;
                }
                catch (Exception ex) when (attempt < 10 && ex is IOException or UnauthorizedAccessException)
                {
                    Thread.Sleep(attempt < 4 ? 20 : 60);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            try { File.Delete(tmp); } catch (IOException) { /* fine if it cannot be deleted */ }
            catch (UnauthorizedAccessException) { /* ignore */ }
            return false;
        }
    }

    /// <summary>Walks every nested object and reads every text, so a key written twice or text that can't be decoded anywhere throws now,
    /// inside Load's catch, instead of at first use (a repeated key inside "values" crashed the bar at start, in a loop — review 11-03;
    /// so did a path written back in another code page — review 12-25).</summary>
    private static void Touch(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var (_, child) in obj)
                {
                    Touch(child);
                }

                break;
            case JsonArray array:
                foreach (var child in array)
                {
                    Touch(child);
                }

                break;
            case JsonValue value:
                value.TryGetValue<string>(out _);
                break;
        }
    }
}
