using System.Collections.Frozen;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds.Arena;
using BethesdaMultitool.Core.Worlds.Battlespire;
using BethesdaMultitool.Core.Worlds.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Worlds.Daggerfall;
using BethesdaMultitool.Core.Worlds.Fallout;
using BethesdaMultitool.Core.Worlds.OblivionMobile;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using BethesdaMultitool.Core.Worlds.Redguard;
using BethesdaMultitool.Core.Worlds.Shadowkey;
using BethesdaMultitool.Core.Worlds.Tactics;
using BethesdaMultitool.Core.Worlds.Travels;
using BethesdaMultitool.Core.Worlds.VanBuren;

namespace BethesdaMultitool.Core.Worlds;

/// <summary>
///     The world adapters of the classic games, keyed by the game a <see cref="GameProfile" /> names (slice S5 of the one
///     world viewer, <c>docs/design/one-world-viewer-design-20261007.md</c>): Explore &gt; Maps shows the Shared world viewer
///     for a source whose game is registered here, and the classic 2D map pane for every other source.
/// </summary>
/// <remarks>
///     <para>
///         Registered: Arena (<see cref="ArenaWorldDocumentSource" />, slice S5) and, in slice S6, Daggerfall
///         (<see cref="DaggerfallWorldDocumentSource" />), Battlespire (<see cref="BattlespireWorldDocumentSource" />),
///         Redguard (<see cref="RedguardWorldDocumentSource" />), Shadowkey (<see cref="ShadowkeyWorldDocumentSource" />),
///         Fallout: Brotherhood of Steel (<see cref="BosLevelWorldDocumentSource" />, either disc, its levels in 3D only),
///         Oblivion PSP (<see cref="OblivionPspWorldDocumentSource" />, every prototype build's zones, with a 2D map
///         each), Stormhold and Dawnstar (one adapter, <see cref="TravelsWorldDocumentSource" />: the layout of their
///         37 maps in 2D, each map in 3D) and Van Buren (<see cref="VanBurenWorldDocumentSource" />: a 2D map of every
///         level, and a 3D view of each whose scene the build holds) in 3D; Fallout 1 and Fallout 2 (one adapter,
///         <see cref="FalloutWorldDocumentSource" />), Fallout Tactics (<see cref="TacticsWorldDocumentSource" />) and
///         Oblivion mobile (<see cref="OblivionMobileWorldDocumentSource" />) in 2D. Every classic game has an adapter.
///         The plugin-era games keep the World tab until slice S7.
///     </para>
///     <para>
///         An adapter may name layer sets its scenes open with turned off (<see cref="ClassicWorldAdapter.HiddenLayerSets" />):
///         Brotherhood of Steel its collision terraces (<c>scene.collision</c>), which the Shared world view would otherwise
///         draw over every floor, Daggerfall its dungeons' editor layer (<c>scene.editor</c>), the models FALL.EXE never
///         loads or deletes off the grid origin (owner ruling 2026-10-14), Oblivion PSP its zones' editor layer
///         (<c>scene.editor</c>), the placed objects the game hides at load (system command 4, CSceneObject command 0),
///         Stormhold and Dawnstar the plain copy of every picture (<c>travels.fog.plain</c>), so the fog shows (D9),
///         and Van Buren the surfaces that stand in for a roof (<c>van-buren.cutaways</c>), which the game hides at
///         load.
///     </para>
///     <para>
///         The key is <see cref="GameProfile.Game" />: profiles are one immutable instance per game, and a game is what an
///         adapter serves. A profile's <see cref="GameProfile.WorldDimensions" /> decides whether its sources may offer 3D
///         views at all (<see cref="ClassicWorldSource.OffersScenes" />).
///     </para>
///     <para>
///         Each adapter maps a browsed file to its catalog entry by name (<see cref="ClassicWorldAdapter.EntryForAsset" />),
///         which the Assets pane's Open in Map Viewer command uses. Oblivion PSP's mapping also reads the leaf's layer source
///         (GR.ARC mounts at the tree root) and names every pack member, zone or not, so it is the one mapping that is not
///         exact (<see cref="ClassicWorldAdapter.AssetEntriesAreExact" />). Daggerfall's reads it too: a region table opens
///         its region only as a MAPS.BSA entry, never as a loose file (the 1995 demos' pre-release MAP*.058 tables).
///     </para>
/// </remarks>
internal static class ClassicWorldAdapters
{
    private static readonly FrozenDictionary<BethesdaGame, ClassicWorldAdapter> Registry =
        new ClassicWorldAdapter[]
        {
            new(BethesdaGame.Arena, ArenaWorldDocumentSource.Open, ArenaWorldDocumentSource.EntryForAsset),
            new(BethesdaGame.Daggerfall, DaggerfallWorldDocumentSource.Open,
                DaggerfallWorldDocumentSource.EntryForAsset, DaggerfallWorldDocumentSource.HiddenLayerSets,
                entryForLayeredAsset: DaggerfallWorldDocumentSource.EntryForLayeredAsset),
            new(BethesdaGame.Battlespire, BattlespireWorldDocumentSource.Open,
                BattlespireWorldDocumentSource.EntryForAsset),
            new(BethesdaGame.Redguard, RedguardWorldDocumentSource.Open, RedguardWorldDocumentSource.EntryForAsset),
            new(BethesdaGame.Fallout1, FalloutWorldDocumentSource.OpenFallout1,
                FalloutWorldDocumentSource.EntryForAsset),
            new(BethesdaGame.Fallout2, FalloutWorldDocumentSource.OpenFallout2,
                FalloutWorldDocumentSource.EntryForAsset),
            new(BethesdaGame.FalloutTactics, TacticsWorldDocumentSource.Open, TacticsWorldDocumentSource.EntryForAsset),
            new(BethesdaGame.Stormhold, TravelsWorldDocumentSource.OpenStormhold,
                TravelsWorldDocumentSource.EntryForAsset, TravelsWorldDocumentSource.HiddenLayerSets),
            new(BethesdaGame.Dawnstar, TravelsWorldDocumentSource.OpenDawnstar,
                TravelsWorldDocumentSource.EntryForAsset, TravelsWorldDocumentSource.HiddenLayerSets),
            new(BethesdaGame.Shadowkey, ShadowkeyWorldDocumentSource.Open, ShadowkeyWorldDocumentSource.EntryForAsset),
            new(BethesdaGame.OblivionMobile, OblivionMobileWorldDocumentSource.Open,
                OblivionMobileWorldDocumentSource.EntryForAsset),
            // GR.ARC mounts at the tree root of a build tree, so its members carry no pack segment: the layer source
            // names the pack. Every member maps to a zone identity, zone or not, so the mapping is not exact.
            new(BethesdaGame.OblivionPsp, OblivionPspWorldDocumentSource.Open,
                OblivionPspWorldDocumentSource.EntryForAsset, OblivionPspWorldDocumentSource.HiddenLayerSets,
                entryForLayeredAsset: OblivionPspWorldDocumentSource.EntryForLayeredAsset, assetEntriesAreExact: false),
            new(BethesdaGame.FalloutBrotherhoodOfSteel, BosLevelWorldDocumentSource.Open,
                BosLevelWorldDocumentSource.EntryForAsset, BosLevelWorldDocumentSource.HiddenLayerSets),
            new(BethesdaGame.VanBuren, VanBurenWorldDocumentSource.Open, VanBurenWorldDocumentSource.EntryForAsset,
                VanBurenWorldDocumentSource.HiddenLayerSets)
        }.ToFrozenDictionary(static adapter => adapter.Game);

    /// <summary>The games with a registered adapter.</summary>
    public static IReadOnlyCollection<BethesdaGame> Games => Registry.Keys;

    /// <summary>The adapter of a profile's game, or null when the game has none (or there is no profile).</summary>
    /// <param name="profile">The session's game profile, or null for an unrecognized source.</param>
    /// <returns>The adapter, or null.</returns>
    public static ClassicWorldAdapter? Find(GameProfile? profile)
    {
        return profile is not null && Registry.TryGetValue(profile.Game, out var adapter) ? adapter : null;
    }

    /// <summary>
    ///     A world source over an install when its game has an adapter. Nothing is read until the catalog loads, so a failure
    ///     to open (a missing directory, an unreadable archive) surfaces in the host's status line.
    /// </summary>
    /// <param name="profile">The session's game profile, or null.</param>
    /// <param name="installRoot">The install root the classic locator detected, or null.</param>
    /// <param name="generation">The nonnegative source generation.</param>
    /// <param name="paletteLights">
    ///     The registry the source's palette light environments go to (Explore &gt; Maps passes the pane's, which its
    ///     presenter's draw route factory resolves through), or null for a registry of the source's own
    ///     (<see cref="ClassicWorldSource.PaletteLights" />), which a capture resolves through.
    /// </param>
    /// <returns>The source, which the caller disposes; null without an adapter or an install root.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The generation is negative.</exception>
    public static ClassicWorldSource? TryOpen(GameProfile? profile, string? installRoot, long generation,
        ClassicPaletteLightRegistry? paletteLights = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(generation);
        if (profile is null || Find(profile) is not { } adapter || string.IsNullOrWhiteSpace(installRoot))
        {
            return null;
        }

        return new ClassicWorldSource(profile, adapter, installRoot, generation, paletteLights);
    }
}
