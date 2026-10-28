// Ported from OpenTESArena (MIT License), https://github.com/afritz1/OpenTESArena
//   OpenTESArena/src/World/MapGeneration.cpp — writeVoxelInfoForFLOR / writeVoxelInfoForMAP1 /
//   writeVoxelInfoForMAP2 / writeVoxelInfoForCeiling (the FLOR/MAP1/MAP2 bit fields and which .INF
//   slot each voxel type textures with), src/World/ArenaLevelUtils.cpp getMap2VoxelHeight, and
//   src/World/ArenaMeshUtils.cpp (the raised/edge/diagonal/chasm box values). License texts are
//   collected centrally in THIRD_PARTY_LICENSES.

using System.Numerics;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;

namespace BethesdaMultitool.Core.Formats.Arena;

/// <summary>What a MAP1 voxel id encodes, by its bit pattern.</summary>
internal enum ArenaVoxelKind
{
    Air,
    Wall,
    RaisedPlatform,
    Flat,
    TransparentWall,
    Edge,
    Door,
    Diagonal,
    Unknown
}

/// <summary>
///     A side of a voxel by compass direction: north is row - 1, south row + 1, west column + 1 and east column - 1
///     (columns run westward, read from the executable: <see cref="ArenaSceneAssembler.NeighborOf" />).
/// </summary>
internal enum ArenaCompassFace
{
    North,
    South,
    East,
    West
}

/// <summary>The three voxel planes of one level, in the row-major layout the files store.</summary>
/// <remarks>An absent plane is an empty array and reads as all-air.</remarks>
internal sealed record ArenaLevelPlanes(int Width, int Depth, ushort[] Floor, ushort[] Map1, ushort[] Map2)
{
    /// <summary>The planes of one <c>.MIF</c> level.</summary>
    public static ArenaLevelPlanes FromMifLevel(ArenaMifLevel level)
    {
        ArgumentNullException.ThrowIfNull(level);
        return new ArenaLevelPlanes(level.Width, level.Depth, level.Floor, level.Map1, level.Map2);
    }

    /// <summary>The planes of one <c>.RMD</c> wilderness chunk.</summary>
    public static ArenaLevelPlanes FromRmd(ArenaRmdFile chunk)
    {
        ArgumentNullException.ThrowIfNull(chunk);
        return new ArenaLevelPlanes(ArenaRmdFile.Width, ArenaRmdFile.Depth, chunk.Floor, chunk.Map1, chunk.Map2);
    }

    /// <summary>Voxel id at a coordinate of a plane, 0 outside the grid or when the plane is absent.</summary>
    public static ushort At(ushort[] plane, int width, int depth, int x, int z)
    {
        if (plane.Length == 0 || x < 0 || z < 0 || x >= width || z >= depth)
        {
            return 0;
        }

        var index = x + z * width;
        return index < plane.Length ? plane[index] : (ushort)0;
    }
}

/// <summary>What an assembly emitted and what it could not resolve.</summary>
internal sealed class ArenaSceneCensus
{
    public int Walls { get; set; }

    public int RaisedPlatforms { get; set; }

    public int TransparentWalls { get; set; }

    public int Edges { get; set; }

    public int Doors { get; set; }

    public int Diagonals { get; set; }

    /// <summary>MAP1 flats (nibble 0x8) — sprites, not geometry; counted, not built.</summary>
    public int Flats { get; set; }

    /// <summary>MAP1 nibbles 0xC/0xE/0xF, which the reference leaves unrendered.</summary>
    public int UnknownVoxels { get; set; }

    public int FloorQuads { get; set; }

    public int DryChasms { get; set; }

    public int WetChasms { get; set; }

    public int LavaChasms { get; set; }

    /// <summary>MAP2 voxels that became storeys.</summary>
    public int UpperStoreys { get; set; }

    /// <summary>Tallest MAP2 stack, in storeys.</summary>
    public int MaxStoreys { get; set; }

    /// <summary>
    ///     MAP2 voxels with a zero texture byte, which build no storey (<see cref="ArenaSceneAssembler.Map2TextureId" />).
    ///     No shipped word has one: 0 of the 61,194 non-zero MAP2 words of the 726 .MIF levels and the 70 .RMD chunks of
    ///     GLOBAL.BSA (re-measured 2026-10-14; a former remark here counted 75,491). The game writes WILD001..004.RMD loose,
    ///     with the quarters of the city the player leaves, and those files shadow the archived chunks, so a played install
    ///     counts differently (none with a zero texture byte either). The rule is kept as it is and pinned by a synthetic
    ///     test.
    /// </summary>
    public int Map2ZeroTexture { get; set; }

    /// <summary>Texture ids that wrapped modulo 64 or fell outside the .INF list.</summary>
    public int ClampedTextureIds { get; set; }

    /// <summary>Chasm floors whose .INF declares no matching <c>*…CHASM</c> texture.</summary>
    public int MissingChasmTextures { get; set; }

    /// <summary>
    ///     Horizontal quads closing the chasms: a wet or lava cell's surface at its water line and a dry cell's bottom
    ///     (<see cref="ArenaChasmSurfaces" />).
    /// </summary>
    public int ChasmSurfaceQuads { get; set; }

    /// <summary>Raised platforms whose <c>*BOXCAP</c>/<c>*BOXSIDE</c> id the .INF never declares.</summary>
    public int MissingPlatformTextures { get; set; }

    public bool CeilingEmitted { get; set; }

    /// <summary>
    ///     Quads of the interior ceiling (<see cref="ArenaSceneAssembler.HasInteriorCeiling" />), one under every voxel that is
    ///     not a solid wall; <see cref="ArenaSceneAssembly.CeilingQuads" /> says where they lie in the mesh.
    /// </summary>
    public int CeilingQuads { get; set; }

    public int Quads { get; set; }
}

/// <summary>What an assembly produced: one mesh, ready for the GLB exporter or the viewer.</summary>
internal sealed record ArenaSceneAssembly(
    XnGineTriangleMesh Mesh,
    IReadOnlyList<XnGineMeshInstance> Instances,
    ArenaSceneCensus Census,
    ArenaInfVoxelTextures Textures,
    ArenaMapKind Kind)
{
    /// <summary>The distinct .INF texture slots the geometry draws opaque, in first-use order.</summary>
    public IEnumerable<int> UsedSlots => Mesh.SubMeshes
        .Select(s => s.TextureRecord)
        .Where(r => r != ArenaSceneAssembler.MissingTextureRecord && r != ArenaSceneAssembler.UndefinedRoofRecord &&
                    !ArenaChasmSurfaces.IsSurfaceRecord(r) &&
                    !ArenaSceneAssembler.IsKeyedRecord(r))
        .Distinct();

    /// <summary>
    ///     The distinct .INF texture slots the geometry draws with palette index 0 transparent
    ///     (<see cref="ArenaSceneAssembler.KeyedRecordBase" />), in first-use order.
    /// </summary>
    public IEnumerable<int> UsedKeyedSlots => Mesh.SubMeshes
        .Select(s => s.TextureRecord)
        .Where(ArenaSceneAssembler.IsKeyedRecord)
        .Select(ArenaSceneAssembler.KeyedSlot)
        .Distinct();

    /// <summary>The distinct chasm surface records the geometry references (<see cref="ArenaChasmSurfaces" />), in first-use order.</summary>
    public IEnumerable<int> UsedSurfaces => Mesh.SubMeshes
        .Select(s => s.TextureRecord)
        .Where(ArenaChasmSurfaces.IsSurfaceRecord)
        .Distinct();

    /// <summary>
    ///     Where the interior ceiling (<see cref="ArenaSceneAssembler.HasInteriorCeiling" />) lies in <see cref="Mesh" />: for
    ///     each of its sub-meshes, in order, the ascending ordinals of the quads that are ceiling faces (an empty list when
    ///     the sub-mesh holds none), quad q being the sub-mesh's vertices 4q to 4q + 3 and indices 6q to 6q + 5, since every
    ///     face the assembly emits is one such quad. <see cref="Mesh" /> keeps every face, the ceiling's included, as the 3D
    ///     pane and <c>classic level export</c> draw it; the scene readers move these faces into a ceiling node of their own
    ///     (the default-on <c>scene.ceilings</c> layer set) and leave every other face where it was.
    /// </summary>
    public IReadOnlyList<IReadOnlyList<int>> CeilingQuads { get; init; } = [];

    /// <summary>
    ///     How ACD.EXE lights each quad of <see cref="Mesh" /> (<see cref="ArenaQuadLight" />): for each sub-mesh, in order,
    ///     one entry per quad in the sub-mesh's quad order (quad q being its vertices 4q to 4q + 3), every quad the assembly
    ///     emits listed. Only the world view's palette light programs read it; the mesh itself is unchanged.
    /// </summary>
    public IReadOnlyList<IReadOnlyList<ArenaQuadLight>> QuadLights { get; init; } = [];
}

/// <summary>
///     Which of ACD.EXE's light functions a quad takes (docs/formats/arena-light-and-walk-20261010.md sections 1.3 to 1.6):
///     the wall function at its end points, the floor function per pixel, or none.
/// </summary>
internal enum ArenaQuadLightKind
{
    /// <summary>
    ///     A wall-like side face with an inner side: a solid wall, a transparent wall, a door, a raised platform's side or a
    ///     MAP2 storey (the wall function; a light on the face's inner side adds DGROUP:BB02, 0000:B6AB -&gt; B7A9).
    /// </summary>
    Wall,

    /// <summary>An edge plate or a diagonal: the wall function, never flagging an inner side (section 1.4).</summary>
    Plate,

    /// <summary>A chasm's wall, the face of a neighbor into the pit, drawn by the floor pass (section 1.7, correction 1).</summary>
    PitWall,

    /// <summary>A floor, an interior ceiling or a raised platform's underside (the floor function).</summary>
    Floor,

    /// <summary>A platform top, a block cap or a MAP2 cap: never shaded (0000:8AF2, section 1.6).</summary>
    Cap,

    /// <summary>A chasm's surface or a dry pit's fill: BMT's stand-in for the screen-space background (section 1.6).</summary>
    Surface
}

/// <summary>How one quad is lit (<see cref="ArenaSceneAssembly.QuadLights" />).</summary>
/// <param name="Kind">The light function the quad takes.</param>
/// <param name="Side">
///     For <see cref="ArenaQuadLightKind.Wall" /> and <see cref="ArenaQuadLightKind.PitWall" />, the game's face code: 0 the
///     voxel's north side, 1 west, 2 south, 3 east (docs/formats/arena-orientation-20261007.md); -1 for every other kind.
/// </param>
/// <param name="Plane">
///     The face's plane coordinate in native units on the axis its code tests (0000:B6AB -&gt; B7A9: face 0 z, 1 x, 2 z,
///     3 x; x west, z south): a light is on the inner side when its z &gt;= 128 r (0), x &lt; 128 (c + 1) (1), z &lt;
///     128 (r + 1) (2) or x &gt;= 128 c (3); 0 when <paramref name="Side" /> is -1.
/// </param>
internal readonly record struct ArenaQuadLight(ArenaQuadLightKind Kind, int Side, int Plane)
{
    /// <summary>A quad of a kind that flags no inner side.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The light.</returns>
    public static ArenaQuadLight Of(ArenaQuadLightKind kind)
    {
        return new ArenaQuadLight(kind, -1, 0);
    }
}

/// <summary>
///     Turns one Arena level — its FLOR, MAP1 and MAP2 planes plus the .INF that names its
///     textures — into a textured voxel mesh.
///     <para>
///         <b>Frame.</b> One voxel is one unit. Each face is built in a glTF-style Y-up compass
///         frame and stored in the XnGine <b>Y-DOWN</b> space every other classic assembler here
///         uses by negating Y alone, its corner order kept (<c>Emit</c>). Both consumers state
///         <see cref="XnGineGlbFrame.ArenaYFlip" />, which negates Y again and keeps the order: the
///         GLB exporter writes the build frame itself, and the viewer adapter that frame turned into
///         its Z-up basis. In the build frame <b>+X is EAST, +Z is SOUTH, +Y is up</b>; row <c>r</c> spans
///         <c>z ∈ [r, r+1]</c> and column <c>c</c> spans <c>x ∈ [Width-1-c, Width-c]</c>, so column 0
///         is the EAST edge, as in the game (read from its executable, below). That is a right-handed
///         compass frame, which is what keeps the level from coming out mirrored.
///     </para>
///     <para>
///         ⚑ What is MEASURED about that frame (2026-09-08, 550 .MIF / 726 levels / 69 .RMD):
///         MHDR start points read as <c>(column, row) = (x/128, y/128)</c> land on a walkable
///         voxel 140 of 140 times and transposed only 62 of 140 (65 land inside walls); the
///         saved-game plane oracle on the board fixes the planes as row-major; a diagonal wall
///         with bit 0x100 CLEAR joins the (column-min,row-min) corner to the (column-max,row-max)
///         corner — 640 to 0 on the loose neighbour test and 322+318 to 0 on the strict one —
///         and bit SET joins the other two (652 to 2); and edge voxels with orientation 0/8 run
///         along columns while 4/C run along rows (526 of 541 single-axis cases), so their faces
///         lie on the row axis and column axis respectively.
///     </para>
///     <para>
///         ⚑ Which way is north is READ from the executable (2026-10-07; ACD.EXE v1.07, A.EXE v1.06
///         and v1.04 agree; <c>docs/formats/arena-orientation-20261007.md</c>). The game indexes its
///         planes as row * 256 + column * 2 with column = x >> 7 and row = z >> 7 (v1.07 0000:F697),
///         moving at heading h adds (sin h, cos h) to (x, z) (0000:F8E1), and its compass
///         (0000:4D7C over SLIDER.IMG) reads S, W, N and E at headings 0, 0x80, 0x100 and 0x180. So
///         north is -z (row 0 is the north edge) and east is -x (column 0 is the east edge): the
///         game's frame is +x WEST, +y DOWN, +z SOUTH, the frame the reference states and this
///         assembler was built on. The automap (0000:2F6D, north up), the direction words
///         (2DA2:0470) and the edge-wall table agree. Its 3D view is proper: facing north it draws
///         east on the right (rotation 0000:93BC, projection 0000:ADD4), so this frame, exported
///         through <c>XnGineGlbFrame.ArenaYFlip</c>, is the level as the game shows it, not its
///         mirror image.
///     </para>
///     <para>
///         <b>Heights.</b> A wall is <c>*CEILING/128</c> voxels tall, the height the game's handler leaves after
///         every <c>*CEILING</c> line of the .INF (<see cref="ArenaVoxelCeiling.Height" />; 100/128 = 0.78 when the
///         .INF gives none or a later bare line resets it, as RD1.INF and RD2.INF do). MAP2 storeys are the game's
///         (read from ACD.EXE 2026-10-09,
///         <c>docs/formats/arena-texture-directions-20261009.md</c>): drawn only outdoors, each 99 units
///         tall from 99 up, 1..4 of them by the voxel's 0x80 / 0x8000 bits (0x8080 gives 4; the
///         reference's <c>getMap2VoxelHeight</c> tests 0x80 first and draws it 2 high), texture
///         low &amp; 0x3F. Raised platforms take <see cref="ArenaRaisedPlatformTable" />'s heights and
///         thicknesses as the game loads them.
///     </para>
///     <para>
///         <b>Textures</b> (the same doc, investigator and verifier): image column 0 lies at a wall face's
///         left edge seen from outside and row 0 at its top; an edge plate's column 0 is at the plate's
///         west (N), south (W), west outside / east inside (S) or north (E) end, so three of its outward
///         faces read mirrored, as the game shows them; a closed door is the voxel's four wall faces; a
///         floor, an interior ceiling and a platform underside lay image rows WEST and columns SOUTH with
///         texel (0, 0) at the cell's north-east corner, a platform top and a block's cap rows west and
///         columns NORTH from the south-east corner; a platform side shows the 4 (t + 1) rows the game's
///         tables pick (<see cref="RaisedPlatformSideRows" />), and its underside the <c>*BOXCAP</c> texture
///         two units above its bottom.
///     </para>
/// </summary>
internal static class ArenaSceneAssembler
{
    /// <summary>Arena's positional unit: 128 per voxel.</summary>
    public const float ArenaUnitsPerVoxel = 128f;

    /// <summary>Texel size of every wall/floor texture the game ships.</summary>
    public const int TextureSize = 64;

    /// <summary>
    ///     Texture archive number the level's materials are keyed under. The record is the
    ///     .INF slot; the archive only keeps them apart from a real XnGine (archive, record).
    /// </summary>
    public const int TextureArchive = 0x0A;

    /// <summary>
    ///     The first record of a face drawn with palette index 0 TRANSPARENT: record = base + slot. ACD.EXE skips texel 0
    ///     whenever DGROUP:BA7F is non-zero (`test byte [BA7F], 0xFF` at 0000:B8BA, B909, B9ED, BA5E), which it sets for a
    ///     transparent wall (0000:CD0B), a door (CD6B), a raised platform's sides (CF09) and an edge plate (CD58, then 2 and
    ///     1 at CF53 and D28A); solid walls, MAP2 storeys, diagonals, floors, ceilings and caps draw it
    ///     (docs/formats/arena-texture-directions-20261009.md).
    /// </summary>
    public const int KeyedRecordBase = 0x4000;

    /// <summary>The slots a keyed record can name: every .INF lists fewer.</summary>
    private const int KeyedRecordSpan = 0x1000;

    /// <summary>Whether a record draws its slot with palette index 0 transparent (<see cref="KeyedRecordBase" />).</summary>
    /// <param name="record">An assembly record.</param>
    /// <returns>True for a keyed record.</returns>
    public static bool IsKeyedRecord(int record)
    {
        return record is >= KeyedRecordBase and < KeyedRecordBase + KeyedRecordSpan;
    }

    /// <summary>The slot a keyed record draws (<see cref="IsKeyedRecord" />).</summary>
    /// <param name="record">A keyed record.</param>
    /// <returns>The slot.</returns>
    public static int KeyedSlot(int record)
    {
        return record - KeyedRecordBase;
    }

    /// <summary>The keyed record of a slot; the missing-texture record stays as it is.</summary>
    private static int Keyed(int slot)
    {
        return slot == MissingTextureRecord ? slot : KeyedRecordBase + slot;
    }

    /// <summary>Record used for a face whose texture could not be resolved.</summary>
    public const int MissingTextureRecord = 0x7FFF;

    /// <summary>
    ///     Solid black presentation of the undefined wall and MAP2 roof texture. This keeps the existing cap geometry;
    ///     authored platform caps and interior ceilings retain their own texture records (owner ruling 2026-10-27).
    /// </summary>
    public const int UndefinedRoofRecord = 0x7FFB;

    /// <summary>Most vertices one sub-mesh may hold: the viewer indexes with 16 bits.</summary>
    public const int MaxVerticesPerSubMesh = 65_532;

    /// <summary>The FLOR texture id of a dry chasm, a pit one wall height deep.</summary>
    public const int DryChasmId = 0xC;

    /// <summary>The FLOR texture id of a wet chasm, a pool of water.</summary>
    public const int WetChasmId = 0xD;

    /// <summary>The FLOR texture id of a lava chasm.</summary>
    public const int LavaChasmId = 0xE;

    /// <summary>The eye height the walker keeps above its feet, in native units (<c>ArenaVoxelCollision.EyeHeight</c>).</summary>
    private const float WalkerEyeHeight = 60f;

    /// <summary>How far above a raised platform's bottom the game draws its underside, in native units (0000:CBB4..CBC8).</summary>
    private const float PlatformUndersideLift = 2f;

    /// <summary>A city platform side's row offset per height index: ACD.EXE's CC74 city row &amp; 63 (0000:CE61..CEC6).</summary>
    private static readonly int[] CitySideRowOffsets = [0, 16, 32, 48, 36, 8, 44, 16];

    /// <summary>Classifies a MAP1 voxel id.</summary>
    public static ArenaVoxelKind Classify(ushort map1)
    {
        if (map1 == 0)
        {
            return ArenaVoxelKind.Air;
        }

        if ((map1 & 0x8000) == 0)
        {
            // ACD.EXE compares the WHOLE low and high bytes (the classifier 0000:CF20 and the neighbor test 0000:CCC3..CCCA);
            // a 7-bit compare also called 19 retail words walls whose low byte sets bit 7 (a *BOXCAP index of 8 or more;
            // BLANK.MIF's 0x0080 among them), which the game draws as raised platforms.
            return (map1 & 0xFF) == map1 >> 8 ? ArenaVoxelKind.Wall : ArenaVoxelKind.RaisedPlatform;
        }

        return (map1 >> 12) switch
        {
            0x8 => ArenaVoxelKind.Flat,
            0x9 => ArenaVoxelKind.TransparentWall,
            0xA => ArenaVoxelKind.Edge,
            0xB => ArenaVoxelKind.Door,
            0xD => ArenaVoxelKind.Diagonal,
            _ => ArenaVoxelKind.Unknown
        };
    }

    /// <summary>Storeys a MAP2 voxel stacks: 0x80 → 2, 0x8000 → 3, both → 4, neither → 1.</summary>
    public static int Map2Height(ushort map2)
    {
        var low = (map2 & 0x80) != 0;
        var high = (map2 & 0x8000) != 0;
        if (low && high)
        {
            return 4;
        }

        if (high)
        {
            return 3;
        }

        return low ? 2 : 1;
    }

    /// <summary>The FLOR texture id of a floor word: its high byte.</summary>
    public static int FloorTextureId(ushort floor)
    {
        return (floor & 0xFF00) >> 8;
    }

    /// <summary>True for a FLOR texture id that builds a chasm instead of a floor: dry 0xC, wet 0xD, lava 0xE.</summary>
    public static bool IsChasm(int floorTextureId)
    {
        return floorTextureId is DryChasmId or WetChasmId or LavaChasmId;
    }

    /// <summary>
    ///     The slot a chasm's faces draw with in the 3D view: the .INF's <c>*DRYCHASM</c>, <c>*WETCHASM</c> (or its
    ///     <c>*BOXCAP 6</c> fallback, <see cref="ArenaInfVoxelTextures.WetChasmIndex" />) or <c>*LAVACHASM</c> texture.
    /// </summary>
    /// <param name="floorTextureId">The FLOR texture id (<see cref="FloorTextureId" />).</param>
    /// <param name="textures">The level's voxel-texture index.</param>
    /// <returns>The slot, or null when the id is no chasm or the .INF declares no texture for it.</returns>
    public static int? ChasmSlot(int floorTextureId, ArenaInfVoxelTextures textures)
    {
        ArgumentNullException.ThrowIfNull(textures);
        return floorTextureId switch
        {
            DryChasmId => textures.DryChasmIndex,
            WetChasmId => textures.WetChasmIndex,
            LavaChasmId => textures.LavaChasmIndex,
            _ => null
        };
    }

    /// <summary>The texture id a solid wall's faces draw with: the word's bits 8 to 14, less one.</summary>
    /// <param name="map1">A MAP1 word <see cref="Classify" /> reads as <see cref="ArenaVoxelKind.Wall" />.</param>
    /// <returns>The id, before <see cref="ArenaInfVoxelTextures.ResolveIndex" /> wraps and bounds it.</returns>
    public static int WallTextureId(ushort map1)
    {
        return ((map1 & 0x7F00) >> 8) - 1;
    }

    /// <summary>The texture id a transparent wall's faces draw with: the word's low byte, less one.</summary>
    /// <param name="map1">A MAP1 word <see cref="Classify" /> reads as <see cref="ArenaVoxelKind.TransparentWall" />.</param>
    /// <returns>The id, before <see cref="ArenaInfVoxelTextures.ResolveIndex" /> wraps and bounds it.</returns>
    public static int TransparentWallTextureId(ushort map1)
    {
        return (map1 & 0x00FF) - 1;
    }

    /// <summary>The texture id an edge wall draws with: the word's low six bits, less one, and at least 0.</summary>
    /// <param name="map1">A MAP1 word <see cref="Classify" /> reads as <see cref="ArenaVoxelKind.Edge" />.</param>
    /// <returns>The id, before <see cref="ArenaInfVoxelTextures.ResolveIndex" /> wraps and bounds it.</returns>
    public static int EdgeTextureId(ushort map1)
    {
        return Math.Max(0, (map1 & 0x003F) - 1);
    }

    /// <summary>The texture id a door's faces draw with: the word's low six bits, less one.</summary>
    /// <param name="map1">A MAP1 word <see cref="Classify" /> reads as <see cref="ArenaVoxelKind.Door" />.</param>
    /// <returns>The id, before <see cref="ArenaInfVoxelTextures.ResolveIndex" /> wraps and bounds it.</returns>
    public static int DoorTextureId(ushort map1)
    {
        return (map1 & 0x003F) - 1;
    }

    /// <summary>The texture id a diagonal wall draws with: the word's low byte, less one.</summary>
    /// <param name="map1">A MAP1 word <see cref="Classify" /> reads as <see cref="ArenaVoxelKind.Diagonal" />.</param>
    /// <returns>The id, before <see cref="ArenaInfVoxelTextures.ResolveIndex" /> wraps and bounds it.</returns>
    public static int DiagonalTextureId(ushort map1)
    {
        return (map1 & 0x00FF) - 1;
    }

    /// <summary>
    ///     The texture id a MAP1 word's faces draw with, by its kind (<see cref="Classify" />): a solid wall's, a
    ///     transparent wall's, an edge's, a door's or a diagonal's. The one rule this mesher builds with; every other reader
    ///     of a MAP1 word's texture goes through it.
    /// </summary>
    /// <param name="map1">A MAP1 word.</param>
    /// <returns>
    ///     The id, before <see cref="ArenaInfVoxelTextures.ResolveIndex" /> wraps and bounds it; null for air, a flat, the
    ///     undocumented nibbles and a raised platform, whose faces take the .INF's <c>*BOXCAP</c> and <c>*BOXSIDE</c> slots
    ///     instead (<see cref="RaisedPlatformCapSlot" />, <see cref="RaisedPlatformSideSlot" />).
    /// </returns>
    public static int? Map1TextureId(ushort map1)
    {
        return Classify(map1) switch
        {
            ArenaVoxelKind.Wall => WallTextureId(map1),
            ArenaVoxelKind.TransparentWall => TransparentWallTextureId(map1),
            ArenaVoxelKind.Edge => EdgeTextureId(map1),
            ArenaVoxelKind.Door => DoorTextureId(map1),
            ArenaVoxelKind.Diagonal => DiagonalTextureId(map1),
            _ => null
        };
    }

    /// <summary>The texture id a MAP2 storey draws with: the word's low six bits, less one (ACD.EXE 0000:CF2C).</summary>
    /// <param name="map2">A MAP2 word.</param>
    /// <returns>
    ///     The id, before <see cref="ArenaInfVoxelTextures.ResolveIndex" /> wraps and bounds it; negative when the texture
    ///     byte is 0, which builds no storey (<see cref="ArenaSceneCensus.Map2ZeroTexture" />).
    /// </returns>
    public static int Map2TextureId(ushort map2)
    {
        return (map2 & 0x003F) - 1;
    }

    /// <summary>The height of one MAP2 storey in native units, and of the first storey's bottom (ACD.EXE 0000:D22B).</summary>
    public const float Map2StoreyHeight = 99f;

    /// <summary>Whether a world draws its MAP2 plane: only outdoors (ACD.EXE tests C398 &amp; 4 at 0000:CA73).</summary>
    /// <param name="kind">The level's world kind.</param>
    /// <returns>True for a city or the wilderness.</returns>
    public static bool DrawsMap2(ArenaMapKind kind)
    {
        return kind != ArenaMapKind.Interior;
    }

    /// <summary>
    ///     The span a MAP2 voxel's storeys fill, in native units above the floor: from <see cref="Map2StoreyHeight" /> up,
    ///     one storey height per storey (<see cref="Map2Height" />); null when the world draws no MAP2 or the word's texture
    ///     byte is 0. The one rule the mesher builds storeys with and the walk collision blocks on.
    /// </summary>
    /// <param name="map2">A MAP2 word.</param>
    /// <param name="kind">The level's world kind.</param>
    /// <returns>The bottom and top, or null.</returns>
    public static (float Bottom, float Top)? Map2Span(ushort map2, ArenaMapKind kind)
    {
        if (map2 == 0 || !DrawsMap2(kind) || Map2TextureId(map2) < 0)
        {
            return null;
        }

        return (Map2StoreyHeight, Map2StoreyHeight * (Map2Height(map2) + 1));
    }

    /// <summary>The slot a raised platform's top draws with: the .INF's <c>*BOXCAP</c> of the word's bits 4 to 7.</summary>
    /// <param name="map1">A MAP1 word <see cref="Classify" /> reads as <see cref="ArenaVoxelKind.RaisedPlatform" />.</param>
    /// <param name="textures">The level's voxel-texture index.</param>
    /// <returns>The slot, or null when the .INF declares no such cap.</returns>
    public static int? RaisedPlatformCapSlot(ushort map1, ArenaInfVoxelTextures textures)
    {
        ArgumentNullException.ThrowIfNull(textures);
        return textures.BoxCap((map1 & 0x00F0) >> 4);
    }

    /// <summary>
    ///     The slot a raised platform's sides draw with: the .INF's <c>*BOXSIDE</c> of the word's bits 0 to 3, or
    ///     <c>*BOXSIDE 0</c> when that id is undeclared (<see cref="ArenaInfVoxelTextures.BoxSide" />).
    /// </summary>
    /// <param name="map1">A MAP1 word <see cref="Classify" /> reads as <see cref="ArenaVoxelKind.RaisedPlatform" />.</param>
    /// <param name="textures">The level's voxel-texture index.</param>
    /// <returns>The slot, or null when the .INF declares neither.</returns>
    public static int? RaisedPlatformSideSlot(ushort map1, ArenaInfVoxelTextures textures)
    {
        ArgumentNullException.ThrowIfNull(textures);
        return textures.BoxSide(map1 & 0x000F);
    }

    /// <summary>The four sides of a voxel in the order the emitters visit them: north, south, east, west.</summary>
    public static IReadOnlyList<ArenaCompassFace> CompassFaces { get; } =
        [ArenaCompassFace.North, ArenaCompassFace.South, ArenaCompassFace.East, ArenaCompassFace.West];

    /// <summary>
    ///     The face an edge plate stands on, from the word's bits 6 and 7: 0 north, 4 west, 8 south, C east (ACD.EXE takes
    ///     bits 6-7 at 0000:CD4C and draws entry 4 + orientation of its face table, DGROUP:D74A: the voxel's -z, +x, +z and
    ///     -x edge, docs/formats/arena-orientation-20261007.md). The one rule the mesher builds plates with and the top
    ///     view's thin walls stroke.
    /// </summary>
    /// <param name="map1">A MAP1 word <see cref="Classify" /> reads as <see cref="ArenaVoxelKind.Edge" />.</param>
    /// <returns>The face.</returns>
    public static ArenaCompassFace EdgeFace(ushort map1)
    {
        return ((map1 & 0x00C0) >> 4) switch
        {
            0x0 => ArenaCompassFace.North,
            0x4 => ArenaCompassFace.West,
            0x8 => ArenaCompassFace.South,
            _ => ArenaCompassFace.East
        };
    }

    /// <summary>
    ///     A diagonal wall's ends as fractions of its voxel in index space (a column fraction f lies at x = W - c - f, a row
    ///     fraction g at z = r + g): bit 0x100 clear joins (0, 0) to (1, 1), the north-east corner to the south-west one;
    ///     set joins (1, 0) to (0, 1), the north-west corner to the south-east one (measured 640:0 and 322+318:0 on retail
    ///     neighbor walls, see the type remarks). The one rule the mesher builds diagonals with and the top view strokes.
    /// </summary>
    /// <param name="map1">A MAP1 word <see cref="Classify" /> reads as <see cref="ArenaVoxelKind.Diagonal" />.</param>
    /// <returns>The first end's column and row fractions, then the second end's.</returns>
    public static (float ColumnA, float RowA, float ColumnB, float RowB) DiagonalCorners(ushort map1)
    {
        return (map1 & 0x0100) == 0 ? (0f, 0f, 1f, 1f) : (1f, 0f, 0f, 1f);
    }

    /// <summary>
    ///     The voxel across one side, in index space: north row - 1, south row + 1, west column + 1 and east column - 1
    ///     (columns increase WESTWARD: the face choice at ACD.EXE 0000:CB20 pairs the west face with the neighbor at
    ///     column + 1).
    /// </summary>
    /// <param name="column">The voxel's column.</param>
    /// <param name="row">The voxel's row.</param>
    /// <param name="face">The side.</param>
    /// <returns>The neighbor's column and row, which may lie off the level.</returns>
    public static (int Column, int Row) NeighborOf(int column, int row, ArenaCompassFace face)
    {
        return face switch
        {
            ArenaCompassFace.North => (column, row - 1),
            ArenaCompassFace.South => (column, row + 1),
            ArenaCompassFace.West => (column + 1, row),
            _ => (column - 1, row)
        };
    }

    /// <summary>
    ///     Whether a wall-like voxel shows a side: when the voxel across it is not a solid wall (off the level counts as
    ///     air, <see cref="ArenaLevelPlanes.At" />; ACD.EXE 0000:CCC3..CCDD). The one rule a solid wall's, a transparent
    ///     wall's and a door's faces are built with, and the top view's thin walls and passage outlines stroke.
    /// </summary>
    /// <param name="planes">The level's planes.</param>
    /// <param name="column">The voxel's column.</param>
    /// <param name="row">The voxel's row.</param>
    /// <param name="face">The side.</param>
    /// <returns>True when the side is built.</returns>
    public static bool WallFaceShown(ArenaLevelPlanes planes, int column, int row, ArenaCompassFace face)
    {
        ArgumentNullException.ThrowIfNull(planes);
        var (neighborColumn, neighborRow) = NeighborOf(column, row, face);
        return Classify(ArenaLevelPlanes.At(planes.Map1, planes.Width, planes.Depth, neighborColumn, neighborRow)) !=
               ArenaVoxelKind.Wall;
    }

    /// <summary>
    ///     The height, in voxels above the walking floor, the world viewer's walk collision stands on over a FLOR voxel: 0
    ///     for a floor; over a chasm, where the game puts the player's eye less the walker's 60-unit eye height, so the
    ///     walking eye is the game's. ACD.EXE's eye targets over a chasm cell (0000:FA06..FA5F, read and emulated by the
    ///     chasm RE and its verifier, 2026-10-09) are 25 below the floor in an interior, 50 in a city and 10 in the
    ///     wilderness while swimming, and 80 in a dry pit; standing elsewhere it is 60 above. Collision only: what a chasm
    ///     draws is <see cref="ArenaChasmSurfaces" />. ⛔ Until 2026-10-09 this was OpenTESArena's surface, -83 (its own
    ///     "guess-and-checked value") plus those eye heights, and a dry pit fell to minus the wall height.
    /// </summary>
    /// <param name="floorTextureId">The FLOR texture id (<see cref="FloorTextureId" />).</param>
    /// <param name="kind">The level's world kind, which picks the swimming eye height.</param>
    /// <param name="wallHeight">The level's wall height in voxels (<c>*CEILING</c> / 128); kept for callers, unused.</param>
    /// <returns>The walking surface's height in voxels.</returns>
    public static float FloorSurface(int floorTextureId, ArenaMapKind kind, float wallHeight)
    {
        _ = wallHeight;
        var eye = floorTextureId switch
        {
            DryChasmId => -80f,
            WetChasmId or LavaChasmId => kind switch
            {
                ArenaMapKind.Interior => -25f,
                ArenaMapKind.City => -50f,
                _ => -10f
            },
            _ => WalkerEyeHeight
        };
        return (eye - WalkerEyeHeight) / ArenaUnitsPerVoxel;
    }

    /// <summary>
    ///     The base offset and the thickness, in voxels, of a raised platform: the MAP1 high byte is <c>0tttthhh</c>, and
    ///     the two indices pick a height and a thickness from <paramref name="platforms" /> as the game loads them for the
    ///     world and the .INF's box scales (<see cref="ArenaRaisedPlatformTable.Height" />). The one rule
    ///     <see cref="Assemble" /> builds platforms with and the world viewer's walk collision samples.
    /// </summary>
    /// <param name="map1">A MAP1 word <see cref="Classify" /> reads as <see cref="ArenaVoxelKind.RaisedPlatform" />.</param>
    /// <param name="kind">The level's world kind, which picks the table row.</param>
    /// <param name="boxScales">The .INF's box scales in file order (<see cref="ArenaVoxelCeiling.BoxScales" />).</param>
    /// <param name="platforms">The raised-platform tables.</param>
    /// <returns>The platform's bottom above the floor and its thickness, in voxels.</returns>
    public static (float Offset, float Thickness) RaisedPlatform(ushort map1, ArenaMapKind kind,
        IReadOnlyList<int> boxScales, ArenaRaisedPlatformTable platforms)
    {
        ArgumentNullException.ThrowIfNull(platforms);
        var msb = (map1 & 0x7F00) >> 8;
        var heightIndex = msb & 0x07;
        var thicknessIndex = (msb & 0x78) >> 3;
        return (platforms.Height(kind, heightIndex, boxScales) / ArenaUnitsPerVoxel,
            platforms.Thickness(kind, thicknessIndex, boxScales) / ArenaUnitsPerVoxel);
    }

    /// <summary>
    ///     The texel rows a raised platform's sides show, top to bottom (ACD.EXE 0000:CE61..CEC6): 4 (t + 1) rows ending at
    ///     row 64 less an offset of 8h in an interior, 0, 16, 32, 48, 36, 8, 44 or 16 (h = 0..7) in a city and (8h + 4) &amp; 63
    ///     in the wilderness, whatever the platform's drawn height (never scaled by <c>*CEILING</c>). The first row may be
    ///     negative: the game then reads the previous texture column's last rows, which a repeating sampler approximates
    ///     with the face's own column (docs/formats/arena-texture-directions-20261009.md section 4).
    /// </summary>
    /// <param name="map1">A MAP1 word <see cref="Classify" /> reads as <see cref="ArenaVoxelKind.RaisedPlatform" />.</param>
    /// <param name="kind">The level's world kind.</param>
    /// <returns>The first and the last-plus-one row, in texels.</returns>
    public static (float Top, float Bottom) RaisedPlatformSideRows(ushort map1, ArenaMapKind kind)
    {
        var msb = (map1 & 0x7F00) >> 8;
        var heightIndex = msb & 0x07;
        var thicknessIndex = (msb & 0x78) >> 3;
        var offset = kind switch
        {
            ArenaMapKind.Interior => 8 * heightIndex,
            ArenaMapKind.City => CitySideRowOffsets[heightIndex],
            _ => (8 * heightIndex + 4) & 63
        };
        var rows = 4 * (thicknessIndex + 1);
        var top = TextureSize - rows - offset;
        return (top, top + rows);
    }

    /// <summary>
    ///     True when a level builds a ceiling over every voxel that is not a solid wall, at the wall height: an interior
    ///     whose .INF does not mark it a fog interior (<see cref="ArenaVoxelCeiling.FogInterior" />, which the game draws
    ///     with no ceiling pass) and whose MAP2 plane is empty.
    /// </summary>
    /// <param name="planes">The level's planes.</param>
    /// <param name="textures">The level's voxel-texture index.</param>
    /// <param name="kind">The level's world kind.</param>
    /// <returns>Whether the ceiling is built.</returns>
    public static bool HasInteriorCeiling(ArenaLevelPlanes planes, ArenaInfVoxelTextures textures, ArenaMapKind kind)
    {
        ArgumentNullException.ThrowIfNull(planes);
        ArgumentNullException.ThrowIfNull(textures);
        return kind == ArenaMapKind.Interior && !textures.Ceiling.FogInterior && !planes.Map2.Any(v => v != 0);
    }

    /// <summary>Assembles one level.</summary>
    /// <param name="planes">The level's voxel planes.</param>
    /// <param name="textures">The .INF texture index the ids resolve through.</param>
    /// <param name="kind">Which world the level belongs to; picks platform tables and chasm depths.</param>
    /// <param name="name">Instance label.</param>
    /// <param name="platforms">Raised-platform tables; the retail executable's when null.</param>
    /// <param name="waterLines">
    ///     Where the level's wet and lava chasms draw their surface, from their wall textures
    ///     (<see cref="ArenaChasmSurfaces.WaterLineDepth(ReadOnlySpan{byte}, int, int)" />); full depth when null.
    /// </param>
    public static ArenaSceneAssembly Assemble(
        ArenaLevelPlanes planes,
        ArenaInfVoxelTextures textures,
        ArenaMapKind kind,
        string name,
        ArenaRaisedPlatformTable? platforms = null,
        ArenaChasmWaterLines? waterLines = null)
    {
        ArgumentNullException.ThrowIfNull(planes);
        ArgumentNullException.ThrowIfNull(textures);
        ArgumentNullException.ThrowIfNull(name);

        var context = new Context(planes, textures, kind, platforms ?? ArenaRaisedPlatformTable.Retail,
            waterLines ?? ArenaChasmWaterLines.FullDepth);
        var census = context.Census;
        var w = planes.Width;
        var d = planes.Depth;

        var ceiling = HasInteriorCeiling(planes, textures, kind);

        for (var r = 0; r < d; r++)
        {
            for (var c = 0; c < w; c++)
            {
                var map1 = ArenaLevelPlanes.At(planes.Map1, w, d, c, r);
                var map1Kind = Classify(map1);

                EmitFloor(context, c, r, map1Kind);
                EmitMap1(context, c, r, map1, map1Kind);
                EmitMap2(context, c, r);

                if (ceiling && map1Kind != ArenaVoxelKind.Wall)
                {
                    var slot = textures.Ceiling.TextureIndex ?? 0;
                    context.Quad(slot, Face.Bottom, c, r, context.WallHeight, context.WallHeight, isCeiling: true);
                    census.CeilingQuads++;
                }
            }
        }

        census.CeilingEmitted = ceiling;

        var mesh = context.Build(w, d, out var ceilingQuads, out var quadLights);
        var instances = new List<XnGineMeshInstance>();
        if (mesh.SubMeshes.Count > 0)
        {
            instances.Add(new XnGineMeshInstance(mesh, Matrix4x4.Identity, name));
        }

        return new ArenaSceneAssembly(mesh, instances, census, textures, kind)
        {
            CeilingQuads = ceilingQuads,
            QuadLights = quadLights
        };
    }

    private static void EmitFloor(Context ctx, int c, int r, ArenaVoxelKind map1Kind)
    {
        var floor = ArenaLevelPlanes.At(ctx.Planes.Floor, ctx.Planes.Width, ctx.Planes.Depth, c, r);
        var textureId = FloorTextureId(floor);

        if (IsChasm(textureId))
        {
            EmitChasm(ctx, c, r, textureId);
            return;
        }

        if (map1Kind == ArenaVoxelKind.Wall)
        {
            // Hidden under a solid wall; the reference removes these internal faces too.
            return;
        }

        var slot = ctx.Slot(textureId);
        ctx.Quad(slot, Face.Top, c, r, 0f, 0f);
        ctx.Census.FloorQuads++;
    }

    private static void EmitChasm(Context ctx, int c, int r, int textureId)
    {
        var slotIndex = ChasmSlot(textureId, ctx.Textures);
        switch (textureId)
        {
            case DryChasmId:
                ctx.Census.DryChasms++;
                break;
            case WetChasmId:
                ctx.Census.WetChasms++;
                break;
            default:
                ctx.Census.LavaChasms++;
                break;
        }

        if (slotIndex is null)
        {
            ctx.Census.MissingChasmTextures++;
        }

        // ArenaChasmSurfaces: the walls reach the water line (98 for a dry pit and in a city), texture row 0 two units
        // above the floor, and the surface closes the pit there.
        var depth = ArenaChasmSurfaces.SurfaceDepth(textureId, ctx.Kind, ctx.WaterLines);
        var bottom = -depth / ArenaUnitsPerVoxel;
        var surface = ArenaChasmSurfaces.SurfaceRecord(textureId, ctx.Kind);
        if (surface == ArenaChasmSurfaces.DryBottomRecord)
        {
            ctx.Quad(surface, Face.Top, c, r, bottom, bottom, light: ArenaQuadLightKind.Surface);
        }
        else
        {
            ctx.SurfaceQuad(surface, c, r, bottom);
        }

        ctx.Census.ChasmSurfaceQuads++;
        var slot = slotIndex ?? MissingTextureRecord;
        const float texelsPerUnit = TextureSize / ArenaChasmSurfaces.WallTextureSpan;
        var v0 = ArenaChasmSurfaces.WallTopAboveFloor * texelsPerUnit;
        var v1 = (ArenaChasmSurfaces.WallTopAboveFloor + depth) * texelsPerUnit;

        // The pit's walls are the faces of the cells around it that are not themselves chasms, facing into it: each such
        // cell's own outward face on the pit's side, so texture u runs as on any outward wall face there (0000:D0A1). A cell
        // under a solid MAP1 block draws its wall too, as the game does.
        foreach (var face in Context.SideFaces)
        {
            var (nc, nr) = Neighbour(c, r, face);
            if (nc < 0 || nr < 0 || nc >= ctx.Planes.Width || nr >= ctx.Planes.Depth)
            {
                continue;
            }

            var neighbourFloor = ArenaLevelPlanes.At(ctx.Planes.Floor, ctx.Planes.Width, ctx.Planes.Depth, nc, nr);
            if (IsChasm(FloorTextureId(neighbourFloor)))
            {
                continue;
            }

            ctx.Quad(slot, Opposite(face), nc, nr, bottom, 0f, v0, v1, light: ArenaQuadLightKind.PitWall);
        }
    }

    /// <summary>The side face opposite another: the face a neighbour shows toward this voxel.</summary>
    private static Face Opposite(Face face)
    {
        return face switch
        {
            Face.North => Face.South,
            Face.South => Face.North,
            Face.East => Face.West,
            Face.West => Face.East,
            _ => face
        };
    }

    private static void EmitMap1(Context ctx, int c, int r, ushort map1, ArenaVoxelKind kind)
    {
        var h = ctx.WallHeight;
        switch (kind)
        {
            case ArenaVoxelKind.Air:
                return;
            case ArenaVoxelKind.Flat:
                ctx.Census.Flats++;
                return;
            case ArenaVoxelKind.Unknown:
                ctx.Census.UnknownVoxels++;
                return;
            case ArenaVoxelKind.Wall:
            {
                ctx.Census.Walls++;
                var slot = ctx.Slot(WallTextureId(map1));
                foreach (var face in Context.SideFaces)
                {
                    if (WallFaceShown(ctx.Planes, c, r, Compass(face)))
                    {
                        ctx.Quad(slot, face, c, r, 0f, h);
                    }
                }

                var above = ArenaLevelPlanes.At(ctx.Planes.Map2, ctx.Planes.Width, ctx.Planes.Depth, c, r);
                if (above == 0 && !(ctx.Kind == ArenaMapKind.Interior && !ctx.Textures.Ceiling.FogInterior))
                {
                    // Retail *TOP selects a stale texture page. Keep the cap, with the owner's black substitute.
                    ctx.Quad(UndefinedRoofRecord, Face.Top, c, r, h, h, cap: true);
                }

                return;
            }
            case ArenaVoxelKind.RaisedPlatform:
                EmitRaised(ctx, c, r, map1);
                return;
            case ArenaVoxelKind.TransparentWall:
            {
                ctx.Census.TransparentWalls++;
                EmitWallFaces(ctx, c, r, Keyed(ctx.Slot(TransparentWallTextureId(map1))), h);
                return;
            }
            case ArenaVoxelKind.Edge:
                EmitEdge(ctx, c, r, map1);
                return;
            case ArenaVoxelKind.Door:
                EmitDoor(ctx, c, r, map1);
                return;
            case ArenaVoxelKind.Diagonal:
                EmitDiagonal(ctx, c, r, map1);
                return;
            default:
                return;
        }
    }

    private static void EmitRaised(Context ctx, int c, int r, ushort map1)
    {
        ctx.Census.RaisedPlatforms++;
        var (yOffset, ySize) = RaisedPlatform(map1, ctx.Kind, ctx.Textures.Ceiling.BoxScales, ctx.Platforms);
        var top = yOffset + ySize;

        var sideId = RaisedPlatformSideSlot(map1, ctx.Textures);
        var capId = RaisedPlatformCapSlot(map1, ctx.Textures);
        if (sideId is null || capId is null)
        {
            ctx.Census.MissingPlatformTextures++;
        }

        var side = sideId ?? MissingTextureRecord;
        var cap = capId ?? MissingTextureRecord;
        var (vTop, vBottom) = RaisedPlatformSideRows(map1, ctx.Kind);

        foreach (var face in Context.SideFaces)
        {
            var (nc, nr) = Neighbour(c, r, face);
            var neighbour = ArenaLevelPlanes.At(ctx.Planes.Map1, ctx.Planes.Width, ctx.Planes.Depth, nc, nr);
            if (neighbour == map1 || Classify(neighbour) == ArenaVoxelKind.Wall)
            {
                // An identical platform beside it hides this side; so does a solid wall.
                continue;
            }

            ctx.Quad(Keyed(side), face, c, r, yOffset, top, vTop, vBottom);
        }

        ctx.Quad(cap, Face.Top, c, r, top, top, cap: true);
        if (yOffset > 0f)
        {
            // The game draws the underside with the *BOXCAP texture, two units above the bottom (0000:CBB4..CBC8).
            var under = yOffset + PlatformUndersideLift / ArenaUnitsPerVoxel;
            ctx.Quad(cap, Face.Bottom, c, r, under, under);
        }
    }

    /// <summary>A wall-like voxel's four outward faces, each skipped toward a solid wall (ACD.EXE 0000:CCC3..CCDD).</summary>
    private static void EmitWallFaces(Context ctx, int c, int r, int slot, float height)
    {
        foreach (var face in Context.SideFaces)
        {
            if (WallFaceShown(ctx.Planes, c, r, Compass(face)))
            {
                ctx.Quad(slot, face, c, r, 0f, height);
            }
        }
    }

    private static void EmitEdge(Context ctx, int c, int r, ushort map1)
    {
        ctx.Census.Edges++;
        var slot = Keyed(ctx.Slot(EdgeTextureId(map1)));
        var baseOffset = (map1 & 0x0E00) >> 9;
        var fullOffset = ctx.Kind == ArenaMapKind.Interior ? baseOffset * 8 : baseOffset * 32 - 8;
        var yOffset = fullOffset / ArenaUnitsPerVoxel;

        // Orientation (two bits above the texture index): 0 north, 4 west, 8 south, C east (EdgeFace, read from
        // ACD.EXE 0000:CD4C and its face table DGROUP:D74A).
        var face = Side(EdgeFace(map1));

        // ACD.EXE keys the plate's u origin on the dispatcher's row-pass face (0000:D27A, D2E6..D2F7): column 0 lies at
        // the N plate's west end (its inner side read from the plate's own row; from rows further south, the east end,
        // which this keeps: one view-dependent side), the W plate's south end, the S plate's west end outside and east
        // end inside, the E plate's north end. So three outward faces read mirrored and three inward ones read right.
        var (mirrorOutward, mirrorInward) = face switch
        {
            Face.North => (true, false),
            Face.West => (true, true),
            Face.South => (false, true),
            _ => (true, true)
        };
        ctx.Quad(slot, face, c, r, yOffset, yOffset + ctx.WallHeight, mirrorU: mirrorOutward,
            light: ArenaQuadLightKind.Plate);
        ctx.Quad(slot, face, c, r, yOffset, yOffset + ctx.WallHeight, inward: true, mirrorU: mirrorInward,
            light: ArenaQuadLightKind.Plate);
    }

    private static void EmitDoor(Context ctx, int c, int r, ushort map1)
    {
        ctx.Census.Doors++;

        // A closed door is the voxel's four outer faces, exactly a solid wall's (ACD.EXE 0000:CD60..CE32 goes to the
        // wall path 0000:CF20 with the dispatcher's faces; no plate, no orientation). Its opening animations are not
        // drawn: a static scene shows every door closed.
        EmitWallFaces(ctx, c, r, Keyed(ctx.Slot(DoorTextureId(map1))), ctx.WallHeight);
    }

    private static void EmitDiagonal(Context ctx, int c, int r, ushort map1)
    {
        ctx.Census.Diagonals++;
        var slot = ctx.Slot(DiagonalTextureId(map1));
        var h = ctx.WallHeight;

        // Bit 0x100 clear: from the (column-min, row-min) corner to the (column-max, row-max) one; set: the other two
        // (DiagonalCorners, measured on retail neighbor walls, see the type remarks).
        var (columnA, rowA, columnB, rowB) = DiagonalCorners(map1);
        ctx.DiagonalOrPlate(slot, c, r, columnA, rowA, columnB, rowB, 0f, h);
    }

    private static void EmitMap2(Context ctx, int c, int r)
    {
        var map2 = ArenaLevelPlanes.At(ctx.Planes.Map2, ctx.Planes.Width, ctx.Planes.Depth, c, r);
        if (map2 == 0 || !DrawsMap2(ctx.Kind))
        {
            return;
        }

        var textureIndex = Map2TextureId(map2);
        if (textureIndex < 0)
        {
            ctx.Census.Map2ZeroTexture++;
            return;
        }

        var slot = ctx.Slot(textureIndex);
        var storeys = Map2Height(map2);
        ctx.Census.UpperStoreys++;
        ctx.Census.MaxStoreys = Math.Max(ctx.Census.MaxStoreys, storeys);

        const float h = Map2StoreyHeight / ArenaUnitsPerVoxel;
        for (var k = 0; k < storeys; k++)
        {
            var y0 = h * (k + 1);
            var y1 = h * (k + 2);
            foreach (var face in Context.SideFaces)
            {
                var (nc, nr) = Neighbour(c, r, face);
                var neighbour = ArenaLevelPlanes.At(ctx.Planes.Map2, ctx.Planes.Width, ctx.Planes.Depth, nc, nr);
                var neighbourStoreys = Map2Span(neighbour, ctx.Kind) is null ? 0 : Map2Height(neighbour);
                if (neighbourStoreys <= k)
                {
                    ctx.Quad(slot, face, c, r, y0, y1);
                }
            }
        }

        ctx.Quad(UndefinedRoofRecord, Face.Top, c, r, h * (storeys + 1), h * (storeys + 1), cap: true);
    }

    /// <summary>The neighboring voxel across a side face, in index space (<see cref="NeighborOf" />).</summary>
    private static (int Column, int Row) Neighbour(int c, int r, Face face)
    {
        return face is Face.Top or Face.Bottom ? (c, r) : NeighborOf(c, r, Compass(face));
    }

    /// <summary>A side face's compass direction.</summary>
    private static ArenaCompassFace Compass(Face face)
    {
        return face switch
        {
            Face.North => ArenaCompassFace.North,
            Face.South => ArenaCompassFace.South,
            Face.East => ArenaCompassFace.East,
            _ => ArenaCompassFace.West
        };
    }

    /// <summary>The side face of a compass direction.</summary>
    private static Face Side(ArenaCompassFace face)
    {
        return face switch
        {
            ArenaCompassFace.North => Face.North,
            ArenaCompassFace.South => Face.South,
            ArenaCompassFace.East => Face.East,
            _ => Face.West
        };
    }

    /// <summary>Faces of a voxel box, named by compass direction in the glTF frame.</summary>
    private enum Face
    {
        North,
        South,
        East,
        West,
        Top,
        Bottom
    }

    /// <summary>Everything the per-voxel emitters share, plus the chunked mesh being built.</summary>
    private sealed class Context
    {
        public static readonly Face[] SideFaces = [Face.North, Face.South, Face.East, Face.West];

        private readonly Dictionary<int, ChunkList> _chunks = [];

        public Context(ArenaLevelPlanes planes, ArenaInfVoxelTextures textures, ArenaMapKind kind,
            ArenaRaisedPlatformTable platforms, ArenaChasmWaterLines waterLines)
        {
            Planes = planes;
            Textures = textures;
            Kind = kind;
            Platforms = platforms;
            WaterLines = waterLines;
            WallHeight = textures.Ceiling.Scale;
        }

        public ArenaChasmWaterLines WaterLines { get; }

        public ArenaLevelPlanes Planes { get; }

        public ArenaInfVoxelTextures Textures { get; }

        public ArenaMapKind Kind { get; }

        public ArenaRaisedPlatformTable Platforms { get; }

        public float WallHeight { get; }

        public ArenaSceneCensus Census { get; } = new();

        /// <summary>Resolves a texture id to a slot index, counting clamps.</summary>
        public int Slot(int textureId)
        {
            var slot = Textures.ResolveIndex(textureId, out var clamped);
            if (clamped)
            {
                Census.ClampedTextureIds++;
            }

            return slot;
        }

        /// <summary>
        ///     Emits one axis-aligned face of the voxel at (c, r). Side faces span
        ///     <paramref name="y0" />..<paramref name="y1" />; a top or bottom face sits at
        ///     <paramref name="y0" />. Texel v runs <paramref name="v0" />..<paramref name="v1" />
        ///     top to bottom on side faces. <paramref name="inward" /> flips the face to look into
        ///     the voxel instead of out of it; <paramref name="isCeiling" /> lists it as a face of the
        ///     interior ceiling (<see cref="ArenaSceneAssembly.CeilingQuads" />).
        /// </summary>
        /// <summary>
        ///     Emits one face of the voxel at (c, r): a side face from <paramref name="y0" /> to <paramref name="y1" /> with
        ///     image column 0 at its left edge seen from outside and rows <paramref name="v0" /> (top) to
        ///     <paramref name="v1" /> (bottom), or a horizontal face at <paramref name="y0" /> laid as ACD.EXE lays it
        ///     (docs/formats/arena-texture-directions-20261009.md): a floor, a ceiling and an underside with image rows
        ///     running west and columns south from the north-east corner, a <paramref name="cap" /> (a platform top, a block's
        ///     or MAP2 cap) with rows west and columns north from the south-east corner. <paramref name="light" /> names the
        ///     light function when the face's own shape does not (<see cref="ArenaQuadLight" />): by default a cap is
        ///     <see cref="ArenaQuadLightKind.Cap" />, another horizontal face <see cref="ArenaQuadLightKind.Floor" />, an
        ///     inward side face <see cref="ArenaQuadLightKind.Plate" /> and an outward one
        ///     <see cref="ArenaQuadLightKind.Wall" />, a wall-like kind with its side's code and plane.
        /// </summary>
        public void Quad(int slot, Face face, int c, int r, float y0, float y1, float v0 = 0f, float v1 = TextureSize,
            bool inward = false, bool isCeiling = false, bool cap = false, bool mirrorU = false,
            ArenaQuadLightKind? light = null)
        {
            var x0 = Planes.Width - 1 - c;
            var x1 = Planes.Width - c;
            var z0 = (float)r;
            var z1 = r + 1f;
            const float t = TextureSize;

            // Vertices in the glTF Y-up frame, counter-clockwise seen from OUTSIDE, bottom edge
            // first and running to the viewer's right, so u reads left to right.
            Vector3 a, b, cc, dd, n;
            Vector2 ua, ub, uc, ud;
            switch (face)
            {
                case Face.East:
                    (a, b, cc, dd) = (new Vector3(x1, y0, z1), new Vector3(x1, y0, z0), new Vector3(x1, y1, z0), new Vector3(x1, y1, z1));
                    n = Vector3.UnitX;
                    (ua, ub, uc, ud) = (new Vector2(0, v1), new Vector2(t, v1), new Vector2(t, v0), new Vector2(0, v0));
                    break;
                case Face.West:
                    (a, b, cc, dd) = (new Vector3(x0, y0, z0), new Vector3(x0, y0, z1), new Vector3(x0, y1, z1), new Vector3(x0, y1, z0));
                    n = -Vector3.UnitX;
                    (ua, ub, uc, ud) = (new Vector2(0, v1), new Vector2(t, v1), new Vector2(t, v0), new Vector2(0, v0));
                    break;
                case Face.South:
                    (a, b, cc, dd) = (new Vector3(x0, y0, z1), new Vector3(x1, y0, z1), new Vector3(x1, y1, z1), new Vector3(x0, y1, z1));
                    n = Vector3.UnitZ;
                    (ua, ub, uc, ud) = (new Vector2(0, v1), new Vector2(t, v1), new Vector2(t, v0), new Vector2(0, v0));
                    break;
                case Face.North:
                    (a, b, cc, dd) = (new Vector3(x1, y0, z0), new Vector3(x0, y0, z0), new Vector3(x0, y1, z0), new Vector3(x1, y1, z0));
                    n = -Vector3.UnitZ;
                    (ua, ub, uc, ud) = (new Vector2(0, v1), new Vector2(t, v1), new Vector2(t, v0), new Vector2(0, v0));
                    break;
                case Face.Top:
                    // Corners SW, SE, NE, NW.
                    (a, b, cc, dd) = (new Vector3(x0, y0, z1), new Vector3(x1, y0, z1), new Vector3(x1, y0, z0), new Vector3(x0, y0, z0));
                    n = Vector3.UnitY;
                    (ua, ub, uc, ud) = cap
                        ? (new Vector2(0, t), new Vector2(0, 0), new Vector2(t, 0), new Vector2(t, t))
                        : (new Vector2(t, t), new Vector2(t, 0), new Vector2(0, 0), new Vector2(0, t));
                    break;
                default:
                    // Corners NW, NE, SE, SW.
                    (a, b, cc, dd) = (new Vector3(x0, y0, z0), new Vector3(x1, y0, z0), new Vector3(x1, y0, z1), new Vector3(x0, y0, z1));
                    n = -Vector3.UnitY;
                    (ua, ub, uc, ud) = (new Vector2(0, t), new Vector2(0, 0), new Vector2(t, 0), new Vector2(t, t));
                    break;
            }

            if (mirrorU)
            {
                (ua, ub, uc, ud) = (new Vector2(t - ua.X, ua.Y), new Vector2(t - ub.X, ub.Y), new Vector2(t - uc.X, uc.Y),
                    new Vector2(t - ud.X, ud.Y));
            }

            if (inward)
            {
                // Reverse the winding and the normal; keep u running the same way on the texture.
                (a, b, cc, dd) = (b, a, dd, cc);
                (ua, ub, uc, ud) = (ub, ua, ud, uc);
                n = -n;
            }

            Emit(slot, QuadLightOf(face, c, r, inward, cap, light), a, b, cc, dd, n, ua, ub, uc, ud, isCeiling);
        }

        /// <summary>
        ///     The light of a face of the voxel at (c, r) (see <see cref="Quad" />): a wall-like side face carries the game's
        ///     face code (north 0, west 1, south 2, east 3) and its plane in native units (x west from the east edge, z south
        ///     from the north edge, 128 a voxel).
        /// </summary>
        private static ArenaQuadLight QuadLightOf(Face face, int c, int r, bool inward, bool cap,
            ArenaQuadLightKind? light)
        {
            const int units = (int)ArenaUnitsPerVoxel;
            var horizontal = face is Face.Top or Face.Bottom;
            ArenaQuadLightKind standard;
            if (cap)
            {
                standard = ArenaQuadLightKind.Cap;
            }
            else if (horizontal)
            {
                standard = ArenaQuadLightKind.Floor;
            }
            else
            {
                standard = inward ? ArenaQuadLightKind.Plate : ArenaQuadLightKind.Wall;
            }

            var kind = light ?? standard;
            if (horizontal || kind is not (ArenaQuadLightKind.Wall or ArenaQuadLightKind.PitWall))
            {
                return ArenaQuadLight.Of(kind);
            }

            return face switch
            {
                Face.North => new ArenaQuadLight(kind, 0, units * r),
                Face.West => new ArenaQuadLight(kind, 1, units * (c + 1)),
                Face.South => new ArenaQuadLight(kind, 2, units * (r + 1)),
                _ => new ArenaQuadLight(kind, 3, units * c)
            };
        }

        /// <summary>
        ///     Emits a chasm surface at height <paramref name="y" /> over the voxel at (c, r), facing up, its texture mapped in
        ///     world space at one texel per native unit (u along +X, east; v along +Z, south) from the document origin, so
        ///     neighbouring cells continue one pattern (<see cref="ArenaChasmSurfaces" />).
        /// </summary>
        public void SurfaceQuad(int record, int c, int r, float y)
        {
            var x0 = Planes.Width - 1 - c;
            var x1 = Planes.Width - c;
            var z0 = (float)r;
            var z1 = r + 1f;
            const float units = ArenaUnitsPerVoxel;
            Emit(record, ArenaQuadLight.Of(ArenaQuadLightKind.Surface), new Vector3(x0, y, z1), new Vector3(x1, y, z1),
                new Vector3(x1, y, z0), new Vector3(x0, y, z0),
                Vector3.UnitY, new Vector2(x0 * units, z1 * units), new Vector2(x1 * units, z1 * units),
                new Vector2(x1 * units, z0 * units), new Vector2(x0 * units, z0 * units));
        }

        /// <summary>
        ///     Emits a vertical, double-sided plate inside the voxel at (c, r) from fractional
        ///     index-space point (<paramref name="ca" />, <paramref name="ra" />) to
        ///     (<paramref name="cb" />, <paramref name="rb" />), spanning y0..y1: a diagonal wall, image column 0
        ///     at its first point from both sides, as ACD.EXE draws it.
        /// </summary>
        public void DiagonalOrPlate(int slot, int c, int r, float ca, float ra, float cb, float rb, float y0, float y1)
        {
            // Index-space column fraction f maps to x = Width - c - f (columns run westward).
            var xa = Planes.Width - c - ca;
            var xb = Planes.Width - c - cb;
            var za = r + ra;
            var zb = r + rb;

            var p0 = new Vector3(xa, y0, za);
            var p1 = new Vector3(xb, y0, zb);
            var p2 = new Vector3(xb, y1, zb);
            var p3 = new Vector3(xa, y1, za);
            var along = Vector3.Normalize(p1 - p0);
            var normal = Vector3.Normalize(Vector3.Cross(along, Vector3.UnitY));
            const float t = TextureSize;

            var plate = ArenaQuadLight.Of(ArenaQuadLightKind.Plate);
            Emit(slot, plate, p0, p1, p2, p3, normal, new Vector2(0, t), new Vector2(t, t), new Vector2(t, 0),
                new Vector2(0, 0));
            Emit(slot, plate, p1, p0, p3, p2, -normal, new Vector2(t, t), new Vector2(0, t), new Vector2(0, 0),
                new Vector2(t, 0));
        }

        /// <summary>
        ///     Appends a quad given in the build frame (Y up), counter-clockwise seen from the side
        ///     it fronts. Stored in XnGine Y-down space by negating Y with the vertex order kept, so
        ///     a stored face runs clockwise about its stored normal: the reflection reverses the
        ///     right-hand normal and nothing here reverses it back. <see cref="XnGineGlbFrame.ArenaYFlip" />
        ///     negates Y again and keeps the order, which restores the face exactly as it was built,
        ///     in the GLB exporter and the viewer adapter alike. ⛔ Until 2026-10-07 the exporter
        ///     also exchanged each triangle's second and third corner, an extra reversal that fronted
        ///     every exported face away from its normal, and the viewer adapter read these faces
        ///     through the XnGine rotation, which mirrored the level and kept the reflected order.
        ///     <paramref name="isCeiling" /> lists the quad as an interior ceiling face; <paramref name="light" /> is how it is
        ///     lit (<see cref="ArenaSceneAssembly.QuadLights" />).
        /// </summary>
        private void Emit(int slot, ArenaQuadLight light, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n,
            Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud, bool isCeiling = false)
        {
            if (!_chunks.TryGetValue(slot, out var chunks))
            {
                chunks = new ChunkList();
                _chunks[slot] = chunks;
            }

            var flipped = new Vector3(n.X, -n.Y, n.Z);
            chunks.Add(
                new XnGineVertex(new Vector3(a.X, -a.Y, a.Z), flipped, ua),
                new XnGineVertex(new Vector3(b.X, -b.Y, b.Z), flipped, ub),
                new XnGineVertex(new Vector3(c.X, -c.Y, c.Z), flipped, uc),
                new XnGineVertex(new Vector3(d.X, -d.Y, d.Z), flipped, ud), isCeiling, light);
            Census.Quads++;
        }

        /// <summary>
        ///     The mesh, one sub-mesh per slot chunk in slot order, and <paramref name="ceilingQuads" />: for each sub-mesh, in
        ///     that order, the ordinals of its interior ceiling quads (<see cref="ArenaSceneAssembly.CeilingQuads" />), and
        ///     <paramref name="quadLights" />: for each sub-mesh, every quad's light (<see cref="ArenaSceneAssembly.QuadLights" />).
        /// </summary>
        public XnGineTriangleMesh Build(int width, int depth, out IReadOnlyList<IReadOnlyList<int>> ceilingQuads,
            out IReadOnlyList<IReadOnlyList<ArenaQuadLight>> quadLights)
        {
            var subMeshes = new List<XnGineSubMesh>();
            var ceilings = new List<IReadOnlyList<int>>();
            var lights = new List<IReadOnlyList<ArenaQuadLight>>();
            foreach (var (slot, chunks) in _chunks.OrderBy(kv => kv.Key))
            {
                var record = slot == MissingTextureRecord ? MissingTextureRecord : slot;
                foreach (var (subMesh, quads, quadLight) in chunks.Finish(record))
                {
                    subMeshes.Add(subMesh);
                    ceilings.Add(quads);
                    lights.Add(quadLight);
                }
            }

            ceilingQuads = ceilings;
            quadLights = lights;
            var size = new Vector3(width, WallHeight * 5, depth);
            return new XnGineTriangleMesh(0, MathF.Sqrt(width * width + depth * depth) / 2f, size, subMeshes);
        }
    }

    /// <summary>
    ///     Quads of one texture slot, rolled over into a new sub-mesh at the 16-bit index limit, each chunk with the ordinals
    ///     of its interior ceiling quads and every quad's light.
    /// </summary>
    private sealed class ChunkList
    {
        private readonly List<(List<XnGineVertex> Vertices, List<int> Indices, List<int> CeilingQuads,
            List<ArenaQuadLight> Lights)> _closed = [];
        private List<int> _ceilingQuads = [];
        private List<ArenaQuadLight> _lights = [];
        private List<XnGineVertex> _vertices = new(4096);
        private List<int> _indices = new(6144);

        public void Add(XnGineVertex a, XnGineVertex b, XnGineVertex c, XnGineVertex d, bool isCeiling,
            ArenaQuadLight light)
        {
            if (_vertices.Count + 4 > MaxVerticesPerSubMesh)
            {
                _closed.Add((_vertices, _indices, _ceilingQuads, _lights));
                _vertices = new List<XnGineVertex>(4096);
                _indices = new List<int>(6144);
                _ceilingQuads = [];
                _lights = [];
            }

            var baseIndex = _vertices.Count;
            if (isCeiling)
            {
                _ceilingQuads.Add(baseIndex / 4);
            }

            _lights.Add(light);
            _vertices.Add(a);
            _vertices.Add(b);
            _vertices.Add(c);
            _vertices.Add(d);
            _indices.Add(baseIndex);
            _indices.Add(baseIndex + 1);
            _indices.Add(baseIndex + 2);
            _indices.Add(baseIndex);
            _indices.Add(baseIndex + 2);
            _indices.Add(baseIndex + 3);
        }

        public IEnumerable<(XnGineSubMesh SubMesh, IReadOnlyList<int> CeilingQuads, IReadOnlyList<ArenaQuadLight> Lights)>
            Finish(int record)
        {
            foreach (var (vertices, indices, ceilingQuads, lights) in _closed)
            {
                yield return (new XnGineSubMesh(TextureArchive, record, vertices, indices), ceilingQuads, lights);
            }

            if (_vertices.Count > 0)
            {
                yield return (new XnGineSubMesh(TextureArchive, record, _vertices, _indices), _ceilingQuads, _lights);
            }
        }
    }
}
