# Uses the app and the burnish command on a clean Windows machine the way a person would. A screenshot of
# each step goes to hands-on/. Meant for a throwaway machine: it adds and removes its own test entries
# in this user's list of installed apps, replaces Burnish's saved choices, and changes the light or dark setting.
# -Part runs one part of it, so they can go side by side: window, tray, pages, check, rough, install, install-app, back, sources, unasked, all-apps, command or self.
# The last seven really update apps on this machine.
param([string]$App = 'out\app\Burnish.exe', [string]$Cli = 'out\cli\burnish.exe', [string]$Part = 'all')
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing, UIAutomationClient, UIAutomationTypes
New-Item -ItemType Directory -Force hands-on | Out-Null
$script:n = 0; $script:failures = @()
$nobody = "$PWD\hands-on\nobody.txt"; Set-Content $nobody '' # the command asks when somebody can type an answer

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
function Memory-Of($p) { $p.Refresh(); [math]::Round($p.PrivateMemorySize64 / 1MB) }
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
Check 'every screen has a picture in both looks' (@(Get-ChildItem hands-on\screens\*.png -ErrorAction SilentlyContinue).Count -eq 38)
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
  $clock = [Diagnostics.Stopwatch]::StartNew()
  $p = Start-Process $App -PassThru
  Check "${theme}: the window opens" (Wait-Until { Window-Of $p })
  Write-Host "The window came after $([math]::Round($clock.Elapsed.TotalSeconds, 1)) s"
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
    # How much .NET keeps ready grows with the processor's cache (16 MB here, 30 there), and every round gets another machine.
    $kept, $inUse = '# Total committed Bytes', '# Bytes in all Heaps' | ForEach-Object { (New-Object Diagnostics.PerformanceCounter '.NET CLR Memory', $_, $p.ProcessName, $true).NextValue() / 1MB }
    $real = [math]::Round($own - $kept + $inUse)
    Write-Host "Without the $([math]::Round($kept - $inUse)) MB .NET keeps ready on a $((Get-CimInstance Win32_Processor | Select-Object -First 1).Name.Trim()): $real MB"
    Check 'under 100 MB with the window closed' ($mb -lt 100)
    Check 'and at most 60 MB its own, without what .NET keeps ready' ($kept -gt 0 -and $real -gt 0 -and $real -le 60)
    Check 'quiet when idle' ($used -lt 0.5)
    # A window that isn't let go of when it closes would show here.
    $sizes = foreach ($i in 1..6) {
      $again = Start-Process $App -PassThru; [void](Wait-Until { Window-Of $p }); Start-Sleep 1
      Press (Find $p 'Close'); Start-Sleep 2; Memory-Of $p
    }
    Write-Host "Its own memory after opening and closing the window again and again: $($sizes -join ', ') MB"
    Check 'opening and closing the window does not pile up memory' ($sizes[5] - $sizes[1] -lt 8)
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
# This machine sometimes shows a message of its own about its paging file. It takes the focus, which closes the pop-up.
$byName = New-Object Windows.Automation.PropertyCondition ([Windows.Automation.AutomationElement]::NameProperty), 'System Properties'
$box = [Windows.Automation.AutomationElement]::RootElement.FindFirst([Windows.Automation.TreeScope]::Children, $byName)
if ($box) { Write-Host "Closed Windows' own message"; $box.GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern).Close(); Start-Sleep 1 }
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
  [Windows.Forms.SendKeys]::SendWait('%{F4}'); Start-Sleep 2; Shot 'after-alt-f4'
  Check 'pop-up: Alt+F4 closes it and Burnish carries on' ((-not $p.HasExited) -and -not (On-Screen '^Burnish updates$' '.'))
  $bell = On-Screen 'Burnish: ' 'Shell_TrayWnd|Overflow' # the hidden icons may still be showing
  if (-not $bell) {
    $more = On-Screen 'hidden icons' 'Shell_TrayWnd'
    if ($more) { Click $more; $bell = On-Screen 'Burnish: ' 'Overflow' }
  }
  Write-Host "Still running: $(-not $p.HasExited). Bell found: $([bool]$bell)"
  if ($bell) { Click $bell }
  Shot 'opened-again'
  Check 'pop-up: and the bell opens it again' ((-not $p.HasExited) -and [bool](On-Screen '^Burnish updates$' '.'))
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
foreach ($tab in 'Checks', 'Details') { Choose (Find $p $tab); Shot "updates-$tab"; Check "pages: the $tab tab opens" ([bool](Find $p $(if ($tab -eq 'Checks') { 'Newer than yours' } else { 'Installed for' }))) }
Choose (Find $p 'Overview')
$update = (Window-Of $p).FindAll([Windows.Automation.TreeScope]::Descendants, [Windows.Automation.Condition]::TrueCondition) |
  Where-Object { $_.Current.Name -match '^Update( all| \d+)?$' -and $_.Current.ClassName -eq 'Button' } | Select-Object -First 1
Check 'pages: Update is ready' ($update -and $update.Current.IsEnabled)
Press (Find $p 'Skip this version')
Check 'pages: a skipped update leaves Updates' (-not (Find-Row $p 'VLC media player'))
Choose (Find $p 'Skipped'); Shot 'skipped'
Check 'pages: and waits under Skipped' ([bool](Find-Row $p 'VLC media player'))
Choose (Find $p 'Installed'); Shot 'installed'
Choose (Find $p 'Questions'); Shot 'questions'
Check 'pages: the unsure Obsidian is a question' ([bool](Find-Row $p 'Obsidian'))
Choose (Find-Row $p 'Obsidian')
Check 'pages: Save answer waits for an answer' (-not (Find $p 'Save answer').Current.IsEnabled)
Choose (Find $p 'No'); Press (Find $p 'Save answer'); [void](Checked $p); Start-Sleep 1
Check 'pages: an answered question goes away' (-not (Find-Row $p 'Obsidian'))
Choose (Find $p 'Settings'); Shot 'settings'
# Start with Windows, and what Task Manager notes when it is switched off there.
function Starts { (Find $p 'Start with Windows').GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern) }
$run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'; $approved = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run'
(Starts).Toggle(); Start-Sleep 1
Check 'pages: Start with Windows is noted in Windows' ((Get-ItemProperty $run).Burnish -match 'Burnish\.exe" --minimized$')
New-Item -Force $approved -ErrorAction SilentlyContinue | Out-Null
Set-ItemProperty $approved Burnish ([byte[]](3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0)) -Type Binary
Choose (Find $p 'Installed'); Choose (Find $p 'Settings')
$offThere = (Starts).Current.ToggleState -eq 'Off'
(Starts).Toggle(); Start-Sleep 1
Check 'pages: switched off in Task Manager it shows as off, and can be switched on again' ($offThere -and (Starts).Current.ToggleState -eq 'On' -and -not (Get-ItemProperty $approved).Burnish)
(Starts).Toggle(); Start-Sleep 1
Check 'pages: and off again' (-not (Get-ItemProperty $run).Burnish)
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
Choose (Find $p 'Updates'); Shot 'maximised-updates'; Choose (Find $p 'Settings')
$r = (Window-Of $p).Current.BoundingRectangle; $b = [Windows.Forms.SystemInformation]::WorkingArea
Check "pages: maximised is $($r.Width) x $($r.Height), the free part of the screen" ($r.Width -eq $b.Width -and $r.Height -eq $b.Height)
$size.SetWindowVisualState('Normal'); Start-Sleep 1
Choose (Find $p 'Installing'); Start-Sleep 1; Shot 'settings-installing'; Choose (Find $p 'Updates')
function Silent { (Find $p 'Silent updates').GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern) }
function Saved { Get-Content -Raw "$env:LOCALAPPDATA\Burnish\choices.json" }
Check 'pages: silent updates are off until somebody switches them on' ((Silent).Current.ToggleState -eq 'Off')
Shot 'silent-off'; (Silent).Toggle(); Start-Sleep 1; Shot 'silent-on'
Check 'pages: switched on, it is saved' ((Silent).Current.ToggleState -eq 'On' -and (Saved) -match '"RunInstallers":true')
(Silent).Toggle(); Start-Sleep 1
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
# ---- When things go wrong ----
$data = "$env:LOCALAPPDATA\Burnish"; $hosts = "$env:SystemRoot\System32\drivers\etc\hosts"; $hostsBefore = [IO.File]::ReadAllText($hosts)
function Try-Check($what) {
  $time = Measure-Command { & $Cli check --csv 2> hands-on\said.txt | Set-Content -Encoding UTF8 hands-on\after.csv }
  $script:code = $LASTEXITCODE; $script:said = Get-Content -Raw hands-on\said.txt; $script:took = $time.TotalSeconds
  $script:rows2 = @(Import-Csv hands-on\after.csv).Count
  Write-Host "$what`: code $script:code, $script:rows2 apps, $([math]::Round($script:took, 1)) s. $script:said"
}
[IO.File]::WriteAllText("$data\catalogue.db", 'not a database'); Try-Check 'Damaged catalogue'
Check 'a damaged catalogue is fetched again' ($script:code -eq 0 -and $script:rows2 -gt 5 -and (Get-Item "$data\catalogue.db").Length -gt 1MB)
# Damaged further in, where it still opens.
$bytes = [IO.File]::ReadAllBytes("$data\catalogue.db"); for ($i = 40960; $i -lt $bytes.Length; $i += 4096) { $bytes[$i] = 0 }
[IO.File]::WriteAllBytes("$data\catalogue.db", $bytes); Try-Check 'Damaged further in'
Check 'and so is one that is damaged further in' ($script:code -eq 0 -and $script:rows2 -gt 5)

[IO.File]::AppendAllText($hosts, "`r`n127.0.0.1 cdn.winget.microsoft.com`r`n"); Clear-DnsClientCache; Start-Sleep 1
(Get-Item "$data\catalogue.db").LastWriteTime = (Get-Date).AddDays(-3); Try-Check 'No connection'
Check 'without a connection the older catalogue is used, and it says so' ($script:code -eq 0 -and $script:rows2 -gt 5 -and $script:said -match 'Using the catalogue from')
$silent = New-Object Net.Sockets.TcpListener ([Net.IPAddress]::Loopback), 443; $silent.Start(); Try-Check 'A server that never answers'
Check 'a server that never answers does not hold it up for ever' ($script:code -eq 0 -and $script:took -lt 70 -and $script:said -match 'Using the catalogue from')
$silent.Stop()
Remove-Item "$data\catalogue.db"; Try-Check 'No connection and no catalogue'
Check 'with neither it says so and stops' ($script:code -eq 1 -and $script:said -match "couldn't finish")
[IO.File]::WriteAllText($hosts, $hostsBefore); Clear-DnsClientCache
Check 'no half downloads are left behind' (-not (Get-ChildItem "$data\catalogue-*"))

Write-Host "`nEverything found on this machine:"
$rows | Where-Object code -notlike 'BurnishTest*' | Format-Table status, name, listed, file, new, package, why, reason -AutoSize | Out-String -Width 260 | Write-Host
}

if ($Part -in 'all', 'rough') {
# ---- Rough treatment: hundreds of apps, entries that make no sense, a damaged file, quick clicking ----
foreach ($i in 1..300) {
  New-Item -Force "$list\BurnishMany$i" | Out-Null
  Set-ItemProperty "$list\BurnishMany$i" DisplayName "Many Apps $i"; Set-ItemProperty "$list\BurnishMany$i" DisplayVersion "1.$i"
}
$odd = @(
  @{ DisplayName = 'Odd: ' + ('long ' * 800); DisplayVersion = '9' * 500 }
  @{ DisplayName = "Odd: $([char]::ConvertFromUtf32(0x1F980)) `"quotes`" & <tags>"; DisplayVersion = 'not a version'; DisplayIcon = 'C:\bad<>|"path.exe",0' }
  @{ DisplayName = 'Odd: ' + [char]0x202E + 'backwards'; DisplayVersion = '-1'; DisplayIcon = 'C:\Windows\System32\drivers\etc\hosts' }
  @{ DisplayName = 'Odd: numbers'; DisplayVersion = 7; Publisher = 7 }
  @{ DisplayName = 'Odd: icon number'; DisplayIcon = 'C:\Windows\explorer.exe,99999999999' }
  @{ DisplayName = '...'; DisplayVersion = '1.0' }
  @{ DisplayName = 12 }
)
$n = 0
foreach ($o in $odd) { $n++; New-Item -Force "$list\BurnishOdd$n" | Out-Null; foreach ($k in $o.Keys) { Set-ItemProperty "$list\BurnishOdd$n" $k $o[$k] } }
$data = "$env:LOCALAPPDATA\Burnish"; New-Item -ItemType Directory -Force $data | Out-Null
[IO.File]::WriteAllText("$data\choices.json", '{"Notify":fal')
Set-ItemProperty $themes AppsUseLightTheme 1 -Type DWord
$clock = [Diagnostics.Stopwatch]::StartNew()
$p = Start-Process $App -PassThru; [void](Wait-Until { Window-Of $p }); $opened = $clock.Elapsed.TotalSeconds
$p.Refresh(); Write-Host "Work done until the window came: $([math]::Round($p.TotalProcessorTime.TotalSeconds, 1)) s of CPU"
Check 'rough: the check finishes' (Checked $p)
Write-Host "The window came after $([math]::Round($opened, 1)) s, the first check with 300 more apps after $([math]::Round($clock.Elapsed.TotalSeconds, 1)) s"
Check 'rough: a damaged choices file is put aside' (Test-Path "$data\choices.json.damaged")
Choose (Find $p 'Installed'); Start-Sleep 3
Check 'rough: all 300 are in the list' ([int](((Names $p) -match '^Search \d+ apps$' | Select-Object -First 1) -replace '\D') -ge 300)
$box = Find $p 'Search installed apps'; $typed = $box.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern)
$typed.SetValue('Odd'); Start-Sleep 1; Shot 'odd-apps'
foreach ($row in (Window-Of $p).FindAll([Windows.Automation.TreeScope]::Descendants, (New-Object Windows.Automation.PropertyCondition ([Windows.Automation.AutomationElement]::ControlTypeProperty), ([Windows.Automation.ControlType]::ListItem)))) { Choose $row }
Shot 'odd-app'
Check 'rough: odd apps can all be opened' (-not $p.HasExited)
$typed.SetValue('no such app at all'); Start-Sleep 1; Shot 'nothing-found'
Check 'rough: a search without a result says so' ([bool](Find $p 'No app by that name'))
$typed.SetValue('')
# Memory may rise until the next tidying, but it has to level off.
$sizes = foreach ($round in 1..6) {
  foreach ($i in 1..12) {
    foreach ($page in 'Updates', 'Installed', 'Questions', 'Skipped', 'Settings') {
      (Find $p $page).GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
    }
  }
  Memory-Of $p
}
Write-Host "Its own memory after every 60 quick page changes: $($sizes -join ', ') MB"
Check 'rough: quick page changes neither stop it nor pile up memory' ((-not $p.HasExited) -and $sizes[5] - $sizes[2] -lt 20)
Choose (Find $p 'Installed')
foreach ($i in 1..5) { $button = Find $p 'Check again'; if ($button.Current.IsEnabled) { $button.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke() }; Start-Sleep -Milliseconds 700 }
Choose (Find $p 'Updates')
Check 'rough: checking again and again finishes' (Checked $p)

# As small as it goes, on one half of the screen, and in Windows' high contrast.
Choose (Find $p 'Updates')
$size = (Window-Of $p).GetCurrentPattern([Windows.Automation.TransformPattern]::Pattern)
$size.Resize(100, 100); Start-Sleep 1; Shot 'smallest'
$b = [Windows.Forms.SystemInformation]::WorkingArea
$size.Move(0, 0); $size.Resize([math]::Max(916, $b.Width / 2), $b.Height); Start-Sleep 1; Shot 'half-the-screen'
Add-Type -Namespace Native -Name Contrast -MemberDefinition @'
[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] public struct Setting { public int Size, Flags; public string Scheme; }
[DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "SystemParametersInfoW")] public static extern bool Set(uint what, int size, ref Setting value, uint how);
public static bool Turn(bool on) { var s = new Setting { Flags = on ? 1 : 0, Scheme = on ? "High Contrast Black" : null }; s.Size = Marshal.SizeOf(typeof(Setting)); return Set(0x43, s.Size, ref s, 3); }
'@
[void][Native.Contrast]::Turn($true); Start-Sleep 6; Shot 'high-contrast'
Choose (Find $p 'Installed'); Shot 'high-contrast-installed'; Choose (Find $p 'Settings'); Shot 'high-contrast-settings'
[void][Native.Contrast]::Turn($false); Start-Sleep 5; Choose (Find $p 'Updates'); Shot 'after-high-contrast'
Check 'rough: high contrast can come and go' (-not $p.HasExited)
Check 'rough: Windows noted no crash' (-not (Get-WinEvent -FilterHashtable @{ LogName = 'Application'; ProviderName = '.NET Runtime', 'Application Error' } -ErrorAction SilentlyContinue | Where-Object Message -match 'Burnish'))
Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue
Remove-Item "$list\BurnishMany*", "$list\BurnishOdd*" -Recurse
}

if ($Part -in 'all', 'install') {
$ErrorActionPreference = 'Continue'
# ---- What Windows says about good and bad files ----
$bad = New-Item -ItemType Directory -Force "$env:TEMP\burnish-bad"
$good = Get-ChildItem "$env:ProgramFiles\PowerShell\7\pwsh.exe", "$env:ProgramFiles\Git\cmd\git.exe", "$env:ProgramFiles\Google\Chrome\Application\chrome.exe" -ErrorAction SilentlyContinue | Select-Object -First 1
Copy-Item $good.FullName "$bad\signed.exe"
$bytes = [IO.File]::ReadAllBytes("$bad\signed.exe"); $middle = [int]($bytes.Length / 2); $bytes[$middle] = $bytes[$middle] -bxor 1
[IO.File]::WriteAllBytes("$bad\changed.exe", $bytes)
Copy-Item $Cli "$bad\unsigned.exe"
# The harmless file every virus scanner is meant to react to, put together here so no scanner reacts to this script.
[IO.File]::WriteAllText("$bad\test-virus.com", 'X5O!P%@AP[4\PZX54(P^)7CC)7}$EICAR' + '-STANDARD-ANTIVIRUS-TEST-FILE!$H+H*')
function Inspect($file) { $said = (& $Cli inspect "$bad\$file" 2>&1 | Out-String).Trim(); Write-Host "$file`: $said"; $said }
Check 'install: a signed file is seen as signed' ((Inspect 'signed.exe') -match 'Signed: Yes \S')
Check 'install: one changed byte and its signature is broken' ((Inspect 'changed.exe') -match 'Signed: Broken')
Check 'install: an unsigned file is seen as unsigned' ((Inspect 'unsigned.exe') -match 'Signed: No')
$scanner = Get-MpComputerStatus -ErrorAction SilentlyContinue
Write-Host "Windows' virus scanner: service $($scanner.AMServiceEnabled), scanning $($scanner.RealTimeProtectionEnabled), downloads $($scanner.IoavProtectionEnabled)"
$virus = Inspect 'test-virus.com'
if ($scanner.IoavProtectionEnabled) { Check 'install: the test virus is stopped' ($virus -notmatch 'nothing found') } else { Write-Host 'NOT TESTED  the virus scan: it is switched off on this machine' }

# ---- Real updates of apps that came with this machine, one of each kind ----
& $Cli check --all --csv | Set-Content -Encoding UTF8 hands-on\before.csv
$before = Import-Csv hands-on\before.csv
$before | Where-Object status -eq UpdateAvailable | Format-Table name, listed, file, new, package, confidence -AutoSize | Out-String -Width 200 | Write-Host
$fm = "$env:ProgramFiles\7-Zip\7zFM.exe"
$done = 0
foreach ($id in '7zip.7zip', 'Kitware.CMake', 'JRSoftware.InnoSetup', 'LLVM.LLVM') {
  $row = $before | Where-Object { $_.package -eq $id -and $_.status -eq 'UpdateAvailable' } | Select-Object -First 1
  if (-not $row) { Write-Host "NOT TESTED  $id has no update here"; continue }
  $wasOpen = $id -eq '7zip.7zip' -and (Test-Path $fm)
  if ($wasOpen) { Start-Process $fm; Start-Sleep 3 }
  $script:code = 'none: it was stopped'
  $time = Measure-Command {
    $u = Start-Process $Cli -ArgumentList 'update', $id, '--yes' -PassThru -NoNewWindow -RedirectStandardOutput "hands-on\update-$id.txt"
    [void]$u.Handle # or PowerShell forgets the code
    if ($u.WaitForExit(240000)) { $script:code = $u.ExitCode } else { Shot "install-stuck-$id"; & taskkill /pid $u.Id /t /f | Out-Null }
  }
  $said = Get-Content -Raw "hands-on\update-$id.txt"
  Write-Host "---- $id after $([math]::Round($time.TotalSeconds)) s, code $code`n$said"
  if ($id -eq 'LLVM.LLVM') {
    # It moved from one kind of installer to another, which would leave two copies side by side.
    Check 'install: LLVM is left alone, and it says why' ($code -eq 4 -and $said -match 'different kind of installer'); continue
  }
  Check "install: $id is updated" ($code -eq 0)
  if ($code -eq 0) { $done++ }
  if ($wasOpen) { Start-Sleep 3; Check 'install: 7-Zip was closed for it and is open again' ([bool](Get-Process 7zFM -ErrorAction SilentlyContinue)); Get-Process 7zFM -ErrorAction SilentlyContinue | Stop-Process }
}
Check 'install: at least three real updates went in' ($done -ge 3)
& $Cli check --all --csv | Set-Content -Encoding UTF8 hands-on\between.csv
$between = Import-Csv hands-on\between.csv
foreach ($id in '7zip.7zip', 'Kitware.CMake', 'JRSoftware.InnoSetup') { $between | Where-Object package -eq $id | ForEach-Object { Write-Host "$($_.name): $($_.status) $($_.listed)" } }
Check 'install: no downloads are left behind' (-not (Get-ChildItem "$env:LOCALAPPDATA\Burnish\updates" -ErrorAction SilentlyContinue))
}

if ($Part -in 'all', 'install-app') {
$ErrorActionPreference = 'Continue'
# ---- Real updates in the app, the way a person does it ----
& $Cli check --all --csv | Set-Content -Encoding UTF8 hands-on\between.csv; $between = Import-Csv hands-on\between.csv
$wanted = @($between | Where-Object { $_.status -eq 'UpdateAvailable' -and $_.package -in 'Mozilla.Firefox', 'StrawberryPerl.StrawberryPerl', 'Google.Chrome' })
$rest = @{}; $between | Where-Object { $_.status -eq 'UpdateAvailable' -and $_.package -notin $wanted.package } | ForEach-Object { $rest[$_.package] = $_.new }
[IO.File]::WriteAllText("$env:LOCALAPPDATA\Burnish\choices.json", (@{ Skipped = $rest } | ConvertTo-Json -Compress))
Set-ItemProperty $themes AppsUseLightTheme 1 -Type DWord
$p = Start-Process $App -PassThru; [void](Checked $p); Start-Sleep 8; Shot 'install-ready'
function Update-Button { (Window-Of $p).FindAll([Windows.Automation.TreeScope]::Descendants, [Windows.Automation.Condition]::TrueCondition) |
  Where-Object { $_.Current.Name -match '^Update( all| \d+)?$' -and $_.Current.ClassName -eq 'Button' } | Select-Object -First 1 }
# The question comes in a window of its own, so wait for that.
$button = Update-Button
$button.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke(); Start-Sleep 3; Shot 'install-first-question'
function On-Desktop($name) { [Windows.Automation.AutomationElement]::RootElement.FindFirst([Windows.Automation.TreeScope]::Descendants, (New-Object Windows.Automation.PropertyCondition ([Windows.Automation.AutomationElement]::NameProperty), $name)) }
$continue = On-Desktop 'Continue'
Check 'install: it asks who runs the installers, once' ([bool]$continue)
if ($continue) { Press $continue }
$seen = @{}
$over = Wait-Until {
  $names = @(Names $p)
  foreach ($stage in 'Downloading', 'Checking', 'Installing', 'Needs an answer') { if ($names -contains $stage -and -not $seen[$stage]) { $seen[$stage] = $true; Shot ('install-' + $stage.ToLower().Replace(' ', '-')) } }
  $yes = Find $p 'Install it'; if (-not $yes) { $yes = Find $p "It's closed" }
  if ($yes -and $yes.Current.IsEnabled -and -not $yes.Current.IsOffscreen) { Write-Host "Asked: $(($names -match 'checksum|still open') -join ' ')"; Press $yes }
  # The bar says "1 of 3 done" on the way and "2 of 3 updated" at the end; when all went well the page closes itself.
  ($seen.Count -gt 0) -and -not ($names -match '^\d+ of \d+ done$')
} 2400
Shot 'install-over'
Write-Host "Seen on the way: $($seen.Keys -join ', ')"; (Names $p) | Where-Object { $_ } | Write-Host
Check 'install: the updates in the app finish' $over
$isDone = New-Object Windows.Automation.AndCondition (New-Object Windows.Automation.PropertyCondition ([Windows.Automation.AutomationElement]::NameProperty), 'Done'), (New-Object Windows.Automation.PropertyCondition ([Windows.Automation.AutomationElement]::ControlTypeProperty), ([Windows.Automation.ControlType]::Button))
$doneButton = (Window-Of $p).FindFirst([Windows.Automation.TreeScope]::Descendants, $isDone); if ($doneButton) { Press $doneButton }
[void](Checked $p); Start-Sleep 3; Shot 'install-afterwards'
& $Cli check --all --csv | Set-Content -Encoding UTF8 hands-on\after-install.csv
$after = Import-Csv hands-on\after-install.csv
foreach ($w in $wanted) {
  $now = $after | Where-Object package -eq $w.package | Select-Object -First 1
  if ($w.package -eq 'StrawberryPerl.StrawberryPerl') {
    # Its old version has to be removed first, so it must be left alone, with the reason.
    $why = & $Cli update $w.package --yes 2>&1 | Out-String
    Check 'install: Strawberry Perl is left to the person, and says why' ($now.listed -eq $w.listed -and $why -match 'has to be removed before'); continue
  }
  Check "install: $($w.name) went from $($w.listed) to $($now.listed) in the app" ($now.status -eq 'UpToDate')
  if ($now.status -ne 'UpToDate') { Write-Host "Why: $(& $Cli update $w.package --yes 2>&1 | Out-String)" }
}
Check 'install: the app is still running' (-not $p.HasExited)
Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue
}

if ($Part -in 'all', 'back') {
$ErrorActionPreference = 'Continue'
# ---- Going back: update real apps, put the earlier version back, and ask the apps themselves ----
function Cli-Says($what, $id, $answer) {
  $script:turn++; $file = "hands-on\back-$script:turn-$what-$id.txt"
  $u = Start-Process $Cli -ArgumentList (@($what, $id) + $answer) -PassThru -NoNewWindow -RedirectStandardInput $nobody -RedirectStandardOutput $file
  [void]$u.Handle
  if (-not $u.WaitForExit(300000)) { Shot "back-stuck-$id"; & taskkill /pid $u.Id /t /f | Out-Null }
  $script:code = $u.ExitCode; $script:said = Get-Content -Raw $file; Write-Host "---- $what $id, code $script:code`n$script:said"
}
$proofs = [ordered]@{
  'GitHub.cli' = { (& "$env:ProgramFiles\GitHub CLI\gh.exe" --version)[0] }
  '7zip.7zip' = { (Get-Item "$env:ProgramFiles\7-Zip\7z.exe").VersionInfo.ProductVersion }
  'Kitware.CMake' = { (& "$env:ProgramFiles\CMake\bin\cmake.exe" --version)[0] }
  'JRSoftware.InnoSetup' = { (Get-FileHash "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe").Hash }
}
foreach ($id in $proofs.Keys) {
  $old = & $proofs[$id]; Cli-Says 'update' $id @('--yes'); $new = & $proofs[$id]; Write-Host "$id says: $old, then $new"
  if ($code -ne 0) { Check "back: $id is updated first" $false; continue }
  Check "back: $id really changed" ($new -ne $old)
  if ($id -eq 'Kitware.CMake') { # the catalogue skipped 4.5.0, so there is nothing to go back to and Burnish says so
    Cli-Says 'back' $id @('--yes'); Check "back: $id has no way back and stays" ($code -eq 3 -and $said -match 'no installer' -and (& $proofs[$id]) -eq $new); continue
  }
  Cli-Says 'back' $id @(); Check "back: without a yes $id stays" ($code -eq 4 -and (& $proofs[$id]) -eq $new)
  Cli-Says 'back' $id @('--yes'); $now = & $proofs[$id]; Write-Host "$id says: $now"
  Check "back: $id is what it was" ($code -eq 0 -and $now -eq $old)
}
# Forwards and back once more: this time nothing has to be downloaded.
Cli-Says 'update' '7zip.7zip' @('--yes'); Cli-Says 'back' '7zip.7zip' @('--yes')
Check 'back: the second time it uses the installer it kept' ($code -eq 0 -and $said -match 'kept on this PC\. The copy')
Get-ChildItem "$env:LOCALAPPDATA\Burnish\kept" | Format-Table Name, Length | Out-String | Write-Host

# The same in the app, with Firefox.
$fox = "$env:ProgramFiles\Mozilla Firefox\firefox.exe"; $old = (Get-Item $fox).VersionInfo.ProductVersion
[IO.File]::WriteAllText("$env:LOCALAPPDATA\Burnish\choices.json", '{"RunInstallers":true}')
Set-ItemProperty $themes AppsUseLightTheme 1 -Type DWord
Cli-Says 'update' 'Mozilla.Firefox' @('--yes'); $new = (Get-Item $fox).VersionInfo.ProductVersion
Cli-Says 'update' 'Google.Chrome' @('--yes')
$p = Start-Process $App -PassThru; [void](Checked $p); Start-Sleep 4
Choose (Find $p 'Installed'); Choose (Find-Row $p 'Google Chrome'); Start-Sleep 1; Shot 'back-chrome'
Choose (Find-Row $p 'Mozilla Firefox'); Start-Sleep 1; Shot 'back-firefox'; Choose (Find $p 'History'); Start-Sleep 1; Shot 'back-history'
$button = Find $p "Go back to $old"; Check "back: Firefox $new offers $old" ([bool]$button)
if ($button) {
  Press $button
  Check 'back: it says what that means first' (Wait-Until { (Names $p) -match 'Older versions also miss' }); Start-Sleep 1; Shot 'back-question'
  Check 'back: and nothing has changed yet' ((Get-Item $fox).VersionInfo.ProductVersion -eq $new)
  Press (Find $p 'Go back')
  [void](Wait-Until { -not ((Names $p) -match '^Going back$') } 1200); [void](Checked $p); Start-Sleep 4; Shot 'back-over'
  (Names $p) | Where-Object { $_ } | Select-Object -First 40 | Write-Host
  $now = (Get-Item $fox).VersionInfo.ProductVersion
  Check "back: Firefox went from $new to $now in the app" ($now -eq $old)
  Choose (Find $p 'Skipped'); Start-Sleep 1; Shot 'back-skipped'
  Check 'back: the version it left is skipped, not offered again' ([bool](Find-Row $p 'Mozilla Firefox'))
}
Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue
}

if ($Part -in 'all', 'sources') {
$ErrorActionPreference = 'Continue'; $ProgressPreference = 'SilentlyContinue'
# ---- The apps' own places, with real apps in the version before their newest ----
$old = New-Item -ItemType Directory -Force "$env:TEMP\burnish-old"
$apps = @(
  @{ Name = 'draw.io'; From = 'jgraph/drawio-desktop/releases/download/v33.0.6/draw.io-33.0.6-windows-installer.exe'; Kind = 'OwnFeed' },
  @{ Name = 'Bruno'; From = 'usebruno/bruno/releases/download/v4.3.0/bruno_4.3.0_x64_win.exe'; Kind = 'OwnFeed' },
  @{ Name = 'MarkText'; From = 'marktext/marktext/releases/download/v0.23.0/marktext-win-x64-0.23.0-setup.exe'; Kind = 'OwnFeed' },
  @{ Name = 'Heroic'; From = 'Heroic-Games-Launcher/HeroicGamesLauncher/releases/download/v2.22.3/Heroic-2.22.3-Setup-x64.exe'; Kind = 'None' },
  @{ Name = 'Yaak'; From = 'mountain-loop/yaak/releases/download/v2026.9.0/Yaak_2026.9.0_x64-setup.exe'; Kind = 'UpdatesItself' })
$i = 0; foreach ($a in $apps) { $a.File = "$old\$i.exe"; $i++ }
$loads = $apps | ForEach-Object { Start-Process curl.exe -ArgumentList '-sLf', '-m', '300', '-o', $_.File, "https://github.com/$($_.From)" -PassThru -NoNewWindow }
$loads | ForEach-Object { $_.WaitForExit() }
foreach ($a in $apps) {
  $u = Start-Process $a.File -ArgumentList '/S' -PassThru
  if (-not $u.WaitForExit(180000)) { Shot "sources-stuck-$($a.Name)"; $u.Kill() }
}
Start-Sleep 5
Get-Process | Where-Object { $_.Name -match '^(draw\.io|Bruno|Heroic|MarkText|yaak)' } | Stop-Process -Force -ErrorAction SilentlyContinue
& $Cli check --csv --without-catalogue 2>hands-on\feeds.txt | Set-Content -Encoding UTF8 hands-on\feeds.csv
Get-Content hands-on\feeds.txt; $rows = Import-Csv hands-on\feeds.csv
$rows | Where-Object offered | Format-Table status, name, listed, file, new, source, offered, reason -AutoSize | Out-String -Width 220 | Write-Host
Get-ChildItem "$env:LOCALAPPDATA\Programs", $env:ProgramFiles -Recurse -Depth 3 -Filter app-update.yml -ErrorAction SilentlyContinue | ForEach-Object { Write-Host "$($_.FullName)`n$(Get-Content -Raw $_.FullName)" }
$unsigned = 0
foreach ($a in $apps | Where-Object { $_.Kind -ne 'None' }) {
  $row = $rows | Where-Object name -match "^$([regex]::Escape($a.Name))" | Select-Object -First 1
  Check "sources: $($a.Name) $($row.listed) has $($row.new) in its own feed" ($row.status -eq 'UpdateAvailable' -and $row.source -eq $a.Kind)
  if (-not $row) { continue }
  function Try-Update($answer) {
    $file = "hands-on\sources-$($a.Name)-$(if ($answer) { 'yes' } else { 'no' }).txt"
    $u = Start-Process $Cli -ArgumentList (@('update', "`"$($row.name)`"", '--without-catalogue') + $answer) -PassThru -NoNewWindow -RedirectStandardInput $nobody -RedirectStandardOutput $file
    [void]$u.Handle
    if (-not $u.WaitForExit(240000)) { Shot "sources-stuck-$($a.Name)"; & taskkill /pid $u.Id /t /f | Out-Null }
    $script:code = $u.ExitCode; $script:said = Get-Content -Raw $file; Write-Host "---- $($a.Name), code $script:code`n$script:said"
  }
  if ($a.Kind -eq 'UpdatesItself') { Try-Update @('--yes'); Check "sources: $($a.Name) is left to update itself" ($code -eq 4 -and $said -match 'updates itself'); continue }
  $signature = (Get-AuthenticodeSignature $a.File).Status; Write-Host "$($a.Name)'s signature: $signature"
  if ($signature -eq 'NotSigned') { $unsigned++; Try-Update @(); Check "sources: $($a.Name) isn't signed, so without a yes nothing happens" ($code -eq 4 -and $said -match 'Question: ') }
  Try-Update @('--yes')
  Check "sources: $($a.Name) is updated from its own feed" ($code -eq 0)
}

if (-not $unsigned) { Write-Host 'NOT TESTED  an unsigned app with a feed of its own: all of these are signed' }

# ---- GitHub: from the version before to the newest, compared with the catalogue ----
foreach ($id in 'GitHub.cli', '7zip.7zip', 'Kitware.CMake', 'Notepad++.Notepad++') {
  $said = & $Cli newest $id 2>&1 | Out-String; $code = $LASTEXITCODE; Write-Host "---- $id, code $code`n$said"
  if ($code -eq 5) { Write-Host "NOT TESTED  ${id}: GitHub is ahead of the catalogue right now" } else { Check "sources: GitHub leads to the newest $id, with the catalogue's checksums" ($code -eq 0) }
}

$said = & $Cli newest Git.Git 2>&1 | Out-String
Check "sources: Git writes its tags another way than the catalogue, so GitHub isn't believed" ($LASTEXITCODE -eq 3)

# ---- Everything together, and how long it takes ----
foreach ($time in 'first', 'second') {
  & $Cli check --all --csv 2>hands-on\together-$time.txt | Set-Content -Encoding UTF8 hands-on\together.csv
  $line = (Get-Content hands-on\together-$time.txt | Where-Object { $_ -match 'Checked in' } | Select-Object -First 1); Write-Host "The $time time: $line"
  Check "sources: the $time whole check takes under 30 s" ($line -match 'Checked in ([\d.]+) s' -and [double]$Matches[1] -lt 30)
}
Import-Csv hands-on\together.csv | Where-Object { $_.offered -or $_.source } | Format-Table status, name, listed, new, source, offered -AutoSize | Out-String -Width 200 | Write-Host
$heroic = Import-Csv hands-on\together.csv | Where-Object name -match '^Heroic' | Select-Object -First 1
Check "sources: Heroic $($heroic.listed) has $($heroic.new), from any source" ($heroic.status -eq 'UpdateAvailable')
Write-Host "Kept: $((Get-ChildItem "$env:LOCALAPPDATA\Burnish\details").Count) details; community file $(Test-Path "$env:LOCALAPPDATA\Burnish\community.json")"
$p = Start-Process $App -PassThru; [void](Checked $p); Start-Sleep 4
$yaak = Find-Row $p 'Yaak'; if ($yaak) { Choose $yaak }; Shot 'sources-updates'
$magick = Find-Row $p 'ImageMagick'; if ($magick) { Choose $magick; Shot 'sources-from-github' }
Stop-Process -Id $p.Id -Force

# ---- Really installing what GitHub has. Where the catalogue has it too, it is treated as one version behind ----
function From-GitHub($id, $name, $answer) {
  $file = "hands-on\github-$name-$(if ($answer) { 'yes' } else { 'no' }).txt"
  $u = Start-Process $Cli -ArgumentList (@('update', $id, '--from-github') + $answer) -PassThru -NoNewWindow -RedirectStandardInput $nobody -RedirectStandardOutput $file
  [void]$u.Handle
  if (-not $u.WaitForExit(240000)) { Shot "github-stuck-$name"; & taskkill /pid $u.Id /t /f | Out-Null }
  $script:code = $u.ExitCode; $script:said = Get-Content -Raw $file; Write-Host "---- $id, code $script:code`n$script:said"
}
$gh = "$env:ProgramFiles\GitHub CLI\gh.exe"; Write-Host "GitHub CLI before: $((& $gh --version)[0])"
From-GitHub 'GitHub.cli' 'gh' @('--yes'); $now = (& $gh --version)[0]; Write-Host "GitHub CLI after: $now"
Check 'sources: GitHub CLI is installed from GitHub, and says so itself' ($code -eq 0 -and $said -match '-> ([\d.]+), from GitHub' -and $now -match [regex]::Escape($Matches[1]))
$zip = "$env:ProgramFiles\7-Zip\7z.exe"; $old = (Get-Item $zip).VersionInfo.ProductVersion
From-GitHub '7zip.7zip' '7zip' @()
Check "sources: 7-Zip isn't signed, so from GitHub it needs a yes" ($code -eq 4 -and $said -match 'Question: ' -and (Get-Item $zip).VersionInfo.ProductVersion -eq $old)
From-GitHub '7zip.7zip' '7zip' @('--yes'); $now = (Get-Item $zip).VersionInfo.ProductVersion; Write-Host "7-Zip: $old, then $now"
Check 'sources: with a yes 7-Zip is installed from GitHub' ($code -eq 0 -and $said -match '-> ([\d.]+), from GitHub' -and $now -eq $Matches[1])
# These the catalogue really doesn't have yet, on some days.
$ahead = Import-Csv hands-on\together.csv | Where-Object { $_.source -eq 'GitHub' }
if (-not $ahead) { Write-Host 'NOT TESTED  an app GitHub really has before the catalogue: there is none today' }
foreach ($row in $ahead) { Write-Host ($row | Out-String); From-GitHub $row.package ($row.name -replace '\W.*') @('--yes') }
}

if ($Part -in 'all', 'unasked') {
# ---- Updating without asking: only what was chosen, only after the wait, and with nobody at the PC ----
function Versions { $v = @{}; & $Cli check --all --csv | ConvertFrom-Csv | Where-Object package | ForEach-Object { $v[$_.package] = $_.listed }; $v }
function Quietly($days) {
  [IO.File]::WriteAllText("$env:LOCALAPPDATA\Burnish\choices.json", "{`"WaitDays`":$days,`"Policies`":{`"Kitware.CMake`":1,`"7zip.7zip`":1,`"JRSoftware.InnoSetup`":1,`"LLVM.LLVM`":1,`"StrawberryPerl.StrawberryPerl`":1}}")
  $script:p = Start-Process $App -ArgumentList '--minimized' -PassThru
}
$before = Versions
Quietly 365; Start-Sleep 40
Stop-Process -Id $p.Id -Force; $p.WaitForExit(); $now = Versions
Check 'unasked: nothing goes in before its wait is over' (-not ($before.Keys | Where-Object { $before[$_] -ne $now[$_] }))
Quietly 1
$file = "$env:LOCALAPPDATA\Burnish\choices.json"
Check 'unasked: what it can not install by itself is remembered' (Wait-Until { (Get-Content -Raw $file -ErrorAction SilentlyContinue) -match '"Failed":\{[^}]*StrawberryPerl' } 480)
Write-Host (Get-Content -Raw $file)
Start-Sleep 5; Shot 'unasked-over'
$now = Versions; $changed = @($before.Keys | Where-Object { $before[$_] -ne $now[$_] })
foreach ($id in $changed) { Write-Host "$id went from $($before[$id]) to $($now[$id])" }
Check 'unasked: the chosen apps are updated' ($changed.Count -ge 2)
Check 'unasked: and no others' (-not ($changed | Where-Object { $_ -notin 'Kitware.CMake', '7zip.7zip', 'JRSoftware.InnoSetup' }))
Check 'unasked: a major upgrade stays with the person' ($before['LLVM.LLVM'] -eq $now['LLVM.LLVM'])
Check 'unasked: no window came up' (-not (Window-Of $p))
$again = Start-Process $App -PassThru; [void](Checked $p); Start-Sleep 3; Shot 'unasked-afterwards'
Stop-Process -Id $p.Id -Force
}

if ($Part -in 'all', 'all-apps') {
$ErrorActionPreference = 'Continue'
# ---- burnish update --all: what the app's button would take, and nothing else ----
function Listed { $v = @{}; & $Cli check --all --csv 2>$null | ConvertFrom-Csv | Where-Object package | ForEach-Object { $v[$_.package] = $_ }; $v }
$before = Listed; $file = "$env:LOCALAPPDATA\Burnish\choices.json"
$rest = @{}; $before.Values | Where-Object { $_.status -eq 'UpdateAvailable' -and $_.package -notin 'Kitware.CMake', 'JRSoftware.InnoSetup', 'LLVM.LLVM' } | ForEach-Object { $rest[$_.package] = $_.new }
[IO.File]::WriteAllText($file, (@{ Skipped = $rest } | ConvertTo-Json -Compress))
function Update-All {
  $u = Start-Process $Cli -ArgumentList 'update', '--all' -PassThru -NoNewWindow -RedirectStandardInput $nobody -RedirectStandardOutput hands-on\all-apps.txt
  [void]$u.Handle
  if (-not $u.WaitForExit(480000)) { Shot 'all-apps-stuck'; & taskkill /pid $u.Id /t /f | Out-Null }
  $script:code = $u.ExitCode; $script:said = Get-Content -Raw hands-on\all-apps.txt; Write-Host "code $script:code`n$script:said"
}
& $Cli update --all --yes | Out-Null; Check 'all-apps: it takes no yes for everything at once' ($LASTEXITCODE -eq 2)
$lock = [IO.File]::Open("$env:LOCALAPPDATA\Burnish\updating.lock", 'OpenOrCreate', 'ReadWrite', 'None')
Update-All; Check 'all-apps: it waits its turn while the app is updating' ($code -eq 5); $lock.Dispose()
Check 'all-apps: and nothing went in' ((Listed)['Kitware.CMake'].listed -eq $before['Kitware.CMake'].listed)
Update-All; $now = Listed
$changed = @($before.Keys | Where-Object { $now[$_] -and $before[$_].listed -ne $now[$_].listed })
foreach ($id in $changed) { Write-Host "$id went from $($before[$id].listed) to $($now[$id].listed)" }
Check 'all-apps: CMake is updated' ('Kitware.CMake' -in $changed)
# Inno Setup may have a question, and with nobody there the answer is no.
Check 'all-apps: Inno Setup is too, or it says that it is not' (('JRSoftware.InnoSetup' -in $changed -and $code -eq 0) -or ($code -eq 4 -and $said -match 'Not updated: .*Inno Setup'))
Check 'all-apps: and no others' (-not ($changed | Where-Object { $_ -notin 'Kitware.CMake', 'JRSoftware.InnoSetup' }))
if ($before['LLVM.LLVM'].major) { Check 'all-apps: a major upgrade is named, not installed' ($said -match 'LLVM.*Major upgrade') } else { Write-Host 'NOT TESTED  a major upgrade: LLVM has none today' }
Update-All; Check 'all-apps: a second time CMake is left as it is' ($said -notmatch 'CMake')
$said = & $Cli update CMake 2>&1 | Out-String; Check 'all-apps: one word of a name is enough' ($LASTEXITCODE -eq 3 -and $said -match 'No update for CMake')
}

if ($Part -in 'all', 'command') {
# ---- The command on the website, word for word, clicked through like a person would ----
$line = 'irm https://github.com/EnigmaticZee/Burnish/raw/burnish-windows/windows/download/Burnish-Setup.exe -OutFile $env:TEMP\Burnish-Setup.exe; & $env:TEMP\Burnish-Setup.exe'
$there = "$env:LOCALAPPDATA\Programs\Burnish\Burnish.exe"; $usual = $env:TEMP; $keys = New-Object -ComObject WScript.Shell
$spaced = "$env:SystemDrive\Burnish test\Temp folder"; New-Item -ItemType Directory -Force $spaced | Out-Null
foreach ($try in @('powershell.exe', $usual), @('powershell.exe', $spaced), @('pwsh.exe', $spaced)) {
  $shell, $env:TEMP = $try; $env:TMP = $env:TEMP
  $what = "command: $shell, $(if ($env:TEMP -match ' ') { 'TEMP with a space' } else { 'the usual TEMP' })"
  $file = "$env:TEMP\Burnish-Setup.exe"
  $said = "$PWD\hands-on\command.txt"
  $encoded = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($line))
  $c = Start-Process $shell -ArgumentList '-NoProfile', '-EncodedCommand', $encoded -PassThru -RedirectStandardError $said
  $wizard = { Get-Process 'Burnish-Setup*' -ErrorAction SilentlyContinue | Where-Object MainWindowTitle | Select-Object -First 1 }
  Check "$what`: the installer opens" (Wait-Until $wizard 240)
  Check "$what`: the file arrived whole" ((Test-Path $file) -and (Get-FileHash $file).Hash -eq (Get-FileHash 'download\Burnish-Setup.exe').Hash)
  Start-Sleep 1; Shot "command-$($shell -replace '\..*')"
  for ($i = 0; $i -lt 20 -and ($w = & $wizard); $i++) { if ($keys.AppActivate($w.Id)) { $keys.SendKeys('{ENTER}') }; Start-Sleep 2 }
  Check "$what`: Burnish is installed" ((Test-Path $there) -and -not (& $wizard))
  Check "$what`: and opens" (Wait-Until { Get-Process Burnish -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $there } })
  Shot "command-$($shell -replace '\..*')-after"
  $errors = Get-Content $said -Raw -ErrorAction SilentlyContinue; if ($errors) { Write-Host "It said: $errors" }
  $remove = Start-Process "$env:LOCALAPPDATA\Programs\Burnish\unins000.exe" -ArgumentList '/SILENT', '/SUPPRESSMSGBOXES' -PassThru; [void]$remove.WaitForExit(60000)
  Check "$what`: and can be removed" (Wait-Until { -not (Test-Path $there) } 120)
}
$env:TEMP = $usual; $env:TMP = $usual
}

if ($Part -in 'all', 'self') {
# ---- The installer people download from the branch ----
$there = "$env:LOCALAPPDATA\Programs\Burnish\Burnish.exe"
function Running-Copy { Get-Process Burnish -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $there } | Select-Object -First 1 }
$setup = Start-Process 'download\Burnish-Setup.exe' -ArgumentList '/SILENT', '/SUPPRESSMSGBOXES' -PassThru
Check 'download: the installer on the branch installs' ($setup.WaitForExit(60000) -and $setup.ExitCode -eq 0 -and (Test-Path $there))
Check 'download: it is the version in VERSION' ((Test-Path $there) -and (Get-Item $there).VersionInfo.ProductVersion -match "^$([regex]::Escape((Get-Content VERSION).Trim()))")
Check 'download: Burnish runs' (Wait-Until { Running-Copy })
# Two copies that start in the same moment settle between them which one stays, so ask again each time.
Start-Process $there
Check 'download: its window opens' (Wait-Until { $script:p = Running-Copy; $script:p -and (Window-Of $script:p) } 80)
Choose (Find $p 'Settings'); Choose (Find $p 'About'); Press (Find $p 'Look for a new version')
Check 'download: it has the update key, and finds nothing newer' (Wait-Until { (Names $p) -match 'This is the newest version' } 120)
Shot 'download'
$remove = Start-Process "$env:LOCALAPPDATA\Programs\Burnish\unins000.exe" -ArgumentList '/SILENT', '/SUPPRESSMSGBOXES' -PassThru; [void]$remove.WaitForExit(60000)
Check 'download: and it can be removed' (Wait-Until { -not (Test-Path $there) } 120)

# ---- The first installer people could download, updating itself from the real release ----
$latest = (Get-Content VERSION).Trim()
Invoke-WebRequest -UseBasicParsing https://raw.githubusercontent.com/EnigmaticZee/Burnish/3b5abab/windows/download/Burnish-Setup.exe -OutFile out\first.exe
$setup = Start-Process out\first.exe -ArgumentList '/SILENT', '/SUPPRESSMSGBOXES' -PassThru
Check 'release: 1.0.0 installs' ($setup.WaitForExit(60000) -and (Test-Path $there) -and (Get-Item $there).VersionInfo.ProductVersion -match '^1\.0\.0' -and (Wait-Until { Running-Copy }))
Start-Process $there; [void](Wait-Until { $script:p = Running-Copy; $script:p -and (Window-Of $script:p) } 80)
Check "release: it says by itself that there is a $latest" (Wait-Until { Find $p "Update Burnish to $latest" } 240)
Shot 'release-offered'
Press (Find $p "Update Burnish to $latest")
Check 'release: the update is in' (Wait-Until { (Get-Item $there -ErrorAction SilentlyContinue).VersionInfo.ProductVersion -match "^$([regex]::Escape($latest))" } 240)
Check 'release: and running' (Wait-Until { Running-Copy } 240)
$remove = Start-Process "$env:LOCALAPPDATA\Programs\Burnish\unins000.exe" -ArgumentList '/SILENT', '/SUPPRESSMSGBOXES' -PassThru; [void]$remove.WaitForExit(60000)
Check 'release: and it can be removed' (Wait-Until { -not (Test-Path $there) } 120)

# ---- Installing Burnish, updating it and removing it, with two copies built with a key made up here and a server on this machine ----
$openssl = "$env:ProgramFiles\Git\usr\bin\openssl.exe"; $serve = "$PWD\out\server"; $new = "$serve\windows-v1.1.0"
New-Item -ItemType Directory -Force $new | Out-Null
$ErrorActionPreference = 'Continue' # openssl talks on the error stream
& $openssl genpkey -algorithm ed25519 -out out\test.pem 2>$null
& $openssl pkey -in out\test.pem -pubout -outform DER -out out\test.der 2>$null
& $openssl req -x509 -newkey rsa:2048 -nodes -keyout out\web.key -out out\web.crt -days 2 -subj /CN=localhost -addext 'subjectAltName=DNS:localhost' 2>$null
$ErrorActionPreference = 'Stop'
$der = [IO.File]::ReadAllBytes("$PWD\out\test.der"); $key = [Convert]::ToBase64String($der[($der.Length - 32)..($der.Length - 1)])
Import-Certificate out\web.crt -CertStoreLocation Cert:\LocalMachine\Root | Out-Null
$iscc = "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe"
foreach ($v in '1.0.0', '1.1.0') {
  dotnet publish src/Burnish.App -c Release -o "out/self-$v" "/p:Version=$v" "/p:UpdateKey=$key" '/p:ReleaseList=https://localhost:8443/releases.json' '/p:ReleaseFiles=https://localhost:8443/' | Select-Object -Last 1 | Write-Host
  dotnet publish src/Burnish.Cli -c Release -o "out/self-cli-$v" "/p:Version=$v" | Select-Object -Last 1 | Write-Host
  & $iscc /Q "/DVersion=$v" "/DApp=$PWD\out\self-$v" "/DCli=$PWD\out\self-cli-$v" "/DOut=$PWD\out\setup-$v" installer\Burnish.iss
  Check "self: the installer of $v is made" (Test-Path "out\setup-$v\Burnish-Setup.exe")
}
Write-Host "The installer is $([math]::Round((Get-Item 'out\setup-1.1.0\Burnish-Setup.exe').Length / 1MB, 1)) MB"
Copy-Item 'out\setup-1.1.0\Burnish-Setup.exe' $new
function Sign($version) {
  $sum = (Get-FileHash "$new\Burnish-Setup.exe").Hash.ToLowerInvariant()
  [IO.File]::WriteAllText("$PWD\out\message", "Burnish for Windows $version`n$sum`n")
  & $openssl pkeyutl -sign -inkey out\test.pem -rawin -in out\message -out out\signature
  [IO.File]::WriteAllText("$new\Burnish-Setup.exe.sig", [Convert]::ToBase64String([IO.File]::ReadAllBytes("$PWD\out\signature")))
}
@{ tag_name = 'v9.0.0'; assets = @() }, @{ tag_name = 'windows-v1.1.0'; draft = $false; prerelease = $false; html_url = 'https://localhost:8443/'; assets = @(
  @{ name = 'Burnish-Setup.exe'; browser_download_url = 'https://localhost:8443/windows-v1.1.0/Burnish-Setup.exe' }, @{ name = 'Burnish-Setup.exe.sig'; browser_download_url = 'https://localhost:8443/windows-v1.1.0/Burnish-Setup.exe.sig' }) } |
  ConvertTo-Json -Depth 5 | ForEach-Object { [IO.File]::WriteAllText("$serve\releases.json", $_) }
Set-Content out\serve.py @'
import http.server, os, ssl, sys
context = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
context.load_cert_chain(sys.argv[1], sys.argv[2])
os.chdir(sys.argv[3])
server = http.server.ThreadingHTTPServer(("localhost", 8443), http.server.SimpleHTTPRequestHandler)
server.socket = context.wrap_socket(server.socket, server_side=True)
server.serve_forever()
'@
$server = Start-Process python -ArgumentList 'out\serve.py', 'out\web.crt', 'out\web.key', $serve -PassThru -WindowStyle Hidden
Start-Sleep 2

$home1 = "$env:LOCALAPPDATA\Programs\Burnish"; $exe = "$home1\Burnish.exe"
$run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
function Starts { (Get-ItemProperty $run -ErrorAction SilentlyContinue).Burnish }
function Mine { Get-Process Burnish -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe } | Select-Object -First 1 }
function Raw-Path { (Get-Item HKCU:\Environment).GetValue('Path', $null, 'DoNotExpandEnvironmentNames') }
$pathWas = Raw-Path
Set-ItemProperty HKCU:\Environment Path '%USERPROFILE%\my tools;C:\Other' -Type ExpandString; $pathBefore = Raw-Path
$setup = Start-Process 'out\setup-1.0.0\Burnish-Setup.exe' -PassThru
Check 'self: the installer opens its own window, without asking for admin rights' (Wait-Until { $setup.Refresh(); -not $setup.HasExited -and (Get-Process | Where-Object { $_.MainWindowTitle -match 'Setup - Burnish' }) } 80)
Start-Sleep 1; Shot 'installer'
Get-Process | Where-Object { $_.MainWindowTitle -match 'Setup - Burnish' } | Stop-Process -Force; Start-Sleep 1
$setup = Start-Process 'out\setup-1.0.0\Burnish-Setup.exe' -ArgumentList '/SILENT', '/SUPPRESSMSGBOXES' -PassThru
Check 'self: it installs' ($setup.WaitForExit(60000) -and $setup.ExitCode -eq 0 -and (Test-Path $exe))
Check 'self: the burnish command is on the Path, and the rest of it is untouched' ((Raw-Path) -eq "$pathBefore;$home1\bin")
$asked = & cmd /c "set PATH=$home1\bin;%PATH%&& burnish check 2>hands-on\typed.txt" | Out-String # while Burnish itself has only just started
Check 'self: and typing burnish check works' ($asked -match 'Up to date \(\d+\)')
$typed = Get-Content -Raw hands-on\typed.txt; Check "self: and the two don't get in each other's way" (-not $typed); if ($typed) { Write-Host $typed }
Check 'self: Burnish starts by the clock' (Wait-Until { Mine })
Check 'self: and with Windows' ((Starts) -eq "`"$exe`" --minimized")
$listed = Get-ItemProperty "$list\*" | Where-Object DisplayName -eq 'Burnish'
Check 'self: Windows lists it' ($listed.DisplayVersion -eq '1.0.0' -and $listed.Publisher -eq 'Polite Owl')
Remove-ItemProperty $run Burnish # as switching it off in Settings does

# An installer that isn't signed for this version is refused. Its signature is good, but for another one.
Sign '1.0.5'
# It turns up while the window is open, which is when a screen reader could miss the new button.
Stop-Process -Id (Mine).Id -Force; Start-Sleep 1
New-Item -ItemType Directory -Force "$env:LOCALAPPDATA\Burnish" | Out-Null
[IO.File]::WriteAllText("$env:LOCALAPPDATA\Burnish\choices.json", '{"KeepBurnishUpdated":false}')
$p = Start-Process $exe -PassThru; [void](Wait-Until { Window-Of $p }); [void](Names $p)
Choose (Find $p 'Settings'); Choose (Find $p 'About')
Check 'self: it does not look when that is switched off' (-not (Find $p 'Update Burnish to 1.1.0'))
Press (Find $p 'Look for a new version')
Check 'self: a new version shows beside the name' (Wait-Until { Find $p 'Update Burnish to 1.1.0' } 120)
Shot 'self-new-version'
if (-not (Find $p 'Update Burnish to 1.1.0')) { Write-Host "Process $($p.Id), window: $((Window-Of $p) -ne $null), names: $((Names $p | Select-Object -First 60) -join ' | ')" }
Press (Find $p 'Update Burnish to 1.1.0')
Check 'self: a wrongly signed installer is refused, and it says so' (Wait-Until { (Names $p) -match "isn't signed with Burnish's own key" } 120)
Shot 'self-refused'
Start-Sleep 3
Check 'self: and Burnish is still the old one, and running' ((Get-Item $exe).VersionInfo.ProductVersion -match '^1\.0\.0' -and -not $p.HasExited)
Check 'self: the refused installer is thrown away' (-not (Get-ChildItem "$env:LOCALAPPDATA\Burnish\updates" -Recurse -File -ErrorAction SilentlyContinue))

Sign '1.1.0'
Press (Find $p 'Update Burnish to 1.1.0')
Check 'self: Burnish quits for its installer' ($p.WaitForExit(60000))
Check 'self: the new version is in' (Wait-Until { (Get-Item $exe -ErrorAction SilentlyContinue).VersionInfo.ProductVersion -match '^1\.1\.0' } 240)
Check 'self: and running again' (Wait-Until { Mine } 240)
Start-Sleep 3
Check 'self: the command is the new one too, and still once on the Path' ((Get-Item "$home1\bin\burnish.exe").VersionInfo.ProductVersion -match '^1\.1\.0' -and (Raw-Path) -eq "$pathBefore;$home1\bin")
Check 'self: it still does not start with Windows' (-not (Starts))
Check 'self: the choices are still there' (Test-Path "$env:LOCALAPPDATA\Burnish\choices.json")
$p = Mine; Start-Process $exe; [void](Wait-Until { Window-Of $p })
Choose (Find $p 'Installed'); [void](Checked $p)
Check 'self: Burnish leaves itself out of its list' (-not (Find-Row $p 'Burnish 1.1.0') -and @(Get-ItemProperty "$list\*" | Where-Object DisplayName -eq 'Burnish').Count -eq 1)
Choose (Find $p 'Settings'); Choose (Find $p 'About')
Press (Find $p 'Look for a new version')
Check 'self: then there is nothing newer' (Wait-Until { (Names $p) -match 'This is the newest version' } 80)
Shot 'self-updated'

$listed = Get-ItemProperty "$list\*" | Where-Object DisplayName -eq 'Burnish'
$remove = Start-Process ($listed.UninstallString -replace '"', '') -ArgumentList '/SILENT', '/SUPPRESSMSGBOXES' -PassThru
[void]$remove.WaitForExit(60000)
Check 'self: removing it takes everything away' (Wait-Until { -not (Test-Path $home1) -and -not (Test-Path "$env:LOCALAPPDATA\Burnish") -and -not (Starts) -and -not (Mine) } 120)
Check 'self: and the Path is what it was' ((Raw-Path) -eq $pathBefore)
if ($pathWas) { Set-ItemProperty HKCU:\Environment Path $pathWas -Type ExpandString } else { Remove-ItemProperty HKCU:\Environment Path }
Stop-Process -Id $server.Id -Force
}

if ($Part -eq 'none') { return } # pictures.ps1 only wants the helpers above
Remove-Item hands-on\good.msix, hands-on\bad.msix, hands-on\good.db, hands-on\bad.db -ErrorAction SilentlyContinue
if ($script:failures.Count) { Write-Host "Failed: $($script:failures -join '; ')"; exit 1 }
Write-Host 'All hands-on checks passed'
exit 0 # not the code of the last command that was meant to fail
