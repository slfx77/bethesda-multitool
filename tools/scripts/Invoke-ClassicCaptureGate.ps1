#Requires -Version 7.0
<#
.SYNOPSIS
  The classic capture parity gate (plan slice B15): captures classic world entries with the Windows build of
  BethesdaMultitool, compares each against an accepted capture, and writes one gate receipt.

.DESCRIPTION
  Comparison run (-AcceptedDirectory given): every accepted capture there (<name>.png beside <name>.png.capture.json) is
  captured again with the request its receipt records: the same data root (or, when that path is gone, the game's
  install found the way the tests find it), entry, size, framing, faithful filtering, hidden layer sets, the fog, the
  Game lens's strength, explicit pose, and the
  named game when the accepted capture did not detect it. The new capture goes to -OutputDirectory under the same name,
  and `render classic-world-compare` scores it against the accepted one: refused when the two are not comparable (entry,
  inputs by SHA-256, budgets, display settings, request, adapter), when a file does not match its receipt, or when the
  accepted image against its own horizontal mirror stays within the tolerance (the chirality control); otherwise exact,
  or within the stated luma tolerance, or failed.

  Baseline run (no -AcceptedDirectory): the eleven gate entries (Arena START, Daggerfall Privateer's Hold, Battlespire
  L1, Redguard START, Shadowkey azra, Oblivion PSP Rhalta_2 of 2007-1-31 twice: from the extracted tree and from the
  UMD image under ..\Media, Fallout: Brotherhood of Steel BAR from the PS2 build and from the Xbox disc's extracted
  tree, the Stormhold camp from its unpacked tree and Dawnstar map 2 from its unpacked tree) are captured at -Size
  into -OutputDirectory and nothing is compared. That directory is a
  candidate accepted set: review it, then pass it as -AcceptedDirectory from then on (see the one-world viewer design,
  section 4.2).

  Captures run one at a time, BelowNormal, each admitted only when commit headroom and free physical memory meet the
  stated floors. The owner's OD-4 ruling (2026-10-14) allows that at any time, the owner at the desk included:
  window-free GPU work at BelowNormal under the memory admission gate, one process at a time. The Windows exe is a
  GUI-subsystem app, so it runs through Start-Process with redirected output (the call operator neither waits for it nor
  captures its output). Nothing outside -OutputDirectory is written.

  Starvation: on a hybrid CPU a BelowNormal process can get no CPU at all while the efficiency cores are busy with
  Normal-priority work (measured on the owner's machine 2026-10-14: a BelowNormal spin loop got 0.00 s of CPU in 4 s,
  the same loop at Normal 2.95 s). A starved process is waiting, not hung, so every child process is sampled for its
  CPU time and for threads in the Ready state (runnable, waiting for a processor). A 30 s window in which the process
  used less than 5% of one core while at least half of the window's samples saw a Ready thread is starved: its time
  does not count against -CaptureTimeoutMinutes, and once starved windows add up to -StarvedLimitMinutes the process is
  stopped and the entry reported as capture-starved (compare-starved for a comparison). A process waiting on the GPU, a
  fence or I/O holds its threads in Wait, not Ready, so a low CPU share alone is never counted. The priority is never
  raised.

  The half-second sampling interval is nominal. This script runs BelowNormal as well, so it starves together with its
  child: while starved it samples only when the scheduler's anti-starvation boost runs it, seconds apart. Windows are
  wall-clock time and the CPU share comes from the process's total processor time, so the accounting stands, but a
  starved window's Ready test then rests on a few samples, and how it behaves under partial contention was not
  measured. The receipt records each process's samples and the fewest in any closed window (minWindowSamples).

  Writes <OutputDirectory>/gate.json (schema bmt-classic-capture-gate-v3): per entry the capture and comparison exit
  codes, CPU and starved seconds, windows and samples, the verdict, whether it was exact, the deltas, the control's
  score and any refusals; the adapters the receipts name and the video controllers' driver versions; the BMT and Shared
  commits and whether either tree has tracked changes; the executable's path, time and digests; the priority class and
  the starvation thresholds. Exit 0 when every entry passed (or, in a baseline run, was captured), 1 otherwise; a usage
  error throws. v2 adds to v1 the starvation fields and the capture-starved and compare-starved statuses; v3 adds each
  candidate's palette light summary (the route's program revision, the programmed materials and every environment's
  id, digest and drawn state, from the capture receipt's paletteLight object).

  Receipts: v3 records explicit fill/source-aspect framing; legacy v1/v2 receipts without a preferred aspect replay
  with --fill-view, while transitional v2 receipts with a positive preferred aspect retain source framing.
  v4 adds request.distanceFade (on, off or none): an off receipt replays with --no-fog; v1 to v3 receipts carry no
  such member and replay without it.
  A v4 receipt may also record request.gameLens (T95), the Game lens's strength (render classic-world --game-lens):
  a finite JSON number above 0 and at most 1, written only for a capture drawn under the lens. Such a receipt replays
  with --game-lens and the strength as its shortest round-trip invariant text ("1", "0.5"); a receipt without the
  member replays without it. 0, a value outside (0, 1], a string, the member in an older receipt, and a lens receipt
  that records distanceFade off or none or fill framing are refused before anything is captured: --game-lens draws a
  Stormhold or Dawnstar scene through its fog's faded copy in the game's own frame, and render classic-world refuses
  it with --no-fog and with --fill-view. Each request of gate.json records gameLens (that text, or null), within the
  gate's report schema v3.
  An accepted set may hold v1
  receipts: the comparer reads a v1 receipt as drawing no palette light program, so an entry whose world now draws
  programs (Redguard's terrain) refuses with category "lighting" until a new baseline is accepted, and every other
  entry stays comparable.

.PARAMETER OutputDirectory
  A new (or empty) directory for this run's captures, comparison reports, process logs and gate.json.

.PARAMETER AcceptedDirectory
  The accepted set: a directory of <name>.png + <name>.png.capture.json, usually an earlier baseline run's output.

.PARAMETER Executable
  The Windows GUI build's BethesdaMultitool.exe. Default: the build output of -AnalyzerProfile under
  src/BethesdaMultitool/bin.

.PARAMETER AnalyzerProfile
  Development (default), Full or Fast: which build output the default executable is taken from.

.PARAMETER Name
  Only the entries with these names (for example arena-start); default every entry.

.PARAMETER EntriesPath
  Baseline run only: a JSON file listing the entries to capture instead of the gate entries, each
  { "Name", "Game", "Entry", "DataRoot" (optional: the game's install is found as for the gate entries), "Width",
  "Height", "Faithful", "Hidden" (layer set ids), "Pose" ("x,y,z,yaw,pitch"), "Profile" (a named game),
  "FillView" (optional boolean, false by default), "NoFog" (optional boolean, false by default; true replays
  --no-fog: a Stormhold or Dawnstar scene without its fog), "GameLens" (optional JSON number, 0 or absent for none;
  above 0 and at most 1 passes --game-lens with that strength; another type or value throws, and so does a strength
  beside a true NoFog or FillView, which render classic-world refuses) }. The owner
  review's refresh runner (tools/owner_review/refresh_evidence.py) passes one entry per call.

.PARAMETER Size
  WIDTHxHEIGHT for a baseline run (default 1920x1080, the smallest capture the owner accepts). A comparison run takes
  each accepted receipt's size.

.PARAMETER DataRoot
  Data roots by game (Arena, Daggerfall, Battlespire, Redguard, Shadowkey, OblivionPsp, BosPs2, BosXbox, Stormhold, Dawnstar) or by entry name (for example
  oblivionpsp-rhalta2-umd), overriding both the accepted receipts' and the default resolution; an entry name wins over
  its game. A game key never applies to an entry that captures an image (Media): both Oblivion PSP entries share the
  game, and their inputs compare equal by relative path and digest, so a game key would turn the image capture into a
  tree capture unseen. Key such an entry by its name. The two Brotherhood of Steel entries (bos-map-layers) resolve by
  the keys BosPs2 and BosXbox in a baseline run; a comparison run reads each receipt's profile, FalloutBrotherhoodOfSteel
  for both, so key them by their names there too.

.PARAMETER CaptureTimeoutMinutes
  The longest one capture may run, starved windows not counted (default 20).

.PARAMETER StarvedLimitMinutes
  The longest a capture or comparison may sit starved of CPU before it is stopped and reported (default 120, as the
  admission timeout).

.EXAMPLE
  pwsh -NoProfile -File tools/scripts/Invoke-ClassicCaptureGate.ps1 -OutputDirectory TestOutput/classic-capture-baseline-20261010

.EXAMPLE
  pwsh -NoProfile -File tools/scripts/Invoke-ClassicCaptureGate.ps1 `
    -AcceptedDirectory TestOutput/classic-capture-baseline-20261010 -OutputDirectory TestOutput/my-package/gate
#>
[CmdletBinding()]
param(
  [Parameter(Mandatory = $true)]
  [ValidateNotNullOrEmpty()]
  [string]$OutputDirectory,

  [string]$AcceptedDirectory = '',

  [string]$Executable = '',

  [ValidateSet('Development', 'Full', 'Fast')]
  [string]$AnalyzerProfile = 'Development',

  [string[]]$Name = @(),

  [string]$EntriesPath = '',

  [ValidatePattern('^\d+x\d+$')]
  [string]$Size = '1920x1080',

  [hashtable]$DataRoot = @{},

  [ValidateRange(1, 240)]
  [int]$CaptureTimeoutMinutes = 20,

  [ValidateRange(0.0, 1024.0)]
  [double]$MinimumCommitHeadroomGB = 4.0,

  [ValidateRange(0.0, 1024.0)]
  [double]$MinimumPhysicalGB = 1.0,

  [ValidateRange(1, 1440)]
  [int]$AdmissionTimeoutMinutes = 120,

  [ValidateRange(1, 1440)]
  [int]$StarvedLimitMinutes = 120
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$invariant = [Globalization.CultureInfo]::InvariantCulture
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$gateSchema = 'bmt-classic-capture-gate-v3'
$receiptSchemas = @('bmt-classic-world-native-capture-v4', 'bmt-classic-world-native-capture-v3', 'bmt-classic-world-native-capture-v2', 'bmt-classic-world-native-capture-v1')
$receiptSuffix = '.png.capture.json'

# Starvation accounting (see .DESCRIPTION): the window length, and the CPU share in cores below which a window whose
# samples mostly saw a Ready thread counts as starved.
$starvationWindowSeconds = 30.0
$starvedCpuShare = 0.05

# The gate's eleven entries, one per classic 3D game, the Oblivion PSP zone twice and Brotherhood of Steel's BAR once per
# console; the data root is what earlier captures passed (an install root the classic locator detects), relative to a
# Steam library or, for Shadowkey, Oblivion PSP, Brotherhood of Steel, Stormhold and Dawnstar, to the repository's Sample/Builds. An entry naming Media captures that image under ..\Media\<build>
# instead (psp-zone-export: the image root hashes its markers inside the image).
$gateEntries = @(
  [pscustomobject]@{ Name = 'arena-start'; Game = 'Arena'; Entry = 'arena/mif/START.MIF'; Media = $null },
  [pscustomobject]@{ Name = 'daggerfall-privateers-hold'; Game = 'Daggerfall'; Entry = 'daggerfall/location/17/179/dungeon'; Media = $null },
  [pscustomobject]@{ Name = 'battlespire-l1'; Game = 'Battlespire'; Entry = 'battlespire/level/L1'; Media = $null },
  [pscustomobject]@{ Name = 'redguard-start'; Game = 'Redguard'; Entry = 'redguard/map/START'; Media = $null },
  [pscustomobject]@{ Name = 'shadowkey-azra'; Game = 'Shadowkey'; Entry = 'shadowkey/zone/azra'; Media = $null },
  # BEGIN psp-zone-export gate entries
  [pscustomobject]@{ Name = 'oblivionpsp-rhalta2'; Game = 'OblivionPsp'; Entry = 'oblivion-psp/zone/rhalta_2'; Media = $null },
  [pscustomobject]@{ Name = 'oblivionpsp-rhalta2-umd'; Game = 'OblivionPsp'; Entry = 'oblivion-psp/zone/rhalta_2'; Media = 'iND-TESTO310107.chd' }
  # END psp-zone-export gate entries
  # BEGIN bos-map-layers gate entries
  [pscustomobject]@{ Name = 'bos-ps2-bar'; Game = 'BosPs2'; Entry = 'bos/level/data/c1/bar'; Media = $null },
  [pscustomobject]@{ Name = 'bos-xbox-bar'; Game = 'BosXbox'; Entry = 'bos/level/resx/c1/bar'; Media = $null }
  # END bos-map-layers gate entries
  # BEGIN travels-3d gate entries
  [pscustomobject]@{ Name = 'stormhold-camp'; Game = 'Stormhold'; Entry = 'travels/dungeon/1'; Media = $null },
  [pscustomobject]@{ Name = 'dawnstar-map2'; Game = 'Dawnstar'; Entry = 'travels/dungeon/2'; Media = $null }
  # END travels-3d gate entries
)
$steamRelativeRoots = @{
  Arena = 'The Elder Scrolls Arena\ARENA'
  Daggerfall = 'The Elder Scrolls Daggerfall\DF\DAGGER'
  Battlespire = 'An Elder Scrolls Legend Battlespire'
  Redguard = 'The Elder Scrolls Adventures Redguard\Redguard'
}
$shadowkeyBuilds = @(
  'The Elder Scrolls Travels - Shadowkey (2004-10-27, N-Gage - Final)',
  'The Elder Scrolls Travels - Shadowkey (N-Gage - Final)'
)
# BEGIN psp-zone-export build
$oblivionPspBuild = 'The Elder Scrolls Travels - Oblivion (2007-1-31, PSP - Prototype)'
# END psp-zone-export build
# BEGIN bos-map-layers builds
# Brotherhood of Steel's install roots under Sample\Builds, as RealAssetPaths.Consoles resolves them: the PS2 build
# folder (SYSTEM.CNF and DATA\) and the Xbox disc's extracted tree (default.xbe and resx\).
$bosBuilds = @{
  BosPs2 = 'Fallout - Brotherhood of Steel (2003-10-1, PS2 - Final)'
  BosXbox = 'Fallout - Brotherhood of Steel (2003-10-4, Xbox - Final)\extracted'
}
# END bos-map-layers builds
# BEGIN travels-3d builds
# The unpacked J2ME trees under Sample\Builds, as the tests' StormholdRoots and DawnstarRoots resolve them.
$travelsBuilds = @{
  Stormhold = 'The Elder Scrolls Travels - Stormhold (J2ME - Final)'
  Dawnstar = 'The Elder Scrolls Travels - Dawnstar (J2ME - Final)'
}
# END travels-3d builds

function Get-OptionalProperty {
  param([AllowNull()]$Object, [Parameter(Mandatory = $true)][string]$Property)

  if ($null -eq $Object) { return $null }
  $member = $Object.PSObject.Properties[$Property]
  if ($null -eq $member) { return $null }
  return $member.Value
}

function Format-JsonNumber {
  param([Parameter(Mandatory = $true)]$Value)

  if ($Value -is [double] -or $Value -is [single]) { return $Value.ToString('R', $invariant) }
  return $Value.ToString($invariant)
}

function Get-ReceiptFillView {
  # Normalize only acknowledged receipt generations. Absence meant full-surface before framing was recorded.
  param([Parameter(Mandatory = $true)]$Receipt)

  if ($Receipt -isnot [pscustomobject]) { throw 'A capture receipt must be an object.' }
  $schemaMember = $Receipt.PSObject.Properties['schema']
  $schema = $null
  if ($null -ne $schemaMember) { $schema = $schemaMember.Value }
  if ($schema -isnot [string] -or $schema -cnotin $receiptSchemas) { throw 'Unknown classic capture receipt schema.' }
  $requestMember = $Receipt.PSObject.Properties['request']
  if ($null -eq $requestMember -or $requestMember.Value -isnot [pscustomobject]) { throw 'A capture receipt requires a request object.' }
  $request = $requestMember.Value
  $preferredMember = $request.PSObject.Properties['preferredAspectRatio']
  $policyMember = $request.PSObject.Properties['framingPolicy']
  $preferred = $null
  $policy = $null
  if ($null -ne $preferredMember) { $preferred = $preferredMember.Value }
  if ($null -ne $policyMember) { $policy = $policyMember.Value }
  $current = $schema -cin @('bmt-classic-world-native-capture-v4', 'bmt-classic-world-native-capture-v3')
  if ($current -and ($null -eq $request.PSObject.Properties['preferredAspectRatio'] -or
      $null -eq $request.PSObject.Properties['aspectRatio'] -or $null -eq $policy)) {
    throw 'A v3 or v4 capture requires framingPolicy, preferredAspectRatio and aspectRatio.'
  }
  foreach ($name in @('preferredAspectRatio', 'aspectRatio')) {
    # Read the member directly: function output would unwrap a malformed one-element JSON array into a scalar.
    $member = $request.PSObject.Properties[$name]
    $value = $null
    if ($null -ne $member) { $value = $member.Value }
    if ($null -eq $value -and $name -eq 'preferredAspectRatio') { continue }
    if (($value -isnot [int] -and $value -isnot [long] -and $value -isnot [double] -and $value -isnot [decimal] -and
        $value -isnot [System.Numerics.BigInteger]) -or
        -not [double]::IsFinite([double]$value) -or [double]$value -le 0) {
      throw "request.$name must be a finite positive JSON number."
    }
    if ($name -eq 'aspectRatio' -and (-not [float]::IsFinite([float]$value) -or [float]$value -le 0)) {
      throw 'request.aspectRatio must be a finite positive Single.'
    }
  }
  $fill = $null -eq $preferred
  if ($null -ne $policyMember) {
    if ($policy -isnot [string] -or ($policy -cne 'fill' -and $policy -cne 'source-aspect')) {
      throw 'request.framingPolicy must be fill or source-aspect.'
    }
    if (($policy -ceq 'fill') -ne $fill) { throw 'The framing policy contradicts request.preferredAspectRatio.' }
  }
  return $fill
}

function Get-ReceiptNoFog {
  # A v4 receipt records request.distanceFade (on, off, none); an older one drew no fade and records none. Runs after
  # Get-ReceiptFillView, which has already refused an unknown schema and a receipt without a request object.
  param([Parameter(Mandatory = $true)]$Receipt)

  $request = $Receipt.PSObject.Properties['request'].Value
  $member = $request.PSObject.Properties['distanceFade']
  if ($Receipt.schema -ceq 'bmt-classic-world-native-capture-v4') {
    if ($null -eq $member -or $member.Value -isnot [string] -or $member.Value -cnotin @('on', 'off', 'none')) {
      throw 'A v4 capture requires request.distanceFade: on, off or none.'
    }
    return $member.Value -ceq 'off'
  }
  if ($null -ne $member) { throw 'Only a v4 capture records request.distanceFade.' }
  return $false
}

function Test-JsonNumber {
  # Whether a value ConvertFrom-Json produced is a JSON number (an integer, a float, or an integer beyond Int64): never
  # a string, a boolean, an array or null. Test it before any comparison, since PowerShell reads $false -eq 0 and
  # '1' -eq 1 as true.
  param([AllowNull()]$Value)

  return ($Value -is [int] -or $Value -is [long] -or $Value -is [double] -or $Value -is [decimal] -or
    $Value -is [System.Numerics.BigInteger])
}

function ConvertTo-GameLensText {
  # A Game lens strength as its --game-lens argument: a JSON number, finite, above 0 and at most 1, written as its
  # shortest round-trip invariant text ("1", "0.5", "0.30000000000000004"). render classic-world parses that text back
  # to the same double, so the replay's receipt records the same strength, and ClassicCaptureReceipt.ReadGameLens
  # reads a recorded strength as the same text. Throws otherwise, naming What.
  param([AllowNull()]$Value, [Parameter(Mandatory = $true)][string]$What)

  if (-not (Test-JsonNumber $Value) -or -not [double]::IsFinite([double]$Value) -or [double]$Value -le 0 -or
      [double]$Value -gt 1) {
    throw "$What must be a finite JSON number above 0 and at most 1."
  }
  return ([double]$Value).ToString('R', $invariant)
}

function Get-ReceiptGameLens {
  # A v4 receipt may record request.gameLens (T95): the Game lens's strength, written only when the capture drew under
  # the lens (render classic-world --game-lens). Returns its --game-lens text (ConvertTo-GameLensText), or null for a
  # receipt without the member: no lens, as every receipt before T95 and every capture without the lens. The lens
  # draws a Stormhold or Dawnstar scene through its fog's faded copy in the game's own frame, and render classic-world
  # refuses --game-lens beside --no-fog and beside --fill-view, so a lens receipt that records distanceFade off or
  # none, or fill framing, cannot be replayed and is refused, as an older receipt that records the member is. Runs after
  # Get-ReceiptFillView and Get-ReceiptNoFog, which have refused an unknown schema, a receipt without a request object
  # and malformed framing and fade members.
  param([Parameter(Mandatory = $true)]$Receipt)

  $request = $Receipt.PSObject.Properties['request'].Value
  $member = $request.PSObject.Properties['gameLens']
  if ($null -eq $member) { return $null }
  if ((Get-OptionalProperty $Receipt 'schema') -cne 'bmt-classic-world-native-capture-v4') {
    throw 'Only a v4 capture records request.gameLens.'
  }
  $strength = ConvertTo-GameLensText $member.Value 'request.gameLens'
  $fade = Get-OptionalProperty $request 'distanceFade'
  if ($fade -isnot [string] -or $fade -cne 'on') {
    throw 'A capture under the Game lens draws its fog: request.distanceFade must be on beside request.gameLens.'
  }
  $policy = Get-OptionalProperty $request 'framingPolicy'
  if ($policy -isnot [string] -or $policy -cne 'source-aspect') {
    throw ('A capture under the Game lens is framed in the game''s view: request.framingPolicy must be ' +
      'source-aspect beside request.gameLens.')
  }
  return $strength
}

function ConvertTo-ProcessArgument {
  # Quotes one argument by the rules CommandLineToArgvW and the .NET runtime parse: backslashes are literal except
  # before a quote, where 2n + 1 backslashes and the quote stand for n backslashes and a literal quote.
  param([Parameter(Mandatory = $true)][AllowEmptyString()][string]$Text)

  if ($Text.Length -gt 0 -and $Text -notmatch '[\s"]') { return $Text }
  $backslash = [char]0x5C
  $quote = [char]0x22
  $builder = [Text.StringBuilder]::new()
  [void]$builder.Append($quote)
  $pending = 0
  foreach ($character in $Text.ToCharArray()) {
    if ($character -eq $backslash) {
      $pending++
      continue
    }

    if ($character -eq $quote) {
      [void]$builder.Append($backslash, 2 * $pending + 1).Append($quote)
    }
    else {
      [void]$builder.Append($backslash, $pending).Append($character)
    }

    $pending = 0
  }

  [void]$builder.Append($backslash, 2 * $pending).Append($quote)
  return $builder.ToString()
}

function Get-SteamLibraryRoots {
  # The same probe as the tests' RealAssetPaths: every fixed drive's usual Steam library locations.
  foreach ($drive in [IO.DriveInfo]::GetDrives()) {
    if ($drive.DriveType -ne [IO.DriveType]::Fixed -or -not $drive.IsReady) { continue }
    $root = $drive.RootDirectory.FullName
    Join-Path $root 'SteamLibrary\steamapps\common'
    Join-Path $root 'SteamLibrary\SteamApps\common'
    Join-Path $root 'Steam\steamapps\common'
    Join-Path $root 'Program Files (x86)\Steam\steamapps\common'
  }
}

function Resolve-GameRoot {
  param([Parameter(Mandatory = $true)][string]$Game)

  if ($DataRoot.ContainsKey($Game)) { return [IO.Path]::GetFullPath([string]$DataRoot[$Game]) }
  if ($Game -eq 'Shadowkey') {
    foreach ($build in $shadowkeyBuilds) {
      $candidate = Join-Path $repoRoot "Sample\Builds\$build\The Elder Scrolls Travels - Shadowkey\system\apps\6R51"
      if (Test-Path -LiteralPath $candidate -PathType Container) { return $candidate }
    }

    return $null
  }

  # BEGIN psp-zone-export game root
  if ($Game -eq 'OblivionPsp') {
    $candidate = Join-Path $repoRoot "Sample\Builds\$oblivionPspBuild"
    if (Test-Path -LiteralPath $candidate -PathType Container) { return $candidate }
    return $null
  }
  # END psp-zone-export game root

  # BEGIN bos-map-layers game root
  if ($bosBuilds.ContainsKey($Game)) {
    $candidate = Join-Path $repoRoot "Sample\Builds\$($bosBuilds[$Game])"
    if (Test-Path -LiteralPath $candidate -PathType Container) { return $candidate }
    return $null
  }
  # END bos-map-layers game root

  # BEGIN travels-3d game root
  if ($travelsBuilds.ContainsKey($Game)) {
    $candidate = Join-Path $repoRoot "Sample\Builds\$($travelsBuilds[$Game])"
    if (Test-Path -LiteralPath $candidate -PathType Container) { return $candidate }
    return $null
  }
  # END travels-3d game root

  $relative = $steamRelativeRoots[$Game]
  if ($null -eq $relative) { return $null }
  foreach ($library in Get-SteamLibraryRoots) {
    $candidate = Join-Path $library $relative
    if (Test-Path -LiteralPath $candidate -PathType Container) { return $candidate }
  }

  return $null
}

# BEGIN psp-zone-export entry root
function Find-GateEntry {
  # The gate entry of a name, or null (an accepted capture named otherwise, or an -EntriesPath entry).
  param([Parameter(Mandatory = $true)][string]$EntryName)

  foreach ($gate in $gateEntries) {
    if ($gate.Name -eq $EntryName) { return $gate }
  }

  return $null
}

function Resolve-EntryRoot {
  # One gate entry's data root: -DataRoot by the entry's name first; an entry naming Media, that image under
  # ..\Media\<build> (a game key never applies to it, see -DataRoot); else the game's root (Resolve-GameRoot).
  param([Parameter(Mandatory = $true)]$Gate)

  if ($DataRoot.ContainsKey($Gate.Name)) { return [IO.Path]::GetFullPath([string]$DataRoot[$Gate.Name]) }
  if ($Gate.Media) {
    $candidate = [IO.Path]::GetFullPath((Join-Path $repoRoot "..\Media\$oblivionPspBuild\$($Gate.Media)"))
    if (Test-Path -LiteralPath $candidate -PathType Leaf) { return $candidate }
    return $null
  }

  return Resolve-GameRoot $Gate.Game
}
# END psp-zone-export entry root

function Get-Memory {
  $system = Get-CimInstance Win32_OperatingSystem -Property FreePhysicalMemory, FreeVirtualMemory
  # FreeVirtualMemory is the commit limit minus the commit charge, in KiB.
  [pscustomobject]@{
    PhysicalGB = [double]$system.FreePhysicalMemory / 1MB
    HeadroomGB = [double]$system.FreeVirtualMemory / 1MB
  }
}

function Wait-Admission {
  $deadline = [DateTime]::UtcNow.AddMinutes($AdmissionTimeoutMinutes)
  while ($true) {
    $memory = Get-Memory
    if ($memory.HeadroomGB -ge $MinimumCommitHeadroomGB -and $memory.PhysicalGB -ge $MinimumPhysicalGB) { return $memory }
    if ([DateTime]::UtcNow -gt $deadline) {
      throw ("No memory admission within $AdmissionTimeoutMinutes minutes (commit headroom " +
        "$([Math]::Round($memory.HeadroomGB, 2)) GB, physical $([Math]::Round($memory.PhysicalGB, 2)) GB).")
    }

    Start-Sleep -Seconds 15
  }
}

function Get-ReadyThreadCount {
  # Threads in the Ready state (runnable, waiting for a processor) in the snapshot the last Refresh took. A thread that
  # waits on the GPU, a fence or I/O is in the Wait state and is not counted.
  param([Parameter(Mandatory = $true)][Diagnostics.Process]$Process)

  $ready = 0
  foreach ($thread in $Process.Threads) {
    if ($thread.ThreadState -eq [Diagnostics.ThreadState]::Ready) { $ready++ }
  }

  return $ready
}

function Invoke-Executable {
  param(
    [Parameter(Mandatory = $true)][string]$Label,
    [Parameter(Mandatory = $true)][string[]]$Arguments,
    [Parameter(Mandatory = $true)][int]$TimeoutMinutes
  )

  $stdout = Join-Path $outputRoot "$Label.out.txt"
  $stderr = Join-Path $outputRoot "$Label.err.txt"
  $commandLine = ($Arguments | ForEach-Object { ConvertTo-ProcessArgument $_ }) -join ' '
  $watch = [Diagnostics.Stopwatch]::StartNew()
  $process = Start-Process -FilePath $exe -ArgumentList $commandLine -NoNewWindow -PassThru `
    -RedirectStandardOutput $stdout -RedirectStandardError $stderr
  $null = $process.Handle
  try { $process.PriorityClass = [Diagnostics.ProcessPriorityClass]::BelowNormal }
  catch { Write-Verbose "Priority unchanged for $Label`: $($_.Exception.Message)" }
  $peak = 0L
  $timedOut = $false
  $starved = $false
  $cpu = [TimeSpan]::Zero
  $starvedSeconds = 0.0
  $starvedWindows = 0
  $windows = 0
  $samples = 0
  $minWindowSamples = $null
  $windowStart = $watch.Elapsed
  $windowCpuStart = $cpu
  $windowSamples = 0
  $windowReadySamples = 0
  while (-not $process.HasExited) {
    # Nominally every half second: this script is BelowNormal too, so while the child starves a sample comes only when
    # the scheduler's anti-starvation boost runs it. The counts go into the receipt so the cadence shows.
    Start-Sleep -Milliseconds 500
    try {
      $process.Refresh()
      $peak = [Math]::Max($peak, $process.PrivateMemorySize64)
      $cpu = $process.TotalProcessorTime
      $samples++
      $windowSamples++
      if ((Get-ReadyThreadCount $process) -gt 0) { $windowReadySamples++ }
    }
    catch { Write-Verbose "No sample for $Label`: $($_.Exception.Message)" }

    # Close a window: starved when the process used under $starvedCpuShare of one core while at least half of the
    # window's samples saw a runnable thread waiting for a processor.
    $windowSeconds = ($watch.Elapsed - $windowStart).TotalSeconds
    if ($windowSeconds -ge $starvationWindowSeconds) {
      $windows++
      $cpuShare = ($cpu - $windowCpuStart).TotalSeconds / $windowSeconds
      if ($windowSamples -gt 0 -and $cpuShare -lt $starvedCpuShare -and (2 * $windowReadySamples) -ge $windowSamples) {
        $starvedWindows++
        $starvedSeconds += $windowSeconds
      }

      if ($null -eq $minWindowSamples -or $windowSamples -lt $minWindowSamples) { $minWindowSamples = $windowSamples }
      $windowStart = $watch.Elapsed
      $windowCpuStart = $cpu
      $windowSamples = 0
      $windowReadySamples = 0
    }

    # Starved time is waiting, not work: it never counts against the timeout and has a limit of its own.
    $starved = $starvedSeconds -gt (60.0 * $StarvedLimitMinutes)
    $timedOut = (-not $starved) -and (($watch.Elapsed.TotalSeconds - $starvedSeconds) -gt (60.0 * $TimeoutMinutes))
    if ($starved -or $timedOut) {
      try { Stop-Process -Id $process.Id -Force } catch { Write-Verbose "Stop failed for $Label`: $($_.Exception.Message)" }
      break
    }
  }

  $process.WaitForExit()
  try { $cpu = $process.TotalProcessorTime }
  catch { Write-Verbose "No final CPU time for $Label`: $($_.Exception.Message)" }
  return [pscustomobject][ordered]@{
    exitCode = if ($timedOut -or $starved) { $null } else { $process.ExitCode }
    timedOut = $timedOut
    starved = $starved
    elapsedSeconds = [Math]::Round($watch.Elapsed.TotalSeconds, 1)
    cpuSeconds = [Math]::Round($cpu.TotalSeconds, 1)
    starvedSeconds = [Math]::Round($starvedSeconds, 1)
    starvedWindows = $starvedWindows
    windows = $windows
    samples = $samples
    minWindowSamples = $minWindowSamples
    peakPrivateBytes = $peak
    commandLine = $commandLine
    stdout = $stdout
    stderr = $stderr
  }
}

function Get-FileIdentity {
  param([Parameter(Mandatory = $true)][string]$Path)

  if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { return $null }
  $item = Get-Item -LiteralPath $Path
  [ordered]@{
    path = $item.FullName
    length = $item.Length
    lastWriteTimeUtc = $item.LastWriteTimeUtc.ToString('o', $invariant)
    sha256 = (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
  }
}

function Get-GitText {
  # One git query's trimmed output, or null when git is missing or the query fails.
  param([Parameter(Mandatory = $true)][string[]]$Arguments)

  try {
    $output = @(& git @Arguments 2>$null)
    if ($LASTEXITCODE -ne 0) { return $null }
    return (($output | Where-Object { $_ }) -join "`n").Trim()
  }
  catch [Management.Automation.CommandNotFoundException] {
    return $null
  }
}

function Get-GitState {
  param([Parameter(Mandatory = $true)][string]$Path)

  $status = Get-GitText @('-C', $Path, 'status', '--porcelain', '--untracked-files=no')
  $changed = @()
  if (-not [string]::IsNullOrEmpty($status)) { $changed = @($status -split "`n") }
  [ordered]@{
    path = $Path
    commit = Get-GitText @('-C', $Path, 'rev-parse', 'HEAD')
    trackedChanges = $changed.Count
    changed = $changed
  }
}

function Get-PlanFromAcceptedSet {
  $receipts = @(Get-ChildItem -LiteralPath $acceptedRoot -File | Where-Object { $_.Name.EndsWith($receiptSuffix, [StringComparison]::OrdinalIgnoreCase) } | Sort-Object Name)
  if ($receipts.Count -eq 0) { throw "No *$receiptSuffix receipts in the accepted set $acceptedRoot." }
  foreach ($file in $receipts) {
    $entryName = $file.Name.Substring(0, $file.Name.Length - $receiptSuffix.Length)
    $receipt = Get-Content -LiteralPath $file.FullName -Raw | ConvertFrom-Json -NoEnumerate
    if ((Get-OptionalProperty $receipt 'schema') -cnotin $receiptSchemas) {
      throw "'$($file.FullName)' is not a $($receiptSchemas -join ' or ') receipt."
    }

    $game = [string]$receipt.profile
    $root = [string](Get-OptionalProperty $receipt 'dataRoot')
    $note = $null
    $gate = Find-GateEntry $entryName
    if ($DataRoot.ContainsKey($entryName)) {
      $root = [IO.Path]::GetFullPath([string]$DataRoot[$entryName])
      $note = 'data root given by -DataRoot for this entry'
    }
    elseif ($DataRoot.ContainsKey($game) -and -not ($null -ne $gate -and $gate.Media)) {
      $root = [IO.Path]::GetFullPath([string]$DataRoot[$game])
      $note = 'data root given by -DataRoot'
    }
    elseif ([string]::IsNullOrWhiteSpace($root) -or -not (Test-Path -LiteralPath $root)) {
      # An accepted image root is a file, so the test takes any existing path; the fallback pairs by entry name.
      $resolved = if ($null -ne $gate) { Resolve-EntryRoot $gate } else { Resolve-GameRoot $game }
      $note = "the accepted data root '$root' is gone; resolved '$resolved'"
      $root = $resolved
    }

    if ($null -ne $gate -and $gate.Media -and $DataRoot.ContainsKey($game) -and -not $DataRoot.ContainsKey($entryName)) {
      $note = (@($note, "-DataRoot names $game, which does not apply to this image entry (key it by '$entryName')") |
          Where-Object { $_ }) -join '; '
    }

    $composition = Get-OptionalProperty $receipt 'composition'
    $pose = Get-OptionalProperty (Get-OptionalProperty $receipt 'camera') 'explicitPose'
    [pscustomobject]@{
      Name = $entryName
      Game = $game
      Entry = [string]$receipt.entry.id
      DataRoot = $root
      DataRootNote = $note
      NamedProfile = if ((Get-OptionalProperty $receipt 'installDetected') -eq $false) { $game } else { $null }
      Width = [int]$receipt.request.width
      Height = [int]$receipt.request.height
      FillView = Get-ReceiptFillView $receipt
      NoFog = Get-ReceiptNoFog $receipt
      GameLens = Get-ReceiptGameLens $receipt
      Faithful = (Get-OptionalProperty $composition 'pointSampledTextures') -eq $true
      Hidden = @(Get-OptionalProperty $composition 'hiddenLayerSets' | Where-Object { $_ })
      Pose = if ($null -eq $pose) { $null } else {
        @('x', 'y', 'z', 'yawDegrees', 'pitchDegrees' | ForEach-Object { Format-JsonNumber $pose.$_ }) -join ','
      }
      AcceptedPng = Join-Path $acceptedRoot "$entryName.png"
    }
  }
}

function Get-BaselinePlan {
  $width, $height = $Size.Split('x') | ForEach-Object { [int]$_ }
  if (-not [string]::IsNullOrWhiteSpace($EntriesPath)) {
    foreach ($entry in @(Get-Content -LiteralPath $EntriesPath -Raw | ConvertFrom-Json)) {
      $root = [string](Get-OptionalProperty $entry 'DataRoot')
      $fillViewMember = $entry.PSObject.Properties['FillView']
      $fillView = $null
      if ($null -ne $fillViewMember) { $fillView = $fillViewMember.Value }
      if ($null -ne $fillView -and $fillView -isnot [bool]) { throw 'An entry FillView must be a boolean.' }
      $noFogMember = $entry.PSObject.Properties['NoFog']
      $noFog = $null
      if ($null -ne $noFogMember) { $noFog = $noFogMember.Value }
      if ($null -ne $noFog -and $noFog -isnot [bool]) { throw 'An entry NoFog must be a boolean.' }
      # T95: a strength of 0 (or null, or no member) is no lens, as render classic-world's default; any other value
      # must be a strength the CLI takes, and never beside the fog or framing choice the CLI refuses with it.
      $gameLensMember = $entry.PSObject.Properties['GameLens']
      $gameLens = $null
      if ($null -ne $gameLensMember -and $null -ne $gameLensMember.Value -and
          -not ((Test-JsonNumber $gameLensMember.Value) -and [double]$gameLensMember.Value -eq 0)) {
        $gameLens = ConvertTo-GameLensText $gameLensMember.Value 'An entry GameLens other than 0'
        if ($noFog -eq $true) {
          throw ('An entry GameLens cannot stand beside a true NoFog: render classic-world refuses --game-lens ' +
            'with --no-fog.')
        }
        if ($fillView -eq $true) {
          throw ('An entry GameLens cannot stand beside a true FillView: render classic-world refuses --game-lens ' +
            'with --fill-view.')
        }
      }
      [pscustomobject]@{
        Name = [string]$entry.Name
        Game = [string]$entry.Game
        Entry = [string]$entry.Entry
        DataRoot = if ([string]::IsNullOrWhiteSpace($root)) { Resolve-GameRoot ([string]$entry.Game) } else { [IO.Path]::GetFullPath($root) }
        DataRootNote = if ([string]::IsNullOrWhiteSpace($root)) { 'resolved as for the gate entries' } else { 'given by -EntriesPath' }
        NamedProfile = Get-OptionalProperty $entry 'Profile'
        Width = if (Get-OptionalProperty $entry 'Width') { [int]$entry.Width } else { $width }
        Height = if (Get-OptionalProperty $entry 'Height') { [int]$entry.Height } else { $height }
        FillView = $fillView -eq $true
        NoFog = $noFog -eq $true
        GameLens = $gameLens
        Faithful = (Get-OptionalProperty $entry 'Faithful') -eq $true
        Hidden = @(Get-OptionalProperty $entry 'Hidden' | Where-Object { $_ })
        Pose = Get-OptionalProperty $entry 'Pose'
        AcceptedPng = $null
      }
    }
    return
  }
  foreach ($gate in $gateEntries) {
    [pscustomobject]@{
      Name = $gate.Name
      Game = $gate.Game
      Entry = $gate.Entry
      DataRoot = Resolve-EntryRoot $gate
      DataRootNote = if ($gate.Media) { "the UMD image $($gate.Media)" } else { $null }
      NamedProfile = $null
      Width = $width
      Height = $height
      FillView = $false
      NoFog = $false
      GameLens = $null
      Faithful = $false
      Hidden = @()
      Pose = $null
      AcceptedPng = $null
    }
  }
}

function Get-PaletteLightSummary {
  param([AllowNull()]$Receipt)

  $light = Get-OptionalProperty $Receipt 'paletteLight'
  if ($null -eq $light) { return $null }
  [ordered]@{
    programRevision = Get-OptionalProperty $light 'programRevision'
    programmedMaterials = Get-OptionalProperty $light 'programmedMaterials'
    uncorrectedCameraMembers = Get-OptionalProperty $light 'uncorrectedCameraMembers'
    environments = @(@(Get-OptionalProperty $light 'environments') | Where-Object { $null -ne $_ } | ForEach-Object {
        [ordered]@{
          id = Get-OptionalProperty $_ 'id'
          digest = Get-OptionalProperty $_ 'digest'
          state = Get-OptionalProperty $_ 'state'
        }
      })
  }
}

function Get-CaptureArguments {
  param([Parameter(Mandatory = $true)]$Item, [Parameter(Mandatory = $true)][string]$Png)

  $arguments = [Collections.Generic.List[string]]::new()
  $arguments.AddRange([string[]]@('render', 'classic-world', $Item.DataRoot, '-e', $Item.Entry, '-o', $Png, '--size',
      "$($Item.Width)x$($Item.Height)"))
  if ($Item.NamedProfile) { $arguments.AddRange([string[]]@('--profile', $Item.NamedProfile)) }
  if ($Item.FillView) { $arguments.Add('--fill-view') }
  if ($Item.Faithful) { $arguments.Add('--faithful') }
  if ($Item.NoFog) { $arguments.Add('--no-fog') }
  # T95: the strength as its invariant text (ConvertTo-GameLensText); never beside --no-fog or --fill-view, which the
  # plan has refused.
  if ($null -ne $Item.GameLens) { $arguments.AddRange([string[]]@('--game-lens', [string]$Item.GameLens)) }
  foreach ($layer in $Item.Hidden) { $arguments.AddRange([string[]]@('--hide-layer', [string]$layer)) }
  if ($Item.Pose) { $arguments.AddRange([string[]]@('--pose', $Item.Pose)) }
  return , $arguments.ToArray()
}

function Read-Report {
  param([Parameter(Mandatory = $true)][string]$Path)

  if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { return $null }
  return Get-Content -LiteralPath $Path -Raw | ConvertFrom-Json
}

# Validate everything before the output directory is created.
$exe = if ([string]::IsNullOrWhiteSpace($Executable)) {
  $bin = Join-Path $repoRoot 'src\BethesdaMultitool\bin'
  if ($AnalyzerProfile -ne 'Full') { $bin = Join-Path $bin $AnalyzerProfile.ToLowerInvariant() }
  Join-Path $bin 'x64\Release\net10.0-windows10.0.19041.0\win-x64\BethesdaMultitool.exe'
}
else {
  [IO.Path]::GetFullPath($Executable, (Get-Location).Path)
}
if (-not (Test-Path -LiteralPath $exe -PathType Leaf)) {
  throw "The Windows GUI build of BethesdaMultitool is not at $exe (build it with tools/scripts/build.ps1 -Full)."
}

$acceptedRoot = $null
if (-not [string]::IsNullOrWhiteSpace($AcceptedDirectory)) {
  $acceptedRoot = [IO.Path]::GetFullPath($AcceptedDirectory, (Get-Location).Path)
  if (-not (Test-Path -LiteralPath $acceptedRoot -PathType Container)) { throw "No accepted set at $acceptedRoot." }
}

$outputRoot = [IO.Path]::GetFullPath($OutputDirectory, (Get-Location).Path)
if (Test-Path -LiteralPath $outputRoot -PathType Leaf) { throw "OutputDirectory names a file: $outputRoot" }
if ((Test-Path -LiteralPath $outputRoot) -and @(Get-ChildItem -LiteralPath $outputRoot -Force).Count -gt 0) {
  throw "OutputDirectory must be new or empty (captures never overwrite): $outputRoot"
}
if ($null -ne $acceptedRoot -and [string]::Equals($acceptedRoot.TrimEnd('\'), $outputRoot.TrimEnd('\'),
    [StringComparison]::OrdinalIgnoreCase)) {
  throw 'OutputDirectory must differ from AcceptedDirectory.'
}

$plan = @(if ($null -ne $acceptedRoot) { Get-PlanFromAcceptedSet } else { Get-BaselinePlan })
if ($Name.Count -gt 0) { $plan = @($plan | Where-Object { $Name -contains $_.Name }) }
if ($plan.Count -eq 0) { throw 'No entry to capture (check -Name).' }

[void][IO.Directory]::CreateDirectory($outputRoot)
[Diagnostics.Process]::GetCurrentProcess().PriorityClass = [Diagnostics.ProcessPriorityClass]::BelowNormal
$started = [DateTime]::UtcNow
$otherInstances = @(Get-Process -Name BethesdaMultitool -ErrorAction SilentlyContinue).Count
if ($otherInstances -gt 0) {
  Write-Warning "$otherInstances BethesdaMultitool process(es) already running; captures share the GPU and memory with them."
}

$results = [Collections.Generic.List[object]]::new()
$tolerance = $null
foreach ($item in $plan) {
  $png = Join-Path $outputRoot "$($item.Name).png"
  $result = [ordered]@{
    name = $item.Name
    profile = $item.Game
    entry = $item.Entry
    dataRoot = $item.DataRoot
    dataRootNote = $item.DataRootNote
    request = [ordered]@{
      width = $item.Width
      height = $item.Height
      fillView = $item.FillView
      faithful = $item.Faithful
      hiddenLayerSets = @($item.Hidden)
      noFog = $item.NoFog
      gameLens = $item.GameLens
      pose = $item.Pose
      profile = $item.NamedProfile
    }
    accepted = if ($item.AcceptedPng) { Get-FileIdentity $item.AcceptedPng } else { $null }
    capture = $null
    comparison = $null
    status = $null
  }
  if ([string]::IsNullOrWhiteSpace($item.DataRoot)) {
    $result.status = 'capture-failed'
    $result.capture = [ordered]@{ error = "No install found for $($item.Game) (pass -DataRoot @{ $($item.Game) = '<path>' }, or @{ '$($item.Name)' = '<path>' } for this entry)." }
    $results.Add($result)
    Write-Host "$($item.Name): capture-failed (no $($item.Game) install found)"
    continue
  }

  $memory = Wait-Admission
  $capture = Invoke-Executable -Label "$($item.Name).capture" -Arguments (Get-CaptureArguments $item $png) `
    -TimeoutMinutes $CaptureTimeoutMinutes
  $receiptPath = $png + '.capture.json'
  $candidateReceipt = Read-Report $receiptPath
  $result.capture = [ordered]@{
    exitCode = $capture.exitCode
    timedOut = $capture.timedOut
    starved = $capture.starved
    elapsedSeconds = $capture.elapsedSeconds
    cpuSeconds = $capture.cpuSeconds
    starvedSeconds = $capture.starvedSeconds
    starvedWindows = $capture.starvedWindows
    windows = $capture.windows
    samples = $capture.samples
    minWindowSamples = $capture.minWindowSamples
    peakPrivateBytes = $capture.peakPrivateBytes
    admittedAt = [ordered]@{
      commitHeadroomGB = [Math]::Round($memory.HeadroomGB, 2)
      physicalGB = [Math]::Round($memory.PhysicalGB, 2)
    }
    commandLine = $capture.commandLine
    stdout = $capture.stdout
    stderr = $capture.stderr
    png = Get-FileIdentity $png
    receipt = if (Test-Path -LiteralPath $receiptPath) { $receiptPath } else { $null }
    adapter = Get-OptionalProperty (Get-OptionalProperty $candidateReceipt 'adapter') 'name'
    rgbaSha256 = Get-OptionalProperty (Get-OptionalProperty $candidateReceipt 'output') 'rgbaSha256'
    paletteLight = Get-PaletteLightSummary $candidateReceipt
  }
  if ($capture.starved) {
    $result.status = 'capture-starved'
    $results.Add($result)
    Write-Host "$($item.Name): capture-starved ($($capture.starvedSeconds) s without CPU; see $($capture.stderr))"
    continue
  }

  if ($capture.exitCode -ne 0 -or $null -eq $candidateReceipt) {
    $result.status = 'capture-failed'
    $results.Add($result)
    Write-Host "$($item.Name): capture-failed (exit $($capture.exitCode); see $($capture.stderr))"
    continue
  }

  if ($null -eq $acceptedRoot) {
    $result.status = 'captured'
    $results.Add($result)
    $starvedText = if ($capture.starvedSeconds -gt 0) { ", $($capture.starvedSeconds) s of it starved" } else { '' }
    Write-Host "$($item.Name): captured in $($capture.elapsedSeconds) s$starvedText"
    continue
  }

  $reportPath = Join-Path $outputRoot "$($item.Name).comparison.json"
  $compare = Invoke-Executable -Label "$($item.Name).compare" -TimeoutMinutes 10 -Arguments @(
    'render', 'classic-world-compare', $item.AcceptedPng, $png, '--report', $reportPath)
  $report = Read-Report $reportPath
  if ($null -ne $report -and $null -eq $tolerance) { $tolerance = $report.tolerance }
  $result.comparison = [ordered]@{
    exitCode = $compare.exitCode
    timedOut = $compare.timedOut
    starved = $compare.starved
    elapsedSeconds = $compare.elapsedSeconds
    cpuSeconds = $compare.cpuSeconds
    starvedSeconds = $compare.starvedSeconds
    starvedWindows = $compare.starvedWindows
    windows = $compare.windows
    samples = $compare.samples
    minWindowSamples = $compare.minWindowSamples
    report =if ($null -ne $report) { $reportPath } else { $null }
    stdout = $compare.stdout
    stderr = $compare.stderr
    verdict = Get-OptionalProperty $report 'verdict'
    exact = Get-OptionalProperty $report 'exact'
    delta = Get-OptionalProperty $report 'delta'
    control = Get-OptionalProperty $report 'control'
    refusals = @(Get-OptionalProperty $report 'refusals' | Where-Object { $null -ne $_ })
    contextDifferences = Get-OptionalProperty (Get-OptionalProperty $report 'contextDifferences') 'count'
  }
  $result.status = if ($compare.starved) { 'compare-starved' } else {
    switch ($compare.exitCode) {
      0 { 'pass' }
      4 { 'fail' }
      2 { 'refused' }
      default { 'compare-error' }
    }
  }
  $results.Add($result)
  $exactText = if ($result.comparison.exact -eq $true) { ' (exact)' } else { '' }
  Write-Host "$($item.Name): $($result.status)$exactText; see $reportPath"
}

$statuses = @($results | ForEach-Object { $_.status })
$verdict = if ($null -eq $acceptedRoot) {
  if (@($statuses | Where-Object { $_ -ne 'captured' }).Count -eq 0) { 'captured' } else { 'incomplete' }
}
elseif (@($statuses | Where-Object { $_ -ne 'pass' }).Count -eq 0) { 'pass' }
else { 'fail' }

$controllers = @()
try {
  $controllers = @(Get-CimInstance Win32_VideoController -ErrorAction Stop | ForEach-Object {
      [ordered]@{
        name = $_.Name
        driverVersion = $_.DriverVersion
        driverDate = if ($null -ne $_.DriverDate) { $_.DriverDate.ToString('yyyy-MM-dd', $invariant) } else { $null }
      }
    })
}
catch { Write-Verbose "No video controller census: $($_.Exception.Message)" }

$sharedRoot = Join-Path $repoRoot 'shared\Multitool.Shared'
$pin = Get-GitText @('-C', $repoRoot, 'ls-tree', 'HEAD', 'shared/Multitool.Shared')
$pinnedShared = if ($pin) { ($pin -split '\s+')[2] } else { $null }
$gate = [ordered]@{
  schema = $gateSchema
  generatedUtc = [DateTime]::UtcNow.ToString('o', $invariant)
  startedUtc = $started.ToString('o', $invariant)
  mode = if ($null -eq $acceptedRoot) { 'baseline' } else { 'compare' }
  verdict = $verdict
  acceptedDirectory = $acceptedRoot
  outputDirectory = $outputRoot
  executable = [ordered]@{
    exe = Get-FileIdentity $exe
    managedAssembly = Get-FileIdentity (Join-Path (Split-Path -Parent $exe) 'BethesdaMultitool.dll')
    coreAssembly = Get-FileIdentity (Join-Path (Split-Path -Parent $exe) 'BethesdaMultitool.Core.dll')
  }
  repository = [ordered]@{
    bmt = Get-GitState $repoRoot
    shared = Get-GitState $sharedRoot
    sharedPinnedAtHead = $pinnedShared
  }
  adapters = @($results | ForEach-Object { if ($_.capture) { $_.capture['adapter'] } } | Where-Object { $_ } | Sort-Object -Unique)
  videoControllers = $controllers
  otherBethesdaMultitoolProcessesAtStart = $otherInstances
  admission = [ordered]@{
    minimumCommitHeadroomGB = $MinimumCommitHeadroomGB
    minimumPhysicalGB = $MinimumPhysicalGB
    captureTimeoutMinutes = $CaptureTimeoutMinutes
    priorityClass = 'BelowNormal'
    starvationWindowSeconds = $starvationWindowSeconds
    starvedCpuShare = $starvedCpuShare
    starvedLimitMinutes = $StarvedLimitMinutes
  }
  tolerance = $tolerance
  entries = $results.ToArray()
}
$gatePath = Join-Path $outputRoot 'gate.json'
[IO.File]::WriteAllText($gatePath, ($gate | ConvertTo-Json -Depth 16) + "`n", [Text.UTF8Encoding]::new($false))
Write-Host "Classic capture gate: $verdict ($($results.Count) entries); receipt $gatePath"
if ($verdict -in @('pass', 'captured')) { exit 0 }
exit 1
