#Requires -Version 7
<#
.SYNOPSIS
    Produces the gate-1c artifacts (GLB, Blender package, exact dump, glb fidelity report, mesh info) for every row of the
    cut-1c cover manifest and for the synthetic Y-down basis record, one BMT process at a time at BelowNormal priority.

.DESCRIPTION
    1. gate1c_resolve.py resolves each manifest row to the container the exe will read, SHA-256 checked, in the order
       Cut1cFixtureResolver.cs uses (the primary source, then every alsoIn), addressing archive entries by DIRECTORY
       INDEX; it names the entry the exe's archive listing gives (a repeated ARCH3D id's k-th later record as <id>~<k>,
       plan D6; a ROB segment as NAME.3D) and writes each verified payload under <OutRoot>/payloads for the oracles. A
       row whose entry name is shadowed by an earlier namesake in its container (path lookup is last-wins) is not
       produced: the exe would read the other copy.
    2. gate1c_synthetic.py writes the basis hop's Y-down record to <OutRoot>/basis/BASISY.3D (skip with -NoBasis).
    3. For each resolved model row (roles design, proposed, alternate, edge-control) and the basis record the exe runs, in
       this order and one at a time:
           mesh convert  <input> <out>/model.glb    --format glb --overwrite [--entry] [--game]
           mesh package  <input> <out>/package.zip --source-snapshot <out>/package-source.json --overwrite [--entry] [--game]
           mesh dump     <input> --native --output <out>/dump.json --overwrite [--entry] [--game]
           mesh fidelity <input> --format glb --json  (stdout -> <out>/fidelity.json) [--entry] [--game]
           mesh info     <input> --json               (stdout -> <out>/info.json)     [--entry] [--game]
       A decline control row runs only mesh info (stdout -> info.json); the exe must decline it.
       --game is NOT passed for cover rows unless -PassGame: the gate exercises the reader's own identity chain (the
       container facts for an archive entry, the shell's install walk-up for a loose file). The basis record, which sits
       in no install, always takes --game daggerfall. Nothing overrides the exe's own memory gate: no memory or gate
       option is ever passed, and a gate refusal is recorded as that command's exit code. Before each command the script
       WAITS (up to MemoryWaitSeconds) for MinFreeGB of commit headroom, so a production beside a memory-hungry
       neighbor stalls instead of launching into a refusal; a refusal that happens anyway ("Memory admission timed out",
       "Memory policy stopped") is recorded under memoryRefused and is NEVER a partial reason: the sample stays
       incomplete and run_gate1c.py fails the gate on it (gate 1a's rule, unchanged).
    4. Every exit code, log, timing and produced path is written to <OutRoot>/artifacts.json (schema gate1c-artifacts/1,
       a superset of gate1a-artifacts/1, so run_gate1b.py can read it for the .3DC clips too). A failed command leaves
       that artifact null; the run continues.

.PARAMETER Exe
    The BethesdaMultitool.exe to run (built by the owner; this script never builds).
.PARAMETER Manifest
    The cut-1c cover manifest (default: the repository's checked-in one, located relative to this script).
.PARAMETER SampleRoot
    The Sample directory the manifest's Sample/... sources resolve under (default: BETHESDA_TEST_DATA_ROOT or
    C:\dev\Multitool\BethesdaMultitool\Sample).
.PARAMETER SteamLibrary
    Extra Steam 'common' folders for <SteamLibrary>/... candidates (every drive's usual library is probed anyway).
.PARAMETER OutRoot
    Where artifacts go (default: <repo>/TestOutput/gate1c-<yyyyMMdd-HHmm>).
.PARAMETER Roles
    Manifest roles to produce (default: every role; decline controls run mesh info only).
.PARAMETER Limit
    Produce only the first N resolved rows (0 = all). The basis record is extra.
.PARAMETER Filter
    Only rows whose manifest entry contains this substring (case-insensitive).
.PARAMETER PassGame
    Pass --game <manifest game> on every cover row (default off: the identity chain decides).
.PARAMETER NoBasis
    Do not produce the synthetic basis record.
.PARAMETER TimeoutSeconds
    Per-command timeout; a timed-out process is killed and recorded as exit code -1.
.PARAMETER MinFreeGB
    Commit headroom each command waits for before it is launched (default 5), with a physical floor of
    min(1, MinFreeGB) GiB: the capacity the exe's own admission measures on Windows (current commit headroom plus
    a 1 GiB resident floor, Shared 5e4a9b5b). 0 disables the wait. The exe's own gate stays the authority and is
    never bypassed; this only avoids launching into a refusal.
.PARAMETER MemoryWaitSeconds
    Longest wait for MinFreeGB before a command is launched anyway and left to the exe's gate (default 1800).
.PARAMETER RunOracles
    After production, run run_gate1c.py over artifacts.json into <OutRoot>/receipt.
.PARAMETER Python
    The Python 3 interpreter (default: python).

.EXAMPLE
    pwsh -NoProfile -File tools/scripts/gate1c/produce_gate1c.ps1 -Exe src\BethesdaMultitool\bin\development\Release\net10.0\BethesdaMultitool.exe -RunOracles
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [string]$Manifest,
    [string]$SampleRoot,
    [string[]]$SteamLibrary = @(),
    [string]$OutRoot,
    [string[]]$Roles = @('design', 'proposed', 'alternate', 'edge-control', 'declined-control'),
    [int]$Limit = 0,
    [string]$Filter,
    [switch]$PassGame,
    [switch]$NoBasis,
    [int]$TimeoutSeconds = 1800,
    [double]$MinFreeGB = 5,
    [int]$MemoryWaitSeconds = 1800,
    [switch]$RunOracles,
    [string]$Python = 'python'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Get-FreeGB {
    <# Current capacity in GiB as the exe's Windows admission measures it: commit headroom (CommitLimit minus
       CommitTotal) and available physical memory. #>
    $os = Get-CimInstance Win32_OperatingSystem -Property FreePhysicalMemory, FreeVirtualMemory
    [pscustomobject]@{ Headroom = [double]$os.FreeVirtualMemory / 1MB; Physical = [double]$os.FreePhysicalMemory / 1MB }
}

function Wait-ForMemory {
    <# Waits until commit headroom reaches $MinFreeGB and available physical memory reaches min(1, $MinFreeGB) GiB,
       polling every 15 s for at most $MemoryWaitSeconds, and returns the seconds waited. The exe's own admission gate
       is untouched: this only avoids launching a command into the refusal that gate would record (exit 1 after its
       60 s admission timeout). #>
    param([string]$Label)
    $floor = [Math]::Min(1, $MinFreeGB)
    $waited = 0
    $free = Get-FreeGB
    while (($free.Headroom -lt $MinFreeGB -or $free.Physical -lt $floor) -and $waited -lt $MemoryWaitSeconds) {
        if ($waited -eq 0) { Write-Host ("    {0}: waiting for memory ({1:N2} GB commit headroom, {2:N2} GB physical; want {3} and {4})" -f $Label, $free.Headroom, $free.Physical, $MinFreeGB, $floor) }
        Start-Sleep -Seconds 15
        $waited += 15
        $free = Get-FreeGB
    }
    if ($waited -gt 0) { Write-Host ("    {0}: waited {1} s, {2:N2} GB commit headroom, {3:N2} GB physical" -f $Label, $waited, $free.Headroom, $free.Physical) }
    return $waited
}

$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$repoRoot = (Resolve-Path (Join-Path $scriptDir '..\..\..')).Path
if (-not $Manifest) { $Manifest = Join-Path $repoRoot 'tests\BethesdaMultitool.Tests\Core\Modeling\Samples\cut1c-cover-manifest.json' }
if (-not $SampleRoot) {
    $SampleRoot = if ($env:BETHESDA_TEST_DATA_ROOT) { $env:BETHESDA_TEST_DATA_ROOT } else { 'C:\dev\Multitool\BethesdaMultitool\Sample' }
}
if (-not $OutRoot) { $OutRoot = Join-Path $repoRoot ('TestOutput\gate1c-' + (Get-Date -Format 'yyyyMMdd-HHmm')) }
if (-not (Test-Path -LiteralPath $Exe -PathType Leaf)) { throw "The exe was not found: $Exe" }
if (-not (Test-Path -LiteralPath $Manifest -PathType Leaf)) { throw "The manifest was not found: $Manifest" }
if (-not (Test-Path -LiteralPath $SampleRoot -PathType Container)) { throw "The sample root was not found: $SampleRoot" }
$Exe = (Resolve-Path -LiteralPath $Exe).Path
New-Item -ItemType Directory -Force -Path $OutRoot | Out-Null
$OutRoot = (Resolve-Path -LiteralPath $OutRoot).Path

function Invoke-Logged {
    <# Runs one process at BelowNormal priority with stdout/stderr captured to files; returns exit code, or -1 on timeout.
       When -Timing (a hashtable) is passed it receives elapsedSeconds and peakWorkingSetBytes: the OS peak working set of
       the process, sampled once per second while it runs (a process that has exited no longer reports it), so the value
       is the peak up to the last sample before exit; peakSampleCount says how many samples were taken. #>
    param([string]$FilePath, [string[]]$Arguments, [string]$StdOut, [string]$StdErr, [int]$Timeout, [hashtable]$Timing)
    $info = [System.Diagnostics.ProcessStartInfo]::new()
    $info.FileName = $FilePath
    foreach ($argument in $Arguments) { $info.ArgumentList.Add($argument) }
    $info.UseShellExecute = $false
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    $info.CreateNoWindow = $true
    $process = [System.Diagnostics.Process]::new()
    $process.StartInfo = $info
    $outWriter = [System.IO.StreamWriter]::new($StdOut, $false, [System.Text.UTF8Encoding]::new($false))
    $errWriter = [System.IO.StreamWriter]::new($StdErr, $false, [System.Text.UTF8Encoding]::new($false))
    $stopwatch = [System.Diagnostics.Stopwatch]::StartNew()
    $peak = 0L
    $samples = 0
    try {
        $null = $process.Start()
        try { $process.PriorityClass = [System.Diagnostics.ProcessPriorityClass]::BelowNormal } catch { Write-Warning "priority not set: $_" }
        $outTask = $process.StandardOutput.BaseStream.CopyToAsync($outWriter.BaseStream)
        $errTask = $process.StandardError.BaseStream.CopyToAsync($errWriter.BaseStream)
        $deadline = [DateTime]::UtcNow.AddSeconds($Timeout)
        $exited = $false
        while (-not $exited) {
            $exited = $process.WaitForExit(1000)
            try { $process.Refresh(); $value = $process.PeakWorkingSet64; if ($value -gt $peak) { $peak = $value }; $samples++ } catch { }
            if (-not $exited -and [DateTime]::UtcNow -gt $deadline) { break }
        }
        if (-not $exited) {
            try { $process.Kill($true) } catch { }
            $process.WaitForExit()
            [void]$outTask.Wait(5000); [void]$errTask.Wait(5000)
            return -1
        }
        $outTask.Wait(); $errTask.Wait()
        $process.WaitForExit()
        return $process.ExitCode
    } finally {
        $stopwatch.Stop()
        if ($null -ne $Timing) {
            $Timing['elapsedSeconds'] = [Math]::Round($stopwatch.Elapsed.TotalSeconds, 3)
            $Timing['peakWorkingSetBytes'] = $peak
            $Timing['peakSampleCount'] = $samples
        }
        $outWriter.Dispose(); $errWriter.Dispose(); $process.Dispose()
    }
}

# Step 1: resolution (Python, SHA-256 checked), payloads written for the oracles.
$resolvedPath = Join-Path $OutRoot 'resolved.json'
$payloadDir = Join-Path $OutRoot 'payloads'
$resolveArgs = @((Join-Path $scriptDir 'gate1c_resolve.py'), '--manifest', $Manifest, '--sample-root', $SampleRoot, '--out', $resolvedPath,
    '--roles', ($Roles -join ','), '--payload-dir', $payloadDir)
foreach ($library in $SteamLibrary) { $resolveArgs += @('--steam-library', $library) }
if ($Limit -gt 0) { $resolveArgs += @('--limit', "$Limit") }
if ($Filter) { $resolveArgs += @('--filter', $Filter) }
$resolveExit = Invoke-Logged -FilePath $Python -Arguments $resolveArgs -StdOut (Join-Path $OutRoot 'resolve.log') -StdErr (Join-Path $OutRoot 'resolve.err') -Timeout 3600
if (-not (Test-Path -LiteralPath $resolvedPath)) { throw "resolution produced no output (exit $resolveExit); see $OutRoot\resolve.err" }
$resolved = Get-Content -LiteralPath $resolvedPath -Raw | ConvertFrom-Json -AsHashtable
Write-Host ("resolved {0}, unresolved {1}" -f $resolved.counts.resolved, $resolved.counts.unresolved)

# Step 2: the basis record.
$work = [System.Collections.Generic.List[hashtable]]::new()
foreach ($sample in $resolved.samples) { $work.Add($sample) }
if (-not $NoBasis) {
    $basisDir = Join-Path $OutRoot 'basis'
    New-Item -ItemType Directory -Force -Path $basisDir | Out-Null
    $basisPath = Join-Path $basisDir 'BASISY.3D'
    $basisExit = Invoke-Logged -FilePath $Python -Arguments @((Join-Path $scriptDir 'gate1c_synthetic.py'), 'basis-record', $basisPath) -StdOut (Join-Path $basisDir 'record.log') -StdErr (Join-Path $basisDir 'record.err') -Timeout 600
    if ($basisExit -ne 0 -or -not (Test-Path -LiteralPath $basisPath -PathType Leaf)) { throw "the basis record was not written (exit $basisExit); see $basisDir\record.err" }
    $basisSha = (Get-FileHash -LiteralPath $basisPath -Algorithm SHA256).Hash.ToLowerInvariant()
    $work.Add(@{
        id = 'synthetic basis (Y-down pyramid)'; name = 'synthetic basis (Y-down pyramid)'; key = 'synthetic'; role = 'basis'; game = 'Daggerfall'
        population = 'synthetic'; entry = 'BASISY.3D'; index = $null; tag = 'v2.7'; sha256 = $basisSha; size = (Get-Item -LiteralPath $basisPath).Length
        storedSha256 = $null; segmentType = $null; controls = @(); declined = $null; producible = $true; forceGame = 'daggerfall'
        resolution = @{ status = 'resolved'; step = 'synthetic'; label = $basisPath; container = $basisPath; containerKind = 'loose'; entry = 'BASISY.3D'
            index = $null; exeEntry = $null; exeEntryShadowed = $false; storedSize = $null; storedSha256 = $null; segmentType = $null
            payloadSize = (Get-Item -LiteralPath $basisPath).Length; payloadSha256 = $basisSha; planeHeader = 8; legacyObjectId = 0; robStem = $null
            dataRoots = @($basisDir); tried = @(); payload = $basisPath }
    })
}

# Step 3: production, one process at a time.
$samples = [System.Collections.Generic.List[hashtable]]::new()
$index = 0
foreach ($sample in $work) {
    $index++
    $resolution = $sample.resolution
    $safe = ($sample.name -replace '[^A-Za-z0-9._-]', '_')
    $dir = Join-Path $OutRoot ('samples\{0:d4}_{1}' -f $index, $safe)
    New-Item -ItemType Directory -Force -Path $dir | Out-Null
    $record = @{
        id = $sample.id; name = $sample.name; key = $sample.key; role = $sample.role; game = $sample.game; population = $sample.population
        entry = $sample.entry; index = $sample.index; tag = $sample.tag; sha256 = $sample.sha256; size = $sample.size
        storedSha256 = $sample.storedSha256; segmentType = $sample.segmentType; controls = $sample.controls; declined = $sample.declined
        directory = $dir; glb = $null; package = $null; sourceSnapshot = $null; dump = $null; fidelity = $null; info = $null; payload = $null
        sourceSnapshotPair = @{ status = 'not-produced'; command = 'package'; purpose = 'Conversion'; nativeDetail = 'Metadata'; incompleteAfterPublication = $false; hardFailure = $false }
        exitCodes = @{}; logs = @{}; timing = @{}
    }
    if ($resolution.status -ne 'resolved') {
        $record.exitCodes = @{ resolve = 'unresolved' }
        $record.tried = $resolution.tried
        $samples.Add($record)
        Write-Host ("[{0}/{1}] {2}: unresolved" -f $index, $work.Count, $sample.name)
        continue
    }
    foreach ($field in 'containerKind', 'exeEntry', 'planeHeader', 'legacyObjectId', 'robStem', 'dataRoots', 'payload') { $record[$field] = $resolution[$field] }
    $record.source = $resolution.container
    $record.sourceStep = $resolution.step
    $record.sourceLabel = $resolution.label
    if ($resolution.exeEntryShadowed) {
        $record.exitCodes = @{ resolve = 'shadowed' }
        $samples.Add($record)
        Write-Host ("[{0}/{1}] {2}: the entry name {3} is shadowed by an earlier namesake; not produced" -f $index, $work.Count, $sample.name, $resolution.exeEntry)
        continue
    }
    $modelInput = $resolution.container
    $common = @()
    if ($resolution.exeEntry) { $common += @('--entry', $resolution.exeEntry) }
    if ($sample.ContainsKey('forceGame') -and $sample.forceGame) { $common += @('--game', $sample.forceGame) }
    elseif ($PassGame) { $common += @('--game', $sample.game.ToLowerInvariant()) }
    $commands = if ($sample.role -eq 'declined-control') {
        @(@{ name = 'info'; args = @('mesh', 'info', $modelInput, '--json') + $common; artifact = 'info'; path = (Join-Path $dir 'info.json'); stdoutIsArtifact = $true })
    } else {
        @(
            @{ name = 'convert';  args = @('mesh', 'convert', $modelInput, (Join-Path $dir 'model.glb'), '--format', 'glb', '--overwrite') + $common; artifact = 'glb';      path = (Join-Path $dir 'model.glb') },
            @{ name = 'package';  args = @('mesh', 'package', $modelInput, (Join-Path $dir 'package.zip'), '--source-snapshot', (Join-Path $dir 'package-source.json'), '--overwrite') + $common; artifact = 'package'; path = (Join-Path $dir 'package.zip'); sourceSnapshot = (Join-Path $dir 'package-source.json') },
            @{ name = 'dump';     args = @('mesh', 'dump', $modelInput, '--native', '--output', (Join-Path $dir 'dump.json'), '--overwrite') + $common; artifact = 'dump';  path = (Join-Path $dir 'dump.json') },
            @{ name = 'fidelity'; args = @('mesh', 'fidelity', $modelInput, '--format', 'glb', '--json') + $common;                                 artifact = 'fidelity'; path = (Join-Path $dir 'fidelity.json'); stdoutIsArtifact = $true },
            @{ name = 'info';     args = @('mesh', 'info', $modelInput, '--json') + $common;                                                        artifact = 'info';     path = (Join-Path $dir 'info.json');     stdoutIsArtifact = $true }
        )
    }
    Write-Host ("[{0}/{1}] {2} ({3}, {4}{5})" -f $index, $work.Count, $sample.name, $resolution.step, $sample.game, $(if ($resolution.exeEntry) { ', entry ' + $resolution.exeEntry } else { '' }))
    foreach ($command in $commands) {
        $stdout = if ($command.ContainsKey('stdoutIsArtifact')) { $command.path } else { Join-Path $dir ($command.name + '.log') }
        $stderr = Join-Path $dir ($command.name + '.err')
        $record.logs[$command.name] = @{ stdout = $stdout; stderr = $stderr; arguments = $command.args }
        $timing = @{}
        $timing.memoryWaitSeconds = Wait-ForMemory -Label $command.name
        try {
            $exit = Invoke-Logged -FilePath $Exe -Arguments $command.args -StdOut $stdout -StdErr $stderr -Timeout $TimeoutSeconds -Timing $timing
        } catch {
            $exit = -2
            Add-Content -LiteralPath $stderr -Value ("launcher failure: " + $_.Exception.Message)
        }
        $record.exitCodes[$command.name] = $exit
        $record.timing[$command.name] = $timing
        # mesh convert treats its output argument as a directory when the input is an archive entry and writes
        # <output>/<archive name>/<entry path>.glb under it; a loose file lands at the path itself. Record the GLB found.
        if ($command.name -eq 'convert' -and (Test-Path -LiteralPath $command.path -PathType Container)) {
            $found = @(Get-ChildItem -LiteralPath $command.path -Recurse -File -Filter '*.glb' | Select-Object -First 1)
            if ($found.Count -eq 1) { $command.path = $found[0].FullName }
        }
        $produced = (Test-Path -LiteralPath $command.path -PathType Leaf) -and ((Get-Item -LiteralPath $command.path).Length -gt 0)
        if ($command.name -eq 'package') {
            $snapshotProduced = (Test-Path -LiteralPath $command.sourceSnapshot -PathType Leaf) -and ((Get-Item -LiteralPath $command.sourceSnapshot).Length -gt 0)
            $record.sourceSnapshotPair.status = 'incomplete'
            $record.sourceSnapshotPair.packageFilePresent = $produced
            $record.sourceSnapshotPair.snapshotFilePresent = $snapshotProduced
            $pairError = if (Test-Path -LiteralPath $stderr) { Get-Content -LiteralPath $stderr -Raw } else { '' }
            $record.sourceSnapshotPair.incompleteAfterPublication = [bool]($pairError -match 'Source snapshot pair incomplete after package publication')
            $record.sourceSnapshotPair.hardFailure = $record.sourceSnapshotPair.incompleteAfterPublication -or
                [bool]($pairError -match 'Source snapshot pair incomplete: (staging, packaging or source retirement failed|generated output and owned-stage cleanup failed)')
            if ($exit -eq 0 -and $produced -and $snapshotProduced) {
                $record.sourceSnapshot = $command.sourceSnapshot
                $record.sourceSnapshotPair.status = 'complete'
            } else {
                $produced = $false
            }
        }
        # A decline row's info JSON is its artifact whatever the exit code (the exe exits nonzero on a decline).
        if ($produced -and ($exit -eq 0 -or $sample.role -eq 'declined-control')) { $record[$command.artifact] = $command.path }
        $peakMiB = if ($timing.ContainsKey('peakWorkingSetBytes')) { [Math]::Round($timing.peakWorkingSetBytes / 1MB) } else { '?' }
        Write-Host ("    {0}: exit {1}{2} ({3} s, peak {4} MiB)" -f $command.name, $exit, $(if ($exit -eq -1) { ' (timeout)' } elseif (-not $produced -and $exit -eq 0) { ' (no output file)' } else { '' }), $timing.elapsedSeconds, $peakMiB)
    }
    # gate 1a's rule: a producing command that exits nonzero because the writer refused the item (Unsupported:), skipped
    # it (Skipped:, no drawable geometry), reported a "failure" in its fidelity JSON or declined the input is a decision,
    # not a failure: the sample is declared partial so run_gate1c.py reports its missing hop as not applicable. Any other
    # missing artifact stays a producing failure. A refusal by the exe's MEMORY gate is never a partial reason: it is
    # recorded under memoryRefused and the sample stays incomplete. A decline row is never partial: its decline is
    # judged by the decline hop.
    $reasons = @()
    $memoryRefused = @()
    foreach ($command in $commands) {
        if ($sample.role -eq 'declined-control') { break }
        if ($record.exitCodes[$command.name] -eq 0 -and $null -ne $record[$command.artifact]) { continue }
        $text = if (Test-Path -LiteralPath $record.logs[$command.name].stdout) { Get-Content -LiteralPath $record.logs[$command.name].stdout -Raw } else { '' }
        $text += if (Test-Path -LiteralPath $record.logs[$command.name].stderr) { Get-Content -LiteralPath $record.logs[$command.name].stderr -Raw } else { '' }
        if ($text -match '(?i)memory admission timed out|memory policy stopped|memory stopped: true') {
            $memoryRefused += $command.name
            continue
        }
        if ($command.name -eq 'package' -and $record.sourceSnapshotPair.hardFailure) { continue }
        $line = [regex]::Match($text, '(?m)^(Unsupported|Skipped|Declined|Not converted|reason|status):.*$|"failure":\s*"[^"]+"')
        if ($line.Success) { $reasons += ($command.name + ': ' + $line.Value.Trim()) }
        elseif ($text -match '(?i)declin|later-cut') { $reasons += ($command.name + ': declined') }
    }
    if ($reasons.Count -gt 0) {
        $record.partialReasons = $reasons
        # Classic partial is sample-wide. A different writer's refusal cannot excuse a failed package pair.
        $unclassifiedPairFailure = $record.sourceSnapshotPair.status -eq 'incomplete' -and
            @($reasons | Where-Object { $_ -like 'package: *' }).Count -eq 0 -and $memoryRefused -notcontains 'package'
        if (-not $unclassifiedPairFailure) { $record.partial = $true }
    }
    if ($memoryRefused.Count -gt 0) {
        $record.memoryRefused = $memoryRefused
        Write-Host ("    memory refused: {0} (incomplete, not partial)" -f ($memoryRefused -join ', '))
    }
    $samples.Add($record)
}

$manifestDocument = @{
    schema = 'gate1c-artifacts/1'
    produced = (Get-Date).ToUniversalTime().ToString('o')
    exe = @{ path = $Exe; sha256 = (Get-FileHash -LiteralPath $Exe -Algorithm SHA256).Hash.ToLowerInvariant(); size = (Get-Item -LiteralPath $Exe).Length }
    coverManifest = @{ path = $Manifest; sha256 = (Get-FileHash -LiteralPath $Manifest -Algorithm SHA256).Hash.ToLowerInvariant() }
    sampleRoot = $SampleRoot
    resolved = $resolvedPath
    passGame = [bool]$PassGame
    samples = $samples
}
$artifactsPath = Join-Path $OutRoot 'artifacts.json'
$manifestDocument | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $artifactsPath -Encoding utf8NoBOM
$models = @($samples | Where-Object { $_.role -ne 'declined-control' })
$complete = @($models | Where-Object { $_.glb -and $_.package -and $_.sourceSnapshot -and $_.dump -and $_.fidelity -and $_.info }).Count
$memoryRefusedSamples = @($samples | Where-Object { $_.ContainsKey('memoryRefused') }).Count
Write-Host ("artifacts manifest: {0} ({1} of {2} model samples complete; {3} decline rows; {4} with a memory-refused command)" -f $artifactsPath, $complete, $models.Count, ($samples.Count - $models.Count), $memoryRefusedSamples)

if ($RunOracles) {
    $receiptDir = Join-Path $OutRoot 'receipt'
    $oracleExit = Invoke-Logged -FilePath $Python -Arguments @((Join-Path $scriptDir 'run_gate1c.py'), $artifactsPath, '--out', $receiptDir) -StdOut (Join-Path $OutRoot 'oracles.log') -StdErr (Join-Path $OutRoot 'oracles.err') -Timeout 86400
    Write-Host ("oracles: exit {0}; receipt {1}" -f $oracleExit, (Join-Path $receiptDir 'receipt.md'))
    exit $oracleExit
}
exit 0
