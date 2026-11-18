#Requires -Version 7.2
<#
.SYNOPSIS
  Restart the owner review server after a publish that changed catalog.json, then prove no saved answer moved.

.DESCRIPTION
  Stops ONLY the identified review server: its PID, creation time (within 1 ms) and command line (server.py, ending
  "--port <Port>") must equal TestOutput/owner-review-server/current.json, which this script rewrites after every
  restart (seed it once with -SeedFrom <an earlier restart-result.json>). It stops the server only when:
    - the stage's receipt says it was applied and needs a restart;
    - catalog.json on disk differs from the catalog the running server read at start (so every save already gets 409
      and no answer can land on the old catalog);
    - the feedback log ends with a line feed and its size stayed the same for 2 seconds (no save in flight);
    - the feedback log exists and starts with the committed backup (docs/review-source/log-backup/feedback.jsonl).
  It then starts the same command, waits up to 30 s for /api/session, and probes: served catalog.json, board.json and
  index.html equal the stage's outputs, and GET /api/feedback equals the expectation recomputed from the live log at
  probe time (build_board.py expected), with every answer the stage expected to be current still current. On a failed
  probe it reports (exit 1) and leaves the new server running. -CheckOnly checks the receipt's fields and the
  server's identity and stops nothing. Between a publish that changed catalog.json and this restart, the old server
  answers 409 to every request, page loads included, so run it right after the publish.
  -StartFresh is for when no review server runs: it refuses if anything listens on the port or any process runs
  server.py with this port, stops nothing, starts the server, records its identity and probes it the same way.

.EXAMPLE
  pwsh -NoProfile -File tools/owner_review/restart.ps1 -Stage TestOutput/review-update-13/stage -CheckOnly
  pwsh -NoProfile -File tools/owner_review/restart.ps1 -Stage TestOutput/review-update-13/stage
  pwsh -NoProfile -File tools/owner_review/restart.ps1 -Stage TestOutput/review-single-source-20261022 -StartFresh
#>
[CmdletBinding()]
param(
  [Parameter(Mandatory = $true)][string]$Stage,
  [switch]$CheckOnly,
  [switch]$StartFresh,
  [string]$SeedFrom = '',
  [int]$Port = 8765,
  [string]$Python = 'C:/Python315/python.exe'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..')).Replace('\', '/').TrimEnd('/')
$serverPath = "$root/tools/owner_review/server.py"
$identityPath = Join-Path $root 'TestOutput/owner-review-server/current.json'
$stageRoot = [IO.Path]::GetFullPath($Stage)
$receiptPath = Join-Path $stageRoot 'receipt.json'
$logPath = Join-Path $root 'TestOutput/owner-review-feedback/feedback.jsonl'
$backupPath = Join-Path $root 'docs/review-source/log-backup/feedback.jsonl'
$outDir = Join-Path $stageRoot 'restart'

function Get-Sha256Hex([byte[]]$Bytes) { [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($Bytes)).ToLowerInvariant() }
function Get-FileSha([string]$Path) { Get-Sha256Hex ([IO.File]::ReadAllBytes($Path)) }
# The running server keeps the feedback log open for appending, so it is read with read-write sharing, as Python reads
# it ([IO.File]::ReadAllBytes asks for read-only sharing and fails while the server holds the file).
function Read-SharedBytes([string]$Path) {
  $stream = [IO.FileStream]::new($Path, [IO.FileMode]::Open, [IO.FileAccess]::Read, ([IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete))
  try {
    $memory = [IO.MemoryStream]::new()
    $stream.CopyTo($memory)
    return , $memory.ToArray()
  } finally { $stream.Dispose() }
}

# The identity is read with System.Text.Json: ConvertFrom-Json turns an ISO time into a local DateTime and loses its
# sub-second digits, so "startUtc" would no longer match the process within 1 ms.
function Read-Identity([string]$Path) {
  $document = [System.Text.Json.JsonDocument]::Parse([IO.File]::ReadAllText($Path))
  try {
    $rootElement = $document.RootElement
    return [pscustomobject]@{
      processId = $rootElement.GetProperty('processId').GetInt32()
      startUtc = $rootElement.GetProperty('startUtc').GetString()
      port = $rootElement.GetProperty('port').GetInt32()
      path = $rootElement.GetProperty('path').GetString()
    }
  } finally { $document.Dispose() }
}

function Get-Identity {
  if (-not (Test-Path -LiteralPath $identityPath)) {
    if ([string]::IsNullOrWhiteSpace($SeedFrom)) { throw "No server identity at ${identityPath}; pass -SeedFrom <restart-result.json> once." }
    $seed = Read-Identity $SeedFrom
    $value = [ordered]@{ processId = $seed.processId; startUtc = $seed.startUtc; port = $seed.port; path = $seed.path; seededFrom = $SeedFrom }
    [void][IO.Directory]::CreateDirectory((Split-Path -Parent $identityPath))
    [IO.File]::WriteAllText($identityPath, ($value | ConvertTo-Json) + "`n", [Text.UTF8Encoding]::new($false))
  }
  return Read-Identity $identityPath
}

function Get-Server($Identity) {
  $process = Get-CimInstance Win32_Process -Filter "ProcessId = $($Identity.processId)"
  if ($null -eq $process) { throw "The recorded review server (PID $($Identity.processId)) is not running; inspect before restarting." }
  $command = $process.CommandLine.Replace('\', '/')
  if (-not $command.Contains($serverPath) -or -not $command.TrimEnd().EndsWith("--port $Port")) { throw "PID $($Identity.processId) is not the review server: $command" }
  $expected = [DateTimeOffset]::Parse([string]$Identity.startUtc).UtcDateTime
  if ([Math]::Abs(($process.CreationDate.ToUniversalTime() - $expected).TotalMilliseconds) -gt 1) { throw 'The process start time differs from the recorded identity.' }
  return Get-Process -Id $Identity.processId
}

$receipt = Get-Content -LiteralPath $receiptPath -Raw | ConvertFrom-Json
# Every receipt field this script reads, checked before anything is seeded or stopped, in both modes: under
# Set-StrictMode a missing property throws, and a throw after the publish would leave the old server answering 409 to
# every request. The generator's stage receipt and the single-source package's apply receipt both carry them
# (tools/owner_review/test_build_board.py, RestartReceiptTests, reads this list).
$RESTART_RECEIPT_FIELDS = @('applied', 'restartRequired', 'outputs', 'expectedFeedback.current', 'catalog.before')
foreach ($field in $RESTART_RECEIPT_FIELDS) {
  $value = $receipt
  foreach ($name in $field.Split('.')) {
    $property = if ($null -ne $value) { $value.PSObject.Properties[$name] } else { $null }
    if ($null -eq $property) { throw "The receipt $receiptPath has no '$field': stage again with this build_board.py. Nothing was stopped." }
    $value = $property.Value
  }
}
# No server may run when one is started fresh: nothing listens on the port, and no process runs server.py with it.
function Assert-NoServer {
  $listening = @(Get-NetTCPConnection -LocalPort $Port -State Listen -ErrorAction SilentlyContinue)
  if ($listening.Count -gt 0) { throw "Port $Port is in use (PID $(@($listening.OwningProcess) -join ', ')): -StartFresh starts a server only when none runs. Nothing was started." }
  $running = @(Get-CimInstance Win32_Process | Where-Object { $_.CommandLine -and $_.CommandLine.Replace('\', '/').Contains($serverPath) -and $_.CommandLine.TrimEnd().EndsWith("--port $Port") })
  if ($running.Count -gt 0) { throw "A review server process runs already (PID $(@($running.ProcessId) -join ', ')): restart it without -StartFresh. Nothing was started." }
}
$identity = $null
$server = $null
if ($StartFresh) { Assert-NoServer } else {
  $identity = Get-Identity
  $server = Get-Server $identity
}
if ($CheckOnly) {
  if ($StartFresh) { Write-Output "check passed: no review server runs on port $Port; -StartFresh will start one; restartRequired=$($receipt.restartRequired)" }
  else { Write-Output "check passed: PID $($identity.processId) is the review server (started $($identity.startUtc)); restartRequired=$($receipt.restartRequired)" }
  exit 0
}
if ($receipt.applied -ne $true) { throw 'The stage is not applied yet: publish (or apply.py) first.' }
if ($receipt.restartRequired -ne $true) { Write-Output 'No restart needed: catalog.json did not change.'; exit 0 }
$catalogNow = Get-FileSha (Join-Path $root 'docs/review/catalog.json')
if ($catalogNow -eq [string]$receipt.catalog.before) { throw 'catalog.json still equals the running server''s catalog: nothing to restart for.' }
if (-not (Test-Path -LiteralPath $logPath)) { throw 'The feedback log is missing: restore it from the committed backup (server stopped, owner consent) before starting.' }
$log = Read-SharedBytes $logPath
$backup = [IO.File]::ReadAllBytes($backupPath)
$prefixOk = $true
if ($backup.Length -gt 0) {
  if ($log.Length -lt $backup.Length) { $prefixOk = $false }
  else { $prefixOk = [Linq.Enumerable]::SequenceEqual([byte[]]$log[0..($backup.Length - 1)], [byte[]]$backup) }
}
if (-not $prefixOk) { throw 'The feedback log does not start with the committed backup; inspect it before starting.' }
$size = $log.Length
Start-Sleep -Seconds 2
$after = Read-SharedBytes $logPath
if ($after.Length -ne $size) { throw 'The feedback log is growing: a save is in flight. Run again in a minute.' }
if ($size -gt 0 -and $after[$size - 1] -ne 10) { throw 'The feedback log does not end with a line feed.' }

[void][IO.Directory]::CreateDirectory($outDir)
$stdout = Join-Path $outDir 'server.stdout.log'
$stderr = Join-Path $outDir 'server.stderr.log'
$resultPath = Join-Path $outDir 'restart-result.json'
if ((Test-Path -LiteralPath $resultPath)) { throw "Restart output already exists at $outDir." }
if ($StartFresh) { Assert-NoServer } else {
  Stop-Process -InputObject $server
  if (-not $server.WaitForExit(5000)) { throw 'The review server did not exit.' }
}
$new = Start-Process -FilePath $Python -ArgumentList @('-I', '-B', $serverPath, '--port', [string]$Port) -WorkingDirectory $root -WindowStyle Hidden -RedirectStandardOutput $stdout -RedirectStandardError $stderr -PassThru
$null = $new.Handle
$replacedId = if ($null -ne $identity) { $identity.processId } else { $null }
$replacedStart = if ($null -ne $identity) { $identity.startUtc } else { $null }
$record = [ordered]@{ processId = $new.Id; path = $serverPath; port = $Port; replacedProcessId = $replacedId; replacedStart = $replacedStart; startedFresh = [bool]$StartFresh }
function Save-Record { $record | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $resultPath -Encoding utf8 }
$answered = $false
$deadline = (Get-Date).AddSeconds(30)
while ((Get-Date) -lt $deadline) {
  if ($new.HasExited) { break }
  try { if ((Invoke-WebRequest -Uri "http://127.0.0.1:$Port/api/session" -UseBasicParsing -TimeoutSec 5).StatusCode -eq 200) { $answered = $true; break } } catch { }
  Start-Sleep -Milliseconds 500
}
$new.Refresh()
$record['startUtc'] = $new.StartTime.ToUniversalTime().ToString('o')
$record['answered'] = $answered
if (-not $answered) {
  $record['exited'] = $new.HasExited
  try { $record['stderr'] = Get-Content -LiteralPath $stderr -Raw } catch { }
  $record['probeOk'] = $false
  Save-Record
  exit 1
}
# The new server is the identity from now on, whatever the probe says. The state folder may be gone (TestOutput is
# cleaned by hand), so create it first.
[void][IO.Directory]::CreateDirectory((Split-Path -Parent $identityPath))
[IO.File]::WriteAllText($identityPath, ([ordered]@{ processId = $new.Id; startUtc = $record['startUtc']; port = $Port; path = $serverPath } | ConvertTo-Json) + "`n", [Text.UTF8Encoding]::new($false))
$probe = [ordered]@{}
$ok = $true
foreach ($rel in @('docs/review/catalog.json', 'docs/review/board.json', 'docs/review/index.html')) {
  $expected = $receipt.outputs.PSObject.Properties[$rel]
  if ($null -eq $expected) { continue }
  $path = '/' + $rel.Substring('docs/review/'.Length)
  try {
    $response = Invoke-WebRequest -Uri "http://127.0.0.1:$Port$path" -UseBasicParsing -TimeoutSec 10
    $served = Get-Sha256Hex $response.RawContentStream.ToArray()
    $probe[$path] = $served
    if ($served -ne [string]$expected.Value) { $probe[$path] += " (staged $($expected.Value): MISMATCH)"; $ok = $false }
  } catch { $probe[$path] = "FAILED $($_.Exception.Message)"; $ok = $false }
}
try {
  $feedback = (Invoke-WebRequest -Uri "http://127.0.0.1:$Port/api/feedback" -UseBasicParsing -TimeoutSec 10).Content | ConvertFrom-Json
  # ForEach-Object, not .Name: under strict mode .Name on an empty object's property list throws (0 earlier answers).
  $current = @($feedback.items.PSObject.Properties | ForEach-Object { $_.Name } | Sort-Object)
  $earlierNow = @($feedback.earlierItems.PSObject.Properties | ForEach-Object { $_.Name } | Sort-Object)
  $expectation = & $Python -I -B "$root/tools/owner_review/build_board.py" --root $root expected | ConvertFrom-Json
  $probe['current'] = $current.Count
  $probe['earlier'] = $earlierNow.Count
  if ((@($expectation.current) -join ',') -ne ($current -join ',') -or (@($expectation.earlier) -join ',') -ne ($earlierNow -join ',')) { $probe['feedback'] = 'differs from the live log replayed under the new catalog'; $ok = $false }
  $missing = @($receipt.expectedFeedback.current | Where-Object { $_ -notin $current })
  if ($missing.Count -gt 0) { $probe['missingCurrent'] = $missing; $ok = $false }
} catch { $probe['/api/feedback'] = "FAILED $($_.Exception.Message)"; $ok = $false }
$record['probe'] = $probe
$record['probeOk'] = $ok
Save-Record
if (-not $ok) { Write-Output "Probe failed: see $resultPath (the new server keeps running)."; exit 1 }
Write-Output "Restarted: PID $($new.Id); $($probe['current']) current answers, $($probe['earlier']) earlier."
exit 0
