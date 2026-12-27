<#
.SYNOPSIS
  Makes an update fail at each step, on scratch folders, and checks that the
  version installed before is still there and started again. Under a minute.

.DESCRIPTION
  Runs Install-Folder from the InstallSwap.ps1 beside it, in %TEMP%. Nothing
  installed, running or registered is touched. With an Install.ps1 beside it
  too, it checks that the installer goes through Install-Folder.

  Copied from Onyx, reference/windows; a fix lands there first.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File scripts\Test-InstallSwap.ps1
#>
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'InstallSwap.ps1')

$work = Join-Path $env:TEMP ('install-swap-' + [Guid]::NewGuid().ToString('N'))
$from = Join-Path $work 'build'
$to = Join-Path $work 'app'
$script:failed = 0
function Check([string]$what, [bool]$ok) {
  if (-not $ok) { $script:failed++ }
  Write-Host ("  {0}  {1}" -f $(if ($ok) { 'ok  ' } else { 'FAIL' }), $what)
}
$fill = { param($into) Copy-Item (Join-Path $from '*') $into -Recurse -Force }
$stop = { $script:stops++; 'app' }
$restart = { param([string[]]$names) $script:restarted = $names -join ',' }
function Reset-Folders {
  if (Test-Path $work) { Remove-Item $work -Recurse -Force }
  foreach ($f in "$from\sub", "$to\sub") { New-Item -ItemType Directory -Force $f | Out-Null }
  Set-Content "$from\version.txt" 'new'; Set-Content "$from\sub\a.txt" 'new'
  Set-Content "$to\version.txt" 'old'; Set-Content "$to\sub\gone.txt" 'old'
  $script:stops = 0
  $script:restarted = ''
}
function Get-Installed { if (Test-Path "$to\version.txt") { Get-Content "$to\version.txt" } else { 'nothing' } }
function Try-Install([scriptblock]$filling = $fill, [scriptblock]$stopping = $stop, [int]$wait = 1) {
  try { Install-Folder -Folder $to -Fill $filling -Stop $stopping -Restart $restart -WaitSeconds $wait; '' } catch { "$_" }
}
function Lock-File([string]$path, [string]$share) { [IO.File]::Open($path, 'Open', 'Read', $share) }
function Check-Old([string]$said) {
  Check 'it says so' ($said -like 'Not updated:*still in place.')
  Check 'the old version is in place, whole' ((Get-Installed) -eq 'old' -and (Test-Path "$to\sub\gone.txt") -and -not (Test-Path "$to\sub\a.txt"))
}
function Check-Tidy { Check 'nothing left beside it' (-not (Test-Path "$to.new") -and -not (Test-Path "$to.old")) }

try {
  Write-Host 'An update'
  Reset-Folders
  $e = Try-Install
  Check 'the new version is in place, whole' ($e -eq '' -and (Get-Installed) -eq 'new' -and (Test-Path "$to\sub\a.txt"))
  Check 'none of the old one is' (-not (Test-Path "$to\sub\gone.txt"))
  Check 'what was closed is left to the installer' ($script:restarted -eq '')
  Check-Tidy

  Write-Host 'A first install'
  Reset-Folders
  Remove-Item $to -Recurse -Force
  $e = Try-Install
  Check 'the new version is in place' ($e -eq '' -and (Get-Installed) -eq 'new')

  Write-Host 'A first install that fails'
  Reset-Folders
  Remove-Item $to -Recurse -Force
  $e = Try-Install { param($into) Copy-Item (Join-Path $from '*') $into -Recurse; throw 'disk full' }
  Check 'it says so' ($e -like 'Not installed: disk full*')
  Check 'nothing half-made is left' ((Get-Installed) -eq 'nothing')
  Check-Tidy

  Write-Host 'A file that cannot be copied'
  Reset-Folders
  $lock = Lock-File "$from\sub\a.txt" 'None'
  $e = Try-Install
  $lock.Dispose()
  Check-Old $e
  Check 'the app was never closed' ($script:stops -eq 0 -and $script:restarted -eq '')
  Check-Tidy

  Write-Host 'Closing the app fails halfway'
  Reset-Folders
  $e = Try-Install $fill { 'app'; throw 'access denied' }
  Check-Old $e
  Check 'what had been closed is started again' ($script:restarted -eq 'app')
  Check-Tidy

  Write-Host 'An installed file held open throughout'
  Reset-Folders
  $lock = Lock-File "$to\sub\gone.txt" 'None'
  $e = Try-Install
  $lock.Dispose()
  Check-Old $e
  Check 'the app is started again, once' ($script:restarted -eq 'app' -and $script:stops -gt 1)
  Check-Tidy

  Write-Host 'A scheduled run that starts just after the app is closed'
  Reset-Folders
  $script:run = $null
  $e = Try-Install $fill {
    $script:stops++
    if ($script:stops -eq 1) { $script:run = Start-Process powershell.exe '-NoProfile -Command Start-Sleep 60' -WorkingDirectory $to -WindowStyle Hidden -PassThru; Start-Sleep -Milliseconds 500 }
    else { Stop-Process -Id $script:run.Id -Force -ErrorAction SilentlyContinue; $script:run.WaitForExit(5000) | Out-Null }
  } 15
  if (-not $script:run.HasExited) { Stop-Process -Id $script:run.Id -Force }
  Check 'it is closed too, and the update goes in' ($e -eq '' -and (Get-Installed) -eq 'new' -and $script:stops -gt 1)
  Check-Tidy

  Write-Host 'The new folder held open at the change-over'
  Reset-Folders
  $script:lock = $null
  $e = Try-Install $fill { if (-not $script:lock) { $script:lock = Lock-File "$to.new\sub\a.txt" 'Read' }; 'app' }
  $script:lock.Dispose()
  Check-Old $e
  Check 'the app is started again' ($script:restarted -eq 'app')
  Check 'the next update goes in' ((Try-Install) -eq '' -and (Get-Installed) -eq 'new')
  Check-Tidy

  Write-Host 'After an update cut off between the renames'
  Reset-Folders
  Rename-Item $to 'app.old'
  $lock = Lock-File "$from\sub\a.txt" 'None'
  $e = Try-Install
  $lock.Dispose()
  Check 'the old version is back even when this one fails too' ((Get-Installed) -eq 'old')
  Check 'and the next one goes in' ((Try-Install) -eq '' -and (Get-Installed) -eq 'new')
  Check-Tidy
}
finally {
  if (Test-Path $work) { Remove-Item $work -Recurse -Force }
}

$installer = Join-Path $PSScriptRoot 'Install.ps1'
if (Test-Path $installer) {
  Write-Host 'Install.ps1'
  $errors = $null
  $ast = [Management.Automation.Language.Parser]::ParseFile($installer, [ref]$null, [ref]$errors)
  $calls = @($ast.FindAll({ param($n) $n -is [Management.Automation.Language.CommandAst] }, $true))
  Check 'it parses' (-not $errors)
  Check 'it goes through Install-Folder' ([bool]@($calls | Where-Object { $_.GetCommandName() -eq 'Install-Folder' }))
  Check 'it never deletes the installed folder itself' (-not @($calls | Where-Object { $_.GetCommandName() -eq 'Remove-Item' -and $_.Extent.Text -match '\$target\b' }))
}
if ($script:failed) { Write-Host "$($script:failed) FAILED" -ForegroundColor Red; exit 1 }
Write-Host 'All passed' -ForegroundColor Green
