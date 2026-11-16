#requires -Version 7.0
<#
.SYNOPSIS Checks transactional actor HKX choices in one owned GUI process through UI Automation.
.DESCRIPTION Uses existing startup flags, English control peers, the per-PID app log and normal close.
Selects a source-discovered clip, pauses it, submits a nonexistent virtual animation path, verifies the
accepted pair/clip/paused time survive, resumes playback, then returns to source defaults.
No keys, mouse, screenshots, JSON receipts, source writes or other windows are used. This does not
inject a native frame fault or establish rendered-image/game parity or camera-coordinate equality.
.EXAMPLE
./tools/scripts/test-actor-havok.ps1 -InputFile 'E:/SteamLibrary/steamapps/common/Skyrim Special Edition/Data/Skyrim.esm' -Actor 000A2C8E
#>
[CmdletBinding()]
param(
    [string]$Executable = (Join-Path $PSScriptRoot '../../src/BethesdaMultitool/bin/x64/Release/net10.0-windows10.0.19041.0/win-x64/BethesdaMultitool.exe'),
    [Parameter(Mandatory)][string]$InputFile,
    [ValidateNotNullOrEmpty()][string]$Actor = '000A2C8E',
    # Original SSE Lydia's opposite-gender animation project is pinned by SkyrimSeActorSourceRetailTests.
    [ValidateNotNullOrEmpty()][string]$AnimationPath = 'meshes/actors/character/animations/male/mt_idle.hkx',
    [ValidateNotNullOrEmpty()][string]$SkeletonPath = 'meshes/actors/character/character assets/skeleton.hkx',
    [ValidateRange(30, 600)][int]$TimeoutSeconds = 420,
    [ValidateRange(0, 60)][int]$ReviewSeconds = 0
)
$ErrorActionPreference = 'Stop'
if (-not $IsWindows) { throw 'This check requires Windows UI Automation.' }
$exePath = (Resolve-Path -LiteralPath $Executable).Path
$inputPath = (Resolve-Path -LiteralPath $InputFile).Path
if (-not (Test-Path -LiteralPath $exePath -PathType Leaf) -or -not (Test-Path -LiteralPath $inputPath -PathType Leaf)) {
    throw 'Executable and InputFile must be existing files.'
}
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
$process = $null
$window = $null
$logReader = $null
$failure = $null
$observed = @{}
$assemblyFailures = 0
$lastAssemblyFailure = ''
$clipSelector = $null
$timer = [Diagnostics.Stopwatch]::StartNew()

function Normalize-AssetPath([string]$Value) { return $Value.Replace('\', '/').ToLowerInvariant() }
function Read-AppLog {
    if ($null -eq $script:logReader -and (Test-Path -LiteralPath $logPath -PathType Leaf)) {
        if ((Get-Item -LiteralPath $logPath).LastWriteTimeUtc -lt $process.StartTime.ToUniversalTime()) { return }
        $stream = [IO.File]::Open($logPath, [IO.FileMode]::Open, [IO.FileAccess]::Read,
            [IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete)
        try { $script:logReader = [IO.StreamReader]::new($stream) }
        catch { $stream.Dispose(); throw }
    }
    if ($null -eq $script:logReader) { return }
    while ($null -ne ($line = $script:logReader.ReadLine())) {
        if ($line.Contains("[AutoOpen] actor selector='$Actor' outcome=selected", [StringComparison]::OrdinalIgnoreCase)) { $observed['Actor'] = $true }
        if ($line.Contains('NPC Browser actor-scene assembly failed', [StringComparison]::Ordinal)) {
            $script:assemblyFailures++
            $script:lastAssemblyFailure = $line
        }
        if ($line.Contains('[MainWindow] Window owners retired;', [StringComparison]::Ordinal)) { $observed['Retired'] = $true }
        if ($line.Contains('[MainWindow] Closed raised.', [StringComparison]::Ordinal)) { $observed['Closed'] = $true }
        if ($line -match '\[AutoOpen\].*outcome=(failed|unsupported|ignored)|\[MainWindow\] (Close blocked|Teardown failed|Final close failed)') {
            throw "The owned application reported failure: $line"
        }
    }
}
function Wait-OwnedState([string]$Stage, [scriptblock]$Probe) {
    Write-Host "Stage: $Stage"
    while ($timer.Elapsed.TotalSeconds -lt $TimeoutSeconds) {
        $process.Refresh()
        if ($process.HasExited) { throw "Owned process exited before $Stage (exit $($process.ExitCode))." }
        Read-AppLog
        try { $value = & $Probe; if ($value) { return $value } }
        catch [System.Windows.Automation.ElementNotAvailableException] { }
        Start-Sleep -Milliseconds 100
    }
    throw "Timed out waiting for $Stage."
}
function Get-OwnedPattern($Element, $Pattern) {
    if ($null -eq $Element -or $Element.Current.ProcessId -ne $process.Id) { throw 'UIA action requires the launched process.' }
    $supported = $null
    if (-not $Element.TryGetCurrentPattern($Pattern, [ref]$supported)) {
        throw "UIA pattern $($Pattern.ProgrammaticName) is unavailable on $($Element.Current.AutomationId)."
    }
    return $supported
}
function Find-OwnedId([string]$Id) {
    $owned = [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ProcessIdProperty, $process.Id)
    $condition = [System.Windows.Automation.AndCondition]::new([System.Windows.Automation.Condition[]]@(
        $owned,
        [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::AutomationIdProperty, $Id),
        [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::IsOffscreenProperty, $false)))
    $roots = @($window) + @([System.Windows.Automation.AutomationElement]::RootElement.FindAll([System.Windows.Automation.TreeScope]::Children, $owned))
    foreach ($root in $roots) {
        if ($null -eq $root -or $root.Current.ProcessId -ne $process.Id) { continue }
        $element = $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
        if ($null -ne $element -and $element.Current.ProcessId -eq $process.Id -and -not $element.Current.IsOffscreen) { return $element }
    }
}
function Find-OwnedButton([string]$Name) {
    $condition = [System.Windows.Automation.AndCondition]::new(
        [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ControlTypeProperty,
            [System.Windows.Automation.ControlType]::Button),
        [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::NameProperty, $Name))
    $buttons = @($window.FindAll([System.Windows.Automation.TreeScope]::Descendants, $condition) |
        Where-Object { $_.Current.ProcessId -eq $process.Id -and -not $_.Current.IsOffscreen })
    if ($buttons.Count -gt 1) { throw "Expected one owned button named $Name." }
    if ($buttons.Count -eq 1) { return $buttons[0] }
}
function Wait-OwnedId([string]$Id, [switch]$Enabled) {
    return Wait-OwnedState $Id {
        $element = Find-OwnedId $Id
        if ($null -ne $element -and (-not $Enabled -or $element.Current.IsEnabled)) { return $element }
    }
}
function Invoke-Owned($Element) {
    if (-not $Element.Current.IsEnabled) { throw "Control is disabled: $($Element.Current.Name)." }
    (Get-OwnedPattern $Element ([System.Windows.Automation.InvokePattern]::Pattern)).Invoke()
}
function Dialog-Button([string]$Name) {
    # Scope existing Load/Clear/Cancel peers to the nearest container of the actual dialog search box.
    $anchor = Find-OwnedId 'ActorAnimationSearch'
    $buttonType = [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ControlTypeProperty,
        [System.Windows.Automation.ControlType]::Button)
    for ($node = $anchor; $null -ne $node -and $node.Current.ProcessId -eq $process.Id;
        $node = [System.Windows.Automation.TreeWalker]::ControlViewWalker.GetParent($node)) {
        $buttons = @($node.FindAll([System.Windows.Automation.TreeScope]::Descendants, $buttonType) |
            Where-Object { $_.Current.ProcessId -eq $process.Id -and -not $_.Current.IsOffscreen })
        if (@($buttons | Where-Object { $_.Current.Name -eq 'Load' }).Count -eq 1 -and
            @($buttons | Where-Object { $_.Current.Name -eq 'Cancel' }).Count -eq 1) {
            $matches = @($buttons | Where-Object { $_.Current.Name -eq $Name })
            if ($matches.Count -ne 1) { throw "Expected exactly one dialog $Name button." }
            return $matches[0]
        }
    }
    throw 'The existing animation dialog button peers were not found.'
}
function Open-AnimationDialog {
    $opening = @{ NextAttempt = 0.0 }
    $null = Wait-OwnedState 'animation dialog available after the current native load' {
        $search = Find-OwnedId 'ActorAnimationSearch'
        if ($null -ne $search -and $search.Current.IsEnabled) { return $true }
        $button = Find-OwnedId 'ViewerLoadAnimation'
        if ($null -ne $button -and $button.Current.IsEnabled -and $timer.Elapsed.TotalSeconds -ge $opening.NextAttempt) {
            # The handler refuses while its source/native task retires; retry only this idempotent open.
            Invoke-Owned $button
            $opening.NextAttempt = $timer.Elapsed.TotalSeconds + 0.5
        }
        return $false
    }
}
function Close-AnimationDialog([string]$Button) {
    Invoke-Owned (Dialog-Button $Button)
    $null = Wait-OwnedState 'animation dialog closed' { $null -eq (Find-OwnedId 'ActorAnimationSearch') }
}
function Read-DialogPaths {
    $expander = Wait-OwnedId 'ActorAnimationManualPaths' -Enabled
    $expand = Get-OwnedPattern $expander ([System.Windows.Automation.ExpandCollapsePattern]::Pattern)
    if ($expand.Current.ExpandCollapseState -ne [System.Windows.Automation.ExpandCollapseState]::Expanded) { $expand.Expand() }
    $animation = Get-OwnedPattern (Wait-OwnedId 'ActorHavokAnimationPath' -Enabled) ([System.Windows.Automation.ValuePattern]::Pattern)
    $skeleton = Get-OwnedPattern (Wait-OwnedId 'ActorHavokSkeletonPath' -Enabled) ([System.Windows.Automation.ValuePattern]::Pattern)
    return @{ Animation = $animation.Current.Value; Skeleton = $skeleton.Current.Value; AnimationControl = $animation; SkeletonControl = $skeleton }
}
function Read-Clip {
    if ($null -eq $script:clipSelector) {
        $script:clipSelector = Get-OwnedPattern (Wait-OwnedId 'ViewerAnimationClip') ([System.Windows.Automation.SelectionPattern]::Pattern)
    }
    $selected = @($script:clipSelector.Current.GetSelection())
    if ($selected.Count -gt 1) { throw 'Animation selector has multiple selected clips.' }
    if ($selected.Count -eq 0) { return '' }
    return $selected[0].Current.Name
}
function Read-Time($Element) {
    # Numeric state belongs to the slider; the adjacent text peer's Name is a static localized label.
    $range = Get-OwnedPattern $Element ([System.Windows.Automation.RangeValuePattern]::Pattern)
    $position = $range.Current.Value
    if (-not [double]::IsFinite($position)) { throw 'Animation timeline reported a nonfinite position.' }
    return $position
}
function Assert-Paused([double]$Position, [string]$Clip) {
    if ((Normalize-AssetPath (Read-Clip)) -ne (Normalize-AssetPath $Clip)) { throw 'The accepted clip changed after rejection.' }
    $button = Wait-OwnedId 'ViewerAnimationPlayPause' -Enabled
    $clock = Wait-OwnedId 'ViewerAnimationTimeline'
    $end = $timer.Elapsed.TotalSeconds + 1.2
    if ($end -ge $TimeoutSeconds) { throw 'No time remains for paused-state retention.' }
    while ($timer.Elapsed.TotalSeconds -lt $end) {
        $process.Refresh()
        if ($process.HasExited -or $button.Current.Name -ne 'Play animation' -or [Math]::Abs((Read-Time $clock) - $Position) -gt 0.011) {
            throw 'The accepted paused playback position was not retained.'
        }
        Start-Sleep -Milliseconds 75
    }
}
function Confirm-Playback {
    $button = Wait-OwnedId 'ViewerAnimationPlayPause' -Enabled
    if ($button.Current.Name -eq 'Play animation') { Invoke-Owned $button }
    elseif ($button.Current.Name -ne 'Pause animation') { throw 'Unexpected playback action.' }
    $clock = Wait-OwnedId 'ViewerAnimationTimeline'
    $initial = Read-Time $clock
    # Retain the actual clock peer: full-tree polling can miss a short clip or a loop wrap.
    $null = Wait-OwnedState 'playback advances (including loop wrap)' {
        $button.Current.Name -eq 'Pause animation' -and [Math]::Abs((Read-Time $clock) - $initial) -gt 0.011
    }
    Invoke-Owned $button
    $null = Wait-OwnedState 'animation paused' { $button.Current.Name -eq 'Play animation' }
    return Read-Time $clock
}

try {
    $start = [Diagnostics.ProcessStartInfo]::new($exePath)
    $start.UseShellExecute = $false
    $start.WindowStyle = [Diagnostics.ProcessWindowStyle]::Normal
    $start.WorkingDirectory = Split-Path -Parent $exePath
    foreach ($argument in @('--file', $inputPath, '--view', 'actors', '--actor', $Actor)) { $start.ArgumentList.Add($argument) }
    foreach ($name in @('FALLOUT_GUI_LOG', 'FALLOUT_VIEWER_PROFILE_JSONL')) { $null = $start.Environment.Remove($name) }
    $process = [Diagnostics.Process]::Start($start)
    $logPath = Join-Path ([IO.Path]::GetTempPath()) "BethesdaMultitool-gui-$($process.Id).log"
    Write-Host "Owned PID=$($process.Id); app log=$logPath"
    $window = Wait-OwnedState 'owned main window' {
        if ($process.MainWindowHandle -eq [IntPtr]::Zero) { return $null }
        $candidate = [System.Windows.Automation.AutomationElement]::FromHandle($process.MainWindowHandle)
        if ($candidate.Current.ProcessId -eq $process.Id) { return $candidate }
    }
    (Get-OwnedPattern $window ([System.Windows.Automation.WindowPattern]::Pattern)).SetWindowVisualState([System.Windows.Automation.WindowVisualState]::Maximized)
    $null = Wait-OwnedState 'window at least 1920x1080 and exact startup actor' {
        $bounds = $window.Current.BoundingRectangle
        $bounds.Width -ge 1920 -and $bounds.Height -ge 1080 -and $observed.ContainsKey('Actor')
    }
    foreach ($panel in @('actor list panel', 'actor controls panel')) {
        $collapse = Find-OwnedButton "Collapse $panel"
        if ($null -ne $collapse) { Invoke-Owned $collapse }
        $null = Wait-OwnedState "$panel collapsed" {
            $null -eq (Find-OwnedButton "Collapse $panel") -and $null -ne (Find-OwnedButton "Expand $panel")
        }
    }
    $navigation = Wait-OwnedId 'TogglePaneButton' -Enabled
    if ($navigation.Current.Name -eq 'Close Navigation') { Invoke-Owned $navigation }
    elseif ($navigation.Current.Name -ne 'Open Navigation') { throw 'The navigation toggle has an unexpected state.' }
    $null = Wait-OwnedState 'navigation collapsed' {
        $toggle = Find-OwnedId 'TogglePaneButton'
        $null -ne $toggle -and $toggle.Current.IsEnabled -and $toggle.Current.Name -eq 'Open Navigation'
    }
    # Opening is admitted only after the actual native load retires; mere button visibility is insufficient.
    Open-AnimationDialog
    Close-AnimationDialog 'Cancel'
    $defaultClip = Read-Clip
    $defaultButton = Wait-OwnedId 'ViewerAnimationPlayPause'
    $defaultEnabled = $defaultButton.Current.IsEnabled
    $defaultPlaying = $defaultButton.Current.IsEnabled -and $defaultButton.Current.Name -eq 'Pause animation'
    Open-AnimationDialog
    (Get-OwnedPattern (Wait-OwnedId 'ActorAnimationSearch' -Enabled) ([System.Windows.Automation.ValuePattern]::Pattern)).SetValue($AnimationPath.Replace('\', '/'))
    $list = Wait-OwnedId 'ActorAuthoredAnimations'
    $row = Wait-OwnedState 'one exact filtered source animation' {
        $condition = [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ControlTypeProperty,
            [System.Windows.Automation.ControlType]::ListItem)
        $rows = @($list.FindAll([System.Windows.Automation.TreeScope]::Descendants, $condition) |
            Where-Object { $_.Current.ProcessId -eq $process.Id -and -not $_.Current.IsOffscreen })
        if ($rows.Count -eq 1) { return $rows[0] }
    }
    (Get-OwnedPattern $row ([System.Windows.Automation.SelectionItemPattern]::Pattern)).Select()
    Close-AnimationDialog 'Load'
    $null = Wait-OwnedState 'accepted source-discovered clip' { (Normalize-AssetPath (Read-Clip)) -eq (Normalize-AssetPath $AnimationPath) }
    $paused = Confirm-Playback
    Open-AnimationDialog
    $accepted = Read-DialogPaths
    if ((Normalize-AssetPath $accepted.Animation) -ne (Normalize-AssetPath $AnimationPath) -or
        (Normalize-AssetPath $accepted.Skeleton) -ne (Normalize-AssetPath $SkeletonPath)) { throw 'The admitted source-discovered pair differs.' }
    Read-AppLog
    $beforeFailure = $assemblyFailures
    $accepted.AnimationControl.SetValue('meshes/__multitool_missing_' + [Guid]::NewGuid().ToString('N') + '.hkx')
    Close-AnimationDialog 'Load'
    $null = Wait-OwnedState 'new missing-animation rejection with retained valid skeleton' {
        $assemblyFailures -gt $beforeFailure -and $lastAssemblyFailure.Contains('animation=Missing, skeleton=Selected', [StringComparison]::Ordinal)
    }
    $null = Wait-OwnedState 'visible missing-source refusal' {
        $textType = [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ControlTypeProperty,
            [System.Windows.Automation.ControlType]::Text)
        foreach ($text in $window.FindAll([System.Windows.Automation.TreeScope]::Descendants, $textType)) {
            if ($text.Current.ProcessId -eq $process.Id -and -not $text.Current.IsOffscreen -and
                $text.Current.Name.Contains('animation=Missing, skeleton=Selected', [StringComparison]::Ordinal)) { return $true }
        }
        return $false
    }
    Assert-Paused $paused $AnimationPath
    Open-AnimationDialog
    $retained = Read-DialogPaths
    if ($retained.Animation -cne $accepted.Animation -or $retained.Skeleton -cne $accepted.Skeleton) { throw 'Reopening did not retain the exact accepted paths.' }
    Close-AnimationDialog 'Cancel'
    Assert-Paused $paused $AnimationPath
    $null = Confirm-Playback
    Open-AnimationDialog
    Close-AnimationDialog 'Clear'
    $null = Wait-OwnedState 'source-default clip restored' { (Read-Clip) -ceq $defaultClip }
    Open-AnimationDialog
    $defaults = Read-DialogPaths
    if ($defaults.Animation.Length -ne 0 -or $defaults.Skeleton.Length -ne 0 -or (Dialog-Button 'Clear').Current.IsEnabled) {
        throw 'Source defaults were not committed after native acknowledgement.'
    }
    Close-AnimationDialog 'Cancel'
    $restoredButton = Wait-OwnedId 'ViewerAnimationPlayPause'
    if ($restoredButton.Current.IsEnabled -ne $defaultEnabled) { throw 'Source-default animation availability changed.' }
    if ($defaultPlaying) {
        $null = Wait-OwnedState 'source-default playback starts automatically' { $restoredButton.Current.Name -eq 'Pause animation' }
        $null = Confirm-Playback
    }
    Write-Host 'Discovered choice, playback, missing-path rejection, exact accepted paths, paused position and source defaults passed.'
    $reviewEnd = $timer.Elapsed.TotalSeconds + $ReviewSeconds
    if ($reviewEnd -gt $TimeoutSeconds) { throw 'No time remains for the requested review interval.' }
    while ($timer.Elapsed.TotalSeconds -lt $reviewEnd) {
        $process.Refresh()
        if ($process.HasExited) { throw 'Owned process exited during review.' }
        Read-AppLog
        Start-Sleep -Milliseconds 200
    }
}
catch { $failure = $_; Write-Host $_.ScriptStackTrace }
finally {
    $shutdownFailure = $null
    try {
        if ($null -ne $process) {
            $process.Refresh()
            if (-not $process.HasExited) {
                (Get-OwnedPattern $window ([System.Windows.Automation.WindowPattern]::Pattern)).Close()
                if (-not $process.WaitForExit(30000)) { throw 'Normal shutdown exceeded 30 seconds.' }
            }
            Read-AppLog
            if ($process.ExitCode -ne 0 -or -not $observed.ContainsKey('Retired') -or -not $observed.ContainsKey('Closed')) {
                throw 'Owned process did not complete normal retirement and close with exit code zero.'
            }
        }
    }
    catch {
        $shutdownFailure = $_
        if ($null -ne $process) {
            $process.Refresh()
            if (-not $process.HasExited) { $process.Kill(); Write-Warning 'Forced owned-process cleanup; this check failed.' }
        }
    }
    finally {
        if ($null -ne $logReader) { $logReader.Dispose() }
        if ($null -ne $process) { $process.Dispose() }
    }
    if ($null -ne $shutdownFailure) {
        if ($null -ne $failure) { throw [AggregateException]::new('Actor check and shutdown failed.', [Exception[]]@($failure.Exception, $shutdownFailure.Exception)) }
        throw $shutdownFailure
    }
}
if ($null -ne $failure) { throw $failure }
Write-Host 'Actor HKX transaction and normal shutdown passed; no native-fault-injection or visual-fidelity claim.'
