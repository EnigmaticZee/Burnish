# Takes the pictures for the front page: Burnish on a PC with well-known apps, each really installed and a little
# out of date. Only for a throwaway machine: it installs those apps and takes all others off this PC's list.
. "$PSScriptRoot\hands-on.ps1" -Part none -App 'out\app\Burnish.exe'
$ErrorActionPreference = 'Continue'
$apps = 'vlc', 'notepadplusplus.install', 'obsidian', 'audacity', 'obs-studio.install', 'signal', 'thunderbird', 'gimp', 'bitwarden', 'inkscape'
foreach ($id in $apps) {
  $all = @(choco search $id --exact --all-versions -r | ForEach-Object { ($_ -split '\|')[1] } | Where-Object { $_ -match '^[\d.]+$' } | Sort-Object { [version]$_ } -Descending)
  $line = ($all[0] -split '\.')[0]
  $older = @($all | Where-Object { $_ -match "^$line\." } | Select-Object -Skip 2 -First 3)
  foreach ($v in $older) {
    choco install $id --version $v -y --no-progress --limit-output | Select-Object -Last 2 | Write-Host
    Write-Host "$id $v (newest $($all[0])): code $LASTEXITCODE"
    if ($LASTEXITCODE -in 0, 3010) { break }
  }
}
Get-Process | Where-Object { $_.ProcessName -match '^(vlc|Obsidian|Signal|obs64|Bitwarden|thunderbird)$' } | Stop-Process -Force
$keep = 'VLC|Notepad\+\+|Obsidian|Audacity|OBS Studio|Signal|Thunderbird|GIMP|Bitwarden|Inkscape|Google Chrome|Mozilla Firefox'
foreach ($root in 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall', 'HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall', 'HKLM:\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall') {
  Get-ChildItem $root -ErrorAction SilentlyContinue | Where-Object { $_.GetValue('DisplayName') -notmatch $keep } | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
}

try { Set-DisplayResolution -Width 1600 -Height 900 -Force } catch { Write-Host "The screen stays small: $_" }
(New-Object -ComObject Shell.Application).MinimizeAll(); Start-Sleep 2
Add-Type -Namespace Native -Name Mouse -MemberDefinition @'
[DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
[DllImport("user32.dll")] public static extern void mouse_event(uint flags, int x, int y, uint data, UIntPtr extra);
'@
function Click($e) {
  $at = $e.Current.BoundingRectangle
  [void][Native.Mouse]::SetCursorPos([int]($at.Left + $at.Width / 2), [int]($at.Top + $at.Height / 2)); Start-Sleep -Milliseconds 300
  [Native.Mouse]::mouse_event(2, 0, 0, 0, [UIntPtr]::Zero); [Native.Mouse]::mouse_event(4, 0, 0, 0, [UIntPtr]::Zero); Start-Sleep 2
}
function On-Screen($pattern, $class) {
  foreach ($top in [Windows.Automation.AutomationElement]::RootElement.FindAll([Windows.Automation.TreeScope]::Children, [Windows.Automation.Condition]::TrueCondition)) {
    if ($top.Current.ClassName -notmatch $class) { continue }
    $found = $top.FindAll([Windows.Automation.TreeScope]::Subtree, [Windows.Automation.Condition]::TrueCondition) | Where-Object { $_.Current.Name -match $pattern } | Select-Object -First 1
    if ($found) { return $found }
  }
}
function Place($what, $e) { $r = $e.Current.BoundingRectangle; "$what $($r.Left) $($r.Top) $($r.Width) $($r.Height)" | Tee-Object -Append hands-on\places.txt | Write-Host }
New-Item -ItemType Directory -Force "$env:LOCALAPPDATA\Burnish" | Out-Null
[IO.File]::WriteAllText("$env:LOCALAPPDATA\Burnish\choices.json", '{"RunInstallers":true}') # Silent updates on, everything else as it comes
foreach ($light in 1, 0) {
  $theme = if ($light) { 'pale' } else { 'dark' }
  Set-ItemProperty $themes AppsUseLightTheme $light -Type DWord
  $p = Start-Process $App -PassThru; [void](Wait-Until { Window-Of $p }); [void](Checked $p); Start-Sleep 10
  [void][Native.Mouse]::SetCursorPos(5, 5); Start-Sleep 1
  Place "updates-$theme" (Window-Of $p); Shot "updates-$theme"
  foreach ($name in 'Obsidian', 'Mozilla Firefox', 'Notepad++', 'VLC media player') {
    $row = Find $p $name
    if ($row) { try { Choose $row; Shot "updates-$theme-$($name -replace '\W')" } catch { Write-Host "$name can't be chosen" } }
  }
  Press (Find $p 'Close'); Start-Sleep 1
  $bell = On-Screen 'Burnish: ' 'Shell_TrayWnd'
  if (-not $bell) { $more = On-Screen 'hidden icons' 'Shell_TrayWnd'; if ($more) { Click $more; $bell = On-Screen 'Burnish: ' 'Overflow' } }
  if ($bell) { Click $bell }
  $popup = On-Screen '^Burnish updates$' '.'
  if ($popup) { [void][Native.Mouse]::SetCursorPos(5, 5); Start-Sleep 1; Place "pop-up-$theme" $popup; Shot "pop-up-$theme" } else { Write-Host 'No pop-up' }
  Stop-Process -Id $p.Id -Force; $p.WaitForExit()
}
