<h1 align="center">IsleBar</h1>

<p align="center">
  <b>Dynamic Island for the Windows 11 taskbar: music, timers, notifications, search — and AI status.</b><br>
  See what is happening right where the search box already is — the song, a countdown, a download, a quick notice — and
  when Claude Code, Codex or Antigravity is working or done, and when Claude Code or Codex needs you.
</p>

<p align="center">
  <picture><source media="(prefers-color-scheme: dark)" srcset="docs/media/hero-dark.webp"><img src="docs/media/hero-light.webp" width="860" alt="IsleBar in the Windows 11 taskbar: Claude working, needs you, done"></picture>
</p>

<p align="center">
  <a href="../../releases/latest"><b>⬇&nbsp;Download for Windows&nbsp;11</b></a>
  &nbsp;·&nbsp; <a href="https://apps.microsoft.com/detail/9P1L4TH02NRQ?cid=readme">Microsoft Store</a>
  &nbsp;·&nbsp; <a href="https://ds3owl.github.io/islebar/">Website</a>
  &nbsp;·&nbsp; <a href="#what-it-does">Features</a>
  &nbsp;·&nbsp; <a href="#install">Install</a>
</p>

<p align="center">or in a terminal: <code>winget install ds3owl.IsleBar</code></p>

<p align="center">
  <img alt="Windows 11" src="https://img.shields.io/badge/Windows-11-0078D4">
  <img alt="Licence MIT" src="https://img.shields.io/badge/licence-MIT-blue">
  <img alt="Works with Claude Code" src="https://img.shields.io/badge/works%20with-Claude%20Code-555">
  <img alt="Works with Codex" src="https://img.shields.io/badge/works%20with-Codex-555">
  <img alt="Works with Antigravity" src="https://img.shields.io/badge/works%20with-Antigravity-555">
  <img alt="Free" src="https://img.shields.io/badge/price-free-2ea44f">
</p>

> [!TIP]
> **Works great with**
> - **[Claude Code](https://code.claude.com/docs/en/overview)**, **[Codex CLI](https://github.com/openai/codex)** or **[Antigravity CLI](https://antigravity.google/docs/cli)** — ask from the bar and see *working · needs you · done* (Antigravity: *working · done*). Another AI CLI can be added in Settings › AI (reports done only).
> - **[Everything](https://www.voidtools.com/downloads/)** (voidtools, free) — press <kbd>Tab</kbd> to search every file on your PC instantly.
> - **Any web browser** — web search results open there.
>
> IsleBar runs on **Windows 11** (x64), with the taskbar search box shown as a box or an icon.

> [!NOTE]
> IsleBar is used daily on the author's PC, but your taskbar setup may differ. If something
> looks wrong, please [open an issue](../../issues/new/choose) — the installer version tells you on the bar when a fix is released.

IsleBar replaces the taskbar search box with a pill you can actually type into, and the pill itself becomes the status
display: an AI coding agent that is **working**, that **needs your answer** (orange), or that is **done** (green); the song
that is playing; a countdown; a download. It never floats a window over your screen for status — the pill stays exactly
where the search box already was, and only its *contents* change.

> **Unofficial and unaffiliated.** IsleBar is a hobby project. It is not made by, endorsed by, or connected to
> Anthropic PBC, OpenAI or Google. "Claude" and "Claude Code" are
> trademarks of Anthropic PBC; "OpenAI" and "Codex" are trademarks of OpenAI; "Antigravity" and "Gemini" are
> trademarks of Google LLC. Glyphs come from *Segoe Fluent Icons*,
> which is part of Windows.

## What it does

### Ask your AI agent — from the taskbar

<p align="center"><picture><source media="(prefers-color-scheme: dark)" srcset="docs/media/ask-dark.webp"><img src="docs/media/ask-light.webp" width="720" alt="Typing a question into the IsleBar pill in the Windows 11 taskbar"></picture></p>

Click the pill (or press <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>C</kbd>), type what you want done, and press <kbd>Enter</kbd>.
A new terminal opens and runs Claude Code, Codex or Antigravity with your question, so you never have to open a terminal and
type the command yourself.

- <kbd>↑</kbd> / <kbd>↓</kbd> walk through your last 50 questions.
- Long questions get a wrapped preview above the bar, so you can read what you typed. <kbd>Shift</kbd>+<kbd>Enter</kbd>,
  or pasting several lines, opens a multi-line compose box.
- The ⌄ button holds the launch options you pinned: **session** (new · continue · resume), **model**, **effort**,
  **permissions** (auto · plan · ask · allow all) and **remote control**. A fresh install starts on *auto* permissions.
  It also has timer buttons (your quick timers and Pomodoro). Settings › General › *Arrow (⌄) menu* turns the AI options
  and the timers on or off; with both off, the arrow is hidden.
- **Model and effort** are lists read from the agent itself (`codex debug models`, `agy models`), about every six
  hours, so new models show up without an IsleBar update. Type any model name straight into the list.
- **No AI agent?** Settings › AI › *None* uses the bar without one: the AI options go away, file and web
  search stay, and a typed time like `25m` still starts a timer (put it in quotes, `"25m"`, to search for it instead).

<p align="center"><picture><source media="(prefers-color-scheme: dark)" srcset="docs/media/options-dark.webp"><img src="docs/media/options-light.webp" width="560" alt="The launch options under the ⌄ button: session, model, remote control"></picture></p>

### Drop a file, then ask

<p align="center"><picture><source media="(prefers-color-scheme: dark)" srcset="docs/media/drop-dark.webp"><img src="docs/media/drop-light.webp" width="720" alt="A screenshot dropped on the bar, a long question, Claude Code working in a terminal"></picture></p>

Drag a file onto the pill — a screenshot of an error, a log, a document — and its path goes straight into the box, ready for
your question. Type what you want, press <kbd>Enter</kbd>, and your AI agent opens it as part of the task.
Drop several at once if you like; the pill shows *Attach to prompt* while you hover.

**Or make it do something else.** In Settings › *Drop command*, give IsleBar any program or script and every file you drop
is handed to it instead (folders are zipped first). The pill shows *sending*, then *sent* or *failed*.

**How I use it:** my drop command is a small script of mine that sends whatever I drop to my phone over Telegram — I drop a
file on the taskbar and pick it up on my phone a few seconds later. That script isn't part of IsleBar; any command you like
works the same way.

### Working · needs you · done

<p align="center"><picture><source media="(prefers-color-scheme: dark)" srcset="docs/media/hero-dark.webp"><img src="docs/media/hero-light.webp" width="860" alt="Claude working, then needs you with an orange border, then done with a green border"></picture></p>

While the agent works, the pill shows **Claude working** and your question — so you can switch to something else and
still see, from the corner of your eye, where it is.

- **Orange border — it needs you.** The agent is asking for permission or has a question. Answer it in the terminal and
  the pill soon goes back to *working*.
- **Green border — it is done**, with a soft chime. Click or type in the terminal to clear it. In the Codex desktop
  app, clicking or typing clears only the open conversation's completion. If IsleBar cannot tell which conversation
  is open, click the bar to dismiss the alert.
- Running several sessions? The most urgent one is shown and a small dot tells you there is more.
- **Usage limits and failures.** When Claude Code or Codex hits its plan's usage limit, the pill says so in red with the time it
  resets ("Claude usage limit · resets at 18:59") and keeps it up until then; ✕ removes it earlier, and when the reset time is
  not known it stays for an hour. A turn stopped by another error (sign-in expired, billing, busy servers) shows why. And the first time a 5-hour or weekly window passes 90%, a short heads-up appears.
- The chime stays quiet during Do Not Disturb; Settings can also mute it while a game or video is full screen.
- This comes from hooks the installer adds to Claude Code, Codex and Antigravity — see [Claude Code, Codex and Antigravity](#claude-code-codex-and-antigravity).

### Codex, too

<p align="center"><picture><source media="(prefers-color-scheme: dark)" srcset="docs/media/codex-dark.webp"><img src="docs/media/codex-light.webp" width="720" alt="Codex working, then done"></picture></p>

Codex CLI (0.15x and later) gets the same *working · needs you · done*. IsleBar looks for the Codex mark in your
editor's Codex extension or the installed OpenAI.Codex app. IsleBar ships no OpenAI logo. Effort is sent as
`-c model_reasoning_effort=…`, with the levels Codex lists for each model; remote control is not available for Codex.

### Antigravity, and any AI CLI you add

**Antigravity (Gemini)** — Google's [Antigravity CLI](https://antigravity.google/docs/cli) (`agy`) — is a choice in
Settings › AI next to Claude Code and Codex, with the same options: conversation (new or recent), model, effort,
permissions and remote control. The bar shows it *working* and *done*. agy has no hook for the moment it asks for
permission, so the pill stays on *working* while it waits. After a one-click update, choose Antigravity once in
Settings › AI to connect its hooks.

**Any other AI CLI**: Settings › AI › *Add your own…* — a name and a command (`{prompt}` marks where the question
goes), plus an optional model option (`{model}`) and a command that lists the models. To see *done* on the bar, copy
the `islebar push` line shown there into the tool's own hook or notify setting. While an agent without a logo of
its own works, the pill shows an "in progress" icon.

### Timers, pomodoro and a stopwatch

<p align="center"><picture><source media="(prefers-color-scheme: dark)" srcset="docs/media/timer-dark.webp"><img src="docs/media/timer-light.webp" width="720" alt="Typing 25m into the bar starts a 25-minute timer"></picture></p>

Type a duration and press <kbd>Enter</kbd> — `25m`, `90s`, `1h 30m`, `0.5m` (up to 24 hours). The pill counts down,
with only the digits that change rolling over.

- Hover the timer for ⏸ / ▶ and ✕. Starting a new one while another runs asks before replacing it.
- When it ends you hear the Windows notification sound and the pill shows *⏱ Done* with a blinking green border.
  Settings › Timer › *After a timer ends, show it for* chooses how long: 10 seconds (the default), 1 minute, until you
  click, or your own time. If music is playing, the song stays on the pill and only the border tells you the timer
  ended; a short notice can still show for a moment, then the finished timer comes back. The first click only dismisses it.
- Right-click the bar for quick timers (5 and 25 minutes by default, editable), **Pomodoro** (4 × 25 minutes of focus with
  5-minute breaks and a 15-minute long break, all adjustable) and a **Stopwatch**.

<p align="center"><picture><source media="(prefers-color-scheme: dark)" srcset="docs/media/menu-dark.webp"><img src="docs/media/menu-light.webp" width="560" alt="The right-click menu: quick timers, pomodoro, stopwatch"></picture></p>

### Find any file — instantly

<p align="center"><picture><source media="(prefers-color-scheme: dark)" srcset="docs/media/files-dark.webp"><img src="docs/media/files-light.webp" width="720" alt="File search results appearing above the taskbar as you type"></picture></p>

Press <kbd>Tab</kbd> to switch the bar to file search and start typing: the eight most recently changed matches appear
above the taskbar as you type, from every drive, powered by [Everything](https://www.voidtools.com/).

- <kbd>↑</kbd> / <kbd>↓</kbd> to choose, <kbd>Enter</kbd> to open, <kbd>Ctrl</kbd>+<kbd>Enter</kbd> to show it in File Explorer.
  <kbd>Esc</kbd> clears the box and takes you back to where you were.
- <kbd>Tab</kbd> again switches to **web search**, which opens your default browser with an engine that suits your
  language (Google, Bing, DuckDuckGo, NAVER, Daum, Yahoo! JAPAN, Baidu, Qwant, Ecosia… — you can pick one in settings).

<p align="center"><picture><source media="(prefers-color-scheme: dark)" srcset="docs/media/websearch-dark.webp"><img src="docs/media/websearch-light.webp" width="560" alt="Tab switches the bar to web search"></picture></p>

- **Apps come first.** The apps whose names match — Store apps such as Calculator too — sit above the files with their
  own icons, and <kbd>Enter</kbd> opens them like the Start menu does. App search does not need Everything, and apps are
  found by their English names as well (*calc* finds Calculator on non-English Windows). Settings › Search ›
  *Show apps in file search* turns this off.
- Everything must be installed and running for the files; if it isn't, the bar says so (apps still show).
- Settings › Search sets the order <kbd>Tab</kbd> goes through (and turns modes off). *Scroll to switch modes* (off by
  default) lets the mouse wheel over the empty box step through them, in the same order.

### Downloads

<p align="center"><picture><source media="(prefers-color-scheme: dark)" srcset="docs/media/downloads-dark.webp"><img src="docs/media/downloads-light.webp" width="720" alt="A download in progress, then done"></picture></p>

Downloads from Chrome, Edge, Firefox and other browsers show on the pill while they run, and *Done* with the file
name when they finish — click it to see the file in File Explorer. Transfers sent to the bar by scripts or the
`islebar` command (see [Feeding the isle](#feeding-the-isle)) also show the percentage and time left.

### Music

<p align="center"><picture><source media="(prefers-color-scheme: dark)" srcset="docs/media/music-dark.webp"><img src="docs/media/music-light.webp" width="720" alt="Now playing with album art and level bars tinted to the album"></picture></p>

Whatever a music app is playing — Spotify and most others, through Windows' media controls — shows
with its album art, level bars and a progress line tinted to the album's colour. Hover for ⏮ ⏯ ⏭. When an agent
finishes during a song, the green border lights up without hiding the music.

### Notices

<p align="center"><picture><source media="(prefers-color-scheme: dark)" srcset="docs/media/notices-dark.webp"><img src="docs/media/notices-light.webp" width="720" alt="Headphones connected notice on the bar"></picture></p>

Short, quiet notices appear for a moment and then get out of the way — no pop-up windows:

| Notice | Shown |
|---|---|
| Charger plugged in / out | 2–3 seconds, with the battery level |
| **Low battery** (20% or less, not charging) | until you plug in — with a **red** border |
| Bluetooth device connected / disconnected | 2–3 seconds (with its battery, if it reports one) |
| Internet lost / back | 10 seconds / 2 seconds |
| Something copied (text that looks like a password or key is masked) | 1.5 seconds |
| CPU or memory under heavy load for 30 seconds | 10 seconds, with the busiest app |
| Focus session on | while it is on |
| Calendar event (from your ICS link) | counting down before it starts, and for a minute after |
| Microphone or camera in use | a moment, then a small orange dot while in use |

Colours mean the same everywhere: **orange** when an agent needs your answer, **red** when something needs fixing — a
low battery, or an agent stopped by its usage limit or an error — and **green** when something is done. Everything else
stays plain. The words on the pill say the same thing, so the colour is never the only sign. Settings › Appearance ›
*Border colours* lets you pick other colours for done, needs an answer, warning and drop.

**Missed one?** Right-click the bar › *Recent notices* lists every notice since IsleBar started, newest first, and
scrolls when there are more than fit (from the keyboard: the menu key or <kbd>Shift</kbd>+<kbd>F10</kbd> in the empty
box). Settings › Notices › *Show recent notices on hover* (off by default) opens the list when the mouse rests on the
pill for a second. Copied items are masked as in the notice, and
*Include copied items* leaves them out. The list lives in memory only; *Clear* empties it.

### Light and dark

<p align="center"><picture><source media="(prefers-color-scheme: dark)" srcset="docs/media/theme-dark.webp"><img src="docs/media/theme-light.webp" width="720" alt="The bar switching from light to dark mode with Windows"></picture></p>

IsleBar follows your Windows theme and recolours itself the moment you switch — no restart.

### And a few more

- **Windows notifications on the isle** (off by default) — reads the local notification database and shows new messages
  on the pill.
- **Native mode** (off by default) — makes the real taskbar search box transparent from inside explorer, so it never shows
  through when taskbar icons shift. See [how it works](#native-mode--how-it-works).
- **Glass edge** — an optional light edge around the pill.

Motion uses spring curves: the pill squishes and springs back when something new arrives, old content blurs out before new content rises in, and timer digits roll only where they change.

Settings are split into tabs — General, AI, Search, Notices, Timer, Appearance — and reopen on the tab you used last.
Right-click the bar › *Settings* opens them.

Ten UI languages: English · 简体中文 · 繁體中文 · Français · Deutsch · Italiano · 日本語 · 한국어 · Português · Español.

## Install

Three ways: the installer below, the [Microsoft Store](https://apps.microsoft.com/detail/9P1L4TH02NRQ), or
`winget install ds3owl.IsleBar` in a terminal (it fetches the same installer).

1. Download `IsleBar-Setup-<version>.exe` and run it. It installs for your user only (no admin rights) into
   `%LOCALAPPDATA%\IsleBar`, and bundles everything it needs (.NET and the Windows App SDK).
2. Pick the options: **start IsleBar when I sign in**, and **connect Claude Code / Codex / Antigravity notifications** (see below).
3. The pill appears over the taskbar search box. Right-click it for timers, recent notices, settings and to close it; ⌄ opens launch options, timers and ⚙ settings.

The installer here is **not code-signed**. Windows SmartScreen may say "Windows protected your PC" — choose
*More info → Run anyway*. On a PC with **Smart App Control** turned on, unsigned apps are blocked outright.
The [Microsoft Store version](https://apps.microsoft.com/detail/9P1L4TH02NRQ) is signed by Microsoft, so neither happens there.

**Uninstall** from *Settings › Apps*. It stops the bar, gives the real search box back, restores any Windows
notification banners IsleBar had hidden, and removes only IsleBar's own hooks. Your settings stay in
`%LOCALAPPDATA%\IsleBar` in case you reinstall. *Microsoft Store version:* the Store gives apps no uninstall step, so
turn off **Connect Claude Code / Codex / Antigravity** in IsleBar's settings before uninstalling — otherwise the agents
keep calling a command that is no longer there.

Requires Windows 11 (x64) with the taskbar search box shown as a box or icon.

## Claude Code, Codex and Antigravity

With the notifications option on, the installer adds hooks that call `islebar hook`:

| Agent | Where | What lights up |
|---|---|---|
| Claude Code | `~/.claude/settings.json` (`Notification`, `Stop`, `StopFailure`, `SessionEnd`, `UserPromptSubmit`, `PostToolUse`, `PostToolUseFailure`, and a `statusLine` if you have none — it shows "5h 42% \| 7d 17%" and is how the bar sees your plan usage) | working · needs you (orange) · done (green, with a chime) · usage limit / stopped (red) |
| Codex 0.15x+ | `~/.codex/hooks.json` (`UserPromptSubmit`, `PermissionRequest`, `PostToolUse`, `Stop`, `SessionEnd`) | the same |
| Antigravity CLI | `~/.gemini/config/hooks.json` (an `islebar` entry: `PreInvocation`, `Stop`) | working · done |

Your other hooks are left alone, and `settings.json` is backed up first. **Codex asks you to trust new hooks once** —
the first time you start it after installing, choose *Trust all and continue* (or review them with `/hooks`).
A finished task stays green until you look at that terminal, click the bar, or close the session.

To connect or disconnect by hand: `installer\hooks.ps1 -Apply` / `-Revert`.

Launch options (⌄ and settings) choose session, model, effort, permissions and remote control. A fresh install
starts on **auto** permissions; "allow all" (`--dangerously-skip-permissions`) is there if you want it.

## Privacy

IsleBar runs entirely on your PC and sends nothing about you anywhere. The only network requests it makes on its own
are fetching Claude Code's model-alias list from `code.claude.com` (at start and every six hours), a daily check of
GitHub for a newer IsleBar (can be turned off; the setup is downloaded only when you choose to update) and, if you set
one, your calendar's ICS link (every 10 minutes). Web searches open in your browser.

**Crash reports are opt-in** (a setup checkbox, unticked by default, and a switch in settings). When on, a crash sends only
the error type, where in IsleBar's code it happened, the app and Windows versions and basic device info (processor,
memory, language/region format) — never window titles, files, paths, prompts, logs, names or your IP address. Details: [privacy policy](docs/privacy.html).

- *Windows notifications on the isle* (off by default) reads the local notification database to show messages on the pill.
- *Copied text* notices mask anything a password manager marks as secret, or that looks like a password.
- Logs stay in `%LOCALAPPDATA%\IsleBar\logs` (rotated).

## Layout

| Piece | What |
|---|---|
| `src/IsleBar.Core` | Platform-agnostic logic: settings, localization, argument building, isle state and selection, timers/pomodoro, spring curves, album tint, notice rules, ICS calendar parsing. Covered by unit tests (`tests/IsleBar.Core.Tests`). |
| `src/IsleBar.Cli` | `islebar push` / `islebar timer` / `islebar hook` — how other programs (and the AI agents' hooks) feed the isle. |
| `src/IsleBar.App` | The WinUI 3 app (Windows App SDK 1.6). |
| `native/IsleBarTap` | Optional C++ module for native mode. A prebuilt `dist/IsleBarTap.dll` is included; `build.cmd` rebuilds it (Visual Studio 2022 Build Tools + Windows SDK 10.0.26100). |

## Building

```sh
dotnet test tests/IsleBar.Core.Tests   # Core tests — Windows (some run the setup's PowerShell script)
dotnet build src/IsleBar.App           # Windows 11 only
```

`run_dev.ps1 -Build` builds and starts the app through the signed `dotnet.exe` host
(useful when Smart App Control blocks unsigned executables).

## Native mode — how it works

Windows exposes a documented diagnostics channel for XAML apps (`InitializeXamlDiagnosticsEx`,
the one Visual Studio's Live Visual Tree uses). IsleBar uses it to load `IsleBarTap.dll` into
`explorer.exe`, find the taskbar's `SearchButtonControl`, and set its **opacity** to 0 — layout,
hit testing and accessibility are untouched, so the space stays reserved. The module restores the
search box when IsleBar exits (including crashes) or when the setting is turned off, and IsleBar
re-attaches it after explorer restarts. It is off by default.

## Feeding the isle

Either drop a UTF-8 JSON file into `%LOCALAPPDATA%\IsleBar\state\` (any `*.json` name), or into `%TEMP%\tgprog\` named
`tgprog_*.json`…

```json
{ "kind": "transfer", "title": "📥 phone → PC", "name": "holiday.mp4",
  "stage": "upload", "total": 81920000, "done": 4096000, "state": "run" }
```

…or let the CLI write it for you (one line, in PowerShell; the Store version also has it as plain `islebar`):

```powershell
& "$env:LOCALAPPDATA\IsleBar\bin\islebar.exe" push --id phone --kind transfer --title "📥 phone → PC" --name holiday.mp4 --total 81920000 --done 4096000 --state run
```

Give an `--id` and push again with the same id to update one pill (without it, every call adds a new one).
`islebar.exe help` lists all commands. Files that haven't been touched for two minutes are ignored, so a crashed
producer can't leave a stale pill behind. Windows PowerShell's `Out-File` writes UTF-16 — use
`Set-Content -Encoding UTF8` (or the CLI) for the JSON route.

## Guides

- [Get notified on Windows when Claude Code finishes](https://ds3owl.github.io/islebar/guide/claude-code-notification-windows/)
- [Show the song that is playing on the taskbar](https://ds3owl.github.io/islebar/guide/now-playing-taskbar/)
- [Put a pomodoro timer on the taskbar](https://ds3owl.github.io/islebar/guide/pomodoro-timer-taskbar/)

## FAQ

**Is it free?** Yes — free and open source (MIT). No account, no ads.

**How do I get notified when Claude Code, Codex or Antigravity finishes on Windows?** Install IsleBar and connect
them (one checkbox in setup). The bar turns orange when Claude Code or Codex needs your answer and green with a soft
chime when the task is done — no more watching the terminal.

**Do I need Claude Code, Codex or Antigravity?** Only for the AI part (asking from the bar and seeing *working · needs you · done*).
Music, timers, downloads, notices and web search work without them; file search needs [Everything](https://www.voidtools.com/).

**Windows says "Windows protected your PC".** The installer isn't code-signed. Click *More info → Run anyway*, or get
IsleBar from the [Microsoft Store](https://apps.microsoft.com/detail/9P1L4TH02NRQ), which Microsoft signs.

**Does IsleBar collect or send anything?** Nothing about you leaves your PC. Crash reports are opt-in and contain only the
error, versions and basic device info — see [Privacy](#privacy).

**How do I get my normal search box back?** Right-click the bar → *Close search bar*, or uninstall from *Settings › Apps*.
Either way the Windows search box comes back.

**Which languages?** English, 简体中文, 繁體中文, Français, Deutsch, Italiano, 日本語, 한국어, Português, Español —
it follows your Windows language, or pick one in settings.

## Help, bugs and ideas

- **Something broken?** [Report a bug](../../issues/new?template=bug_report.yml) — say what you did and what happened.
  The log is at `%LOCALAPPDATA%\IsleBar\logs\islebar.log`; attaching it helps a lot, but look through it first —
  it can contain window titles and file names.
- **An idea?** [Suggest a feature](../../issues/new?template=feature_request.yml).
- **A question?** [Ask here](../../issues/new?template=question.yml) or in [Discussions](../../discussions) — first check the FAQ above.
- **No GitHub account?** Email [imchangwoo@outlook.com](mailto:imchangwoo@outlook.com).

Crash reports, if you turned them on, contain no personal data; anything else you share is your choice.

## Support IsleBar

IsleBar is free and stays free. If it saves you time, you can support its development through
[GitHub Sponsors](https://github.com/sponsors/ds3owl) — one-off or monthly. Bug reports, ideas and pull requests help just as much.

## Licence

Copyright (c) 2026 ds3owl. IsleBar is released under the **MIT License** — see [LICENSE](LICENSE).

Use it, change it, build on it, ship it — just keep the copyright and licence notice with your copy. If you make
something from it, a link back is appreciated, and fixes, ideas and feedback are very welcome here.
IsleBar comes with **no warranty** (see the licence). Third-party parts keep their own licences — see
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

---

## Trademarks

- Claude and Claude Code are trademarks of Anthropic. The Claude icon shown in the bar is read at runtime from your own installed `claude.exe`; IsleBar does not ship it.
- OpenAI and Codex are trademarks of OpenAI. IsleBar reads the mark from your installed Codex extension or desktop app and uses a Windows glyph if neither supplies it. IsleBar is not affiliated with or endorsed by OpenAI or Anthropic.
- Everything and the Everything SDK are by voidtools.
- Pretendard font by Kil Hyung-jin (orioncactus), bundled under the SIL Open Font License 1.1 — see `Assets/Fonts/Pretendard-OFL.txt`.
