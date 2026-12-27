<#
.SYNOPSIS
  Makes an update fail at each step, on scratch folders, and checks that the
  version installed before is still there. A few seconds.

.DESCRIPTION
  Takes Install-Build and Move-Folder out of Install.ps1 as they are and runs
  them on folders in %TEMP%. Nothing installed, running or registered is
  touched: Stop-Installed is a stand-in here.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File scripts\Test-InstallSwap.ps1
#>
$ErrorActionPreference = 'Stop'
$ast = [Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot 'Install.ps1'), [ref]$null, [ref]$null)
foreach ($name in 'Install-Build', 'Move-Folder') {
  $found = $ast.Find({ param($n) $n -is [Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq $name }.GetNewClosure(), $true)
  . ([scriptblock]::Create($found.Extent.Text))
}
$script:stopped = $false
function Stop-Installed { $script:stopped = $true }

$work = Join-Path $env:TEMP ('speedmeter-swap-' + [Guid]::NewGuid().ToString('N'))
$from = Join-Path $work 'build'
$to = Join-Path $work 'app'
$un = Join-Path $work 'Uninstall.ps1'
$script:failed = 0
function Check([string]$what, [bool]$ok) {
  if (-not $ok) { $script:failed++ }
  Write-Host ("  {0}  {1}" -f $(if ($ok) { 'ok  ' } else { 'FAIL' }), $what)
}
function Reset-Folders {
  if (Test-Path $work) { Remove-Item $work -Recurse -Force }
  foreach ($f in "$from\sub", "$to\sub") { New-Item -ItemType Directory -Force $f | Out-Null }
  Set-Content "$from\version.txt" 'new'; Set-Content "$from\sub\a.txt" 'new'
  Set-Content "$to\version.txt" 'old'; Set-Content "$to\sub\gone.txt" 'old'
  Set-Content $un 'uninstall'
  $script:stopped = $false
}
function Version { if (Test-Path "$to\version.txt") { Get-Content "$to\version.txt" } else { 'nothing' } }
function Try-Install { try { Install-Build $from $to $un $false; '' } catch { "$_" } }
function Check-Tidy { Check 'nothing left beside it' (-not (Test-Path "$to.new") -and -not (Test-Path "$to.old")) }

try {
  Write-Host 'An update'
  Reset-Folders
  $e = Try-Install
  Check 'the new version is in place, whole' ($e -eq '' -and (Version) -eq 'new' -and (Test-Path "$to\sub\a.txt") -and (Test-Path "$to\Uninstall.ps1"))
  Check 'none of the old one is' (-not (Test-Path "$to\sub\gone.txt"))
  Check-Tidy

  Write-Host 'A first install'
  Reset-Folders
  Remove-Item $to -Recurse -Force
  $e = Try-Install
  Check 'the new version is in place' ($e -eq '' -and (Version) -eq 'new')

  Write-Host 'A file that cannot be copied'
  Reset-Folders
  $lock = [IO.File]::Open("$from\sub\a.txt", 'Open', 'Read', 'None')
  $e = Try-Install
  $lock.Dispose()
  Check 'it says so' ($e -like 'Not updated:*')
  Check 'the old version is whole, and was never closed' ((Version) -eq 'old' -and (Test-Path "$to\sub\gone.txt") -and -not $script:stopped)
  Check-Tidy

  Write-Host 'An installed file held open'
  Reset-Folders
  $lock = [IO.File]::Open("$to\sub\gone.txt", 'Open', 'Read', 'None')
  $e = Try-Install
  $lock.Dispose()
  Check 'it says so' ($e -like 'Not updated:*')
  Check 'the old version is whole' ((Version) -eq 'old' -and (Test-Path "$to\sub\gone.txt"))
  Check-Tidy

  Write-Host 'The new folder held open at the change-over'
  Reset-Folders
  function Stop-Installed { $script:stopped = $true; $script:lock = [IO.File]::Open("$to.new\sub\a.txt", 'Open', 'Read', 'Read') }
  $e = Try-Install
  $script:lock.Dispose()
  function Stop-Installed { $script:stopped = $true }
  Check 'it says so' ($e -like 'Not updated:*')
  Check 'the old version is back, whole' ((Version) -eq 'old' -and (Test-Path "$to\sub\gone.txt"))

  Write-Host 'After an update cut off between the renames'
  Reset-Folders
  Rename-Item $to 'app.old'
  Set-Content "$from\locked.txt" 'x'
  $lock = [IO.File]::Open("$from\locked.txt", 'Open', 'Read', 'None')
  $e = Try-Install
  $lock.Dispose()
  Check 'the old version is back even when this one fails too' ((Version) -eq 'old')
  $e = Try-Install
  Check 'and the next one goes in' ($e -eq '' -and (Version) -eq 'new')
  Check-Tidy
}
finally {
  if (Test-Path $work) { Remove-Item $work -Recurse -Force }
}
if ($script:failed) { Write-Host "$($script:failed) FAILED" -ForegroundColor Red; exit 1 }
Write-Host 'All passed' -ForegroundColor Green
