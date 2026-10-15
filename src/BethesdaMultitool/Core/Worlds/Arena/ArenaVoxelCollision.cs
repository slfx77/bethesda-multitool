using System.Numerics;
using BethesdaMultitool.Core.Formats.Arena;
using Slfx77.Multitool.Core.Presentation;

namespace BethesdaMultitool.Core.Worlds.Arena;

/// <summary>
///     Walk collision for an Arena level as ACD.EXE walks its player, from the level's voxel planes, its .INF's @FLATS and
///     the heights <see cref="ArenaSceneAssembler" /> builds its faces at, in the document frame (<see cref="ArenaWorldFrame" />:
///     native units, +Y up). Heights are dot products with the supplied world up; the eye's height is the game's C3D2, measured
///     from the base floor. The step and the ground were read and emulated by the B7b investigator and verifier (2026-10-10;
///     <c>TestOutput/arena-light-walk-re-20261010</c> and <c>-verify</c>), the body masks, the swimmer, the climb and the
///     stale eye target by the walk-masks investigator and an independent verifier (2026-10-13;
///     <c>TestOutput/arena-walk-masks-re-20261013</c> and <c>arena-walk-masks-re-verify-20261013</c>); each verifier is
///     binding where the two differ (docs/formats/arena-light-and-walk-20261010.md). What the game keeps about its walker
///     between frames travels with the Shared camera as <see cref="ArenaWalkerState" /> (plan F1; the walker-state design,
///     <c>TestOutput/arena-walker-state-design-20261013</c>). Addresses are ACD.EXE v1.07's; v1.06 and v1.04 carry the same
///     routines, masks and shift tables.
/// </summary>
/// <remarks>
///     <para>
///         <b>Body</b> (0000:F697 -> 0000:FB3A -> 0000:FC5B, EMULATED: 3,000 of 3,000 random neighborhoods, every cell and
///         stamp, by the verifier). The game lays a 16 x 16 grid of 8-unit cells over the voxel holding the tested point, cell
///         (cx, cz) = ((x mod 128) / 8, (z mod 128) / 8) in the NATIVE frame (x = 128 W - X runs west, z south; 0000:F6C6), and
///         stamps the shape (<see cref="ArenaWalkShape" />) of each of the nine voxels around it, shifted 11 cells away from that
///         neighbor (the table at DGROUP:E7B8). The point is blocked when its cell is stamped (<see cref="IsBlocked" />): a
///         neighbor (dx, dz) blocks when its shape holds (cx - 11 dx, cz - 11 dz). For full voxels that is a square body of
///         half side 40 (40 units from a low face, 41 from a high one, a corner 40 x 40, a corridor 40..87); a collider flat
///         blocks its diamond in its own voxel and an 8 x 16-unit sliver at the middle of each shared edge from its four edge
///         neighbors (a ring of eight collider flats blocks 8 cells where a square body would block 48), and a diagonal's band
///         reaches into its neighbors only near the corners. A refused move slides along X, then along Z, else stays
///         (0000:F478).
///     </para>
///     <para>
///         <b>Shapes at an eye of 60 or more</b> (0000:FB81..FC57; <see cref="ShapeAt" />): a wall (a non-zero word below 0x8000
///         whose two bytes are equal) Full; a raised platform Full when the step test blocks it, else nothing; a transparent wall
///         (0x9) Full while bit 0x100 is clear; an edge plate (0xA) Full while bit 0x100 is set; a diagonal (0xD)
///         <see cref="ArenaWalkShape.BandMain" /> with bit 0x100 clear and <see cref="ArenaWalkShape.BandAnti" /> with it set; a
///         MAP1 flat (0x8) the <see cref="ArenaWalkShape.Diamond" /> when its @FLATS entry carries F bit 0 and the level loader
///         left it a flat (no bit 0x0200, its low byte not one of ITEM[32..81]: <see cref="ArenaFlatRules.Declarations" />, the
///         city day state's lamp swap included), else nothing; a door (0xB) nothing (a stated choice, below); the unknown nibbles
///         0xC, 0xE and 0xF and air nothing. FLOR flats never collide (FB81 reads MAP1 only), nor does MAP2 (the game's walk
///         never reads it). A voxel off the level is Full (a stated choice).
///     </para>
///     <para>
///         <b>Step</b> (0000:FB81, EMULATED 7,680 of 7,680 cases by the B7b verifier). A raised platform
///         (<see cref="ArenaSceneAssembler.RaisedPlatform" />) is walked under when its bottom is ABOVE the eye; otherwise,
///         outside the wilderness, it blocks when its top + 60 reaches the level's ceiling D80C (<see cref="WallHeight" />, the
///         final <c>*CEILING</c>) and else when top + 60 - eye exceeds <see cref="StepRise" /> (a step of 48 above the feet); in
///         the wilderness (the game's C39A bit 0x200, set by the routine that loads WILD.MIF; here a level of kind
///         <see cref="ArenaMapKind.Wilderness" />) neither the ceiling test nor the + 60 applies, so it blocks when top - eye
///         exceeds 48 (a step of 108 above the feet). A platform that does not block is stepped onto at once
///         (<see cref="ClassifyPlatform" />). Retail census for a walker on the floor (the B7b verifier's C8): interiors 29,553
///         blocked, 2,748 stepped onto (945 of them blocked by BMT's former step of 32) and 99 walked under; the wilderness 829
///         stepped onto (389 formerly blocked) and 244 walked under.
///     </para>
///     <para>
///         <b>Swimming</b> (0000:F6AF..F6BD and 0000:FB88..FB97, EMULATED: 1,500 + 1,500 random FLOR neighborhoods at two EMS
///         frames by the verifier). While the eye is below <see cref="EyeHeight" /> (<see cref="IsSwimming" />) the body is
///         tested against FLOR instead of MAP1: every voxel that is not a chasm (<see cref="ArenaSceneAssembler.IsChasm" />),
///         off-level voxels included, is Full and every chasm nothing. A swimmer keeps to the free square of a pool (cells 5..10
///         against floor sides) and cannot walk out under the floor; it swims under walls whose floor is a chasm, as the game
///         does (6,422 interior cells in 55 levels).
///     </para>
///     <para>
///         <b>Climb</b> (0000:F649..F68E and 0000:F955..F9C3, EMULATED: every heading against the four axes, 2,048 of 2,048,
///         by both; the rising frames by the investigator and the hover by the verifier). While swimming, a test the swim
///         rule refuses (the full move, then X only, then Z only, a zero test included: 0000:F478 fills all three at
///         F483..F49A and tests each) climbs when the walker faces that test's axis and the destination is clear at an eye
///         of 60 by the MAP1 shapes (<see cref="ClimbAdmits" />): the axis is the test's own dominant component (a tie picks
///         X, a zero component counts as positive), the heading is the view heading C3DA for all three tests, and it faces
///         the axis when it lies within [axis - 16, axis + 15] steps of 512 a turn ([-11.25, +11.25) degrees). The climb
///         raises the eye <see cref="ArenaWalkMotion.ClimbRisePerFrame" /> units a frame with the walker held where it is
///         and the remaining tests skipped (C398 bit 0x200, 0000:F9BC); in the frame it reaches 60 the eye is clamped there,
///         the hover E39F is set (0000:F9B0..F9BB) and the remaining tests run at the new eye by the MAP1 rules, so the
///         walker steps out at once: 15, 24, 19 and 12 frames out of an interior, dry, city and wilderness pit. For a pure z
///         move the X-only test is the current point, which passes at 60 and ends F478 without a move, so a pure z climb
///         stays put in its clamp frame where a pure x one steps out (the investigator's emulated runs, held at the same
///         distance from the edge: +x facing 0x80 left the voxel in frame 17, -z facing 0x100 in 18). The frame's eye
///         target is read after the move (0000:F57C calls F9C4 at F5A4, after the move at F5A0), at 60 in the clamp frame,
///         so a raised platform over the pool is stood on in that frame. The hover holds the eye for that frame and 5 more
///         (the countdown 0000:F57C runs first in every frame; the verifier's C1).
///     </para>
///     <para>
///         <b>Walker</b> (<see cref="ICameraWalkerCollisionProvider" />). The Shared camera asks the walker members, handing
///         them the walker's <see cref="ArenaWalkerState" />, the camera's ground-plane facing after the sample's look and the
///         sample's time: <see cref="ResolveWalkerHorizontal" /> tests the move with the facing as the view heading and climbs
///         <see cref="ArenaWalkMotion.ClimbRiseSpeed" /> times the sample's time; <see cref="SampleWalkerGround" /> counts the
///         hover down (not in the sample whose climb set it), keeps the walker's previous target where the game keeps E8BC,
///         holds the eye while the climb or the hover runs (a higher target is still taken at once, 0000:FADA) and refuses a
///         held jump in the hover, below an eye of 60 and over a chasm under MAP1 0 in the voxel the sample started in
///         (2826:01DB..0211: the jump reads its words at [CB90], which only 0000:C923 writes, before the frame's move). One
///         sample per 18.2 Hz frame walks frame for frame with the game; faster samples rise and hover continuously. The
///         stateless members (<see cref="SampleGround" />, <see cref="Ground" />, <see cref="ResolveHorizontal" />) answer for
///         a walker the caller does not hold (the start pose, <see cref="IsOpen" />, direct queries): a fresh walker's ground,
///         and a climb keyed to the requested displacement's direction that moves at once.
///     </para>
///     <para>
///         <b>Ground</b> (0000:F9C4 and 0000:F73B, READ; the stale crossings EMULATED by the verifier, 44 walks). The game
///         takes the eye's target E8BC from FLOR below an eye of 60 or where MAP1 is 0, from MAP1 otherwise. At an eye of 60
///         or more any non-zero MAP1 word whose two bytes are equal, bit 15 or not, gives the base floor 0
///         (<c>cmp ah, al</c> at 0000:F9F0, before F73B's own bit-15 test; on the word as the level loader leaves it in
///         memory, an entity flat's with bit 0x0200 set, 25CA:0200); a raised platform whose bottom is at or below the eye
///         is stood on, at its top, unless outside the wilderness top + 60 exceeds D80C; where the game keeps its previous
///         target (a platform walked under or failing that test, any other MAP1 word with bit 15) the walker keeps its own
///         (<see cref="ArenaWalkerState.TargetGround" />), so one leaving a platform floats at the platform's eye over the
///         voxels beside it, water included (FLOR is never read there); where MAP1 is 0, the floor. Below an eye of 60 FLOR
///         alone decides: a voxel that is not a chasm gives its floor, a chasm its depth. On a chasm voxel's rim, where the
///         swim rule blocks the point, the ground is 0 whatever the MAP1 word (a stated choice, below): a lower target is
///         shown at 0 and never stored, so the walker keeps the game's target and one stepping over an edge at 60 falls once
///         its center is over the free square. The depth is where the game puts a swimming or falling eye less the eye
///         height (<see cref="ArenaSceneAssembler.FloorSurface" />), over water or lava at least
///         <see cref="SwimClearance" /> above the surface the scene draws (<see cref="ArenaChasmSurfaces.SurfaceDepth" />),
///         which the game, drawing no surface, never shows (a wilderness river: the game's eye 10 below the floor, the
///         retail surface 8.9375). A target above the eye is taken at once (0000:FADA; the motion options' instant step,
///         <see cref="ArenaWalkMotion" />); a lower one starts the fall unless the climb or the hover holds the eye
///         (0000:FA6F..FA88).
///     </para>
///     <para>
///         <b>Ceiling.</b> The interior ceiling at D80C (<see cref="ArenaSceneAssembler.HasInteriorCeiling" />) over every
///         voxel that is not a wall, and, for an eye of 60 or more, a platform's bottom above the eye. The game caps a
///         jump's eye at D80C and stands a walker whose eye reaches a platform's bottom on its top (the ground rule), so the
///         motion options keep no headroom and a jump under a low platform ends on it, as in the game. Below an eye of 60
///         the game reads MAP1 only for the climb's destination and the jump check, so neither a climb (0000:F955..F9C3) nor
///         a FLOR target rise (0000:FADA) stops at a platform.
///     </para>
///     <para>
///         <b>Stated choices.</b> Doors stay passable: BMT has no click verb; the game blocks a closed door until clicked
///         within one voxel (2826:09DE..0A42), and its 345 LOCK-listed doors need a key or a pick roll. A fresh walker holds
///         the base floor's target, 0: the game never initializes E8BC (<see cref="ArenaWalkerState" />). The rim of a chasm
///         voxel at an eye of 60 is ground 0 whatever its MAP1 word, a lower target shown there and never stored, so a
///         walker stepping off a floor keeps its feet until its center is over the free square, where the game starts the
///         fall at once and pulls the walker 16 a frame toward the center (0000:FB21): the Shared camera takes no
///         displacement from the collision. The rise and the hover are continuous at the 18.2 Hz cap
///         (<see cref="ArenaWalkMotion.ClimbRiseSpeed" />, <see cref="ArenaWalkMotion.HoverSeconds" />), so at a faster
///         sample rate the climb reaches 60 within the game's last rise frame; the game also accepts the refused test itself
///         when a rise lands exactly on 60, which no resting swim eye reaches, and that is not modeled. Swimming under walls
///         is allowed, as the game allows it. A walker placed above a wall or a MAP2 storey (by flight: the game never puts
///         it there) stands on its top. The zero-stamp quirk (a blocking voxel whose stamp byte is 0 clears the cells
///         stamped before it, 0000:FBD9) is not modeled: no retail word reaches it. FLOR ids 0x0F..0x1F, which the game's
///         compare counts as chasms at its EMS frame 0xE000, are floors here: no retail word carries one.
///     </para>
///     <para>
///         <b>Not modeled:</b> the fall's center pull (0000:FB21) and its doubling pace (<see cref="ArenaWalkMotion.Gravity" />
///         stands for it); the walker carried along C3DA without input while it falls or jumps (2826:009A..00A9, read for the
///         walker-state design, not emulated); water walking; levitation; the fast climber (C398 bit 0, 24 a frame); the boat
///         (C39A bit 0x4000); creatures' 24-unit bodies (the shift of 13, DGROUP:E7EE) and their door opening.
///     </para>
/// </remarks>
internal sealed class ArenaVoxelCollision : ICameraWalkerCollisionProvider
{
    /// <summary>
    ///     The standing eye height in native units: ACD.EXE's C3D2 on level entry (<c>mov word ptr [0xc3d2], 0x3c</c> at
    ///     0000:A24A and 0000:A287), the + 60 of the step test (0000:FBC4) and the platform target (0000:F755), and the eye
    ///     below which the body is tested against FLOR (0000:F6B6).
    /// </summary>
    public const float EyeHeight = 60f;

    /// <summary>
    ///     The largest rise of top + 60 over the eye that is stepped onto: DGROUP:E8C0, 48, only ever read (0000:FBD1).
    /// </summary>
    public const float StepRise = 48f;

    /// <summary>
    ///     How far above a drawn water or lava surface a swimming walker's eye stays at least, in native units (a choice;
    ///     see the type remarks).
    /// </summary>
    public const float SwimClearance = 2f;

    /// <summary>
    ///     How far below <see cref="EyeHeight" /> an eye must be to swim, in native units: single-precision noise on a
    ///     standing eye of 60 must not switch the body test to FLOR.
    /// </summary>
    public const float SwimTolerance = 1e-3f;

    /// <summary>
    ///     How much hover may be left and still count as none, in seconds: six single-precision sample times at the 18.2 Hz
    ///     cap count <see cref="ArenaWalkMotion.HoverSeconds" /> down to a few nanoseconds, which must not hold the eye for one
    ///     more sample.
    /// </summary>
    public const double HoldTolerance = 1e-6;

    /// <summary>The side of one cell of the body grid in native units (0000:F6C6 shifts the voxel offset right by 3).</summary>
    public const int CellUnits = 8;

    /// <summary>The cells along one side of the body grid: 16, over one 128-unit voxel.</summary>
    public const int CellsPerVoxel = 16;

    /// <summary>How many cells a neighbor's shape is shifted away from it: 11 (the player's table at DGROUP:E7B8).</summary>
    public const int StampShift = 11;

    /// <summary>How many heading steps before an axis still face it: [axis - 16, axis + 15] (0000:F955..F9C3).</summary>
    public const int ClimbWindowBefore = 16;

    /// <summary>How many heading steps after an axis still face it.</summary>
    public const int ClimbWindowAfter = 15;

    /// <summary>The heading facing native +z (south).</summary>
    private const int SouthHeading = 0;

    /// <summary>The heading facing native +x (west).</summary>
    private const int WestHeading = 0x80;

    /// <summary>The heading facing native -x (east).</summary>
    private const int EastHeading = 0x180;

    /// <summary>
    ///     A margin, in heading steps (0.0007 degrees), added before a heading is rounded down to the game's integer steps:
    ///     a displacement built from an integer heading comes back from single precision a few millionths of a step off.
    /// </summary>
    private const double HeadingSnap = 1e-4;

    /// <summary>The last cell index of the body grid.</summary>
    private const int LastCell = CellsPerVoxel - 1;

    /// <summary>The diamond's reach in half cells: |2 cx - 15| + |2 cz - 15| &lt;= 8 (E4A2).</summary>
    private const int DiamondReach = 8;

    /// <summary>A band's half width in cells: |cx - cz| &lt;= 3 or |cx + cz - 15| &lt;= 3 (E5A2, E6A2).</summary>
    private const int BandHalfWidth = 3;

    /// <summary>
    ///     The base floor's height: the ground of the eye target an equal-byte MAP1 word gives (0000:F9FF) and of a chasm's
    ///     rim, and a fresh walker's target (the game never initializes E8BC; <see cref="ArenaWalkerState" />).
    /// </summary>
    private const float BaseFloor = 0f;

    /// <summary>
    ///     The bit the level loader sets on a MAP1 flat whose low byte is one of ITEM[32..81] (25CA:0200), which the eye target
    ///     then compares (0000:F9F0).
    /// </summary>
    private const ushort EntityBit = 0x0200;

    private readonly bool[] _capped;
    private readonly bool[] _ceiling;
    private readonly bool[] _chasm;
    private readonly int _depth;
    private readonly float[] _floor;
    private readonly ArenaVoxelKind[] _kind;
    private readonly float[] _map2Top;
    private readonly float[] _platformBottom;
    private readonly float[] _platformTop;
    private readonly ArenaWalkShape[] _shape;
    private readonly bool[] _wallTarget;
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
    /// <param name="inf">
    ///     The .INF whose @FLATS and ITEM table decide which MAP1 flats collide; null when it is unavailable, which leaves
    ///     every flat passable.
    /// </param>
    /// <param name="map2Chunk">
    ///     Whether the level carries a MAP2 chunk, which makes an interior an exterior to the day schedule's lamp swap
    ///     (<see cref="ArenaFlatRules.SwapsLampsByDay" />).
    /// </param>
    public ArenaVoxelCollision(ArenaLevelPlanes planes, ArenaMapKind kind, ArenaInfVoxelTextures textures,
        ArenaRaisedPlatformTable? platforms = null, ArenaChasmWaterLines? waterLines = null, ArenaInfFile? inf = null,
        bool map2Chunk = false)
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
        _chasm = new bool[cells];
        _capped = new bool[cells];
        _kind = new ArenaVoxelKind[cells];
        _shape = new ArenaWalkShape[cells];
        _wallTarget = new bool[cells];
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
                _chasm[cell] = ArenaSceneAssembler.IsChasm(floorId);
                _floor[cell] = ArenaSceneAssembler.FloorSurface(floorId, kind, wall) * scale;
                if (floorId is ArenaSceneAssembler.WetChasmId or ArenaSceneAssembler.LavaChasmId)
                {
                    var surface = -ArenaChasmSurfaces.SurfaceDepth(floorId, kind, waterLines);
                    _floor[cell] = Math.Max(_floor[cell], surface + SwimClearance - EyeHeight);
                }

                lowest = Math.Min(lowest, _floor[cell]);
                var map1 = ArenaLevelPlanes.At(planes.Map1, _width, _depth, column, row);
                var map1Kind = ArenaSceneAssembler.Classify(map1);
                _kind[cell] = map1Kind;
                _shape[cell] = Map1Shape(map1, map1Kind);
                _wallTarget[cell] = GivesBaseTarget(map1);
                _capped[cell] = map1Kind is ArenaVoxelKind.Wall or ArenaVoxelKind.TransparentWall or
                    ArenaVoxelKind.Diagonal;
                if (map1Kind == ArenaVoxelKind.RaisedPlatform)
                {
                    var (offset, thickness) = ArenaSceneAssembler.RaisedPlatform(map1, kind,
                        textures.Ceiling.BoxScales, platforms);
                    _platformBottom[cell] = offset * scale;
                    _platformTop[cell] = (offset + thickness) * scale;
                    highest = Math.Max(highest, _platformTop[cell]);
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

        MarkColliderFlats(planes, kind, textures, platforms, inf, map2Chunk);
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

    /// <summary>
    ///     Whether an eye swims: below <see cref="EyeHeight" /> by more than <see cref="SwimTolerance" />, where the game tests
    ///     the body against FLOR and takes the eye's target from FLOR (0000:F6B6, 0000:F9DF).
    /// </summary>
    /// <param name="eye">The eye's height above the base floor.</param>
    /// <returns>True for a swimming (or falling, or climbing) eye.</returns>
    public static bool IsSwimming(float eye)
    {
        return eye < EyeHeight - SwimTolerance;
    }

    /// <summary>Whether a shape holds a cell of the body grid (DGROUP:E3A2..E6A2; cells outside 0..15 are never held).</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="cx">The cell's column, along native x (west).</param>
    /// <param name="cz">The cell's row, along native z (south).</param>
    /// <returns>True when the shape stamps the cell.</returns>
    public static bool Contains(ArenaWalkShape shape, int cx, int cz)
    {
        if (cx is < 0 or > LastCell || cz is < 0 or > LastCell)
        {
            return false;
        }

        return shape switch
        {
            ArenaWalkShape.Full => true,
            ArenaWalkShape.Diamond => Math.Abs(2 * cx - LastCell) + Math.Abs(2 * cz - LastCell) <= DiamondReach,
            ArenaWalkShape.BandMain => Math.Abs(cx - cz) <= BandHalfWidth,
            ArenaWalkShape.BandAnti => Math.Abs(cx + cz - LastCell) <= BandHalfWidth,
            _ => false
        };
    }

    /// <summary>
    ///     The heading of a native displacement in the game's steps, 512 a turn: 0 faces +z (south), 0x80 +x (west), 0x100 -z
    ///     and 0x180 -x, as movement adds (sin h, cos h) to (x, z) (0000:F8E1; <see cref="ArenaWorldFrame" />).
    /// </summary>
    /// <param name="deltaX">The displacement along native x.</param>
    /// <param name="deltaZ">The displacement along native z.</param>
    /// <returns>The heading in [0, 512).</returns>
    public static double NativeHeading(double deltaX, double deltaZ)
    {
        var heading = Math.Atan2(deltaX, deltaZ) * ArenaWorldFrame.HeadingsPerTurn / (2 * Math.PI);
        return heading < 0 ? heading + ArenaWorldFrame.HeadingsPerTurn : heading;
    }

    /// <summary>
    ///     Whether a swimmer facing a heading climbs on a refused test with a native displacement (0000:F955..F9C3): the test's
    ///     axis is its dominant component (|dx| &gt;= |dz| picks x, so a tie picks x) in the direction it moves, a zero
    ///     component counting as positive (0000:F649 takes the sign through <c>sub</c> and <c>jns</c> at F65E and F66C, so the
    ///     zero test of a pure z move takes the +x window), and the heading, rounded down to the game's integer steps, faces it
    ///     when it lies within [axis - 16, axis + 15]: 0x70..0x8F for +x, 0x170..0x18F for -x, 0x1F0..0x0F for +z and
    ///     0xF0..0x10F for -z. The destination's own test is the caller's.
    /// </summary>
    /// <param name="heading">The heading in steps of 512 a turn (<see cref="NativeHeading" />).</param>
    /// <param name="deltaX">The test's displacement along native x.</param>
    /// <param name="deltaZ">The test's displacement along native z.</param>
    /// <returns>True when the heading faces the test's axis.</returns>
    public static bool ClimbAdmits(double heading, double deltaX, double deltaZ)
    {
        if (!double.IsFinite(heading))
        {
            return false;
        }

        int axis;
        if (Math.Abs(deltaX) >= Math.Abs(deltaZ))
        {
            axis = deltaX >= 0 ? WestHeading : EastHeading;
        }
        else
        {
            axis = deltaZ >= 0 ? SouthHeading : ArenaWorldFrame.NorthHeading;
        }

        var turn = ArenaWorldFrame.HeadingsPerTurn;
        var step = (long)Math.Floor(heading + HeadingSnap);
        var offset = (int)(((step - axis) % turn + turn) % turn);
        return offset >= turn - ClimbWindowBefore || offset <= ClimbWindowAfter;
    }

    /// <inheritdoc />
    /// <remarks>
    ///     A fresh walker's ground (<see cref="Ground" />), for callers that hold no walker; the Shared camera asks
    ///     <see cref="SampleWalkerGround" /> instead.
    /// </remarks>
    public float? SampleGround(Vector3 eye, Vector3 worldUp, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Ground(eye.X, eye.Z, Vector3.Dot(eye, worldUp));
    }

    /// <inheritdoc />
    /// <remarks>
    ///     The interior's D80C and, for an eye of 60 or more, a platform's bottom above the eye (see the type remarks): a
    ///     swimmer's climb and its FLOR target rises never stop at a platform.
    /// </remarks>
    public float? SampleCeiling(Vector3 eye, Vector3 worldUp, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!TryCell(eye.X, eye.Z, out var cell))
        {
            return null;
        }

        var height = Vector3.Dot(eye, worldUp);
        float? ceiling = _ceiling[cell] && WallHeight > height ? WallHeight : null;
        // Below 60 neither a climb (0000:F955..F9C3) nor a FLOR target rise (0000:FADA) tests a platform.
        var bottom = IsSwimming(height) ? float.NaN : _platformBottom[cell];
        if (bottom > height && (ceiling is null || bottom < ceiling))
        {
            ceiling = bottom;
        }

        return ceiling;
    }

    /// <inheritdoc />
    /// <remarks>
    ///     The full move, then X only, then Z only (0000:F478), each admitted when the body test passes at the destination or,
    ///     while swimming, when the climb admits it (see the type remarks). For callers that hold no walker: the requested
    ///     displacement's direction stands for the game's view heading in every climb test, an admitted climb moves at once,
    ///     and a zero test, which could only answer zero here, is not made; the Shared camera asks
    ///     <see cref="ResolveWalkerHorizontal" /> instead.
    /// </remarks>
    public Vector3 ResolveHorizontal(Vector3 eye, Vector3 requestedDisplacement, Vector3 worldUp,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var height = Vector3.Dot(eye, worldUp);
        var swimming = IsSwimming(height);
        var nativeX = (double)_width * ArenaWorldFrame.UnitsPerVoxel - eye.X;
        var deltaX = -(double)requestedDisplacement.X;
        var deltaZ = (double)requestedDisplacement.Z;
        var heading = NativeHeading(deltaX, deltaZ);
        if (Admits(nativeX, eye.Z, deltaX, deltaZ, height, swimming, heading))
        {
            return requestedDisplacement;
        }

        if (Math.Abs(requestedDisplacement.X) > 0 && Admits(nativeX, eye.Z, deltaX, 0, height, swimming, heading))
        {
            return new Vector3(requestedDisplacement.X, 0, 0);
        }

        if (Math.Abs(requestedDisplacement.Z) > 0 && Admits(nativeX, eye.Z, 0, deltaZ, height, swimming, heading))
        {
            return new Vector3(0, 0, requestedDisplacement.Z);
        }

        return Vector3.Zero;
    }

    /// <inheritdoc />
    /// <remarks>A fresh walker: the base floor's target, no hover and no climb (<see cref="ArenaWalkerState" />).</remarks>
    public CameraWalkerState CreateWalkerState()
    {
        return new ArenaWalkerState(this);
    }

    /// <inheritdoc />
    /// <remarks>
    ///     The full move, then X only, then Z only, a zero test included (0000:F478), each admitted when the body test passes
    ///     at the destination. While swimming, a refused test whose axis the camera's facing faces (the view heading C3DA,
    ///     0000:F649..F68E) climbs when its destination is clear at 60 by MAP1: below 60 the walker is held, the remaining
    ///     tests are skipped and <see cref="ArenaWalkerState.ClimbEye" /> is the eye risen by
    ///     <see cref="ArenaWalkMotion.ClimbRiseSpeed" /> times the sample's time; at 60 the eye is clamped, the hover starts
    ///     and the remaining tests run at 60 by MAP1 (see the type remarks). Every answer records whether the voxel the move
    ///     starts from is a chasm under MAP1 0 (<see cref="ArenaWalkerState.StartOverAirChasm" />), which the same sample's
    ///     jump check reads.
    /// </remarks>
    public CameraWalkerMove ResolveWalkerHorizontal(Vector3 eye, Vector3 requestedDisplacement, Vector3 worldUp,
        CameraWalkerStep walkerStep, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var height = Vector3.Dot(eye, worldUp);
        var swimming = IsSwimming(height);
        var nativeX = (double)_width * ArenaWorldFrame.UnitsPerVoxel - eye.X;
        // [CB90]: the voxel the frame starts in, refreshed by 0000:C923 before the move (see ArenaWalkerState).
        var startsOverAirChasm = TryNativeCell(nativeX, eye.Z, out var start) && IsAirChasm(start);
        var state = Own(walkerStep) with { StartOverAirChasm = startsOverAirChasm };
        // C3DA: the camera's ground-plane facing in the native frame, whose x runs against the document's (x = 128 W - X).
        var heading = NativeHeading(-walkerStep.Facing.X, walkerStep.Facing.Z);
        Span<Vector3> tests = stackalloc Vector3[3];
        MoveTests(requestedDisplacement, tests);
        for (var index = 0; index < tests.Length; index++)
        {
            var deltaX = -(double)tests[index].X;
            var deltaZ = (double)tests[index].Z;
            if (!Blocked(nativeX + deltaX, eye.Z + deltaZ, height, swimming))
            {
                return new CameraWalkerMove(tests[index], state);
            }

            if (swimming && ClimbAdmits(heading, deltaX, deltaZ) &&
                !Blocked(nativeX + deltaX, eye.Z + deltaZ, EyeHeight, swimming: false))
            {
                return Climb(nativeX, eye.Z, height, walkerStep.ElapsedSeconds, state, tests[(index + 1)..]);
            }
        }

        return new CameraWalkerMove(Vector3.Zero, state);
    }

    /// <inheritdoc />
    /// <remarks>
    ///     The walker's own ground (see the type remarks): the hover counted down by the sample's time unless this sample's
    ///     climb set it (0000:F57C); the eye target, read at the eye this sample's climb left (60 in its clamp sample: the
    ///     game reads C3D2 in F9C4, after the move), the walker's previous one where the game keeps E8BC, stored as the game
    ///     stores it and shown at the base floor on a chasm voxel's rim; the eye held while the climb or the hover runs, a
    ///     higher target still taken at once; then the flight-only tops at the same eye. A held jump is admitted outside the
    ///     hover, at an eye of 60 or more, and not over a chasm under MAP1 0 in the voxel the sample started in
    ///     (2826:01E2..0211; the eye's own voxel when the sample resolved no move). Off the level there is no ground and the
    ///     previous target is kept.
    /// </remarks>
    public CameraWalkerGround SampleWalkerGround(Vector3 eye, Vector3 worldUp, CameraWalkerStep walkerStep,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var state = Own(walkerStep);
        var height = Vector3.Dot(eye, worldUp);
        var hold = Countdown(state, walkerStep.ElapsedSeconds);
        var nativeX = (double)_width * ArenaWorldFrame.UnitsPerVoxel - eye.X;
        if (!TryNativeCell(nativeX, eye.Z, out var cell))
        {
            return new CameraWalkerGround(null,
                hold <= HoldTolerance && !IsSwimming(height) && state.StartOverAirChasm is not true,
                state with { HoldSeconds = hold, ClimbEye = null, StartOverAirChasm = null });
        }

        // 0000:F57C makes the move (F5A0) before it calls F9C4 (F5A4): the target and the tops are read at the eye this
        // sample's climb left, C3D2, which a climb reaching 60 clamped there (F9B0); F9C4 reads it at F9DF, F73B at F73E.
        var targetEye = state.ClimbEye ?? height;
        var target = TargetGround(cell, targetEye, state.TargetGround);
        var shown = RimGround(cell, nativeX, eye.Z, target);
        // 0000:FA6F..FA88: a lower target starts no fall while this sample's move climbed (C398 bit 0x200) or the hover
        // runs (E39F); one at or above the eye is still taken at once (0000:FADA).
        var held = state.ClimbEye;
        if (held is null && hold > HoldTolerance)
        {
            held = height;
        }

        var ground = held is { } keep ? Math.Max(shown, keep - EyeHeight) : shown;
        // 2826:01E2..0211: no jump while the hover runs, below an eye of 60, or over a chasm under MAP1 0 in the voxel the
        // frame started in ([CB90]); without a move this sample, that is the eye's own voxel.
        var airChasm = state.StartOverAirChasm ?? IsAirChasm(cell);
        var jump = hold <= HoldTolerance && !IsSwimming(height) && !airChasm;
        return new CameraWalkerGround(WithTops(cell, targetEye, ground), jump,
            state with { TargetGround = target, HoldSeconds = hold, ClimbEye = null, StartOverAirChasm = null });
    }

    /// <summary>
    ///     The ground under a document position for an eye at a height, for a fresh walker (see the type remarks): where the
    ///     game keeps its previous eye target, the base floor 0.
    /// </summary>
    /// <param name="x">The document X.</param>
    /// <param name="z">The document Z.</param>
    /// <param name="eye">The eye's height above the base floor.</param>
    /// <returns>The ground height, or null outside the level.</returns>
    public float? Ground(float x, float z, float eye)
    {
        var nativeX = (double)_width * ArenaWorldFrame.UnitsPerVoxel - x;
        if (!TryNativeCell(nativeX, z, out var cell))
        {
            return null;
        }

        return WithTops(cell, eye, RimGround(cell, nativeX, z, TargetGround(cell, eye, BaseFloor)));
    }

    /// <summary>
    ///     Whether the body test refuses a walker whose eye is at a native point and height (0000:F697; see the type
    ///     remarks): MAP1 shapes at an eye of 60 or more, FLOR below it; a point off the level is refused.
    /// </summary>
    /// <param name="nativeX">The native x (west), 128 W - X.</param>
    /// <param name="nativeZ">The native z (south), Z.</param>
    /// <param name="eye">The eye's height above the base floor.</param>
    /// <returns>True when the point is blocked.</returns>
    public bool IsBlocked(double nativeX, double nativeZ, float eye)
    {
        return Blocked(nativeX, nativeZ, eye, IsSwimming(eye));
    }

    /// <summary>
    ///     The shape a voxel stamps into the body grid for an eye at a height (see the type remarks): FLOR's below an eye of 60
    ///     (Full unless a chasm), MAP1's otherwise; Full off the level.
    /// </summary>
    /// <param name="column">The voxel column (0 is the east edge).</param>
    /// <param name="row">The voxel row (0 is the north edge).</param>
    /// <param name="eye">The eye's height above the base floor.</param>
    /// <returns>The shape.</returns>
    public ArenaWalkShape ShapeAt(int column, int row, float eye)
    {
        return Shape(column, row, eye, IsSwimming(eye));
    }

    /// <summary>
    ///     Whether a walker standing on a voxel's floor may be in it, the start pose's test: on the level, its floor not a
    ///     chasm below 0, and the voxel's center not blocked for an eye <see cref="EyeHeight" /> above that floor (any shape
    ///     but <see cref="ArenaWalkShape.None" /> holds the center cell; neighbors never reach it).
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

        var floor = _floor[row * _width + column];
        var half = ArenaWorldFrame.UnitsPerVoxel / 2;
        return floor >= 0 && !IsBlocked(column * (double)ArenaWorldFrame.UnitsPerVoxel + half,
            row * (double)ArenaWorldFrame.UnitsPerVoxel + half, floor + EyeHeight);
    }

    /// <summary>The floor height of a voxel.</summary>
    /// <param name="column">The voxel column.</param>
    /// <param name="row">The voxel row.</param>
    /// <returns>The floor height, or null outside the level.</returns>
    public float? FloorAt(int column, int row)
    {
        return column < 0 || row < 0 || column >= _width || row >= _depth ? null : _floor[row * _width + column];
    }

    /// <summary>The eye-independent shape of a MAP1 word (see the type remarks); flats and platforms are decided apart.</summary>
    private static ArenaWalkShape Map1Shape(ushort map1, ArenaVoxelKind kind)
    {
        var bit8 = (map1 & 0x0100) != 0;
        return kind switch
        {
            ArenaVoxelKind.Wall => ArenaWalkShape.Full,
            ArenaVoxelKind.TransparentWall => bit8 ? ArenaWalkShape.None : ArenaWalkShape.Full,
            ArenaVoxelKind.Edge => bit8 ? ArenaWalkShape.Full : ArenaWalkShape.None,
            ArenaVoxelKind.Diagonal => bit8 ? ArenaWalkShape.BandAnti : ArenaWalkShape.BandMain,
            // Doors stay passable (a stated choice); flats take the diamond from their declaration and platforms the step
            // test at each eye; the unknown nibbles and air stamp nothing.
            _ => ArenaWalkShape.None
        };
    }

    /// <summary>
    ///     Gives a MAP1 flat the diamond when its @FLATS entry carries F bit 0 and the level loader left it a flat
    ///     (0000:FBE0..FC0D reads the F byte at record + 3; 25CA:0200 turns the flats ITEM[32..81] names into entities first),
    ///     and decides an entity flat's eye target on the word that loader leaves in memory, bit 0x0200 set (0000:F9F0).
    /// </summary>
    private void MarkColliderFlats(ArenaLevelPlanes planes, ArenaMapKind kind, ArenaInfVoxelTextures textures,
        ArenaRaisedPlatformTable platforms, ArenaInfFile? inf, bool map2Chunk)
    {
        var flats = inf?.Flats ?? [];
        foreach (var declaration in ArenaFlatRules.Declarations(planes, ArenaFlatItems.FromInf(inf), kind, map2Chunk,
                     textures, platforms))
        {
            if (declaration.Source != ArenaFlatSource.Map1)
            {
                continue;
            }

            var cell = declaration.Row * _width + declaration.Column;
            if (declaration.Role == ArenaFlatRole.Entity)
            {
                _wallTarget[cell] = GivesBaseTarget((ushort)(declaration.Word | EntityBit));
                continue;
            }

            if (declaration.Role != ArenaFlatRole.Flat)
            {
                continue;
            }

            var flat = declaration.FlatIndex < flats.Count ? flats[declaration.FlatIndex] : null;
            if ((ArenaFlatRules.Flags(flat) & ArenaFlatRules.ColliderFlag) != 0)
            {
                _shape[cell] = ArenaWalkShape.Diamond;
            }
        }
    }

    /// <summary>The cell of an offset within a voxel, clamped to the grid against rounding at the voxel's far edge.</summary>
    private static int Cell(double offset)
    {
        return Math.Clamp((int)Math.Floor(offset / CellUnits), 0, LastCell);
    }

    /// <summary>
    ///     The eye target E8BC less the eye height (0000:F9C4, F73B), before the rim and the flight-only tops: FLOR below an
    ///     eye of 60 or where MAP1 is 0, MAP1 otherwise, and the walker's previous target where the game keeps E8BC (see the
    ///     type remarks). What the walker stores; <see cref="RimGround" /> decides what it is shown.
    /// </summary>
    private float TargetGround(int cell, float eye, float previous)
    {
        if (IsSwimming(eye) || _kind[cell] == ArenaVoxelKind.Air)
        {
            // F9DF (an eye below 60) and F9E6 (MAP1 0) -> FA06..FA5F: FLOR, a floor or the chasm's depth.
            return _floor[cell];
        }

        if (_wallTarget[cell])
        {
            // F9ED..F9FF: a non-zero word whose two bytes are equal (cmp ah, al) gives the base eye, bit 15 or not.
            return BaseFloor;
        }

        if (_kind[cell] == ArenaVoxelKind.RaisedPlatform)
        {
            // F73B: stood on at its top; walked under, or failing the ceiling test, the previous target stays.
            var top = _platformTop[cell];
            return _platformBottom[cell] <= eye && (IsWilderness || top + EyeHeight <= WallHeight) ? top : previous;
        }

        // Every other MAP1 word goes through F73B, which sets no target for it: the previous one stays (F9F4..F9F9).
        return previous;
    }

    /// <summary>
    ///     The stated rim (see the type remarks): on a chasm voxel's rim, where the swim rule blocks the point, a target below
    ///     the base floor is shown at the base floor, whatever the MAP1 word (a walker from the floor keeps its feet, a climb
    ///     that crosses an edge stands up); the walker never stores it.
    /// </summary>
    private float RimGround(int cell, double nativeX, double nativeZ, float target)
    {
        return _chasm[cell] && target < BaseFloor && Blocked(nativeX, nativeZ, EyeHeight, swimming: true)
            ? BaseFloor
            : target;
    }

    /// <summary>Whether a voxel is a chasm under MAP1 0, where the game refuses a jump (2826:0200..0211).</summary>
    private bool IsAirChasm(int cell)
    {
        return _kind[cell] == ArenaVoxelKind.Air && _chasm[cell];
    }

    /// <summary>
    ///     Whether a MAP1 word gives the eye target the base eye at an eye of 60 or more: non-zero with its two bytes equal,
    ///     bit 15 or not (0000:F9E6 tests it non-zero, F9F0 compares the bytes; F73B's own bit-15 test comes after).
    /// </summary>
    private static bool GivesBaseTarget(ushort map1)
    {
        return map1 != 0 && (map1 & 0xFF) == map1 >> 8;
    }

    /// <summary>
    ///     A ground with the flight-only tops (see the type remarks): a wall's, a transparent wall's or a diagonal's top for an
    ///     eye at or above the ceiling, and a MAP2 storey's top for an eye at or above it.
    /// </summary>
    private float WithTops(int cell, float eye, float ground)
    {
        var top = ground;
        if (_capped[cell] && WallHeight <= eye)
        {
            top = Math.Max(top, WallHeight);
        }

        var map2 = _map2Top[cell];
        if (map2 <= eye)
        {
            top = Math.Max(top, map2);
        }

        return top;
    }

    /// <summary>The walker state a query was handed, which must be one this collision created.</summary>
    private ArenaWalkerState Own(CameraWalkerStep walkerStep)
    {
        return walkerStep.State is ArenaWalkerState state && ReferenceEquals(state.Provider, this)
            ? state
            : throw new ArgumentException("The walker state was not created by this collision.", nameof(walkerStep));
    }

    /// <summary>
    ///     The hover left after a sample: 0000:F57C counts E39F down first in every frame, so the sample whose climb reached 60
    ///     and set it (0000:F9B6) counts nothing and every later sample counts its time, never below 0.
    /// </summary>
    private static double Countdown(ArenaWalkerState state, float elapsedSeconds)
    {
        return state.ClimbEye is { } climbed && !IsSwimming(climbed)
            ? state.HoldSeconds
            : Math.Max(0, state.HoldSeconds - elapsedSeconds);
    }

    /// <summary>
    ///     The tests 0000:F478 makes of a requested move, in order (F483..F4C1): the full move, then X only, then Z only, a
    ///     zero test included. F483..F49A fill the slots at DGROUP:E8A6 from the new and old position and F49D, F4AF and F4C1
    ///     test each with no zero check, so for a pure-axis move one test is the current point, which passes when it is free
    ///     and ends F478 without a move: in the clamp frame of a pure z climb the walker is held one more frame.
    /// </summary>
    private static void MoveTests(Vector3 requestedDisplacement, Span<Vector3> tests)
    {
        tests[0] = requestedDisplacement;
        tests[1] = new Vector3(requestedDisplacement.X, 0, 0);
        tests[2] = new Vector3(0, 0, requestedDisplacement.Z);
    }

    /// <summary>
    ///     A climb a move test admitted (0000:F955..F9C3): the eye rises <see cref="ArenaWalkMotion.ClimbRiseSpeed" /> times the
    ///     sample's time; below 60 the walker is held and F478 stops (0000:F9BC); at 60 the eye is clamped, the hover starts
    ///     (0000:F9B0..F9BB) and the remaining tests run at the new eye by the MAP1 rules, the first that passes being the
    ///     walker's move (none when it is a zero test).
    /// </summary>
    private CameraWalkerMove Climb(double nativeX, double nativeZ, float eye, float elapsedSeconds,
        ArenaWalkerState state, ReadOnlySpan<Vector3> remaining)
    {
        var risen = (float)(eye + ArenaWalkMotion.ClimbRiseSpeed * elapsedSeconds);
        if (IsSwimming(risen))
        {
            return new CameraWalkerMove(Vector3.Zero, state with { ClimbEye = risen });
        }

        var clamped = state with { ClimbEye = EyeHeight, HoldSeconds = ArenaWalkMotion.HoverSeconds };
        foreach (var test in remaining)
        {
            if (!Blocked(nativeX - test.X, nativeZ + test.Z, EyeHeight, swimming: false))
            {
                return new CameraWalkerMove(test, clamped);
            }
        }

        return new CameraWalkerMove(Vector3.Zero, clamped);
    }

    /// <summary>A test admits a native displacement: the body test passes, or a swimmer climbs (see the type remarks).</summary>
    private bool Admits(double x, double z, double deltaX, double deltaZ, float eye, bool swimming, double heading)
    {
        if (!Blocked(x + deltaX, z + deltaZ, eye, swimming))
        {
            return true;
        }

        return swimming && ClimbAdmits(heading, deltaX, deltaZ) &&
               !Blocked(x + deltaX, z + deltaZ, EyeHeight, swimming: false);
    }

    /// <summary>The body test at a native point, by FLOR when swimming and by MAP1 otherwise (see the type remarks).</summary>
    private bool Blocked(double nativeX, double nativeZ, float eye, bool swimming)
    {
        if (!double.IsFinite(nativeX) || !double.IsFinite(nativeZ))
        {
            return true;
        }

        var column = Math.Floor(nativeX / ArenaWorldFrame.UnitsPerVoxel);
        var row = Math.Floor(nativeZ / ArenaWorldFrame.UnitsPerVoxel);
        if (column < 0 || row < 0 || column >= _width || row >= _depth)
        {
            // The point's own voxel is off the level, Full: every cell is stamped.
            return true;
        }

        var cx = Cell(nativeX - column * ArenaWorldFrame.UnitsPerVoxel);
        var cz = Cell(nativeZ - row * ArenaWorldFrame.UnitsPerVoxel);
        for (var dz = -1; dz <= 1; dz++)
        {
            for (var dx = -1; dx <= 1; dx++)
            {
                var shape = Shape((int)column + dx, (int)row + dz, eye, swimming);
                if (shape != ArenaWalkShape.None && Contains(shape, cx - StampShift * dx, cz - StampShift * dz))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>The shape a voxel stamps for an eye, by FLOR when swimming and by MAP1 otherwise.</summary>
    private ArenaWalkShape Shape(int column, int row, float eye, bool swimming)
    {
        if (column < 0 || row < 0 || column >= _width || row >= _depth)
        {
            return ArenaWalkShape.Full;
        }

        var cell = row * _width + column;
        if (swimming)
        {
            return _chasm[cell] ? ArenaWalkShape.None : ArenaWalkShape.Full;
        }

        if (_kind[cell] != ArenaVoxelKind.RaisedPlatform)
        {
            return _shape[cell];
        }

        return ClassifyPlatform(_platformBottom[cell], _platformTop[cell], eye, WallHeight, IsWilderness) ==
               ArenaPlatformPassage.Blocked
            ? ArenaWalkShape.Full
            : ArenaWalkShape.None;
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
}
