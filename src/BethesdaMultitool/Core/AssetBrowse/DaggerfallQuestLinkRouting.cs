using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.Daggerfall;
using Slfx77.Multitool.Core.Browsing;
using Slfx77.Multitool.Core.Documents;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     Which kinds of quest page link a host can open, fixed when the page is prepared: a link the host cannot open is
///     lowered as a display-only row with the same label (<see cref="DaggerfallQuestDocument.Build" />'s navigable
///     filter).
/// </summary>
/// <param name="Records">
///     Record links (<c>DQST</c>, <c>DLOC</c>, <c>DSND</c>, <c>DVID</c>), which open in Explore &gt; Data.
/// </param>
/// <param name="Maps">Place links, which open an entry of Explore &gt; Maps.</param>
/// <param name="Assets">
///     Movie and face sheet links, which reveal the file beside the quest in Explore &gt; Assets.
/// </param>
/// <param name="Sounds">
///     Sound links, which open the sound's <c>DSND</c> record in Explore &gt; Data, where the record plays
///     (DF-AUDIO-1); a host that does not open records does not open them either.
/// </param>
internal sealed record DaggerfallQuestLinkPolicy(bool Records, bool Maps, bool Assets, bool Sounds)
{
    /// <summary>Every kind: the document as the CLI, the records and the tests lower it.</summary>
    internal static DaggerfallQuestLinkPolicy All { get; } = new(true, true, true, true);

    /// <summary>
    ///     What a pane's quest page opens: Data opens record links and sound links (a sound opens its record, which
    ///     plays) and Assets shows both only (an Assets page never starts the records analysis); both open places while
    ///     Explore &gt; Maps shows the source's world, and movies and face sheets.
    /// </summary>
    /// <param name="host">The pane.</param>
    /// <param name="mapsAvailable">Whether Explore &gt; Maps shows the source's world now.</param>
    /// <returns>The pane's policy.</returns>
    internal static DaggerfallQuestLinkPolicy ForHost(DaggerfallQuestPageHostKind host, bool mapsAvailable) =>
        new(Records: host == DaggerfallQuestPageHostKind.Data, Maps: mapsAvailable, Assets: true,
            Sounds: host == DaggerfallQuestPageHostKind.Data);

    /// <summary>Whether a host with this policy opens links of a kind.</summary>
    /// <param name="kind">The link's kind.</param>
    /// <returns>Whether the kind is allowed.</returns>
    internal bool Allows(DaggerfallQuestLinkKind kind) => kind switch
    {
        DaggerfallQuestLinkKind.Record => Records,
        DaggerfallQuestLinkKind.MapLocation => Maps,
        DaggerfallQuestLinkKind.Asset => Assets,
        _ => Sounds
    };
}

/// <summary>What a host does with a followed quest page link.</summary>
internal enum DaggerfallQuestLinkAction
{
    /// <summary>Open the record in Explore &gt; Data &gt; Records, through the pane's unified history.</summary>
    NavigateRecord,

    /// <summary>Ask Explore to open the link in its Maps or Assets view, leaving a way back to the page.</summary>
    Relay,

    /// <summary>The link does not open from this host.</summary>
    NotAvailable,

    /// <summary>
    ///     Not a link of the page shown (a status page has none, and another document's never is): nothing happens.
    /// </summary>
    Ignore,

    /// <summary>
    ///     The page's opening is no longer the one the page may act for: the page says the link is stale.
    /// </summary>
    Stale
}

/// <summary>What a relayed link did.</summary>
internal enum DaggerfallQuestRelayStatus
{
    /// <summary>The other view was told what to show; Explore shows it and keeps the way back.</summary>
    Opened,

    /// <summary>The link belongs to a source opening that is no longer current.</summary>
    Stale,

    /// <summary>The current source cannot open the link; the outcome's message says why.</summary>
    Unavailable
}

/// <summary>
///     A followed map, movie or face sheet link and the quest page it came from: copied data and borrowed markers, no
///     lease.
/// </summary>
/// <param name="Return">Where the page was, for the way back.</param>
/// <param name="Target">What the link opens.</param>
internal sealed record DaggerfallQuestRelayRequest(DaggerfallQuestReturnContext Return,
    DaggerfallQuestLinkTarget Target);

/// <summary>What a relay did; <paramref name="Message" /> is shown on the page when the link did not open.</summary>
/// <param name="Status">Whether the link opened.</param>
/// <param name="Message">Why it did not open, or null.</param>
internal sealed record DaggerfallQuestRelayOutcome(DaggerfallQuestRelayStatus Status, DocumentText? Message)
{
    /// <summary>The link opened.</summary>
    internal static DaggerfallQuestRelayOutcome Opened { get; } = new(DaggerfallQuestRelayStatus.Opened, null);

    /// <summary>The link belongs to a source opening that is no longer current.</summary>
    internal static DaggerfallQuestRelayOutcome Stale { get; } =
        new(DaggerfallQuestRelayStatus.Stale, DaggerfallQuestPageStatus.LinkStale());

    /// <summary>The current source cannot open the link.</summary>
    /// <param name="message">Why, as the page shows it.</param>
    /// <returns>The outcome.</returns>
    /// <exception cref="ArgumentNullException">The message is null.</exception>
    internal static DaggerfallQuestRelayOutcome Unavailable(DocumentText message)
    {
        ArgumentNullException.ThrowIfNull(message);
        return new DaggerfallQuestRelayOutcome(DaggerfallQuestRelayStatus.Unavailable, message);
    }
}

/// <summary>A map link's catalog entry and the view to open it in, or why it opens nothing.</summary>
/// <param name="EntryId">The Explore &gt; Maps catalog entry, or null when the link opens nothing.</param>
/// <param name="View">
///     The view to open: <see cref="WorldCapabilities.Map2D" /> or <see cref="WorldCapabilities.Scene3D" />;
///     <see cref="WorldCapabilities.None" /> without an entry.
/// </param>
/// <param name="Provisional">True when no catalog was known and the entry rests on the MAPS.BSA keys alone.</param>
/// <param name="Message">Why the link opens nothing, or null.</param>
internal sealed record DaggerfallQuestMapRoute(string? EntryId, WorldCapabilities View, bool Provisional,
    DocumentText? Message);

/// <summary>
///     Where a Daggerfall quest page's links go: the Explore &gt; Maps entry a place opens, the exact Assets node a
///     movie or face sheet reveals, what a host does with each kind of link, and whether a prepared preview belongs to
///     a source opening. Every decision is made here from copied data and the exact current opening; the App hosts
///     only act on it. Nothing here reads a byte.
/// </summary>
/// <remarks>
///     Which entry a place opens is BMT's presentation, not the game's: an exterior opens its location (the world map
///     framed on it), a dungeon its dungeon entry (3D first, the map when the scene cannot show). The identities are
///     composed from the same MAPS.BSA keys the world catalog uses (<see cref="DaggerfallWorldIds" />).
/// </remarks>
internal static class DaggerfallQuestLinkRouting
{
    /// <summary>
    ///     The Explore &gt; Maps entry a place link opens: for an exterior the location's entry
    ///     (<see cref="DaggerfallWorldIds.Location" />, the world map framed on its map pixel, which every catalog
    ///     location has), for a dungeon the location's dungeon entry (<see cref="DaggerfallWorldIds.Dungeon" />, which
    ///     offers its map and scene, or none with a reason). The exterior entry (the location's block grid) is not
    ///     used: "show on the map" is the world map.
    /// </summary>
    /// <param name="target">A <see cref="DaggerfallQuestLinkKind.MapLocation" /> link.</param>
    /// <returns>The entry identity.</returns>
    /// <exception cref="ArgumentException">The link is not a map link.</exception>
    internal static string MapEntryId(DaggerfallQuestLinkTarget target)
    {
        RequireKind(target, DaggerfallQuestLinkKind.MapLocation);
        return target.IsDungeon
            ? DaggerfallWorldIds.Dungeon(target.RegionIndex, target.LocationIndex)
            : DaggerfallWorldIds.Location(target.RegionIndex, target.LocationIndex);
    }

    /// <summary>The view a place link asks for: a dungeon's 3D scene, an exterior's world map.</summary>
    /// <param name="target">A <see cref="DaggerfallQuestLinkKind.MapLocation" /> link.</param>
    /// <returns>The requested view.</returns>
    /// <exception cref="ArgumentException">The link is not a map link.</exception>
    internal static WorldCapabilities RequestedView(DaggerfallQuestLinkTarget target)
    {
        RequireKind(target, DaggerfallQuestLinkKind.MapLocation);
        return target.IsDungeon ? WorldCapabilities.Scene3D : WorldCapabilities.Map2D;
    }

    /// <summary>
    ///     Resolves a place link against the Maps viewer, in this order: Explore must route Maps to the Assets pane,
    ///     which must show a Daggerfall world; a catalog of the world's own generation then decides (the entry must be
    ///     listed and offer a view: the requested one when it has it, else the other); without one the entry is
    ///     provisional, with the requested view (the pane applies an explicit request once its catalog loads).
    /// </summary>
    /// <param name="target">A <see cref="DaggerfallQuestLinkKind.MapLocation" /> link.</param>
    /// <param name="mapsRouteOwned">Whether Explore routes Maps to the Assets pane for the current source.</param>
    /// <param name="world">The Maps viewer's world for the current source, or null.</param>
    /// <param name="catalog">The world's loaded catalog, or null when none is known yet.</param>
    /// <returns>The route.</returns>
    /// <exception cref="ArgumentException">The link is not a map link.</exception>
    internal static DaggerfallQuestMapRoute ResolveMap(DaggerfallQuestLinkTarget target, bool mapsRouteOwned,
        ClassicWorldSource? world, WorldCatalog? catalog)
    {
        var entryId = MapEntryId(target);
        var requested = RequestedView(target);
        if (!mapsRouteOwned)
            return NoRoute(DaggerfallQuestPageStatus.LinkMapsNotRouted());
        if (world is not { Profile.Game: BethesdaGame.Daggerfall })
            return NoRoute(DaggerfallQuestPageStatus.LinkNoWorld());
        // A catalog another source generation published says nothing about this one (AssetMapTarget's rule).
        var known = catalog?.SourceGeneration == world.CurrentGeneration ? catalog : null;
        if (known is null)
            return new DaggerfallQuestMapRoute(entryId, requested, true, null);
        if (!known.TryGetEntry(entryId, out var entry))
            return NoRoute(DaggerfallQuestPageStatus.LinkMapNotListed(entryId));
        if (entry.Capabilities == WorldCapabilities.None)
            return NoRoute(DaggerfallQuestPageStatus.LinkMapNoView(entry.Label, entry.UnavailableReason));
        return new DaggerfallQuestMapRoute(entryId, OfferedView(entry, requested), false, null);
    }

    /// <summary>
    ///     The exact node a movie or face sheet link reveals: the file of that name in the quest's own folder of the
    ///     current opening's fixed tree, or null when the tree does not list it there or the selection belongs to
    ///     another opening.
    /// </summary>
    /// <param name="selection">The Assets pane's current-source selection owner.</param>
    /// <param name="current">The Assets pane's current source opening.</param>
    /// <param name="questPath">The quest leaf's virtual path (the page's selected path).</param>
    /// <param name="target">An <see cref="DaggerfallQuestLinkKind.Asset" /> link.</param>
    /// <returns>The node, or null.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">The link is not an asset link.</exception>
    internal static AssetNode? ResolveAsset(AssetTreeSelection selection, BrowserSnapshot current, string questPath,
        DaggerfallQuestLinkTarget target)
    {
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(questPath);
        RequireKind(target, DaggerfallQuestLinkKind.Asset);
        if (target.FileName is not { } fileName ||
            DaggerfallQuestAssetLocator.FindSibling(selection.Session.Root, questPath, fileName) is not { } node)
            return null;
        return selection.ContainsCurrentNode(current, node) ? node : null;
    }

    /// <summary>
    ///     What a host does with a link: Data opens a record through its history and Assets shows it only (an Assets
    ///     page never starts the records analysis); a place, a movie or a face sheet is relayed to Explore; a sound
    ///     opens its <c>DSND</c> record as a record link does (the target carries the record's FormID,
    ///     <see cref="DaggerfallQuestLinkTarget.Sound" />), so Data opens it and Assets does not.
    /// </summary>
    /// <param name="host">The pane hosting the page.</param>
    /// <param name="target">The followed link.</param>
    /// <returns>The action.</returns>
    /// <exception cref="ArgumentNullException">The link is null.</exception>
    internal static DaggerfallQuestLinkAction Classify(DaggerfallQuestPageHostKind host,
        DaggerfallQuestLinkTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);
        return target.Kind switch
        {
            DaggerfallQuestLinkKind.Record or DaggerfallQuestLinkKind.Sound => host == DaggerfallQuestPageHostKind.Data
                ? DaggerfallQuestLinkAction.NavigateRecord
                : DaggerfallQuestLinkAction.NotAvailable,
            DaggerfallQuestLinkKind.MapLocation or DaggerfallQuestLinkKind.Asset => DaggerfallQuestLinkAction.Relay,
            _ => DaggerfallQuestLinkAction.NotAvailable
        };
    }

    /// <summary>
    ///     Whether a prepared preview belongs to a live source opening: the opening's source identity and generation
    ///     are the ones the preview service stamped on it, and the opening has not retired.
    /// </summary>
    /// <param name="preview">The preview.</param>
    /// <param name="snapshot">The opening, or null.</param>
    /// <returns>Whether the preview may be published for that opening.</returns>
    /// <exception cref="ArgumentNullException">The preview is null.</exception>
    internal static bool BelongsTo(DaggerfallQuestPreview preview, BrowserSnapshot? snapshot)
    {
        ArgumentNullException.ThrowIfNull(preview);
        return snapshot?.Source is BethesdaBrowseSource source &&
               string.Equals(preview.SourceId, source.Id, StringComparison.Ordinal) &&
               preview.SourceGeneration == snapshot.Generation && !snapshot.CancellationToken.IsCancellationRequested;
    }

    /// <summary>The requested view when the entry offers it, else the one it offers.</summary>
    /// <param name="entry">A catalog entry that offers a view.</param>
    /// <param name="requested">The view the link asks for.</param>
    /// <returns>The view to open.</returns>
    private static WorldCapabilities OfferedView(WorldEntry entry, WorldCapabilities requested)
    {
        if (requested == WorldCapabilities.Scene3D)
            return entry.HasScene3D ? WorldCapabilities.Scene3D : WorldCapabilities.Map2D;
        return entry.HasMap2D ? WorldCapabilities.Map2D : WorldCapabilities.Scene3D;
    }

    private static DaggerfallQuestMapRoute NoRoute(DocumentText message) =>
        new(null, WorldCapabilities.None, false, message);

    private static void RequireKind(DaggerfallQuestLinkTarget target, DaggerfallQuestLinkKind kind)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (target.Kind != kind)
            throw new ArgumentException("Expected a link of kind " + kind + ".", nameof(target));
    }
}
