#Requires -Version 7
<# Pure producer controls: dot-sources the real production function and substitutes only process/memory observations.
   No executable, decoder, archive reader, Blender or production corpus is launched. Run only under root's selected
   validation lane; the files here are tiny literal stand-ins, not source or Blender acceptance evidence. #>
param([Parameter(Mandatory = $true)][string]$OutRoot)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if (Test-Path -LiteralPath $OutRoot) { throw 'Use a fresh output root; preserve previous controls.' }
$OutRoot = [IO.Path]::GetFullPath($OutRoot)
[IO.Directory]::CreateDirectory($OutRoot) | Out-Null
. (Join-Path $PSScriptRoot 'gate2_produce_common.ps1')
$checks = [Collections.Generic.List[hashtable]]::new()
function Expect([bool]$Condition, [string]$Message) {
    $checks.Add(@{ passed = $Condition; message = $Message })
}
function Wait-Gate2Memory { param($Label, $MinFreeGB, $MemoryWaitSeconds); return 0 }
function Invoke-Gate2Logged {
    param($FilePath, [string[]]$Arguments, $StdOut, $StdErr, $Timeout, [hashtable]$Timing)
    $script:calls.Add(@($Arguments))
    [IO.File]::WriteAllText($StdOut, '')
    [IO.File]::WriteAllText($StdErr, '')
    $Timing.elapsedSeconds = 0
    $Timing.peakWorkingSetBytes = 0
    $Timing.peakSampleCount = 1
    $verb = $Arguments[1]
    if ($verb -eq 'package') {
        if ($script:mode -eq 'unsupported') { [IO.File]::WriteAllText($StdErr, "Unsupported: independent source refusal`nSource snapshot pair incomplete: no sidecar was published."); return 1 }
        if ($script:mode -eq 'memory') { [IO.File]::WriteAllText($StdErr, 'Memory admission timed out before the full read.'); return 1 }
        $snapshot = $Arguments[[array]::IndexOf($Arguments, '--source-snapshot') + 1]
        if ($script:mode -ne 'stale') { [IO.File]::WriteAllText($Arguments[3], 'literal-current-package') }
        if ($script:mode -notin @('missing', 'published-failure', 'mixed', 'stale', 'retirement-failure')) {
            [IO.File]::WriteAllText($snapshot, $(if ($script:mode -eq 'empty') { '' } else { '{"schemaVersion":1,"document":{"sourceIdentity":"literal-owner-guid"}}' }))
        }
        if ($script:mode -in @('published-failure', 'stale', 'mixed')) {
            [IO.File]::WriteAllText($StdErr, "Source snapshot pair incomplete after package publication: sidecar move failed.`nUnsupported: misleading unrelated text")
            return 1
        }
        if ($script:mode -eq 'retirement-failure') {
            [IO.File]::WriteAllText($StdErr, "Source snapshot pair incomplete: staging, packaging or source retirement failed before the pair completed. Any ZIP already published was retained.`nUnsupported: misleading retirement text")
            return 1
        }
        return 0
    }
    if ($verb -eq 'convert') {
        if ($script:mode -eq 'mixed') { [IO.File]::WriteAllText($StdOut, 'Unsupported: GLB refusal'); return 1 }
        [IO.File]::WriteAllText($Arguments[3], 'literal-glb')
    } elseif ($verb -eq 'dump') {
        [IO.File]::WriteAllText($Arguments[[array]::IndexOf($Arguments, '--output') + 1], '{"schemaVersion":1,"document":{"inspectionFull":true}}')
    } elseif ($verb -eq 'fidelity') {
        [IO.File]::WriteAllText($StdOut, '{"writers":[]}')
    } else { throw "Unexpected command $verb" }
    return 0
}

$sample = @{
    id = 'literal-source'; key = 'literal-key'; role = 'cover'; entry = 'meshes/literal.mesh'; sha256 = ('1' * 64); size = 4
    name = 'literal'; kind = 'mesh'; sourceFiles = @(@{ identity = 'companion-guid'; sha256 = ('2' * 64) })
    resolution = @{ status = 'resolved'; input = 'not-opened.ba2'; entry = 'meshes/literal.mesh'; step = 'literal'; label = 'control' }
}
foreach ($script:mode in @('complete', 'missing', 'empty', 'published-failure', 'stale', 'mixed', 'unsupported', 'memory', 'retirement-failure')) {
    $script:calls = [Collections.Generic.List[object]]::new()
    $out = Join-Path $OutRoot $script:mode
    if ($script:mode -eq 'stale') {
        $old = Join-Path $out 'samples/0001_literal'
        [IO.Directory]::CreateDirectory($old) | Out-Null
        [IO.File]::WriteAllText((Join-Path $old 'package-source.json'), 'old-sidecar')
        [IO.File]::WriteAllText((Join-Path $old 'package.zip'), 'old-package')
    }
    $records = Invoke-Gate2Production -Exe 'never-executed.exe' -OutRoot $out -Samples @($sample) -Reader 'control' -EntryKey 'entry'
    $record = $records[0]
    Expect ($script:calls.Count -eq 6 -and (@($script:calls | ForEach-Object { $_[1] }) -join ',') -eq 'convert,convert,package,dump,fidelity,fidelity') "$script:mode preserves six serial commands and their order"
    $packageArgs = @($record.logs.package.arguments)
    Expect ($packageArgs -contains '--source-snapshot' -and $packageArgs -contains '--entry' -and $packageArgs -contains 'meshes/literal.mesh') "$script:mode preserves exact source entry and same-call capture option"
    Expect ($record.logs.dump.arguments -contains '--native' -and $record.logs.dump.arguments -notcontains '--purpose' -and $record.logs.dump.arguments -notcontains '--source-snapshot') "$script:mode retains separate Inspection/Full dump"
    Expect ($record.sourceSnapshotPair.purpose -eq 'Conversion' -and $record.sourceSnapshotPair.nativeDetail -eq 'Metadata' -and $record.sourceSnapshotPair.command -eq 'package') "$script:mode declares exact snapshot invocation context"
    Expect ($record.sourceFiles[0].identity -eq 'companion-guid' -and $record.sha256 -eq ('1' * 64) -and $record.id -eq $sample.id) "$script:mode preserves source and companion identities"
    if ($script:mode -eq 'complete') {
        Expect ($record.package -and $record.sourceSnapshot -and $record.sourceSnapshot -ne $record.dump -and $record.sourceSnapshotPair.status -eq 'complete') 'complete requires both nonempty same-call artifacts'
    } else {
        Expect ($null -eq $record.package -and $null -eq $record.sourceSnapshot -and $record.sourceSnapshotPair.status -eq 'incomplete') "$script:mode cannot publish pair artifact paths"
    }
    if ($script:mode -eq 'memory') {
        Expect ($record.memoryRefused.Count -eq 1 -and $record.memoryRefused[0] -eq 'package' -and -not $record.ContainsKey('partial')) 'memory refusal remains incomplete and never partial'
    } elseif ($script:mode -eq 'unsupported') {
        Expect ($record.partial -eq $true -and $record.partialReasons.Count -eq 1 -and $record.partialReasons[0] -like 'package: Unsupported:*') 'explicit source refusal retains its exact command classification'
    } elseif ($script:mode -eq 'mixed') {
        Expect ($record.partialReasons.Count -eq 2 -and @($record.partialReasons | Where-Object { $_ -like 'package:*' }).Count -eq 0 -and $record.sourceSnapshotPair.incompleteAfterPublication) 'GLB refusals cannot authorize a failed package pair'
    } else {
        Expect (-not $record.ContainsKey('partial') -and -not $record.ContainsKey('memoryRefused')) "$script:mode has no invented refusal classification"
    }
    if ($script:mode -eq 'stale') {
        Expect ([IO.File]::ReadAllText((Join-Path $record.directory 'package-source.json')) -eq 'old-sidecar' -and
            [IO.File]::ReadAllText((Join-Path $record.directory 'package.zip')) -eq 'old-package') 'failure cannot authorize untouched old pair files'
    }
}
$script:calls = [Collections.Generic.List[object]]::new()
$unresolved = $sample.Clone()
$unresolved.resolution = @{ status = 'unresolved'; input = $null; step = 'none'; label = 'missing'; tried = @('one-selected-source') }
$rows = Invoke-Gate2Production -Exe 'never-executed.exe' -OutRoot (Join-Path $OutRoot 'unresolved') -Samples @($unresolved) -Reader 'control' -EntryKey 'entry'
Expect ($script:calls.Count -eq 0 -and $rows[0].exitCodes.resolve -eq 'unresolved' -and $null -eq $rows[0].sourceSnapshot -and $rows[0].sourceSnapshotPair.status -eq 'not-produced') 'unresolved source remains explicit without any producing process'
$failed = @($checks | Where-Object { -not $_.passed })
@{ schema = 'gate2-source-snapshot-producer-controls/1'; checks = $checks; count = $checks.Count; failed = $failed.Count; passed = ($failed.Count -eq 0); productionExecutions = 0 } |
    ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $OutRoot 'receipt.json') -Encoding utf8NoBOM
if ($failed.Count -gt 0) { throw "$($failed.Count) source snapshot producer controls failed." }
Write-Host "All $($checks.Count) source snapshot producer controls passed."
