using IsleBar.Core.Configuration;
using IsleBar.Core.Launch;
using IsleBar.Core.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace IsleBar.App.Options;

/// <summary>
/// One launch-option row (title + toggle or segmented buttons). Shared by the quick options window and the settings window.
/// Port of the Python version's <c>option_row</c>, <c>make_seg</c>, <c>make_toggle</c> to stock WinUI controls.
/// </summary>
internal static class OptionControls
{
    /// <summary>Whether the current agent uses this option (if not, it's removed from the screen).</summary>
    public static bool IsShown(IsleBarSettings settings, string key)
        => AgentProfiles.Get(settings.Agent, settings).Supports(key);

    /// <summary>Builds one option row. Calls <paramref name="changed"/> when the value changes.</summary>
    public static FrameworkElement Row(IsleBarSettings settings, LanguageStrings text, string key, bool compact, Action changed)
    {
        // The title takes its own width (Auto) so it isn't clipped; the control sticks to the right edge — window width is the sum of the two
        var row = new Grid { ColumnSpacing = 16 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var title = new TextBlock
        {
            Text = text.TitleFor(key),
            VerticalAlignment = VerticalAlignment.Center,
        };
        row.Children.Add(title);

        FrameworkElement control = key == LaunchOptionDefs.Rc
            ? Toggle(settings, changed)
            : Segments(settings, text, key, compact, changed);
        control.HorizontalAlignment = HorizontalAlignment.Right;
        // Name the switch after its row so screen readers (and UI Automation) say what it is — it had no name at all (10-01)
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(control, title.Text);
        Grid.SetColumn(control, 1);
        row.Children.Add(control);
        return row;
    }

    private static FrameworkElement Toggle(IsleBarSettings settings, Action changed)
    {
        var values = settings.ValuesFor(settings.Agent);
        var toggle = new ToggleSwitch
        {
            IsOn = values.Rc,
            OnContent = "",
            OffContent = "",
            MinWidth = 0,
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        toggle.Toggled += (_, _) =>
        {
            values.Rc = toggle.IsOn;
            changed();
        };
        return toggle;
    }

    /// <summary>
    /// Model and effort: a dropdown for every agent (user 12-02: one way for all — the lists come from the agents and grow, and a
    /// row of buttons for some agents and a list for others didn't fit together). Conversation and permissions: Windows 11-style
    /// segmented buttons, only the selected one pressed in the accent color.
    /// </summary>
    private static FrameworkElement Segments(IsleBarSettings settings, LanguageStrings text, string key, bool compact, Action changed)
    {
        var values = settings.ValuesFor(settings.Agent);
        var (choices, labels) = ChoicesFor(settings, text, key);
        if (key is LaunchOptionDefs.Model)
        {
            var (older, olderLabels) = OlderModels(settings);
            return Dropdown(values, text, key, choices, labels, compact, changed, older, olderLabels);
        }

        if (key is LaunchOptionDefs.Effort)
        {
            return Dropdown(values, text, key, choices, labels, compact, changed, [], []);
        }

        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        var buttons = new List<ToggleButton>();

        void Paint()
        {
            var current = Get(values, key);
            if (!choices.Contains(current))
            {
                current = choices[0];   // a choice this agent doesn't offer ("pick" for agy) runs as the first — shown so
            }

            for (var i = 0; i < buttons.Count; i++)
            {
                buttons[i].IsChecked = choices[i] == current;
            }
        }

        for (var i = 0; i < choices.Count; i++)
        {
            var choice = choices[i];
            var button = new ToggleButton
            {
                Content = labels[i],
                FontSize = compact ? 12 : 13,
                Padding = compact ? new Thickness(7, 2, 7, 3) : new Thickness(9, 3, 9, 4),
                MinWidth = 0,
                MinHeight = 0,
            };
            button.Click += (_, _) =>
            {
                Set(values, key, choice);
                Paint();
                changed();
            };
            buttons.Add(button);
            panel.Children.Add(button);
        }

        Paint();
        return panel;
    }

    /// <summary>What the "Older versions" item stands for in the list of values (no model is called this).</summary>
    private const string OlderItem = "\u0001older";

    /// <summary>
    /// The model or effort list. A model the list doesn't have can be typed into it (models come out almost daily); a value
    /// chosen earlier that the list no longer has stays shown as an item of its own. The older versions of the models wait behind
    /// one "Older versions" item that opens them in place (user 12-08) — open from the start when one of them is the choice.
    /// </summary>
    private static ComboBox Dropdown(LaunchOptions values, LanguageStrings text, string key, IReadOnlyList<string> choices,
        IReadOnlyList<string> labels, bool compact, Action changed, IReadOnlyList<string> older, IReadOnlyList<string> olderLabels)
    {
        var typed = key == LaunchOptionDefs.Model;
        var combo = new ComboBox
        {
            MinWidth = compact ? 150 : 180,
            IsEditable = typed,
            PlaceholderText = typed ? text.ModelTyped : string.Empty,
            FontSize = compact ? 12 : 14,
        };
        var shown = choices.ToList();   // what each item stands for
        foreach (var label in labels)
        {
            combo.Items.Add(label);
        }

        if (older.Count > 0)
        {
            if (older.Contains(Get(values, key)))
            {
                shown.AddRange(older);
                foreach (var label in olderLabels)
                {
                    combo.Items.Add(label);
                }
            }
            else
            {
                shown.Add(OlderItem);
                combo.Items.Add(text.ModelOlder);
            }
        }

        if (Get(values, key) is { Length: > 0 } own && !shown.Contains(own))
        {
            // typed earlier, or a level this list no longer has: an item of its own (Text set before the list is on screen was
            // wiped — PC 12-02)
            shown.Add(own);
            combo.Items.Add(typed ? own : text.EffortLabel(own));
        }

        combo.SelectedIndex = Math.Max(0, shown.IndexOf(Get(values, key)));
        var opening = false;
        combo.SelectionChanged += (_, _) =>
        {
            if (opening || combo.SelectedIndex < 0)
            {
                return;
            }

            var at = combo.SelectedIndex;
            if (shown[at] != OlderItem)
            {
                Set(values, key, shown[at]);
                changed();
                return;
            }

            // "Older versions": put the choice back, open them where the item was, and keep the list open
            opening = true;
            combo.SelectedIndex = Math.Max(0, shown.IndexOf(Get(values, key)));
            shown.RemoveAt(at);
            combo.Items.RemoveAt(at);
            shown.InsertRange(at, older);
            for (var i = 0; i < olderLabels.Count; i++)
            {
                combo.Items.Insert(at + i, olderLabels[i]);
            }

            combo.SelectedIndex = Math.Max(0, shown.IndexOf(Get(values, key)));
            opening = false;
            combo.DispatcherQueue.TryEnqueue(() => combo.IsDropDownOpen = true);
        };
        if (typed)
        {
            combo.TextSubmitted += (_, e) =>
            {
                var name = e.Text.Trim();
                if (combo.Items.Cast<object>().Any(i => string.Equals(i as string, name, StringComparison.OrdinalIgnoreCase)))
                {
                    return;   // a listed one: the combo selects it (SelectionChanged)
                }

                if (Core.Models.ModelCatalog.IsUsableName(name))
                {
                    // not handled: the combo keeps the typed text as its value (handled, it went back to the old choice — PC 12-02)
                    Set(values, key, name);
                    changed();
                }
                else
                {
                    e.Handled = true;
                    combo.Text = string.Empty;
                    combo.SelectedIndex = Math.Max(0, shown.IndexOf(Get(values, key)));
                }
            };
        }

        return combo;
    }

    private static (IReadOnlyList<string> Choices, IReadOnlyList<string> Labels) ChoicesFor(
        IsleBarSettings settings, LanguageStrings text, string key)
    {
        switch (key)
        {
            case LaunchOptionDefs.Model:
            {
                var models = Lineup(settings).Newest;
                return (LaunchOptionDefs.ModelChoices(models), [text.Model.Choices[0], .. models.Select(m => ModelLabel(settings, m, false))]);
            }

            case LaunchOptionDefs.Session:
            {
                var choices = LaunchOptionDefs.SessionChoicesFor(settings.Agent);   // agy: no "pick"
                return (choices, [.. text.Session.Choices.Take(choices.Count)]);
            }
            case LaunchOptionDefs.Effort:
            {
                // the levels the agent's models have (Codex: up to "ultra"; Claude: low…max with xhigh — claude --help, 12-02)
                IReadOnlyList<string> choices = ["default", .. settings.EffortChoicesFor(settings.Agent)];
                return (choices, [.. choices.Select(text.EffortLabel)]);
            }
            default:
                return (LaunchOptionDefs.PermChoices, text.Perm.Choices);
        }
    }

    /// <summary>
    /// The model list split into the newest of each model name and the older versions (user 12-08) — for Claude, Codex and
    /// Antigravity, whose ids follow their maker's pattern. An added agent's list stays as it is.
    /// </summary>
    private static (IReadOnlyList<string> Newest, IReadOnlyList<string> Older) Lineup(IsleBarSettings settings)
    {
        var models = settings.ModelsFor(settings.Agent);
        return settings.Agent is AgentKind.Claude or AgentKind.Codex or AgentKind.Antigravity
            ? Core.Models.ModelLineup.Split(models)
            : (models, []);
    }

    private static (IReadOnlyList<string> Choices, IReadOnlyList<string> Labels) OlderModels(IsleBarSettings settings)
    {
        var older = Lineup(settings).Older;
        return (older, [.. older.Select(m => ModelLabel(settings, m, true))]);
    }

    /// <summary>
    /// How a model reads in the list, by one rule for Claude, Codex and Antigravity (user 12-08): Opus, Sol, Mythos; Opus 4.8 and
    /// Sol 6 among the older ones; Antigravity, which mixes makers, with the maker in front (Gemini Neon, Claude Opus). An id that
    /// doesn't tell its model shows the name its agent gave it (<c>gemini-pro-orchestrator</c> → "Orchestrator (Carbon)"), else
    /// the id. An added agent's models stay ids.
    /// </summary>
    private static string ModelLabel(IsleBarSettings settings, string model, bool older)
    {
        if (settings.Agent is AgentKind.Claude or AgentKind.Codex or AgentKind.Antigravity
            && Core.Models.ModelLineup.Label(model, older, withMaker: settings.Agent == AgentKind.Antigravity) is { } label)
        {
            return label;
        }

        return settings.ModelNameFor(settings.Agent, model) ?? model;
    }

    private static string Get(LaunchOptions values, string key) => key switch
    {
        LaunchOptionDefs.Session => values.Session,
        LaunchOptionDefs.Model => values.Model,
        LaunchOptionDefs.Effort => values.Effort,
        _ => values.Perm,
    };

    private static void Set(LaunchOptions values, string key, string value)
    {
        switch (key)
        {
            case LaunchOptionDefs.Session: values.Session = value; break;
            case LaunchOptionDefs.Model: values.Model = value; break;
            case LaunchOptionDefs.Effort: values.Effort = value; break;
            default: values.Perm = value; break;
        }
    }
}
