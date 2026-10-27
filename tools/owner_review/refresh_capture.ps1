#Requires -Version 7.2
<#
.SYNOPSIS
  Run one review capture with the checkout build lease held for its whole length (called by refresh_evidence.py).

.DESCRIPTION
  Enter-MultitoolBuildSlot (shared/Multitool.Shared/tools/scripts/Multitool.Build.psm1) takes this checkout's build
  mutex and one of the two machine build slots, admitting only with at least 4 GiB of commit headroom and 1 GiB of free
  physical memory. While the lease is held no build of this checkout can start, so no build overwrites (or fails to
  overwrite, MSB3026) a BethesdaMultitool.exe or DLL the capture has open. The lease is released in `finally`.

  -Request is a JSON file:
    { "mode": "gate", "executable", "outputDirectory", "acceptedDirectory" | null, "entriesPath" | null, "name",
      "timeoutMinutes" }   one entry through tools/scripts/Invoke-ClassicCaptureGate.ps1 (-Name, -Executable explicit)
    { "mode": "cli", "executable", "argv": [..], "outputDirectory", "timeoutMinutes" }   the CLI with an argv list
  -Result receives { exitCode, timedOut, startedUtc, endedUtc, admission: {...}, error }.
  Exit 0 when the wrapped run exited 0, 1 otherwise, 2 when admission failed.
#>
[CmdletBinding()]
param(
  [Parameter(Mandatory = $true)][string]$Request,
  [Parameter(Mandatory = $true)][string]$Result,
  [ValidateRange(1, 86400)][double]$AdmissionTimeoutSeconds = 60
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
Import-Module (Join-Path $repoRoot 'shared/Multitool.Shared/tools/scripts/Multitool.Build.psm1') -Force
$req = Get-Content -LiteralPath $Request -Raw | ConvertFrom-Json
$record = [ordered]@{ exitCode = $null; timedOut = $false; startedUtc = $null; endedUtc = $null; admission = $null; error = $null }

function Save-Result {
  [IO.File]::WriteAllText($Result, ($record | ConvertTo-Json -Depth 8) + "`n", [Text.UTF8Encoding]::new($false))
}

function ConvertTo-Argument([string]$Text) {
  # The rules CommandLineToArgvW and .NET use: backslashes are literal except before a quote.
  if ($Text.Length -gt 0 -and $Text -notmatch '[\s"]') { return $Text }
  $builder = [Text.StringBuilder]::new('"')
  $pending = 0
  foreach ($character in $Text.ToCharArray()) {
    if ($character -eq [char]0x5C) { $pending++; continue }
    if ($character -eq [char]0x22) { [void]$builder.Append([char]0x5C, 2 * $pending + 1).Append($character) }
    else { [void]$builder.Append([char]0x5C, $pending).Append($character) }
    $pending = 0
  }
  [void]$builder.Append([char]0x5C, 2 * $pending).Append('"')
  return $builder.ToString()
}

$lease = $null
try {
  $lease = Enter-MultitoolBuildSlot -RepoRoot $repoRoot -TimeoutSeconds $AdmissionTimeoutSeconds -MinFreeGB 1 -MinCommitHeadroomGB 4
}
catch {
  $record.error = "admission: $($_.Exception.Message)"
  Save-Result
  exit 2
}
try {
  $record.admission = [ordered]@{ slot = $lease.SlotIndex; physicalGB = [Math]::Round($lease.FreeGB, 2); commitHeadroomGB = if ($null -ne $lease.CommitHeadroomGB) { [Math]::Round($lease.CommitHeadroomGB, 2) } else { $null } }
  $record.startedUtc = [DateTime]::UtcNow.ToString('o')
  $timeout = [int]$req.timeoutMinutes
  if ($req.mode -eq 'gate') {
    $gate = Join-Path $repoRoot 'tools/scripts/Invoke-ClassicCaptureGate.ps1'
    $arguments = @('-NoProfile', '-NonInteractive', '-File', $gate, '-OutputDirectory', $req.outputDirectory,
      '-Executable', $req.executable, '-Name', $req.name, '-CaptureTimeoutMinutes', [string]$timeout)
    if ($req.acceptedDirectory) { $arguments += @('-AcceptedDirectory', $req.acceptedDirectory) }
    elseif ($req.entriesPath) { $arguments += @('-EntriesPath', $req.entriesPath) }
    else { throw 'A gate request names an accepted set or an entries file.' }
    $process = Start-Process -FilePath 'pwsh' -ArgumentList ($arguments | ForEach-Object { ConvertTo-Argument $_ }) -WorkingDirectory $repoRoot -NoNewWindow -PassThru -RedirectStandardOutput (Join-Path (Split-Path -Parent $Result) 'gate.stdout.txt') -RedirectStandardError (Join-Path (Split-Path -Parent $Result) 'gate.stderr.txt')
  }
  elseif ($req.mode -eq 'cli') {
    $process = Start-Process -FilePath $req.executable -ArgumentList (@($req.argv) | ForEach-Object { ConvertTo-Argument ([string]$_) }) -WorkingDirectory $repoRoot -NoNewWindow -PassThru -RedirectStandardOutput (Join-Path (Split-Path -Parent $Result) 'cli.stdout.txt') -RedirectStandardError (Join-Path (Split-Path -Parent $Result) 'cli.stderr.txt')
  }
  else { throw "Unknown mode $($req.mode)." }
  $null = $process.Handle
  if (-not $process.WaitForExit([int][Math]::Min([int]::MaxValue, ($timeout + 30) * 60 * 1000))) {
    $record.timedOut = $true
    $process.Kill($true)
    $process.WaitForExit()
  }
  $record.exitCode = $process.ExitCode
}
catch {
  $record.error = $_.Exception.Message
}
finally {
  $record.endedUtc = [DateTime]::UtcNow.ToString('o')
  if ($null -ne $lease) { Exit-MultitoolBuildSlot $lease }
  Save-Result
}
if ($record.exitCode -eq 0 -and -not $record.timedOut -and -not $record.error) { exit 0 }
exit 1
