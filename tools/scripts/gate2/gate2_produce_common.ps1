#Requires -Version 7
<#
.SYNOPSIS
    The gate-2 production functions both readers' drivers dot-source (shadowkey_produce_gate2.ps1,
    produce_gate2_mesh.ps1): gate 1a's production rules (tools/scripts/gate1a/produce_gate1a.ps1), restated here
    because that script runs on load and cannot be dot-sourced.

.DESCRIPTION
    Invoke-Gate2Production runs the BMT exe six times per resolved sample, in this order and one process at a time at
    BelowNormal priority:
        mesh convert  <input> <dir>/model.glb   --format glb --layers default --overwrite [--entry e] [--game g]
        mesh convert  <input> <dir>/all-layers.glb --format glb --layers all --overwrite [--entry e] [--game g]
        mesh package  <input> <dir>/package.zip --source-snapshot <dir>/package-source.json --overwrite [--entry e] [--game g]
        mesh dump     <input> --native --output <dir>/dump.json --overwrite [--entry e] [--game g]
        mesh fidelity <input> --format glb --layers default --json (stdout is <dir>/fidelity.json) [--entry e] [--game g]
        mesh fidelity <input> --format glb --layers all --json (stdout is <dir>/fidelity-all.json) [--entry e] [--game g]
    Before each command it WAITS (up to MemoryWaitSeconds) for MinFreeGB of commit headroom; no memory or gate option
    is ever passed, so the exe's own admission gate decides. A refusal by that gate ("Memory admission timed out",
    "Memory policy stopped") is recorded under memoryRefused and is NEVER a partial reason: the sample stays incomplete
    and the oracle runner fails the gate on it. A producing command that exits nonzero because the writer refused the item
    (Unsupported:), skipped it (Skipped:), reported a "failure" in its fidelity JSON or declined the input marks the sample
    partial with partialReasons, so the runner reads its missing hop as not applicable; any other missing artifact stays
    a producing failure. mesh convert treats its output as a directory for an archive entry and writes
    <output>/<archive name>/<entry path>.glb under it, so the produced *.glb is located rather than expected at the path.
    Every exit code, log, the per-command timing (elapsed seconds, the OS peak working set sampled once per second) and
    every produced path go into the sample record; Write-Gate2Artifacts writes the gate1a-artifacts/1 manifest
    (artifacts.json) both the gate-2 runner and gate 1b's run_gate1b.py read.
#>

Set-StrictMode -Version Latest

function Get-Gate2FreeGB {
    <# Current capacity in GiB as the exe's Windows admission measures it: commit headroom (CommitLimit minus
       CommitTotal) and available physical memory. #>
    $os = Get-CimInstance Win32_OperatingSystem -Property FreePhysicalMemory, FreeVirtualMemory
    [pscustomobject]@{ Headroom = [double]$os.FreeVirtualMemory / 1MB; Physical = [double]$os.FreePhysicalMemory / 1MB }
}

function Wait-Gate2Memory {
    <# Waits until commit headroom reaches $MinFreeGB and available physical memory reaches min(1, $MinFreeGB) GiB (the
       exe's own Windows admission measure), polling every 15 s for at most $MemoryWaitSeconds, and returns the seconds
       waited. The exe's own admission gate is untouched. #>
    param([string]$Label, [double]$MinFreeGB, [int]$MemoryWaitSeconds)
    $floor = [Math]::Min(1, $MinFreeGB)
    $waited = 0
    $free = Get-Gate2FreeGB
    while (($free.Headroom -lt $MinFreeGB -or $free.Physical -lt $floor) -and $waited -lt $MemoryWaitSeconds) {
        if ($waited -eq 0) { Write-Host ("    {0}: waiting for memory ({1:N2} GB commit headroom, {2:N2} GB physical; want {3} and {4})" -f $Label, $free.Headroom, $free.Physical, $MinFreeGB, $floor) }
        Start-Sleep -Seconds 15
        $waited += 15
        $free = Get-Gate2FreeGB
    }
    if ($waited -gt 0) { Write-Host ("    {0}: waited {1} s, {2:N2} GB commit headroom, {3:N2} GB physical" -f $Label, $waited, $free.Headroom, $free.Physical) }
    return $waited
}

function Invoke-Gate2Logged {
    <# Runs one process at BelowNormal priority with stdout/stderr captured to files; returns the exit code, or -1 on
       timeout. -Timing receives elapsedSeconds, peakWorkingSetBytes (the OS peak sampled once per second while the
       process runs) and peakSampleCount. #>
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

function Get-Gate2PartialRules {
    <# The partial and memory-refused classification of one produced sample (gate 1a's rules, unchanged): returns
       @{ reasons = @(...); memoryRefused = @(...) } over the commands whose artifact is missing. #>
    param([hashtable]$Record, [object[]]$Commands)
    $reasons = @()
    $memoryRefused = @()
    foreach ($command in $Commands) {
        if ($Record.exitCodes[$command.name] -eq 0 -and $null -ne $Record[$command.artifact]) { continue }
        $text = if (Test-Path -LiteralPath $Record.logs[$command.name].stdout) { Get-Content -LiteralPath $Record.logs[$command.name].stdout -Raw } else { '' }
        $text += if (Test-Path -LiteralPath $Record.logs[$command.name].stderr) { Get-Content -LiteralPath $Record.logs[$command.name].stderr -Raw } else { '' }
        if ($null -eq $text) { $text = '' }
        if ($text -match '(?i)memory admission timed out|memory policy stopped|memory stopped: true') {
            $memoryRefused += $command.name
            continue
        }
        if ($command.name -eq 'package' -and $Record.sourceSnapshotPair.hardFailure) { continue }
        $line = [regex]::Match($text, '(?m)^(Unsupported|Skipped|Declined|Not converted|reason|status):.*$|"failure":\s*"[^"]+"')
        if ($line.Success) { $reasons += ($command.name + ': ' + $line.Value.Trim()) }
        elseif ($text -match '(?i)declin|later-cut') { $reasons += ($command.name + ': declined') }
    }
    return @{ reasons = $reasons; memoryRefused = $memoryRefused }
}

function Invoke-Gate2Production {
    <# Produces every resolved sample (a hashtable from the resolver's samples list with its resolution) and returns the
       sample records. -EntryKey names the resolution member holding the exe's --entry (null for a loose input). #>
    param(
        [Parameter(Mandatory = $true)][string]$Exe,
        [Parameter(Mandatory = $true)][string]$OutRoot,
        [Parameter(Mandatory = $true)][object[]]$Samples,
        [string]$Reader,
        [string]$EntryKey,
        [string]$Game,
        [int]$TimeoutSeconds = 1800,
        [double]$MinFreeGB = 5,
        [int]$MemoryWaitSeconds = 1800
    )
    $records = [System.Collections.Generic.List[hashtable]]::new()
    $index = 0
    foreach ($sample in $Samples) {
        $index++
        $safe = ($sample.name -replace '[^A-Za-z0-9._-]', '_')
        if ($safe.Length -gt 80) { $safe = $safe.Substring(0, 80) }
        $dir = Join-Path $OutRoot ('samples\{0:d4}_{1}' -f $index, $safe)
        New-Item -ItemType Directory -Force -Path $dir | Out-Null
        $resolution = $sample.resolution
        $record = @{
            id = $sample.id; key = $sample.key; role = $sample.role; entry = $sample.entry; sha256 = $sample.sha256; size = $sample.size
            source = $resolution.input; sourceStep = $resolution.step; sourceLabel = $resolution.label
            platform = $null; game = $(if ($Game) { $Game } else { $null }); directory = $dir
            reader = $Reader; kind = $sample.kind; name = $sample.name
            glb = $null; glbAll = $null; package = $null; sourceSnapshot = $null; dump = $null; fidelity = $null; fidelityAll = $null
            sourceSnapshotPair = @{ status = 'not-produced'; command = 'package'; purpose = 'Conversion'; nativeDetail = 'Metadata'; incompleteAfterPublication = $false; hardFailure = $false }
            exportContract = 'model-export-targets/2'; layerSelection = 'Default'
            exitCodes = @{}; logs = @{}; timing = @{}
        }
        foreach ($extra in @('slot', 'stem', 'archive', 'entryIndex', 'sourceFiles', 'tags', 'edges', 'primarySource')) {
            if ($sample.ContainsKey($extra)) { $record[$extra] = $sample[$extra] }
        }
        if ($resolution.status -ne 'resolved') {
            $record.exitCodes = @{ resolve = 'unresolved' }
            $record.tried = $resolution.tried
            $records.Add($record)
            Write-Host ("[{0}/{1}] {2}: unresolved" -f $index, $Samples.Count, $sample.name)
            continue
        }
        $inputPath = $resolution.input
        $common = @()
        if ($EntryKey -and $resolution[$EntryKey]) { $common += @('--entry', $resolution[$EntryKey]) }
        if ($Game) { $common += @('--game', $Game) }
        $commands = @(
            @{ name = 'convert';  args = @('mesh', 'convert', $inputPath, (Join-Path $dir 'model.glb'), '--format', 'glb', '--layers', 'default', '--overwrite') + $common; artifact = 'glb'; path = (Join-Path $dir 'model.glb') },
            @{ name = 'convertAll'; args = @('mesh', 'convert', $inputPath, (Join-Path $dir 'all-layers.glb'), '--format', 'glb', '--layers', 'all', '--overwrite') + $common; artifact = 'glbAll'; path = (Join-Path $dir 'all-layers.glb') },
            @{ name = 'package';  args = @('mesh', 'package', $inputPath, (Join-Path $dir 'package.zip'), '--source-snapshot', (Join-Path $dir 'package-source.json'), '--overwrite') + $common; artifact = 'package'; path = (Join-Path $dir 'package.zip'); sourceSnapshot = (Join-Path $dir 'package-source.json') },
            @{ name = 'dump';     args = @('mesh', 'dump', $inputPath, '--native', '--output', (Join-Path $dir 'dump.json'), '--overwrite') + $common; artifact = 'dump';  path = (Join-Path $dir 'dump.json') },
            @{ name = 'fidelity'; args = @('mesh', 'fidelity', $inputPath, '--format', 'glb', '--layers', 'default', '--json') + $common; artifact = 'fidelity'; path = (Join-Path $dir 'fidelity.json'); stdoutIsArtifact = $true },
            @{ name = 'fidelityAll'; args = @('mesh', 'fidelity', $inputPath, '--format', 'glb', '--layers', 'all', '--json') + $common; artifact = 'fidelityAll'; path = (Join-Path $dir 'fidelity-all.json'); stdoutIsArtifact = $true }
        )
        Write-Host ("[{0}/{1}] {2} ({3})" -f $index, $Samples.Count, $sample.name, $resolution.label)
        foreach ($command in $commands) {
            $stdout = if ($command.ContainsKey('stdoutIsArtifact')) { $command.path } else { Join-Path $dir ($command.name + '.log') }
            $stderr = Join-Path $dir ($command.name + '.err')
            $record.logs[$command.name] = @{ stdout = $stdout; stderr = $stderr; arguments = $command.args }
            $timing = @{}
            $timing.memoryWaitSeconds = Wait-Gate2Memory -Label $command.name -MinFreeGB $MinFreeGB -MemoryWaitSeconds $MemoryWaitSeconds
            try {
                $exit = Invoke-Gate2Logged -FilePath $Exe -Arguments $command.args -StdOut $stdout -StdErr $stderr -Timeout $TimeoutSeconds -Timing $timing
            } catch {
                $exit = -2
                Add-Content -LiteralPath $stderr -Value ("launcher failure: " + $_.Exception.Message)
            }
            $record.exitCodes[$command.name] = $exit
            $record.timing[$command.name] = $timing
            if ($command.name -in @('convert', 'convertAll') -and (Test-Path -LiteralPath $command.path -PathType Container)) {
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
                    # A surviving ZIP or old sidecar is observed evidence, never a successful pair.
                    $produced = $false
                }
            }
            if ($exit -eq 0 -and $produced) { $record[$command.artifact] = $command.path }
            $peakMiB = if ($timing.ContainsKey('peakWorkingSetBytes')) { [Math]::Round($timing.peakWorkingSetBytes / 1MB) } else { '?' }
            Write-Host ("    {0}: exit {1}{2} ({3} s, peak {4} MiB)" -f $command.name, $exit, $(if ($exit -eq -1) { ' (timeout)' } elseif (-not $produced -and $exit -eq 0) { ' (no output file)' } else { '' }), $timing.elapsedSeconds, $peakMiB)
        }
        $rules = Get-Gate2PartialRules -Record $record -Commands $commands
        if ($rules.reasons.Count -gt 0) { $record.partial = $true; $record.partialReasons = $rules.reasons }
        if ($rules.memoryRefused.Count -gt 0) {
            $record.memoryRefused = $rules.memoryRefused
            Write-Host ("    memory refused: {0} (incomplete, not partial)" -f ($rules.memoryRefused -join ', '))
        }
        $records.Add($record)
    }
    return , $records
}

function Write-Gate2Artifacts {
    <# Writes artifacts.json (schema gate1a-artifacts/1, plus the gate2 block) and returns its path. #>
    param([string]$OutRoot, [string]$Exe, [string]$Manifest, [string]$ResolvedPath, [hashtable]$Gate2, [object]$Records, [string]$SampleRoot)
    $document = @{
        schema = 'gate1a-artifacts/1'
        produced = (Get-Date).ToUniversalTime().ToString('o')
        exe = @{ path = $Exe; sha256 = (Get-FileHash -LiteralPath $Exe -Algorithm SHA256).Hash.ToLowerInvariant(); size = (Get-Item -LiteralPath $Exe).Length }
        coverManifest = @{ path = $Manifest; sha256 = (Get-FileHash -LiteralPath $Manifest -Algorithm SHA256).Hash.ToLowerInvariant() }
        sampleRoot = $SampleRoot
        resolved = $ResolvedPath
        gate2 = $Gate2
        exportContract = 'model-export-targets/2'
        samples = $Records
    }
    $path = Join-Path $OutRoot 'artifacts.json'
    $document | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $path -Encoding utf8NoBOM
    $complete = @($Records | Where-Object { $_.glb -and $_.glbAll -and $_.package -and $_.sourceSnapshot -and $_.dump -and $_.fidelity -and $_.fidelityAll }).Count
    $refused = @($Records | Where-Object { $_.ContainsKey('memoryRefused') }).Count
    $partial = @($Records | Where-Object { $_.ContainsKey('partial') }).Count
    Write-Host ("artifacts manifest: {0} ({1} of {2} samples complete; {3} partial; {4} with a memory-refused command)" -f $path, $complete, $Records.Count, $partial, $refused)
    return $path
}
