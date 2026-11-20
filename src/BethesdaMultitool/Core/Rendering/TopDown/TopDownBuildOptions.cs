using System.Collections.Frozen;
using System.Numerics;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Rendering.TopDown;

/// <summary>
///     What an adapter tells the top-view builder about its world (textured 2D maps design, section 3.6): the ladder, the
///     layer sets the top view hides, how a tie between coplanar surfaces resolves, whether a surface's back shows from
///     above, how a billboard is drawn, and the cell grid of the direct path.
/// </summary>
/// <param name="Ladder">The resolution ladder; the finest level decides footprints and the triangle bins.</param>
internal sealed record TopDownBuildOptions(TopDownLevelLadder Ladder)
{
    private readonly int? _maximumReductionSteps;

    /// <summary>
    ///     The layer sets the top view hides, the adapter's plus its own (Arena hides <c>scene.ceilings</c>), passed to the
    ///     3D view's own lowering (<c>WorldSceneLayerLowering</c>); empty by default.
    /// </summary>
    public IReadOnlySet<string> HiddenLayerSets { get; init; } = FrozenSet<string>.Empty;

    /// <summary>
    ///     A kept triangle's tie priority: at equal height (within <see cref="TopDownRasterizer.HeightTolerance" />) the
    ///     higher priority wins, then the earlier triangle in document order. Null gives every triangle 0.
    /// </summary>
    public Func<TopDownTriangleTraits, int>? TiePriority { get; init; }

    /// <summary>
    ///     Whether the engine shows the back of a double-sided surface from above, so a double-sided triangle is kept with
    ///     either side up; off by default (no adapter sets it yet).
    /// </summary>
    public bool DrawsBothSides { get; init; }

    /// <summary>
    ///     How the top view draws a billboard node (a node with a typed <see cref="SceneNode.Billboard" />), or null,
    ///     the default, to skip every billboard with the nodes under it (it stands upright and faces the camera, so it
    ///     is no surface from above). Given the document, the billboard node and its placed world transform (its local
    ///     transform times its parent's), the adapter returns the node-to-document transform that lays the node's own
    ///     mesh flat with its front up, as its engine would draw it under a camera looking straight down, or null to
    ///     skip that node; the laid mesh is then walked as any surface
    ///     (<see cref="TopDownCensus.LaidBillboardNodes" />), the nodes under it skipped. Daggerfall's flats:
    ///     <c>DaggerfallTopViewFlats.Lay</c>.
    /// </summary>
    public Func<ModelDocument, SceneNode, Matrix4x4, Matrix4x4?>? LayBillboard { get; init; }

    /// <summary>
    ///     The cell grid of the direct path (<see cref="TopDownSurfaceSet.HasDirectPath" />), or null for a world whose
    ///     surfaces are not cell-aligned, which always renders by reduction.
    /// </summary>
    public TopDownCellGrid? CellGrid { get; init; }

    /// <summary>
    ///     How many 2 x 2 reductions a coarse level of the reduction path takes at most (bos-map-layers, design 3.A.1): null,
    ///     the default, keeps the definition of <see cref="TopDownLevelLadder" />, level k the 2^k box reduction of level 0;
    ///     a value s makes every level k above s the 2^s box reduction of a raster sampled directly at level k - s's density,
    ///     levels 0 to s staying reductions of level 0. A stated approximation of the adapter that sets it (Brotherhood of
    ///     Steel: 2), bounding a coarse tile's cost to 4^s of its pixels; the direct path ignores it.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is below 1.</exception>
    public int? MaximumReductionSteps
    {
        get => _maximumReductionSteps;
        init
        {
            if (value is < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(MaximumReductionSteps), value,
                    "A bounded reduction takes at least one step.");
            }

            _maximumReductionSteps = value;
        }
    }
}

/// <summary>A grid of square cells in map units (Arena: the 128-unit voxel from the level's north-west corner).</summary>
/// <param name="Origin">The map point of cell (0, 0)'s corner with the smallest x and y.</param>
/// <param name="CellSize">A cell's side in map units.</param>
/// <param name="Columns">The grid's columns, along map x.</param>
/// <param name="Rows">The grid's rows, along map y.</param>
internal readonly record struct TopDownCellGrid(MapPoint Origin, double CellSize, int Columns, int Rows);

/// <summary>What an adapter's tie priority sees of a kept triangle.</summary>
/// <param name="MaterialName">The triangle's material name.</param>
/// <param name="Horizontal">Whether its three corners lie at one height.</param>
/// <param name="DuDx">Texture u per map unit along map x.</param>
/// <param name="DuDy">Texture u per map unit along map y.</param>
/// <param name="DvDx">Texture v per map unit along map x.</param>
/// <param name="DvDy">Texture v per map unit along map y.</param>
internal readonly record struct TopDownTriangleTraits(
    string MaterialName,
    bool Horizontal,
    double DuDx,
    double DuDy,
    double DvDx,
    double DvDy);
