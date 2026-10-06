#Requires -Version 7
<#
.SYNOPSIS
    Self-check of the two gate-2 production drivers with a stand-in exe (selfcheck_fake_bmt.py): resolution, the six
    commands per row, the partial rule, the memory-refused rule and the artifacts manifest, then (with -RunOracles) the
    runner over that manifest. Exit 1 on any failed expectation.

.DESCRIPTION
    A .cmd shim in <OutRoot>\fake runs selfcheck_fake_bmt.py for every exe call, so no reader, writer or BMT binary runs.
    Shadowkey: the first three cover slots; slot 25 (dagger) is refused by the writer (convert prints "Unsupported:",
    fidelity reports a failure), slot 56 (wormmouth) has mesh package refused by the memory gate, slot 59 (argonian) is
    produced in full. The driver must read dagger as partial (four reasons, no GLB), wormmouth as memory-refused and NOT
    partial (its package missing), argonian as complete. Starfield: the first two cover files with the first refused.
    With -RunOracles the runner reads each manifest: the receipt must be schema gate2-receipt/2, count the incomplete and
    partial samples, and pass hop A on the samples whose dump the stand-in wrote (its GLB and package are empty
    containers, so hops B, C and E fail there by design and the overall verdict is FAIL).

.EXAMPLE
    pwsh -NoProfile -File tools/scripts/gate2/selfcheck_produce_gate2.ps1 -RunOracles
#>
[CmdletBinding()]
param(
    [string]$OutRoot,
    [string]$Python = 'python',
    [ValidateSet('shadowkey', 'starfield', 'both')][string]$Reader = 'both',
    [switch]$RunOracles
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
if (-not $OutRoot) { $OutRoot = Join-Path ([System.IO.Path]::GetTempPath()) ('gate2-produce-selfcheck-' + (Get-Date -Format 'yyyyMMdd-HHmmss')) }
New-Item -ItemType Directory -Force -Path $OutRoot | Out-Null
$OutRoot = (Resolve-Path -LiteralPath $OutRoot).Path
$failures = [System.Collections.Generic.List[string]]::new()
$results = [System.Collections.Generic.List[hashtable]]::new()

function Expect([bool]$Condition, [string]$Message) {
    $results.Add(@{ check = $Message; passed = $Condition })
    if ($Condition) { Write-Host ('ok:   ' + $Message) } else { $failures.Add($Message); Write-Host ('FAIL: ' + $Message) }
}

# The repository's Samples directory: beside this script's repository, whether this is the checked-in copy or a staged one.
$probe = $scriptDir
$repoRoot = $null
while ($probe) {
    if (Test-Path -LiteralPath (Join-Path $probe 'Directory.Build.props')) { $repoRoot = $probe; break }
    $parent = Split-Path -Parent $probe
    if ($parent -eq $probe) { break }
    $probe = $parent
}
if (-not $repoRoot) { throw 'The repository (Directory.Build.props) was not found above ' + $scriptDir }
$samplesDir = Join-Path $repoRoot 'tests\BethesdaMultitool.Tests\Core\Modeling\Samples'

$fakeDir = Join-Path $OutRoot 'fake'
New-Item -ItemType Directory -Force -Path $fakeDir | Out-Null
$fake = Join-Path $fakeDir 'fake_bmt.cmd'
$pythonPath = (Get-Command $Python).Source
Set-Content -LiteralPath $fake -Encoding ascii -Value @(
    ('@"{0}" "{1}" %*' -f $pythonPath, (Join-Path $scriptDir 'selfcheck_fake_bmt.py')),
    '@exit /b %ERRORLEVEL%')

function Read-Artifacts([string]$Path) { Get-Content -LiteralPath $Path -Raw | ConvertFrom-Json -AsHashtable }

function Find-Sample($Manifest, [string]$NamePart) { @($Manifest.samples | Where-Object { $_.name -like "*$NamePart*" })[0] }

if ($Reader -in @('shadowkey', 'both')) {
    $out = Join-Path $OutRoot 'shadowkey'
    $env:GATE2_FAKE_BEHAVIOR = '025_dagger=refuse;056_wormmouth=memory'
    & (Join-Path $scriptDir 'shadowkey_produce_gate2.ps1') -Exe $fake -Manifest (Join-Path $samplesDir 'cut2-shadowkey-cover-manifest.json') `
        -Expectations (Join-Path $samplesDir 'cut2-shadowkey-expectations.jsonl') -OutRoot $out -Kinds slot -Limit 3 -MinFreeGB 0 -Python $Python
    Expect ($LASTEXITCODE -eq 0) "shadowkey driver exits 0 after production ($LASTEXITCODE)"
    $manifest = Read-Artifacts (Join-Path $out 'artifacts.json')
    Expect ($manifest.schema -eq 'gate1a-artifacts/1' -and $manifest.gate2.reader -eq 'shadowkey' -and $manifest.samples.Count -eq 3) 'shadowkey manifest: gate1a-artifacts/1, reader shadowkey, 3 samples'
    $dagger = Find-Sample $manifest 'dagger'
    $worm = Find-Sample $manifest 'wormmouth'
    $argonian = Find-Sample $manifest 'argonian'
    $daggerOk = $dagger.partial -eq $true -and $dagger.partialReasons.Count -eq 4 -and
        $dagger.partialReasons[0] -like 'convert: Unsupported:*' -and $dagger.partialReasons[1] -like 'convertAll: Unsupported:*' -and
        $dagger.partialReasons[2] -like 'fidelity: "failure"*' -and $dagger.partialReasons[3] -like 'fidelityAll: "failure"*' -and
        $null -eq $dagger.glb -and $null -ne $dagger.dump -and -not $dagger.ContainsKey('memoryRefused')
    Expect $daggerOk 'a writer refusal: partial with the convert and fidelity reasons, no GLB, the dump kept'
    Expect ($worm.memoryRefused.Count -eq 1 -and $worm.memoryRefused[0] -eq 'package' -and -not $worm.ContainsKey('partial') -and $null -eq $worm.package -and $null -ne $worm.glb) `
        'a memory-gate refusal: memoryRefused [package], never partial'
    Expect ($null -ne $argonian.glb -and $null -ne $argonian.glbAll -and $null -ne $argonian.package -and $null -ne $argonian.sourceSnapshot -and $null -ne $argonian.dump -and $null -ne $argonian.fidelity -and $null -ne $argonian.fidelityAll -and -not $argonian.ContainsKey('partial') -and -not $argonian.ContainsKey('memoryRefused')) `
        'a produced sample: six command artifacts plus same-call source snapshot, neither partial nor refused'
    Expect ($argonian.logs.Count -eq 6 -and $argonian.logs.package.arguments -contains '--source-snapshot' -and
        $argonian.logs.dump.arguments -contains '--native' -and $argonian.logs.dump.arguments -notcontains '--purpose' -and
        $argonian.sourceSnapshotPair.status -eq 'complete' -and $argonian.sourceSnapshotPair.purpose -eq 'Conversion' -and
        $argonian.sourceSnapshotPair.nativeDetail -eq 'Metadata' -and $argonian.sourceSnapshot -ne $argonian.dump) `
        'six commands retained: package captures Conversion/Metadata separately from original Inspection/Full dump'
    Expect ($null -eq $worm.sourceSnapshot -and $worm.sourceSnapshotPair.status -eq 'incomplete') `
        'memory-refused package cannot authorize a source snapshot'
    Expect ($argonian.logs.convert.arguments -contains 'default' -and $argonian.logs.convertAll.arguments -contains 'all' -and $argonian.logs.fidelityAll.arguments -contains 'all') `
        'default and all-layer invocations are recorded independently of their fidelity reports'
    Expect ($argonian.source -like '*sources*059_argonian.bin' -and (Test-Path -LiteralPath $argonian.source) -and $argonian.kind -eq 'slot' -and $argonian.exitCodes.convert -eq 0 -and $argonian.timing.convert.ContainsKey('elapsedSeconds')) `
        'the slot input is the extracted loose record; exit codes and timing recorded'
    Expect (@($argonian.logs.convert.arguments) -notcontains '--entry') 'a loose slot input takes no --entry'
    if ($RunOracles) {
        $receiptDir = Join-Path $out 'receipt'
        $oracleArgs = @((Join-Path $scriptDir 'shadowkey_gate2.py'), (Join-Path $out 'artifacts.json'), '--out', $receiptDir,
            '--expectations', (Join-Path $samplesDir 'cut2-shadowkey-expectations.jsonl'),
            '--cover-manifest', (Join-Path $samplesDir 'cut2-shadowkey-cover-manifest.json'))
        & $Python @oracleArgs | Out-File -LiteralPath (Join-Path $out 'oracles.log') -Encoding utf8
        $oracleExit = $LASTEXITCODE
        $receipt = Get-Content -LiteralPath (Join-Path $receiptDir 'receipt.json') -Raw | ConvertFrom-Json -AsHashtable
        $argonianEntry = @($receipt.samples | Where-Object { $_.sample.name -like '*argonian*' })[0]
        $daggerEntry = @($receipt.samples | Where-Object { $_.sample.name -like '*dagger*' })[0]
        Expect ($oracleExit -eq 1 -and $receipt.schema -eq 'gate2-receipt/2' -and $receipt.summary.samplesIncomplete -eq 1 -and $receipt.summary.samplesPartial -eq 1 -and $receipt.summary.allPassed -eq $false) `
            'shadowkey runner: gate2-receipt/2, one incomplete and one partial sample, FAIL'
        Expect ($argonianEntry.hops.A.passed -eq $true -and @($argonianEntry.hops.A.controls | Where-Object { $_.detected -eq $false }).Count -eq 0 -and $argonianEntry.hops.S.passed -eq $true) `
            'shadowkey runner: hop A and hop S pass on the stand-in dump of the produced sample, no control not detected'
        Expect ($daggerEntry.hops.B.checks[0].status -eq 'not-applicable' -and $daggerEntry.hops.A.passed -eq $true) 'shadowkey runner: the partial sample reads hop B not applicable and still runs hop A on its dump'
        $receiptMd = Join-Path $receiptDir 'receipt.md'
        Expect ((Test-Path -LiteralPath $receiptMd) -and ((Get-Content -LiteralPath $receiptMd -TotalCount 1) -like '# Gate 2 receipt: Shadowkey*')) `
            'shadowkey runner: receipt.md carries the gate-2 title'
    }
}

if ($Reader -in @('starfield', 'both')) {
    $out = Join-Path $OutRoot 'starfield'
    $env:GATE2_FAKE_BEHAVIOR = '92d5215f898a30a1198b=refuse'
    & (Join-Path $scriptDir 'produce_gate2_mesh.ps1') -Exe $fake -Manifest (Join-Path $samplesDir 'cut2-starfield-mesh-cover-manifest.json') `
        -Expectations (Join-Path $samplesDir 'cut2-starfield-mesh-expectations.jsonl') -OutRoot $out -Limit 2 -MinFreeGB 0 -Python $Python
    Expect ($LASTEXITCODE -eq 0) "starfield driver exits 0 after production ($LASTEXITCODE)"
    $manifest = Read-Artifacts (Join-Path $out 'artifacts.json')
    $first = $manifest.samples[0]
    $second = $manifest.samples[1]
    Expect ($manifest.gate2.reader -eq 'starfield' -and $manifest.samples.Count -eq 2) 'starfield manifest: reader starfield, 2 samples'
    Expect ($first.partial -eq $true -and $null -eq $first.glb -and $first.archive -eq 'Starfield - Meshes01.ba2' -and $first.entryIndex -eq 220702) 'starfield: the refused entry is partial; its archive and directory index are recorded'
    $arguments = @($second.logs.convert.arguments)
    Expect ($second.logs.Count -eq 6 -and $second.logs.package.arguments -contains '--source-snapshot' -and
        $second.sourceSnapshot -ne $second.dump -and (Test-Path -LiteralPath $second.sourceSnapshot -PathType Leaf)) `
        'Starfield package sidecar is recorded without an additional reader process or reused Inspection dump'
    Expect ($arguments -contains '--entry' -and $arguments[[array]::IndexOf($arguments, '--entry') + 1] -eq $second.entry -and $second.glb -like '*model.glb*Starfield - Meshes01.ba2*.mesh.glb') `
        'starfield: the exe reads the archive with --entry, and the GLB is found under the directory convert writes an entry into'
    if ($RunOracles) {
        $receiptDir = Join-Path $out 'receipt'
        $oracleArgs = @((Join-Path $scriptDir 'run_gate2_mesh.py'), (Join-Path $out 'artifacts.json'), '--out', $receiptDir,
            '--expectations', (Join-Path $samplesDir 'cut2-starfield-mesh-expectations.jsonl'),
            '--cover-manifest', (Join-Path $samplesDir 'cut2-starfield-mesh-cover-manifest.json'))
        & $Python @oracleArgs | Out-File -LiteralPath (Join-Path $out 'oracles.log') -Encoding utf8
        $receipt = Get-Content -LiteralPath (Join-Path $receiptDir 'receipt.json') -Raw | ConvertFrom-Json -AsHashtable
        $secondEntry = $receipt.samples[1]
        Expect ($receipt.schema -eq 'gate2-receipt/2' -and $receipt.summary.samplesPartial -eq 1 -and $secondEntry.hops.A.passed -eq $true -and @($secondEntry.hops.A.checks | Where-Object { $_.name -like 'expectations*' })[0].status -eq 'pass') `
            'starfield runner: the produced sample passes hop A, the expectations check included'
    }
}

$summaryPath = Join-Path $OutRoot 'selfcheck_produce_gate2.json'
@{ checks = $results; failed = $failures; passed = ($failures.Count -eq 0) } | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $summaryPath -Encoding utf8NoBOM
if ($failures.Count -gt 0) { Write-Host ("{0} expectation(s) failed" -f $failures.Count); exit 1 }
Write-Host ("all {0} expectations hold ({1})" -f $results.Count, $summaryPath)
exit 0
