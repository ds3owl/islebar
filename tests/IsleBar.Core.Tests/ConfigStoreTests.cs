using System.Text.Json.Nodes;
using IsleBar.Core.Configuration;
using Xunit;

namespace IsleBar.Core.Tests;

public sealed class ConfigStoreTests
{
    [Fact]
    public void Missing_file_gives_defaults()
    {
        using var dir = new TempDir();
        var settings = new ConfigStore(dir.File("islebar.json")).Load();

        Assert.Equal("auto", settings.Lang);
        Assert.Equal("auto", settings.Values.Perm);         // fresh installs start on auto (10-01); the owner's file keeps bypass
        Assert.Equal("new", settings.Values.Session);
        Assert.Equal("default", settings.Values.Model);
        Assert.Equal("default", settings.Values.Effort);
        Assert.False(settings.Values.Rc);
        Assert.True(settings.Files);
        Assert.Equal("", settings.Folder);
        Assert.Empty(settings.History);
        Assert.Equal(LaunchOptionDefs.DefaultQuick, settings.Quick);
        Assert.Equal(LaunchOptionDefs.DefaultModels, settings.Models);
        Assert.Equal(0, settings.ModelsChecked);
    }

    [Theory]
    [InlineData("{ this is not JSON")]
    [InlineData("")]
    [InlineData("[1, 2, 3]")]          // JSON but not an object
    [InlineData("\"just a string\"")]
    [InlineData("null")]
    [InlineData("{ \"lang\": \"ko\", \"lang\": \"en\" }")]                                  // a key written twice (hand edit)
    [InlineData("{ \"values\": { \"model\": \"opus\", \"model\": \"sonnet\" } }")]       // twice inside "values" — crashed at start (11-03)
    public void Broken_JSON_gives_defaults_and_keeps_the_file(string content)
    {
        using var dir = new TempDir();
        var path = dir.File("islebar.json");
        File.WriteAllText(path, content);

        var settings = new ConfigStore(path).Load();

        Assert.Equal("auto", settings.Lang);
        Assert.Equal("auto", settings.Values.Perm);
        Assert.True(File.Exists(path));                     // never delete the user's file
        Assert.Equal(content, File.ReadAllText(path));
    }

    [Fact]
    public void Saving_over_a_broken_file_keeps_a_copy_of_it_first()
    {
        // A truncated settings file used to be replaced by defaults on the bar's first save — history and all gone (10-01).
        using var dir = new TempDir();
        var path = dir.File("islebar.json");
        const string broken = "{ \"drop_command\": \"pythonw send.py\", \"history\": [\"hello";
        File.WriteAllText(path, broken);
        var store = new ConfigStore(path);

        Assert.True(store.Update(s => { s.Lang = "ko"; return true; }));

        var copy = Assert.Single(Directory.GetFiles(Path.GetDirectoryName(path)!, "islebar.json.broken-*"));
        Assert.Equal(broken, File.ReadAllText(copy));
        Assert.Equal("ko", store.Load().Lang);

        // Once the file is valid again, later saves don't make more copies
        Assert.True(store.Update(s => { s.Lang = "en"; return true; }));
        Assert.Single(Directory.GetFiles(Path.GetDirectoryName(path)!, "islebar.json.broken-*"));
    }

    [Fact]
    public void Only_keys_with_wrong_type_fall_back_and_the_rest_survive()
    {
        using var dir = new TempDir();
        var path = dir.File("islebar.json");
        File.WriteAllText(path, """
        {
          "lang": 42,
          "folder": "/home/ubuntu",
          "files": "yes",
          "history": "a string where a list belongs",
          "quick": [1, 2, "model"],
          "models_checked": "yesterday",
          "values": { "session": true, "perm": "plan", "rc": 1, "effort": "high" }
        }
        """);

        var settings = new ConfigStore(path).Load();

        Assert.Equal("auto", settings.Lang);                 // number → default
        Assert.Equal("/home/ubuntu", settings.Folder);       // survives
        Assert.True(settings.Files);                         // "yes" isn't a bool → default
        Assert.Empty(settings.History);                      // not a list → default
        Assert.Equal(["model"], settings.Quick);             // only strings are kept
        Assert.Equal(0, settings.ModelsChecked);
        Assert.Equal("new", settings.Values.Session);        // true isn't a string → default
        Assert.Equal("plan", settings.Values.Perm);          // survives
        Assert.False(settings.Values.Rc);                    // 1 isn't a bool → default
        Assert.Equal("high", settings.Values.Effort);        // survives
    }

    [Fact]
    public void Value_not_in_choices_gives_default()
    {
        using var dir = new TempDir();
        var path = dir.File("islebar.json");
        File.WriteAllText(path, """
        { "lang": "sv", "values": { "perm": "nope", "session": "restart", "effort": "turbo" } }
        """);

        var settings = new ConfigStore(path).Load();

        Assert.Equal("auto", settings.Lang);
        Assert.Equal("auto", settings.Values.Perm);     // a weird permission value falls back to the default, not "add no argument"
        Assert.Equal("new", settings.Values.Session);
        Assert.Equal("default", settings.Values.Effort);
    }

    [Fact]
    public void Effort_levels_an_agent_listed_are_kept()
    {
        using var dir = new TempDir();
        var path = dir.File("islebar.json");
        File.WriteAllText(path, """
        { "values": { "effort": "xhigh" }, "codex_values": { "effort": "hyper" },
          "agent_efforts": { "codex": { "gpt-9": ["low", "hyper"] } } }
        """);

        var settings = new ConfigStore(path).Load();

        Assert.Equal("xhigh", settings.Values.Effort);        // Claude's new level (claude --help, 12-02)
        Assert.Equal("hyper", settings.CodexValues.Effort);   // a level Codex itself listed
    }

    [Fact]
    public void Known_language_code_is_kept()
    {
        using var dir = new TempDir();
        var path = dir.File("islebar.json");
        File.WriteAllText(path, """{ "lang": "zht" }""");

        Assert.Equal("zht", new ConfigStore(path).Load().Lang);
    }

    [Fact]
    public void Unknown_keys_are_preserved_on_save()
    {
        using var dir = new TempDir();
        var path = dir.File("islebar.json");
        File.WriteAllText(path, """
        { "lang": "ko", "setting_added_later": { "nested": [1, 2, 3] }, "theme": "dark" }
        """);

        var store = new ConfigStore(path);
        var settings = store.Load();
        settings.Folder = "/tmp/new folder";
        Assert.True(store.Save(settings));

        var raw = store.LoadRaw();
        Assert.Equal("dark", (string?)raw["theme"]);
        Assert.Equal(3, raw["setting_added_later"]!["nested"]!.AsArray().Count);
        Assert.Equal("/tmp/new folder", (string?)raw["folder"]);
        Assert.Equal("ko", (string?)raw["lang"]);
    }

    [Fact]
    public void Saved_values_read_back_unchanged()
    {
        using var dir = new TempDir();
        var path = dir.File("islebar.json");
        var store = new ConfigStore(path);

        var written = new IsleBarSettings
        {
            Lang = "ja",
            Folder = @"C:\Users\me\Desktop",
            Files = false,
            History = ["first question", "second question"],
            Quick = ["perm", "effort"],
            Models = ["opus", "fable"],
            ModelsChecked = 1_759_000_000,
            Values = new LaunchOptions { Session = "resume", Model = "opus", Effort = "max", Perm = "plan", Rc = true },
        };
        Assert.True(store.Save(written));

        var read = store.Load();
        Assert.Equal("ja", read.Lang);
        Assert.Equal(@"C:\Users\me\Desktop", read.Folder);
        Assert.False(read.Files);
        Assert.Equal(["first question", "second question"], read.History);
        Assert.Equal(["perm", "effort"], read.Quick);
        Assert.Equal(["opus", "fable"], read.Models);
        Assert.Equal(1_759_000_000, read.ModelsChecked);
        Assert.Equal("resume", read.Values.Session);
        Assert.Equal("opus", read.Values.Model);
        Assert.Equal("max", read.Values.Effort);
        Assert.Equal("plan", read.Values.Perm);
        Assert.True(read.Values.Rc);
    }

    [Fact]
    public void Korean_is_written_unescaped()
    {
        using var dir = new TempDir();
        var path = dir.File("islebar.json");
        var store = new ConfigStore(path);
        var settings = store.Load();
        settings.History = ["작업표시줄 검색창 만들어 줘"];
        Assert.True(store.Save(settings));

        Assert.Contains("작업표시줄 검색창 만들어 줘", File.ReadAllText(path), StringComparison.Ordinal);
    }

    [Fact]
    public void Migrates_legacy_flags_setting()
    {
        using var dir = new TempDir();
        var path = dir.File("islebar.json");
        File.WriteAllText(path, """{ "flags": ["--remote-control", "--resume"] }""");

        var store = new ConfigStore(path);
        var settings = store.Load();
        Assert.True(settings.Values.Rc);
        Assert.Equal("resume", settings.Values.Session);

        Assert.True(store.Save(settings));
        Assert.Null(store.LoadRaw()["flags"]);       // migrated, so removed
    }

    [Fact]
    public void Flags_are_ignored_when_values_exist()
    {
        using var dir = new TempDir();
        var path = dir.File("islebar.json");
        File.WriteAllText(path, """
        { "flags": ["--remote-control"], "values": { "rc": false, "session": "continue" } }
        """);

        var settings = new ConfigStore(path).Load();
        Assert.False(settings.Values.Rc);
        Assert.Equal("continue", settings.Values.Session);
    }

    [Fact]
    public void History_over_50_keeps_only_the_most_recent()
    {
        using var dir = new TempDir();
        var path = dir.File("islebar.json");
        var arr = new JsonArray();
        for (var i = 0; i < 70; i++)
        {
            arr.Add((JsonNode)$"question {i}");
        }

        File.WriteAllText(path, new JsonObject { ["history"] = arr }.ToJsonString());

        var history = new ConfigStore(path).Load().History;
        Assert.Equal(50, history.Count);
        Assert.Equal("question 20", history[0]);
        Assert.Equal("question 69", history[^1]);
    }

    [Fact]
    public void Concurrent_saves_from_many_threads_do_not_corrupt_the_file()
    {
        using var dir = new TempDir();
        var path = dir.File("islebar.json");
        var store = new ConfigStore(path);

        // Each thread adds a key with its own name — all must survive at the end (meaning read-modify-write never overlapped)
        const int threads = 8;
        const int rounds = 25;
        var failures = 0;
        Parallel.For(0, threads, t =>
        {
            for (var r = 0; r < rounds; r++)
            {
                var ok = store.Update(raw =>
                {
                    raw[$"thread{t}"] = r;
                    return true;
                });
                if (!ok)
                {
                    Interlocked.Increment(ref failures);
                }
            }
        });

        Assert.Equal(0, failures);
        var raw = store.LoadRaw();
        for (var t = 0; t < threads; t++)
        {
            Assert.Equal(rounds - 1, (int?)raw[$"thread{t}"]);
        }
    }

    [Fact]
    public async Task Concurrent_save_and_load_never_sees_broken_settings()
    {
        using var dir = new TempDir();
        var path = dir.File("islebar.json");
        var store = new ConfigStore(path);
        var seed = store.Load();
        seed.Lang = "ko";
        Assert.True(store.Save(seed));

        var stop = false;
        var writer = Task.Run(() =>
        {
            var n = 0;
            while (!Volatile.Read(ref stop))
            {
                store.Update(s =>
                {
                    s.History = [$"question {n++}"];
                    return true;
                });
            }
        });

        // Keep reading while writing. Thanks to the atomic swap "ko" must always be visible (falling back to the default "auto" means a half-written file was read).
        var reads = 0;
        for (var i = 0; i < 400; i++)
        {
            Assert.Equal("ko", store.Load().Lang);
            reads++;
        }

        Volatile.Write(ref stop, true);
        await writer.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(400, reads);
    }

    [Fact]
    public void No_temp_files_remain_after_saving()
    {
        using var dir = new TempDir();
        var path = dir.File("islebar.json");
        var store = new ConfigStore(path);
        for (var i = 0; i < 5; i++)
        {
            Assert.True(store.Save(store.Load()));
        }

        Assert.Empty(Directory.GetFiles(dir.Path, "*.tmp-*"));
        Assert.Empty(Directory.GetFiles(dir.Path, "*.lock"));   // DeleteOnClose
    }

    [Fact]
    public void Update_returning_false_does_not_write()
    {
        using var dir = new TempDir();
        var path = dir.File("islebar.json");
        var store = new ConfigStore(path);

        Assert.True(store.Update((IsleBarSettings s) =>
        {
            s.Lang = "de";
            return false;
        }));

        Assert.False(File.Exists(path));
    }

    [Fact]
    public void Creates_missing_folder_when_saving()
    {
        using var dir = new TempDir();
        var path = Path.Combine(dir.Path, "deep", "folder", "islebar.json");
        var store = new ConfigStore(path);
        Assert.True(store.Save(store.Load()));
        Assert.True(File.Exists(path));
    }

    // ---------------- A file that can't be used (review 12-25: S-3, C-1, C-2) ----------------

    /// <summary>The settings a start gets while another program holds the file (a backup, an antivirus).</summary>
    private static IsleBarSettings LoadWhileLocked(ConfigStore store)
    {
        using (new FileStream(store.Path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            return store.Load();
        }
    }

    private static string[] BrokenCopies(TempDir dir) => Directory.GetFiles(dir.Path, "islebar.json.broken-*");

    /// <summary>Text saved in another code page, or half of an emoji: the JSON parses, and only reading the text throws.</summary>
    [Theory]
    [InlineData("{ \"lang\": \"ko\", \"folder\": \"C:/\u00C7\u00D1\u00B1\u00DB\" }")]              // Korean in CP949, as Set-Content writes it
    [InlineData("{ \"lang\": \"ko\", \"history\": [\"a\", \"\\ud83d\"] }")]
    [InlineData("{ \"lang\": \"ko\", \"values\": { \"model\": \"\\ud83d\" } }")]
    [InlineData("{ \"lang\": \"ko\", \"added_later\": { \"x\": \"\u00C7\u00D1\" } }")]             // a key we don't know
    [InlineData("{ \"lang\": \"ko\", \"\u00C7\u00D1\": 1 }")]                                   // in a key's name
    public void Wrongly_encoded_text_is_a_broken_file_and_not_a_crash(string latin1)
    {
        using var dir = new TempDir();
        var path = dir.File("islebar.json");
        var bytes = System.Text.Encoding.Latin1.GetBytes(latin1);
        File.WriteAllBytes(path, bytes);
        var store = new ConfigStore(path);

        var settings = store.Load();
        Assert.Equal("auto", settings.Lang);
        Assert.Equal("", settings.Folder);
        Assert.NotNull(store.TryLoad());
        Assert.Equal(bytes, File.ReadAllBytes(path));

        settings.Lang = "ja";
        Assert.True(store.Save(settings));
        Assert.Equal("ja", store.Load().Lang);
        Assert.Equal(bytes, File.ReadAllBytes(Assert.Single(BrokenCopies(dir))));
    }

    [Fact]
    public void A_broken_file_that_cannot_be_copied_aside_is_not_overwritten()
    {
        using var dir = new TempDir();
        var path = dir.File("islebar.json");
        const string broken = "{ \"history\": [\"hello";
        File.WriteAllText(path, broken);
        for (var i = 0; i < 60; i++)   // a folder in the place of every copy of the next minute
        {
            Directory.CreateDirectory(path + ".broken-" + DateTime.Now.AddSeconds(i).ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture));
        }

        Assert.False(new ConfigStore(path).Update((IsleBarSettings s) => { s.Lang = "ko"; return true; }));
        Assert.Equal(broken, File.ReadAllText(path));
    }

    [Fact]
    public void A_number_too_big_to_write_back_gives_the_default()
    {
        using var dir = new TempDir();
        var path = dir.File("islebar.json");
        File.WriteAllText(path, """{ "lang": "ko", "models_checked": 1e999 }""");
        var store = new ConfigStore(path);

        var settings = store.Load();
        Assert.Equal(0, settings.ModelsChecked);
        Assert.True(store.Save(settings));
        Assert.Equal("ko", store.Load().Lang);
    }

    [Fact]
    public void A_change_made_on_stand_in_defaults_is_saved_and_nothing_else()
    {
        using var dir = new TempDir();
        var path = dir.File("islebar.json");
        File.WriteAllText(path, """
        { "lang": "ko", "agent": "codex", "history": ["a", "b"], "modes_off": ["web"], "added_later": { "x": 1 },
          "values": { "session": "resume", "model": "opus", "effort": "high", "perm": "bypass", "rc": false } }
        """);
        var store = new ConfigStore(path);
        var settings = LoadWhileLocked(store);
        Assert.Equal("auto", settings.Lang);

        settings.Values.Rc = true;
        settings.Files = false;
        Assert.True(store.Save(settings));

        var read = store.Load();
        Assert.False(read.Files);
        Assert.True(read.Values.Rc);
        Assert.Equal("ko", read.Lang);
        Assert.Equal("codex", read.Agent);
        Assert.Equal(["a", "b"], read.History);
        Assert.Equal(["web"], read.ModesOff);
        Assert.Equal(("resume", "opus", "high", "bypass"), (read.Values.Session, read.Values.Model, read.Values.Effort, read.Values.Perm));
        Assert.Equal(1, (int?)store.LoadRaw()["added_later"]!["x"]);

        settings.Files = true;   // back to the default: that is a change too
        Assert.True(store.Save(settings));
        Assert.True(store.Load().Files);
        Assert.True(store.Load().Values.Rc);
        Assert.Equal("ko", store.Load().Lang);
    }

    [Fact]
    public void A_change_made_during_the_lock_is_saved_by_the_next_save_that_works()
    {
        using var dir = new TempDir();
        var path = dir.File("islebar.json");
        const string json = """{ "lang": "ko", "history": ["a"] }""";
        File.WriteAllText(path, json);
        var store = new ConfigStore(path) { LockTimeout = TimeSpan.FromMilliseconds(100) };
        IsleBarSettings settings;
        using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            settings = store.Load();
            settings.StyleGlass = true;
            Assert.False(store.Save(settings));
        }

        Assert.Equal(json, File.ReadAllText(path));
        settings.AudioBars = true;
        Assert.True(store.Save(settings));

        var read = store.Load();
        Assert.True(read.StyleGlass);
        Assert.True(read.AudioBars);
        Assert.Equal("ko", read.Lang);
        Assert.Equal(["a"], read.History);
    }

    [Fact]
    public void Someone_elses_read_neither_lifts_nor_sets_the_protection()
    {
        using var dir = new TempDir();
        var path = dir.File("islebar.json");
        File.WriteAllText(path, """{ "lang": "ko", "history": ["a"] }""");
        var store = new ConfigStore(path);

        var standIn = LoadWhileLocked(store);
        Assert.Equal("ko", store.Load().Lang);    // another part of the app reads through the same store once it can
        standIn.Files = false;
        store.Save(standIn);
        Assert.Equal("ko", store.Load().Lang);
        Assert.Equal(["a"], store.Load().History);

        var real = store.Load();
        LoadWhileLocked(store);                   // …or while it can't: the settings read before are still the real ones
        real.Lang = "ja";
        Assert.True(store.Save(real));
        Assert.Equal("ja", store.Load().Lang);
    }

    [Fact]
    public void Lists_in_the_file_keep_what_stand_in_defaults_never_saw()
    {
        using var dir = new TempDir();
        var path = dir.File("islebar.json");
        File.WriteAllText(path, """
        { "history": ["a", "b"], "recent_folders": ["C:/one", "C:/two"],
          "custom_agents": [{ "id": "custom-1", "name": "OpenCode", "command": "opencode {prompt}" }],
          "agent_values": { "antigravity": { "perm": "bypass", "model": "default", "session": "continue", "effort": "default", "rc": false } } }
        """);
        var store = new ConfigStore(path);
        var settings = LoadWhileLocked(store);

        settings.History = ["c"];
        settings.RecentFolders = ["C:/new"];
        settings.CustomAgents.Add(new CustomAgent { Id = "custom-1", Name = "Aider", Command = "aider" });
        settings.Agent = Launch.AgentKind.Antigravity;
        settings.ValuesFor(settings.Agent).Rc = true;   // created on this first look, with the defaults for the rest
        Assert.True(store.Save(settings));
        settings.CustomAgents[0].Name = "Aider 2";
        Assert.True(store.Save(settings));

        var read = store.Load();
        Assert.Equal(["a", "b", "c"], read.History);
        Assert.Equal(["C:/new", "C:/one", "C:/two"], read.RecentFolders);
        Assert.Equal("OpenCode", Assert.Single(read.CustomAgents).Name);
        Assert.Equal(Launch.AgentKind.Antigravity, read.Agent);
        var values = read.ValuesFor(read.Agent);
        Assert.Equal(("bypass", "continue", true), (values.Perm, values.Session, values.Rc));
    }

    [Fact]
    public void An_agent_added_on_stand_in_defaults_is_saved_when_the_file_has_none()
    {
        using var dir = new TempDir();
        var path = dir.File("islebar.json");
        File.WriteAllText(path, """{ "lang": "ko" }""");
        var store = new ConfigStore(path);
        var settings = LoadWhileLocked(store);

        settings.CustomAgents.Add(new CustomAgent { Id = "custom-1" });
        settings.Agent = "custom-1";
        Assert.True(store.Save(settings));
        settings.CustomAgents[0].Name = "Aider";
        Assert.True(store.Save(settings));

        var read = store.Load();
        Assert.Equal("Aider", Assert.Single(read.CustomAgents).Name);
        Assert.Equal("custom-1", read.Agent);
        Assert.Equal("ko", read.Lang);
    }

    [Fact]
    public void A_file_repaired_while_the_bar_runs_is_not_replaced_by_the_defaults()
    {
        using var dir = new TempDir();
        var path = dir.File("islebar.json");
        File.WriteAllText(path, "{ \"lang\": \"ko\", \"history\": [\"a\"");   // half written by a sync client, or a hand edit
        var store = new ConfigStore(path);
        var settings = store.Load();
        File.WriteAllText(path, """{ "lang": "ko", "history": ["a"] }""");

        settings.Files = false;
        Assert.True(store.Save(settings.Clone()));

        var read = store.Load();
        Assert.False(read.Files);
        Assert.Equal("ko", read.Lang);
        Assert.Equal(["a"], read.History);
    }
}
