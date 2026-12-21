using System.Globalization;
using BethesdaMultitool.Core.Localization;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.Ui;

/// <summary>
///     One row in the F1 keyboard-shortcuts reference.
/// </summary>
/// <param name="Group">The area heading the row is listed under.</param>
/// <param name="Keys">The chord, as the user should read it.</param>
/// <param name="Action">What the chord does.</param>
public sealed record KeyboardShortcut(string Group, string Keys, string Action)
{
    /// <summary>
    ///     The row's accessible name in the F1 dialog: the chord, then what it does. The group is the list's heading,
    ///     not text of the row.
    /// </summary>
    public override string ToString() => RowAccessibleName.Columns(Keys, Action);
}

/// <summary>
///     Source of truth for the shortcuts the F1 dialog lists. Add a row when you add a new XAML
///     <c>&lt;KeyboardAccelerator&gt;</c>; remove a row when you remove one.
///     <para>
///         In <c>Core/</c> rather than beside the dialog because it is pure data with no WinUI
///         dependency, and the dialog lives under <c>App/</c>, which is excluded from the
///         <c>net10.0</c> target framework. While the list sat there, the only available coverage
///         was asserting that particular <c>new(WorldViewer3DGroup, "R", …)</c> literals still
///         appeared in the file — which could not detect a duplicated chord, an empty description,
///         or a row whose group heading had drifted.
///     </para>
/// </summary>
public static class KeyboardShortcutRegistry
{
    /// <summary>Group heading for the 3D world viewer's direct-KeyDown shortcuts.</summary>
    public const string WorldViewer3DGroup = "World Viewer — 3D";

    /// <summary>Group heading for the 2D map's direct-KeyDown shortcuts.</summary>
    public const string WorldViewer2DGroup = "World Viewer — 2D Map";

    /// <summary>
    ///     Group heading for the Assets preview's legacy 3D viewer (meshes, actors, Daggerfall blocks): its pointer gestures
    ///     and its direct-KeyDown framing keys.
    /// </summary>
    public const string AssetBrowser3DGroup = "Asset Browser 3D Preview";

    /// <summary>
    ///     Group heading for Original Art, the game screen's walk of Explore &gt; Maps (Stormhold and Dawnstar; the
    ///     identifiers keep the old name Faithful): the direct KeyDown handling
    ///     of the walk's view (ClassicFaithfulWalkView), through <c>TravelsWalkKeys</c>.
    /// </summary>
    public const string FaithfulWalkGroup = "Maps: Original Art (Stormhold, Dawnstar)";

    /// <summary>
    ///     Group heading for the Records tab's record tree and the Dialogue tab's quest and topic tree, which share
    ///     their handlers (SingleFileTab.TreeBuilder: a KeyboardAccelerator scoped to each tree, CharacterReceived and
    ///     ContextRequested). Its own group because the Dialogue group's Ctrl+C is the response list's.
    /// </summary>
    public const string BrowserTreesGroup = "Record and dialogue trees";

    /// <summary>
    ///     Group heading for the Dialogue tab's Choices region under the responses and the conversation card's path
    ///     keys (DialogueChoicesView, DialogueStepper). Its own group because the Dialogue group's Enter or Space opens
    ///     or closes Details.
    /// </summary>
    public const string DialogueChoicesGroup = "Dialogue choices";

    /// <summary>The invariant key chord with resource identifiers for the displayed heading and action.</summary>
    private sealed record ShortcutDefinition(string GroupKey, string Keys, string ActionKey);

    private static readonly ShortcutDefinition[] Definitions =
    [
        new("KeyboardShortcut_Group_HexViewer", "Ctrl+F", "KeyboardShortcut_Action_OpenSearch"),
        new("KeyboardShortcut_Group_HexViewer", "F3", "KeyboardShortcut_Action_FindNextMatch"),
        new("KeyboardShortcut_Group_HexViewer", "Shift+F3", "KeyboardShortcut_Action_FindPreviousMatch"),
        new("KeyboardShortcut_Group_HexViewer", "Esc", "KeyboardShortcut_Action_CloseSearch"),
        new("KeyboardShortcut_Group_HexViewer", "Arrow keys", "KeyboardShortcut_Action_MoveHexCursor"),
        new("KeyboardShortcut_Group_HexViewer", "Page Up / Page Down", "KeyboardShortcut_Action_ScrollOneScreen"),

        new("KeyboardShortcut_Group_AssetBrowser", "Ctrl+Shift+T", "KeyboardShortcut_Action_ToggleAssetTree"),
        new("KeyboardShortcut_Group_AssetBrowser", "Ctrl+Shift+P", "KeyboardShortcut_Action_TogglePreview"),
        new("KeyboardShortcut_Group_AssetBrowser", "Ctrl+Shift+M", "KeyboardShortcut_Action_OpenSelectedMap"),
        new("KeyboardShortcut_Group_AssetBrowser", "Alt+Left", "KeyboardShortcut_Action_ReturnToQuestPage"),
        new("KeyboardShortcut_Group_AssetBrowser", "Alt+Up", "KeyboardShortcut_Action_UpOneLevel"),

        // The legacy viewer handles these directly (BethesdaSceneViewerControl.Camera): keep this group in sync with
        // OnRenderPanelPointerPressed, OnRenderPanelPointerWheelChanged, OnRenderPanelDoubleTapped and
        // OnRenderPanelKeyDown.
        new("KeyboardShortcut_Group_AssetBrowser3D", "Mouse drag", "KeyboardShortcut_Action_Orbit"),
        new("KeyboardShortcut_Group_AssetBrowser3D", "Middle or right drag", "KeyboardShortcut_Action_Pan"),
        new("KeyboardShortcut_Group_AssetBrowser3D", "Mouse wheel", "KeyboardShortcut_Action_Zoom"),
        new("KeyboardShortcut_Group_AssetBrowser3D", "Double-click", "KeyboardShortcut_Action_FrameWholeModel"),
        new("KeyboardShortcut_Group_AssetBrowser3D", "R / Home", "KeyboardShortcut_Action_FrameWholeModel"),

        new("KeyboardShortcut_Group_ModelToolsViewer", "Ctrl+O", "KeyboardShortcut_Action_OpenFolderOrArchive"),
        new("KeyboardShortcut_Group_ModelToolsViewer", "Ctrl+E", "KeyboardShortcut_Action_ExportNifAsGlb"),
        new("KeyboardShortcut_Group_ModelToolsViewer", "Ctrl+R", "KeyboardShortcut_Action_RenderNifAsPng"),

        // While the Dialogue tab is in front, the window's Back and Forward walk its conversation path first
        // (DialogueStepKeys.PathFirst); the Dialogue choices group cannot list them, as MoveFor maps only Backspace.
        new("KeyboardShortcut_Group_Navigation", "Alt+Left", "KeyboardShortcut_Action_BackInHistory"),
        new("KeyboardShortcut_Group_Navigation", "Alt+Right", "KeyboardShortcut_Action_ForwardInHistory"),

        // The 3D world viewer's shortcuts use direct KeyDown handling (WorldView3DControl.Input),
        // not KeyboardAccelerators — keep this group in sync with OnRenderPanelKeyDown.
        new("KeyboardShortcut_Group_WorldViewer3D", "W / A / S / D", "KeyboardShortcut_Action_MoveCamera"),
        new("KeyboardShortcut_Group_WorldViewer3D", "Q / E", "KeyboardShortcut_Action_DescendClimb"),
        new("KeyboardShortcut_Group_WorldViewer3D", "Shift / Ctrl", "KeyboardShortcut_Action_MoveSpeed"),
        new("KeyboardShortcut_Group_WorldViewer3D", "Mouse drag", "KeyboardShortcut_Action_LookAround"),
        new("KeyboardShortcut_Group_WorldViewer3D", "Shift+Mouse drag", "KeyboardShortcut_Action_RotateProjection"),
        new("KeyboardShortcut_Group_WorldViewer3D", "Mouse wheel", "KeyboardShortcut_Action_AdjustMoveSpeed"),
        new("KeyboardShortcut_Group_WorldViewer3D", "F", "KeyboardShortcut_Action_ToggleFlyWalk"),
        new("KeyboardShortcut_Group_WorldViewer3D", "Page Up / Page Down", "KeyboardShortcut_Action_FullDetailDistance"),
        new("KeyboardShortcut_Group_WorldViewer3D", "1–7", "KeyboardShortcut_Action_ToggleVisibilityOverlays"),
        new("KeyboardShortcut_Group_WorldViewer3D", "8 / 9 / 0", "KeyboardShortcut_Action_ToggleLightingSkyFog"),
        new("KeyboardShortcut_Group_WorldViewer3D", "E (walk mode)", "KeyboardShortcut_Action_SelectAtCrosshair"),
        new("KeyboardShortcut_Group_WorldViewer3D", "Q (walk mode)", "KeyboardShortcut_Action_ReselectPick"),
        new("KeyboardShortcut_Group_WorldViewer3D", "Enter", "KeyboardShortcut_Action_WarpDoor"),
        new("KeyboardShortcut_Group_WorldViewer3D", "P", "KeyboardShortcut_Action_CopyCameraPose"),
        new("KeyboardShortcut_Group_WorldViewer3D", "R", "KeyboardShortcut_Action_ResetView"),
        new("KeyboardShortcut_Group_WorldViewer3D", "Esc", "KeyboardShortcut_Action_ClearSelection"),

        // The 2D map's shortcuts also use direct KeyDown handling (WorldMapControl.Input) —
        // keep this group in sync with MapCanvas_KeyDown.
        new("KeyboardShortcut_Group_WorldViewer2D", "W / A / S / D", "KeyboardShortcut_Action_PanMap"),
        new("KeyboardShortcut_Group_WorldViewer2D", "Mouse drag", "KeyboardShortcut_Action_PanMap"),
        new("KeyboardShortcut_Group_WorldViewer2D", "Mouse wheel", "KeyboardShortcut_Action_ZoomMap"),
        new("KeyboardShortcut_Group_WorldViewer2D", "R", "KeyboardShortcut_Action_ResetView"),

        // The walk's view handles these directly (ClassicFaithfulWalkView) through TravelsWalkKeys.ActionFor; keep the
        // two in step (TravelsWalkKeysTests checks every row against it).
        new("KeyboardShortcut_Group_OriginalArtMaps", "W / Up", "KeyboardShortcut_Action_StepForwardCell"),
        new("KeyboardShortcut_Group_OriginalArtMaps", "S / Down", "KeyboardShortcut_Action_StepBackCell"),
        new("KeyboardShortcut_Group_OriginalArtMaps", "A / Left", "KeyboardShortcut_Action_TurnLeftQuarter"),
        new("KeyboardShortcut_Group_OriginalArtMaps", "D / Right", "KeyboardShortcut_Action_TurnRightQuarter"),
        new("KeyboardShortcut_Group_OriginalArtMaps", "Shift+A / Shift+Left", "KeyboardShortcut_Action_SidestepLeft"),
        new("KeyboardShortcut_Group_OriginalArtMaps", "Shift+D / Shift+Right", "KeyboardShortcut_Action_SidestepRight"),

        // The Dialogue tab's response list (DialogueConversationList's KeyboardAccelerator, scoped to the list).
        new("KeyboardShortcut_Group_Dialogue", "Ctrl+C", "KeyboardShortcut_Action_CopyResponse"),

        // The list's own selection (platform ListView behavior, a look confirms): the arrows open a row by selecting
        // it, Ctrl+Space closes the opened one; the opened row's Details expander toggles with Enter or Space.
        new("KeyboardShortcut_Group_Dialogue", "Up / Down", "KeyboardShortcut_Action_PreviousNextResponse"),
        new("KeyboardShortcut_Group_Dialogue", "Ctrl+Space", "KeyboardShortcut_Action_CloseOpenedResponse"),
        new("KeyboardShortcut_Group_Dialogue", "Enter or Space", "KeyboardShortcut_Action_ToggleDetails"),

        // The Choices list picks through its ItemClick, which Enter or Space raise on the focused row (platform
        // ListView behavior); Backspace and Shift+Backspace are DialogueStepper's KeyDown in the conversation card,
        // through DialogueStepKeys.MoveFor (DialogueStepKeysTests checks every row against it).
        new("KeyboardShortcut_Group_DialogueChoices", "Enter or Space", "KeyboardShortcut_Action_PickChoice"),
        new("KeyboardShortcut_Group_DialogueChoices", "Backspace", "KeyboardShortcut_Action_PreviousChoices"),
        new("KeyboardShortcut_Group_DialogueChoices", "Shift+Backspace", "KeyboardShortcut_Action_StepForwardPath"),

        // Both browser trees (SingleFileTab.TreeBuilder: BrowserTree_CopyInvoked, BrowserTree_CharacterReceived,
        // BrowserTree_ContextRequested).
        new("KeyboardShortcut_Group_BrowserTrees", "Ctrl+C", "KeyboardShortcut_Action_CopyRowName"),
        new("KeyboardShortcut_Group_BrowserTrees", "Letters", "KeyboardShortcut_Action_JumpByLetters"),
        new("KeyboardShortcut_Group_BrowserTrees", "Shift+F10", "KeyboardShortcut_Action_OpenRowMenu"),

        new("KeyboardShortcut_Group_Help", "F1", "KeyboardShortcut_Action_ShowShortcuts")
    ];

    /// <summary>Every shortcut in its original English form and display order.</summary>
    public static IReadOnlyList<KeyboardShortcut> All { get; } =
        ForDisplay(ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US")));

    /// <summary>Projects the headings and actions into the chosen display language, retaining key chords and order.</summary>
    /// <param name="catalog">The window's display catalog.</param>
    /// <returns>One display row for every documented shortcut.</returns>
    internal static IReadOnlyList<KeyboardShortcut> ForDisplay(IStringCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        return [.. Definitions.Select(definition => new KeyboardShortcut(
            catalog.GetString(definition.GroupKey), definition.Keys, catalog.GetString(definition.ActionKey)))];
    }

    /// <summary>The rows for one group heading, in display order.</summary>
    public static IReadOnlyList<KeyboardShortcut> ForGroup(string group)
    {
        return [.. All.Where(s => string.Equals(s.Group, group, StringComparison.Ordinal))];
    }
}
