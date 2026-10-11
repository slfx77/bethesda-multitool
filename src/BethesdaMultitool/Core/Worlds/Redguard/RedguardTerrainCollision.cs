using System.Numerics;
using BethesdaMultitool.Core.Formats.Redguard;
using Slfx77.Multitool.Core.Presentation;

namespace BethesdaMultitool.Core.Worlds.Redguard;

/// <summary>
///     Walk collision over a Redguard terrain: RG.EXE's own ground height, in the document frame
///     (<see cref="RedguardWorldFrame" />: native units, +Y up).
/// </summary>
/// <remarks>
///     <para>
///         <b>Ground</b> (RG-F2, <c>docs/formats/redguard-rg-exe-flats-and-scape-20261006.md</c> section 2). RG.EXE's
///         ground routine FUN_00351128 finds the cell (x &gt;&gt; 8, (65,536 - z) &gt;&gt; 8) and always evaluates the plane
///         of the triangle (00, 01, 11) when frac(65,536 - z) &gt; frac(x), else (00, 11, 10), flagged quad or not, which is
///         the (cx, cz)-(cx+1, cz+1) diagonal the renderer draws (FUN_003600E5) and the scene's terrain mesh is split on
///         (<see cref="RedguardTerrainMeshBuilder" />). Corner heights go through <see cref="RedguardWldFile.HeightTable" />.
///         RG.EXE returns the height rounded to a whole world unit (-((h + 0x80) &gt;&gt; 8)); this provider returns the
///         plane itself, which is the drawn terrain surface exactly and within half a world unit of the engine (emulated on
///         28,680 ISLAND samples in nonplanar quads, the plane within 0.5 of the engine on all of them; the other diagonal
///         and the bilinear patch miss by up to 481 and 246 units).
///     </para>
///     <para>
///         <b>Extent.</b> The ground exists over the 255 x 255 quads the terrain mesh draws (cells 0 to 254 on each axis);
///         elsewhere there is none, and a horizontal move that would leave the terrain is refused, sliding along X, then Z,
///         as Arena's voxel collision slides.
///     </para>
///     <para>
///         <b>Alone</b> it knows only the terrain: meshes (houses, docks, bridges, stairs) neither stop nor carry a walker,
///         there is no ceiling and no slope limit, and a move off the terrain's quads is refused. The terrain is a height
///         field, so the ground is reported under the eye even when the eye is below it, and the walker rises onto it
///         (RG.EXE's terrain floor search has no upper bound either, B6).
///     </para>
///     <para>
///         <b>The world documents' ground collision</b> (B13, 2026-10-10; <see cref="RedguardWorldSceneBuilder" />): the
///         shared presenter leaves the terrain's nodes (<c>scene.terrain</c>) out of its geometry collision and asks this
///         provider for ground only, beside the statics and objects walked with Cyrus's body
///         (<see cref="RedguardWalkMotion" />), so the walker stands on the higher of the terrain and a mesh within the step
///         and is stopped by the meshes alone, as RG.EXE walks the terrain only as a floor. Its refusal at the terrain's edge
///         does not apply there. It also serves the start pose's ground (<see cref="WorldGround" />).
///     </para>
/// </remarks>
internal sealed class RedguardTerrainCollision : ICameraCollisionProvider
{
    private const int Quads = RedguardWldFile.MapSize - 1;

    /// <summary>Wraps a parsed terrain.</summary>
    /// <param name="terrain">The WLD.</param>
    public RedguardTerrainCollision(RedguardWldFile terrain)
    {
        ArgumentNullException.ThrowIfNull(terrain);
        Terrain = terrain;
    }

    /// <summary>The terrain.</summary>
    public RedguardWldFile Terrain { get; }

    /// <inheritdoc />
    public bool CanSampleGround => true;

    /// <inheritdoc />
    public bool CanSampleCeiling => false;

    /// <inheritdoc />
    public bool CanResolveHorizontal => true;

    /// <summary>
    ///     RG.EXE's ground plane at a world position (see the type remarks), in world units with +Y up (the engine's world Y
    ///     is down; this is minus it, unrounded).
    /// </summary>
    /// <param name="terrain">The WLD.</param>
    /// <param name="x">The world x.</param>
    /// <param name="z">The world z.</param>
    /// <returns>The height, or null off the terrain's quads.</returns>
    public static double? WorldGround(RedguardWldFile terrain, double x, double z)
    {
        ArgumentNullException.ThrowIfNull(terrain);
        if (!double.IsFinite(x) || !double.IsFinite(z))
        {
            return null;
        }

        var row = RedguardWldFile.WorldExtent - z;
        var cellX = Math.Floor(x / RedguardWldFile.WorldUnitsPerCell);
        var cellZ = Math.Floor(row / RedguardWldFile.WorldUnitsPerCell);
        if (cellX < 0 || cellZ < 0 || cellX >= Quads || cellZ >= Quads)
        {
            return null;
        }

        var cx = (int)cellX;
        var cz = (int)cellZ;
        var fx = x / RedguardWldFile.WorldUnitsPerCell - cx;
        var fz = row / RedguardWldFile.WorldUnitsPerCell - cz;
        double h00 = RedguardWldFile.HeightTable[terrain.HeightIndexAt(cx, cz)];
        double h10 = RedguardWldFile.HeightTable[terrain.HeightIndexAt(cx + 1, cz)];
        double h01 = RedguardWldFile.HeightTable[terrain.HeightIndexAt(cx, cz + 1)];
        double h11 = RedguardWldFile.HeightTable[terrain.HeightIndexAt(cx + 1, cz + 1)];
        return fz > fx
            ? h00 + (h11 - h01) * fx + (h01 - h00) * fz
            : h00 + (h10 - h00) * fx + (h11 - h10) * fz;
    }

    /// <summary>The ground under a document position, in document units.</summary>
    /// <param name="x">The document X.</param>
    /// <param name="z">The document Z.</param>
    /// <returns>The ground's document Y, or null off the terrain.</returns>
    public float? Ground(float x, float z)
    {
        var point = RedguardWorldFrame.FromDocument(x, z);
        return WorldGround(Terrain, point.X, RedguardWorldFrame.Extent - point.Y) is { } height
            ? (float)(height * RedguardWorldFrame.NativeUnitsPerWorldUnit)
            : null;
    }

    /// <inheritdoc />
    public float? SampleGround(Vector3 eye, Vector3 worldUp, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Ground(eye.X, eye.Z);
    }

    /// <inheritdoc />
    public float? SampleCeiling(Vector3 eye, Vector3 worldUp, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return null;
    }

    /// <inheritdoc />
    public Vector3 ResolveHorizontal(Vector3 eye, Vector3 requestedDisplacement, Vector3 worldUp,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Ground(eye.X + requestedDisplacement.X, eye.Z + requestedDisplacement.Z) is not null)
        {
            return requestedDisplacement;
        }

        if (requestedDisplacement.X != 0 && Ground(eye.X + requestedDisplacement.X, eye.Z) is not null)
        {
            return new Vector3(requestedDisplacement.X, 0, 0);
        }

        if (requestedDisplacement.Z != 0 && Ground(eye.X, eye.Z + requestedDisplacement.Z) is not null)
        {
            return new Vector3(0, 0, requestedDisplacement.Z);
        }

        return Vector3.Zero;
    }
}
