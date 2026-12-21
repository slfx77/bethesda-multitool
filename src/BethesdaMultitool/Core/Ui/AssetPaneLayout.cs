using System.Globalization;

namespace BethesdaMultitool.Core.Ui;

/// <summary>
///     The asset browser's three-column layout as it is persisted across sessions: the tree and preview
///     column widths and whether each side pane is collapsed. Kept free of WinUI types so the clamping
///     and the settings round trip are unit-testable without a GUI; the tab applies it to its columns.
///     <para>
///         Widths are clamped to <c>[minimum, <see cref="MaxWidth" />]</c> on every route in, so a
///         settings file that was edited by hand or written by a wider display can never restore a
///         column narrower than its splitter allows. A non-finite width is a programming error and
///         throws; a non-numeric or non-positive stored value is ignored in favor of the default.
///     </para>
///     <para>
///         The preview column follows the window at <see cref="DefaultPreviewWidth" /> until the user drags it
///         (<see cref="PreviewWidthChosen" />); only a dragged width is restored. A file written before the flag existed
///         stored the fixed first-launch width whether or not anyone dragged, so its exact <c>420</c> reads as not chosen.
///         A dragged width stays stored as dragged; the column shows it narrowed to the window
///         (<see cref="ShownPreviewWidth" />), so a narrow window never rewrites the choice.
///     </para>
/// </summary>
/// <param name="TreeWidth">The asset tree column's expanded width in DIPs.</param>
/// <param name="PreviewWidth">The preview column's expanded width in DIPs.</param>
/// <param name="TreeCollapsed">Whether the asset tree pane is collapsed to its strip.</param>
/// <param name="PreviewCollapsed">Whether the preview pane is collapsed to its strip.</param>
internal sealed record AssetPaneLayout(double TreeWidth, double PreviewWidth, bool TreeCollapsed, bool PreviewCollapsed)
{
    /// <summary>The narrowest the asset tree column can be dragged, in DIPs.</summary>
    internal const double TreeMinWidth = 180;

    /// <summary>The narrowest the gallery column can be squeezed, in DIPs; recorded here beside its siblings.</summary>
    internal const double GalleryMinWidth = 240;

    /// <summary>Details needs room for Name, Type, Size and the existing header/card insets.</summary>
    internal const double DetailsGalleryWidth = 390;

    /// <summary>
    ///     The gallery width that keeps three result tiles beside a chosen preview, in DIPs: three of Shared's Explore file
    ///     tiles at the default size step (146 each), its list padding and scroll reserve (20), the gallery card's padding
    ///     (16), and 6 more so layout rounding never drops a column.
    /// </summary>
    internal const double ThreeTileGalleryWidth = 480;

    /// <summary>The thumbnail layout and collapsed-preview docking threshold, in DIPs.</summary>
    internal const double StandardTreeDockWidth = 1000;

    /// <summary>The narrowest the preview column can be dragged, in DIPs.</summary>
    internal const double PreviewMinWidth = 320;

    /// <summary>The widest either side column is ever restored to, in DIPs.</summary>
    internal const double MaxWidth = 4096;

    /// <summary>The width of the strip a collapsed pane leaves behind, in DIPs.</summary>
    internal const double StripWidth = 36;

    /// <summary>The asset tree column's width on first launch, in DIPs.</summary>
    internal const double DefaultTreeWidth = 220;

    /// <summary>The width of the tree when opened over the gallery on compact windows.</summary>
    internal const double CompactTreeWidth = 260;

    /// <summary>
    ///     The preview column's width before the first layout (the XAML width) and the width every save stored before
    ///     <see cref="PreviewWidthChosenKey" /> existed, in DIPs; once laid out, an undragged column takes
    ///     <see cref="DefaultPreviewWidth" />.
    /// </summary>
    internal const double InitialPreviewWidth = 420;

    /// <summary>The single visible divider between neighboring columns, in DIPs.</summary>
    internal const double ColumnGap = 1;

    /// <summary>The section rail beside an expanded preview, in DIPs.</summary>
    internal const double PreviewRailWidth = 38;

    /// <summary>The workflow-settings key of <see cref="TreeWidth" />.</summary>
    internal const string TreeWidthKey = "Browser.Assets.TreeWidth";

    /// <summary>The workflow-settings key of <see cref="PreviewWidth" />.</summary>
    internal const string PreviewWidthKey = "Browser.Assets.PreviewWidth";

    /// <summary>The workflow-settings key of <see cref="TreeCollapsed" />.</summary>
    internal const string TreeCollapsedKey = "Browser.Assets.TreeCollapsed";

    /// <summary>The workflow-settings key of <see cref="PreviewCollapsed" />.</summary>
    internal const string PreviewCollapsedKey = "Browser.Assets.PreviewCollapsed";

    /// <summary>The workflow-settings key of <see cref="PreviewWidthChosen" />.</summary>
    internal const string PreviewWidthChosenKey = "Browser.Assets.PreviewWidthChosen";

    /// <summary>The layout on first launch: 220 and 420 DIPs, both panes expanded, the preview width not chosen.</summary>
    internal static AssetPaneLayout Default { get; } = new(DefaultTreeWidth, InitialPreviewWidth, false, false);

    /// <summary>The asset tree column's expanded width in DIPs, clamped to its allowed range.</summary>
    internal double TreeWidth { get; init; } = ClampWidth(TreeWidth, TreeMinWidth, nameof(TreeWidth));

    /// <summary>The preview column's expanded width in DIPs, clamped to its allowed range.</summary>
    internal double PreviewWidth { get; init; } = ClampWidth(PreviewWidth, PreviewMinWidth, nameof(PreviewWidth));

    /// <summary>
    ///     Whether the user dragged the preview column to <see cref="PreviewWidth" />; while false the column follows the
    ///     window at <see cref="DefaultPreviewWidth" /> and the stored width is not restored.
    /// </summary>
    internal bool PreviewWidthChosen { get; init; }

    /// <summary>
    ///     Reads a layout out of stored settings. Each missing, unparseable, non-finite or non-positive
    ///     value falls back to <see cref="Default" />'s; a numeric width outside its range is clamped.
    ///     Numbers are read in the invariant culture only, so a locale-formatted <c>"1,5"</c> is garbage.
    /// </summary>
    /// <param name="values">The settings as stored, keyed by the <c>Browser.Assets.*</c> names; unknown keys are ignored.</param>
    internal static AssetPaneLayout Parse(IReadOnlyDictionary<string, string> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        return new AssetPaneLayout(
            ParseWidth(values, TreeWidthKey, TreeMinWidth, DefaultTreeWidth),
            ParseWidth(values, PreviewWidthKey, PreviewMinWidth, InitialPreviewWidth),
            ParseFlag(values, TreeCollapsedKey, Default.TreeCollapsed),
            ParseFlag(values, PreviewCollapsedKey, Default.PreviewCollapsed))
        {
            PreviewWidthChosen = ParsePreviewWidthChosen(values)
        };
    }

    /// <summary>The five settings this layout persists, formatted in the invariant culture.</summary>
    internal IReadOnlyDictionary<string, string> ToSettings() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [TreeWidthKey] = TreeWidth.ToString(CultureInfo.InvariantCulture),
            [PreviewWidthKey] = PreviewWidth.ToString(CultureInfo.InvariantCulture),
            [TreeCollapsedKey] = TreeCollapsed ? "true" : "false",
            [PreviewCollapsedKey] = PreviewCollapsed ? "true" : "false",
            [PreviewWidthChosenKey] = PreviewWidthChosen ? "true" : "false"
        };

    /// <summary>
    ///     The preview column's width while the user has not chosen one: 35% of compact workspaces and 28% of wider ones, at least
    ///     <see cref="PreviewMinWidth" /> and at most what leaves the gallery <see cref="GalleryMinWidth" /> beside the tree
    ///     and the visible dividers and section rail. Details reserves additional room for its primary columns
    ///     before expanding the preview (the preview minimum wins on a window too narrow for both).
    /// </summary>
    /// <param name="columnsWidth">The three-column grid's width in DIPs, gaps included.</param>
    /// <param name="treeWidth">The tree column's width in DIPs (zero for the overlay).</param>
    /// <param name="details">Whether the undragged preview is beside the Details table.</param>
    /// <returns>The width in DIPs, for example 336 for (1200, 280) and 320 for (900, 280).</returns>
    /// <exception cref="ArgumentOutOfRangeException">A width is NaN or infinite.</exception>
    internal static double DefaultPreviewWidth(double columnsWidth, double treeWidth, bool details = false)
    {
        var preferred = columnsWidth < StandardTreeDockWidth
            ? Math.Floor(columnsWidth * 0.35)
            : Math.Min(470, Math.Floor(columnsWidth * 0.28));
        return FitPreviewWidth(preferred, columnsWidth, treeWidth, details ? DetailsGalleryWidth : GalleryMinWidth);
    }

    /// <summary>
    ///     The width the preview column shows for a width the user dragged: the choice, narrowed so the gallery keeps three
    ///     result tiles (in Details, its primary columns), never below the preview's minimum. The choice itself stays
    ///     stored, so a wider window shows it again.
    /// </summary>
    /// <param name="chosenWidth">The stored dragged width.</param>
    /// <param name="columnsWidth">The width of the three-column grid.</param>
    /// <param name="treeWidth">The tree column's width (its strip when collapsed, 0 when it is off the grid).</param>
    /// <param name="details">Whether the gallery shows Details rather than thumbnails.</param>
    /// <returns>The width to show, in DIPs.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A width is not a finite number.</exception>
    internal static double ShownPreviewWidth(double chosenWidth, double columnsWidth, double treeWidth, bool details = false)
    {
        if (!double.IsFinite(chosenWidth))
        {
            throw new ArgumentOutOfRangeException(nameof(chosenWidth), chosenWidth,
                "The chosen width must be a finite number of DIPs.");
        }

        return FitPreviewWidth(chosenWidth, columnsWidth, treeWidth,
            details ? DetailsGalleryWidth : ThreeTileGalleryWidth);
    }

    private static double FitPreviewWidth(double preferred, double columnsWidth, double treeWidth, double galleryWidth)
    {
        if (!double.IsFinite(columnsWidth))
        {
            throw new ArgumentOutOfRangeException(nameof(columnsWidth), columnsWidth,
                "The columns' width must be a finite number of DIPs.");
        }

        if (!double.IsFinite(treeWidth))
        {
            throw new ArgumentOutOfRangeException(nameof(treeWidth), treeWidth,
                "The tree column's width must be a finite number of DIPs.");
        }

        var dividerWidth = treeWidth > 0 ? 2 * ColumnGap : ColumnGap;
        var galleryLimit = columnsWidth - treeWidth - dividerWidth - PreviewRailWidth - galleryWidth;
        return Math.Max(PreviewMinWidth, Math.Min(preferred, galleryLimit));
    }

    /// <summary>Dock the tree only when an expanded Details preview leaves room for the primary file fields.</summary>
    /// <param name="details">Whether the gallery is in Details mode.</param>
    /// <param name="previewCollapsed">Whether the preview presents its collapsed strip.</param>
    /// <param name="treeWidth">The retained docked tree width or collapsed strip width.</param>
    internal static double TreeDockThreshold(bool details, bool previewCollapsed, double treeWidth) =>
        details && !previewCollapsed
            ? Math.Max(StandardTreeDockWidth, treeWidth + 2 * ColumnGap + PreviewRailWidth +
                PreviewMinWidth + DetailsGalleryWidth)
            : StandardTreeDockWidth;

    /// <summary>
    ///     Whether a preview column's new width is the user's (a splitter drag) rather than the width the pane applied
    ///     itself: more than half a DIP from it, so layout rounding never reads as a choice.
    /// </summary>
    /// <param name="newWidth">The column's new width in DIPs.</param>
    /// <param name="appliedWidth">The width the pane last applied in DIPs.</param>
    /// <returns>True for a width the user chose.</returns>
    internal static bool IsUserWidth(double newWidth, double appliedWidth) => Math.Abs(newWidth - appliedWidth) > 0.5;

    /// <summary>A copy with the tree column at <paramref name="width" />, clamped to its range.</summary>
    /// <param name="width">The dragged width in DIPs.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="width" /> is NaN or infinite.</exception>
    internal AssetPaneLayout WithTreeWidth(double width) =>
        this with { TreeWidth = ClampWidth(width, TreeMinWidth, nameof(width)) };

    /// <summary>A copy with the preview column at <paramref name="width" />, clamped to its range.</summary>
    /// <param name="width">The dragged width in DIPs.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="width" /> is NaN or infinite.</exception>
    internal AssetPaneLayout WithPreviewWidth(double width) =>
        this with { PreviewWidth = ClampWidth(width, PreviewMinWidth, nameof(width)) };

    /// <summary>A copy with the preview column at a width the user dragged it to, clamped, and kept from now on.</summary>
    /// <param name="width">The dragged width in DIPs.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="width" /> is NaN or infinite.</exception>
    internal AssetPaneLayout WithChosenPreviewWidth(double width) => WithPreviewWidth(width) with { PreviewWidthChosen = true };

    /// <summary>A copy with the tree pane collapsed or expanded.</summary>
    /// <param name="collapsed">True for the strip, false for the expanded pane.</param>
    internal AssetPaneLayout WithTreeCollapsed(bool collapsed) => this with { TreeCollapsed = collapsed };

    /// <summary>A copy with the preview pane collapsed or expanded.</summary>
    /// <param name="collapsed">True for the strip, false for the expanded pane.</param>
    internal AssetPaneLayout WithPreviewCollapsed(bool collapsed) => this with { PreviewCollapsed = collapsed };

    private static double ClampWidth(double width, double minimum, string paramName)
    {
        if (!double.IsFinite(width))
        {
            throw new ArgumentOutOfRangeException(paramName, width, "A pane width must be a finite number of DIPs.");
        }

        return Math.Clamp(width, minimum, MaxWidth);
    }

    private static double ParseWidth(IReadOnlyDictionary<string, string> values, string key, double minimum, double fallback)
    {
        if (!values.TryGetValue(key, out var text) ||
            !double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var width) ||
            !double.IsFinite(width) || width <= 0)
        {
            return fallback;
        }

        return Math.Clamp(width, minimum, MaxWidth);
    }

    private static bool ParseFlag(IReadOnlyDictionary<string, string> values, string key, bool fallback) =>
        values.TryGetValue(key, out var text) && bool.TryParse(text, out var flag) ? flag : fallback;

    /// <summary>
    ///     The stored choice flag; without it (a file from before the flag), a stored preview width other than exactly the
    ///     old first-launch text <c>420</c> was a drag, since every save wrote the width, dragged or not.
    /// </summary>
    /// <param name="values">The settings as stored.</param>
    /// <returns>Whether the stored preview width is the user's.</returns>
    private static bool ParsePreviewWidthChosen(IReadOnlyDictionary<string, string> values)
    {
        if (values.TryGetValue(PreviewWidthChosenKey, out var flagText) && bool.TryParse(flagText, out var chosen))
        {
            return chosen;
        }

        if (!values.TryGetValue(PreviewWidthKey, out var widthText) ||
            string.Equals(widthText, InitialPreviewWidth.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal))
        {
            return false;
        }

        // A width that never parsed was never restored, so it was never a choice either.
        return double.IsFinite(ParseWidth(values, PreviewWidthKey, PreviewMinWidth, double.NaN));
    }
}
