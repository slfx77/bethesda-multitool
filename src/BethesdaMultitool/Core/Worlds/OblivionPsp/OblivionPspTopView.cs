using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Rendering.TopDown;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>
///     The textured top view of an Oblivion PSP zone: the up-facing fronts of the very scene the 3D view draws (the render
///     world with its baked lights, every placed object as its own instance, their alpha classes), through the route Arena's
///     top view uses (<see cref="WorldTopDown" /> over a <see cref="TopDownTileSource" />), the 2D map's default picture.
/// </summary>
/// <remarks>
///     <para>
///         <b>What it hides</b> (psp-map-and-picking design R5; verifier V-1 to V-5). The adapter's default-off
///         <c>scene.editor</c> set (the placements the game hides at load; Shared's world lowering draws default-off sets,
///         so it must be named: with Rhalta_4_Demo's 12 hidden containers drawn, 6,101 pixels change by more than 8) and
///         <c>scene.ceilings</c> (the sky-dome models held by ordinary placements, <see cref="OblivionPspZoneModelParts.IsCeiling" />,
///         whose fronts would paint 3.6 to 29 times the footprint, Anticlere_1's empty area included). The
///         <c>CSkyDome</c> domes drop out by their sky presentation (the surface builder skips sky subtrees).
///     </para>
///     <para>
///         <b>Both sides</b> (design review S-1): a CULLNONE atomic shows its back from above, as the GE draws it
///         (<see cref="TopDownBuildOptions.DrawsBothSides" />); this is safe only because the ceilings set holds the dome
///         models: the near miss, RhaltaOb_7 entity 77 (Skydome_1_clouds, CULLNONE, scale 49.72) drawn from both sides,
///         covers 2,735,276 more pixels. With the domes hidden the change is small (Rhalta_2 1,522 pixels, Hub_3 18).
///     </para>
///     <para>
///         <b>Ladder</b> (Inferred design, MEASURED inputs): from the footprint's corner
///         (<see cref="OblivionPspWorldFrame.Footprint" />, design review S-8), level 0 at
///         <see cref="FinestPixelsPerUnit" /> pixels a unit halved while the finest level exceeds
///         <see cref="FinestSampleBudget" /> samples, each further level half the last down to one 512-pixel tile
///         (2007-1-31: 40 zones at 64, 28 at 32, 4 at 16).
///     </para>
///     <para>
///         <b>Stated approximations</b>: the top view multiplies texel and vertex color in linear light as glTF does (that
///         the 3D view's renderer does the same is Inferred), darker than the GE's 8-bit modulate by a mean of 4.8 to 5.1
///         levels of 255 (Rhalta_2, Hub_3, RhaltaOb_7; 4.05 on Hub_2); it is a static picture (the 3D view's Layers toggles
///         do not repaint it); a placement outside the world's footprint is clipped; at 32 or 16 pixels a unit some texels
///         average.
///     </para>
/// </remarks>
internal static class OblivionPspTopView
{
    /// <summary>The top view's layer.</summary>
    public const string TopLayerId = "oblivion-psp.top";

    /// <summary>The top view's label.</summary>
    public const string TopLayerLabel =
        "Top view (as the 3D view draws it: placed objects, baked lighting, alpha)";

    /// <summary>The exclusive group the top view and the stored-color picture share (one shows at a time).</summary>
    public const string PictureGroup = "oblivion-psp.picture";

    /// <summary>The finest density the ladder starts from: the stored picture's largest, 64 pixels a unit.</summary>
    public const double FinestPixelsPerUnit = OblivionPspWorldMapRaster.MaximumPixelsPerUnit;

    /// <summary>The finest level's sample budget: the density halves while the level holds more samples.</summary>
    public const long FinestSampleBudget = 8192L * 8192;

    /// <summary>The ladder's level bound (<see cref="TopDownLevelLadder" /> accepts at most 24).</summary>
    public const int MaximumLevels = 24;

    /// <summary>The ladder of a zone's footprint (see the type remarks).</summary>
    /// <param name="footprint">The world's footprint (<see cref="OblivionPspWorldFrame.Footprint" />).</param>
    /// <returns>The ladder.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The footprint is not finite and positive.</exception>
    public static TopDownLevelLadder Ladder(MapRectangle footprint)
    {
        if (!(footprint.Width > 0) || !(footprint.Height > 0) || !double.IsFinite(footprint.Width) ||
            !double.IsFinite(footprint.Height))
        {
            throw new ArgumentOutOfRangeException(nameof(footprint), "A zone footprint must be finite and positive.");
        }

        var density = FinestPixelsPerUnit;
        while (density > 1 && Samples(footprint, density) > FinestSampleBudget)
        {
            density /= 2;
        }

        var longer = Math.Max(Math.Ceiling(footprint.Width * density), Math.Ceiling(footprint.Height * density));
        var levels = 1 + Math.Max(0, (int)Math.Ceiling(Math.Log2(longer / TopDownLevelLadder.MaximumTilePixels)));
        return new TopDownLevelLadder(new MapPoint(footprint.X, footprint.Y), density, Math.Min(levels, MaximumLevels),
            footprint.Width, footprint.Height);
    }

    /// <summary>
    ///     The options of a zone's top view: its ladder, the hidden sets (the adapter's 3D defaults and
    ///     <c>scene.ceilings</c>) and both sides of CULLNONE atomics (see the type remarks).
    /// </summary>
    /// <param name="footprint">The world's footprint.</param>
    /// <returns>The options.</returns>
    public static TopDownBuildOptions Options(MapRectangle footprint)
    {
        var hidden = new HashSet<string>(OblivionPspWorldDocumentSource.HiddenLayerSets, StringComparer.Ordinal)
        {
            SceneLayerKinds.LayerId(SceneLayerKinds.Ceilings)
        };
        return new TopDownBuildOptions(Ladder(footprint))
        {
            HiddenLayerSets = hidden,
            DrawsBothSides = true
        };
    }

    /// <summary>
    ///     Builds a zone's surface set over its split scene, each model read from the parts themselves (never through the
    ///     scene's content provider, whose loads wait on the source's gate the caller holds).
    /// </summary>
    /// <param name="scene">The zone's split scene (<see cref="OblivionPspWorldSceneBuilder.Build(OblivionPspZoneModelParts, IWorldSceneContentProvider)" />).</param>
    /// <param name="parts">The parts the scene's keys name.</param>
    /// <param name="footprint">The world's footprint.</param>
    /// <param name="cancellationToken">Cancels the build.</param>
    /// <returns>The surface set.</returns>
    public static Task<TopDownSurfaceSet> BuildAsync(WorldSceneDocument scene, OblivionPspZoneModelParts parts,
        MapRectangle footprint, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(parts);
        return WorldTopDown.BuildAsync(scene,
            (key, _) => new ValueTask<ModelDocument?>(parts.TryGetModel(key, out var model) ? model : null),
            Options(footprint), cancellationToken);
    }

    /// <summary>The samples of a footprint's finest level at a density.</summary>
    private static double Samples(MapRectangle footprint, double density)
    {
        return Math.Ceiling(footprint.Width * density) * Math.Ceiling(footprint.Height * density);
    }
}
