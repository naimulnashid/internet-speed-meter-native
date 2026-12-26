<#
.SYNOPSIS
  Closes a demo meter's windows the ways Windows, installers and people do, and
  checks what is left running. About 35 seconds.

.DESCRIPTION
  A closed readout cannot come back. Until 0.2.4 the meter went on without it:
  no speeds on the taskbar until a restart, and an error on every heartbeat.
  Now a close from Windows or an installer ends the meter with its last minute
  written, and Alt+F4 closes nothing for good.

  Runs on demo data only, beside the real meter. Its readout covers the real
  one while it runs.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File scripts\Test-MeterClosing.ps1 -Exe publish\SpeedMeter\SpeedMeter.exe
#>
param([Parameter(Mandatory = $true)][string]$Exe)

$root = Split-Path $PSScriptRoot -Parent
$Exe = (Resolve-Path $Exe).Path
$demo = Join-Path $env:TEMP ('speedmeter-closing-' + [Guid]::NewGuid().ToString('N'))
& dotnet run --project (Join-Path $root 'src\SpeedMeter.Cli') -- demo-data $demo | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'Writing the demo data failed.' }
$ini = Join-Path $demo 'settings.ini'
(Get-Content $ini) -replace '^record=.*', 'record=1' -replace '^taskbartext=.*', 'taskbartext=1' | Set-Content $ini -Encoding Ascii
$env:SPEEDMETER_SETTINGS_DIR = $demo
$env:SPEEDMETER_LOCAL_DIR = Join-Path $demo 'local'
$log = Join-Path $demo 'local\logs\crash.log'
$script:failed = 0

Add-Type @'
using System; using System.Text; using System.Collections.Generic; using System.Runtime.InteropServices;
public static class W {
 public delegate bool P(IntPtr h, IntPtr l);
 [DllImport("user32.dll")] static extern bool EnumWindows(P p, IntPtr l);
 [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
 [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
 [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
 [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr h, uint m, IntPtr w, IntPtr l, uint f, uint t, out IntPtr r);
 public static List<IntPtr> Of(int pid){ var a=new List<IntPtr>(); EnumWindows((h,l)=>{uint p;GetWindowThreadProcessId(h,out p); if(p==pid)a.Add(h); return true;},IntPtr.Zero); return a; }
 public static string Name(IntPtr h){ var s=new StringBuilder(200); GetClassName(h,s,200); return s.ToString(); }
 public static int Ex(IntPtr h){ return GetWindowLong(h,-20); }
 public static void Send(IntPtr h, uint m, int w, int l){ IntPtr r; SendMessageTimeout(h,m,(IntPtr)w,(IntPtr)l,2,3000,out r); }
}
'@

function Start-Meter {
  $script:p = Start-Process $Exe -ArgumentList '--tray' -PassThru
  Start-Sleep 5
}
function Stop-Meter {
  if (-not $p.HasExited) { Stop-Process -Id $p.Id -Force; $p.WaitForExit(3000) | Out-Null }
  Remove-Item $log -ErrorAction SilentlyContinue
}
# The readout is the layered, never-activated window. The panel is the one that
# can be activated; it is there, hidden, from the start. Not told by its topmost
# flag, which Windows can take away while it is hidden.
function Get-Forms { [W]::Of($p.Id) | Where-Object { [W]::Name($_) -like 'WindowsForms*' } }
function Get-Readout { Get-Forms | Where-Object { ([W]::Ex($_) -band 0x08080000) -eq 0x08080000 } | Select-Object -First 1 }
function Get-Panel { Get-Forms | Where-Object { ([W]::Ex($_) -band 0x08010000) -eq 0x00010000 } | Select-Object -First 1 }
function Send-All([int]$message, [int]$w, [int]$l) { foreach ($h in [W]::Of($p.Id)) { [W]::Send($h, $message, $w, $l) } }
function Get-Minutes { (Get-ChildItem $demo -Recurse -Filter '????-??.bin' | Measure-Object Length -Sum).Sum / 40 }
function Assert([string]$what, [bool]$good) {
  Write-Host ('  {0}  {1}' -f $(if ($good) { 'ok  ' } else { 'FAIL' }), $what)
  if ($good) { return }
  $script:failed++
  if ($p.HasExited) { Write-Host "          the process ended with code $($p.ExitCode)" }
  else { Write-Host ('          windows: ' + (([W]::Of($p.Id) | ForEach-Object { '{0}/{1:X}' -f [W]::Name($_), [W]::Ex($_) }) -join ' ')) }
  if (Test-Path $log) { Get-Content $log -TotalCount 2 | ForEach-Object { Write-Host "          $_" } }
}
function Assert-Ended([int]$before) {
  Start-Sleep 3
  Assert 'the meter ended' $p.HasExited
  Assert 'its last minute was written' ((Get-Minutes) -gt $before)
  Assert 'no error logged' (-not (Test-Path $log))
}
function Assert-Running {
  Start-Sleep 2
  Assert 'the meter runs, readout in place' (-not $p.HasExited -and [bool](Get-Readout))
  Assert 'no error logged' (-not (Test-Path $log))
}

try {
  Write-Host 'Session end, or an installer closing it'
  Start-Meter; $n = Get-Minutes
  Send-All 0x11 0 1; Send-All 0x16 1 1   # WM_QUERYENDSESSION, WM_ENDSESSION
  Assert-Ended $n; Stop-Meter

  Write-Host 'The readout asked to close'
  Start-Meter; $n = Get-Minutes
  [W]::Send((Get-Readout), 0x10, 0, 0)   # WM_CLOSE
  Assert-Ended $n; Stop-Meter

  Write-Host 'A shutdown that was cancelled'
  Start-Meter
  Send-All 0x11 0 0; Send-All 0x16 0 0
  Assert-Running; Stop-Meter

  Write-Host 'Alt+F4 on the readout, then on the panel'
  Start-Meter
  $readout = Get-Readout; $panel = Get-Panel
  Assert 'both windows are there' ([bool]$readout -and [bool]$panel)
  foreach ($h in $readout, $panel) { if ($h) { [W]::Send($h, 0x112, 0xF060, 0) } }   # WM_SYSCOMMAND, SC_CLOSE
  Start-Sleep 1
  Assert 'the readout is still its own window' ((Get-Readout) -eq $readout)
  Assert 'the panel is still its own window' ((Get-Panel) -eq $panel)
  Assert-Running; Stop-Meter
} finally {
  if ($p -and -not $p.HasExited) { Stop-Process -Id $p.Id -Force; Start-Sleep 1 }
  Remove-Item -Recurse -Force $demo -ErrorAction SilentlyContinue
}
if ($script:failed) { Write-Host "$($script:failed) failed" -ForegroundColor Red; exit 1 }
Write-Host 'All passed' -ForegroundColor Green
