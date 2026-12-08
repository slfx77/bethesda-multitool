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

    /// <summary>Every shortcut, in display order.</summary>
    public static IReadOnlyList<KeyboardShortcut> All { get; } =
    [
        new("HexViewer", "Ctrl+F", "Open the search bar"),
        new("HexViewer", "F3", "Find next match"),
        new("HexViewer", "Shift+F3", "Find previous match"),
        new("HexViewer", "Esc", "Close the search bar"),
        new("HexViewer", "Arrow keys", "Move hex cursor"),
        new("HexViewer", "Page Up / Page Down", "Scroll by one screen"),

        new("Asset Browser", "Ctrl+Shift+T", "Show or hide the asset tree panel"),
        new("Asset Browser", "Ctrl+Shift+P", "Show or hide the preview panel"),
        new("Asset Browser", "Ctrl+Shift+M", "Open the selected map in the Map Viewer"),
        new("Asset Browser", "Alt+Left", "Back to the quest page that opened this view"),
        new("Asset Browser", "Alt+Up", "Up one level"),

        // The legacy viewer handles these directly (BethesdaSceneViewerControl.Camera): keep this group in sync with
        // OnRenderPanelPointerPressed, OnRenderPanelPointerWheelChanged, OnRenderPanelDoubleTapped and
        // OnRenderPanelKeyDown.
        new(AssetBrowser3DGroup, "Mouse drag", "Orbit"),
        new(AssetBrowser3DGroup, "Middle or right drag", "Pan"),
        new(AssetBrowser3DGroup, "Mouse wheel", "Zoom"),
        new(AssetBrowser3DGroup, "Double-click", "Frame the whole model"),
        new(AssetBrowser3DGroup, "R / Home", "Frame the whole model"),

        new("Model Tools — Viewer", "Ctrl+O", "Open folder or archive"),
        new("Model Tools — Viewer", "Ctrl+E", "Export current NIF as GLB"),
        new("Model Tools — Viewer", "Ctrl+R", "Render current NIF as PNG"),

        // While the Dialogue tab is in front, the window's Back and Forward walk its conversation path first
        // (DialogueStepKeys.PathFirst); the Dialogue choices group cannot list them, as MoveFor maps only Backspace.
        new("Navigation", "Alt+Left",
            "Previously viewed tab (on the Dialogue tab, the conversation's previous step first)"),
        new("Navigation", "Alt+Right", "Next tab in history (on the Dialogue tab, the conversation's next step first)"),

        // The 3D world viewer's shortcuts use direct KeyDown handling (WorldView3DControl.Input),
        // not KeyboardAccelerators — keep this group in sync with OnRenderPanelKeyDown.
        new(WorldViewer3DGroup, "W / A / S / D", "Move camera"),
        new(WorldViewer3DGroup, "Q / E", "Descend / climb (fly mode)"),
        new(WorldViewer3DGroup, "Shift / Ctrl", "Move faster / slower"),
        new(WorldViewer3DGroup, "Mouse drag", "Look around"),
        new(WorldViewer3DGroup, "Shift+Mouse drag", "Rotate a projection view"),
        new(WorldViewer3DGroup, "Mouse wheel", "Adjust move speed"),
        new(WorldViewer3DGroup, "F", "Toggle fly / walk camera"),
        new(WorldViewer3DGroup, "Page Up / Page Down", "Increase / decrease full detail distance"),
        new(WorldViewer3DGroup, "1–7",
            "Toggle visibility and overlays (cell grid, terrain, water, vertex colors, meshes, nav mesh, disabled objects)"),
        new(WorldViewer3DGroup, "8 / 9 / 0", "Toggle lighting / skybox / fog"),
        new(WorldViewer3DGroup, "E (walk mode)", "Select object at crosshair"),
        new(WorldViewer3DGroup, "Q (walk mode)", "Reselect previous pick"),
        new(WorldViewer3DGroup, "Enter", "Warp through the selected door"),
        new(WorldViewer3DGroup, "P", "Copy camera pose as headless-capture arguments"),
        new(WorldViewer3DGroup, "R", "Reset view (re-frame the worldspace or interior)"),
        new(WorldViewer3DGroup, "Esc", "Clear selection"),

        // The 2D map's shortcuts also use direct KeyDown handling (WorldMapControl.Input) —
        // keep this group in sync with MapCanvas_KeyDown.
        new(WorldViewer2DGroup, "W / A / S / D", "Pan the map"),
        new(WorldViewer2DGroup, "Mouse drag", "Pan the map"),
        new(WorldViewer2DGroup, "Mouse wheel", "Zoom in / out"),
        new(WorldViewer2DGroup, "R", "Reset view (re-frame the worldspace or interior)"),

        // The walk's view handles these directly (ClassicFaithfulWalkView) through TravelsWalkKeys.ActionFor; keep the
        // two in step (TravelsWalkKeysTests checks every row against it).
        new(FaithfulWalkGroup, "W / Up", "Step forward one cell"),
        new(FaithfulWalkGroup, "S / Down", "Step back one cell"),
        new(FaithfulWalkGroup, "A / Left", "Turn a quarter left"),
        new(FaithfulWalkGroup, "D / Right", "Turn a quarter right"),
        new(FaithfulWalkGroup, "Shift+A / Shift+Left", "Sidestep one cell left"),
        new(FaithfulWalkGroup, "Shift+D / Shift+Right", "Sidestep one cell right"),

        // The Dialogue tab's response list (DialogueConversationList's KeyboardAccelerator, scoped to the list).
        new("Dialogue", "Ctrl+C", "Copy the selected response's line"),

        // The list's own selection (platform ListView behavior, a look confirms): the arrows open a row by selecting
        // it, Ctrl+Space closes the opened one; the opened row's Details expander toggles with Enter or Space.
        new("Dialogue", "Up / Down", "Open the previous or next response"),
        new("Dialogue", "Ctrl+Space", "Close the opened response"),
        new("Dialogue", "Enter or Space", "Open or close Details (when focused)"),

        // The Choices list picks through its ItemClick, which Enter or Space raise on the focused row (platform
        // ListView behavior); Backspace and Shift+Backspace are DialogueStepper's KeyDown in the conversation card,
        // through DialogueStepKeys.MoveFor (DialogueStepKeysTests checks every row against it).
        new(DialogueChoicesGroup, "Enter or Space", "Pick the focused choice"),
        new(DialogueChoicesGroup, "Backspace", "Step back to the choices you came from"),
        new(DialogueChoicesGroup, "Shift+Backspace", "Step forward again on the path"),

        // Both browser trees (SingleFileTab.TreeBuilder: BrowserTree_CopyInvoked, BrowserTree_CharacterReceived,
        // BrowserTree_ContextRequested).
        new(BrowserTreesGroup, "Ctrl+C", "Copy the selected row's name"),
        new(BrowserTreesGroup, "Letters", "Go to the next row whose name starts with them"),
        new(BrowserTreesGroup, "Shift+F10", "Open the row's menu: copy name, editor ID or form ID"),

        new("Help", "F1", "Show this keyboard shortcuts dialog")
    ];

    /// <summary>The rows for one group heading, in display order.</summary>
    public static IReadOnlyList<KeyboardShortcut> ForGroup(string group)
    {
        return [.. All.Where(s => string.Equals(s.Group, group, StringComparison.Ordinal))];
    }
}
