#Requires -Version 7.0
<#
.SYNOPSIS
  Compares renderer-profiler runs, control (A) against candidate (B), from their JSONL traces and reports the
  renderer merge's gate A verdicts.

.DESCRIPTION
  Ported from the untracked scratchpad/live_profiles/compare_ab.ps1 (2026-08-31), which compared the summary.json
  files its sibling run_live.ps1 wrote for FO76 and Starfield. This port reads each run's --profile-jsonl trace
  directly, so it serves every game the World tab ships and needs no driver script; the run_live summary input and
  its manifest identity check (one git HEAD and one executable across both arms) are not carried over, because gate A
  compares two different commits by design.

  Kept from compare_ab.ps1: the exact pixel rule under -RequirePixelParity (every run's profile-end-capture must
  match the first control run's pixelWidth, pixelHeight, pixelFormat, pixelByteCount, pixelSha256 and
  animationClockSeconds exactly, and its PNG must hash to its recorded pngSha256); the configuration and workload
  comparability checks; recorded AB/BA pairing; per-arm and paired statistics; the warnings; and the output path rule.

  Each trace must hold exactly one profiler session that ran a settled live profile
  (--profile-settle-timeout-seconds): its profile-window "start" event names the first scored frame, and only
  frame-aggregate events from that frame on are scored. Per run:

    frameP50Ms, frameP99Ms, fpsOnePercentLow   frame-weighted means of the per-aggregate frameMedianMs, frameP99Ms
                                               and fpsOnePercentLow (run_live.ps1's weightedAggregateMetrics rule;
                                               the trace holds no per-frame times to pool exactly)
    averageFps                                 total scored frames over total scored wall time
    loadTimeMs                                 the scene-load summary's dataLoadToStreamingQuiescentMs, when the
                                               summary is complete
    peakPrivateBytes                           the largest processPrivateBytes or processPeakPagefileBytes (the
                                               lifetime commit peak) on any event of the session
    plus diagnostics without a verdict: renderBodyAvgMs, refsOpaqueSubmitAvgMs, refsBatchBuildAvgMs, gpuFrameMs and
    gpuReferencesMs (only when every scored frame has a gpu-frame row), the other scene-load durations, peak working
    set, peak managed heap, VRAM and persistent-descriptor high-water, and the mean memory-sample cost.

  Gate A (docs/design/bmt-d3d12-renderer-merge-design-20261008.md, section 5.1): the baseline is the median of the
  control runs and noise is their maximum minus minimum. Limits, as candidate median against control median:
  frame time p50 at most +2%, p99 at most +5%, 1% low fps at most -5% (each also within noise), load time at most
  +5%, CPU memory (peak private bytes) at most +2%. Verdicts are reported, not enforced: the script exits 0 whatever
  they say and throws only when the inputs cannot be compared. The design asks for three runs per arm; fewer is
  reported as an incomplete gate.

.PARAMETER ControlTrace
  The control arm's JSONL traces, one per run.

.PARAMETER CandidateTrace
  The candidate arm's JSONL traces, one per run.

.PARAMETER RecordedRunOrder
  Every trace of both arms in the order the runs were made; consecutive entries form A/B pairs.

.PARAMETER RequireAlternatingPairOrder
  Requires the recorded pairs to alternate AB, BA, AB, ...

.PARAMETER RequirePixelParity
  Requires one successful profile-end-capture per run, all byte-identical (see the description).

.PARAMETER AllowedConfigurationDifference
  startup-event fields that may differ between runs (the intended A/B knob, if any). Per-run artifact paths
  (profileOutput, profileJsonl, profileEndCapture, scenarioOutput, captureFrame) are always compared only as
  present or absent. A field of a removed switch ($retiredStartupFields) is left out when it is unset, so a run
  from before its removal compares with a run from after it; a set value still counts as a difference.

.PARAMETER ArtifactRoot
  Root every profile-end capture and the report must lie under. Defaults to the repository's TestOutput.

.PARAMETER OutputPath
  Where to write the JSON report (a .json under ArtifactRoot); without it the report goes to the pipeline.

.EXAMPLE
  pwsh -NoProfile -File tools/scripts/Compare-RendererProfiles.ps1 `
    -ControlTrace TestOutput/gate-a/fnv/a1.jsonl, TestOutput/gate-a/fnv/a2.jsonl, TestOutput/gate-a/fnv/a3.jsonl `
    -CandidateTrace TestOutput/gate-a/fnv/b1.jsonl, TestOutput/gate-a/fnv/b2.jsonl, TestOutput/gate-a/fnv/b3.jsonl `
    -RecordedRunOrder TestOutput/gate-a/fnv/a1.jsonl, TestOutput/gate-a/fnv/b1.jsonl, TestOutput/gate-a/fnv/b2.jsonl, `
      TestOutput/gate-a/fnv/a2.jsonl, TestOutput/gate-a/fnv/a3.jsonl, TestOutput/gate-a/fnv/b3.jsonl `
    -RequireAlternatingPairOrder -RequirePixelParity -OutputPath TestOutput/gate-a/fnv/compare.json
#>
[CmdletBinding()]
param(
  [Parameter(Mandatory = $true)]
  [ValidateNotNullOrEmpty()]
  [string[]]$ControlTrace,

  [Parameter(Mandatory = $true)]
  [ValidateNotNullOrEmpty()]
  [string[]]$CandidateTrace,

  [string[]]$RecordedRunOrder = @(),

  [switch]$RequireAlternatingPairOrder,

  [switch]$RequirePixelParity,

  [string[]]$AllowedConfigurationDifference = @(),

  [ValidateRange(0.0, 1.0)]
  [double]$WorkloadRelativeTolerance = 0.001,

  [ValidateRange(0.0, 1000000.0)]
  [double]$WorkloadAbsoluteTolerance = 0.01,

  [string]$ArtifactRoot = '',

  [string]$OutputPath = ''
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$allowedArtifactRoot = if ([string]::IsNullOrWhiteSpace($ArtifactRoot)) {
  [IO.Path]::GetFullPath((Join-Path $repoRoot 'TestOutput'))
}
elseif ([IO.Path]::IsPathRooted($ArtifactRoot)) {
  [IO.Path]::GetFullPath($ArtifactRoot)
}
else {
  [IO.Path]::GetFullPath((Join-Path $repoRoot $ArtifactRoot))
}

# Gate A, design section 5.1. LimitPercent is candidate median against control median, in the metric's own units:
# a positive limit caps a rise (lower is better), a negative one caps a fall (higher is better).
$gateMinimumRunsPerArm = 3
$gateDefinitions = @(
  [pscustomobject]@{ Name = 'frameP50Ms'; Check = 'frame time p50'; Better = 'lower'; LimitPercent = 2.0; RequireWithinNoise = $true },
  [pscustomobject]@{ Name = 'frameP99Ms'; Check = 'frame time p99'; Better = 'lower'; LimitPercent = 5.0; RequireWithinNoise = $true },
  [pscustomobject]@{ Name = 'fpsOnePercentLow'; Check = 'frame rate 1% low'; Better = 'higher'; LimitPercent = -5.0; RequireWithinNoise = $true },
  [pscustomobject]@{ Name = 'loadTimeMs'; Check = 'load time (data load to first quiescent presented frame)'; Better = 'lower'; LimitPercent = 5.0; RequireWithinNoise = $false },
  [pscustomobject]@{ Name = 'peakPrivateBytes'; Check = 'CPU memory (peak private bytes)'; Better = 'lower'; LimitPercent = 2.0; RequireWithinNoise = $false }
)

# Per-run artifact paths: compared as present or absent, never by value.
$runArtifactFields = @('profileOutput', 'profileJsonl', 'profileEndCapture', 'scenarioOutput', 'captureFrame')
# Startup fields of switches the renderer no longer has. A trace from before a removal records the field, null when
# the switch was unset; a trace from after it has no field. Unset and absent are the same configuration.
$retiredStartupFields = @('shadowComparisonPcf', 'referenceModernStandardShader', 'modernWater')
$workloadFields = @(
  'totalCells', 'visibleTerrainAvg', 'visibleReferencesAvg', 'refsDrawnAvg', 'refsSubmeshAvg',
  'refsInstancesAvg', 'refsOpaqueSurvivingDrawsAvg'
)

function Get-OptionalProperty {
  param(
    [AllowNull()]$Object,
    [Parameter(Mandatory = $true)][string]$Name
  )

  if ($null -eq $Object) {
    return $null
  }

  $property = $Object.PSObject.Properties[$Name]
  if ($null -eq $property) {
    return $null
  }

  return $property.Value
}

function Assert-RequiredProperties {
  param(
    [Parameter(Mandatory = $true)]$Object,
    [Parameter(Mandatory = $true)][string[]]$Names,
    [Parameter(Mandatory = $true)][string]$Context
  )

  if ($null -eq $Object) {
    throw "$Context is missing."
  }
  foreach ($name in $Names) {
    if ($null -eq $Object.PSObject.Properties[$name]) {
      throw "$Context is missing '$name'."
    }
  }
}

function Get-FrameWeightedMean {
  param(
    [Parameter(Mandatory = $true)][object[]]$Aggregates,
    [Parameter(Mandatory = $true)][string]$Name
  )

  $sum = 0.0
  $frames = 0.0
  foreach ($aggregate in $Aggregates) {
    $value = Get-OptionalProperty $aggregate $Name
    if ($null -eq $value) {
      return $null
    }

    $weight = [double]$aggregate.frames
    $sum += [double]$value * $weight
    $frames += $weight
  }

  if ($frames -le 0) {
    return $null
  }

  return $sum / $frames
}

function Get-SessionMaximum {
  param(
    [Parameter(Mandatory = $true)][object[]]$Events,
    [Parameter(Mandatory = $true)][string[]]$Names
  )

  $maximum = $null
  foreach ($traceEvent in $Events) {
    foreach ($name in $Names) {
      $value = Get-OptionalProperty $traceEvent $name
      if ($null -ne $value) {
        $number = [double]$value
        if ($null -eq $maximum -or $number -gt $maximum) {
          $maximum = $number
        }
      }
    }
  }

  return $maximum
}

function Get-SessionMean {
  param(
    [Parameter(Mandatory = $true)][object[]]$Events,
    [Parameter(Mandatory = $true)][string]$Name
  )

  $values = @(foreach ($traceEvent in $Events) {
      $value = Get-OptionalProperty $traceEvent $Name
      if ($null -ne $value) { [double]$value }
    })
  if ($values.Count -eq 0) {
    return $null
  }

  return ($values | Measure-Object -Average).Average
}

function ConvertTo-ConfigurationMap {
  param([Parameter(Mandatory = $true)]$Startup)

  $map = [ordered]@{}
  foreach ($property in @($Startup.PSObject.Properties | Sort-Object Name)) {
    if ($property.Name -in @('event', 'timestamp', 'sessionId')) {
      continue
    }

    $value = $property.Value
    if ($property.Name -in $retiredStartupFields -and $null -eq $value) {
      continue
    }

    if ($property.Name -in $runArtifactFields) {
      $value = if ([string]::IsNullOrWhiteSpace([string]$value)) { $null } else { '<run-artifact>' }
    }

    $map[$property.Name] = $value
  }

  return $map
}

# Refit work is counted once per cascade per frame, including each slice of a spread build.
# Only the reference span is attributed. A batch change does not prove the casters stayed the same.
# Keep this diagnostic separate from Gate A and leave pre-instrumentation traces unmeasured.
function Get-ShadowRefitSummary {
  param([object[]]$GpuFrames)

  $seen = [Collections.Generic.HashSet[long]]::new()
  $refits = 0
  $batchOnly = 0
  $batchRefMs = 0.0
  foreach ($row in $GpuFrames) {
    if (-not $seen.Add([long]$row.frame)) { return $null }
    $all = 0
    foreach ($name in 'Initial', 'Forced', 'Pose', 'Visibility', 'References', 'Terrain') {
      $mask = $row.PSObject.Properties["shadowRefit${name}Mask"]
      if ($null -eq $mask -or $null -eq $mask.Value) { return $null }
      $all = $all -bor [int]$mask.Value
    }
    $only = $row.PSObject.Properties['shadowRefitReferencesOnlyMask']
    if ($null -eq $only -or $null -eq $only.Value) { return $null }
    for ($i = 0; $i -lt 4; $i++) {
      $bit = 1 -shl $i
      if ($all -band $bit) { $refits++ }
      if ($only.Value -band $bit) {
        $span = $row.PSObject.Properties["gpuShadowC${i}RefMs"]
        if ($null -eq $span -or $null -eq $span.Value) { return $null }
        $batchOnly++
        $batchRefMs += [double]$span.Value
      }
    }
  }
  return [ordered]@{
    refitCascadeFrames = $refits
    referencesOnlyCascadeFrames = $batchOnly
    referencesOnlyPercent = if ($refits -gt 0) { 100.0 * $batchOnly / $refits } else { $null }
    referencesOnlyRefMsPerFrame = $batchRefMs / $GpuFrames.Count
  }
}

function Read-ProfilerTrace {
  param([Parameter(Mandatory = $true)][string]$Path)

  $resolved = (Resolve-Path -LiteralPath $Path).Path
  $events = [Collections.Generic.List[object]]::new()
  $lineNumber = 0
  foreach ($line in [IO.File]::ReadLines($resolved)) {
    $lineNumber++
    if ([string]::IsNullOrWhiteSpace($line)) {
      continue
    }

    try {
      $events.Add(($line | ConvertFrom-Json))
    }
    catch {
      throw "Trace '$resolved' line $lineNumber is not a JSON object: $($_.Exception.Message)"
    }
  }

  $sessions = @($events | ForEach-Object { [string](Get-OptionalProperty $_ 'sessionId') } | Sort-Object -Unique)
  if ($sessions.Count -ne 1) {
    throw ("Trace '$resolved' holds $($sessions.Count) profiler sessions; give every run its own " +
      '--profile-jsonl path (the trace appends).')
  }

  $startup = @($events | Where-Object { $_.event -eq 'startup' })
  if ($startup.Count -ne 1) {
    throw "Trace '$resolved' has $($startup.Count) startup events; expected one."
  }

  $windowStarts = @($events | Where-Object {
      $_.event -eq 'profile-window' -and (Get-OptionalProperty $_ 'phase') -eq 'start'
    })
  if ($windowStarts.Count -ne 1) {
    throw ("Trace '$resolved' has $($windowStarts.Count) profile-window start events; the comparer scores settled " +
      'live profiles (--profile-settle-timeout-seconds) only.')
  }
  Assert-RequiredProperties $windowStarts[0] @('firstScoredFrame') "profile-window start in '$resolved'"
  $firstScoredFrame = [long]$windowStarts[0].firstScoredFrame

  $aggregates = @($events | Where-Object {
      $_.event -eq 'frame-aggregate' -and [long](Get-OptionalProperty $_ 'lastFrame') -ge $firstScoredFrame
    })
  if ($aggregates.Count -eq 0) {
    throw "Trace '$resolved' has no scored frame-aggregate events."
  }

  $previousLastFrame = $firstScoredFrame - 1
  foreach ($aggregate in $aggregates) {
    Assert-RequiredProperties $aggregate (@(
        'lastFrame', 'frames', 'frameAvgMs', 'frameMedianMs', 'frameP99Ms', 'fpsOnePercentLow',
        'viewportWidth', 'viewportHeight', 'renderDistanceCells') + $workloadFields) `
      "frame-aggregate in '$resolved'"
    if ([long]$aggregate.frames -le 0) {
      throw "Trace '$resolved' has a scored aggregate with no frames."
    }
    $expectedLastFrame = $previousLastFrame + [long]$aggregate.frames
    if ([long]$aggregate.lastFrame -ne $expectedLastFrame) {
      throw ("Trace '$resolved' has a scored aggregate frame gap: lastFrame=$($aggregate.lastFrame), " +
        "expected $expectedLastFrame.")
    }
    $previousLastFrame = [long]$aggregate.lastFrame
    foreach ($field in @('viewportWidth', 'viewportHeight', 'renderDistanceCells')) {
      if (-not [object]::Equals([string]$aggregate.$field, [string]$aggregates[0].$field)) {
        throw "Trace '$resolved' changes $field inside its scored window."
      }
    }
  }

  $frameCount = [long](($aggregates | Measure-Object frames -Sum).Sum)
  $wallMilliseconds = [double](($aggregates | ForEach-Object { [double]$_.frameAvgMs * [double]$_.frames } |
      Measure-Object -Sum).Sum)
  $lastScoredFrame = [long]$aggregates[-1].lastFrame

  $gpuFrames = @($events | Where-Object {
      $_.event -eq 'gpu-frame' -and [long](Get-OptionalProperty $_ 'frame') -ge $firstScoredFrame -and
      [long](Get-OptionalProperty $_ 'frame') -le $lastScoredFrame
    })
  $gpuComplete = $gpuFrames.Count -eq $frameCount

  $sceneLoadEvents = @($events | Where-Object { $_.event -eq 'scene-load' })
  $dataLoaded = @($sceneLoadEvents | Where-Object { (Get-OptionalProperty $_ 'milestone') -eq 'data-loaded' })
  $summaries = @($sceneLoadEvents | Where-Object { (Get-OptionalProperty $_ 'milestone') -eq 'summary' })
  if ($summaries.Count -gt 1) {
    throw "Trace '$resolved' has $($summaries.Count) scene-load summaries; expected at most one."
  }
  $sceneLoadSummary = if ($summaries.Count -eq 1) { $summaries[0] } else { $null }
  $sceneLoadComplete = $null -ne $sceneLoadSummary -and (Get-OptionalProperty $sceneLoadSummary 'complete') -eq $true

  $workload = [ordered]@{}
  foreach ($field in $workloadFields) {
    $workload[$field] = Get-FrameWeightedMean -Aggregates $aggregates -Name $field
  }

  $memoryEvents = @($events | Where-Object {
      $null -ne (Get-OptionalProperty $_ 'processPrivateBytes') -or
      $null -ne (Get-OptionalProperty $_ 'processPeakPagefileBytes')
    })
  $metrics = [ordered]@{
    averageFps = if ($wallMilliseconds -gt 0) { 1000.0 * $frameCount / $wallMilliseconds } else { $null }
    frameP50Ms = Get-FrameWeightedMean -Aggregates $aggregates -Name 'frameMedianMs'
    frameP99Ms = Get-FrameWeightedMean -Aggregates $aggregates -Name 'frameP99Ms'
    fpsOnePercentLow = Get-FrameWeightedMean -Aggregates $aggregates -Name 'fpsOnePercentLow'
    renderBodyAvgMs = Get-FrameWeightedMean -Aggregates $aggregates -Name 'renderBodyAvgMs'
    refsOpaqueSubmitAvgMs = Get-FrameWeightedMean -Aggregates $aggregates -Name 'refsOpaqueSubmitAvgMs'
    refsBatchBuildAvgMs = Get-FrameWeightedMean -Aggregates $aggregates -Name 'refsBatchBuildAvgMs'
    gpuFrameMs = if ($gpuComplete -and $frameCount -gt 0) { Get-SessionMean -Events $gpuFrames -Name 'gpuFrameMs' } else { $null }
    gpuReferencesMs = if ($gpuComplete -and $frameCount -gt 0) { Get-SessionMean -Events $gpuFrames -Name 'gpuReferencesMs' } else { $null }
    loadTimeMs = if ($sceneLoadComplete) { Get-OptionalProperty $sceneLoadSummary 'dataLoadToStreamingQuiescentMs' } else { $null }
    dataLoadToDataLoadedMs = if ($sceneLoadComplete) { Get-OptionalProperty $sceneLoadSummary 'dataLoadToDataLoadedMs' } else { $null }
    dataLoadToCellGridBuiltMs = if ($sceneLoadComplete) { Get-OptionalProperty $sceneLoadSummary 'dataLoadToCellGridBuiltMs' } else { $null }
    dataLoadToFirstPresentedFrameMs = if ($sceneLoadComplete) { Get-OptionalProperty $sceneLoadSummary 'dataLoadToFirstPresentedFrameMs' } else { $null }
    peakPrivateBytes = if ($memoryEvents.Count -gt 0) { Get-SessionMaximum -Events $memoryEvents -Names @('processPrivateBytes', 'processPeakPagefileBytes') } else { $null }
    peakWorkingSetBytes = Get-SessionMaximum -Events @($events) -Names @('processPeakWorkingSetBytes', 'processWorkingSetBytes')
    peakManagedHeapBytes = Get-SessionMaximum -Events @($events) -Names @('managedHeapBytes')
    vramPeakUsedMb = Get-SessionMaximum -Events $aggregates -Names @('vramPeakUsedMb')
    persistentDescriptorsPeak = Get-SessionMaximum -Events $aggregates -Names @('persistentDescriptors')
    processMemorySampleMicrosecondsMean = Get-SessionMean -Events @($events) -Name 'processMemorySampleMicroseconds'
  }

  $profileEndCaptures = @($events | Where-Object { $_.event -eq 'profile-end-capture' })

  return [pscustomobject][ordered]@{
    Path = $resolved
    Sha256 = (Get-FileHash -LiteralPath $resolved -Algorithm SHA256).Hash
    SessionId = $sessions[0]
    Game = if ($dataLoaded.Count -gt 0) { [string](Get-OptionalProperty $dataLoaded[0] 'game') } else { $null }
    Worldspace = if ($null -ne $sceneLoadSummary) { Get-OptionalProperty $sceneLoadSummary 'worldspaceEditorId' } else { $null }
    Interior = if ($null -ne $sceneLoadSummary) { Get-OptionalProperty $sceneLoadSummary 'interior' } else { $null }
    ViewportWidth = [int]$aggregates[0].viewportWidth
    ViewportHeight = [int]$aggregates[0].viewportHeight
    RenderDistanceCells = [double]$aggregates[0].renderDistanceCells
    FirstScoredFrame = $firstScoredFrame
    LastScoredFrame = $lastScoredFrame
    AggregateCount = $aggregates.Count
    Frames = $frameCount
    GpuFrameRows = $gpuFrames.Count
    ShadowRefits = if ($gpuComplete -and $frameCount -gt 0) { Get-ShadowRefitSummary $gpuFrames } else { $null }
    SceneLoadSummary = $sceneLoadSummary
    Configuration = ConvertTo-ConfigurationMap -Startup $startup[0]
    Workload = $workload
    Metrics = $metrics
    ProfileEndCaptures = $profileEndCaptures
  }
}

function Get-ProfileEndCaptureEvidence {
  param([Parameter(Mandatory = $true)]$Run)

  if ($Run.ProfileEndCaptures.Count -ne 1) {
    throw ("Pixel parity needs exactly one profile-end-capture event per run; '$($Run.Path)' has " +
      "$($Run.ProfileEndCaptures.Count) (run with --profile-end-capture).")
  }
  $capture = $Run.ProfileEndCaptures[0]
  if ((Get-OptionalProperty $capture 'success') -ne $true) {
    throw "Profile-end capture failed in '$($Run.Path)': $(Get-OptionalProperty $capture 'error')"
  }
  Assert-RequiredProperties -Object $capture -Names @(
    'path', 'pixelWidth', 'pixelHeight', 'pixelFormat', 'pixelByteCount',
    'pixelSha256', 'pngSha256', 'animationClockSeconds', 'scoringEndFrame', 'timestamp'
  ) -Context "profile-end capture in '$($Run.Path)'"

  $capturePath = [IO.Path]::GetFullPath([string]$capture.path)
  $allowedPrefix = $allowedArtifactRoot.TrimEnd(
    [IO.Path]::DirectorySeparatorChar,
    [IO.Path]::AltDirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
  if (-not $capturePath.StartsWith($allowedPrefix, [StringComparison]::OrdinalIgnoreCase)) {
    throw "Profile-end capture is outside '$allowedArtifactRoot': $capturePath"
  }
  if (-not (Test-Path -LiteralPath $capturePath -PathType Leaf)) {
    throw "Profile-end capture is missing: $capturePath"
  }

  $pixelWidth = [int]$capture.pixelWidth
  $pixelHeight = [int]$capture.pixelHeight
  $pixelByteCount = [long]$capture.pixelByteCount
  if ($pixelWidth -le 0 -or $pixelHeight -le 0 -or
      $pixelByteCount -ne ([long]$pixelWidth * $pixelHeight * 4) -or
      [string]$capture.pixelFormat -ne 'BGRA8') {
    throw "Profile-end capture has an invalid BGRA8 extent in '$($Run.Path)'."
  }

  $pixelSha256 = ([string]$capture.pixelSha256).ToUpperInvariant()
  $pngSha256 = ([string]$capture.pngSha256).ToUpperInvariant()
  if ($pixelSha256 -notmatch '^[0-9A-F]{64}$' -or $pngSha256 -notmatch '^[0-9A-F]{64}$') {
    throw "Profile-end capture has an invalid SHA-256 in '$($Run.Path)'."
  }
  $actualPngSha256 = (Get-FileHash -LiteralPath $capturePath -Algorithm SHA256).Hash
  if (-not [string]::Equals($actualPngSha256, $pngSha256, [StringComparison]::OrdinalIgnoreCase)) {
    throw "Profile-end capture PNG hash differs from '$($Run.Path)'."
  }

  $animationClockSeconds = [double]$capture.animationClockSeconds
  if (-not [double]::IsFinite($animationClockSeconds) -or $animationClockSeconds -lt 0 -or
      [long]$capture.scoringEndFrame -le 0) {
    throw "Profile-end capture timing evidence is invalid in '$($Run.Path)'."
  }
  $timestamp = $capture.timestamp
  try { [DateTimeOffset]$timestamp | Out-Null } catch {
    throw "Profile-end capture timestamp is invalid in '$($Run.Path)'."
  }

  return [pscustomobject][ordered]@{
    trace = $Run.Path
    sessionId = $Run.SessionId
    path = $capturePath
    pixelWidth = $pixelWidth
    pixelHeight = $pixelHeight
    pixelFormat = 'BGRA8'
    pixelByteCount = $pixelByteCount
    pixelSha256 = $pixelSha256
    pngSha256 = $pngSha256
    animationClockSeconds = $animationClockSeconds
    scoringEndFrame = [long]$capture.scoringEndFrame
    timestamp = if ($timestamp -is [datetime]) {
      $timestamp.ToString('O', [Globalization.CultureInfo]::InvariantCulture)
    }
    else {
      [string]$timestamp
    }
  }
}

function Assert-SameProfileFamily {
  param(
    [Parameter(Mandatory = $true)][object[]]$Runs,
    [Parameter(Mandatory = $true)]$Baseline
  )

  foreach ($run in $Runs) {
    foreach ($property in @('Game', 'Worldspace', 'Interior', 'ViewportWidth', 'ViewportHeight', 'RenderDistanceCells')) {
      if (-not [string]::Equals([string]$run.$property, [string]$Baseline.$property, [StringComparison]::Ordinal)) {
        throw ("$property mismatch: '$($Baseline.Path)' has '$($Baseline.$property)', " +
          "'$($run.Path)' has '$($run.$property)'.")
      }
    }
  }
}

function Assert-ComparableConfiguration {
  param(
    [Parameter(Mandatory = $true)][object[]]$Runs,
    [Parameter(Mandatory = $true)]$Baseline,
    [Parameter(Mandatory = $true)][AllowEmptyCollection()][Collections.Generic.HashSet[string]]$Allowed
  )

  $baselineConfiguration = $Baseline.Configuration
  foreach ($run in $Runs) {
    $configuration = $run.Configuration
    $keys = @($baselineConfiguration.Keys) + @($configuration.Keys) | Sort-Object -Unique
    foreach ($key in $keys) {
      if ($Allowed.Contains([string]$key)) {
        continue
      }

      $baselineValue = if ($baselineConfiguration.Contains($key)) {
        $baselineConfiguration[$key] | ConvertTo-Json -Depth 8 -Compress
      }
      else {
        '<absent>'
      }
      $runValue = if ($configuration.Contains($key)) {
        $configuration[$key] | ConvertTo-Json -Depth 8 -Compress
      }
      else {
        '<absent>'
      }
      if (-not [string]::Equals($baselineValue, $runValue, [StringComparison]::Ordinal)) {
        throw ("Configuration mismatch for '$key': '$($Baseline.Path)'=$baselineValue, " +
          "'$($run.Path)'=$runValue. Add only the intentional A/B knob to -AllowedConfigurationDifference.")
      }
    }
  }
}

function Assert-ComparableWorkload {
  param(
    [Parameter(Mandatory = $true)][object[]]$Runs,
    [Parameter(Mandatory = $true)]$Baseline,
    [Parameter(Mandatory = $true)][double]$RelativeTolerance,
    [Parameter(Mandatory = $true)][double]$AbsoluteTolerance
  )

  foreach ($run in $Runs) {
    foreach ($key in $workloadFields) {
      $baselineValue = $Baseline.Workload[$key]
      $runValue = $run.Workload[$key]
      if ($null -eq $baselineValue -or $null -eq $runValue) {
        throw "Workload fingerprint field '$key' is missing from '$($run.Path)' or '$($Baseline.Path)'."
      }

      $baselineNumber = [double]$baselineValue
      $runNumber = [double]$runValue
      $allowedDelta = [Math]::Max(
        $AbsoluteTolerance,
        [Math]::Max(1.0, [Math]::Abs($baselineNumber)) * $RelativeTolerance)
      if ([Math]::Abs($runNumber - $baselineNumber) -gt $allowedDelta) {
        throw ("Workload mismatch for '$key': '$($Baseline.Path)'=$baselineNumber, " +
          "'$($run.Path)'=$runNumber (allowed delta $allowedDelta).")
      }
    }
  }
}

function New-PairedRuns {
  param(
    [Parameter(Mandatory = $true)][object[]]$ControlRuns,
    [Parameter(Mandatory = $true)][object[]]$CandidateRuns,
    [string[]]$ChronologicalTracePaths = @(),
    [switch]$RequireAlternatingOrder
  )

  $lookup = [Collections.Generic.Dictionary[string, object]]::new([StringComparer]::OrdinalIgnoreCase)
  if ($RequireAlternatingOrder -and $ChronologicalTracePaths.Count -eq 0) {
    throw 'RequireAlternatingPairOrder requires RecordedRunOrder.'
  }
  foreach ($entry in @(
      @($ControlRuns | ForEach-Object { [pscustomobject]@{ Run = $_; Arm = 'control' } }) +
      @($CandidateRuns | ForEach-Object { [pscustomobject]@{ Run = $_; Arm = 'candidate' } }))) {
    if ($lookup.ContainsKey($entry.Run.Path)) {
      throw "A trace was supplied more than once or in both arms: $($entry.Run.Path)"
    }
    $lookup.Add($entry.Run.Path, $entry)
  }

  if ($ChronologicalTracePaths.Count -eq 0) {
    if ($ControlRuns.Count -ne $CandidateRuns.Count) {
      return @()
    }

    return @(
      for ($index = 0; $index -lt $ControlRuns.Count; $index++) {
        [pscustomobject]@{
          Pair = $index + 1
          Order = 'unrecorded'
          Control = $ControlRuns[$index]
          Candidate = $CandidateRuns[$index]
        }
      }
    )
  }

  if ($ControlRuns.Count -ne $CandidateRuns.Count) {
    throw 'Recorded paired order requires equal control and candidate run counts.'
  }
  if ($ChronologicalTracePaths.Count -ne $lookup.Count) {
    throw ("RecordedRunOrder contains $($ChronologicalTracePaths.Count) entries, " +
      "but the two arms contain $($lookup.Count) distinct traces.")
  }
  if (($ChronologicalTracePaths.Count % 2) -ne 0) {
    throw 'RecordedRunOrder must contain consecutive two-run pairs.'
  }

  $orderedEntries = [Collections.Generic.List[object]]::new()
  $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
  foreach ($path in $ChronologicalTracePaths) {
    $resolvedPath = (Resolve-Path -LiteralPath $path).Path
    if (-not $lookup.ContainsKey($resolvedPath)) {
      throw "RecordedRunOrder contains a trace that is absent from both arms: $resolvedPath"
    }
    if (-not $seen.Add($resolvedPath)) {
      throw "RecordedRunOrder repeats a trace: $resolvedPath"
    }
    $orderedEntries.Add($lookup[$resolvedPath])
  }

  $pairs = [Collections.Generic.List[object]]::new()
  for ($offset = 0; $offset -lt $orderedEntries.Count; $offset += 2) {
    $first = $orderedEntries[$offset]
    $second = $orderedEntries[$offset + 1]
    $pairNumber = [int]($offset / 2) + 1
    if ([string]::Equals($first.Arm, $second.Arm, [StringComparison]::Ordinal)) {
      throw "Recorded pair $pairNumber contains two '$($first.Arm)' runs."
    }

    $order = if ($first.Arm -eq 'control') { 'AB' } else { 'BA' }
    if ($RequireAlternatingOrder) {
      $expectedOrder = if (($pairNumber % 2) -eq 1) { 'AB' } else { 'BA' }
      if ($order -ne $expectedOrder) {
        throw "Recorded pair $pairNumber has order $order; expected $expectedOrder."
      }
    }

    $pairs.Add([pscustomobject]@{
        Pair = $pairNumber
        Order = $order
        Control = if ($first.Arm -eq 'control') { $first.Run } else { $second.Run }
        Candidate = if ($first.Arm -eq 'candidate') { $first.Run } else { $second.Run }
      })
  }

  return $pairs.ToArray()
}

function Get-Median {
  param([Parameter(Mandatory = $true)][double[]]$Values)

  $sorted = @($Values | Sort-Object)
  $count = $sorted.Count
  $middle = [int][Math]::Floor($count / 2)
  if (($count % 2) -eq 1) {
    return [double]$sorted[$middle]
  }

  return ([double]$sorted[$middle - 1] + [double]$sorted[$middle]) / 2.0
}

function Get-ValueStatistics {
  param([Parameter(Mandatory = $true)][AllowEmptyCollection()][double[]]$Values)

  if ($Values.Count -eq 0) {
    return $null
  }

  $mean = ($Values | Measure-Object -Average).Average
  $standardDeviation = $null
  if ($Values.Count -gt 1) {
    $sumSquares = 0.0
    foreach ($value in $Values) {
      $sumSquares += [Math]::Pow($value - $mean, 2.0)
    }

    $standardDeviation = [Math]::Sqrt($sumSquares / ($Values.Count - 1))
  }

  return [ordered]@{
    count = $Values.Count
    mean = $mean
    median = Get-Median -Values $Values
    sampleStandardDeviation = $standardDeviation
    minimum = ($Values | Measure-Object -Minimum).Minimum
    maximum = ($Values | Measure-Object -Maximum).Maximum
    values = @($Values)
  }
}

function Get-ArmStatistics {
  param(
    [Parameter(Mandatory = $true)][object[]]$Runs,
    [Parameter(Mandatory = $true)][string]$Name
  )

  $values = [Collections.Generic.List[double]]::new()
  foreach ($run in $Runs) {
    $value = $run.Metrics[$Name]
    if ($null -eq $value) {
      return $null
    }

    $values.Add([double]$value)
  }

  return Get-ValueStatistics -Values $values.ToArray()
}

function Get-PairedStatistics {
  param(
    [Parameter(Mandatory = $true)][AllowEmptyCollection()][object[]]$Pairs,
    [Parameter(Mandatory = $true)][string]$Name
  )

  if ($Pairs.Count -eq 0) {
    return $null
  }

  $deltas = [Collections.Generic.List[double]]::new()
  $percentDeltas = [Collections.Generic.List[double]]::new()
  $percentAvailable = $true
  $pairValues = [Collections.Generic.List[object]]::new()
  foreach ($pair in $Pairs) {
    $controlValue = $pair.Control.Metrics[$Name]
    $candidateValue = $pair.Candidate.Metrics[$Name]
    if ($null -eq $controlValue -or $null -eq $candidateValue) {
      return $null
    }

    $controlNumber = [double]$controlValue
    $candidateNumber = [double]$candidateValue
    $delta = $candidateNumber - $controlNumber
    $percentDelta = if ([Math]::Abs($controlNumber) -gt 1e-12) {
      100.0 * $delta / $controlNumber
    }
    else {
      $percentAvailable = $false
      $null
    }
    $deltas.Add($delta)
    if ($null -ne $percentDelta) {
      $percentDeltas.Add([double]$percentDelta)
    }
    $pairValues.Add([pscustomobject][ordered]@{
        pair = $pair.Pair
        order = $pair.Order
        controlTrace = $pair.Control.Path
        candidateTrace = $pair.Candidate.Path
        control = $controlNumber
        candidate = $candidateNumber
        candidateMinusControl = $delta
        candidateMinusControlPercent = $percentDelta
      })
  }

  return [ordered]@{
    count = $Pairs.Count
    pairing = if ($Pairs[0].Order -eq 'unrecorded') { 'arm-input-index' } else { 'recorded-consecutive-pairs' }
    candidateMinusControl = Get-ValueStatistics -Values $deltas.ToArray()
    candidateMinusControlPercent = if ($percentAvailable) {
      Get-ValueStatistics -Values $percentDeltas.ToArray()
    }
    else {
      $null
    }
    pairs = $pairValues.ToArray()
  }
}

function Get-GateVerdict {
  param(
    [Parameter(Mandatory = $true)]$Definition,
    [AllowNull()]$Control,
    [AllowNull()]$Candidate
  )

  $verdict = [ordered]@{
    check = $Definition.Check
    better = $Definition.Better
    limitPercent = $Definition.LimitPercent
    requireWithinNoise = $Definition.RequireWithinNoise
    controlMedian = $null
    candidateMedian = $null
    candidateMinusControl = $null
    candidateMinusControlPercent = $null
    controlNoise = $null
    regression = $null
    withinLimit = $null
    withinNoise = $null
    verdict = 'unavailable'
  }
  if ($null -eq $Control -or $null -eq $Candidate) {
    return $verdict
  }

  $controlMedian = [double]$Control.median
  $candidateMedian = [double]$Candidate.median
  $verdict.controlMedian = $controlMedian
  $verdict.candidateMedian = $candidateMedian
  if ([Math]::Abs($controlMedian) -le 1e-12) {
    return $verdict
  }

  $delta = $candidateMedian - $controlMedian
  $deltaPercent = 100.0 * $delta / $controlMedian
  $noise = [double]$Control.maximum - [double]$Control.minimum
  # How far the candidate moved in the bad direction (negative when it improved).
  $regression = if ($Definition.Better -eq 'lower') { $delta } else { -$delta }
  $withinLimit = if ($Definition.Better -eq 'lower') {
    $deltaPercent -le $Definition.LimitPercent
  }
  else {
    $deltaPercent -ge $Definition.LimitPercent
  }
  $withinNoise = $regression -le $noise

  $verdict.candidateMinusControl = $delta
  $verdict.candidateMinusControlPercent = $deltaPercent
  $verdict.controlNoise = $noise
  $verdict.regression = $regression
  $verdict.withinLimit = $withinLimit
  $verdict.withinNoise = $withinNoise
  $verdict.verdict = if ($withinLimit -and ($withinNoise -or -not $Definition.RequireWithinNoise)) {
    'pass'
  }
  else {
    'fail'
  }
  return $verdict
}

$controlRuns = @($ControlTrace | ForEach-Object { Read-ProfilerTrace $_ })
$candidateRuns = @($CandidateTrace | ForEach-Object { Read-ProfilerTrace $_ })
if ($controlRuns.Count -eq 0 -or $candidateRuns.Count -eq 0) {
  throw 'Both control and candidate require at least one trace.'
}
$allRuns = @($controlRuns) + @($candidateRuns)
$baseline = $controlRuns[0]

$allowed = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach ($key in $AllowedConfigurationDifference) {
  [void]$allowed.Add($key)
}

Assert-SameProfileFamily -Runs $allRuns -Baseline $baseline
Assert-ComparableConfiguration -Runs $allRuns -Baseline $baseline -Allowed $allowed
Assert-ComparableWorkload `
  -Runs $allRuns `
  -Baseline $baseline `
  -RelativeTolerance $WorkloadRelativeTolerance `
  -AbsoluteTolerance $WorkloadAbsoluteTolerance

$pixelParityReport = $null
if ($RequirePixelParity) {
  $captureEvidence = @($allRuns | ForEach-Object { Get-ProfileEndCaptureEvidence -Run $_ })
  $baselineCapture = $captureEvidence[0]
  foreach ($capture in $captureEvidence) {
    foreach ($property in @(
        'pixelWidth', 'pixelHeight', 'pixelFormat', 'pixelByteCount',
        'pixelSha256', 'animationClockSeconds')) {
      if (-not [object]::Equals($capture.$property, $baselineCapture.$property)) {
        throw ("Required pixel parity failed for '$property': trace '$($capture.trace)' " +
          "differs from baseline '$($baselineCapture.trace)'.")
      }
    }
  }
  $pixelParityReport = [ordered]@{
    exact = $true
    pixelSha256 = $baselineCapture.pixelSha256
    pixelWidth = $baselineCapture.pixelWidth
    pixelHeight = $baselineCapture.pixelHeight
    pixelFormat = $baselineCapture.pixelFormat
    pixelByteCount = $baselineCapture.pixelByteCount
    animationClockSeconds = $baselineCapture.animationClockSeconds
    runs = $captureEvidence
  }
}

$pairs = @(New-PairedRuns `
    -ControlRuns $controlRuns `
    -CandidateRuns $candidateRuns `
    -ChronologicalTracePaths $RecordedRunOrder `
    -RequireAlternatingOrder:$RequireAlternatingPairOrder)

$runOrderReport = @()
if ($RecordedRunOrder.Count -gt 0) {
  $runLookup = [Collections.Generic.Dictionary[string, object]]::new([StringComparer]::OrdinalIgnoreCase)
  foreach ($run in $controlRuns) {
    $runLookup.Add($run.Path, [pscustomobject]@{ Run = $run; Arm = 'control' })
  }
  foreach ($run in $candidateRuns) {
    $runLookup.Add($run.Path, [pscustomobject]@{ Run = $run; Arm = 'candidate' })
  }
  $runOrderReport = @(
    for ($index = 0; $index -lt $RecordedRunOrder.Count; $index++) {
      $resolvedPath = (Resolve-Path -LiteralPath $RecordedRunOrder[$index]).Path
      $entry = $runLookup[$resolvedPath]
      [pscustomobject][ordered]@{
        ordinal = $index + 1
        pair = [int]([Math]::Floor($index / 2.0)) + 1
        arm = $entry.Arm
        trace = $entry.Run.Path
        sessionId = $entry.Run.SessionId
      }
    }
  )
}

$metricDefinitions = @(
  [pscustomobject]@{ Name = 'averageFps'; Better = 'higher' },
  [pscustomobject]@{ Name = 'frameP50Ms'; Better = 'lower' },
  [pscustomobject]@{ Name = 'frameP99Ms'; Better = 'lower' },
  [pscustomobject]@{ Name = 'fpsOnePercentLow'; Better = 'higher' },
  [pscustomobject]@{ Name = 'renderBodyAvgMs'; Better = 'lower' },
  [pscustomobject]@{ Name = 'refsOpaqueSubmitAvgMs'; Better = 'lower' },
  [pscustomobject]@{ Name = 'refsBatchBuildAvgMs'; Better = 'lower' },
  [pscustomobject]@{ Name = 'gpuFrameMs'; Better = 'lower' },
  [pscustomobject]@{ Name = 'gpuReferencesMs'; Better = 'lower' },
  [pscustomobject]@{ Name = 'loadTimeMs'; Better = 'lower' },
  [pscustomobject]@{ Name = 'dataLoadToDataLoadedMs'; Better = 'lower' },
  [pscustomobject]@{ Name = 'dataLoadToCellGridBuiltMs'; Better = 'lower' },
  [pscustomobject]@{ Name = 'dataLoadToFirstPresentedFrameMs'; Better = 'lower' },
  [pscustomobject]@{ Name = 'peakPrivateBytes'; Better = 'lower' },
  [pscustomobject]@{ Name = 'peakWorkingSetBytes'; Better = 'lower' },
  [pscustomobject]@{ Name = 'peakManagedHeapBytes'; Better = 'lower' },
  [pscustomobject]@{ Name = 'vramPeakUsedMb'; Better = 'lower' },
  [pscustomobject]@{ Name = 'persistentDescriptorsPeak'; Better = 'lower' },
  [pscustomobject]@{ Name = 'processMemorySampleMicrosecondsMean'; Better = 'lower' }
)

$metrics = [ordered]@{}
$armStatistics = @{}
$unavailableMetrics = @()
foreach ($definition in $metricDefinitions) {
  $control = Get-ArmStatistics -Runs $controlRuns -Name $definition.Name
  $candidate = Get-ArmStatistics -Runs $candidateRuns -Name $definition.Name
  $armStatistics[$definition.Name] = [pscustomobject]@{ Control = $control; Candidate = $candidate }
  if ($null -eq $control -or $null -eq $candidate) {
    $unavailableMetrics += $definition.Name
    continue
  }

  $delta = [double]$candidate.mean - [double]$control.mean
  $percentDelta = if ([Math]::Abs([double]$control.mean) -gt 1e-12) {
    100.0 * $delta / [double]$control.mean
  }
  else {
    $null
  }

  $metrics[$definition.Name] = [ordered]@{
    better = $definition.Better
    control = $control
    candidate = $candidate
    candidateMinusControl = $delta
    candidateMinusControlPercent = $percentDelta
    paired = Get-PairedStatistics -Pairs $pairs -Name $definition.Name
  }
}

$gateChecks = [ordered]@{}
foreach ($definition in $gateDefinitions) {
  $statistics = $armStatistics[$definition.Name]
  $gateChecks[$definition.Name] = Get-GateVerdict `
    -Definition $definition `
    -Control $statistics.Control `
    -Candidate $statistics.Candidate
}
$runCountMet = $controlRuns.Count -ge $gateMinimumRunsPerArm -and $candidateRuns.Count -ge $gateMinimumRunsPerArm
$checkVerdicts = @($gateChecks.Values | ForEach-Object { $_.verdict })
$gateVerdict = if ($checkVerdicts -contains 'fail') {
  'fail'
}
elseif ($checkVerdicts -contains 'unavailable' -or -not $runCountMet) {
  'incomplete'
}
else {
  'pass'
}

$warnings = @()
if ($controlRuns.Count -lt 2 -or $candidateRuns.Count -lt 2) {
  $warnings += 'At least two independent runs per arm are required to estimate run-to-run variance.'
}
if (-not $runCountMet) {
  $warnings += "Gate A asks for $gateMinimumRunsPerArm runs per arm; the gate verdict is incomplete until both arms have them."
}
$warnings += 'Deltas are descriptive only; this report does not establish statistical significance or causality.'
if ($RecordedRunOrder.Count -eq 0) {
  $warnings += 'Chronological order was not recorded; paired deltas use the input index within each arm.'
  $warnings += 'Alternate control/candidate run order on the same settled machine before accepting an effect.'
}
foreach ($run in $allRuns) {
  if ($null -eq $run.SceneLoadSummary) {
    $warnings += "Trace '$($run.Path)' has no scene-load summary; its load time is unavailable."
  }
  elseif ($null -eq $run.Metrics['loadTimeMs']) {
    $warnings += "Trace '$($run.Path)' has an incomplete scene-load summary; its load time is unavailable."
  }
}

$allowedConfigurationValues = [ordered]@{}
foreach ($key in $AllowedConfigurationDifference) {
  $allowedConfigurationValues[$key] = [ordered]@{
    control = @($controlRuns | ForEach-Object {
        if ($_.Configuration.Contains($key)) { $_.Configuration[$key] } else { '<absent>' }
      })
    candidate = @($candidateRuns | ForEach-Object {
        if ($_.Configuration.Contains($key)) { $_.Configuration[$key] } else { '<absent>' }
      })
  }
}

function ConvertTo-RunReport {
  param([Parameter(Mandatory = $true)]$Run)

  return [ordered]@{
    trace = $Run.Path
    traceSha256 = $Run.Sha256
    sessionId = $Run.SessionId
    firstScoredFrame = $Run.FirstScoredFrame
    lastScoredFrame = $Run.LastScoredFrame
    aggregates = $Run.AggregateCount
    frames = $Run.Frames
    gpuFrameRows = $Run.GpuFrameRows
    shadowRefits = $Run.ShadowRefits
    metrics = $Run.Metrics
    sceneLoadSummary = $Run.SceneLoadSummary
  }
}

$report = [ordered]@{
  schemaVersion = 3
  input = 'renderer-profiler-jsonl'
  generatedUtc = [DateTime]::UtcNow.ToString('O', [Globalization.CultureInfo]::InvariantCulture)
  descriptiveOnly = $true
  game = $baseline.Game
  worldspace = $baseline.Worldspace
  interior = $baseline.Interior
  viewport = [ordered]@{ width = $baseline.ViewportWidth; height = $baseline.ViewportHeight }
  renderDistanceCells = $baseline.RenderDistanceCells
  armLabels = [ordered]@{
    A = 'control'
    B = 'candidate'
  }
  control = [ordered]@{ runs = @($controlRuns | ForEach-Object { ConvertTo-RunReport $_ }) }
  candidate = [ordered]@{ runs = @($candidateRuns | ForEach-Object { ConvertTo-RunReport $_ }) }
  runOrder = $runOrderReport
  pairOrder = @($pairs | ForEach-Object { $_.Order })
  requireAlternatingPairOrder = [bool]$RequireAlternatingPairOrder
  requirePixelParity = [bool]$RequirePixelParity
  pixelParity = $pixelParityReport
  configuration = $baseline.Configuration
  allowedConfigurationDifferences = $allowedConfigurationValues
  workloadRelativeTolerance = $WorkloadRelativeTolerance
  workloadAbsoluteTolerance = $WorkloadAbsoluteTolerance
  workloadFingerprint = $baseline.Workload
  gateA = [ordered]@{
    source = 'docs/design/bmt-d3d12-renderer-merge-design-20261008.md, section 5.1'
    baseline = 'median of the control runs; noise = control maximum minus minimum'
    minimumRunsPerArm = $gateMinimumRunsPerArm
    runCountMet = $runCountMet
    verdict = $gateVerdict
    checks = $gateChecks
  }
  metrics = $metrics
  unavailableMetrics = $unavailableMetrics
  warnings = $warnings
}

$verdictLine = 'Gate A: {0} ({1})' -f $gateVerdict, (($gateChecks.Keys | ForEach-Object {
      '{0}={1}' -f $_, $gateChecks[$_].verdict
    }) -join ', ')
$json = $report | ConvertTo-Json -Depth 12
if ([string]::IsNullOrWhiteSpace($OutputPath)) {
  Write-Host $verdictLine
  $json
  return
}

$fullOutputPath = if ([IO.Path]::IsPathRooted($OutputPath)) {
  [IO.Path]::GetFullPath($OutputPath)
}
else {
  [IO.Path]::GetFullPath((Join-Path $repoRoot $OutputPath))
}
$allowedArtifactPrefix = $allowedArtifactRoot.TrimEnd(
  [IO.Path]::DirectorySeparatorChar,
  [IO.Path]::AltDirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
if (-not $fullOutputPath.StartsWith($allowedArtifactPrefix, [StringComparison]::OrdinalIgnoreCase)) {
  throw "OutputPath must stay under '$allowedArtifactRoot': $fullOutputPath"
}
if (-not [string]::Equals([IO.Path]::GetExtension($fullOutputPath), '.json', [StringComparison]::OrdinalIgnoreCase)) {
  throw "OutputPath must name a .json report: $fullOutputPath"
}
$outputDirectory = [IO.Path]::GetDirectoryName($fullOutputPath)
if (-not [string]::IsNullOrWhiteSpace($outputDirectory)) {
  [void][IO.Directory]::CreateDirectory($outputDirectory)
}

[IO.File]::WriteAllText($fullOutputPath, $json + [Environment]::NewLine)
Write-Host $verdictLine
Write-Host "A/B comparison report: $fullOutputPath"
