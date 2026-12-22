#requires -Version 7.0
<#
.SYNOPSIS Checks one owned GUI process's requested world or atlas preview and normal shutdown through UI Automation.
.DESCRIPTION Uses startup flags, UIA maximize/collapse/close patterns and the application's existing per-PID log.
Requires English inspector and navigation control names. No keys, mouse, screenshots, JSON receipts or other windows are used.
TimeoutSeconds bounds startup plus review;
normal shutdown has an additional 30-second grace. A forced cleanup is always a failed check.
World readiness and post-Present logging do not establish visual fidelity, settled coverage or motion performance.
ClassicArena checks a generated settlement and its wilderness, initial Split, solo 2D/3D and Split routing,
useful separate view rectangles, and the retained inspector expand/collapse path. It leaves the inspector collapsed.
OblivionMobileAtlas opens the supplied JAR in Assets and checks oh_empguard.cml's 50 frames and first 42x48 image.
It leaves navigation and the Assets tree collapsed, with the image visible. This does not establish pixel parity.
.EXAMPLE
./tools/scripts/test-world-startup.ps1 -InputFile 'D:/SteamLibrary/steamapps/common/Fallout76/Data/SeventySix.esm'
.EXAMPLE
./tools/scripts/test-world-startup.ps1 -ClassicArena -InputFile 'E:/SteamLibrary/steamapps/common/The Elder Scrolls Arena' -ArenaSettlement 'North Point'
.EXAMPLE
./tools/scripts/test-world-startup.ps1 -OblivionMobileAtlas -InputFile 'C:/games/OblivionJ2ME.jar' -ReviewSeconds 30
#>
[CmdletBinding()]
param(
    [string]$Executable = (Join-Path $PSScriptRoot '../../src/BethesdaMultitool/bin/x64/Release/net10.0-windows10.0.19041.0/win-x64/BethesdaMultitool.exe'),
    [Parameter(Mandatory)][string]$InputFile,
    [ValidateNotNullOrEmpty()][string]$Worldspace = 'Appalachia',
    [switch]$ClassicArena,
    [switch]$OblivionMobileAtlas,
    [ValidateNotNullOrEmpty()][string]$ArenaSettlement = 'North Point',
    [ValidateRange(1, 420)][int]$TimeoutSeconds = 420,
    [ValidateRange(0, 60)][int]$ReviewSeconds = 0
)
$ErrorActionPreference = 'Stop'
if (-not $IsWindows) { throw 'This check requires Windows UI Automation.' }
$exePath = (Resolve-Path -LiteralPath $Executable).Path
$inputPath = (Resolve-Path -LiteralPath $InputFile).Path
if (-not (Test-Path -LiteralPath $exePath -PathType Leaf)) { throw 'Executable must be an existing file.' }
if ($ClassicArena -and $OblivionMobileAtlas) { throw 'ClassicArena and OblivionMobileAtlas are mutually exclusive.' }
if ($OblivionMobileAtlas -and $PSBoundParameters.ContainsKey('Worldspace')) { throw 'Worldspace does not apply to OblivionMobileAtlas.' }
if ($ClassicArena) {
    if (-not (Test-Path -LiteralPath $inputPath -PathType Container)) { throw 'ClassicArena requires an existing install directory.' }
    $arenaRoot = $inputPath
    if (-not (Test-Path -LiteralPath (Join-Path $arenaRoot 'GLOBAL.BSA') -PathType Leaf)) { $arenaRoot = Join-Path $inputPath 'ARENA' }
    if (-not (Test-Path -LiteralPath (Join-Path $arenaRoot 'GLOBAL.BSA') -PathType Leaf) -or
        -not (Test-Path -LiteralPath (Join-Path $arenaRoot 'CITYDATA.65') -PathType Leaf)) {
        throw 'ClassicArena requires GLOBAL.BSA and CITYDATA.65 in the directory or its ARENA child.'
    }
}
elseif (-not (Test-Path -LiteralPath $inputPath -PathType Leaf)) { throw 'InputFile must be an existing file.' }
elseif ($PSBoundParameters.ContainsKey('ArenaSettlement')) { throw 'ArenaSettlement requires ClassicArena.' }
if ($OblivionMobileAtlas -and [IO.Path]::GetExtension($inputPath) -ine '.jar') { throw 'OblivionMobileAtlas requires a JAR file.' }
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes

$process = $null
$window = $null
$logReader = $null
$failure = $null
$observed = @{}
$timer = [Diagnostics.Stopwatch]::StartNew()

function Read-AppLog {
    if ($null -eq $script:logReader -and (Test-Path -LiteralPath $logPath -PathType Leaf)) {
        # A reused PID can leave an old file before the new process opens its diagnostic sink.
        if ((Get-Item -LiteralPath $logPath).LastWriteTimeUtc -lt $process.StartTime.ToUniversalTime()) { return }
        $stream = [IO.File]::Open($logPath, [IO.FileMode]::Open, [IO.FileAccess]::Read,
            [IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete)
        try { $script:logReader = [IO.StreamReader]::new($stream) }
        catch { $stream.Dispose(); throw }
    }
    if ($null -eq $script:logReader) { return }
    while ($null -ne ($line = $script:logReader.ReadLine())) {
        $stage = switch -Regex ($line) {
            '\[Explore\] Source mount and asset enumeration completed' { 'Mounted'; break }
            '\[Explore\] Asset source attachment completed' { 'Attached'; break }
            '\[AutoOpen\] worldmap populated=True' { 'WorldReady'; break }
            '\[AutoOpen\] done: worldspace=' {
                if ($line.IndexOf($Worldspace, [StringComparison]::OrdinalIgnoreCase) -lt 0) {
                    throw "The auto-open selected a different worldspace: $line"
                }
                'WorldSelected'; break
            }
            '3D profile [0-9]+f/' { if ($observed.ContainsKey('WorldSelected')) { 'Presented' }; break }
            '\[MainWindow\] Close requested;' { 'Closing'; break }
            '\[MainWindow\] Window owners retired;' { 'Retired'; break }
            '\[MainWindow\] Closed raised\.' { 'Closed'; break }
        }
        if ($stage -and -not $observed.ContainsKey($stage)) {
            $observed[$stage] = $true
            # The render aggregate is long; retain the existing log and print only its leading summary.
            Write-Host ('[{0:F1}s] {1}: {2}' -f $timer.Elapsed.TotalSeconds, $stage, $line.Substring(0, [Math]::Min(220, $line.Length)))
        }
        if ($line -match '\[AutoOpen\] worldmap populated=False|render frame failed|\[MainWindow\] (Close blocked|Teardown failed|Final close failed)') {
            throw "The application reported a failed startup/render/shutdown: $line"
        }
    }
}

function Wait-OwnedState([string]$Stage, [scriptblock]$Probe) {
    Write-Host "Stage: $Stage"
    while ($timer.Elapsed.TotalSeconds -lt $TimeoutSeconds) {
        $process.Refresh()
        if ($process.HasExited) { throw "Owned process exited before $Stage (exit $($process.ExitCode))." }
        Read-AppLog
        try {
            $value = & $Probe
            if ($value) { return $value }
        }
        catch [System.Windows.Automation.ElementNotAvailableException] { }
        Start-Sleep -Milliseconds 200
    }
    throw "Timed out waiting for $Stage."
}

function Find-OwnedControl([System.Windows.Automation.AutomationProperty]$Property, [string]$Value, [switch]$IncludePopups) {
    $condition = [System.Windows.Automation.AndCondition]::new(
        [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ProcessIdProperty, $process.Id),
        [System.Windows.Automation.PropertyCondition]::new($Property, $Value))
    if (-not $IncludePopups) { return $window.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition) }
    $owned = [System.Windows.Automation.PropertyCondition]::new(
        [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $process.Id)
    $roots = @($window)
    $roots += @([System.Windows.Automation.AutomationElement]::RootElement.FindAll(
        [System.Windows.Automation.TreeScope]::Children, $owned))
    foreach ($root in $roots) {
        if ($root.Current.ProcessId -ne $process.Id) { continue }
        foreach ($element in $root.FindAll([System.Windows.Automation.TreeScope]::Descendants, $condition)) {
            if ($element.Current.ProcessId -eq $process.Id -and -not $element.Current.IsOffscreen) { return $element }
        }
    }
}


function Get-OwnedPattern($Element, $Pattern) {
    if ($null -eq $Element -or $Element.Current.ProcessId -ne $process.Id) { throw 'UIA action requires a control owned by the launched process.' }
    $supported = $null
    if (-not $Element.TryGetCurrentPattern($Pattern, [ref]$supported)) {
        throw "UIA pattern $($Pattern.ProgrammaticName) is unavailable on $($Element.Current.AutomationId) / $($Element.Current.Name)."
    }
    return $supported
}

function Wait-OwnedId([string]$Id, [switch]$IncludePopups) {
    return Wait-OwnedState $Id {
        $element = Find-OwnedControl ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) $Id -IncludePopups:$IncludePopups
        if ($null -ne $element -and -not $element.Current.IsOffscreen -and $element.Current.IsEnabled) { return $element }
    }
}

function Set-ArenaView([string]$Mode) {
    $combo = Wait-OwnedId 'World.ViewMode'
    $expand = Get-OwnedPattern $combo ([System.Windows.Automation.ExpandCollapsePattern]::Pattern)
    if ($expand.Current.ExpandCollapseState -ne [System.Windows.Automation.ExpandCollapseState]::Expanded) { $expand.Expand() }
    $item = Wait-OwnedId "World.ViewMode.$Mode" -IncludePopups
    # The managed framework peer used by WorldViewerProbeWindow lacks SelectionItem;
    # external UIA may expose the native data peer. Use only patterns it actually advertises.
    if ($item.Current.ProcessId -ne $process.Id) { throw 'The view option is not owned by the launched process.' }
    $selectionItem = $null
    $invoke = $null
    if ($item.TryGetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern, [ref]$selectionItem)) {
        $selectionItem.Select()
    }
    elseif ($item.TryGetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern, [ref]$invoke)) {
        $invoke.Invoke()
    }
    else { throw "World.ViewMode.$Mode exposes neither SelectionItem nor Invoke; no input fallback is permitted." }
    $expand.Collapse()
    Wait-ArenaView $Mode
}

function Test-ArenaView([string]$Mode) {
    $current = Find-OwnedControl ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'World.ViewMode'
    if ($null -eq $current) { return $false }
    $selection = (Get-OwnedPattern $current ([System.Windows.Automation.SelectionPattern]::Pattern)).Current.GetSelection()
    if ($selection.Count -ne 1 -or $selection[0].Current.AutomationId -ne "World.ViewMode.$Mode") { return $false }
    $loading = Find-OwnedControl ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'World.Loading'
    if ($null -ne $loading -and -not $loading.Current.IsOffscreen) { return $false }
    $status = Find-OwnedControl ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'World.Status'
    if ($null -ne $status -and -not [string]::IsNullOrWhiteSpace($status.Current.Name)) {
        throw "Arena view has a load error or unqualified warning: $($status.Current.Name)"
    }
    $map = Find-OwnedControl ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'World.Map'
    $scene = Find-OwnedControl ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'World.Scene'
    $mapVisible = $null -ne $map -and -not $map.Current.IsOffscreen
    $sceneVisible = $null -ne $scene -and -not $scene.Current.IsOffscreen
    if ($mapVisible -ne ($Mode -ne 'Scene3D') -or $sceneVisible -ne ($Mode -ne 'Map2D')) { return $false }
    foreach ($view in @($map, $scene)) {
        if ($null -eq $view -or $view.Current.IsOffscreen) { continue }
        $bounds = $view.Current.BoundingRectangle
        if (-not [double]::IsFinite($bounds.Width) -or -not [double]::IsFinite($bounds.Height) -or
            $bounds.Width -lt 160 -or $bounds.Height -lt 120) { return $false }
    }
    if ($Mode -eq 'Split') {
        $mapBounds = $map.Current.BoundingRectangle
        $sceneBounds = $scene.Current.BoundingRectangle
        if (-not (Test-ArenaSeparateRectangles $mapBounds $sceneBounds)) { return $false }
    }
    if ($sceneVisible) {
        $viewport = Find-OwnedControl ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'WorldScene.Viewport'
        if ($null -eq $viewport -or $viewport.Current.IsOffscreen -or
            $viewport.Current.BoundingRectangle.Width -lt 160 -or $viewport.Current.BoundingRectangle.Height -lt 120) { return $false }
        $nativeLoading = Find-OwnedControl ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'WorldScene.Loading'
        if ($null -ne $nativeLoading -and -not $nativeLoading.Current.IsOffscreen) { return $false }
        $message = Find-OwnedControl ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'WorldScene.Message'
        if ($null -ne $message -and -not $message.Current.IsOffscreen -and -not [string]::IsNullOrWhiteSpace($message.Current.Name)) {
            throw "Arena native presenter reports: $($message.Current.Name)"
        }
    }
    return $true
}

function Test-ArenaSeparateRectangles($First, $Second) {
    # Accept horizontal or vertical splits, allowing only UIA's subpixel rounding at the boundary.
    return $First.Right -le $Second.Left + 1 -or $Second.Right -le $First.Left + 1 -or
        $First.Bottom -le $Second.Top + 1 -or $Second.Bottom -le $First.Top + 1
}

function Wait-ArenaView([string]$Mode) {
    $null = Wait-OwnedState "Arena $Mode selected and loaded" { Test-ArenaView $Mode }
}

function Wait-ArenaInspector([bool]$Collapsed) {
    $state = if ($Collapsed) { 'collapsed' } else { 'expanded' }
    $null = Wait-OwnedState "Arena inspector $state" {
        $expand = Find-OwnedControl ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'World.InspectorPanel.Expand'
        $collapse = Find-OwnedControl ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'World.InspectorPanel.Collapse'
        $content = Find-OwnedControl ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'World.Panel.Content'
        if ($Collapsed) {
            return $null -ne $expand -and -not $expand.Current.IsOffscreen -and $expand.Current.IsEnabled -and
                ($null -eq $collapse -or $collapse.Current.IsOffscreen) -and ($null -eq $content -or $content.Current.IsOffscreen)
        }
        return $null -ne $collapse -and -not $collapse.Current.IsOffscreen -and $collapse.Current.IsEnabled -and
            ($null -eq $expand -or $expand.Current.IsOffscreen) -and $null -ne $content -and -not $content.Current.IsOffscreen
    }
}

function Test-ArenaSelectedRow($Row, [string]$Label, [string]$Identity) {
    if ($Row.Current.ProcessId -ne $process.Id) { throw 'The catalog entry is not owned by the launched process.' }
    if ($Row.Current.ControlType -ne [System.Windows.Automation.ControlType]::TreeItem -or
        $Row.Current.Name -ne $Label -or ($Row.GetRuntimeId() -join ',') -ne $Identity) {
        throw 'The selected catalog entry identity changed.'
    }
    # The tree exposes no SelectionPattern; require the exact invoked item's selection state.
    return (Get-OwnedPattern $Row ([System.Windows.Automation.SelectionItemPattern]::Pattern)).Current.IsSelected
}

function Open-ArenaEntry([string]$Label, [string]$Query) {
    $search = Wait-OwnedId 'World.Catalog.Search'
    (Get-OwnedPattern $search ([System.Windows.Automation.ValuePattern]::Pattern)).SetValue($Query)
    $row = Wait-OwnedState "generated entry $Label" {
        $tree = Find-OwnedControl ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'World.Catalog.Tree'
        if ($null -eq $tree) { return $null }
        $condition = [System.Windows.Automation.AndCondition]::new(
            [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::NameProperty, $Label),
            [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::TreeItem))
        $matches = $tree.FindAll([System.Windows.Automation.TreeScope]::Descendants, $condition)
        if ($matches.Count -gt 1) { throw "The generated entry label is ambiguous: $Label" }
        if ($matches.Count -eq 1 -and -not $matches[0].Current.IsOffscreen) { return $matches[0] }
    }
    $rowIdentity = $row.GetRuntimeId() -join ','
    # WorldCatalogPane loads entries from Tree.ItemInvoked, not from selection changes alone.
    (Get-OwnedPattern $row ([System.Windows.Automation.InvokePattern]::Pattern)).Invoke()
    $null = Wait-OwnedState "generated entry $Label selected" {
        Test-ArenaSelectedRow $row $Label $rowIdentity
    }
    # Observe the initial/default mode before any mode setter can hide an incorrect initial layout.
    Wait-ArenaView 'Split'
    Wait-ArenaInspector $true
    $viewport = Wait-OwnedId 'WorldScene.Viewport'
    $viewportIdentity = $viewport.GetRuntimeId() -join ','
    foreach ($mode in @('Map2D', 'Scene3D', 'Split')) {
        Set-ArenaView $mode
        Wait-ArenaInspector $true
        if (-not (Test-ArenaSelectedRow $row $Label $rowIdentity)) { throw 'View mode changed the selected catalog entry.' }
        if ($mode -ne 'Map2D') {
            $currentView = Wait-OwnedId 'WorldScene.Viewport'
            if (($currentView.GetRuntimeId() -join ',') -ne $viewportIdentity) { throw 'View mode replaced the native viewport control.' }
        }
    }
    $collapsedViewportWidth = $viewport.Current.BoundingRectangle.Width
    foreach ($command in @('Expand', 'Collapse')) {
        $button = Wait-OwnedId "World.InspectorPanel.$command"
        (Get-OwnedPattern $button ([System.Windows.Automation.InvokePattern]::Pattern)).Invoke()
        Wait-ArenaInspector ($command -eq 'Collapse')
        $null = Wait-OwnedState "Arena inspector $command retains the selected entry and native viewport" {
            if (-not (Test-ArenaSelectedRow $row $Label $rowIdentity)) {
                throw 'Inspector toggle changed the selected catalog entry.'
            }
            $currentView = Find-OwnedControl ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'WorldScene.Viewport'
            if ($null -eq $currentView -or $currentView.Current.IsOffscreen) { return $false }
            if (($currentView.GetRuntimeId() -join ',') -ne $viewportIdentity) { throw 'Inspector toggle replaced the native viewport control.' }
            if (-not (Test-ArenaView 'Split')) { return $false }
            $currentWidth = $currentView.Current.BoundingRectangle.Width
            if ($command -eq 'Expand') { return $currentWidth -lt $collapsedViewportWidth - 1 }
            return $currentWidth -ge $collapsedViewportWidth - 1
        }
    }
    Write-Host "Arena functional route reached: $Label; initial Split -> 2D -> 3D -> Split; separate useful views and inspector roundtrip retained entry/viewport identities. No rendered-image fidelity claim."
}

function Open-ArenaSettlement {
    $null = Wait-OwnedState 'Arena source mounted and attached' { $observed.ContainsKey('Mounted') -and $observed.ContainsKey('Attached') }
    $explore = Wait-OwnedId 'Navigation.Explore'
    $expand = Get-OwnedPattern $explore ([System.Windows.Automation.ExpandCollapsePattern]::Pattern)
    if ($expand.Current.ExpandCollapseState -ne [System.Windows.Automation.ExpandCollapseState]::Expanded) { $expand.Expand() }
    (Get-OwnedPattern (Wait-OwnedId 'Explore.maps') ([System.Windows.Automation.SelectionItemPattern]::Pattern)).Select()
    Wait-ArenaInspector $true
    # The original North Point city-state is arena/location/0:0. Search retains ancestors and
    # auto-expands these few matches; the default wilderness detail names its (31, 31) window.
    $townQuery = if ($ArenaSettlement -eq 'North Point') { "$ArenaSettlement City-state" } else { $ArenaSettlement }
    Open-ArenaEntry $ArenaSettlement $townQuery
    Open-ArenaEntry "$ArenaSettlement wilderness" "$ArenaSettlement wilderness (31,"
}

function Find-AtlasItem($Container, [string]$Name, $Type) {
    if ($null -eq $Container -or $Container.Current.ProcessId -ne $process.Id) { throw 'Atlas lookup requires an owned container.' }
    $owned = [System.Windows.Automation.PropertyCondition]::new(
        [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $process.Id)
    $typed = [System.Windows.Automation.AndCondition]::new($owned,
        [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ControlTypeProperty, $Type))
    $named = [System.Windows.Automation.AndCondition]::new($owned,
        [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::NameProperty, $Name))
    # Tree/gallery templates may put the filename on a child. Select the owning item, never its export checkbox.
    $items = @($Container.FindAll([System.Windows.Automation.TreeScope]::Descendants, $typed) | Where-Object {
        $_.Current.Name -ceq $Name -or $null -ne $_.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $named)
    })
    if ($items.Count -gt 1) { throw "Atlas item is ambiguous within its owned container: $Name" }
    if ($items.Count -eq 1 -and -not $items[0].Current.IsOffscreen -and $items[0].Current.IsEnabled) { return $items[0] }
}

function Test-AtlasPreview {
    $gallery = Find-OwnedControl ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'Assets.Images.Gallery'
    if ($null -eq $gallery) { return $false }
    $row = Find-AtlasItem $gallery 'oh_empguard.cml' ([System.Windows.Automation.ControlType]::ListItem)
    if ($null -eq $row -or -not (Get-OwnedPattern $row ([System.Windows.Automation.SelectionItemPattern]::Pattern)).Current.IsSelected) { return $false }
    $preview = Find-OwnedControl ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'Assets.Image.Preview'
    $frame = Find-OwnedControl ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'Assets.Image.Frame'
    if ($null -eq $preview -or $preview.Current.IsOffscreen -or $null -eq $frame -or $frame.Current.IsOffscreen) { return $false }
    $range = (Get-OwnedPattern $frame ([System.Windows.Automation.RangeValuePattern]::Pattern)).Current
    if ($range.Minimum -ne 0 -or $range.Maximum -ne 49 -or $range.Value -ne 0) { return $false }
    $sheet = Find-OwnedControl ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'Assets.Image.SpriteSheet'
    if ($null -eq $sheet -or (Get-OwnedPattern $sheet ([System.Windows.Automation.TogglePattern]::Pattern)).Current.ToggleState -ne
        [System.Windows.Automation.ToggleState]::Off) { return $false }
    # ImagePreviewControl sets this text from the displayed bitmap's PixelWidth/PixelHeight, not catalog metadata.
    $dimensions = $preview.FindFirst([System.Windows.Automation.TreeScope]::Descendants,
        [System.Windows.Automation.AndCondition]::new(
            [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ProcessIdProperty, $process.Id),
            [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::NameProperty, '42 × 48')))
    $viewport = $preview.FindFirst([System.Windows.Automation.TreeScope]::Descendants,
        [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::AutomationIdProperty, 'Image.Viewport'))
    return $null -ne $dimensions -and -not $dimensions.Current.IsOffscreen -and $null -ne $viewport -and
        $viewport.Current.ProcessId -eq $process.Id -and -not $viewport.Current.IsOffscreen -and
        $viewport.Current.BoundingRectangle.Width -gt 0 -and $viewport.Current.BoundingRectangle.Height -gt 0
}

function Open-OblivionMobileAtlas {
    $null = Wait-OwnedState 'atlas source mounted and attached' { $observed.ContainsKey('Mounted') -and $observed.ContainsKey('Attached') }
    $explore = Wait-OwnedId 'Navigation.Explore'
    $expand = Get-OwnedPattern $explore ([System.Windows.Automation.ExpandCollapsePattern]::Pattern)
    if ($expand.Current.ExpandCollapseState -ne [System.Windows.Automation.ExpandCollapseState]::Expanded) { $expand.Expand() }
    (Get-OwnedPattern (Wait-OwnedId 'Explore.assets') ([System.Windows.Automation.SelectionItemPattern]::Pattern)).Select()
    foreach ($panel in @('Assets.PreviewPanel')) {
        $button = Find-OwnedControl ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) "$panel.Expand"
        if ($null -ne $button -and -not $button.Current.IsOffscreen) {
            (Get-OwnedPattern $button ([System.Windows.Automation.InvokePattern]::Pattern)).Invoke()
        }
        $null = Wait-OwnedId "$panel.Collapse"
    }
    $tree = Wait-OwnedId 'Assets.Tree'
    $root = Wait-OwnedState 'supplied archive root' {
        Find-AtlasItem $tree ([IO.Path]::GetFileName($inputPath)) ([System.Windows.Automation.ControlType]::TreeItem)
    }
    (Get-OwnedPattern $root ([System.Windows.Automation.SelectionItemPattern]::Pattern)).Select()
    # FilterBarControl exposes the editable child directly in the UIA tree.
    $search = Wait-OwnedId 'Browser.Search'
    (Get-OwnedPattern $search ([System.Windows.Automation.ValuePattern]::Pattern)).SetValue('oh_empguard.cml')
    $gallery = Wait-OwnedId 'Assets.Images.Gallery'
    $row = Wait-OwnedState 'exact oh_empguard.cml gallery item' {
        Find-AtlasItem $gallery 'oh_empguard.cml' ([System.Windows.Automation.ControlType]::ListItem)
    }
    (Get-OwnedPattern $row ([System.Windows.Automation.SelectionItemPattern]::Pattern)).Select()
    $frame = Wait-OwnedId 'Assets.Image.Frame'
    $range = Get-OwnedPattern $frame ([System.Windows.Automation.RangeValuePattern]::Pattern)
    if ($range.Current.Minimum -ne 0 -or $range.Current.Maximum -ne 49) { throw 'The selected atlas did not expose exactly 50 frames.' }
    $sheet = Get-OwnedPattern (Wait-OwnedId 'Assets.Image.SpriteSheet') ([System.Windows.Automation.TogglePattern]::Pattern)
    if ($sheet.Current.ToggleState -ne [System.Windows.Automation.ToggleState]::Off) { $sheet.Toggle() }
    if ($range.Current.Value -ne 0) { $range.SetValue(0) }
    $null = Wait-OwnedState 'atlas first frame is 42x48 with 50 frames' { Test-AtlasPreview }
    # The first button over the results shows and hides the tree.
    (Get-OwnedPattern (Wait-OwnedId 'Assets.Tree.Toggle') ([System.Windows.Automation.InvokePattern]::Pattern)).Invoke()
    $null = Wait-OwnedState 'asset tree hidden' {
        $hidden = Find-OwnedControl ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'Assets.Tree'
        $null -eq $hidden -or $hidden.Current.IsOffscreen
    }
    $null = Wait-OwnedState 'atlas image retained after tree collapse' { Test-AtlasPreview }
    Write-Host 'Atlas presentation reached: oh_empguard.cml; 50 frames; frame 0 bitmap 42x48. No rendered-image parity claim.'
}

try {
    $start = [Diagnostics.ProcessStartInfo]::new($exePath)
    $start.UseShellExecute = $false
    # The requested GUI check needs a visible owned window; its shell harness stays hidden.
    $start.WindowStyle = [Diagnostics.ProcessWindowStyle]::Normal
    $start.WorkingDirectory = Split-Path -Parent $exePath
    $launchArguments = if ($OblivionMobileAtlas) { @('--asset-source', $inputPath) }
        elseif ($ClassicArena) { @('--file', $inputPath) }
        else { @('--file', $inputPath, '--view', '3d', '--worldspace', $Worldspace) }
    foreach ($argument in $launchArguments) { $start.ArgumentList.Add($argument) }
    if ($OblivionMobileAtlas) { $null = $start.Environment.Remove('FALLOUT_VIEWER_PROFILE_LOG') }
    else { $start.Environment['FALLOUT_VIEWER_PROFILE_LOG'] = '1' }
    # Use the existing per-PID sink; inherited explicit sinks must not redirect this check into another run.
    $null = $start.Environment.Remove('FALLOUT_GUI_LOG')
    $null = $start.Environment.Remove('FALLOUT_VIEWER_PROFILE_JSONL')
    $process = [Diagnostics.Process]::Start($start)
    $logPath = Join-Path ([IO.Path]::GetTempPath()) "BethesdaMultitool-gui-$($process.Id).log"
    Write-Host "Owned PID=$($process.Id); app log=$logPath"
    $window = Wait-OwnedState 'owned main window' {
        if ($process.MainWindowHandle -eq [IntPtr]::Zero) { return $null }
        $candidate = [System.Windows.Automation.AutomationElement]::FromHandle($process.MainWindowHandle)
        if ($candidate.Current.ProcessId -eq $process.Id) { return $candidate }
    }
    $window.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).SetWindowVisualState(
        [System.Windows.Automation.WindowVisualState]::Maximized)
    $null = Wait-OwnedState 'window at least 2048x1200' {
        $bounds = $window.Current.BoundingRectangle
        $bounds.Width -ge 2048 -and $bounds.Height -ge 1200
    }
    if ($OblivionMobileAtlas) { Open-OblivionMobileAtlas }
    elseif ($ClassicArena) { Open-ArenaSettlement }
    else {
        $null = Wait-OwnedState 'requested world and post-Present aggregate' {
            $observed.ContainsKey('Mounted') -and $observed.ContainsKey('Attached') -and
            $observed.ContainsKey('WorldReady') -and $observed.ContainsKey('WorldSelected') -and $observed.ContainsKey('Presented')
        }
        $collapse = Find-OwnedControl ([System.Windows.Automation.AutomationElement]::NameProperty) 'Collapse world settings panel'
        if ($null -ne $collapse -and -not $collapse.Current.IsOffscreen) {
            $collapse.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
        }
        $null = Wait-OwnedState 'world inspector collapsed' {
            $panel = Find-OwnedControl ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'Maps.DetailsPanel'
            # The icon rail stays on screen with no section toggled on while the pane is collapsed.
            $rail = Find-OwnedControl ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'Maps.SettingsToggle'
            ($null -eq $panel -or $panel.Current.IsOffscreen) -and $null -ne $rail -and -not $rail.Current.IsOffscreen -and
                (Get-OwnedPattern $rail ([System.Windows.Automation.TogglePattern]::Pattern)).Current.ToggleState -eq
                    [System.Windows.Automation.ToggleState]::Off
        }
    }
    $navigation = Wait-OwnedId 'TogglePaneButton'
    if ($navigation.Current.Name -eq 'Close Navigation') {
        (Get-OwnedPattern $navigation ([System.Windows.Automation.InvokePattern]::Pattern)).Invoke()
    }
    elseif ($navigation.Current.Name -ne 'Open Navigation') { throw 'The navigation toggle has an unexpected state.' }
    $null = Wait-OwnedState 'navigation collapsed' {
        $toggle = Find-OwnedControl ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'TogglePaneButton'
        $null -ne $toggle -and -not $toggle.Current.IsOffscreen -and $toggle.Current.IsEnabled -and
            $toggle.Current.Name -eq 'Open Navigation'
    }
    if ($OblivionMobileAtlas) {
        $null = Wait-OwnedState 'atlas image retained after navigation collapse' { Test-AtlasPreview }
    }
    $layout = if ($OblivionMobileAtlas) { 'navigation and Assets tree collapsed; image visible' } else { 'navigation and inspector collapsed' }
    Write-Host ('Review ready: PID={0}; HWND=0x{1:X}; {2}; review={3}s.' -f $process.Id, $process.MainWindowHandle.ToInt64(), $layout, $ReviewSeconds)
    $reviewEnd = $timer.Elapsed.TotalSeconds + $ReviewSeconds
    if ($reviewEnd -gt $TimeoutSeconds) { throw 'Insufficient remaining timeout for the requested review interval.' }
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
                if ($null -eq $window -or $window.Current.ProcessId -ne $process.Id) { throw 'No owned UIA window is available for normal shutdown.' }
                Write-Host 'Stage: normal UIA shutdown'
                $window.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close()
                if (-not $process.WaitForExit(30000)) { throw 'Normal UIA shutdown exceeded 30 seconds.' }
            }
            Read-AppLog
            if ($process.ExitCode -ne 0) { throw "Owned application exited with code $($process.ExitCode)." }
            if (-not $observed.ContainsKey('Retired') -or -not $observed.ContainsKey('Closed')) { throw 'Normal window retirement/closed markers were not observed.' }
        }
    }
    catch {
        $shutdownFailure = $_
        if ($null -ne $process) {
            $process.Refresh()
            if (-not $process.HasExited) {
                $process.Kill()
                Write-Warning 'Forced cleanup of the owned process was required; this check has failed.'
            }
        }
    }
    finally {
        if ($null -ne $logReader) { $logReader.Dispose() }
        if ($null -ne $process) { $process.Dispose() }
    }
    if ($null -ne $shutdownFailure) {
        if ($null -ne $failure) { throw [AggregateException]::new('Startup and normal shutdown failed.', [Exception[]]@($failure.Exception, $shutdownFailure.Exception)) }
        throw $shutdownFailure
    }
}
if ($null -ne $failure) { throw $failure }
if ($OblivionMobileAtlas) { Write-Host 'Oblivion mobile atlas Assets selection, 50 frames, first 42x48 image and normal shutdown passed; exit code 0.' }
elseif ($ClassicArena) { Write-Host 'Arena generated settlement/wilderness, initial Split and solo modes, retained inspector roundtrip and normal shutdown passed; exit code 0.' }
else { Write-Host 'World startup and normal shutdown passed; exit code 0.' }
