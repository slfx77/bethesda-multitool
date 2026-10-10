namespace BethesdaMultitool.Core.Formats.Arena;

/// <summary>Which plane declares a flat (<see cref="ArenaFlatRules" />).</summary>
internal enum ArenaFlatSource
{
    /// <summary>A MAP1 word of type nibble 8: the @FLATS entry its low byte indexes.</summary>
    Map1,

    /// <summary>A FLOR word whose low byte n is not 0: a flat standing on the MAP1 voxel of the same cell.</summary>
    Floor
}

/// <summary>What the game makes of one flat declaration at level load (<see cref="ArenaFlatRules" />).</summary>
internal enum ArenaFlatRole
{
    /// <summary>Drawn as a flat: a camera-plane sprite.</summary>
    Flat,

    /// <summary>
    ///     A MAP1 flat whose low byte is one of ITEM[32..81]: the level loader sets bit 0x0200 on it (25CA:0200) and it
    ///     becomes an entity (a creature), never drawn as a flat.
    /// </summary>
    Entity,

    /// <summary>A MAP1 type-8 word that already carries bit 0x0200: sent to the entity hook (0000:CF96), never a flat.</summary>
    EntityHook,

    /// <summary>A FLOR flat whose low byte n itself is one of ITEM[32..95]: zeroed at level change (0000:47D7), never drawn.</summary>
    FloorDeleted
}

/// <summary>One flat declaration of a level as the game reads it (<see cref="ArenaFlatRules.Declarations" />).</summary>
/// <param name="Source">The plane that declares it.</param>
/// <param name="Column">The voxel column (0 is the east edge).</param>
/// <param name="Row">The voxel row (0 is the north edge).</param>
/// <param name="Word">The declaring word as stored: the MAP1 word, or the FLOR word.</param>
/// <param name="Map1Word">The cell's MAP1 word (for a FLOR flat, the voxel it stands on).</param>
/// <param name="FlatIndex">
///     The @FLATS index the game draws (for a deleted FLOR flat, the one it would have drawn; for a swapped lamp, flat 30).
/// </param>
/// <param name="Role">What the game makes of it.</param>
/// <param name="OnBlock">For a FLOR flat: it stands on a MAP1 block (a word of 0x0001 to 0x7FFF), which takes index n - 1.</param>
/// <param name="BaseHeight">The height in native units the flat stands on: 0, or a FLOR flat's block top.</param>
/// <param name="LampSwapped">Whether the city day state drew a night lamp word 0x801D as 0x801E.</param>
internal readonly record struct ArenaFlatDeclaration(
    ArenaFlatSource Source,
    int Column,
    int Row,
    ushort Word,
    ushort Map1Word,
    int FlatIndex,
    ArenaFlatRole Role,
    bool OnBlock,
    int BaseHeight,
    bool LampSwapped);

/// <summary>
///     How ACD.EXE declares, places, sizes and shades Arena's flats (billboard sprites), read from the executable and
///     emulated by an investigator and an independent verifier on 2026-10-09 (TestOutput/arena-flats-re-20261009/REPORT.md
///     and TestOutput/arena-flats-re-20261009-verify/REPORT.md; where they disagree the verifier is right). Addresses are
///     image-relative v1.07 <c>SSSS:OOOO</c>; v1.06 and v1.04 carry every routine instruction-identical (verifier C8),
///     except the FLOR item deletion 0000:47D7, which v1.04 lacks.
/// </summary>
/// <remarks>
///     <para>
///         Declarations (<see cref="Declarations" />; verifier C1, every MAP1 word 0..0xFFFF emulated, 0 mismatches): a MAP1
///         word with <c>(word &gt;&gt; 12) == 8</c> is a flat whose index is its low byte, unless bit 0x0200 is set, which sends
///         it to the entity hook instead (0000:CF96). At level load 25CA:0200 sets bit 0x0200 on every type-8 word whose low
///         byte is one of ITEM[32..81] (a <c>repne scasb</c> over 50 bytes, unset 0xFF entries included; verifier C5 part d,
///         655,360/655,360): those become entities. A FLOR word whose low byte n is not 0 declares a flat on the MAP1 voxel of
///         its cell (0000:CAA5): on a block (MAP1 0x0001..0x7FFF) it is flat n - 1 standing on the block's top, otherwise
///         flat n at the floor (12,120/12,120). At level change 0000:47D7 zeroes every FLOR low byte n that is itself one of
///         ITEM[32..95] (a <c>repne scasb</c> over 64 bytes; 491,520/491,520): those are never drawn. MAP2 never reaches the
///         flat branch.
///     </para>
///     <para>
///         The ITEM table is the .INF's (<see cref="ArenaFlatItems" />). The city day state (<see cref="SwapsLampsByDay" />)
///         draws every MAP1 word 0x801D as 0x801E. The snow deletion the investigator described (1194:05A9) is NOT a rule
///         here: the verifier showed it reads its weather byte and ITEM entries through DS = the MAP1 plane, so it tests
///         unrelated memory (C5).
///     </para>
/// </remarks>
internal static class ArenaFlatRules
{
    /// <summary>The first ITEM id the level loader converts to an entity (25CA:0200 searches DGROUP:C954 = C934 + 32).</summary>
    public const int EntityItemFirst = 32;

    /// <summary>The last ITEM id the level loader converts to an entity (50 entries).</summary>
    public const int EntityItemLast = 81;

    /// <summary>The first ITEM id the FLOR item deletion compares with (0000:47D7 searches DGROUP:C954).</summary>
    public const int FloorDeletionItemFirst = 32;

    /// <summary>The last ITEM id the FLOR item deletion compares with (64 entries).</summary>
    public const int FloorDeletionItemLast = 95;

    /// <summary>The MAP1 word of a city lamp at night: flat 29 (0x1D), high byte 0x80.</summary>
    public const ushort NightLampWord = 0x801D;

    /// <summary>The MAP1 word of a city lamp by day: flat 30 (0x1E).</summary>
    public const ushort DayLampWord = 0x801E;

    /// <summary>The light radius each lamp adds at night (2294:02B4).</summary>
    public const int NightLampLightRadius = 0x380;

    /// <summary>A *CEILING at or below this height is read as <see cref="DefaultCeilingHeight" /> (0000:EF7A..EFA5).</summary>
    public const int CeilingFloorThreshold = 32;

    /// <summary>The ceiling height (DGROUP:D80C) the game uses without a usable *CEILING.</summary>
    public const int DefaultCeilingHeight = 100;

    /// <summary>Native units per voxel.</summary>
    public const int VoxelUnits = 128;

    /// <summary>F bit 0: the flat blocks movement (0000:FC05).</summary>
    public const int ColliderFlag = 0x01;

    /// <summary>F bit 1: a puddle, followed by the screen-space reflection 0000:E37F.</summary>
    public const int PuddleFlag = 0x02;

    /// <summary>F bit 2: four times the size (the depth shifted right by 2, 0000:C140).</summary>
    public const int QuadrupleFlag = 0x04;

    /// <summary>F bit 3: drawn unshaded, the raw palette colors (0000:C12D).</summary>
    public const int UnshadedFlag = 0x08;

    /// <summary>F bit 4: the alternative blitter 0000:953E (no retail flat).</summary>
    public const int TranslucentFlag = 0x10;

    /// <summary>F bit 5: the *CEILING height is added to the anchor (0000:D1BF; no retail flat).</summary>
    public const int CeilingFlag = 0x20;

    /// <summary>F bit 6: twice the size on the static .IMG path only (0000:C14C); the .DFA path never reads it.</summary>
    public const int DoubleFlag = 0x40;

    /// <summary>The declaration rule the scene states.</summary>
    public const string DeclarationRule =
        "MAP1 (word >> 12) == 8 without bit 0x0200: flat = low byte (0000:CD27 -> 0000:CF96 -> 0000:CFBA; bit 0x0200 goes " +
        "to the entity hook DGROUP:CD56); at level load 25CA:0200 sets bit 0x0200 on every type-8 word whose low byte is " +
        "one of ITEM[32..81] (entities, never flats; unset 0xFF entries compare too); FLOR low byte n != 0: on a MAP1 " +
        "block (0x0001..0x7FFF) flat n - 1 on the block's top, else flat n at the floor (0000:CAA5 -> 0000:D057..D089); at " +
        "level change 0000:47D7 zeroes every FLOR low byte n that is itself one of ITEM[32..95] (v1.06 and v1.07; absent " +
        "in v1.04); MAP2 never reaches the flat branch (0000:CC6E); verifier C1 (every MAP1 word, 0 mismatches; FLOR " +
        "12,120/12,120) and C5 (655,360/655,360 entity words; 491,520/491,520 FLOR words)";

    /// <summary>The placement rule the scene states.</summary>
    public const string PlacementRule =
        "the flat's anchor is (column x 128 + 64, -base + Y - (F bit 5 ? *CEILING : 0), row x 128 + 64) in A.EXE's own " +
        "units (x west, y down, z south; 0000:D18E..D216, Y sign-extended, no random term), mapped to the document by " +
        "(128 W - x, -y, z): the voxel's centre, base 0 for a MAP1 flat and a FLOR flat off a block, the block's top for " +
        "a FLOR flat on one (the *CEILING height on a solid wall, the raised-platform tables' height plus thickness " +
        "otherwise, 0000:FCB9); the image's header x/y fields are never read for a flat; verifier C3 4,000/4,000 " +
        "(voxel corner 0/4,000, Y zero-extended 0/2,034, Y up 0/3,978)";

    /// <summary>The size and anchor rule the scene states.</summary>
    public const string SizeRule =
        "a w x h image is w x s by h x s native units (one texel per unit, 128 per voxel), s = 4 with F bit 2, times 2 " +
        "with F bit 6 on a static .IMG only (the .DFA path 0000:C2CE never reads DGROUP:D438); w and h are header +4/+6 " +
        "of an .IMG and +6/+8 of a .DFA; the rectangle is (sx - W/2, sy - H, W, H): horizontally centred, its BOTTOM " +
        "edge on the anchor (0000:C746, 0000:C2CE, projection 0000:E032); verifier C4 3,715/3,715 (vertically centred " +
        "0/3,715, top-anchored 0/3,715, x2 on .DFA 0/561, x2 ignored on .IMG 0/585, no x4 0/1,125)";

    /// <summary>The facing rule the scene states.</summary>
    public const string FacingRule =
        "a camera-plane billboard, upright: the rectangle is screen-aligned and its width uses the anchor's depth along " +
        "the view axis, so every flat is parallel to the image plane, never turned toward the eye; texel column 0 on the " +
        "left, row 0 at the top, never mirrored (the blitter mirrors only with record flag [D7ED] bit 1, always 0 for a " +
        "flat); verifier C6: camera plane 2,963/2,963, eye-facing quad 0/2,258, w x 160 / distance 0/2,263";

    /// <summary>The transparency and sampling rule the scene states.</summary>
    public const string TransparencyRule =
        "palette index 0 is the only transparent value, tested on the raw texel before shading (the blitter 0000:78A8 " +
        "compiles `or al, al / je` per texel for every flat); nearest sampling, u = (u0 + i x su) >> 8 with su = " +
        "(w << 8) / W truncated (0000:7A2B), never past the last texel; verifier C6 357/357 trials, 210,761 pixels " +
        "(index 255 transparent 0/345, transparent after shading 0/300, centre sampling 0/351)";

    /// <summary>The animation rule the scene states for a .DFA flat.</summary>
    public const string AnimationRule =
        "frame = (CCBC mod 256) mod n: one global counter DGROUP:CCBC (a word, incremented once per rendered frame at " +
        "0000:A446, reset at 2294:0010) whose LOW byte is divided by the frame count (0000:D1F5 `mov al, [0xccbc]; div " +
        "bl`), n = the .DFA's first byte (0000:BF76); no per-flat phase; verifier C5 part a 46,482/46,482 (the word " +
        "model CCBC mod n 0/34,084); rendering is capped at one frame per timer tick (0000:A428..A446), the rate is not " +
        "measured; the document draws frame 0 (bmt.xngine.frame0)";

    /// <summary>The variant rule the scene states.</summary>
    public const string VariantRule =
        "an exterior's flats resolve through the same climate and weather .INF as its voxel faces (the generated " +
        "city's or wilderness window's, or the TCN.INF / TWN.INF presentation default of a lone city block or " +
        "wilderness chunk); the city and wilderness lists are index-parallel (11 city .INF files of 57 flats and 8 " +
        "wilderness .INF files of 50, identical ITEM tables; verifier C5), so one MAP1 index draws whichever variant the " +
        "loaded .INF names; the snow deletion 1194:05A9 is not applied: it reads its weather byte and ITEM entries " +
        "through DS = the MAP1 plane (verifier C5)";

    /// <summary>The day and night rule the scene states.</summary>
    public const string LampRule =
        "default state: day (CCFE 0x110..0x2F0) in clear weather; in a city exterior (an exterior that is not the " +
        "wilderness) 0000:033D draws every MAP1 word 0x801D (flat 29, the night lamp) as 0x801E (flat 30) and empties " +
        "the static light list; at night and in the twilight bands 2294:02B4 swaps 0x801E back to 0x801D and adds a " +
        "light of radius 0x380 at each lamp's voxel centre; verifier C5 parts b and c (481 day values contiguous; 10/10)";

    /// <summary>The shading rule the scene states.</summary>
    public const string ShadingRule =
        "unshaded (an unlit material, exact): F bit 3, and every flat of an exterior by day in clear weather (0000:0419 " +
        "sets C398 bit 0x8000 when DGROUP:0F81 = 0; verifier C7 part d 60/60, C5 part b 481/481); every other flat is " +
        "drawn in game through ONE light level (0000:B6EB: the minimum over the light list of 0 within r / 2, else 1 + " +
        "(d - r / 2) / max(1, (r / 2) / 13), d = max + min / 4, capped by C8E7 / C8E9 / C8EB, level 13 with no light in " +
        "reach; static lights S << 8 from 0000:081A, rebuilt only on a block change; verifier C7), which the document " +
        "does not model: such a flat takes the lit material the voxel faces take";

    /// <summary>The view-dependent behavior a static scene does not reproduce.</summary>
    public const string ViewDependentRule =
        "a flat whose Y byte is > 0 is drawn only while the eye is below floor level (C398 bit 0x20, 0000:A36F..A37B and " +
        "0000:CFBF..D014; verifier C1 note 1, 512/512); F bit 1 (a puddle) is followed by a screen-space reflection that " +
        "replaces screen pixels of index 0x1E, then 0x67, inside the flat's rectangle (0000:E37F; verifier C6 note 1, " +
        "14,860/14,860 pixels); a static scene draws both at their positions with their own texels";

    /// <summary>
    ///     Whether a level is an exterior to the day and night schedule (0000:0390 runs only with C398 bit 4): a city or
    ///     the wilderness, or a map level carrying a MAP2 chunk (the MIF loader sets bit 4 on one, 0000:E930).
    /// </summary>
    /// <param name="kind">The level's world kind.</param>
    /// <param name="map2Chunk">Whether the level carries a MAP2 chunk.</param>
    /// <returns>True for an exterior.</returns>
    public static bool IsExterior(ArenaMapKind kind, bool map2Chunk)
    {
        return kind != ArenaMapKind.Interior || map2Chunk;
    }

    /// <summary>Whether the day state draws the night lamp 0x801D as 0x801E: an exterior that is not the wilderness.</summary>
    /// <param name="kind">The level's world kind.</param>
    /// <param name="map2Chunk">Whether the level carries a MAP2 chunk.</param>
    /// <returns>True when the swap applies.</returns>
    public static bool SwapsLampsByDay(ArenaMapKind kind, bool map2Chunk)
    {
        return IsExterior(kind, map2Chunk) && kind != ArenaMapKind.Wilderness;
    }

    /// <summary>The ceiling height DGROUP:D80C: the declared *CEILING, or 100 when it is 32 or less.</summary>
    /// <param name="declared">The .INF's *CEILING height (100 when it declares none).</param>
    /// <returns>The height in native units.</returns>
    public static int CeilingHeight(int declared)
    {
        return declared <= CeilingFloorThreshold ? DefaultCeilingHeight : declared;
    }

    /// <summary>The F byte of a flat: the low byte of its <c>F:</c> modifier (the game stores one byte).</summary>
    /// <param name="flat">The @FLATS entry, or null.</param>
    /// <returns>0..255.</returns>
    public static int Flags(ArenaInfFlat? flat)
    {
        return (flat?.Properties ?? 0) & 0xFF;
    }

    /// <summary>The Y offset of a flat: its <c>Y:</c> modifier stored as one byte and sign-extended (0000:D18E movsx).</summary>
    /// <param name="flat">The @FLATS entry, or null.</param>
    /// <returns>-128..127, positive downward (A.EXE's y axis).</returns>
    public static int YOffset(ArenaInfFlat? flat)
    {
        return (sbyte)(byte)((flat?.YOffset ?? 0) & 0xFF);
    }

    /// <summary>The S byte of a flat: the low byte of its light modifier (a light of radius S &lt;&lt; 8 when not 0).</summary>
    /// <param name="flat">The @FLATS entry, or null.</param>
    /// <returns>0..255.</returns>
    public static int LightByte(ArenaInfFlat? flat)
    {
        return (flat?.LightIntensity ?? 0) & 0xFF;
    }

    /// <summary>The size factor: 4 with F bit 2, times 2 with F bit 6 on a static .IMG only.</summary>
    /// <param name="flags">The F byte.</param>
    /// <param name="animated">True for a .DFA, whose path never reads F bit 6.</param>
    /// <returns>1, 2, 4 or 8.</returns>
    public static int Scale(int flags, bool animated)
    {
        var scale = (flags & QuadrupleFlag) != 0 ? 4 : 1;
        return (flags & DoubleFlag) != 0 && !animated ? scale * 2 : scale;
    }

    /// <summary>
    ///     The flat's anchor in A.EXE's own units (x west, y down, z south), the point the bottom edge's centre stands
    ///     on: (column x 128 + 64, -base + Y - (F bit 5 ? *CEILING : 0), row x 128 + 64) (0000:D18E..D216).
    /// </summary>
    /// <param name="column">The voxel column.</param>
    /// <param name="row">The voxel row.</param>
    /// <param name="baseHeight">The height the flat stands on (<see cref="ArenaFlatDeclaration.BaseHeight" />).</param>
    /// <param name="yOffset">The sign-extended Y byte (<see cref="YOffset" />).</param>
    /// <param name="flags">The F byte.</param>
    /// <param name="ceilingHeight">DGROUP:D80C (<see cref="CeilingHeight" />).</param>
    /// <returns>The native point.</returns>
    public static (int X, int Y, int Z) NativeAnchor(int column, int row, int baseHeight, int yOffset, int flags,
        int ceilingHeight)
    {
        var y = -baseHeight + yOffset - ((flags & CeilingFlag) != 0 ? ceilingHeight : 0);
        return (column * VoxelUnits + VoxelUnits / 2, y, row * VoxelUnits + VoxelUnits / 2);
    }

    /// <summary>Whether a flat is drawn unshaded: F bit 3, or any flat of an exterior in the default day, clear state.</summary>
    /// <param name="flags">The F byte.</param>
    /// <param name="exterior">Whether the level is an exterior (<see cref="IsExterior" />).</param>
    /// <returns>True for raw palette colors.</returns>
    public static bool IsUnshaded(int flags, bool exterior)
    {
        return (flags & UnshadedFlag) != 0 || exterior;
    }

    /// <summary>The frame a .DFA flat shows for a counter value: (counter mod 256) mod frames (0000:D1F5).</summary>
    /// <param name="counter">DGROUP:CCBC, the rendered-frame counter (a word).</param>
    /// <param name="frames">The frame count (the .DFA's first byte), at least 1.</param>
    /// <returns>The frame index.</returns>
    public static int AnimationFrame(int counter, int frames)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(frames, 1);
        return (counter & 0xFF) % frames;
    }

    /// <summary>
    ///     The top of the MAP1 block a FLOR flat stands on, in native units (0000:FCB9): the *CEILING height on a solid
    ///     wall (low byte equal to high byte), the raised-platform tables' height plus thickness otherwise, the cap the
    ///     voxel mesher draws (<see cref="ArenaSceneAssembler.RaisedPlatform" />).
    /// </summary>
    /// <param name="map1">A MAP1 word of 0x0001..0x7FFF.</param>
    /// <param name="kind">The level's world kind (the platform table row).</param>
    /// <param name="textures">The level's voxel-texture index (the ceiling and its box scales).</param>
    /// <param name="platforms">The raised-platform tables.</param>
    /// <returns>The block's top.</returns>
    public static int BlockTop(ushort map1, ArenaMapKind kind, ArenaInfVoxelTextures textures,
        ArenaRaisedPlatformTable platforms)
    {
        ArgumentNullException.ThrowIfNull(textures);
        ArgumentNullException.ThrowIfNull(platforms);
        var low = map1 & 0xFF;
        var high = map1 >> 8;
        if (low == high)
        {
            return CeilingHeight(textures.Ceiling.Height);
        }

        return platforms.Height(kind, high & 0x07, textures.Ceiling.BoxScales) +
               platforms.Thickness(kind, (high >> 3) & 0x0F, textures.Ceiling.BoxScales);
    }

    /// <summary>
    ///     Every flat declaration of a level in plane order (row by row from the north edge, each row from column 0, the
    ///     MAP1 declaration of a cell before its FLOR one), each with the role the game gives it (see the type remarks).
    /// </summary>
    /// <param name="planes">The level's planes.</param>
    /// <param name="items">The level's ITEM table.</param>
    /// <param name="kind">The level's world kind.</param>
    /// <param name="map2Chunk">Whether the level carries a MAP2 chunk (an exterior to the day and night schedule).</param>
    /// <param name="textures">The level's voxel-texture index (the ceiling and box scale a FLOR flat's block uses).</param>
    /// <param name="platforms">The raised-platform tables; the retail executable's when null.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    /// <returns>The declarations.</returns>
    public static List<ArenaFlatDeclaration> Declarations(ArenaLevelPlanes planes, ArenaFlatItems items,
        ArenaMapKind kind, bool map2Chunk, ArenaInfVoxelTextures textures, ArenaRaisedPlatformTable? platforms = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(planes);
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(textures);
        var tables = platforms ?? ArenaRaisedPlatformTable.Retail;
        var swap = SwapsLampsByDay(kind, map2Chunk);
        var declarations = new List<ArenaFlatDeclaration>();
        for (var row = 0; row < planes.Depth; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var column = 0; column < planes.Width; column++)
            {
                var map1 = ArenaLevelPlanes.At(planes.Map1, planes.Width, planes.Depth, column, row);
                if ((map1 >> 12) == 0x8)
                {
                    declarations.Add(Map1Declaration(column, row, map1, items, swap));
                }

                var floor = ArenaLevelPlanes.At(planes.Floor, planes.Width, planes.Depth, column, row);
                var n = floor & 0xFF;
                if (n == 0)
                {
                    continue;
                }

                // 0000:47D7 compares n itself with ITEM[32..95]; the flat drawn (or that would have been) is n - 1 on a
                // block, n elsewhere.
                var onBlock = map1 is > 0 and < 0x8000;
                declarations.Add(new ArenaFlatDeclaration(ArenaFlatSource.Floor, column, row, floor, map1,
                    onBlock ? n - 1 : n, items.DeletesFloorByte(n) ? ArenaFlatRole.FloorDeleted : ArenaFlatRole.Flat,
                    onBlock, onBlock ? BlockTop(map1, kind, textures, tables) : 0, false));
            }
        }

        return declarations;
    }

    private static ArenaFlatDeclaration Map1Declaration(int column, int row, ushort map1, ArenaFlatItems items,
        bool swap)
    {
        var index = map1 & 0xFF;
        if ((map1 & 0x0200) != 0)
        {
            return new ArenaFlatDeclaration(ArenaFlatSource.Map1, column, row, map1, map1, index,
                ArenaFlatRole.EntityHook, false, 0, false);
        }

        if (items.IsEntityByte(index))
        {
            // 25CA:0200 runs at level load, before the day schedule, and the day swap changes only a word whose high
            // byte is exactly 0x80, so a converted lamp (0x821D) is never swapped.
            return new ArenaFlatDeclaration(ArenaFlatSource.Map1, column, row, map1, map1, index, ArenaFlatRole.Entity,
                false, 0, false);
        }

        var swapped = swap && map1 == NightLampWord;
        return new ArenaFlatDeclaration(ArenaFlatSource.Map1, column, row, map1, map1,
            swapped ? DayLampWord & 0xFF : index, ArenaFlatRole.Flat, false, 0, swapped);
    }
}
