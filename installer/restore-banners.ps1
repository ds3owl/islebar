# Uninstall: gives every app back its Windows notification banners. IsleBar's "show notifications only in the bar" option turns
# them off per app and keeps the original values in toast_banners.json; the app restores them when it quits normally, but the
# uninstaller stops it hard, so do the same restore here. (null in the ledger = the value didn't exist → remove it again.)
# Like the app, only an app still switched off (0) is touched — a choice the user made since is left alone.
# A ledger that can't be read whole (cut off by a full disk or a power cut) isn't an empty one: which apps IsleBar silenced is lost
# with it, so every app still switched off shows its banners again, as in the app (ToastBannerPlan.Recover). This is the last chance
# to do it, and a banner too many is seen and switched off at once, while missed messages are not seen at all.
param([string]$Ledger = (Join-Path $env:LOCALAPPDATA 'IsleBar\toast_banners.json'))

if (-not (Test-Path $Ledger)) { return }
$settings = 'Software\Microsoft\Windows\CurrentVersion\Notifications\Settings'
$root = "HKCU:\$settings"
$data = $null
try { $data = Get-Content $Ledger -Raw -Encoding UTF8 | ConvertFrom-Json } catch { $data = $null }
# whole = what the app writes: one object of app → number or null (an empty file or an array gives none)
$whole = $data -is [System.Management.Automation.PSCustomObject] -and
    @($data.PSObject.Properties | Where-Object { $null -ne $_.Value -and $_.Value -isnot [int] }).Count -eq 0
$count = 0

# Every app under this key, also the ones further in: an app ID with a \ in it is stored as keys inside keys
function Show-SilencedApps($parent) {
    foreach ($name in $parent.GetSubKeyNames()) {
        try {
            $key = $parent.OpenSubKey($name, $true)
            if ($null -eq $key) { continue }
            $now = $key.GetValue('ShowBanner')
            if ($now -is [int] -and $now -eq 0) {
                $key.DeleteValue('ShowBanner', $false)   # not set = shown, Windows' own default
                $script:count++
            }
            Show-SilencedApps $key
            $key.Close()
        }
        catch { continue }   # one app's key that can't be opened must not keep the others silent
    }
}

if (-not $whole) {
    $top = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey($settings)
    if ($null -ne $top) { Show-SilencedApps $top; $top.Close() }
}
else {
    foreach ($e in $data.PSObject.Properties) {
        $key = Join-Path $root $e.Name
        if (-not (Test-Path -LiteralPath $key)) { continue }
        $now = (Get-ItemProperty -LiteralPath $key -Name ShowBanner -ErrorAction SilentlyContinue).ShowBanner
        if ($now -ne 0) { continue }
        if ($null -eq $e.Value) { Remove-ItemProperty -LiteralPath $key -Name ShowBanner -ErrorAction SilentlyContinue }
        else { Set-ItemProperty -LiteralPath $key -Name ShowBanner -Value ([int]$e.Value) -Type DWord }
        $count++
    }
}
Remove-Item $Ledger -Force
"banners restored: $count app(s)"
