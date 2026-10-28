using System.Numerics;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;
using Slfx77.Multitool.Core.Presentation;

namespace BethesdaMultitool.Core.Worlds.Daggerfall;

/// <summary>
///     The ground of a Daggerfall wilderness: FALL.EXE's own height of a point (sub_14B45B, <see cref="DaggerfallTerrainQuery" />)
///     over the resident terrain, in the document frame (<see cref="DaggerfallWildernessUnits" />: native units, +Y up).
/// </summary>
/// <remarks>
///     <para>
///         <b>Ground.</b> A document position (x, z) is the engine position X = floor(X0 + x / 256), Z = floor(Ztop0 - z /
///         256); the ground there is 256 x the engine's integer height (its triangle's plane, rounded as FALL.EXE rounds it),
///         not an interpolated surface. It exists over the drawn quads (map columns and rows 0 to 254, approximation A7);
///         elsewhere there is none.
///     </para>
///     <para>
///         <b>Walls.</b> None of its own: as the world document's ground collision (<c>WorldSceneGroundCollision</c> over
///         <c>scene.terrain</c>, as Redguard's world documents walk their terrain), the presenter walks the city's models
///         and leaves the terrain to this provider for the floor. Used alone, a horizontal move that would leave the drawn
///         quads is refused, sliding along X, then Z, as <see cref="Redguard.RedguardTerrainCollision" /> does.
///     </para>
/// </remarks>
internal sealed class DaggerfallTerrainCollision : ICameraCollisionProvider
{
    private const double Extent = (double)DaggerfallTerrainTables.TileUnits * (DaggerfallTerrainMaps.Side - 1);

    /// <summary>Wraps a level's resident terrain.</summary>
    /// <param name="maps">The resident terrain.</param>
    /// <param name="x0">The block's X0.</param>
    /// <param name="ztop0">The block's Ztop0.</param>
    public DaggerfallTerrainCollision(DaggerfallTerrainMaps maps, long x0, long ztop0)
    {
        ArgumentNullException.ThrowIfNull(maps);
        Maps = maps;
        X0 = x0;
        Ztop0 = ztop0;
    }

    /// <summary>Wraps a loaded wilderness.</summary>
    /// <param name="level">The wilderness.</param>
    public DaggerfallTerrainCollision(DaggerfallWildernessLevel level)
        : this(Require(level).Maps, level.X0, level.Ztop0)
    {
    }

    /// <summary>The resident terrain.</summary>
    public DaggerfallTerrainMaps Maps { get; }

    /// <summary>The block's X0.</summary>
    public long X0 { get; }

    /// <summary>The block's Ztop0.</summary>
    public long Ztop0 { get; }

    /// <inheritdoc />
    public bool CanSampleGround => true;

    /// <inheritdoc />
    public bool CanSampleCeiling => false;

    /// <inheritdoc />
    public bool CanResolveHorizontal => true;

    /// <summary>The ground under a document position (see the type remarks), or null off the drawn quads.</summary>
    /// <param name="x">The document X.</param>
    /// <param name="z">The document Z.</param>
    /// <returns>The ground's document Y.</returns>
    public float? Ground(float x, float z)
    {
        if (!float.IsFinite(x) || !float.IsFinite(z))
        {
            return null;
        }

        var mapX = x / (double)DaggerfallWildernessUnits.NativeUnitsPerBlockUnit;
        var mapY = z / (double)DaggerfallWildernessUnits.NativeUnitsPerBlockUnit;
        if (mapX < 0 || mapY < 0 || mapX >= Extent || mapY >= Extent)
        {
            return null;
        }

        var engineX = (int)Math.Floor(X0 + mapX);
        var engineZ = (int)Math.Floor(Ztop0 - mapY);
        return DaggerfallWildernessUnits.NativeUnitsPerBlockUnit *
               (float)DaggerfallTerrainQuery.Height(Maps, engineX, engineZ);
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

    private static DaggerfallWildernessLevel Require(DaggerfallWildernessLevel level)
    {
        ArgumentNullException.ThrowIfNull(level);
        return level;
    }
}
