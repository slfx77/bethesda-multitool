using System.Numerics;
using BethesdaMultitool.Core.Formats.Arena;
using Slfx77.Multitool.Core.Presentation;

namespace BethesdaMultitool.Core.Worlds.Arena;

/// <summary>
///     Walk collision for an Arena level, from its voxel planes and the heights <see cref="ArenaSceneAssembler" /> builds the
///     level's faces at, in the document frame (<see cref="ArenaWorldFrame" />: native units, +Y up).
/// </summary>
/// <remarks>
///     <para>
///         <b>Per voxel</b> (h = the level's wall height, <c>*CEILING</c>, 100 units when the .INF gives none):
///     </para>
///     <list type="bullet">
///         <item>the floor at <see cref="ArenaSceneAssembler.FloorSurface" />: 0, or where the game puts a swimming or
///             falling player's eye over a chasm, less the eye height; over water or lava the eye stays
///             <see cref="SwimClearance" /> above the surface the scene draws (<see cref="ArenaChasmSurfaces.SurfaceDepth" />)
///             where the game's would sit below it, which the game, drawing no surface, never shows (a wilderness river:
///             the game's eye 10 below the floor, the retail surface 8.9375);</item>
///         <item>a MAP1 wall, transparent wall or diagonal is solid from 0 to h (the assembler builds their faces over that
///             span; a diagonal's plate splits the voxel and the whole voxel is treated as solid);</item>
///         <item>a MAP1 raised platform is solid over <see cref="ArenaSceneAssembler.RaisedPlatform" />'s span;</item>
///         <item>a MAP2 voxel with a texture is solid from h to h times one more than its storeys
///             (<see cref="ArenaSceneAssembler.Map2Height" />), the upper storey or arch over the voxel;</item>
///         <item>an interior's ceiling (<see cref="ArenaSceneAssembler.HasInteriorCeiling" />) is a ceiling at h over every
///             voxel that is not a wall.</item>
///     </list>
///     <para>
///         Doors, edge walls, flats and the undocumented MAP1 nibbles do not block: the game opens doors, an edge wall is a
///         plate on one side of an open voxel, and whether a flat blocks is decided by its @FLATS entry and the
///         executable's tables, which are not read here.
///     </para>
///     <para>
///         <b>Queries.</b> Heights are dot products with the supplied world up; the ground is the highest floor or solid top
///         at or below the eye, the ceiling the lowest solid bottom or interior ceiling above it. A horizontal move is
///         refused when a corner of the body's square (half side <see cref="BodyRadius" />) at the destination lies
///         outside the level or in a voxel with a solid span overlapping the body, from the feet plus
///         <see cref="StepHeight" /> up to the eye (the feet are the eye less <see cref="EyeHeight" />); a refused move
///         slides along X, then along Z, else stays. Standing on a wall's top, the wall no longer overlaps the body, so the
///         tops of city walls are walkable.
///     </para>
///     <para>
///         <b>Evidence.</b> The eye height, 60 native units, is the value A.EXE writes to its eye-height word C3D2
///         (<c>mov word ptr [0xc3d2], 0x3c</c> at 0000:A24A and 0000:A287, v1.07; read by the orientation investigation,
///         <c>TestOutput/arena-orientation-re-20261007</c>). The step height and the body radius are presentation choices,
///         not read from the executable.
///     </para>
/// </remarks>
internal sealed class ArenaVoxelCollision : ICameraCollisionProvider
{
    /// <summary>The standing eye height in native units (A.EXE's C3D2, see the type remarks).</summary>
    public const float DefaultEyeHeight = 60f;

    /// <summary>The rise a walker steps onto without being stopped, in native units (a quarter voxel; a choice).</summary>
    public const float DefaultStepHeight = 32f;

    /// <summary>Half the side of the walker's square footprint, in native units (an eighth of a voxel; a choice).</summary>
    public const float DefaultBodyRadius = 16f;

    /// <summary>
    ///     How far above a drawn water or lava surface a swimming walker's eye stays at least, in native units (a choice;
    ///     see the type remarks).
    /// </summary>
    public const float SwimClearance = 2f;

    private const int MaximumSpans = 2;

    /// <summary>The corners of the body's square, in units of <see cref="BodyRadius" />.</summary>
    private static readonly (float X, float Z)[] Corners = [(-1, -1), (1, -1), (-1, 1), (1, 1)];

    private readonly bool[] _ceiling;
    private readonly int _depth;
    private readonly float[] _floor;
    private readonly float[] _spanBottom;
    private readonly int[] _spanCount;
    private readonly float[] _spanTop;
    private readonly int _width;

    /// <summary>Builds the collision of one level.</summary>
    /// <param name="planes">The level's planes.</param>
    /// <param name="kind">The world kind the level is assembled as.</param>
    /// <param name="textures">The level's voxel-texture index (an empty index when its .INF is unavailable).</param>
    /// <param name="platforms">The raised-platform tables; the retail executable's when null, as the assembler.</param>
    /// <param name="eyeHeight">The eye height above the feet.</param>
    /// <param name="stepHeight">The rise stepped onto without being stopped.</param>
    /// <param name="bodyRadius">Half the side of the walker's square footprint.</param>
    /// <param name="waterLines">
    ///     The level's water lines (<see cref="ArenaLevelLibrary.WaterLinesFor" />); full depth when null, which keeps every
    ///     game eye height.
    /// </param>
    public ArenaVoxelCollision(ArenaLevelPlanes planes, ArenaMapKind kind, ArenaInfVoxelTextures textures,
        ArenaRaisedPlatformTable? platforms = null, float eyeHeight = DefaultEyeHeight,
        float stepHeight = DefaultStepHeight, float bodyRadius = DefaultBodyRadius,
        ArenaChasmWaterLines? waterLines = null)
    {
        ArgumentNullException.ThrowIfNull(planes);
        ArgumentNullException.ThrowIfNull(textures);
        if (planes.Width <= 0 || planes.Depth <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(planes), "The planes need at least one column and one row.");
        }
        if (!float.IsFinite(eyeHeight) || eyeHeight <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(eyeHeight));
        }

        if (!float.IsFinite(stepHeight) || stepHeight < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(stepHeight));
        }

        if (!float.IsFinite(bodyRadius) || bodyRadius < 0 || bodyRadius >= ArenaWorldFrame.UnitsPerVoxel / 2)
        {
            throw new ArgumentOutOfRangeException(nameof(bodyRadius));
        }

        platforms ??= ArenaRaisedPlatformTable.Retail;
        waterLines ??= ArenaChasmWaterLines.FullDepth;
        _width = planes.Width;
        _depth = planes.Depth;
        EyeHeight = eyeHeight;
        StepHeight = stepHeight;
        BodyRadius = bodyRadius;
        var scale = ArenaWorldFrame.UnitsPerVoxel;
        var wall = textures.Ceiling.Scale;
        WallHeight = wall * scale;
        var cells = _width * _depth;
        _floor = new float[cells];
        _ceiling = new bool[cells];
        _spanCount = new int[cells];
        _spanBottom = new float[cells * MaximumSpans];
        _spanTop = new float[cells * MaximumSpans];
        var interiorCeiling = ArenaSceneAssembler.HasInteriorCeiling(planes, textures, kind);
        float lowest = 0, highest = WallHeight;
        for (var row = 0; row < _depth; row++)
        {
            for (var column = 0; column < _width; column++)
            {
                var cell = row * _width + column;
                var floorWord = ArenaLevelPlanes.At(planes.Floor, _width, _depth, column, row);
                var floorId = ArenaSceneAssembler.FloorTextureId(floorWord);
                _floor[cell] = ArenaSceneAssembler.FloorSurface(floorId, kind, wall) * scale;
                if (floorId is ArenaSceneAssembler.WetChasmId or ArenaSceneAssembler.LavaChasmId)
                {
                    var surface = -ArenaChasmSurfaces.SurfaceDepth(floorId, kind, waterLines);
                    _floor[cell] = Math.Max(_floor[cell], surface + SwimClearance - eyeHeight);
                }

                lowest = Math.Min(lowest, _floor[cell]);
                var map1 = ArenaLevelPlanes.At(planes.Map1, _width, _depth, column, row);
                var map1Kind = ArenaSceneAssembler.Classify(map1);
                switch (map1Kind)
                {
                    case ArenaVoxelKind.Wall:
                    case ArenaVoxelKind.TransparentWall:
                    case ArenaVoxelKind.Diagonal:
                        AddSpan(cell, 0f, WallHeight);
                        break;
                    case ArenaVoxelKind.RaisedPlatform:
                    {
                        var (offset, thickness) = ArenaSceneAssembler.RaisedPlatform(map1, kind,
                            textures.Ceiling.BoxScale, platforms);
                        AddSpan(cell, offset * scale, (offset + thickness) * scale);
                        break;
                    }
                    default:
                        // Doors, edge walls, flats and the undocumented nibbles do not block (see the type remarks).
                        break;
                }

                var map2 = ArenaLevelPlanes.At(planes.Map2, _width, _depth, column, row);
                if ((map2 & 0x007F) != 0)
                {
                    AddSpan(cell, WallHeight, WallHeight * (ArenaSceneAssembler.Map2Height(map2) + 1));
                }

                _ceiling[cell] = interiorCeiling && map1Kind != ArenaVoxelKind.Wall;
                for (var span = 0; span < _spanCount[cell]; span++)
                {
                    highest = Math.Max(highest, _spanTop[cell * MaximumSpans + span]);
                }
            }
        }

        Bounds = new Bounds3(new Vector3(0, lowest, 0),
            new Vector3(scale * _width, highest, scale * _depth));
    }

    /// <summary>The level's wall height in native units.</summary>
    public float WallHeight { get; }

    /// <summary>The eye height above the feet the horizontal test assumes.</summary>
    public float EyeHeight { get; }

    /// <summary>The rise stepped onto without being stopped.</summary>
    public float StepHeight { get; }

    /// <summary>Half the side of the walker's square footprint.</summary>
    public float BodyRadius { get; }

    /// <summary>The level's bounds: X 0 to 128 W, Z 0 to 128 D, Y from the lowest floor to the highest solid top.</summary>
    public Bounds3 Bounds { get; }

    /// <inheritdoc />
    public bool CanSampleGround => true;

    /// <inheritdoc />
    public bool CanSampleCeiling => true;

    /// <inheritdoc />
    public bool CanResolveHorizontal => true;

    /// <inheritdoc />
    public float? SampleGround(Vector3 eye, Vector3 worldUp, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Ground(eye.X, eye.Z, Vector3.Dot(eye, worldUp));
    }

    /// <inheritdoc />
    public float? SampleCeiling(Vector3 eye, Vector3 worldUp, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!TryCell(eye.X, eye.Z, out var cell))
        {
            return null;
        }

        var height = Vector3.Dot(eye, worldUp);
        float? ceiling = _ceiling[cell] && WallHeight > height ? WallHeight : null;
        for (var span = 0; span < _spanCount[cell]; span++)
        {
            var bottom = _spanBottom[cell * MaximumSpans + span];
            if (bottom > height && (ceiling is null || bottom < ceiling))
            {
                ceiling = bottom;
            }
        }

        return ceiling;
    }

    /// <inheritdoc />
    public Vector3 ResolveHorizontal(Vector3 eye, Vector3 requestedDisplacement, Vector3 worldUp,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var height = Vector3.Dot(eye, worldUp);
        if (IsClear(eye.X + requestedDisplacement.X, eye.Z + requestedDisplacement.Z, height))
        {
            return requestedDisplacement;
        }

        if (requestedDisplacement.X != 0 && IsClear(eye.X + requestedDisplacement.X, eye.Z, height))
        {
            return new Vector3(requestedDisplacement.X, 0, 0);
        }

        if (requestedDisplacement.Z != 0 && IsClear(eye.X, eye.Z + requestedDisplacement.Z, height))
        {
            return new Vector3(0, 0, requestedDisplacement.Z);
        }

        return Vector3.Zero;
    }

    /// <summary>The ground under a document position: the highest floor or solid top at or below a height.</summary>
    /// <param name="x">The document X.</param>
    /// <param name="z">The document Z.</param>
    /// <param name="height">The height to look down from.</param>
    /// <returns>The ground height, or null outside the level or below its floor.</returns>
    public float? Ground(float x, float z, float height)
    {
        if (!TryCell(x, z, out var cell))
        {
            return null;
        }

        float? ground = _floor[cell] <= height ? _floor[cell] : null;
        for (var span = 0; span < _spanCount[cell]; span++)
        {
            var top = _spanTop[cell * MaximumSpans + span];
            if (top <= height && (ground is null || top > ground))
            {
                ground = top;
            }
        }

        return ground;
    }

    /// <summary>
    ///     Whether a voxel can be stood in at its floor: on the level, its floor not a chasm below 0, and no solid span over
    ///     the body standing there.
    /// </summary>
    /// <param name="column">The voxel column.</param>
    /// <param name="row">The voxel row.</param>
    /// <returns>True when a walker fits.</returns>
    public bool IsOpen(int column, int row)
    {
        if (column < 0 || row < 0 || column >= _width || row >= _depth)
        {
            return false;
        }

        var cell = row * _width + column;
        return _floor[cell] >= 0 && !Overlaps(cell, _floor[cell] + StepHeight, _floor[cell] + EyeHeight);
    }

    /// <summary>The floor height of a voxel.</summary>
    /// <param name="column">The voxel column.</param>
    /// <param name="row">The voxel row.</param>
    /// <returns>The floor height, or null outside the level.</returns>
    public float? FloorAt(int column, int row)
    {
        return column < 0 || row < 0 || column >= _width || row >= _depth ? null : _floor[row * _width + column];
    }

    private void AddSpan(int cell, float bottom, float top)
    {
        var index = cell * MaximumSpans + _spanCount[cell];
        _spanBottom[index] = bottom;
        _spanTop[index] = top;
        _spanCount[cell]++;
    }

    private bool TryCell(float x, float z, out int cell)
    {
        cell = -1;
        if (!ArenaWorldFrame.TryGetVoxel(_width, _depth, x, z, out var column, out var row))
        {
            return false;
        }

        cell = row * _width + column;
        return true;
    }

    /// <summary>Whether the body's square at (x, z) fits, its eye at a height (see the type remarks).</summary>
    private bool IsClear(float x, float z, float height)
    {
        var low = height - EyeHeight + StepHeight;
        foreach (var (dx, dz) in Corners)
        {
            if (!TryCell(x + dx * BodyRadius, z + dz * BodyRadius, out var cell) || Overlaps(cell, low, height))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Whether a solid span of a voxel overlaps the open interval (low, high).</summary>
    private bool Overlaps(int cell, float low, float high)
    {
        for (var span = 0; span < _spanCount[cell]; span++)
        {
            var index = cell * MaximumSpans + span;
            if (_spanBottom[index] < high && _spanTop[index] > low)
            {
                return true;
            }
        }

        return false;
    }
}
