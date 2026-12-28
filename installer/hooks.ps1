# Connects Claude Code (and Codex and Antigravity, if they're set up) to IsleBar: every hook calls `islebar.exe hook`, which updates the pill.
# Run by the installer (optional task "Connect Claude Code notifications") and by the uninstaller (-Revert).
#
#   hooks.ps1 -Apply     add IsleBar's hooks (others are left alone; settings.json is backed up first)
#   hooks.ps1 -Revert    remove only IsleBar's hooks again
#   hooks.ps1 -Refresh   bring the hooks that are there up to date and add none (the app runs it once after an update)
#   -Agent claude|codex|antigravity   only that agent's files (IsleBar's settings, when an agent installed later is chosen)
#   -SettingsPath / -CodexConfig point at other files (used for testing)
param(
    [switch]$Apply,
    [switch]$Revert,
    [switch]$Refresh,
    [switch]$OnlyThisExe,   # with -Revert: only hooks that call this very islebar.exe (the uninstaller — the Store version's stay)
    [string]$SettingsPath = (Join-Path ($(if ($env:CLAUDE_CONFIG_DIR) { $env:CLAUDE_CONFIG_DIR } else { Join-Path $env:USERPROFILE '.claude' })) 'settings.json'),
    [string]$CodexConfig = (Join-Path ($(if ($env:CODEX_HOME) { $env:CODEX_HOME } else { Join-Path $env:USERPROFILE '.codex' })) 'config.toml'),
    [string]$Exe = (Join-Path $env:LOCALAPPDATA 'IsleBar\bin\islebar.exe'),
    [string]$GeminiHome = (Join-Path $env:USERPROFILE '.gemini'),
    [ValidateSet('claude', 'codex', 'antigravity')][string]$Agent   # none given = all of them
)

$ErrorActionPreference = 'Stop'
# Connecting one agent must not put back what the person took out of another one's settings
function Is-Asked($name) { -not $Agent -or $Agent -eq $name }
# Claude Code runs a command in Git Bash, or in PowerShell when Git Bash isn't installed — where a quoted path followed by a word is a
# syntax error, so no light ever came on (review 12-22). Forward slashes without quotes work in both; a path with spaces or other
# special characters needs quotes, and then PowerShell needs its call operator and Claude Code has to be told the shell.
# The typographic quotes count as special too: PowerShell takes them for quotes (a profile folder like O’Neil — review 12-26).
$plain = $Exe -match '^[A-Za-z]:[\\/][^\s"''\u2018-\u201E`$&|<>;(){}\[\],@#%!*?~^=]+$'
function Has-GitBash {
    if ($env:CLAUDE_CODE_GIT_BASH_PATH) { return (Test-Path $env:CLAUDE_CODE_GIT_BASH_PATH) }
    $git = Get-Command git.exe -ErrorAction SilentlyContinue | Select-Object -First 1
    $places = @("$env:ProgramFiles\Git\bin\bash.exe", "${env:ProgramFiles(x86)}\Git\bin\bash.exe", "$env:LOCALAPPDATA\Programs\Git\bin\bash.exe")
    if ($git) { $places += Join-Path (Split-Path (Split-Path $git.Source -Parent) -Parent) 'bin\bash.exe' }
    return [bool]($places | Where-Object { Test-Path $_ })
}
# $ and ` mean something inside double quotes in both shells: a path with one of them goes in single quotes (review 12-25). Only
# then — Codex asks to trust a hook again when its text changes.
function Quote-Exe($apostrophe) {
    if ($Exe -notmatch '[$`\u201C-\u201E]') { return '"' + $Exe + '"' }   # a typographic double quote would end a double-quoted path in PowerShell
    $text = $Exe.Replace("'", $apostrophe)
    if ($apostrophe -eq "''") {
        # PowerShell: its other apostrophes end a single-quoted text as well, and are doubled the same way
        foreach ($code in 0x2018..0x201B) { $text = $text.Replace([string][char]$code, [string][char]$code + [char]$code) }
    }
    "'" + $text + "'"
}
$shell = $null
if ($plain) { $call = $Exe.Replace('\', '/') }
elseif (Has-GitBash) { $call = Quote-Exe "'\''" }
else { $call = '& ' + (Quote-Exe "''"); $shell = 'powershell' }
$command = $call + ' hook'
# Claude Code hands its plan usage only to a status line command — ours shows "5h 42% | 7d 17%" there and lets the bar warn at
# 90% (10-03). Added only when no status line is set (someone's own is never replaced); removed again only if it is ours.
$statusCommand = $call + ' statusline'
# Ours = exactly a command we write (now or in an earlier version). Anything longer is someone's own line that also calls islebar —
# it used to be overwritten on connect and deleted on disconnect (review 12-22).
# Inside quotes everything but the quote belongs to the path: a & in it (a Windows user name can have one) hid our own hooks (review 12-25).
$quotedExe = '(?:"(?<exe>[^"]*[\\/]islebar\.exe)"|''(?<exe>(?:[^'']|''\\''''|'''')*[\\/]islebar\.exe)'')'
$ourCall = '^\s*(?:&\s*)?(?:' + $quotedExe + '|(?<exe>[^\s"|;&<>]*[\\/]islebar\.exe))\s+'
function Is-ThisExe($path) {
    -not (($Revert -and $OnlyThisExe) -or $Refresh) -or
    # also exactly what Quote-Exe writes now (its typographic apostrophes doubled), so that the two can't drift apart (second review 12-26)
    (@($Exe, $Exe.Replace("'", "''"), $Exe.Replace("'", "'\''"), (Quote-Exe "''").Trim("'", '"'), (Quote-Exe "'\''").Trim("'", '"') |
        ForEach-Object { $_.Replace('/', '\') }) -contains $path.Replace('/', '\'))
}
function Is-OurStatus($s) { $s -and ([string]$s.command -match ($ourCall + 'statusline\s*$')) -and (Is-ThisExe $Matches['exe']) }
# Notification = permission/question (orange) · Stop = answer finished (green) · SessionEnd = clear ·
# UserPromptSubmit = working · PostToolUse/PostToolUseFailure = a question was answered → back to working · StopFailure (rate_limit) = usage limit (red, until it resets)
$events = @('Notification', 'Stop', 'StopFailure', 'SessionEnd', 'UserPromptSubmit', 'PostToolUse', 'PostToolUseFailure')

# Setup build: ...\IsleBar\bin\islebar.exe · Store build: ...\Microsoft\WindowsApps\islebar.exe (app execution alias) — both are ours
function Is-Ours($h) {
    $c = [string]$h.command
    # the Codex line reads stdin and pipes it in; its first versions differed only in what came before the pipe
    (($c -match ($ourCall + 'hook(?:\s+--agent\s+\w+)?\s*$')) -or
     ($c -match ('^\s*(?:\[Console\]|\$d\b|\$input\b|\$OutputEncoding)[^|]*\|\s*&\s*' + $quotedExe + '\s+hook\s+--agent\s+codex\s*$'))) -and
    (Is-ThisExe $Matches['exe'])
}
function Set-Command($h, $cmd, $limit, $sh) {
    $h | Add-Member -NotePropertyName command -NotePropertyValue $cmd -Force
    $h | Add-Member -NotePropertyName timeout -NotePropertyValue $limit -Force
    if ($sh) { $h | Add-Member -NotePropertyName shell -NotePropertyValue $sh -Force }
    elseif ($h.PSObject.Properties['shell']) { $h.PSObject.Properties.Remove('shell') }
}

# Takes our hooks out of a "hooks" object; groups we don't recognise and everyone else's hooks stay as they are.
# -KeepFirst leaves one per event: with a & in the path every connect used to add another one (review 12-25).
function Remove-OurHooks($hooks, [switch]$KeepFirst) {
    foreach ($e in @($hooks.PSObject.Properties | ForEach-Object { $_.Name } | Where-Object { $_ })) {
        $kept = @(); $seen = $false; $removed = $false
        foreach ($g in @($hooks.$e)) {
            if ($null -eq $g) { continue }
            if (-not $g.PSObject.Properties['hooks']) { $kept += $g; continue }
            $hs = @()
            foreach ($h in @($g.hooks)) {
                if (-not $h) { continue }
                if (Is-Ours $h) {
                    if ($seen -or -not $KeepFirst) { $removed = $true; continue }
                    $seen = $true
                }
                $hs += $h
            }
            if ($hs.Count -ne @($g.hooks).Count) { $g.hooks = $hs }
            if ($hs.Count -gt 0) { $kept += $g }
        }
        if (-not $removed) { continue }
        if ($kept.Count -gt 0) { $hooks.$e = $kept } else { $hooks.PSObject.Properties.Remove($e) }
    }
}

# Writes a file next to the old one and swaps it in: a full disk or a power cut half-way used to leave the agent's own settings empty
# or cut off (review 12-25). On any failure the old file is still there.
function Save-Text($text, $path) {
    # a settings file kept elsewhere through a link stays a link: write to the file it points at
    while (($link = Get-Item -LiteralPath $path -Force -ErrorAction SilentlyContinue) -and $link.LinkType -eq 'SymbolicLink') {
        $path = [System.IO.Path]::GetFullPath([System.IO.Path]::Combine([System.IO.Path]::GetDirectoryName($path), [string]@($link.Target)[0]))
    }
    $tmp = "$path.islebar-tmp"; $old = "$path.islebar-old"
    try {
        $bytes = (New-Object System.Text.UTF8Encoding($false)).GetBytes($text)
        $file = [System.IO.File]::Create($tmp)
        try { $file.Write($bytes, 0, $bytes.Length); $file.Flush($true) } finally { $file.Dispose() }
        if (-not $link) { [System.IO.File]::Move($tmp, $path); return }
        if ($link.LinkType -eq 'HardLink') { [System.IO.File]::Copy($tmp, $path, $true); Remove-Item -LiteralPath $tmp -Force; return }   # swapping would cut the link
        for ($try = 1; ; $try++) {
            try { [System.IO.File]::Replace($tmp, $path, $old, $true); break }
            catch {
                if (-not (Test-Path -LiteralPath $path) -and (Test-Path -LiteralPath $old)) { [System.IO.File]::Move($old, $path) }
                if ($try -ge 5) { throw }
                Start-Sleep -Milliseconds 100   # the agent is reading it right now
            }
        }
        Remove-Item -LiteralPath $old -Force -ErrorAction SilentlyContinue
    }
    catch { Remove-Item -LiteralPath $tmp -Force -ErrorAction SilentlyContinue; throw }
}

# $before = the same object as it was read: with nothing to change the file is left alone, layout and all
function Save-Json($obj, $path, $before) {
    $text = $obj | ConvertTo-Json -Depth 32
    if ($text -cne $before) { Save-Text $text $path }
}

$failed = $false

# ---- Claude Code ----
try {
if ((Is-Asked 'claude') -and (Test-Path (Split-Path $SettingsPath -Parent))) {
    $json = if (Test-Path $SettingsPath) { Get-Content $SettingsPath -Raw -Encoding UTF8 | ConvertFrom-Json } else { [pscustomobject]@{} }
    if ($null -eq $json) { $json = [pscustomobject]@{} }
    $before = $json | ConvertTo-Json -Depth 32
    if ($Apply -and -not $json.PSObject.Properties['hooks']) { $json | Add-Member -NotePropertyName hooks -NotePropertyValue ([pscustomobject]@{}) }

    if ($Apply -or $Refresh) {
        # keep the first backup — a reinstall must not replace the pre-IsleBar copy with one that already has our hooks
        if ($Apply -and (Test-Path $SettingsPath) -and -not (Test-Path "$SettingsPath.islebar-backup")) { Copy-Item $SettingsPath "$SettingsPath.islebar-backup" }
        Remove-OurHooks $json.hooks -KeepFirst
        foreach ($e in $events) {
            $groups = @($json.hooks.$e) | Where-Object { $_ }
            $has = $false
            # already there → bring the command up to date (a reinstall must replace an older build's command, not keep it)
            # a time limit like the Codex hooks: Claude Code's default would wait a minute if the hook ever hung (reinstall test 10-03)
            foreach ($g in $groups) { foreach ($h in @($g.hooks)) { if (Is-Ours $h) { $has = $true; Set-Command $h $command 10 $shell } } }
            if ($has -or $Refresh) { continue }
            $ours = [pscustomobject]@{ type = 'command' }
            Set-Command $ours $command 10 $shell
            $entry = [pscustomobject]@{ hooks = @($ours) }
            if ($json.hooks.PSObject.Properties[$e]) { $json.hooks.$e = @($groups) + $entry }
            else { $json.hooks | Add-Member -NotePropertyName $e -NotePropertyValue @($entry) }
        }
        if (-not $json.PSObject.Properties['statusLine']) {
            if ($Apply) { $json | Add-Member -NotePropertyName statusLine -NotePropertyValue ([pscustomobject]@{ type = 'command'; command = $statusCommand }) }
        }
        elseif (Is-OurStatus $json.statusLine) { $json.statusLine.command = $statusCommand }
        Save-Json $json $SettingsPath $before
        if ($Apply) { "claude: hooks connected" } else { "claude: hooks up to date" }
    }
    elseif ($Revert -and (Test-Path $SettingsPath)) {
        Remove-OurHooks $json.hooks
        if ($json.PSObject.Properties['statusLine'] -and (Is-OurStatus $json.statusLine)) { $json.PSObject.Properties.Remove('statusLine') }
        Save-Json $json $SettingsPath $before
        "claude: hooks removed"
    }
}
}
catch { $failed = $true; "claude: left unchanged — $($_.Exception.Message)" }

# ---- Codex (0.15x+): lifecycle hooks in hooks.json next to config.toml — working · needs an answer · done, like Claude.
# Codex asks the person to trust new hooks once (/hooks in Codex). The legacy notify line (done only) is removed so a finished
# turn doesn't ring twice; -Revert takes our hooks out again and leaves everyone else's.
$codexDir = Split-Path $CodexConfig -Parent
$codexHooks = Join-Path $codexDir 'hooks.json'
# Codex on Windows runs hook commands through PowerShell: a quoted path needs the call operator (&), and PowerShell doesn't
# hand its stdin to a native program on its own — read it and pipe it in, as UTF-8 so Korean folder names survive (10-01).
# Read stdin as UTF-8 too: PowerShell decodes it with the console code page (949 on Korean Windows), which mangled Korean
# prompts/folders and broke the JSON — the pill silently stayed dark (code review 10-01).
$codexCommand = '[Console]::InputEncoding = [Text.UTF8Encoding]::new($false); $d = [Console]::In.ReadToEnd(); $OutputEncoding = [Text.UTF8Encoding]::new($false); $d | & ' + (Quote-Exe "''") + ' hook --agent codex'
$codexEvents = @('UserPromptSubmit', 'PermissionRequest', 'PostToolUse', 'Stop', 'SessionEnd')
try {
if ((Is-Asked 'codex') -and (Test-Path $codexDir)) {
    $hj = if (Test-Path $codexHooks) { Get-Content $codexHooks -Raw -Encoding UTF8 | ConvertFrom-Json } else { [pscustomobject]@{} }
    if ($null -eq $hj) { $hj = [pscustomobject]@{} }
    $before = $hj | ConvertTo-Json -Depth 32
    if ($Apply -and -not $hj.PSObject.Properties['hooks']) { $hj | Add-Member -NotePropertyName hooks -NotePropertyValue ([pscustomobject]@{}) }
    if ($Apply -or $Refresh) {
        foreach ($e in $codexEvents) {
            $groups = @($hj.hooks.$e) | Where-Object { $_ }
            $has = $false
            # Codex caps SessionEnd hooks at 3 s and prints a warning on every start if a hook asks for more
            $timeout = if ($e -eq 'SessionEnd') { 3 } else { 10 }
            # already there → update it in place: the first build's command read stdin in the console code page, and a
            # reinstall that kept it left Korean prompts dark (found reinstalling 10-01). Codex asks to trust the changed hook once.
            foreach ($g in $groups) { foreach ($h in @($g.hooks)) { if (Is-Ours $h) { $has = $true; $h | Add-Member -NotePropertyName command -NotePropertyValue $codexCommand -Force; $h | Add-Member -NotePropertyName timeout -NotePropertyValue $timeout -Force } } }
            if ($has -or $Refresh) { continue }
            $entry = [pscustomobject]@{ hooks = @([pscustomobject]@{ type = 'command'; command = $codexCommand; timeout = $timeout }) }
            if ($hj.hooks.PSObject.Properties[$e]) { $hj.hooks.$e = @($groups) + $entry }
            else { $hj.hooks | Add-Member -NotePropertyName $e -NotePropertyValue @($entry) }
        }
        Save-Json $hj $codexHooks $before
        if ($Apply) { "codex: hooks connected (trust them once with /hooks in Codex)" } else { "codex: hooks up to date" }
    }
    elseif ($Revert -and (Test-Path $codexHooks)) {
        Remove-OurHooks $hj.hooks
        if (@($hj.hooks.PSObject.Properties).Count -eq 0 -and @($hj.PSObject.Properties).Count -eq 1) { Remove-Item $codexHooks -Force }
        else { Save-Json $hj $codexHooks $before }
        "codex: hooks removed"
    }
}
}
catch { $failed = $true; "codex: left unchanged — $($_.Exception.Message)" }

# the legacy notify line (ours only)
try {
if (($Apply -or $Revert) -and (Is-Asked 'codex') -and (Test-Path $CodexConfig)) {
    $toml = [System.IO.File]::ReadAllText($CodexConfig)
    # Exactly the line we wrote: islebar.exe first, then only our own arguments. One that starts something else and names islebar.exe
    # along the way is the person's own — it used to be deleted whole (review 12-25).
    $line = [regex]::Match($toml, '(?m)^[ \t]*notify[ \t]*=[ \t]*\[[ \t]*(?:"(?<exe>[^"\r\n]*[\\/]islebar\.exe)"|''(?<exe>[^''\r\n]*[\\/]islebar\.exe)'')' +
        '[ \t]*,[ \t]*["'']hook["''](?:[ \t]*,[ \t]*["'']--agent["''][ \t]*,[ \t]*["'']codex["''])?[ \t]*,?[ \t]*\][ \t]*(?:#[^\r\n]*)?(?:\r?\n|\z)')
    # TOML basic strings write \ as \\ · the uninstaller leaves the Store version's line alone, like every other hook (review 12-23)
    if ($line.Success -and (Is-ThisExe $line.Groups['exe'].Value.Replace('\\', '\'))) {
        Save-Text ($toml.Remove($line.Index, $line.Length)) $CodexConfig
        "codex: legacy notify removed"
    }
}
}
catch { $failed = $true; "codex: config.toml left unchanged — $($_.Exception.Message)" }   # a locked file stopped here before Antigravity's turn

# ---- Antigravity CLI (agy, 12-02): its hooks live in ~/.gemini/config/hooks.json as named entries — ours is "islebar".
# PreInvocation = a prompt was sent (working) · Stop = the turn ended (done). agy runs each command through cmd.exe, so the quoted
# path is called as it is; the Stop hook prints {"decision":"allow"} back (islebar.exe hook does that).
try {
    $agyHooks = Join-Path $GeminiHome 'config\hooks.json'
    $agyCommand = '"' + $Exe + '" hook --agent antigravity'
    if ((Is-Asked 'antigravity') -and (Test-Path $GeminiHome)) {
        $hj = if (Test-Path $agyHooks) { Get-Content $agyHooks -Raw -Encoding UTF8 | ConvertFrom-Json } else { [pscustomobject]@{} }
        if ($null -eq $hj) { $hj = [pscustomobject]@{} }
        $before = $hj | ConvertTo-Json -Depth 32
        if ($Apply) {
            $handler = [pscustomobject]@{ type = 'command'; command = $agyCommand; timeout = 10 }
            $ours = [pscustomobject]@{ PreInvocation = @($handler); Stop = @($handler) }
            $hj | Add-Member -NotePropertyName islebar -NotePropertyValue $ours -Force
            New-Item -ItemType Directory -Force (Split-Path $agyHooks -Parent) | Out-Null
            Save-Json $hj $agyHooks $before
            "antigravity: hooks connected"
        }
        elseif ($Refresh) {
            foreach ($h in @($hj.islebar.PSObject.Properties | ForEach-Object { $_.Value } | Where-Object { $_ })) {
                if (([string]$h.command -match ($ourCall + 'hook\b')) -and (Is-ThisExe $Matches['exe'])) { Set-Command $h $agyCommand 10 $null }
            }
            Save-Json $hj $agyHooks $before
            "antigravity: hooks up to date"
        }
        # -OnlyThisExe: the entry of the other version (Store or setup) stays — the uninstaller took it out too (review 12-23)
        elseif ($Revert -and $hj.PSObject.Properties['islebar'] -and
                @($hj.islebar.PSObject.Properties | ForEach-Object { $_.Value } | Where-Object { $_ -and ([string]$_.command -match ($ourCall + 'hook\b')) -and -not (Is-ThisExe $Matches['exe']) }).Count -eq 0) {
            $hj.PSObject.Properties.Remove('islebar')
            if (@($hj.PSObject.Properties).Count -eq 0) { Remove-Item $agyHooks -Force } else { Save-Json $hj $agyHooks $before }
            "antigravity: hooks removed"
        }
    }
}
catch { $failed = $true; "antigravity: left unchanged — $($_.Exception.Message)" }

if ($failed) { exit 1 }
