#Requires -Version 7
<#
.SYNOPSIS
    Produces the gate-2 Shadowkey artifacts (GLB, Blender package, exact dump, glb fidelity report) for every cover and
    edge row of the cut-2 Shadowkey cover manifest, one BMT process at a time at BelowNormal priority.

.DESCRIPTION
    1. shadowkey_gate2_resolve.py resolves each row, SHA-256 checked: a SLOT row is read from models.huge at the offset
       models.idx states and written as a loose record to <OutRoot>\sources\<NNN_name.bin> (the mesh shell does not open
       models.huge as an archive yet; the plan's input (b), "a loose .bin, an extracted slot", reads through the same
       probe and reader, and the document is named after the entry stem exactly as the pack entry would be); a ZONE row
       is its .zmp in the application directory, every file the row pins re-hashed (the zone reads its .zcp, .zsk,
       .ztx, .zlu, .zfg, .ent, .sur, .zon, .pth, .stn, .pal and the pack beside it through Shared's default resolver).
       Only the 22 cover slots are written, never the pack.
    2. For each resolved row the exe runs mesh convert, package, dump (--native) and fidelity (--format glb --json), in
       that order and one at a time (gate2_produce_common.ps1, gate 1a's rules: the per-command memory wait, the
       memoryRefused rule, the partial rule, the GLB located under a directory output). --game is passed only when -Game
       is given (absent, auto or shadowkey are the reader's admitted values).
    3. <OutRoot>\artifacts.json (schema gate1a-artifacts/1, with a gate2 block naming the reader, the expectations and the
       root) is what shadowkey_gate2.py, and gate 1b's run_gate1b.py for the clips, read.

.PARAMETER Exe
    The BethesdaMultitool.exe to run (built by the owner; this script never builds).
.PARAMETER Manifest
    The cut-2 Shadowkey cover manifest (default: the checked-in one).
.PARAMETER Expectations
    The cut-2 Shadowkey expectations (default: the checked-in jsonl), recorded for the runner.
.PARAMETER Root
    The Shadowkey application directory (default: RealAssetPaths resolution, BETHESDA_TEST_DATA_ROOT then the repository's
    Sample directory).
.PARAMETER OutRoot
    Where artifacts go (default: <repo>\TestOutput\gate2-shadowkey-<yyyyMMdd-HHmm>).
.PARAMETER Roles
    Manifest roles to produce (default cover,edge; the decline controls are not producible models).
.PARAMETER Kinds
    Row kinds to produce (default slot,zone).
.PARAMETER Limit
    Produce only the first N rows (0 = all).
.PARAMETER Filter
    Only rows whose manifest record contains this substring (case-insensitive).
.PARAMETER Game
    A --game value to pass (default: none).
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
    After production, run shadowkey_gate2.py over artifacts.json into <OutRoot>\receipt.
.PARAMETER Python
    The Python 3 interpreter (default: python).

.EXAMPLE
    pwsh -NoProfile -File tools/scripts/gate2/shadowkey_produce_gate2.ps1 -Exe src\BethesdaMultitool\bin\Release\net10.0\BethesdaMultitool.exe -RunOracles
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [string]$Manifest,
    [string]$Expectations,
    [string]$Root,
    [string]$OutRoot,
    [string[]]$Roles = @('cover', 'edge'),
    [string[]]$Kinds = @('slot', 'zone'),
    [int]$Limit = 0,
    [string]$Filter,
    [string]$Game,
    [int]$TimeoutSeconds = 1800,
    [double]$MinFreeGB = 5,
    [int]$MemoryWaitSeconds = 1800,
    [switch]$RunOracles,
    [string]$Python = 'python'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
. (Join-Path $scriptDir 'gate2_produce_common.ps1')
$repoRoot = (Resolve-Path (Join-Path $scriptDir '..\..\..')).Path
$samplesDir = Join-Path $repoRoot 'tests\BethesdaMultitool.Tests\Core\Modeling\Samples'
if (-not $Manifest) { $Manifest = Join-Path $samplesDir 'cut2-shadowkey-cover-manifest.json' }
if (-not $Expectations) { $Expectations = Join-Path $samplesDir 'cut2-shadowkey-expectations.jsonl' }
if (-not $OutRoot) { $OutRoot = Join-Path $repoRoot ('TestOutput\gate2-shadowkey-' + (Get-Date -Format 'yyyyMMdd-HHmm')) }
if (-not (Test-Path -LiteralPath $Exe -PathType Leaf)) { throw "The exe was not found: $Exe" }
if (-not (Test-Path -LiteralPath $Manifest -PathType Leaf)) { throw "The manifest was not found: $Manifest" }
$Exe = (Resolve-Path -LiteralPath $Exe).Path
New-Item -ItemType Directory -Force -Path $OutRoot | Out-Null
$OutRoot = (Resolve-Path -LiteralPath $OutRoot).Path

# Step 1: resolution and slot extraction (Python, SHA-256 checked).
$resolvedPath = Join-Path $OutRoot 'resolved.json'
$resolveArgs = @((Join-Path $scriptDir 'shadowkey_gate2_resolve.py'), '--manifest', $Manifest, '--out', $resolvedPath,
    '--extract-dir', (Join-Path $OutRoot 'sources'), '--roles', ($Roles -join ','), '--kinds', ($Kinds -join ','))
if ($Root) { $resolveArgs += @('--root', $Root) }
if ($Limit -gt 0) { $resolveArgs += @('--limit', "$Limit") }
if ($Filter) { $resolveArgs += @('--filter', $Filter) }
$resolveExit = Invoke-Gate2Logged -FilePath $Python -Arguments $resolveArgs -StdOut (Join-Path $OutRoot 'resolve.log') -StdErr (Join-Path $OutRoot 'resolve.err') -Timeout 3600
if (-not (Test-Path -LiteralPath $resolvedPath)) { throw "resolution produced no output (exit $resolveExit); see $OutRoot\resolve.err" }
$resolved = Get-Content -LiteralPath $resolvedPath -Raw | ConvertFrom-Json -AsHashtable
Write-Host ("resolved {0}, unresolved {1} (root {2})" -f $resolved.counts.resolved, $resolved.counts.unresolved, $resolved.root)

# Step 2: production, one process at a time.
$records = Invoke-Gate2Production -Exe $Exe -OutRoot $OutRoot -Samples @($resolved.samples) -Reader 'shadowkey' -EntryKey $null `
    -Game $Game -TimeoutSeconds $TimeoutSeconds -MinFreeGB $MinFreeGB -MemoryWaitSeconds $MemoryWaitSeconds

# Step 3: the artifacts manifest.
$gate2 = @{ reader = 'shadowkey'; expectations = $Expectations; root = $resolved.root; extractDir = $resolved.extractDir; resolvedSchema = $resolved.schema }
$artifactsPath = Write-Gate2Artifacts -OutRoot $OutRoot -Exe $Exe -Manifest $Manifest -ResolvedPath $resolvedPath -Gate2 $gate2 -Records $records -SampleRoot $resolved.root

if ($RunOracles) {
    $receiptDir = Join-Path $OutRoot 'receipt'
    $oracleArgs = @((Join-Path $scriptDir 'shadowkey_gate2.py'), $artifactsPath, '--out', $receiptDir, '--expectations', $Expectations, '--cover-manifest', $Manifest)
    if ($Root) { $oracleArgs += @('--root', $Root) }
    $oracleExit = Invoke-Gate2Logged -FilePath $Python -Arguments $oracleArgs -StdOut (Join-Path $OutRoot 'oracles.log') -StdErr (Join-Path $OutRoot 'oracles.err') -Timeout 86400
    Write-Host ("oracles: exit {0}; receipt {1}" -f $oracleExit, (Join-Path $receiptDir 'receipt.md'))
    exit $oracleExit
}
exit 0
