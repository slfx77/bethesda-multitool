using System.Numerics;
using BethesdaMultitool.Core.Formats.Arena;
using Slfx77.Multitool.Core.Presentation;

namespace BethesdaMultitool.Core.Worlds.Arena;

/// <summary>
///     Walk collision for an Arena level as ACD.EXE walks its player, from the level's voxel planes and the heights
///     <see cref="ArenaSceneAssembler" /> builds its faces at, in the document frame (<see cref="ArenaWorldFrame" />: native
///     units, +Y up). Heights are dot products with the supplied world up; the eye's height is the game's C3D2, measured
///     from the base floor. Read and emulated by the B7b investigator and an independent verifier, who is binding where
///     they differ (2026-10-10; <c>TestOutput/arena-light-walk-re-20261010</c> and <c>-verify</c>;
///     docs/formats/arena-light-and-walk-20261010.md). Addresses are ACD.EXE v1.07's.
/// </summary>
/// <remarks>
///     <para>
///         <b>Body</b> (0000:F697 and 0000:FB3A, EMULATED). The game stamps each blocking voxel among the nine around the
///         tested point into a grid of 8-unit cells, shifted 11 cells, so the walker is a square of half side
///         <see cref="BodyHalfWidth" /> about its eye: it keeps 40 units from a blocking face on a voxel's low side and 41 on
///         its high side (free offsets 40..127 and 0..87 within a 128-unit voxel), a corner 40 x 40, a corridor between two
///         walls 40..87. Here a move is refused when a corner of that square, at native (x +- 40, z +- 40), lies in a
///         blocking voxel or off the level. Corners are found in the NATIVE frame (x = 128 W - X, column = x / 128 rounded
///         down), which puts a point exactly on a voxel edge in the voxel the game puts it in. A refused move slides along
///         X, then along Z, else stays (0000:F478).
///     </para>
///     <para>
///         <b>What blocks</b> (0000:FB81, EMULATED 7,680 of 7,680 cases by the verifier). A MAP1 wall, transparent wall or
///         diagonal blocks at every height (F697 stamps a wall whatever the eye). A raised platform
///         (<see cref="ArenaSceneAssembler.RaisedPlatform" />) is walked under when its bottom is ABOVE the eye; otherwise,
///         outside the wilderness, it blocks when its top + 60 reaches the level's ceiling D80C (<see cref="WallHeight" />,
///         the final <c>*CEILING</c>) and else when top + 60 - eye exceeds <see cref="StepRise" /> (a step of 48 above the
///         feet); in the wilderness (the game's C39A bit 0x200, set by the routine that loads WILD.MIF; here a level of
///         kind <see cref="ArenaMapKind.Wilderness" />) neither the ceiling test nor the + 60 applies, so it blocks when
///         top - eye exceeds 48 (a step of 108 above the feet). A platform that does not block is stepped onto at once
///         (<see cref="ClassifyPlatform" />). Retail census for a walker on the floor (the verifier's C8): interiors 29,553
///         blocked, 2,748 stepped onto (945 of them blocked by BMT's former step of 32) and 99 walked under; the wilderness
///         829 stepped onto (389 formerly blocked) and 244 walked under.
///     </para>
///     <para>
///         <b>Ground</b> (0000:F9C4 and 0000:F73B, READ). A walker whose eye is at or above <see cref="EyeHeight" /> stands
///         on a platform whose bottom is at or below the eye, at its top, unless outside the wilderness top + 60 exceeds D80C;
///         otherwise on the floor: 0, or over a chasm where the game puts a swimming or falling eye less the eye height
///         (<see cref="ArenaSceneAssembler.FloorSurface" />), over water or lava at least <see cref="SwimClearance" /> above
///         the surface the scene draws (<see cref="ArenaChasmSurfaces.SurfaceDepth" />), which the game, drawing no surface,
///         never shows (a wilderness river: the game's eye 10 below the floor, the retail surface 8.9375). The step up is the
///         motion options' (instant, <see cref="ArenaWalkMotion" />).
///     </para>
///     <para>
///         <b>Ceiling.</b> The interior ceiling at D80C (<see cref="ArenaSceneAssembler.HasInteriorCeiling" />) over every
///         voxel that is not a wall, and a platform's bottom above the eye. The game caps a jump's eye at D80C and stands a
///         walker whose eye reaches a platform's bottom on its top (the ground rule), so the motion options keep no headroom
///         and a jump under a low platform ends on it, as in the game.
///     </para>
///     <para>
///         <b>Stated choices.</b> Where the game keeps its previous eye target (a platform walked under, a platform whose
///         top + 60 exceeds D80C, a MAP1 word that is neither a wall nor a platform) the walker stands on the voxel's floor,
///         the target of a walker that came from the floor; and a walker placed above a wall or a MAP2 storey (by flight:
///         the game never puts it there) stands on its top.
///     </para>
///     <para>
///         <b>Not modeled</b> (read in the verifier's listing by the B7b package, not verified; the doc lists them): the
///         game consults FLOR only where MAP1 is 0 or the eye is below 60, so a walker crossing a flat over water stays dry
///         in the game and swims here; below the base eye the game tests FLOR instead of MAP1, so a swimmer cannot walk out
///         of a chasm and climbs out facing an edge (0000:F955); F697's masks by kind (a transparent wall blocks only without
///         bit 0x100, an edge plate only with it, a diagonal as a band, a flat with @FLATS F bit 0 as a diamond; a door until
///         it opens), where here transparent walls and diagonals block whole and doors, edge plates and flats never; and
///         MAP2, which the game's walk never reads: here it neither blocks nor caps.
///     </para>
/// </remarks>
internal sealed class ArenaVoxelCollision : ICameraCollisionProvider
{
    /// <summary>
    ///     The standing eye height in native units: ACD.EXE's C3D2 on level entry (<c>mov word ptr [0xc3d2], 0x3c</c> at
    ///     0000:A24A and 0000:A287) and the + 60 of the step test (0000:FBC4) and the platform target (0000:F755).
    /// </summary>
    public const float EyeHeight = 60f;

    /// <summary>
    ///     The largest rise of top + 60 over the eye that is stepped onto: DGROUP:E8C0, 48, only ever read (0000:FBD1).
    /// </summary>
    public const float StepRise = 48f;

    /// <summary>Half the side of the walker's square body: 40 native units, the 11-cell stamp shift of 0000:FB3A.</summary>
    public const float BodyHalfWidth = 40f;

    /// <summary>
    ///     How far above a drawn water or lava surface a swimming walker's eye stays at least, in native units (a choice;
    ///     see the type remarks).
    /// </summary>
    public const float SwimClearance = 2f;

    /// <summary>The corners of the body's square, in units of <see cref="BodyHalfWidth" />.</summary>
    private static readonly (float X, float Z)[] Corners = [(-1, -1), (1, -1), (-1, 1), (1, 1)];

    private readonly bool[] _ceiling;
    private readonly int _depth;
    private readonly float[] _floor;
    private readonly float[] _map2Top;
    private readonly float[] _platformBottom;
    private readonly float[] _platformTop;
    private readonly bool[] _solid;
    private readonly int _width;

    /// <summary>Builds the collision of one level.</summary>
    /// <param name="planes">The level's planes.</param>
    /// <param name="kind">
    ///     The world kind the level is assembled as; <see cref="ArenaMapKind.Wilderness" /> takes the wilderness step.
    /// </param>
    /// <param name="textures">The level's voxel-texture index (an empty index when its .INF is unavailable).</param>
    /// <param name="platforms">The raised-platform tables; the retail executable's when null, as the assembler.</param>
    /// <param name="waterLines">
    ///     The level's water lines (<see cref="ArenaLevelLibrary.WaterLinesFor" />); full depth when null, which keeps every
    ///     game eye height.
    /// </param>
    public ArenaVoxelCollision(ArenaLevelPlanes planes, ArenaMapKind kind, ArenaInfVoxelTextures textures,
        ArenaRaisedPlatformTable? platforms = null, ArenaChasmWaterLines? waterLines = null)
    {
        ArgumentNullException.ThrowIfNull(planes);
        ArgumentNullException.ThrowIfNull(textures);
        if (planes.Width <= 0 || planes.Depth <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(planes), "The planes need at least one column and one row.");
        }

        platforms ??= ArenaRaisedPlatformTable.Retail;
        waterLines ??= ArenaChasmWaterLines.FullDepth;
        _width = planes.Width;
        _depth = planes.Depth;
        IsWilderness = kind == ArenaMapKind.Wilderness;
        var scale = ArenaWorldFrame.UnitsPerVoxel;
        var wall = textures.Ceiling.Scale;
        WallHeight = wall * scale;
        var cells = _width * _depth;
        _floor = new float[cells];
        _ceiling = new bool[cells];
        _solid = new bool[cells];
        _platformBottom = new float[cells];
        _platformTop = new float[cells];
        _map2Top = new float[cells];
        Array.Fill(_platformBottom, float.NaN);
        Array.Fill(_platformTop, float.NaN);
        Array.Fill(_map2Top, float.NaN);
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
                    _floor[cell] = Math.Max(_floor[cell], surface + SwimClearance - EyeHeight);
                }

                lowest = Math.Min(lowest, _floor[cell]);
                var map1 = ArenaLevelPlanes.At(planes.Map1, _width, _depth, column, row);
                var map1Kind = ArenaSceneAssembler.Classify(map1);
                switch (map1Kind)
                {
                    case ArenaVoxelKind.Wall:
                    case ArenaVoxelKind.TransparentWall:
                    case ArenaVoxelKind.Diagonal:
                        _solid[cell] = true;
                        break;
                    case ArenaVoxelKind.RaisedPlatform:
                    {
                        var (offset, thickness) = ArenaSceneAssembler.RaisedPlatform(map1, kind,
                            textures.Ceiling.BoxScales, platforms);
                        _platformBottom[cell] = offset * scale;
                        _platformTop[cell] = (offset + thickness) * scale;
                        highest = Math.Max(highest, _platformTop[cell]);
                        break;
                    }
                    default:
                        // Doors, edge plates, flats and the undocumented nibbles do not block (see the type remarks).
                        break;
                }

                var map2 = ArenaLevelPlanes.At(planes.Map2, _width, _depth, column, row);
                if (ArenaSceneAssembler.Map2Span(map2, kind) is { } storeys)
                {
                    _map2Top[cell] = storeys.Top;
                    highest = Math.Max(highest, storeys.Top);
                }

                _ceiling[cell] = interiorCeiling && map1Kind != ArenaVoxelKind.Wall;
            }
        }

        Bounds = new Bounds3(new Vector3(0, lowest, 0),
            new Vector3(scale * _width, highest, scale * _depth));
    }

    /// <summary>
    ///     The level's ceiling D80C in native units: its wall height, the final <c>*CEILING</c>
    ///     (<see cref="ArenaVoxelCeiling.Height" />).
    /// </summary>
    public float WallHeight { get; }

    /// <summary>Whether the level walks by the wilderness rule: a level of kind <see cref="ArenaMapKind.Wilderness" />.</summary>
    public bool IsWilderness { get; }

    /// <summary>
    ///     The level's bounds: X 0 to 128 W, Z 0 to 128 D, Y from the lowest floor to the highest wall, platform or MAP2
    ///     top.
    /// </summary>
    public Bounds3 Bounds { get; }

    /// <inheritdoc />
    public bool CanSampleGround => true;

    /// <inheritdoc />
    public bool CanSampleCeiling => true;

    /// <inheritdoc />
    public bool CanResolveHorizontal => true;

    /// <summary>
    ///     How ACD.EXE's step test 0000:FB81 treats a raised platform under the walker's body (see the type remarks): walked
    ///     under when its bottom is above the eye (<c>jg</c>); outside the wilderness blocked when top + 60 reaches the
    ///     ceiling (<c>jae</c>), else when top + 60 - eye exceeds 48 (<c>jg</c>); in the wilderness blocked when top - eye
    ///     exceeds 48; otherwise stepped onto.
    /// </summary>
    /// <param name="bottom">The platform's bottom above the base floor.</param>
    /// <param name="top">The platform's top above the base floor.</param>
    /// <param name="eye">The walker's eye above the base floor (C3D2).</param>
    /// <param name="ceiling">The level's ceiling D80C.</param>
    /// <param name="wilderness">Whether the level walks by the wilderness rule.</param>
    /// <returns>The passage.</returns>
    public static ArenaPlatformPassage ClassifyPlatform(float bottom, float top, float eye, float ceiling,
        bool wilderness)
    {
        if (bottom > eye)
        {
            return ArenaPlatformPassage.Under;
        }

        if (wilderness)
        {
            return top - eye > StepRise ? ArenaPlatformPassage.Blocked : ArenaPlatformPassage.StepOnto;
        }

        if (top + EyeHeight >= ceiling)
        {
            return ArenaPlatformPassage.Blocked;
        }

        return top + EyeHeight - eye > StepRise ? ArenaPlatformPassage.Blocked : ArenaPlatformPassage.StepOnto;
    }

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
        var bottom = _platformBottom[cell];
        if (bottom > height && (ceiling is null || bottom < ceiling))
        {
            ceiling = bottom;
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

    /// <summary>The ground under a document position for an eye at a height (see the type remarks).</summary>
    /// <param name="x">The document X.</param>
    /// <param name="z">The document Z.</param>
    /// <param name="eye">The eye's height above the base floor.</param>
    /// <returns>The ground height, or null outside the level or when the eye is below the floor.</returns>
    public float? Ground(float x, float z, float eye)
    {
        if (!TryCell(x, z, out var cell))
        {
            return null;
        }

        float? ground = _floor[cell] <= eye ? _floor[cell] : null;
        if (_solid[cell] && WallHeight <= eye)
        {
            ground = Higher(ground, WallHeight);
        }

        var bottom = _platformBottom[cell];
        var top = _platformTop[cell];
        if (eye >= EyeHeight && bottom <= eye && (IsWilderness || top + EyeHeight <= WallHeight))
        {
            ground = Higher(ground, top);
        }

        var map2 = _map2Top[cell];
        if (map2 <= eye)
        {
            ground = Higher(ground, map2);
        }

        return ground;
    }

    /// <summary>
    ///     Whether a walker standing on a voxel's floor may be in it: on the level, its floor not a chasm below 0, and
    ///     nothing there blocks an eye <see cref="EyeHeight" /> above that floor (<see cref="ClassifyPlatform" />).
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
        return _floor[cell] >= 0 && !Blocks(cell, _floor[cell] + EyeHeight);
    }

    /// <summary>The floor height of a voxel.</summary>
    /// <param name="column">The voxel column.</param>
    /// <param name="row">The voxel row.</param>
    /// <returns>The floor height, or null outside the level.</returns>
    public float? FloorAt(int column, int row)
    {
        return column < 0 || row < 0 || column >= _width || row >= _depth ? null : _floor[row * _width + column];
    }

    /// <summary>The higher of a ground candidate and a surface.</summary>
    private static float Higher(float? ground, float surface)
    {
        return ground is { } value && value > surface ? value : surface;
    }

    /// <summary>Whether a voxel stops a walker whose eye is at a height (see the type remarks).</summary>
    private bool Blocks(int cell, float eye)
    {
        if (_solid[cell])
        {
            return true;
        }

        var bottom = _platformBottom[cell];
        return !float.IsNaN(bottom) &&
               ClassifyPlatform(bottom, _platformTop[cell], eye, WallHeight, IsWilderness) == ArenaPlatformPassage.Blocked;
    }

    /// <summary>The voxel under a document position, found in the native frame (see the type remarks).</summary>
    private bool TryCell(float x, float z, out int cell)
    {
        return TryNativeCell((double)_width * ArenaWorldFrame.UnitsPerVoxel - x, z, out cell);
    }

    /// <summary>The voxel holding a native point: column = x / 128 and row = z / 128, rounded down, as the game does.</summary>
    private bool TryNativeCell(double x, double z, out int cell)
    {
        cell = -1;
        if (!double.IsFinite(x) || !double.IsFinite(z))
        {
            return false;
        }

        var column = Math.Floor(x / ArenaWorldFrame.UnitsPerVoxel);
        var row = Math.Floor(z / ArenaWorldFrame.UnitsPerVoxel);
        if (column < 0 || row < 0 || column >= _width || row >= _depth)
        {
            return false;
        }

        cell = (int)row * _width + (int)column;
        return true;
    }

    /// <summary>Whether the body's square at (x, z), the eye at a height, touches no blocking voxel (see the remarks).</summary>
    private bool IsClear(float x, float z, float eye)
    {
        var nativeX = (double)_width * ArenaWorldFrame.UnitsPerVoxel - x;
        foreach (var (dx, dz) in Corners)
        {
            if (!TryNativeCell(nativeX + dx * BodyHalfWidth, z + dz * BodyHalfWidth, out var cell) || Blocks(cell, eye))
            {
                return false;
            }
        }

        return true;
    }
}
