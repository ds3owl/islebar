using IsleBar.App.Interop;
using IsleBar.Core.Configuration;
using IsleBar.Core.Launch;
using IsleBar.Core.Localization;
using IsleBar.Core.Search;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;

namespace IsleBar.App.Options;

/// <summary>
/// Settings window. The same items as the Python version's <c>open_settings</c> (language · launch options and pins · working folder · file search)
/// plus the <b>agent (Claude / Codex) picker</b> built in server step 11.
/// Saves immediately on every change (no separate "OK" button — same as the Windows Settings app).
/// </summary>
internal sealed class SettingsWindow : Window
{
    private const int PageWidthDip = 460;   // the pages keep the old window width; the tab list sits left of them

    /// <summary>The tabs on the left (issue #1), in order.</summary>
    private enum Tab
    {
        General,
        Ai,
        Search,
        Notices,
        Timer,
        Appearance,
    }

    /// <summary>The tab open last — reopening settings (or a rebuild after a switch) stays there.</summary>
    private static Tab s_lastTab = Tab.General;

    private readonly IsleBarSettings _settings;
    private readonly Action _changed;
    private readonly Action _languageChanged;
    private readonly Func<string> _currentLanguage;
    private readonly Grid _root = new();
    private readonly ListView _nav = new() { SelectionMode = ListViewSelectionMode.Single, MinWidth = 168, Padding = new Thickness(4, 8, 0, 8) };
    private readonly Grid _pages = new() { Width = PageWidthDip };   // every tab's page in one cell; only the open one shows
    private readonly Dictionary<Tab, StackPanel> _pageOf = [];
    private StackPanel _body = new();   // the page being built: Section/ToggleRow/... add to it
    private string _pageLabel = "";
    private bool _fitting;   // all pages shown for a moment to size the window by the tallest
    private LanguageStrings _text;

    public SettingsWindow(IsleBarSettings settings, LanguageStrings text, Action changed, Action languageChanged, Func<string> currentLanguage)
    {
        _currentLanguage = currentLanguage;
        Closed += (_, _) =>
        {
            _closed = true;   // set first: the commits below can queue a redraw, which must not run on the closed window
            foreach (var commit in _commitOnClose.ToList())
            {
                commit();
            }
        };
        _settings = settings;
        _text = text;
        _changed = changed;
        _languageChanged = languageChanged;
        SystemBackdrop = new MicaBackdrop();

        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.IsResizable = false;
            presenter.IsMaximizable = false;
            presenter.IsMinimizable = false;
        }

        // Title is just "Settings", no icon or taskbar button (user feedback 09-30: drop "IsleBar", it looks cheap)
        AppWindow.TitleBar.IconShowOptions = IconShowOptions.HideIconAndSystemMenu;
        AppWindow.IsShownInSwitchers = false;

        // A stock ToggleSwitch puts a 10 dip empty row above and below the knob (space meant for On/Off text we don't use —
        // these are x:Double row heights in the default template, not margins). So every toggle row (island notices, appearance,
        // the "remote control" option, Tab-order switches) stood ~20 dip taller than the segmented-button rows beside it. That made
        // the launch options look lopsided — "remote control" floated with a big gap above and was crammed against the next section
        // below — and bloated the whole window past the screen height so it scrolled (user feedback 10-01). Trimming these two
        // heights to 4 dip makes toggle rows the same compact height as the button rows, so the spacing reads evenly.
        // (Applied on _body so every toggle under it inherits it; the knob keeps breathing room from the template's own 0,5 margin.)
        _root.Resources["ToggleSwitchPreContentMargin"] = 4.0;
        _root.Resources["ToggleSwitchPostContentMargin"] = 4.0;

        // Issue #1: tabs on the left, the open tab's page on the right. The window is as tall as the tallest page, so switching
        // tabs doesn't move it; the scroller is only for a screen too short even for that.
        _root.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _root.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _root.Children.Add(_nav);
        _scroll.Content = _pages;
        Grid.SetColumn(_scroll, 1);
        _root.Children.Add(_scroll);
        _nav.SelectionChanged += (_, _) =>
        {
            if (_nav.SelectedItem is ListViewItem { Tag: Tab tab })
            {
                s_lastTab = tab;
                ShowTab();
            }
        };

        Content = _root;
        Build();
    }

    private int _anchorX;
    private int _bandTop;

    public void ShowAbove(int anchorX, int bandTop)
    {
        (_anchorX, _bandTop) = (anchorX, bandTop);
        ShowAllPages();
        PopupPlacement.ShowSized(this, _root, 0, anchorX, bandTop, SettlePages);
    }

    /// <summary>After the item count changes (agent switch, language change), re-fit the window size and position.</summary>
    private void Refit()
    {
        ShowAllPages();
        _root.UpdateLayout();
        PopupPlacement.SizeAndPlaceAbove(this, _root, 0, _anchorX, _bandTop);
        SettlePages();
    }

    /// <summary>Every page on screen at once (same cell): the layout is then as tall as the tallest, which sizes the window.</summary>
    private void ShowAllPages()
    {
        _fitting = true;
        _pages.MinHeight = 0;
        foreach (var page in _pageOf.Values)
        {
            page.Visibility = Visibility.Visible;
        }
    }

    /// <summary>After sizing: keep that height and show only the open tab.</summary>
    private void SettlePages()
    {
        _pages.MinHeight = _pages.ActualHeight;
        _fitting = false;
        ShowTab();
    }

    private void ShowTab()
    {
        if (_fitting)
        {
            return;
        }

        foreach (var (tab, page) in _pageOf)
        {
            page.Visibility = tab == s_lastTab ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    /// <summary>New pages, one per tab, and the tab list (its names follow the language).</summary>
    private void BuildPages()
    {
        _pages.Children.Clear();
        _pageOf.Clear();
        foreach (var tab in Enum.GetValues<Tab>())
        {
            var page = new StackPanel { Padding = new Thickness(20, 8, 20, 20), Spacing = 6 };
            _pageOf[tab] = page;
            _pages.Children.Add(page);
        }
    }

    private void BuildNav()
    {
        _nav.Items.Clear();
        foreach (var tab in Enum.GetValues<Tab>())
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
            row.Children.Add(new FontIcon { Glyph = TabGlyph(tab), FontSize = 16 });
            row.Children.Add(new TextBlock { Text = TabLabel(tab), VerticalAlignment = VerticalAlignment.Center });
            _nav.Items.Add(new ListViewItem { Content = row, Tag = tab });
        }

        _nav.SelectedIndex = (int)s_lastTab;
        ShowTab();
    }

    /// <summary>Further rows go on this tab's page.</summary>
    private void On(Tab tab)
    {
        _body = _pageOf[tab];
        _pageLabel = TabLabel(tab);
    }

    private string TabLabel(Tab tab) => tab switch
    {
        Tab.General => _text.TabGeneral,
        Tab.Ai => _text.TabAi,
        Tab.Search => _text.TabSearch,
        Tab.Notices => _text.TabNotices,
        Tab.Timer => _text.Timer,
        _ => _text.StyleSection,
    };

    private static string TabGlyph(Tab tab) => tab switch
    {
        Tab.General => "\uE713",     // gear
        Tab.Ai => "\uE8BD",          // chat, as the AI mode in the Tab order
        Tab.Search => "\uE721",      // magnifier
        Tab.Notices => "\uEA8F",     // bell (Ringer)
        Tab.Timer => "\uE916",       // stopwatch
        _ => "\uE790",               // colours
    };

    /// <summary>When the language changes, fetch the strings again and redraw.</summary>
    public void Reload(LanguageStrings text)
    {
        _text = text;
        Build();
        Refit();
    }

    // the text rows of the window as built now — a rebuild (agent, mode or language switch) replaces them, so a closed window
    // commits only what is on screen (the old rows' stale values reverted saved edits — review 10-03)
    private readonly List<Action> _commitOnClose = [];

    // the text-row boxes as built now, in order — a redraw puts the caret back in the same one (RedrawSaved)
    private readonly List<TextBox> _textRows = [];

    // the window has closed: work queued before or during closing (a redraw, a model list coming back) does nothing — a name
    // typed and the window closed at once with X redrew the closed window and ended the bar (review 12-03, seen on the PC)
    private bool _closed;

    // the "connect" switch as built now (null = not on the page), and how many connect scripts run
    private ToggleSwitch? _connect;
    private bool _connectShown;   // what it shows; setting the switch to anything else is the person's own click
    private int _connecting;

    private readonly ScrollViewer _scroll = new();

    private void Build()
    {
        _commitOnClose.Clear();
        _textRows.Clear();
        _connect = null;
        BuildPages();
        BuildBody();
        BuildNav();
        IslandUi.AppFonts.Apply(this, _language);   // on every redraw (changing the language also changes the Han-character font)
    }

    private void BuildBody()
    {
        Title = _text.Settings;
        On(Tab.General);

        // Language
        Section(_text.Lang);
        var lang = new ComboBox { MinWidth = 180 };
        lang.Items.Add(new ComboBoxItem { Content = _text.Auto, Tag = LanguageCatalog.Auto });
        foreach (var info in LanguageCatalog.Languages)
        {
            lang.Items.Add(new ComboBoxItem { Content = info.NativeName, Tag = info.Code });
        }

        lang.SelectedItem = lang.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == _settings.Lang)
                            ?? lang.Items[0];
        lang.SelectionChanged += (_, _) =>
        {
            if (lang.SelectedItem is ComboBoxItem { Tag: string code } && code != _settings.Lang)
            {
                _settings.Lang = code;
                _changed();
                _languageChanged();
            }
        };
        _body.Children.Add(lang);

        // Agent
        On(Tab.Ai);
        Section(_text.Agent);
        BuildAgentChoice();

        // With no AI (issue #2) the launch options and the working folder (where the agent starts) have nothing to do — hidden.
        if (_settings.HasAgent)
        {
            if (AgentKind.IsCustom(_settings.Agent))
            {
                BuildCustomAgent();
            }

            BuildAgentSections();
            AskForModels();
        }

        // What the arrow (⌄) menu shows (issue #3): the AI options (not without an agent) and the timers
        On(Tab.General);
        // the heading itself switches the arrow on and off (user 12-08: before, it went only once both rows below were off, which
        // not everyone would find; on the heading, not a row of its own); off, the rows below keep their values, greyed
        var arrow = ToggleRow(_text.ArrowSection, () => _settings.ArrowShow, v => _settings.ArrowShow = v, heading: true);

        var rows = new List<ToggleSwitch>();
        if (_settings.HasAgent)
        {
            rows.Add(ToggleRow(_text.ArrowAi, () => _settings.ArrowAi, v => _settings.ArrowAi = v));
        }

        rows.Add(ToggleRow(_text.ArrowTimers, () => _settings.ArrowTimers, v => _settings.ArrowTimers = v));
        void Grey()
        {
            foreach (var row in rows)
            {
                row.IsEnabled = arrow.IsOn;
            }
        }

        Grey();
        arrow.Toggled += (_, _) => Grey();

        BuildRest();
    }

    /// <summary>
    /// The agent list (user 12-02: Claude, Codex, Antigravity for Gemini, the ones the person added, none, and "add your own…").
    /// A list instead of the row of buttons it was — with added agents the row ran out of room.
    /// </summary>
    private void BuildAgentChoice()
    {
        var entries = new List<(string Id, string Label)>
        {
            (AgentKind.Claude, "Claude"),
            (AgentKind.Codex, "Codex"),
            (AgentKind.Antigravity, "Antigravity (Gemini)"),
        };
        entries.AddRange(_settings.CustomAgents.Select(a => (a.Id, a.Name.Length > 0 ? a.Name : _text.CustomName + "?")));
        entries.Add((AgentKind.None, _text.AgentNone));
        const string Add = "+";
        entries.Add((Add, _text.AgentAdd));

        var combo = new ComboBox { MinWidth = 220 };
        foreach (var (id, label) in entries)
        {
            combo.Items.Add(new ComboBoxItem { Content = label, Tag = id });
        }

        combo.SelectedItem = combo.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == _settings.Agent) ?? combo.Items[0];
        combo.SelectionChanged += (_, _) =>
        {
            if (combo.SelectedItem is not ComboBoxItem { Tag: string name } || name == _settings.Agent)
            {
                return;
            }

            if (name == Add)
            {
                var added = new CustomAgent { Id = CustomAgent.NextId(_settings.CustomAgents) };
                _settings.CustomAgents.Add(added);
                name = added.Id;
            }

            _settings.Agent = name;
            if (name == AgentKind.None && !_settings.Files && _settings.ModesOff.Contains(BarModes.Key(BarMode.Web)))
            {
                _settings.ModesOff.Remove(BarModes.Key(BarMode.Web));   // the AI mode was the only one left: web search takes over (issue #2)
            }

            if (Interop.HookConnector.Misses(name))
            {
                Connect(true, name);   // connected before this agent was there: add its hooks too, and leave the other agents' alone
            }

            _changed();

            // each agent shows different options and models — redrawn after this event, not inside it (the list is replaced)
            DispatcherQueue.TryEnqueue(() =>
            {
                if (_closed)
                {
                    return;
                }

                Build();
                Refit();
            });
        };
        _body.Children.Add(combo);
    }

    /// <summary>
    /// An agent the person added: name, command (with {prompt}), model option and model list command, the notify command to copy
    /// into the tool's own hook setting, and removing it.
    /// </summary>
    private void BuildCustomAgent()
    {
        if (_settings.CustomAgents.FirstOrDefault(a => a.Id == _settings.Agent) is not { } agent)
        {
            return;
        }

        TextRow(_text.CustomName, "OpenCode", () => agent.Name, v =>
        {
            v = v.Replace("\"", string.Empty, StringComparison.Ordinal);   // it goes inside quotes in the push command below
            agent.Name = v.Length <= 24 ? v : v[..24];
            RedrawSaved();   // the list above and the notify command carry the name
        });
        TextRow(_text.CustomCommand, "opencode {prompt}", () => agent.Command, v => agent.Command = v);
        _body.Children.Add(new TextBlock { Text = _text.CustomCommandHelp, TextWrapping = TextWrapping.Wrap, Opacity = 0.7, FontSize = 12, Margin = new Thickness(0, 4, 0, 0) });
        TextRow(_text.CustomModelArgs, "--model {model}", () => agent.ModelArgs, v =>
        {
            var had = agent.ModelArgs.Length > 0;
            agent.ModelArgs = v;
            if (had != (v.Length > 0))
            {
                RedrawSaved();   // the model row appears or goes
            }
        });
        TextRow(_text.CustomModelsCommand, "opencode models", () => agent.ModelsCommand, v =>
        {
            agent.ModelsCommand = v;
            DispatcherQueue.TryEnqueue(() => AskForModels(force: true));
        });

        // its notices come from the tool's own hook or notify setting, through islebar push
        // as the island shows it (24 characters at most) and without quotes, or the copied command broke (review 12-02)
        var label = AgentKind.Label(agent.Name.Length > 0 ? agent.Name : "AI").Replace("\"", string.Empty, StringComparison.Ordinal);
        var push = $"\"{Interop.AppPaths.CliPath}\" push --kind agent-done --state done --agent \"{label}\" --id {agent.Id}";
        _body.Children.Add(new TextBlock { Text = _text.CustomNotify, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 4) });
        var line = new Grid { ColumnSpacing = 6 };
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var shown = new TextBox { Text = push, IsReadOnly = true, FontSize = 12, TextWrapping = TextWrapping.NoWrap };
        line.Children.Add(shown);
        var copy = new Button { Content = _text.CustomCopy };
        copy.Click += (_, _) =>
        {
            var data = new Windows.ApplicationModel.DataTransfer.DataPackage();
            data.SetText(push);
            Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(data);
        };
        Grid.SetColumn(copy, 1);
        line.Children.Add(copy);
        _body.Children.Add(line);

        var remove = new Button { Content = _text.CustomDelete, Margin = new Thickness(0, 8, 0, 0) };
        remove.Click += (_, _) =>
        {
            _settings.CustomAgents.Remove(agent);
            _settings.AgentValues.Remove(agent.Id);
            _settings.AgentModels.Remove(agent.Id);
            _settings.AgentEfforts.Remove(agent.Id);
            _settings.Agent = AgentKind.Claude;
            _changed();
            DispatcherQueue.TryEnqueue(() =>
            {
                if (_closed)
                {
                    return;
                }

                Build();
                Refit();
            });
        };
        _body.Children.Add(remove);
    }

    /// <summary>
    /// Redraws the page after this event, saving first what every box holds (a redraw drops what was typed but not saved). The
    /// box the person had moved into keeps the caret, and the page its scroll: a name typed and then a click into the command box
    /// redrew the page under that click, and what was typed next went nowhere (PC 12-02).
    /// </summary>
    private void RedrawSaved()
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            if (_closed)
            {
                return;   // the close itself saved every box
            }

            foreach (var commit in _commitOnClose.ToList())
            {
                commit();
            }

            var focused = Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(Content.XamlRoot) as TextBox;
            var row = focused is null ? -1 : _textRows.IndexOf(focused);
            var caret = focused?.SelectionStart ?? 0;
            var offset = _scroll.VerticalOffset;
            Build();
            Refit();
            _scroll.ChangeView(null, offset, null, disableAnimation: true);
            if (row >= 0 && row < _textRows.Count)
            {
                var box = _textRows[row];
                box.Focus(FocusState.Programmatic);
                box.SelectionStart = Math.Min(caret, box.Text.Length);
            }
        });
    }

    /// <summary>
    /// Asks the chosen agent for its models while its options show (at most every six hours unless forced) — a new list redraws
    /// the page, unless a box is being typed in (forced = asked from the list-command box: redrawn after saving the boxes).
    /// </summary>
    private void AskForModels(bool force = false)
    {
        var agent = _settings.Agent;
        if (!AgentModelLists.CanAsk(_settings, agent))
        {
            return;
        }

        _ = Ask();

        async Task Ask()
        {
            if (await AgentModelLists.AskAsync(_settings, agent, force) is null || _settings.Agent != agent)
            {
                return;
            }

            _changed();
            if (_closed)
            {
                return;   // the list is saved; the window that asked is gone
            }

            if (force)
            {
                RedrawSaved();   // asked for from the list-command box (Enter keeps the caret there)
            }
            else if (Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(Content.XamlRoot) is not TextBox)
            {
                Build();   // not under someone typing — the next redraw shows it then
                Refit();
            }
        }
    }

    /// <summary>Launch options and working folder — only with an agent chosen.</summary>
    private void BuildAgentSections()
    {
        // Launch options (pin = shown in the ⌄ menu) — none for an added agent without a model option: no empty heading (PC 12-02)
        var shown = LaunchOptionDefs.All.Where(k => OptionControls.IsShown(_settings, k)).ToList();
        if (shown.Count > 0)
        {
            Section(_text.Options);
        }

        foreach (var key in shown)
        {
            var line = new Grid { ColumnSpacing = 10, Margin = new Thickness(0, 2, 0, 2) };
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            line.Children.Add(PinButton(key));
            var row = OptionControls.Row(_settings, _text, key, compact: false, _changed);
            Grid.SetColumn(row, 1);
            line.Children.Add(row);
            _body.Children.Add(line);
        }

        // Working folder
        Section(_text.Folder);
        var folderRow = new Grid { ColumnSpacing = 6 };
        folderRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        folderRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        folderRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var folderText = new TextBlock
        {
            Text = CurrentFolder(),
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Opacity = 0.75,
        };
        ToolTipService.SetToolTip(folderText, CurrentFolder());
        folderRow.Children.Add(folderText);
        var change = new Button { Content = _text.FolderChange };
        change.Click += async (_, _) =>
        {
            var picker = new Windows.Storage.Pickers.FolderPicker();
            picker.FileTypeFilter.Add("*");
            WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
            Windows.Storage.StorageFolder? picked;
            try
            {
                picked = await picker.PickSingleFolderAsync();
            }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or UnauthorizedAccessException)
            {
                AppLog.Write("folder picker: " + ex.Message);   // e.g. running as administrator — closed the whole bar (review 12-22)
                return;
            }

            if (picked is not null)
            {
                _settings.Folder = picked.Path;
                _settings.RecentFolders = RecentFolders.Add(_settings.RecentFolders, picked.Path);
                _changed();
                if (!_closed)
                {
                    folderText.Text = CurrentFolder();   // the picker can come back after the window closed
                }
            }
        };
        Grid.SetColumn(change, 1);
        folderRow.Children.Add(change);
        var home = new Button { Content = _text.FolderHome };
        home.Click += (_, _) =>
        {
            _settings.Folder = "";
            _changed();
            folderText.Text = CurrentFolder();
        };
        Grid.SetColumn(home, 2);
        folderRow.Children.Add(home);
        _body.Children.Add(folderRow);
    }

    private void BuildRest()
    {
        // Tab order (no AI row without an agent — issue #2; its place in the order is kept for when an agent comes back)
        On(Tab.Search);
        Section(_text.TabOrder);
        var full = BarModes.Normalize(_settings.ModeOrder);
        var order = _settings.HasAgent ? full : [.. full.Where(m => m != BarMode.Claude)];
        for (var i = 0; i < order.Count; i++)
        {
            var index = i;
            var line = new Grid { ColumnSpacing = 6, Margin = new Thickness(0, 1, 0, 1) };
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var label = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
            label.Children.Add(new TextBlock { Text = $"{i + 1}", Opacity = 0.6, Width = 12 });
            label.Children.Add(new FontIcon { Glyph = ModeGlyph(order[i]), FontSize = 14 });
            label.Children.Add(new TextBlock { Text = ModeName(order[i]) });
            line.Children.Add(label);

            var up = OrderButton("\uE70E", i > 0, () => Swap(full.IndexOf(order[index]), full.IndexOf(order[index - 1])));      // ▲
            var down = OrderButton("\uE70D", i < order.Count - 1, () => Swap(full.IndexOf(order[index]), full.IndexOf(order[index + 1])));   // ▼
            Grid.SetColumn(up, 1);
            Grid.SetColumn(down, 2);
            line.Children.Add(up);
            line.Children.Add(down);

            // On/off (user feedback 09-30: also remove and add Tab-order entries) — disabled modes are skipped by Tab and dimmed. The last one can't be turned off
            var mode = order[i];
            var on = IsModeOn(mode);
            label.Opacity = on ? 1 : 0.45;
            var toggle = new ToggleSwitch { IsOn = on, OnContent = "", OffContent = "", MinWidth = 0, Margin = new Thickness(8, 0, 0, 0) };   // right edge lines up with every other switch (was pushed 8 past it)
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(toggle, ModeName(mode));   // unnamed for screen readers before (10-01)
            toggle.Toggled += (_, _) =>
            {
                if (toggle.IsOn == IsModeOn(mode))
                {
                    return;
                }

                if (!toggle.IsOn && order.Count(IsModeOn) <= 1)
                {
                    toggle.IsOn = true;   // one must remain so the input box knows what to do
                    return;
                }

                SetModeOn(mode, toggle.IsOn);
                _changed();
                Build();
                Refit();
            };
            Grid.SetColumn(toggle, 3);
            line.Children.Add(toggle);
            _body.Children.Add(line);
        }

        // Issue #4: the wheel over the empty box steps through the modes above — under its own heading, so it doesn't look like
        // one more row of the Tab order list (user feedback 12-02)
        Section(_text.MouseSection);
        ToggleRow(_text.WheelModes, () => _settings.WheelModes, v => _settings.WheelModes = v);

        // user 12-09: matching apps from the Start menu above the files
        Section(_text.AppsSection);
        ToggleRow(_text.SearchApps, () => _settings.SearchApps, v => _settings.SearchApps = v);

        // Web search engine: auto (per-language default) + this language's engines. A manually chosen engine not in the list (chosen under another language) is shown too
        Section(_text.WebEngine);
        var engines = new ComboBox { MinWidth = 220 };
        var fallback = WebSearch.EnginesFor(_language)[0];
        engines.Items.Add(new ComboBoxItem { Content = $"{_text.Auto} ({fallback.DisplayName})", Tag = WebSearch.Auto });
        var choices = WebSearch.EnginesFor(_language).ToList();
        if (_settings.WebEngine != WebSearch.Auto && choices.All(e => e.Id != _settings.WebEngine))
        {
            choices.Add(WebSearch.Resolve(_settings.WebEngine, _language));
        }

        foreach (var engine in choices)
        {
            engines.Items.Add(new ComboBoxItem { Content = engine.DisplayName, Tag = engine.Id });
        }

        engines.SelectedItem = engines.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == _settings.WebEngine)
                               ?? engines.Items[0];
        engines.SelectionChanged += (_, _) =>
        {
            if (engines.SelectedItem is ComboBoxItem { Tag: string id } && id != _settings.WebEngine)
            {
                _settings.WebEngine = id;
                _changed();
            }
        };
        _body.Children.Add(engines);


        // Island notices (09-30 feature): per-kind on/off + calendar (ICS URL)
        On(Tab.Notices);
        Section(_text.NotifySection);
        ToggleRow(_text.NotifyPower, () => _settings.NotifyPower, v => _settings.NotifyPower = v);
        ToggleRow(_text.NotifyBluetooth, () => _settings.NotifyBluetooth, v => _settings.NotifyBluetooth = v);
        ToggleRow(_text.NotifyNetwork, () => _settings.NotifyNetwork, v => _settings.NotifyNetwork = v);
        ToggleRow(_text.NotifyFocus, () => _settings.NotifyFocus, v => _settings.NotifyFocus = v);
        ToggleRow(_text.NotifyClipboard, () => _settings.NotifyClipboard, v => _settings.NotifyClipboard = v);
        ToggleRow(_text.NotifyLoad, () => _settings.NotifyLoad, v => _settings.NotifyLoad = v);
        ToggleRow(_text.NotifyPrivacy, () => _settings.NotifyPrivacy, v => _settings.NotifyPrivacy = v);
        ToggleRow(_text.NotifyToasts, () => _settings.NotifyToasts, v => _settings.NotifyToasts = v);
        if (!Interop.AppPaths.IsPackaged)   // the Store build has no uninstaller that could give the banners back
        {
            ToggleRow(_text.HideToastBanners, () => _settings.HideToastBanners, v => _settings.HideToastBanners = v);   // user 10-01 — a toggle, so it can ship
        }
        // an address the watcher can't use is neither taken nor shown, like "5, 700" below: it stood in the box as if saved and did nothing (review 12-25)
        static bool Usable(string url) => SystemWatch.CalendarWatcher.NormalizeUrl(url).Length > 0;
        TextRow(_text.CalendarIcs, _text.CalendarIcsHint, () => Usable(_settings.CalendarIcs) ? _settings.CalendarIcs : string.Empty, v =>
        {
            if (v.Length == 0 || Usable(v))
            {
                _settings.CalendarIcs = v;
            }
        });

        // Issue #5: the recent notices list (also in the right-click menu)
        Section(_text.RecentNotices);
        ToggleRow(_text.RecentHover, () => _settings.RecentHover, v => _settings.RecentHover = v);
        ToggleRow(_text.RecentClipboard, () => _settings.RecentClipboard, v => _settings.RecentClipboard = v);

        // Timer: Pomodoro lengths + quick timers in the right-click menu (user feedback 09-30: in case they want to change the durations)
        On(Tab.Timer);
        Section(_text.Timer);
        TextRow(_text.PomodoroMinutes, "25 / 5 / 15",
            () => $"{_settings.PomodoroFocus} / {_settings.PomodoroBreak} / {_settings.PomodoroLong}",
            v =>
            {
                var n = ParseMinutes(v);
                if (n.Count == 3)
                {
                    (_settings.PomodoroFocus, _settings.PomodoroBreak, _settings.PomodoroLong) = (n[0], n[1], n[2]);
                }
            });
        TextRow(_text.QuickTimersLabel, "5, 25",
            () => string.Join(", ", _settings.QuickTimers),
            v =>
            {
                var n = ParseMinutes(v);
                if (n.Count > 0)
                {
                    _settings.QuickTimers = [.. n.Distinct().Take(6)];
                }
            });
        TimerHoldRow();

        // Appearance (preference, 09-30 design C1) — off by default
        On(Tab.Appearance);
        Section(_text.StyleSection);
        ToggleRow(_text.StyleGlass, () => _settings.StyleGlass, v => _settings.StyleGlass = v);
        ToggleRow(_text.AudioBars, () => _settings.AudioBars, v => _settings.AudioBars = v);
        if (File.Exists(Path.Combine(AppContext.BaseDirectory, "native", "IsleBarTap.dll")))   // left out of a -NoNativeMode Store package (10-03)
        {
            ToggleRow(_text.NativeSearchBox, () => _settings.NativeSearchBox, v => _settings.NativeSearchBox = v);
        }

        // Border colours (user 11-29): each kind — swatches, the default (follows the theme, as before) or a colour of your own
        Section(_text.BorderSection);
        ColorRow(_text.BorderDone, () => ThemeColors.FromSystem().Ok, () => _settings.BorderDone, v => _settings.BorderDone = v);
        ColorRow(_text.BorderAsk, BorderDefaults.Attention, () => _settings.BorderAsk, v => _settings.BorderAsk = v);
        ColorRow(_text.BorderAlarm, BorderDefaults.Alarm, () => _settings.BorderAlarm, v => _settings.BorderAlarm = v);
        ColorRow(_text.BorderDrop, () => ThemeColors.FromSystem().Accent, () => _settings.BorderDrop, v => _settings.BorderDrop = v);

        // Advanced: power options, grouped under their own heading but always visible (labelled, not hidden). The drop command runs
        // a program on dropped files (we use it for phone transfer); the toggle picks whether a drop attaches to the prompt or runs it (10-01).
        On(Tab.General);
        Section(_text.AdvancedSection);
        TextRow(_text.DropCommand, _text.DropCommandHint, () => _settings.DropCommand, v => _settings.DropCommand = v);
        // opt-in crash reports (10-01): stored in the registry next to the setup choice, not in islebar.json
        ToggleRow(_text.CrashReports, () => Interop.CrashReports.Consent, v => Interop.CrashReports.Consent = v);
        ToggleRow(_text.MuteChimeFullscreen, () => _settings.MuteChimeFullscreen, v => _settings.MuteChimeFullscreen = v);   // 10-03
        if (!Interop.AppPaths.IsPackaged)   // the Store updates its own apps
        {
            ToggleRow(_text.CheckUpdates, () => _settings.CheckUpdates, v => _settings.CheckUpdates = v);
        }

        // connect / disconnect Claude Code and Codex without setup (the Store build has none) — 10-01
        // the script takes seconds: the switch is held until it ends and then shows what the files really say — a quick
        // off-on, or a failed script, left it showing "on" with the hooks gone (review 10-03)
        // with no AI it shows only while still connected, so the hooks can be taken out (they are never removed by themselves — issue #2)
        if (!_settings.HasAgent && !Interop.HookConnector.IsConnected)
        {
            return;
        }

        On(Tab.Ai);
        _body.Children.Add(new Border { Height = 6 });   // a little air under the working folder

        _connectShown = Interop.HookConnector.IsConnectedWith(_settings.Agent);
        _connect = ToggleRow(_text.ConnectAgents, () => _connectShown, v => Connect(v));
        _connect.IsEnabled = _connecting == 0;   // drawn again while the script runs (choosing an agent does that): still held
    }

    /// <summary>
    /// Runs the connect script off the UI thread. The switch is held until it has ended and then shows what the files say — the switch
    /// on the page at that moment, which a redraw may have made meanwhile.
    /// </summary>
    /// <param name="agent">Only this agent. Null = all of them.</param>
    private void Connect(bool on, string? agent = null)
    {
        var ui = DispatcherQueue;   // taken here, on the UI thread — not from the pool thread after the window may have closed
        _connecting++;
        if (_connect is not null)
        {
            _connect.IsEnabled = false;
        }

        _ = Task.Run(() => Interop.HookConnector.Set(on, agent)).ContinueWith(_ => ui.TryEnqueue(() =>
        {
            _connecting--;
            if (_closed || _connecting > 0 || _connect is not { } row)
            {
                return;
            }

            try
            {
                // After disconnecting, any agent still connected (its file was held by another program) shows as "on": the chosen one
                // was already out, the switch said "off", and the other went on reporting.
                _connectShown = on ? Interop.HookConnector.IsConnectedWith(_settings.Agent) : Interop.HookConnector.IsConnected;
                row.IsOn = _connectShown;
                row.IsEnabled = true;
            }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException)
            {
                // the window was closed meanwhile
            }
        }), TaskScheduler.Default);
    }

    /// <summary>
    /// A border colour: the name, and a button showing the colour now in use (and "Default" or its code). The button opens
    /// the Windows palette as swatches, "Default" (back to the theme colour) and "Custom", which shows a colour picker — the
    /// colour picked there is kept when the menu closes.
    /// </summary>
    private void ColorRow(string label, Func<Windows.UI.Color> fallback, Func<string> get, Action<string> set)
    {
        var line = new Grid { ColumnSpacing = 10 };
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap });

        var swatch = new Microsoft.UI.Xaml.Shapes.Ellipse { Width = 16, Height = 16 };
        var name = new TextBlock { VerticalAlignment = VerticalAlignment.Center, MinWidth = 70 };
        var face = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        face.Children.Add(swatch);
        face.Children.Add(name);
        var button = new DropDownButton { Content = face };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, label);
        Grid.SetColumn(button, 1);
        line.Children.Add(button);

        var dots = new List<(string Value, Button Dot)>();
        void Show()
        {
            var value = get();
            swatch.Fill = new SolidColorBrush(BorderDefaults.Or(value, fallback()));
            name.Text = value.Length == 0 ? _text.ColorDefault : value;
            foreach (var (v, dot) in dots)
            {
                dot.BorderThickness = new Thickness(v == value ? 2 : 0);   // the colour in use is ringed
            }
        }

        void Choose(string value)
        {
            value = Core.Ui.BorderColors.Normalize(value);
            if (value != get())
            {
                set(value);
                _changed();
            }

            Show();
        }

        var flyout = new Flyout();
        var panel = new StackPanel { Spacing = 10 };
        StackPanel? row = null;
        for (var i = 0; i < Core.Ui.BorderColors.Presets.Count; i++)
        {
            if (i % 5 == 0)
            {
                row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
                panel.Children.Add(row);
            }

            var value = Core.Ui.BorderColors.Presets[i];
            var dot = new Button
            {
                Content = new Microsoft.UI.Xaml.Shapes.Ellipse { Width = 24, Height = 24, Fill = new SolidColorBrush(BorderDefaults.Or(value, fallback())) },
                Padding = new Thickness(2),
                MinWidth = 0,
                MinHeight = 0,
                CornerRadius = new CornerRadius(16),
                Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                BorderBrush = (Brush)Application.Current.Resources["TextFillColorPrimaryBrush"],
            };
            ToolTipService.SetToolTip(dot, value);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(dot, value);
            dot.Click += (_, _) =>
            {
                Choose(value);
                flyout.Hide();
            };
            dots.Add((value, dot));
            row!.Children.Add(dot);
        }

        var picker = new ColorPicker
        {
            IsAlphaEnabled = false,
            IsMoreButtonVisible = false,
            IsColorChannelTextInputVisible = false,
            IsHexInputVisible = true,
            Visibility = Visibility.Collapsed,
        };
        string? picked = null;
        var opened = "";
        picker.ColorChanged += (_, e) => picked = Core.Ui.BorderColors.Format(new Core.Ui.Rgb(e.NewColor.R, e.NewColor.G, e.NewColor.B));

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var reset = new Button { Content = _text.ColorDefault };
        var custom = new Button { Content = _text.ColorCustom };
        reset.Click += (_, _) =>
        {
            picked = null;
            Choose("");
            flyout.Hide();
        };
        custom.Click += (_, _) =>
        {
            picker.Visibility = Visibility.Visible;
            custom.IsEnabled = false;
        };
        buttons.Children.Add(reset);
        buttons.Children.Add(custom);
        panel.Children.Add(buttons);
        panel.Children.Add(picker);
        flyout.Content = panel;
        flyout.Opening += (_, _) =>
        {
            var now = BorderDefaults.Or(get(), fallback());
            opened = Core.Ui.BorderColors.Format(new Core.Ui.Rgb(now.R, now.G, now.B));
            picker.Color = now;   // starts from the colour in use
            picked = null;
            Show();
        };
        flyout.Closed += (_, _) =>
        {
            // a colour from the picker is kept on close; just opening it (its starting colour) changes nothing
            if (picker.Visibility == Visibility.Visible && picked is { } colour && colour != opened)
            {
                Choose(colour);
            }

            picked = null;
            picker.Visibility = Visibility.Collapsed;
            custom.IsEnabled = true;
        };
        button.Flyout = flyout;
        Show();
        _body.Children.Add(line);
    }

    /// <summary>A row with a name + an on/off toggle on the right.</summary>
    private ToggleSwitch ToggleRow(string label, Func<bool> get, Action<bool> set, bool heading = false)
    {
        // label and switch in their own columns: long labels (the crash-report and Claude Code rows in Korean) ran under the
        // switch; now they wrap (seen 10-03)
        // heading: a section title with its own switch (the arrow menu, 12-08) — bold and spaced exactly like Section() (user
        // "is the spacing matched too?"): the switch, taller than the title, hangs over the line's top and bottom instead of making it taller
        var line = new Grid { Margin = heading ? new Thickness(0, 10, 0, 4) : new Thickness(0, 1, 0, 1), ColumnSpacing = 12 };
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.Children.Add(new TextBlock
        {
            Text = label,
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            FontWeight = heading ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal,
        });
        var toggle = new ToggleSwitch
        {
            IsOn = get(),
            OnContent = "",
            OffContent = "",
            MinWidth = 0,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = heading ? new Thickness(0, -10, 0, -10) : new Thickness(0),
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(toggle, label);   // unnamed for screen readers before (10-01)
        toggle.Toggled += (_, _) =>
        {
            if (toggle.IsOn != get())
            {
                set(toggle.IsOn);
                _changed();
            }
        };
        Grid.SetColumn(toggle, 1);
        line.Children.Add(toggle);
        _body.Children.Add(line);
        return toggle;
    }

    /// <summary>A name + text input box (saved on leaving the box or pressing Enter).</summary>
    private void TextRow(string label, string hint, Func<string> get, Action<string> set)
    {
        _body.Children.Add(new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 4) });   // long labels (pt, es) ran past the box (12-02)
        var box = new TextBox { Text = get(), PlaceholderText = hint, TextWrapping = TextWrapping.NoWrap };
        ToolTipService.SetToolTip(box, hint);
        void Commit()
        {
            var value = box.Text.Trim();
            var before = get();
            if (value != before)
            {
                set(value);
                var after = get();
                box.Text = after;   // "30 / 5" or "5, 700" kept only what is valid — the box showed the typed text as if saved (review 10-03)
                if (after != before)
                {
                    _changed();
                }
            }
        }

        box.LostFocus += (_, _) => Commit();
        _commitOnClose.Add(Commit);   // a value typed and then the window closed with X was dropped (review 10-03)
        _textRows.Add(box);
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Windows.System.VirtualKey.Enter)
            {
                Commit();
            }
        };
        _body.Children.Add(box);
    }

    /// <summary>
    /// "After a timer ends, show it for": 10 s (the old behaviour, default) · 1 min · until you click · custom (issue #6). Custom opens
    /// a number box and a seconds/minutes choice beside the list; the value is saved as seconds (0 = until you click).
    /// </summary>
    private void TimerHoldRow()
    {
        const int Click = 0, Ten = 10, Minute = 60, Custom = -1;
        _body.Children.Add(new TextBlock { Text = _text.TimerDoneHold, Margin = new Thickness(0, 8, 0, 4), TextWrapping = TextWrapping.Wrap });
        var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        var choice = new ComboBox { MinWidth = 160 };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(choice, _text.TimerDoneHold);
        foreach (var (label, tag) in new[]
        {
            (_text.FormatDuration(Ten), Ten),
            (string.Format(System.Globalization.CultureInfo.InvariantCulture, _text.Minutes, 1), Minute),
            (_text.HoldUntilClick, Click),
            (_text.HoldCustom, Custom),
        })
        {
            choice.Items.Add(new ComboBoxItem { Content = label, Tag = tag });
        }

        // a plain text box that takes digits only: a NumberBox keeps its old Text until it loses focus, so a time typed and then
        // the window closed with X was lost (seen 12-02)
        var amount = new TextBox { Width = 80, MaxLength = 3, InputScope = DigitsScope() };
        amount.BeforeTextChanging += (_, e) => e.Cancel = e.NewText.Any(c => !char.IsAsciiDigit(c));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(amount, _text.HoldCustom);
        var unit = new ComboBox { MinWidth = 100 };
        unit.Items.Add(new ComboBoxItem { Content = _text.UnitSeconds, Tag = 1 });
        unit.Items.Add(new ComboBoxItem { Content = _text.UnitMinutes, Tag = 60 });

        void ShowCustom(bool on)
        {
            amount.Visibility = unit.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        }

        void FillCustom(int seconds)
        {
            var minutes = seconds >= 60 && seconds % 60 == 0;
            amount.Text = (minutes ? seconds / 60 : Math.Min(seconds, 600)).ToString(System.Globalization.CultureInfo.InvariantCulture);
            unit.SelectedIndex = minutes ? 1 : 0;
        }

        // the custom time as typed: a cleared box or one still being edited keeps the saved value
        void CommitCustom()
        {
            // an empty box or 0 keeps the saved time
            if (choice.SelectedItem is not ComboBoxItem { Tag: Custom } || !int.TryParse(amount.Text, out var typed) || typed < 1
                || unit.SelectedItem is not ComboBoxItem { Tag: int scale })
            {
                return;
            }

            var seconds = Math.Clamp(Math.Min(typed, 600) * scale, 1, IsleBarSettings.MaxTimerDoneHold);
            if (seconds != _settings.TimerDoneHold)
            {
                _settings.TimerDoneHold = seconds;
                _changed();
            }
        }

        var hold = _settings.TimerDoneHold;
        var preset = hold is Ten or Minute or Click ? hold : Custom;
        choice.SelectedItem = choice.Items.Cast<ComboBoxItem>().First(i => (int)i.Tag == preset);
        FillCustom(preset == Custom ? hold : 5 * 60);
        ShowCustom(preset == Custom);
        choice.SelectionChanged += (_, _) =>
        {
            if (choice.SelectedItem is not ComboBoxItem { Tag: int tag })
            {
                return;
            }

            ShowCustom(tag == Custom);
            if (tag == Custom)
            {
                CommitCustom();   // the shown time takes effect at once — closing the window right after picking "custom" kept the old choice
            }
            else if (tag != _settings.TimerDoneHold)
            {
                _settings.TimerDoneHold = tag;
                _changed();
            }
        };
        amount.LostFocus += (_, _) => CommitCustom();
        amount.KeyDown += (_, e) =>
        {
            if (e.Key == Windows.System.VirtualKey.Enter)
            {
                CommitCustom();
            }
        };
        unit.SelectionChanged += (_, _) => CommitCustom();
        _commitOnClose.Add(CommitCustom);
        line.Children.Add(choice);
        line.Children.Add(amount);
        line.Children.Add(unit);
        _body.Children.Add(line);
    }

    /// <summary>Touch keyboard with digits for the custom time box.</summary>
    private static Microsoft.UI.Xaml.Input.InputScope DigitsScope()
    {
        var scope = new Microsoft.UI.Xaml.Input.InputScope();
        scope.Names.Add(new Microsoft.UI.Xaml.Input.InputScopeName(Microsoft.UI.Xaml.Input.InputScopeNameValue.Digits));
        return scope;
    }

    /// <summary>Minute numbers (1–600) from text like "25 / 5 / 15" or "5, 25".</summary>
    private static List<int> ParseMinutes(string text)
        => [.. System.Text.RegularExpressions.Regex.Matches(text, @"\d+")
            .Select(m => int.TryParse(m.Value, out var n) ? n : 0)
            .Where(n => n is >= 1 and <= 600)];

    private bool IsModeOn(BarMode mode)
        => mode == BarMode.Files ? _settings.Files : !_settings.ModesOff.Contains(BarModes.Key(mode));

    private void SetModeOn(BarMode mode, bool on)
    {
        if (mode == BarMode.Files)
        {
            _settings.Files = on;   // file search reuses the old switch value (same meaning as toggling Everything)
            return;
        }

        var key = BarModes.Key(mode);
        _settings.ModesOff.Remove(key);
        if (!on)
        {
            _settings.ModesOff.Add(key);
        }
    }

    private void Section(string title)
    {
        if (_body.Children.Count == 0 && title == _pageLabel)
        {
            return;   // the page's first heading would only repeat the tab name (Timer, Appearance)
        }

        _body.Children.Add(new TextBlock
        {
            Text = title,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            // 10 (not 14) above: once the rows within a section were tightened, a 14 dip section gap stood out — the space under
            // the last launch option ("remote control") read as too airy before "working folder" (user feedback 10-01).
            Margin = new Thickness(0, 10, 0, 4),
        });
    }

    private Button OrderButton(string glyph, bool enabled, Action move)
    {
        var button = new Button
        {
            Content = new FontIcon { Glyph = glyph, FontSize = 12 },
            Padding = new Thickness(8, 4, 8, 4),
            IsEnabled = enabled,
        };
        button.Click += (_, _) => move();
        return button;
    }

    /// <summary>Swaps two modes' positions in the Tab order, then saves and redraws.</summary>
    private void Swap(int a, int b)
    {
        var order = BarModes.Normalize(_settings.ModeOrder);
        (order[a], order[b]) = (order[b], order[a]);
        _settings.ModeOrder = [.. order.Select(BarModes.Key)];
        _changed();
        Build();
        Refit();
    }

    private string ModeName(BarMode mode) => mode switch
    {
        BarMode.Files => _text.Files,
        BarMode.Web => _text.WebSearch,
        _ => AgentProfiles.LabelOf(_settings.Agent, _settings),
    };

    /// <summary>Same icons as the search box (the Claude spark is an image, so the chat glyph stands in here).</summary>
    private static string ModeGlyph(BarMode mode) => mode switch
    {
        BarMode.Files => "\uE8B7",   // folder
        BarMode.Web => "\uE721",     // magnifier
        _ => "\uE8BD",               // chat
    };

    private Button PinButton(string key)
    {
        var icon = new FontIcon { FontSize = 14 };
        var button = new Button
        {
            Content = icon,
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            Padding = new Thickness(4),
            VerticalAlignment = VerticalAlignment.Center,
        };

        void Paint()
        {
            var on = _settings.Quick.Contains(key);
            icon.Glyph = on ? "" : "";   // pinned / unpinned
            icon.Foreground = on
                ? (Brush)Application.Current.Resources["AccentFillColorDefaultBrush"]
                : (Brush)Application.Current.Resources["TextFillColorTertiaryBrush"];
        }

        button.Click += (_, _) =>
        {
            if (!_settings.Quick.Remove(key))
            {
                _settings.Quick.Add(key);
                // Sort in settings-screen order (same as the Python version)
                _settings.Quick.Sort((a, b) =>
                    LaunchOptionDefs.All.ToList().IndexOf(a).CompareTo(LaunchOptionDefs.All.ToList().IndexOf(b)));
            }

            Paint();
            _changed();
        };
        Paint();
        return button;
    }

    /// <summary>The current UI language (if auto, the one determined from the Windows language).</summary>
    private string _language => _currentLanguage();

    private string CurrentFolder()
        => string.IsNullOrEmpty(_settings.Folder)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), FolderTrust.DefaultFolderName)
            : _settings.Folder;
}
