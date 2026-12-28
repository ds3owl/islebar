# Changelog

## 0.3.4 (2026-12-28)

### Fixed
- *Claude needs you* goes out soon after you allow a command, usually within ten seconds, also when that command runs for
  long. It used to stay until the command had finished. This needs Claude Code 2.1.162 or later.
- *Claude needs you* goes out within a few seconds when you refuse a permission and tell Claude what to do instead, and in
  most cases when you answer an MCP server's form, not only when its tool has finished.
- *Claude needs you* no longer goes out when another agent of the same session finishes something while the question is
  still open. In rare cases it still can, for example when two questions are open at once and you allow the first.
- A subagent's question stays on the pill when the main conversation fails. The failure is shown, for its full time, once
  the question is answered.
- A failure notice comes back after a subagent's later question. The question used to replace it, and Codex then showed a
  green *done*.
- *Claude needs you* goes out when the agent that asked is stopped, and the pill no longer stays on *working* afterwards
  when nothing else runs.
- Stopping an agent with Esc no longer leaves the pill on *working* for hours when a subagent finishes a command or asks
  something at that moment.
- *Codex needs you* no longer stays on after you allow a command that keeps running, such as a dev server, while an older
  script of the same agent is still open. It goes out with the agent's next step.
- The pill no longer goes empty while Claude works on after one of its tool calls was aborted.
- Codex no longer shows *working* after everything has ended when a subagent's last question was reviewed automatically.
- A broken emoji in a session's title or prompt no longer stops that session's notices.
- A weekly usage limit stays on the pill until it resets, when IsleBar knows the reset time. It used to disappear after a
  day.
- With a custom `CODEX_HOME`, looking at a finished conversation in the Codex app clears its green border.
- Opening the ⌄ menu while you are writing no longer deletes what you wrote. If you close the menu by clicking another
  window, your text is back when you open the box again within five minutes.
- Esc closes the ⌄ menu when it was opened while you were writing, and after you picked a model in it. It stayed open
  until something was clicked, and after a model was picked the next letters went into the model box. While a name you
  typed stands in the model box, the first Esc takes the name back and the second closes the menu.
- Pressing ↑ on a question with several lines brings back the whole question, not only its first line, and ↑ goes on to
  older ones.
- A long question you closed with Esc is kept when the bar restarts itself, for example after a display scale change. Press
  Shift+Enter in the empty AI box to get it back.
- A long question is no longer lost when another window comes to the front just as the long-question box opens.
- Letters typed and text pasted right after Shift+Enter are no longer lost while the long-question box opens.
- Screen readers now read the gear button in the ⌄ menu as "Settings".
- The ⌄ menu, the recent list and the settings window no longer close by themselves shortly after a start, when the bar
  restarted for a new model list. The restart waits until you are done.
- The input box has the right size when you start typing just after the display scale changed. Its right side was cut off.
- The long-question box keeps its right size and place when the display scale changes while it is open, and a message card
  no longer covers it.
- Enter no longer replaces the running timer after the question about it has gone from the box.
- A paste that another program does not hand over no longer restarts the bar.
- Text pasted from Word with a manual line break is no longer cut off at the break. It opens in the long-question box.
- A web search with a text too long for an address no longer closes the bar. Enter then does nothing, and the text stays.
- When Explorer restarted while you were typing, the input box could open the next time without receiving what you typed.
  It now takes the keyboard.
- Enter in file search opens the result that is highlighted. It could open a different one when the list was filled again,
  open a file although an app matched, or open something while you were still typing. A very quick Enter now waits for the
  app list.
- Right-clicking or middle-clicking a search result no longer opens it, and the list stays open.
- A mouse resting where the results appear no longer changes which result is selected.
- On low screens the arrow keys could reach a search result that was cut off. Only rows that fit are shown now.
- App search finds English names such as IntelliJ on a Turkish Windows.
- File search no longer goes without apps for two minutes when Windows returned an empty app list.
- With the taskbar at the top of the screen, results, the ⌄ menu and message cards open below the pill. They opened over the
  input box or off the screen.
- With the taskbar at the left or right of the screen, the input box opens at the bottom centre of the screen with its
  windows above it. It opened in odd places.
- With an auto-hide taskbar, Ctrl+Alt+C opens the input box fully on the screen with the results above it. It could open
  below the edge of the screen. So could *Replace the running timer?* asked from the right-click menu, and a message card
  could open where the taskbar comes out.
- With an auto-hide taskbar, the input box stays in front when the taskbar slides out while you type.
- With the small taskbar, a taskbar size setting in new Windows 11 builds, the pill takes the size of the search box. It
  used to cover part of the Start button and of the first app button.
- Switching to a main monitor with another scale while typing no longer leaves the input box on the old monitor, and an
  open results list, ⌄ menu or long-question preview moves along.
- With monitors of different scales, the first message card has the right size.
- Clicking a window that covers a message card no longer opens the message's app.
- Over Remote Desktop the pill keeps moving while the PC's own monitor is off.
- *Hide the real search box* works again after its helper file was only partly copied.
- A new song's cover and colour replace those of the song before it. In some music apps the old cover stayed under the new
  title, and a song without a cover kept the colour of the album before it.
- A song whose cover cannot be read keeps the note icon instead of showing an empty circle for a moment, and the note icon
  no longer lands on top of another item's icon.
- Playback in Firefox, such as videos, no longer shows up as music or pushes your music player off the pill. Browsers are
  left out of the music display, and Firefox from its own installer was not recognised as one.
- When more than 20 notifications arrive at once, the rest no longer wait for the next one, and a long notification no
  longer ends in a broken character.
- A notification with a long text no longer makes the recent list wider. The text is cut off with an ellipsis.
- Windows' own notification pop-ups come back when *Show Windows notifications only on the bar* is turned off or IsleBar is
  uninstalled, even if IsleBar's record of them was damaged. In that case apps you had silenced in Windows yourself show
  theirs again too.
- While IsleBar cannot start after repeated crashes, Windows' own notification pop-ups are back. With *Show Windows
  notifications only on the bar* they stayed silenced, so no app's message showed anywhere.
- Copy notices no longer stay off after their switch was turned off and on again quickly.
- One damaged calendar entry no longer hides the entries after it. The calendar box no longer keeps text that is not a web
  address as if it were saved, and it accepts `webcals://` addresses.
- Something copied from WinAuth is masked on the pill, as from other password managers.
- Something a password manager copied stays masked when that program closes. Its text could show on the pill and in the
  recent list at that moment.
- Settings are kept when another program holds the settings file while IsleBar starts. Changes made then were not saved, or
  the defaults could replace everything. The bar restarts with your own settings once the file is free and you
  are not using the bar.
- A settings file with wrongly encoded text no longer stops IsleBar from starting. IsleBar starts with the default settings
  and keeps the file as a copy next to it.
- The Claude model list keeps updating if Claude Code changes how it stores its own list.
- IsleBar again starts a Claude Code that was installed with npm and runs from a terminal. Its newer packages hold a
  program instead of a script, and IsleBar said that node or the script was not found.
- When npm left only a placeholder where Claude Code's program should be (npm 12 does not run the package's install step by
  itself), IsleBar says so in its own notice. Windows no longer shows an error box about a 16-bit program.
- Asking Claude from the bar no longer opens the Claude desktop app when that app comes first in PATH.
- After IsleBar's background helper was ended and IsleBar started again, the pill comes back after an Explorer restart, a
  scale change or a crash. It used to stay gone.
- Starting IsleBar by hand while it waits after repeated crashes brings the pill up at once. It used to do nothing for up to
  ten minutes.
- IsleBar starts even when it may not create its log or state folder.
- The pill comes back after `winget upgrade`, and appears at once after a first `winget install` from a normal terminal.
  Both used to wait for the next sign-in.
- When a one-click update cannot finish, the pill comes back instead of staying away, and from this version on it says so.
- One-click and Store updates bring the agents' hooks up to date. Only running setup again used to do that.
- Unticking crash reports, *start at sign-in* or *connect* when you run setup again now takes effect.
- Installing or uninstalling the setup version no longer closes the Store version's pill.
- Choosing an agent you installed after connecting now connects it too, and the connect switch shows whether the chosen
  agent is connected. Disconnecting is remembered even when one agent's file could not be changed.
- A full disk or power cut while connecting no longer leaves an agent's settings file empty or cut off.
- Connecting and disconnecting Claude Code and Codex work when the Windows user name contains `&` or `$`, and a Codex notify
  line of your own that also calls IsleBar is left alone.
- With a typographic apostrophe in the Windows user folder (O’Neil), uninstalling stops the bar, and Claude Code's notices
  arrive also without Git Bash.
- With the option to open the recent list by resting the mouse on the pill, the list no longer stays under the ⌄ menu.

## 0.3.3 (2026-12-25)

### Fixed
- *Codex needs you* stays until the agent that asked has its answer. While a Codex subagent waited, the main conversation's
  next command used to clear it, and the subagent's instructions replaced the name on the pill.
- Stopping Codex with Esc clears the pill, and refusing a command puts it back to *working* within a few seconds.
- Questions that Codex reviews by itself no longer light the orange border.
- Text you are typing is kept when the display scale changes or Explorer restarts. The bar now waits until it is sent or cleared.
- The pill no longer keeps the wrong size when the display scale changes while IsleBar is starting.
- The settings window keeps its size after it has been on a second monitor with another scale. It used to come back twice as
  large, or half.
- A message card stays on the screen when the pill sits at its very left.
- With search shown as an icon, the icon comes back when the pill returns to the taskbar.
- Ctrl+Alt+C right after an Explorer restart works, and a timer that ends during the restart still rings.

## 0.3.2 (2026-12-23)

### Changed
- IsleBar rests while nobody can see it: with the display off, or a full-screen game, video or the lock screen over the
  taskbar, the music bars, the breathing icon and the drawing stop, and the pill is drawn afresh when it is back in sight.

### Fixed
- A crash that could happen when a player reported a new song or position while IsleBar was reading the last one.
- *Claude needs you* stays until you answer. Another agent working in the same Claude Code session used to clear it.
- Timers end on time; they used to ring up to a second early. A timer whose pause could not be saved keeps running
  instead of showing as paused.
- Reading the taskbar's colour no longer holds up the pill for a frame every few seconds and while the taskbar slides.
- Going back to an older version keeps the settings only the newer one knows, also those inside a group.
- Disconnecting the agents, or uninstalling, leaves another program's Antigravity and Codex notification lines alone.
- Album art that cannot be read is tried again after half a minute instead of at every draw.
- Clicking the icon, the *Tab* hint or the ends of the pill opens the input box ready to type. The first letters used to be lost
  there, and Esc did nothing.
- The music line stays where it is on pause and resume; it used to jump back or ahead until the player reported its position.
- The message card follows a change of language, and the ⌄ keeps its accent colour after the pointer has been over it.
- The hint in the calendar box is no longer cut off in English and the other European languages.

## 0.3.1 (2026-12-22)

### Changed
- IsleBar uses less than half the processor time while an agent works (measured on one laptop: 6.6 % of one core before, about
  2.5 % now), and Windows itself draws less for it. The pill is drawn only when something on it changes, and the breathing icon moves
  in small steps.

### Fixed
- Reaching Claude's usage limit now says so and shows when it resets. It used to read "stopped by an error", as did
  an expired sign-in and a billing problem.
- Claude Code's hooks work on PCs without Git Bash, and with a custom `CLAUDE_CONFIG_DIR`. Connecting again replaces only
  IsleBar's own lines, and uninstalling leaves the hooks of a Store copy alone.
- Settings are no longer replaced by the defaults when the file is locked by another program at start.
- A timer that ended while the PC slept rings on waking. A timer of 24 hours or more shows its end correctly.
- A copied line such as `Passwort: …` is masked in the other nine languages too, a calendar entry with an impossible date no longer
  silences the rest, and a program's uninstaller can be found by its name.
- A file opened from search starts in its own folder, like from Explorer.
- A drop command that opens a normal program no longer keeps the pill on "sending".
- Choosing a folder while running as administrator, or a work folder that can't be created, no longer closes the bar.
- On Windows, Codex uses the mark from the installed app even if its runtime package is newer.
- Clicking or typing in a Codex desktop conversation clears its green completion border. Other conversations
  keep their own alerts, including threads opened close together. If IsleBar cannot identify the conversation,
  you can still dismiss the alert on the bar.
- Hovering over the search box's position behind a full-screen video or game no longer opens recent notices.

## 0.3.0 (2026-12-09)

### New
- File search finds apps too: the apps whose names match come first, with their own icons, above the files — the way
  the taskbar search box opens apps by name. App search does not need Everything, and Store apps
  (Calculator, Settings) are included. An app is found by its English name as well (*calc* finds Calculator on non-English Windows). Settings › Search ›
  *Show apps in file search* turns it off.
- Antigravity gets its own mark on the pill, like Claude and Codex: when Google's Antigravity IDE is installed, IsleBar
  takes the mark from the IDE's own files. IsleBar still ships no vendor logo, so without the IDE the Windows glyphs stay.
- Claude's model list now comes from Claude Code itself — the models your account may use — instead of the four public
  aliases in the docs, so a model only some accounts get shows up too. The docs are still the fallback.
- The *Arrow (⌄) menu* heading in Settings (General) has its own switch: off hides the ⌄ on the pill in one go. Before, it
  hid only once every item of its menu was off.

### Changed
- The right-click menu no longer lists *Dismiss: …* items. Finished notices, transfers and timers have their ✕ on hover,
  and a closed session's *working* goes by itself; a long session name stretched the whole menu to the right.
- The ⌄ stays while a notice lights the border (*Claude done*, a permission question): nothing on the pill slides 20 px
  left and back as the notice comes and goes. It now shows or hides by the setting alone.
- Model lists show one entry per model, its newest version; older versions wait behind *Older versions* at the end of
  the list (Claude, Codex and Antigravity). Models read as names instead of ids, by one rule for all three: *Sol*,
  *Opus*, *Sol 6* among the older ones, and in Antigravity, which mixes makers, *Gemini Neon* and *Claude Opus*.
  Antigravity's orchestrators show their own names, such as *Orchestrator (Carbon)*.
- A message card (Windows notification, KakaoTalk) is one card now: a newer message takes its place. The earlier ones no
  longer pile up as a deck peeking out behind it, and a tap opens the app instead of spreading the deck into a list —
  *Recent notices* already shows them all, spread out.
- *Recent notices* keeps every notice since IsleBar started instead of the last five, and the list scrolls when there are
  more than fit. It still lives in memory only, and *Clear* empties it.
- With *Show recent notices on hover* on, resting on the pill opens the list even when it is empty ("No recent notices"),
  so the hover always answers. Resting on the music buttons (⏮⏯⏭) doesn't count: you are reaching for them, not for
  the list.

### Fixed
- Coming back from typing to a playing song, the progress line no longer shrinks and grows back half a second later, and
  the title no longer starts cut short.
- When a task finishes while a song holds the pill, only the green border lights: the song no longer slides 20 px left
  and back, because ⌄ now stays in place.

## 0.2.0 (2026-12-03)

From this release on, new features raise the middle number (0.3.0) and fix-only releases the last one (0.2.1).

### New
- The model buttons now come from the agent itself: `codex debug models` for Codex, `agy models` for Antigravity, or a
  list command you give for an AI you added. They are checked at start, when the ⌄ menu opens and in Settings → AI, at
  most every six hours. New models show up without an IsleBar update, and only the ones your plan can use are listed. If
  the check fails, the buttons keep the list they had.
- Antigravity (Gemini) is a new choice in Settings → AI, next to Claude and Codex. It uses Google's Antigravity CLI
  (`agy`) and has the same options: conversation (new or recent — pick an earlier one with agy's own `/resume`), model,
  effort, permissions and remote control. "Ask" asks before file edits as well as commands. Each model gets one
  button, and the effort option picks the variant. An effort the model doesn't have is lowered to the nearest one it
  has. With hooks connected, the bar shows Antigravity working and done.
- Model and effort are now a dropdown for every agent (they were buttons for Claude and Antigravity, a list for Codex).
  Type any model straight into the model list.
- Codex has an effort option now (`-c model_reasoning_effort=…`), with the levels Codex lists for its models, up to
  "Ultra". Claude's effort list adds "Extra high" (xhigh). If the chosen model doesn't have the level, the nearest lower
  level it has is used.
- Settings → AI → "Add your own…": give a name and a command (`{prompt}` marks where the question goes), plus an
  optional model option (`{model}`) and model list command. To get "done" on the bar, copy the `islebar push` command
  shown there into the tool's own hook or notify setting.
- The agent choice in Settings → AI is now a list.
- While an agent with no logo of its own (Antigravity, or one you added) works, the pill shows an "in progress" icon
  instead of the search glass.
- Settings → Timer → "After a timer ends, show it for": 10 s (as before, the default), 1 min, until you click, or a
  custom time. A finished timer no longer takes the song off the pill: the song stays and the green border shows the
  timer ended. A short notice (charging, a copy) shows for a few seconds, then the finished timer comes back. The first
  click on a finished timer only dismisses it. Regular timers only; Pomodoro still moves on by itself (#6).
- A finished timer shows only its blinking border, without the green line under it (#6).
- Settings → AI: a new "None" choice, for using the bar without Claude or Codex. The Claude mode, the AI options in
  the ⌄ menu, the launch options and the working folder go away; files and web search stay, and a typed time (`25m`) still starts a timer. Put it in quotes (`"25m"`)
  to search for it instead (#2).
- The ⌄ menu now has timer buttons (quick timers and Pomodoro). Settings → "Arrow (⌄) menu" turns the AI options and
  the timers on or off; with both off the arrow is hidden (#3).
- The right-click menu has "Settings", so settings stay one click away when the arrow is hidden.
- Settings → Tab order → "Scroll to switch modes" (off by default): turn the mouse wheel over the empty box to step
  through the modes, in Tab order, without clicking. It does nothing while music, a notice or text is in the box (#4).
- Recent notices: the last 5 notices, newest first, so one that went by in a few seconds can be read again. Open them
  from the right-click menu → "Recent notices", or from the keyboard: the menu key (or Shift+F10) in the empty box, then
  the same item. Settings → "Recent notices" → "Show recent notices on hover (1 s)" (off by default) opens them when the
  mouse rests on the pill. Copied items are in the list, masked as in the copy notice; "Include copied items" leaves them
  out. The list is kept in memory only and is gone on restart; "Clear" empties it at once and doesn't touch the Windows
  clipboard (#5).
- Settings are split into tabs on the left — General, AI, Search, Notices, Timer, Appearance — so the window no longer
  scrolls. It keeps one height for every tab, and reopens on the tab you used last (#1).
- Settings → Appearance → "Border colours": pick the border colour for done, needs an answer, warning and drop — from the
  Windows colour palette, or any colour with "Custom". "Default" keeps the colour that follows the light or dark theme. The "done" text and line take the done colour too.

## 0.1.10 (2026-11-11)

### Fixes
- A background Claude session's green border now clears when you go back to it. Sessions sent to the background
  (`claude --bg`, or from the session list) run in a hidden console, so clicking the terminal you read them in did
  nothing; the bar now watches the terminals they are opened in (`claude attach` or a running Claude's session list).
- Two finished tasks in one terminal both clear on the same click (the second one stayed green).

## 0.1.9 (2026-11-03)

### Fixes
- Message cards: a burst of messages opens the card once instead of jumping for each one, a second message of another
  height no longer flashes a blank strip, and the cards peeking out behind no longer appear before the front card.
- The pill stays in place while an auto-hide taskbar slides in and out, and sits on the right side on right-to-left Windows.
- A finished task's green border clears reliably after you go back to its terminal (the input watch re-arms itself).
- Codex: no "limit reached" or 90 % notice from an old session's numbers, and the 90 % notice no longer repeats every turn.
- A new prompt sent right as "done" was cleared is no longer lost from the pill; choosing a timer from the right-click menu
  while one runs no longer makes the pill jump twice; the working icon no longer goes faint after a quick change.

## 0.1.8 (2026-11-03)

### Fixes
- The long-question preview no longer shows a blank white card for a frame the first time a line wraps (seen at 300 %
  display scale).
- The multi-line question box, the file results and the options box close without a blank white frame.

## 0.1.7 (2026-11-03)

### Fixes
- The bar no longer crashes when it closes or restarts while the long-question preview is open (a theme change or an
  Explorer restart while typing). New in 0.1.6.

## 0.1.6 (2026-11-03)

### Fixes
- No more flicker when a line wraps: the long-question preview and the multi-line question box showed a see-through or
  white band under the old text for a few frames each time the text wrapped onto a new line or back.
- The pill no longer disappears for a frame when typing starts or ends, and the multi-line question box replaces the
  preview without a blank moment (Shift+Enter).
- The multi-line question box shows "\" as a backslash (Korean Windows drew it as "₩").
- Alt+F4 while typing no longer closes the bar.
- Clicking the pill or pressing Ctrl+Alt+C while the multi-line question box is open keeps you typing.
- "3시" (a time of day in Korean) is no longer read as a 3-hour timer; "3시간" still is.
- AltGr+C types its character (for example "ć" on Polish keyboards) instead of opening the bar.
- While Do Not Disturb or presentation mode is on, the copy notice no longer shows what was copied.
- The bar uses the taskbar's display scale, so it is sized right after the scale changes without signing out.
- The bar no longer hangs when the app in front has stopped responding.
- The music bars follow a new default speaker (headphones connected while playing), and the album colour no longer lags
  behind the track.
- A model-list update no longer restarts the bar while you are typing.
- Other small fixes: downloads no longer blink off for a second when one finishes, a closed terminal's "working" no longer
  sticks when Windows reuses its process number, the timer digits change colour together with the label, the Codex mark no
  longer blinks on a theme change, the pill no longer pops while you type.
- With the taskbar on several displays, only the main taskbar's search box is hidden.
- Crash reports (only when you turned them on) are limited to crashes, and a bar that keeps crashing at start is retried
  every 10 minutes instead of every minute.

## 0.1.5 (2026-11-03)

### Fixes
- The long-question preview no longer flickers while you type: it used to flash a tall empty frame (covering the taskbar for
  a moment) or a white strip, and showed an empty outline for a frame when it first appeared. It now appears fully drawn.
- The bar no longer closes when the multi-line question box is closed right after editing (Esc just after deleting text).
- A timer started while a finished one was still showing now rings when it ends.
- A file dropped on the bar while the multi-line question box is open is added to that question instead of being lost.
- While the right-click menu is open, the bar no longer moves itself back into the taskbar under the menu.
- Tab to file or web search hides the long-question preview instead of leaving it over the results.
- Fixed several rare cases that could close the bar: a locked settings or state folder, a key written twice inside the
  settings file, an app icon arriving after its card closed, an audio device error, quitting during a slow file search.
- Signing out of Windows is no longer reported as a crash.

## 0.1.4 (2026-10-21)

### Fixes
- Codex now shows its own mark on PCs without OpenAI's VS Code extension: the bar also takes it from OpenAI's ChatGPT app
  (Microsoft Store) when that is installed, painted in the bar's icon colour. IsleBar still ships no OpenAI logo.

## 0.1.3 (2026-10-09)

### Fixes
- The bar no longer closes by itself about once a day after running for hours (app icons on the isle were read again after
  they had been released).

### Microsoft Store package
- Prepared for the Store: the optional "hide the real search box" helper and the programs the bar starts (Claude Code, Codex,
  files, links) now work without asking Windows for the unvirtualized-resources permission. The setup build is unchanged.

## 0.1.2 (2026-10-08)

### Fixes
- Music bars that follow the sound no longer freeze for several seconds after one loud burst (a notification sound, a loud
  hit): the loud reference now lets go within about a second.
- At low playback volume the high band moves again instead of sitting at the bottom most of the time.

## 0.1.1 (2026-10-04)

### Fixes
- Windows notifications on the isle: several notifications arriving together each get their card (only the last one showed);
  a repeated message comes to the front again; a message arriving while a card faded out no longer vanishes with it; the
  outside-click watcher can't be left running or switched off by an older one.
- Tapping a notification card opens only safe links (no search-ms:, ms-msdt:, Office or shell: links from a notification);
  a card whose app can't be opened shows Windows' notification centre instead of doing nothing.
- Pomodoro keeps going after the laptop slept through a phase (the whole set used to disappear).
- Calendar: "every 2 weeks" events whose calendar starts weeks on another day than Monday land in the right week; an event
  repeating "until 9999" no longer stops the calendar from refreshing.
- If IsleBar's background helper was ended (Task Manager, an installer), starting IsleBar again looks after the bar that is
  still running instead of leaving it unattended.
- "Hide the real search box": hidden again when the bar attaches to the taskbar late after a failed start.

## 0.1.0 — first public build (2026-10-03)

### The bar
- A pill in place of the Windows 11 taskbar search box: ask Claude Code or Codex (new terminal, pinned launch options),
  search files (Everything) or the web with <kbd>Tab</kbd>, prompt history with <kbd>↑</kbd>/<kbd>↓</kbd>, wrapped preview
  and a multi-line compose box for long prompts.
- The isle: music with album art and bars, timers / pomodoro / stopwatch, transfers and downloads, agent states
  (working · needs you · done) with green/orange borders and a chime, and short system notices (charging, Bluetooth,
  internet, focus, clipboard, CPU/memory, calendar, mic/camera dot). Windows notifications on the isle (optional).
- Drop files on the pill to hand them to a command — folders are zipped first — or attach them to the prompt.
- Ten UI languages, light and dark themes, native mode that hides the real search box from inside Explorer.

### Licence
- MIT License: use, change, build on and share freely; keep the copyright notice.

### Agents
- Claude Code and **Codex** light the pill the same way: working, needs you (orange, stays until answered or the terminal
  closes), done (green until you look). Codex uses its lifecycle hooks (Codex 0.15x+); the prompt names the session.
- Fresh installs start on **auto** permissions.
- No third-party logos ship: the Codex mark is read at runtime from the user's own Codex extension, like the Claude icon (Windows glyphs otherwise), and the test copy of
  Claude Code's docs page was replaced by a hand-written sample.
- The default work folder is pre-trusted for both Claude Code and Codex so the first question isn't stopped by a trust prompt.

### Updates
- A daily check for a newer release on GitHub; when one is out, a card on the bar (once per version) and an
  "Update now" item in the right-click menu download the new setup, check its SHA-256 and install it silently, then
  IsleBar starts again. Can be turned off in settings (the Microsoft Store build leaves updates to the Store).

### Privacy
- Opt-in crash reports (setup checkbox, unticked by default, and a settings switch): only the error type, where in IsleBar's
  code it happened, app/Windows versions and basic device info (processor, memory, language/region format), sent to Sentry's EU region. Paths and quoted text are stripped on the PC;
  no titles, files, prompts, logs, names or IP addresses. See `docs/privacy.html`.

### Installer
- Per-user Inno Setup installer (`scripts\build-installer.ps1`), bundling .NET and the Windows App SDK; optional sign-in
  start and hook setup; uninstall restores the search box, notification banners and removes only IsleBar's hooks.

### Fixed during pre-release testing (10-01)
- Quitting or self-restarting crashed with 0xC000027B (closing a window re-parented into the taskbar).
- The pill kept its old size after a display-scale change and covered the Start button.
- If attaching to the taskbar failed, the search slot stayed empty — the real search box now comes back until it works.
- Release builds bundled an old Windows App SDK that gave popups a title bar.
- "Working" lingered for 6 h after a terminal was killed; "needs you" vanished after 2 minutes while still waiting.
- A corrupt settings file was overwritten with defaults — it's now kept as `islebar.json.broken-*`.
- Popups (options, settings, results, preview, compose) are centred on the pill; ⌄ toggles the options window.
- Starting a timer while one runs asks first instead of replacing it silently.
- Titles no longer scroll under the music bars right after sending a prompt; accent colour readable on the dark pill;
  "needs you" has a word, not just a colour; settings switches are named for screen readers.
- "Claude done" / "Codex done" no longer capitalised mid-phrase ("Claude Done") — agent words now have their own string in all ten languages.
- CPU / memory overload notices show for ten seconds when a spike starts, without the orange border (orange now always
  means "an agent needs your answer"); they used to sit on the pill for as long as the load lasted. The same for "internet lost": a ten-second heads-up
  instead of an orange border for the whole outage. Orange now means only "an agent needs your answer"; a low battery gets a red border.
- Switching Windows between light and dark recolours the bar in place — it used to restart, so the pill vanished and the
  real search box flashed for a second.
- Code review round: Korean Codex prompts/folders no longer break the hook (stdin read as UTF-8); reinstalling updates
  IsleBar's existing hooks instead of keeping an older command; only Claude notifications that need an answer turn
  orange; the timer "replace?" text is cleared after <kbd>Esc</kbd>; same-name folders dropped together no longer collide;
  setup stops a running bar before replacing its files; uninstall gives back only banners still switched off.

### Fixed during pre-release testing (10-02)
- The bar could crash while showing album art (0xC000027B in WinUI): the player's thumbnail stream was closed before WinUI
  had decoded it. IsleBar now decodes from its own copy.
- Native mode stopped hiding the search box after many IsleBar restarts in one Explorer session (each run left a
  visual-tree listener behind); it now unsubscribes when it gives the box back, and retries while Explorer is still
  starting instead of giving up until the next IsleBar start.
- Level gauges removed from battery, Bluetooth battery and CPU / memory notices — the number is already in the text;
  bars now only mean progress (downloads, transfers, music).
- With no drop command set, dropping files never runs anything — it attaches them to the prompt.
- Right-clicking the idle pill opened the input box's "Paste" menu instead of IsleBar's menu (timers, pomodoro, stopwatch, close).
- Crash reports: an update no longer switches them back on after you turned them off (nor reconnects hooks you disconnected);
  turning them off now also stops the background supervisor from reporting and deletes reports still waiting to be sent;
  module and source file names are sent without their folders, so no Windows user name can travel with a report.
- Right-click menu: "All notifications" opens the Windows notification centre.
- Usage limits: when Claude Code (StopFailure hook) or Codex (its session record — Codex has no hook for this) hits the plan's
  usage limit, a red notice with the reset time stays until then; other failures (sign-in, billing, busy servers) say why the
  turn stopped; a heads-up the first time a usage window passes 90% (Claude via a status line IsleBar adds only if you have none).
- The chime respects Do Not Disturb (including Windows 11's, which the standard notification-state check doesn't report — tested on PC);
  a new setting mutes it over full-screen games and videos (off by default).
- Clicking a file search result opened nothing: the click made the bar end typing, which closed the list before the click arrived (the keyboard worked).
- Clicking the long-question preview ended typing and wiped the question; it now opens the multi-line compose box with it
  (it opens once the click is over — opened on the press, it closed again at once).
- Stopping the terminal-input watch right after starting it could lose the stop and leave its hooks running.
- A UI crash was reported twice (by the bar and again by the supervisor seeing the fail-fast exit code).
- Switching displays (laptop screen on/off) could leave a black ring around the pill until a restart: the taskbar colour
  beside it, read mid-switch, was kept. It is now read again every few seconds, and a reading that can't be the taskbar
  (dark on a light taskbar while a UAC prompt dims the screen) is ignored.
- Settings: long labels (crash reports, Claude Code / Codex connection — in Korean) ran under their switches; they now wrap.
- "Hide the real search box": attaching the Explorer module again to the same Explorer (after an update, a reinstall or a
  restart of IsleBar) crashed Explorer about 1 time in 10. The module now stays for Explorer's lifetime and a new IsleBar run
  takes it over instead of attaching again (15 forced restarts in a row: no crash).
- Stopping Claude Code with Esc (or answering a permission prompt with Esc) left "working" / "needs you" up for hours —
  Claude fires no hook then. IsleBar now spots the interruption in the session's transcript and clears it.
- Claude Code installed with npm (node.exe) was never linked to its terminal, so closing it didn't clear the pill.
- Codex: after a failed turn, the next prompt could show the old failure again; lines appended mid-read could be skipped.
- Typing could stay on (preview floating over other windows) after Alt+Tab with the mouse resting over the preview, or a
  click on a file result that couldn't open.
- Timers and pomodoros ring through Do Not Disturb and full screen again (like Windows' own alarms); only an agent's
  completion chime is held back.
- Hooks: a 10-second limit on IsleBar's Claude Code hooks; disconnecting no longer fails (and leaves Codex hooks behind) when
  Claude's settings have no hooks; a reinstall no longer reconnects hooks you disconnected in settings; a hook never shows an
  error for an unexpected input (e.g. reset times in milliseconds).
- Rare: a state written by a hook while the bar read it could be lost; quickly switching "hide the real search box" off and
  on could leave it in the wrong state.
- If the taskbar keeps refusing the bar for 30 seconds (it happened twice, with Windows' search box shown meanwhile), the bar
  restarts itself — a fresh start always attached. At most once every 5 minutes.
- Codex questions are no longer passed through cmd.exe (npm installs Codex as codex.cmd): `&` or `|` in a question could run
  another command, `%NAME%` was replaced, and only the first line of a long question arrived. IsleBar now starts Codex's own
  script with node directly. A one-word question that is a command name (`update`, `logout` …) stays a question; with Codex's
  "Resume" picker the question is no longer taken for a session id.
- A folder you picked is no longer marked trusted for the agent automatically — only IsleBar's own folder is.
- If the agent can't be started, your question stays (it used to be replaced by the error).
- Copied API keys, tokens, long passwords, card numbers and `KEY=value` lines are hidden on the pill.
- Windows notifications aren't shown on the bar during Do Not Disturb or while presenting.
- Search set to an icon (or icon + label): the pill no longer covers the Start button — it moves to the free space on the left
  (after the Widgets button), and the real search icon stays. Hidden pill: typing with the hotkey and message cards appear
  above the middle of the taskbar instead of the top-left corner.
- Settings switched in an open settings window are saved even after asking something from the bar.
- Crashes fixed: a huge timer ("99999999999m"), a settings file with a key written twice, some album art, a rare one when
  turning Windows notifications off; the music and taskbar-tracking loops recover from unexpected errors.
- A paused Firefox download no longer shows as finished; a pomodoro can't ring every tick when its file is locked;
  the "working" breathing animation plays again; quitting no longer waits 4 seconds.
- Settings hides "Hide the real search box" when the Explorer module isn't shipped (build-msix.ps1 -NoNativeMode, a fallback for Store certification).
