using BethesdaMultitool.Core.Analysis;

namespace BethesdaMultitool.Core.Ui;

/// <summary>
///     A sub-tab of the Single File Analysis tab. Display order is supplied by
///     <see cref="AnalysisSubTabPolicy" /> independently of these stable identifiers.
/// </summary>
public enum AnalysisSubTab
{
    /// <summary>File overview and header details.</summary>
    Summary,

    /// <summary>Reconstructed record browser.</summary>
    Records,

    /// <summary>World/terrain view.</summary>
    World,

    /// <summary>Dialogue tree browser.</summary>
    Dialogue,

    /// <summary>NPC/creature browser.</summary>
    Actors,

    /// <summary>Generated report list.</summary>
    Reports,

    /// <summary>Hex viewer plus the carved-file list and carve controls.</summary>
    RawView,

    /// <summary>DMP gap-coverage analysis.</summary>
    Coverage,

    /// <summary>Optional authored Creation Kit diagrams, independent of plugin-derived dialogue.</summary>
    DialogueViews,

    /// <summary>
    ///     Content drawn as its game draws it (a Daggerfall book's pages), shown only for a source that offers some
    ///     (<see cref="AnalysisSubTabPolicy.WithLayouts" />).
    /// </summary>
    Layouts
}

/// <summary>
///     Which Single File Analysis sub-tabs are visible for a given file type, and where a
///     selection lands when its tab is hidden.
///     <para>
///         In <c>Core/</c> rather than beside <c>SingleFileTab</c> because it is pure policy with
///         no WinUI dependency, and the tab lives under <c>App/</c>, which is excluded from the
///         <c>net10.0</c> target framework — a policy kept there could only be covered by
///         source-text pins, not behavioural tests.
///     </para>
/// </summary>
public static class AnalysisSubTabPolicy
{
    /// <summary>Every sub-tab, in display order. Minidumps and not-yet-analyzed files show all.</summary>
    private static readonly AnalysisSubTab[] AllTabs =
    [
        AnalysisSubTab.Summary,
        AnalysisSubTab.Records,
        AnalysisSubTab.World,
        AnalysisSubTab.Dialogue,
        AnalysisSubTab.DialogueViews,
        AnalysisSubTab.Actors,
        AnalysisSubTab.Layouts,
        AnalysisSubTab.Reports,
        AnalysisSubTab.RawView,
        AnalysisSubTab.Coverage
    ];

    /// <summary>
    ///     ESM/ESP plugins hide <see cref="AnalysisSubTab.RawView" /> and
    ///     <see cref="AnalysisSubTab.Coverage" /> — the carved-file list and gap coverage are
    ///     DMP concepts with no meaning for a plugin.
    /// </summary>
    private static readonly AnalysisSubTab[] EsmFileTabs =
    [
        AnalysisSubTab.Summary,
        AnalysisSubTab.Records,
        AnalysisSubTab.World,
        AnalysisSubTab.Dialogue,
        AnalysisSubTab.DialogueViews,
        AnalysisSubTab.Actors,
        AnalysisSubTab.Layouts,
        AnalysisSubTab.Reports
    ];

    /// <summary>
    ///     A classic install synthesizes generic records and nothing else yet, so it shows only
    ///     the two tabs that can be populated. <see cref="AnalysisSubTab.World" /> is excluded on
    ///     purpose: the world views require an ESM-shaped <c>WorldViewData</c> with per-cell
    ///     heightmaps, which a tile-grid game cannot supply. Dialogue and Actors follow when their
    ///     synthesizers land; RawView and Coverage are DMP concepts.
    /// </summary>
    private static readonly AnalysisSubTab[] ClassicGameTabs =
    [
        AnalysisSubTab.Summary,
        AnalysisSubTab.Records,

        // Dialogue is offered because Stormhold and Dawnstar synthesize a DialogueTreeResult that
        // the existing viewer reads unchanged. The other classic games have none, and the viewer
        // already degrades to a "no dialogue data" message rather than an empty tree — a visible
        // "nothing here" is better than hiding a tab that works for two of the games.
        AnalysisSubTab.Dialogue,

        // The optional sidecar remains usable independently of synthesized plugin dialogue.
        AnalysisSubTab.DialogueViews,

        // Actors is offered because the tab now carries a dedicated classic list beside its ESM
        // browser, fed by ClassicActorList — the browser itself needs raw records plus a meshes
        // archive and could never have served these games.
        AnalysisSubTab.Actors,

        // Layouts is listed for every classic game and shown only for a source that offers a layout (WithLayouts):
        // Daggerfall's books today.
        AnalysisSubTab.Layouts

        // World stays out: its views need ESM-shaped WorldViewData with per-cell LAND heightmaps,
        // which no pre-plugin game has, and there is no equivalent small view to give it.
    ];

    /// <summary>Save games carry no dialogue trees or actor browsers worth a tab.</summary>
    private static readonly AnalysisSubTab[] SaveFileTabs =
    [
        AnalysisSubTab.Summary,
        AnalysisSubTab.Records,
        AnalysisSubTab.World,
        AnalysisSubTab.Reports
    ];

    /// <summary>
    ///     The sub-tabs to show for <paramref name="fileType" />, in display order. Returns a
    ///     cached list — never allocates per call. <see cref="AnalysisFileType.Unknown" /> keeps
    ///     the full surface: the file has not been analyzed yet, so nothing can be ruled out.
    /// </summary>
    public static IReadOnlyList<AnalysisSubTab> VisibleFor(AnalysisFileType fileType)
    {
        return fileType switch
        {
            AnalysisFileType.EsmFile => EsmFileTabs,
            AnalysisFileType.SaveFile => SaveFileTabs,
            AnalysisFileType.ClassicGameData => ClassicGameTabs,
            _ => AllTabs
        };
    }

    /// <summary>
    ///     <paramref name="requested" /> when it is visible for <paramref name="fileType" />,
    ///     otherwise <see cref="AnalysisSubTab.Summary" /> — the landing tab when a remembered
    ///     selection no longer exists for the newly loaded file.
    /// </summary>
    public static AnalysisSubTab Fallback(AnalysisSubTab requested, AnalysisFileType fileType)
    {
        return VisibleFor(fileType).Contains(requested) ? requested : AnalysisSubTab.Summary;
    }

    /// <summary>
    ///     <paramref name="tabs" /> as they are when the loaded source offers a layout, otherwise without
    ///     <see cref="AnalysisSubTab.Layouts" />: the tab exists only while it has something to show, so no source
    ///     gets an empty one. The other tabs keep their order.
    /// </summary>
    /// <param name="tabs">The sub-tabs the file type and the host allow, in display order.</param>
    /// <param name="offered">Whether the loaded records offer a layout (LayoutCatalog.Offers).</param>
    /// <returns>The sub-tabs to show.</returns>
    public static IReadOnlyList<AnalysisSubTab> WithLayouts(IReadOnlyList<AnalysisSubTab> tabs, bool offered)
    {
        ArgumentNullException.ThrowIfNull(tabs);
        return offered || !tabs.Contains(AnalysisSubTab.Layouts)
            ? tabs
            : tabs.Where(tab => tab != AnalysisSubTab.Layouts).ToArray();
    }
}
