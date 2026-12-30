# Uses the app and the check command on a clean Windows machine the way a person would. A screenshot of
# each step goes to hands-on/. Meant for a throwaway machine: it adds and removes its own test entries
# in this user's list of installed apps, and changes the light or dark setting.
param([string]$App = 'out\app\Burnish.exe', [string]$Cli = 'out\cli\burnish-cli.exe')
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing, UIAutomationClient, UIAutomationTypes
New-Item -ItemType Directory -Force hands-on | Out-Null
$script:n = 0; $script:failures = @()

function Check($what, $ok) {
  if ($ok) { Write-Host "PASS  $what" } else { Write-Host "FAIL  $what"; $script:failures += $what }
}
function Shot($name) {
  $script:n++
  $b = [Windows.Forms.Screen]::PrimaryScreen.Bounds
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
function Wait-Until([scriptblock]$test) {
  for ($i = 0; $i -lt 40; $i++) { if (& $test) { return $true }; Start-Sleep -Milliseconds 250 }
  return $false
}

# ---- The app ----
$themes = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize'
New-Item -Force $themes -ErrorAction SilentlyContinue | Out-Null
foreach ($light in 1, 0) {
  $theme = if ($light) { 'light' } else { 'dark' }
  Set-ItemProperty $themes AppsUseLightTheme $light -Type DWord
  $p = Start-Process $App -PassThru
  Check "${theme}: the window opens" (Wait-Until { Window-Of $p })
  Start-Sleep 2; Shot "window-$theme"
  (Window-Of $p).GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern).Close()
  Check "${theme}: closing hides the window" (Wait-Until { -not (Window-Of $p) })
  Check "${theme}: Burnish keeps running in the tray" (-not $p.HasExited)
  $second = Start-Process $App -PassThru
  Check "${theme}: starting it again shows the same copy's window" (Wait-Until { Window-Of $p })
  Check "${theme}: the second copy closes itself" ($second.WaitForExit(10000))
  if ($light -eq 0) {
    (Window-Of $p).GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern).Close(); Start-Sleep 5
    $p.Refresh(); $cpu = $p.TotalProcessorTime; Start-Sleep 10; $p.Refresh()
    $used = ($p.TotalProcessorTime - $cpu).TotalSeconds; $mb = [math]::Round($p.WorkingSet64 / 1MB)
    Write-Host "Idle for 10 s in the tray: $([math]::Round($used, 2)) s of CPU, $mb MB of memory"
    Check 'under 100 MB with the window closed' ($mb -lt 100)
    Check 'quiet when idle' ($used -lt 0.5)
  }
  Stop-Process -Id $p.Id -Force; $p.WaitForExit()
}
$p = Start-Process $App -ArgumentList '--minimized' -PassThru; Start-Sleep 4
Check '--minimized starts without a window' ((-not $p.HasExited) -and (-not (Window-Of $p)))
Stop-Process -Id $p.Id -Force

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

Remove-Item hands-on\good.msix, hands-on\bad.msix, hands-on\good.db, hands-on\bad.db -ErrorAction SilentlyContinue
if ($script:failures.Count) { Write-Host "Failed: $($script:failures -join '; ')"; exit 1 }
Write-Host 'All hands-on checks passed'
