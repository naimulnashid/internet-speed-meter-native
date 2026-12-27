<#
.SYNOPSIS
  Install-Folder: puts a new build where an app is installed, or leaves the
  version there as it was. Dot-sourced by Install.ps1.

.DESCRIPTION
  The build is laid out in <folder>.new, so all that can go wrong with 200 MB
  of files happens while the installed app is untouched and running. Then the
  app is closed and two renames change over. Any failure puts the old folder
  back and starts again what was closed.

    -Folder   Where the app is installed.
    -Fill     Lays the build out in the folder it is given.
    -Stop     Closes what runs from the installed folder and waits for it to
              end. Outputs a name for each thing closed. It runs again while
              the folder is held, because a scheduled task can start the app
              at any moment.
    -Restart  Gets those names, after a failure only, and starts them.

  The blocks run inside Install-Folder and see its variables before the
  script's own: $Folder, $Fill, $Stop, $Restart, $WaitSeconds, $next,
  $previous, $closed, $until, $told and $why are taken.

  Copied from Onyx, reference/windows; a fix lands there first. A release zip
  that carries Install.ps1 must carry this file beside it. Pure ASCII, for
  Windows PowerShell 5.1.
#>
function Install-Folder {
  param(
    [Parameter(Mandatory)][string]$Folder,
    [Parameter(Mandatory)][scriptblock]$Fill,
    [Parameter(Mandatory)][scriptblock]$Stop,
    [Parameter(Mandatory)][scriptblock]$Restart,
    [int]$WaitSeconds = 20
  )
  $ErrorActionPreference = 'Stop'
  $next = "$Folder.new"
  $previous = "$Folder.old"
  $closed = New-Object 'System.Collections.Generic.List[string]'
  try {
    # Cut off between the two renames last time: the working copy is the old one.
    if (-not (Test-Path -LiteralPath $Folder) -and (Test-Path -LiteralPath $previous)) { Move-Folder $previous $Folder $WaitSeconds }
    foreach ($left in $next, $previous) { if (Test-Path -LiteralPath $left) { Remove-Item -LiteralPath $left -Recurse -Force } }

    New-Item -ItemType Directory -Force $next | Out-Null
    & $Fill $next | Out-Null

    $until = (Get-Date).AddSeconds($WaitSeconds)
    $told = $false
    while ($true) {
      # Noted one by one, so a Stop that fails halfway still says what it closed.
      & $Stop | ForEach-Object { $closed.Add([string]$_) }
      if (-not (Test-Path -LiteralPath $Folder)) { break }
      try { [IO.Directory]::Move($Folder, $previous); break }
      catch { if ((Get-Date) -ge $until) { throw } }
      if (-not $told) { Write-Host 'The installed folder is in use; waiting for it...'; $told = $true }
      Start-Sleep -Milliseconds 300
    }
    Move-Folder $next $Folder $WaitSeconds
  } catch {
    $why = $_.Exception.GetBaseException().Message
    if (-not (Test-Path -LiteralPath $Folder) -and (Test-Path -LiteralPath $previous)) {
      try { Move-Folder $previous $Folder $WaitSeconds }
      catch { throw "Not updated: $why The version installed before is whole, in $previous, but could not be put back. Run this again, or rename that folder to $Folder." }
    }
    if (Test-Path -LiteralPath $next) { Remove-Item -LiteralPath $next -Recurse -Force -ErrorAction SilentlyContinue }
    if (-not (Test-Path -LiteralPath $Folder)) { throw "Not installed: $why" }
    if ($closed.Count) {
      try { & $Restart @($closed | Select-Object -Unique) | Out-Null }
      catch { Write-Host "Could not start it again: $($_.Exception.Message)" -ForegroundColor Yellow }
    }
    throw "Not updated: $why The version installed before is still in place."
  }
  # Held for a moment by a program on its way out, it is removed by the next update.
  if (Test-Path -LiteralPath $previous) { Remove-Item -LiteralPath $previous -Recurse -Force -ErrorAction SilentlyContinue }
}

# A scanner, or a program that has just ended, can hold a folder a moment longer.
function Move-Folder([string]$from, [string]$to, [int]$seconds) {
  $limit = (Get-Date).AddSeconds($seconds)
  while ($true) {
    try { [IO.Directory]::Move($from, $to); return } catch { if ((Get-Date) -ge $limit) { throw } }
    Start-Sleep -Milliseconds 300
  }
}
