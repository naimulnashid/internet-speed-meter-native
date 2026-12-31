<#
.SYNOPSIS
  Renders dashboard pages to PNGs from inside the app, one launch each.

.DESCRIPTION
  Each entry is "name=page[,scroll]" (page is speed or test). The app renders
  its own XAML tree (SPEEDMETER_DEBUG_SNAPSHOT) and exits, so this works with
  the screen locked or the window covered, where Capture-Window.ps1's screen
  and PrintWindow grabs come back black. Writes screenshots\<name>.png (the
  window) and screenshots\<name>.page.png (the whole page, top to bottom).
  -FullPage <width> grows the window to the whole page at that width first, so
  <name>.png has the title bar and top bar above the page, top to bottom.
  A capture is checked: the window's title must name the page asked for from
  first to last. Another copy's request, or with -Foreground a click in the
  window, can change the page part way, and the picture would then show the
  wrong page, half drawn. Such a capture is deleted and taken
  once more; a second miss is an error.
  Runs against -DataDir (default .\demo-data) with its own settings and local
  folders, so neither the real history nor your preferences are touched.
#>
param(
  [string[]]$Views = @('speed=speed'),
  [string]$DataDir,
  [string]$Configuration = 'Debug',
  [ValidateSet('dark', 'light')][string]$Theme = 'dark',
  [double]$Delay = 2.5,
  [int]$FullPage = 0,
  # Show the windows on the real screen, to watch a run.
  [switch]$Foreground
)
$ErrorActionPreference = 'Stop'

# Off the screen unless asked otherwise: this script runs itself again on a
# desktop of its own, where its windows can neither be seen nor clicked.
if (-not $Foreground -and $env:ONYX_HIDDEN_DESKTOP -ne '1') {
  & (Join-Path $PSScriptRoot 'Run-Hidden.ps1') -File $PSCommandPath -Parameters $PSBoundParameters -Separator ';' -TimeoutSeconds 3600
  return
}

$root = Split-Path $PSScriptRoot -Parent
if (-not $DataDir) { $DataDir = Join-Path $root 'demo-data' }
# Without the demo's settings.ini the app would fall back to the real folders.
if (-not (Test-Path (Join-Path $DataDir '.speed-meter-demo')) -or -not (Test-Path (Join-Path $DataDir 'settings.ini'))) {
  throw "$DataDir is not demo data. Make some first: dotnet run --project src\SpeedMeter.Cli -- demo-data demo-data"
}
$exe = Join-Path $root "src\SpeedMeter.App\bin\x64\$Configuration\net10.0-windows10.0.26100.0\win-x64\SpeedMeter.exe"
$local = Join-Path $DataDir 'local'
New-Item -ItemType Directory -Force $local | Out-Null
# The theme is a window preference, so it is set in the demo's own local folder.
Set-Content -Path (Join-Path $local 'app-settings.json') -Value ('{ "Theme": "' + $Theme + '", "TrayNoteShown": true }') -Encoding ASCII
$env:SPEEDMETER_SETTINGS_DIR = $DataDir
$env:SPEEDMETER_LOCAL_DIR = $local
# Growing the window takes a few passes; a picture before they end is cut short.
if ($FullPage -gt 0) { $Delay = [Math]::Max($Delay, 6); $env:SPEEDMETER_DEBUG_FULLPAGE = "$FullPage" }
else { Remove-Item Env:SPEEDMETER_DEBUG_FULLPAGE -ErrorAction SilentlyContinue }
$env:SPEEDMETER_DEBUG_SNAPSHOT_DELAY = "$Delay"
# An invented connection card: a screenshot must never show this machine's address.
$env:SPEEDMETER_DEBUG_FAKE_META = '1'

# Through `powershell -File` an array arrives as one string, so views may
# also be separated by semicolons: -Views 'speed=speed;test=test'.
$Views = @($Views | ForEach-Object { $_ -split '\s*;\s*' } | Where-Object { $_ })

# The demo dashboard's window titles while a capture ran, in order; $null when it never ended.
function Watch-Titles($process, [int]$seconds) {
  $seen = New-Object System.Collections.Generic.List[string]
  $deadline = (Get-Date).AddSeconds($seconds)
  while (-not $process.HasExited) {
    if ((Get-Date) -ge $deadline) { return $null }
    foreach ($p in (Get-Process SpeedMeter -ErrorAction SilentlyContinue)) {
      $title = $p.MainWindowTitle
      if ($p.Path -ieq $exe -and $title -and ($seen.Count -eq 0 -or $seen[$seen.Count - 1] -ne $title)) { $seen.Add($title) }
    }
    Start-Sleep -Milliseconds 100
  }
  return ,$seen.ToArray()
}

foreach ($view in $Views) {
  $name, $spec = $view -split '=', 2
  $page = ($spec -split ',')[0]
  # The window is named after its page, "Speed test ..." or "Speed ...". It opens
  # on Speed and may go on to Test; once on the page asked for it must stay there.
  $wanted = if ($page -eq 'test') { '^Speed test ' } else { '^Speed (?!test )' }
  $out = Join-Path $root "screenshots\$name.png"
  $env:SPEEDMETER_DEBUG_VIEW = $spec
  $env:SPEEDMETER_DEBUG_SNAPSHOT = $out
  $good = $false
  for ($attempt = 1; $attempt -le 2 -and -not $good; $attempt++) {
    $p = Start-Process -FilePath $exe -PassThru
    $titles = Watch-Titles $p 120
    if ($null -eq $titles) { Stop-Process -Id $p.Id -Force; throw "No snapshot of $name within 120 seconds." }
    # The meter exits first, its dashboard a moment later. Until the dashboard
    # has gone, a new one would hand itself to it and draw nothing.
    $deadline = (Get-Date).AddSeconds(20)
    while ((Get-Process SpeedMeter -ErrorAction SilentlyContinue | Where-Object { $_.Path -ieq $exe }) -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 250 }
    Start-Sleep -Seconds 1
    $arrived = $false
    $left = $false
    foreach ($title in $titles) {
      if ($title -match $wanted) { $arrived = $true } elseif ($arrived) { $left = $true }
    }
    $good = $arrived -and -not $left
    if ($good) { continue }
    Remove-Item $out, ([IO.Path]::ChangeExtension($out, '.page.png')) -ErrorAction SilentlyContinue
    Write-Output "Try $attempt of $name did not stay on the $page page. Leave its window alone while it runs."
  }
  if (-not $good) { throw "No good capture of $name after two tries." }
  Write-Output "Saved $out"
}
