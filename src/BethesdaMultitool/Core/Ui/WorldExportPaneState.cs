namespace BethesdaMultitool.Core.Ui;

/// <summary>
///     An export the Explore &gt; Maps pane's Export section offers as one "Export as …" button (owner design of
///     December 2, 2026, target 2), in the list's top-to-bottom order. Only exports that exist are listed: no BSP, no
///     whole-world GLB or .blend yet.
/// </summary>
internal enum WorldExportKind
{
    /// <summary>The 2D map as a PNG image, single or tiled with a manifest (2D view only).</summary>
    MapImagePng,

    /// <summary>The 3D view rendered in an orthographic projection as a PNG, single or tiled (3D view only).</summary>
    RenderPng,

    /// <summary>One selected exterior cell's loaded terrain mesh as glTF binary, as <c>world cell --export-glb</c>.</summary>
    CellTerrainGlb
}

/// <summary>Which exports the active view can write now.</summary>
internal static class WorldExportCatalog
{
    /// <summary>
    ///     The exports of the active view, in list order: the view's own PNG, then the cell's terrain GLB when one
    ///     exterior cell with a loaded terrain mesh is selected (either view).
    /// </summary>
    /// <param name="show3D">Whether the 3D view is the active one.</param>
    /// <param name="cellTerrainAvailable">Whether one exterior cell with a loaded terrain mesh is selected.</param>
    /// <returns>One entry per "Export as …" button to show.</returns>
    public static IReadOnlyList<WorldExportKind> Supported(bool show3D, bool cellTerrainAvailable)
    {
        var view = show3D ? WorldExportKind.RenderPng : WorldExportKind.MapImagePng;
        return cellTerrainAvailable ? [view, WorldExportKind.CellTerrainGlb] : [view];
    }
}

/// <summary>
///     The rule of the Maps pane's Export section (owner design of December 2, 2026, targets 2 to 4), free of WinUI
///     types so it is tested for real. Level 1 lists the supported exports; choosing one opens its panel (level 2) until
///     the back arrow returns to the list, or the view stops supporting it. The panel's Live preview runs only while
///     Export is on screen with that panel open: leaving the section, collapsing the pane, going back or the type
///     going away turns it off, and it stays off until the user checks it again. The WinUI side is
///     <c>WorldExportPaneController</c>. Nothing is persisted.
/// </summary>
internal sealed class WorldExportPaneState
{
    /// <summary>The exports listed at level 1, in order.</summary>
    public IReadOnlyList<WorldExportKind> Supported { get; private set; } =
        WorldExportCatalog.Supported(show3D: false, cellTerrainAvailable: false);

    /// <summary>The export whose panel is open (level 2), or null while the list shows (level 1).</summary>
    public WorldExportKind? Open { get; private set; }

    /// <summary>Whether the pane is open on its Export section.</summary>
    public bool SectionShowing { get; private set; }

    /// <summary>Whether the open panel's Live preview check box is checked.</summary>
    public bool PreviewChecked { get; private set; }

    /// <summary>Whether the view shows the open export's preview now.</summary>
    public bool PreviewActive => SectionShowing && Open is not null && PreviewChecked;

    /// <summary>
    ///     The active view or the selection changed what can be exported. An open panel whose export is no longer
    ///     supported closes back to the list, with its preview off.
    /// </summary>
    /// <param name="supported">The exports the view can write now.</param>
    /// <exception cref="ArgumentNullException"><paramref name="supported" /> is null.</exception>
    public void SetSupported(IReadOnlyList<WorldExportKind> supported)
    {
        ArgumentNullException.ThrowIfNull(supported);
        Supported = supported;
        if (Open is { } open && !supported.Contains(open))
        {
            Back();
        }
    }

    /// <summary>An "Export as …" button: opens that export's panel with its preview off.</summary>
    /// <param name="kind">The chosen export.</param>
    /// <exception cref="ArgumentOutOfRangeException">The export is not listed now.</exception>
    public void Choose(WorldExportKind kind)
    {
        if (!Supported.Contains(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "The export is not offered by the active view.");
        }

        Open = kind;
        PreviewChecked = false;
    }

    /// <summary>The back arrow: returns to the list and turns the preview off.</summary>
    public void Back()
    {
        Open = null;
        PreviewChecked = false;
    }

    /// <summary>The pane opened on Export, or left it (another section, or collapsed to the rail).</summary>
    /// <param name="showing">Whether Export is on screen now.</param>
    public void SetSectionShowing(bool showing)
    {
        SectionShowing = showing;
        if (!showing)
        {
            PreviewChecked = false;
        }
    }

    /// <summary>
    ///     The open panel's Live preview check box was checked or unchecked. Checking holds only while Export is on
    ///     screen with a panel open.
    /// </summary>
    /// <param name="on">The box's new state.</param>
    /// <returns>Whether the preview is checked now; false when a check was refused.</returns>
    public bool RequestPreview(bool on)
    {
        PreviewChecked = on && SectionShowing && Open is not null;
        return PreviewChecked;
    }
}
