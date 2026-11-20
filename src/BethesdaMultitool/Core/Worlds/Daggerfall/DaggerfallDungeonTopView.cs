using System.Globalization;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;
using BethesdaMultitool.Core.Rendering.TopDown;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Daggerfall;

/// <summary>The storeys a dungeon's map offers as top-view slices, and the one it opens on.</summary>
/// <param name="Offered">The storey indices, ascending (empty when the dungeon places no model).</param>
/// <param name="Start">The start marker's storey, or null when the dungeon's start is not its marker.</param>
/// <param name="CappedReason">Why only the start storey is offered (the span exceeds the layer cap), or null.</param>
internal sealed record DaggerfallDungeonStoreys(IReadOnlyList<int> Offered, int? Start, string? CappedReason);

/// <summary>A dungeon map's top-view layers: the "All" tile source, one per offered storey, and the storeys.</summary>
/// <param name="Ladder">The ladder every one of them shares.</param>
/// <param name="All">The top view of the whole dungeon.</param>
/// <param name="Slices">One tile source per offered storey, ascending.</param>
/// <param name="Storeys">The storeys (the visible slice is the start storey's).</param>
internal sealed record DaggerfallDungeonTopViewLayers(
    TopDownLevelLadder Ladder,
    TopDownTileSource All,
    IReadOnlyList<(int Storey, TopDownTileSource Tiles)> Slices,
    DaggerfallDungeonStoreys Storeys)
{
    /// <summary>The layer the map opens on: the start storey's slice where it is offered, else "All" (owner call O-2).</summary>
    public string VisibleLayerId => Storeys.Start is { } start && Slices.Any(slice => slice.Storey == start)
        ? DaggerfallDungeonTopView.StoreyLayerId(start)
        : DaggerfallDungeonTopView.AllLayerId;
}

/// <summary>
///     The textured top views of a Daggerfall dungeon (owner rulings 2026-10-13 and 2026-10-26: 2D follows 3D): "All", the
///     up-facing front of every surface of the very scene document the dungeon's 3D view opens (<see cref="WorldTopDown" />),
///     and one slice per 256-unit storey, what lies below the storey's cut (<see cref="TopDownSurfaceSet.Below" />), all on
///     one ladder, one exclusive group, the start storey visible (owner call O-2).
/// </summary>
/// <remarks>
///     <para>
///         <b>No engine counterpart.</b> FALL.EXE's dungeon automap (its fog, the AMF file) is not read; the slices are a
///         presentation choice measured on the data, not the engine's (Open item O-12): with fronts only the top is an
///         interior floor under a ceiling on 98.54% of the area (use-weighted, verifier dungeons-3), 31.17% of the covered
///         area hides another floor more than 64 units below (dungeons-4), and floors lie on a 256-unit lattice (94.0%,
///         dungeons-5), so slices at that lattice recover nearly every floor (98.30% at 256 k + 255, dungeons-6).
///     </para>
///     <para>
///         <b>Scene.</b> <see cref="Scene" /> is <see cref="DaggerfallDungeonSceneBuilder.Build" />'s own document (one
///         identity instance of the dungeon's composed geometry), so the top view walks the 3D view's instance, never a
///         copy (design review DR-S9). Fronts only: <see cref="TopDownBuildOptions.DrawsBothSides" /> stays off,
///         because the XnGine materials are double-sided and with both sides a ceiling's back is the top on 97% and
///         more (dungeons-3). The hidden sets are the adapter's (the editor set: the models FALL.EXE never loads or
///         deletes off the grid origin, which cover no pixel center from above in the three named dungeons,
///         dungeons-8). The flats the scene places (TEXTURE.199 markers excepted, which build no sprite) are drawn as
///         their sprites laid flat at the game's size, each at the height of its stored point
///         (<see cref="DaggerfallTopViewFlats.LayAtStoredPoint" />: the height of the Objects layer's dot, which sits
///         on the sprite's bottom edge, and of the start storey), so a flat shows in the slice of its stored point's
///         storey: the review measured that slice differing from the storey of the floor the flat stands on for 175 of
///         the 7,763 non-editor retail placements (2.25%), against 369 (4.75%) at the sprite's top.
///     </para>
///     <para>
///         <b>Storeys.</b> <see cref="Storeys" /> reads no mesh (the layers exist before any tile builds): the storey of
///         every model object the 3D default draws (the model categories of <see cref="DaggerfallDungeonMarkers.Category(DaggerfallScenePlacedBlock, DaggerfallSceneObject, bool)" />,
///         never the unloaded or deleted ones), floor(height / 256), every k from the lowest minus one to the highest, plus
///         the start storey when outside, capped at <see cref="MaximumStoreyLayers" /> (beyond the cap only the start storey
///         is offered, and the "All" layer's label says why). A floor more than 256 below every object origin of its block
///         gets no slice of its own (approximation A-D2); a storey with no floor draws as the one below it. Slice k keeps
///         what lies strictly below 256 (k + 1) - 0.5 block units (<see cref="Cut" />), so a floor on the lattice line at
///         256 (k + 1) belongs to storey k + 1 and furniture tops and stairs up to 255.5 above a floor show in its storey
///         (approximation A-D3; the offset is a presentation choice, review DR-N7). The start storey is the start marker's,
///         floor(height / 256), and only the marker's (review DR-S5: the block-center fallback has height 0 and says
///         nothing about a storey); the marker's height is its stored point, unlifted (BMT does not apply RE-26's sprite
///         lift).
///     </para>
///     <para>
///         <b>Ladder.</b> The block squares padded by <see cref="Padding" /> (512: the largest retail overhang is 256,
///         S0000005 west, dungeons-9, and a float32 rotation must not push a corner past an exact boundary, review DR-S8),
///         in 256-unit cells at 128 pixels a cell (0.5 pixel a block unit, approximation A-D1) down to 1. No cell grid.
///     </para>
///     <para>
///         <b>Memory.</b> The "All" set is built once (<see cref="DaggerfallDungeonTopViewSurfaces" />); each slice is a cut
///         of it that shares its materials and decoded images and holds only its own triangles, bins and census
///         (<see cref="TopDownSurfaceSet.SurfaceBytes" />), built when its layer first shows (review DR-S2).
///     </para>
/// </remarks>
internal static class DaggerfallDungeonTopView
{
    /// <summary>The "All" layer.</summary>
    public const string AllLayerId = "daggerfall.dungeon.top";

    /// <summary>The "All" layer's label.</summary>
    public const string AllLayerLabel = "Top view (textures), all storeys";

    /// <summary>The prefix of a storey's layer identity (the storey index follows, invariant culture).</summary>
    public const string StoreyLayerPrefix = "daggerfall.dungeon.top.storey.";

    /// <summary>The exclusive group every top-view layer shares, so one shows at a time.</summary>
    public const string ExclusiveGroupId = "daggerfall.dungeon.top-views";

    /// <summary>A storey's height in block units, the floor lattice (dungeons-5).</summary>
    public const int StoreyUnits = 256;

    /// <summary>How far below the next lattice line a slice is cut, in block units (review DR-N7).</summary>
    public const double CutBelowLattice = 0.5;

    /// <summary>The ladder's cell side in block units.</summary>
    public const int CellUnits = 256;

    /// <summary>The finest level: 128 pixels a 256-unit cell, 0.5 pixel a block unit (approximation A-D1).</summary>
    public const int FinestPixelsPerCell = 128;

    /// <summary>Block units the ladder extends beyond the block squares on every side (see the type remarks).</summary>
    public const double Padding = 512;

    /// <summary>The most storey layers a map offers (with "All" and the other layers within Shared's 128).</summary>
    public const int MaximumStoreyLayers = 64;

    /// <summary>A storey's layer identity.</summary>
    /// <param name="storey">The storey index (negative below height 0).</param>
    /// <returns>The identity, for example <c>daggerfall.dungeon.top.storey.-2</c>.</returns>
    public static string StoreyLayerId(int storey)
    {
        return StoreyLayerPrefix + storey.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>A storey's layer label.</summary>
    /// <param name="storey">The storey index.</param>
    /// <returns>The label: what the slice keeps.</returns>
    public static string StoreyLayerLabel(int storey)
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"Top view (textures), up to storey {storey} (below height {StoreyUnits * (storey + 1L)})");
    }

    /// <summary>The storey of a height: floor(height / 256).</summary>
    /// <param name="height">The height in block units, positive up.</param>
    /// <returns>The storey index.</returns>
    public static int StoreyOf(double height)
    {
        return (int)Math.Floor(height / StoreyUnits);
    }

    /// <summary>The cut of a storey's slice in document units: 256 x (256 (k + 1) - 0.5).</summary>
    /// <param name="storey">The storey index.</param>
    /// <returns>The height, along the projection's up direction, below which the slice keeps surfaces.</returns>
    public static double Cut(int storey)
    {
        return DaggerfallWorldFrame.NativeUnitsPerBlockUnit * (StoreyUnits * (storey + 1.0) - CutBelowLattice);
    }

    /// <summary>
    ///     The ladder: the block squares padded by <see cref="Padding" />, 128 pixels a 256-unit cell down to 1; null when
    ///     the dungeon uses no slot.
    /// </summary>
    /// <param name="level">The level.</param>
    /// <returns>The ladder, or null.</returns>
    public static TopDownLevelLadder? Ladder(DaggerfallDungeonLevel level)
    {
        ArgumentNullException.ThrowIfNull(level);
        if (DaggerfallWorldFrame.BlocksBounds(level.Cells) is not { } blocks)
        {
            return null;
        }

        var pad = (int)(Padding / CellUnits);
        return TopDownLevelLadder.ForCells(new MapPoint(blocks.X - Padding, blocks.Y - Padding), CellUnits,
            (int)Math.Round(blocks.Width / CellUnits) + 2 * pad, (int)Math.Round(blocks.Height / CellUnits) + 2 * pad,
            FinestPixelsPerCell);
    }

    /// <summary>
    ///     The options: the ladder, the adapter's hidden sets, the flats laid flat
    ///     at their stored points (<see cref="DaggerfallTopViewFlats.LayAtStoredPoint" />), fronts only.
    /// </summary>
    /// <param name="ladder">The ladder.</param>
    /// <returns>The options.</returns>
    public static TopDownBuildOptions Options(TopDownLevelLadder ladder)
    {
        ArgumentNullException.ThrowIfNull(ladder);
        return new TopDownBuildOptions(ladder)
        {
            LayBillboard = DaggerfallTopViewFlats.LayAtStoredPoint,
            HiddenLayerSets = new HashSet<string>(DaggerfallWorldDocumentSource.HiddenLayerSets, StringComparer.Ordinal)
        };
    }

    /// <summary>The scene the top view walks: the dungeon's 3D scene document itself (see the type remarks).</summary>
    /// <param name="level">The level.</param>
    /// <param name="content">The source's content provider (the document carries it; the top view never calls it).</param>
    /// <returns>The scene.</returns>
    public static WorldSceneDocument Scene(DaggerfallDungeonLevel level, IWorldSceneContentProvider content)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(content);
        // The frame clear is the document's screen background, which a top view never reads.
        return DaggerfallDungeonSceneBuilder.Build(level, content, DaggerfallDungeonSceneBuilder.FrameClear(null, null))
            .Document;
    }

    /// <summary>Builds the dungeon's "All" surface set through the adapter's own gate-free model read.</summary>
    /// <param name="level">The level.</param>
    /// <param name="content">The source's content provider, which the scene document carries.</param>
    /// <param name="ladder">The ladder (<see cref="Ladder" />).</param>
    /// <param name="loadModel">The adapter's gate-free model read by key.</param>
    /// <param name="cancellationToken">Cancels the build.</param>
    /// <returns>The surface set.</returns>
    public static Task<TopDownSurfaceSet> BuildAsync(DaggerfallDungeonLevel level, IWorldSceneContentProvider content,
        TopDownLevelLadder ladder, Func<string, CancellationToken, ValueTask<ModelDocument?>> loadModel,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(loadModel);
        return WorldTopDown.BuildAsync(Scene(level, content), loadModel, Options(ladder), cancellationToken);
    }

    /// <summary>The start marker's storey, or null when the dungeon's start is not its marker (see the type remarks).</summary>
    /// <param name="level">The level.</param>
    /// <returns>The storey, or null.</returns>
    public static int? StartStorey(DaggerfallDungeonLevel level)
    {
        ArgumentNullException.ThrowIfNull(level);
        var start = DaggerfallDungeonSceneBuilder.Start(level);
        return start.Kind == DaggerfallDungeonStartKind.StartMarker ? StoreyOf(start.Height) : null;
    }

    /// <summary>The storeys a dungeon's map offers (see the type remarks); reads no mesh.</summary>
    /// <param name="level">The level.</param>
    /// <returns>The storeys.</returns>
    public static DaggerfallDungeonStoreys Storeys(DaggerfallDungeonLevel level)
    {
        ArgumentNullException.ThrowIfNull(level);
        var start = StartStorey(level);
        int? lowest = null;
        int? highest = null;
        foreach (var slot in level.Blocks.Slots)
        {
            if (DaggerfallDungeonLevel.BlockOf(slot) is not { } block)
            {
                continue;
            }

            var placed = new DaggerfallScenePlacedBlock(slot.Slot, block, slot.Cell.X, slot.Cell.Z);
            foreach (var entry in block.Objects)
            {
                var category = DaggerfallDungeonMarkers.Category(placed, entry, slot.Cell.IsStartingBlock);
                if (category != DaggerfallDungeonLegend.Model && category != DaggerfallDungeonLegend.ActionModel)
                {
                    continue;
                }

                var storey = StoreyOf(DaggerfallWorldFrame.Height(entry.Object.YPos));
                lowest = Math.Min(lowest ?? storey, storey);
                highest = Math.Max(highest ?? storey, storey);
            }
        }

        if (lowest is not { } low || highest is not { } high)
        {
            return new DaggerfallDungeonStoreys(start is { } only ? new[] { only } : Array.Empty<int>(), start, null);
        }

        var first = low - 1;
        var span = high - first + 1;
        if (span > MaximumStoreyLayers)
        {
            return new DaggerfallDungeonStoreys(start is { } kept ? new[] { kept } : Array.Empty<int>(), start, string.Create(
                CultureInfo.InvariantCulture,
                $"the objects span {span} storeys ({first} to {high}), more than the {MaximumStoreyLayers} layers a map offers, so only the start storey has a slice"));
        }

        var offered = Enumerable.Range(first, span).ToList();
        if (start is { } outside && !offered.Contains(outside))
        {
            offered.Add(outside);
            offered.Sort();
        }

        return new DaggerfallDungeonStoreys(offered, start, null);
    }
}

/// <summary>
///     A dungeon's shared "All" surface set (see <see cref="DaggerfallDungeonTopView" />): built once, on the first demand
///     of any of its tile sources, under a lifetime linked from the entry's and the source's (never one tile worker's
///     token, so a storey retiring early does not cancel the others); each storey's slice is a cut of it. Released when
///     the last of its tile sources retires, or abandoned when the map's preparation fails.
/// </summary>
internal sealed class DaggerfallDungeonTopViewSurfaces : IDisposable
{
    private readonly Lazy<Task<TopDownSurfaceSet>> _all;
    private readonly CancellationTokenSource _lifetime;
    private int _released;
    private int _remaining;

    /// <summary>Creates the shared build; nothing is read until a tile source asks.</summary>
    /// <param name="build">The "All" build (the source's gated surface build).</param>
    /// <param name="entryLifetime">The map entry's lifetime.</param>
    /// <param name="ownerLifetime">The world source's lifetime.</param>
    /// <param name="holders">How many tile sources share the build (it is released after the last retires).</param>
    public DaggerfallDungeonTopViewSurfaces(Func<CancellationToken, Task<TopDownSurfaceSet>> build,
        CancellationToken entryLifetime, CancellationToken ownerLifetime, int holders)
    {
        ArgumentNullException.ThrowIfNull(build);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(holders);
        _lifetime = CancellationTokenSource.CreateLinkedTokenSource(entryLifetime, ownerLifetime);
        var token = _lifetime.Token;
        _remaining = holders;
        _all = new Lazy<Task<TopDownSurfaceSet>>(() => build(token), LazyThreadSafetyMode.ExecutionAndPublication);
    }

    /// <summary>The "All" set, built once; the token cancels only this wait.</summary>
    /// <param name="cancellationToken">Cancels the wait.</param>
    /// <returns>The set.</returns>
    public Task<TopDownSurfaceSet> AllAsync(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _released) != 0, this);
        return _all.Value.WaitAsync(cancellationToken);
    }

    /// <summary>A storey's slice: the "All" set cut at the storey's height (<see cref="DaggerfallDungeonTopView.Cut" />).</summary>
    /// <param name="storey">The storey.</param>
    /// <param name="cancellationToken">Cancels the wait and the cut.</param>
    /// <returns>The slice.</returns>
    public async Task<TopDownSurfaceSet> BelowAsync(int storey, CancellationToken cancellationToken)
    {
        var all = await AllAsync(cancellationToken).ConfigureAwait(false);
        return await Task.Run(() => all.Below(DaggerfallDungeonTopView.Cut(storey), cancellationToken),
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>A tile source's retirement: the last one releases the build (see the type summary).</summary>
    /// <param name="tiles">The retired tile source (unused; the signature of a retirement callback).</param>
    public void Retired(TopDownTileSource tiles)
    {
        _ = tiles;
        if (Interlocked.Decrement(ref _remaining) == 0)
        {
            Abandon();
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        Abandon();
    }

    /// <summary>Cancels the build and disposes its lifetime once the build has ended (at most once).</summary>
    public void Abandon()
    {
        if (Interlocked.Exchange(ref _released, 1) != 0)
        {
            return;
        }

        _lifetime.Cancel();
        if (_all.IsValueCreated)
        {
            _ = _all.Value.ContinueWith(static (_, state) => ((CancellationTokenSource)state!).Dispose(), _lifetime,
                CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }
        else
        {
            _lifetime.Dispose();
        }
    }
}
