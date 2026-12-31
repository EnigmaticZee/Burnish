# Uses the app and the check command on a clean Windows machine the way a person would. A screenshot of
# each step goes to hands-on/. Meant for a throwaway machine: it adds and removes its own test entries
# in this user's list of installed apps, replaces Burnish's saved choices, and changes the light or dark setting.
# -Part runs one part of it, so they can go side by side: window, tray, pages or check.
param([string]$App = 'out\app\Burnish.exe', [string]$Cli = 'out\cli\burnish-cli.exe', [string]$Part = 'all')
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing, UIAutomationClient, UIAutomationTypes
New-Item -ItemType Directory -Force hands-on | Out-Null
$script:n = 0; $script:failures = @()

function Check($what, $ok) {
  if ($ok) { Write-Host "PASS  $what" } else { Write-Host "FAIL  $what"; $script:failures += $what }
}
function Shot($name) {
  $script:n++
  $b = [Windows.Forms.SystemInformation]::VirtualScreen # the Screen class remembers an old size
  $bmp = New-Object Drawing.Bitmap $b.Width, $b.Height
  $g = [Drawing.Graphics]::FromImage($bmp)
  $g.CopyFromScreen($b.Location, [Drawing.Point]::Empty, $b.Size)
  $bmp.Save("$PWD\hands-on\$('{0:D2}' -f $script:n)-$name.png"); $g.Dispose(); $bmp.Dispose()
}
function Window-Of($p) {
  $byPid = New-Object Windows.Automation.PropertyCondition ([Windows.Automation.AutomationElement]::ProcessIdProperty), $p.Id
  $byName = New-Object Windows.Automation.PropertyCondition ([Windows.Automation.AutomationElement]::NameProperty), 'Burnish'
  $both = New-Object Windows.Automation.AndCondition $byPid, $byName
  [Windows.Automation.AutomationElement]::RootElement.FindFirst([Windows.Automation.TreeScope]::Children, $both)
}
function Wait-Until([scriptblock]$test, $tries = 40) {
  for ($i = 0; $i -lt $tries; $i++) { if (& $test) { return $true }; Start-Sleep -Milliseconds 250 }
  return $false
}
function Find($p, $name) {
  $w = Window-Of $p
  if ($w) { $w.FindFirst([Windows.Automation.TreeScope]::Descendants, (New-Object Windows.Automation.PropertyCondition ([Windows.Automation.AutomationElement]::NameProperty), $name)) }
}
function Names($p) {
  $w = Window-Of $p
  if ($w) { $w.FindAll([Windows.Automation.TreeScope]::Descendants, [Windows.Automation.Condition]::TrueCondition) | ForEach-Object { $_.Current.Name } }
}
function Find-Row($p, $name) {
  # A long list only holds the rows near the screen, so page through it.
  $found = Find $p $name
  if ($found) { return $found }
  $isList = New-Object Windows.Automation.PropertyCondition ([Windows.Automation.AutomationElement]::ControlTypeProperty), ([Windows.Automation.ControlType]::List)
  foreach ($l in (Window-Of $p).FindAll([Windows.Automation.TreeScope]::Descendants, $isList)) {
    $scroll = $null
    if (-not $l.TryGetCurrentPattern([Windows.Automation.ScrollPattern]::Pattern, [ref]$scroll)) { continue }
    if (-not $scroll.Current.VerticallyScrollable) { continue }
    $scroll.SetScrollPercent(-1, 0)
    for ($i = 0; $i -lt 60; $i++) {
      Start-Sleep -Milliseconds 200
      $found = Find $p $name
      if ($found) { return $found }
      if ($scroll.Current.VerticalScrollPercent -ge 100) { break }
      $scroll.Scroll('NoAmount', 'LargeIncrement')
    }
  }
}
function Press($e) { $e.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke(); Start-Sleep 1 }
function Choose($e) { $e.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select(); Start-Sleep 1 }
function Checked($p) { Wait-Until { (Names $p) -match '^Checked ' } 240 }

$themes = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize'
New-Item -Force $themes -ErrorAction SilentlyContinue | Out-Null

if ($Part -in 'all', 'window') {
# ---- Every screen, with made-up apps ----
$p = Start-Process $App -ArgumentList '--render-previews', "$PWD\hands-on\screens" -PassThru
Check 'the pictures finish' ($p.WaitForExit(120000))
if (Test-Path hands-on\screens\failed.txt) { Get-Content hands-on\screens\failed.txt | Write-Host }
Check 'every screen has a picture in both looks' (@(Get-ChildItem hands-on\screens\*.png -ErrorAction SilentlyContinue).Count -eq 24)
}

# ---- Test entries whose right answer is known ----
$list = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall'
$entries = @(
  @{ Key = 'BurnishTest1'; Name = 'VLC media player'; Publisher = 'VideoLAN'; Version = '3.0.1'; Want = 'UpdateAvailable' }
  @{ Key = 'BurnishTest2'; Name = 'Audacity 99.0'; Publisher = 'Audacity Team'; Version = '99.0'; Want = 'UpToDate' }
  @{ Key = 'BurnishTest3'; Name = 'Obsidian'; Publisher = 'Somebody Else'; Version = '0.0.1'; Want = 'NeedsConfirmation' }
  @{ Key = 'BurnishTest4'; Name = 'Burnish Made Up App'; Publisher = 'Nobody'; Version = '1.0'; Want = 'CantCheck' }
)
foreach ($e in $entries) {
  New-Item -Force "$list\$($e.Key)" | Out-Null
  Set-ItemProperty "$list\$($e.Key)" DisplayName $e.Name
  Set-ItemProperty "$list\$($e.Key)" Publisher $e.Publisher
  Set-ItemProperty "$list\$($e.Key)" DisplayVersion $e.Version
}

if ($Part -in 'all', 'window') {
# ---- The app ----
foreach ($light in 1, 0) {
  $theme = if ($light) { 'light' } else { 'dark' }
  Set-ItemProperty $themes AppsUseLightTheme $light -Type DWord
  $p = Start-Process $App -PassThru
  Check "${theme}: the window opens" (Wait-Until { Window-Of $p })
  Check "${theme}: the first check finishes" (Checked $p)
  $r = (Window-Of $p).Current.BoundingRectangle; $b = [Windows.Forms.SystemInformation]::WorkingArea
  Check "${theme}: the window fits a $($b.Width) x $($b.Height) screen" ($r.Left -ge $b.Left -and $r.Top -ge $b.Top -and $r.Right -le $b.Right -and $r.Bottom -le $b.Bottom)
  Start-Sleep 2; Shot "window-$theme"
  Press (Find $p 'Close')
  Check "${theme}: closing hides the window" (Wait-Until { -not (Window-Of $p) })
  Check "${theme}: Burnish keeps running in the tray" (-not $p.HasExited)
  $second = Start-Process $App -PassThru
  Check "${theme}: starting it again shows the same copy's window" (Wait-Until { Window-Of $p })
  Check "${theme}: the second copy closes itself" ($second.WaitForExit(10000))
  if ($light -eq 0) {
    Press (Find $p 'Close'); Start-Sleep 5
    $p.Refresh(); $cpu = $p.TotalProcessorTime; Start-Sleep 10; $p.Refresh()
    $used = ($p.TotalProcessorTime - $cpu).TotalSeconds; $mb = [math]::Round($p.WorkingSet64 / 1MB); $own = [math]::Round($p.PrivateMemorySize64 / 1MB)
    Write-Host "Idle for 10 s in the tray: $([math]::Round($used, 2)) s of CPU, $mb MB of memory, $own MB of it its own"
    Check 'under 100 MB with the window closed' ($mb -lt 100)
    Check 'quiet when idle' ($used -lt 0.5)
  }
  Stop-Process -Id $p.Id -Force; $p.WaitForExit()
}
$p = Start-Process $App -ArgumentList '--minimized' -PassThru; Start-Sleep 4
Check '--minimized starts without a window' ((-not $p.HasExited) -and (-not (Window-Of $p)))
Stop-Process -Id $p.Id -Force
}

# The rest is on a larger screen, as most people have.
try { Set-DisplayResolution -Width 1600 -Height 900 -Force } catch { Write-Host "The screen stays small: $_" }
(New-Object -ComObject Shell.Application).MinimizeAll(); Start-Sleep 2

if ($Part -in 'all', 'tray') {
# ---- The pop-up by the clock, on a larger screen ----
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
  $root = [Windows.Automation.AutomationElement]::RootElement
  foreach ($top in $root.FindAll([Windows.Automation.TreeScope]::Children, [Windows.Automation.Condition]::TrueCondition)) {
    if ($top.Current.ClassName -notmatch $class) { continue }
    $found = $top.FindAll([Windows.Automation.TreeScope]::Subtree, [Windows.Automation.Condition]::TrueCondition) | Where-Object { $_.Current.Name -match $pattern } | Select-Object -First 1
    if ($found) { return $found }
  }
}
$p = Start-Process $App -ArgumentList '--minimized' -PassThru; Start-Sleep 12
$p.Refresh(); Write-Host "Never opened, after a check: $([math]::Round($p.WorkingSet64 / 1MB)) MB in all, $([math]::Round($p.PrivateMemorySize64 / 1MB)) MB its own"
Check 'pop-up: starting quietly shows no window' (-not (Window-Of $p))
$bell = On-Screen 'Burnish: ' 'Shell_TrayWnd'
if (-not $bell) {
  $more = On-Screen 'hidden icons' 'Shell_TrayWnd'
  if ($more) { Click $more; $bell = On-Screen 'Burnish: ' 'Overflow' }
}
if ($bell) { Click $bell } else {
  Write-Host 'No bell found. What the taskbar and any overflow hold:'
  foreach ($top in [Windows.Automation.AutomationElement]::RootElement.FindAll([Windows.Automation.TreeScope]::Children, [Windows.Automation.Condition]::TrueCondition)) {
    Write-Host "  [$($top.Current.ClassName)] $($top.Current.Name)"
    if ($top.Current.ClassName -match 'Tray|Overflow') { $top.FindAll([Windows.Automation.TreeScope]::Descendants, [Windows.Automation.Condition]::TrueCondition) | ForEach-Object { Write-Host "      $($_.Current.ClassName): $($_.Current.Name)" } }
  }
}
$popup = On-Screen '^Burnish updates$' '.'
Check 'pop-up: clicking the bell opens it' ([bool]$popup)
Shot 'pop-up'
if ($popup) {
  $r = $popup.Current.BoundingRectangle; $b = [Windows.Forms.SystemInformation]::WorkingArea
  Check 'pop-up: it sits inside the screen' ($r.Left -ge $b.Left -and $r.Top -ge $b.Top -and $r.Right -le $b.Right -and $r.Bottom -le $b.Bottom)
}
Stop-Process -Id $p.Id -Force; $p.WaitForExit()
}

if ($Part -in 'all', 'pages') {
# ---- The pages, with this machine's real apps and the test entries ----
Remove-Item "$env:LOCALAPPDATA\Burnish\choices.json" -ErrorAction SilentlyContinue
Set-ItemProperty $themes AppsUseLightTheme 1 -Type DWord
Set-ItemProperty $themes EnableTransparency 1 -Type DWord # Windows Server starts with it off
$p = Start-Process $App -PassThru
Check 'pages: the check finishes' (Checked $p)
Check 'pages: the old VLC is under Updates' ([bool](Find-Row $p 'VLC media player'))
Choose (Find-Row $p 'VLC media player'); Shot 'updates'
$update = (Window-Of $p).FindAll([Windows.Automation.TreeScope]::Descendants, [Windows.Automation.Condition]::TrueCondition) |
  Where-Object { $_.Current.Name -match '^Update( all| \d+)?$' -and $_.Current.ClassName -eq 'Button' } | Select-Object -First 1
Check 'pages: Update is off, because this build cannot install' ($update -and -not $update.Current.IsEnabled)
Press (Find $p 'Skip this one')
Check 'pages: a skipped update leaves Updates' (-not (Find-Row $p 'VLC media player'))
Choose (Find $p 'Skipped'); Shot 'skipped'
Check 'pages: and waits under Skipped' ([bool](Find-Row $p 'VLC media player'))
Choose (Find $p 'Installed'); Shot 'installed'
Choose (Find $p 'Questions'); Shot 'questions'
Check 'pages: the unsure Obsidian is a question' ([bool](Find-Row $p 'Obsidian'))
Choose (Find-Row $p 'Obsidian'); Choose (Find $p 'No'); Press (Find $p 'Save answer'); [void](Checked $p); Start-Sleep 1
Check 'pages: an answered question goes away' (-not (Find-Row $p 'Obsidian'))
Choose (Find $p 'Settings'); Shot 'settings'
# The glass switch makes a new window in the old one's place.
$glass = Find $p 'Glass effect'
Check 'pages: glass is offered on this Windows' ($glass -and $glass.Current.IsEnabled)
$glass.GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Toggle(); Start-Sleep 3
Check 'pages: the window is still there with glass on' ([bool](Find $p 'Glass effect'))
Shot 'glass-settings'; Choose (Find $p 'Updates'); Shot 'glass-updates'
Choose (Find $p 'Settings'); (Find $p 'Glass effect').GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Toggle(); Start-Sleep 3
Check 'pages: and with glass off again' ((Find $p 'Glass effect').GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Current.ToggleState -eq 'Off')
# Maximised, it stops at the taskbar.
$size = (Window-Of $p).GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern)
$size.SetWindowVisualState('Maximized'); Start-Sleep 2; Shot 'maximised'
$r = (Window-Of $p).Current.BoundingRectangle; $b = [Windows.Forms.SystemInformation]::WorkingArea
Check "pages: maximised is $($r.Width) x $($r.Height), the free part of the screen" ($r.Width -eq $b.Width -and $r.Height -eq $b.Height)
$size.SetWindowVisualState('Normal'); Start-Sleep 1
Choose (Find $p 'Installing'); Choose (Find $p 'Show me each installer'); Start-Sleep 1; Shot 'settings-installing'
Stop-Process -Id $p.Id -Force; $p.WaitForExit()
Set-ItemProperty $themes AppsUseLightTheme 0 -Type DWord
$p = Start-Process $App -PassThru; [void](Checked $p); Start-Sleep 2; Shot 'updates-dark'
Choose (Find $p 'Installed'); Shot 'installed-dark'; Choose (Find $p 'Updates')
Check 'pages: the installer choice is saved' ((Get-Content -Raw "$env:LOCALAPPDATA\Burnish\choices.json") -match '"RunInstallers":false')
Check 'pages: a skipped update is still skipped after a restart' (-not (Find-Row $p 'VLC media player'))
Choose (Find $p 'Skipped'); Press (Find $p 'Bring it back'); Choose (Find $p 'Updates')
Check 'pages: Bring it back brings it back' ([bool](Find-Row $p 'VLC media player'))
Stop-Process -Id $p.Id -Force; $p.WaitForExit()
}

if ($Part -in 'all', 'check') {
# ---- The catalogue file ----
$ErrorActionPreference = 'Continue'
Invoke-WebRequest -UseBasicParsing 'https://cdn.winget.microsoft.com/cache/source2.msix' -OutFile hands-on\good.msix
& $Cli unpack hands-on\good.msix hands-on\good.db
Check "Microsoft's catalogue is accepted" ($LASTEXITCODE -eq 0 -and (Test-Path hands-on\good.db))
$bytes = [IO.File]::ReadAllBytes("$PWD\hands-on\good.msix"); $middle = [int]($bytes.Length / 2)
$bytes[$middle] = $bytes[$middle] -bxor 1; [IO.File]::WriteAllBytes("$PWD\hands-on\bad.msix", $bytes)
& $Cli unpack hands-on\bad.msix hands-on\bad.db
Check 'one changed byte and it is refused' ($LASTEXITCODE -ne 0 -and -not (Test-Path hands-on\bad.db))

# ---- The check, with test entries whose right answer is known ----
$time = Measure-Command { & $Cli check --all --csv | Set-Content -Encoding UTF8 hands-on\check.csv }
Check 'the check finishes' ($LASTEXITCODE -eq 0)
Write-Host "First check, with the catalogue download: $([math]::Round($time.TotalSeconds, 1)) s"
$time = Measure-Command { & $Cli check | Set-Content -Encoding UTF8 hands-on\check.txt }
Write-Host "Second check, catalogue saved: $([math]::Round($time.TotalSeconds, 1)) s"
$rows = Import-Csv hands-on\check.csv
foreach ($e in $entries) {
  $row = $rows | Where-Object code -eq $e.Key
  Check "$($e.Name) by $($e.Publisher): $($e.Want)" ($row.status -eq $e.Want)
  Remove-Item "$list\$($e.Key)" -Recurse
}
Write-Host "`nEverything found on this machine:"
$rows | Where-Object code -notlike 'BurnishTest*' | Format-Table status, name, listed, file, new, package, why, reason -AutoSize | Out-String -Width 260 | Write-Host
}

Remove-Item hands-on\good.msix, hands-on\bad.msix, hands-on\good.db, hands-on\bad.db -ErrorAction SilentlyContinue
if ($script:failures.Count) { Write-Host "Failed: $($script:failures -join '; ')"; exit 1 }
Write-Host 'All hands-on checks passed'
