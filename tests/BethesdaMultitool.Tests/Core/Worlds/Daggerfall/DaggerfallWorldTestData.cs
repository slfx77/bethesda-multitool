using System.Buffers.Binary;
using BethesdaMultitool.Tests.Core.Formats.Daggerfall;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Daggerfall;
using BethesdaMultitool.Tests.Helpers;

namespace BethesdaMultitool.Tests.Core.Worlds.Daggerfall;

/// <summary>
///     A synthetic Daggerfall install on disk for the world adapter, written from literal byte layouts: the MAPS.BSA parser
///     tests' writer (<see cref="DaggerfallMapsFixture" />), the dungeon scene tests' writers
///     (<see cref="DaggerfallTestBlockBuilder" />, <see cref="DaggerfallSceneTestSupport" />,
///     <see cref="ClassicContainerFixture" />) and the WOODS.WLD and PAK writers here, which restate the layouts
///     <c>DaggerfallWoodsFile</c> and <c>DaggerfallPakFile</c> document; no production writer produces any byte of it.
/// </summary>
/// <remarks>
///     <para>
///         The install root holds <c>ARENA2</c>, as Steam's <c>DF\DAGGER</c> does. MAPS.BSA: region 0 (Alik'r Desert) holds
///         Test Manor (a wealthy home at map pixel (613, 382), 1 x 1 blocks in its exterior data, location id 26052, two
///         buildings, no dungeon) and Test Ruin (a ruin at (598, 387), location id 100, not discovered, whose crypt record
///         "Test Ruin" uses no block slot); region 17 (Daggerfall) holds Test Hold (a keep at (109, 158), 2 x 1 blocks in its
///         exterior data, location id 100, a human stronghold whose record "Test Hold" uses three slots: N0000000.RDB at
///         (0, 0) with the start flag, W0000001.RDB at (1, -1) and the absent N0000099.RDB at (0, 1)) and Test City (a city
///         at (110, 160), location id 200); every other region is authored empty, as retail writes its 17. Longitude is
///         128 x + 64 and latitude 128 (499 - y) + 64, the centers of the pixels; the map ids carry 0x4C above the world
///         pixel id, and a record header's X and Z are 256 x longitude and 256 x latitude (Test City: 3,620,864 and
///         11,124,736).
///     </para>
///     <para>
///         Exteriors, as FALL.EXE reads them (the record header's grid bytes 103 and 104, the exterior byte +46 and the
///         block tables): Test Manor and Test Hold leave the header grid 0 x 0, so the game loads no block (the two retail
///         taverns' case); Test Ruin is 1 x 1, letter A, slot 0 (index 23, number 5, character 0x0F) naming GRVEAA05.RMB,
///         which BLOCKS.BSA lacks; Test City is 2 x 2, letter G (0x47): slot 0 (row 0, column 0) index 2, number 7,
///         character 0x0F names RESIAA07.RMB; slot 1 (row 0, column 1) index 13, number 0, character 0x17 (bit 4 set, low
///         nibble 7, a temple) names TEMPGAH0.RMB; slot 2 (row 1, column 0) index 41, number 12, character 0x2F (size 1)
///         names WALLAL12.RMB; slot 3 (row 1, column 1) index 0, number 3, character 0x30 (bit 4 set, size 1) names
///         TVRNGL03.RMB, which BLOCKS.BSA lacks.
///     </para>
///     <para>
///         BLOCKS.BSA: N0000000.RDB, one list: object 0 a model of ARCH3D 5090 at (100, 0, 100) turned 512, object 1 a
///         TEXTURE.210 record 0 flat at (50, -16, 50), object 2 the start marker (TEXTURE.199 record 10) at (1000, -64, 600),
///         object 3 a light of radius 50 at (300, -100, 300). W0000001.RDB, 4 x 4 lists (FALL.EXE loads 0, 1, 4 and 5): list
///         0 holds object 0, a model of 5090 at (200, 0, 1900) with an action (axis 2, duration 10, magnitude 512), and
///         object 1, a TEXTURE.199 record 10 flat at (700, -32, 700) (not the start block, so an editor flat); list 2 holds
///         object 2, a model at (500, 0, 500) the game never loads. RESIAA07.RMB: sub-block 0 at (1,000, 1,500), yaw 0, a
///         House1 of quality 5 (faction 7, name seed 300) with an exterior model of 5090 at (0, 0, 0); sub-block 1 at
///         (3,000, 500), yaw 512, a WeaponSmith of quality 9 with an exterior model at (100, 0, 200); automap code 19 at
///         (column 0, row 0) and 0 elsewhere. TEMPGAH0.RMB: sub-block 0 at (2,048, 2,048), yaw 0, a Temple of quality 12
///         with an exterior model at (0, 0, 0); automap code 22 at (column 20, row 10). WALLAL12.RMB: no sub-block, one
///         block model of 5090 at (2,048, 0, -2,048); automap code 3 at (column 3, row 5) and code 7 at (column 63, row 63).
///         ARCH3D.BSA holds 5090 (a solid-colored square), ART_PAL.COL, TEXTURE.210 (one 2 x 4 record) and TEXTURE.199
///         (eleven 4 x 4 records).
///     </para>
///     <para>
///         On request, the world rasters: WOODS.WLD in the retail layout (the threshold block at 2,000,144, the byte map at
///         2,001,168 with every height 0 but (613, 382) at 200 and (109, 158) at 90, every pixel's offset at one default
///         record: seed 1, set 0, byte 9 = 32, grid all 50); CLIMATE.PAK with every value 223 but stored column 614 of row 382 at 231; POLITIC.PAK with every value 64 but
///         stored column 614 of row 382 at 128 and column 110 of row 158 at 145. A PAK stores map pixel column x at column
///         x + 1, as FALL.EXE reads it and retail holds it (<c>DaggerfallWorldFrame.OverlayBounds</c>), so those are Test
///         Manor's and Test Hold's own pixels. Also on request, a PAL.RAW (the automap tests write <see cref="PalRaw" />), an
///         FMAP_PAL.COL (<see cref="FmapPal" />), a record header byte 105 for Test City other than its MAPTABLE type 0
///         (the byte FALL.EXE's town automap gate reads), and an automap code at RESIAA07's WeaponSmith origin, column 46
///         and row 7 (the building legend's tests). On request too, the exterior sky's synthetic files
///         (<see cref="DaggerfallSkyTestData.WriteSkyFiles" />: HAZE.000, NIGHTSKY.COL, NITE02I0.IMG and SKY16.DAT, the woods'
///         day-363 clear set; PAL.RAW stays the <c>palRaw</c> argument's). On request too, the wilderness's own files:
///         REGFLAT.BIN (<see cref="DaggerfallTerrainFixture.RegFlat" />), the ground sets TEXTURE.303 and TEXTURE.403 (56
///         records of 4 x 4) and the nature sets TEXTURE.503 and TEXTURE.505 (33 records of 2 x 4), the winter sets the
///         default moment draws for climates 231 and 223 (owner decision O-W4). On request too, ground tile bytes of
///         RESIAA07.RMB other than its default 0 (the top views' terrain-hole tests, <c>residenceGround</c>), and more
///         unrotated models of 5090 in N0000000.RDB's list 0 after its light, at stored heights other than 0 (the dungeon
///         top views' storey tests, <c>holdModels</c>).
///     </para>
///     <para>
///         MAPTABLE entries carry the flatten's block nibbles (<see cref="DaggerfallMapsFixture" />): Test City 2 x 2 (a
///         city: its grid), Test Hold 4 x 3, Test Manor 3 x 3 and Test Ruin 3 x 3 (their exterior grid + 2). Test City's
///         rectangle is column 70, row 39, 24 x 24 of its slot (X &amp; 0x7FFF = 16,384, Z &amp; 0x7FFF = 16,384), inset 6
///         west, 7 north, 2 east and 1 south of its 32 x 32 footprint (columns 64 to 95, rows 32 to 63); a retail city's Z
///         ends in 0x01, one unit further north, which insets it 6 north and 2 south (review WR-01: the fixture is not
///         retail-shaped there).
///     </para>
/// </remarks>
internal static class DaggerfallWorldTestData
{
    /// <summary>The region of Test Hold.</summary>
    public const int HoldRegion = 17;

    /// <summary>Test Manor's map pixel.</summary>
    public static readonly (int X, int Y) ManorPixel = (613, 382);

    /// <summary>Test Hold's map pixel.</summary>
    public static readonly (int X, int Y) HoldPixel = (109, 158);

    /// <summary>Test City's map pixel.</summary>
    public static readonly (int X, int Y) CityPixel = (110, 160);

    /// <summary>Test City's exterior letter, the exterior byte +46.</summary>
    public const byte CityLetter = (byte)'G';

    /// <summary>Writes the install (see the type remarks).</summary>
    /// <param name="rasters">Whether to write WOODS.WLD, CLIMATE.PAK and POLITIC.PAK.</param>
    /// <param name="startMarker">
    ///     Whether N0000000.RDB holds its start marker (without it, the light is object 2 and no start marker exists).
    /// </param>
    /// <param name="palRaw">ARENA2\PAL.RAW's bytes, or null to write none.</param>
    /// <param name="cityByte105">Test City's record header byte 105 (its MAPTABLE type stays 0).</param>
    /// <param name="fmapPal">ARENA2\FMAP_PAL.COL's bytes, or null to write none.</param>
    /// <param name="smithOriginCode">The automap code at RESIAA07's WeaponSmith origin (0, as written, by default).</param>
    /// <param name="sky">Whether to write the exterior sky's synthetic files (see the type remarks).</param>
    /// <param name="wilderness">Whether to write REGFLAT.BIN and the wilderness's texture sets (see the type remarks).</param>
    /// <param name="residenceGround">
    ///     Ground tile bytes RESIAA07.RMB stores at (row, column) of its 16 x 16 grid instead of 0, or null for none.
    /// </param>
    /// <param name="holdModels">
    ///     More models of 5090 N0000000.RDB places in its list 0 after its light, unrotated, at (X, Y, Z) block units as
    ///     stored (Y positive DOWN, so a height h is stored as -h), or null for none.
    /// </param>
    /// <returns>The install, which the caller disposes.</returns>
    public static Install CreateInstall(bool rasters = false, bool startMarker = true, byte[]? palRaw = null,
        byte cityByte105 = 0, byte[]? fmapPal = null, byte smithOriginCode = 0, bool sky = false, bool wilderness = false,
        IReadOnlyList<(int Row, int Column, byte Tile)>? residenceGround = null,
        IReadOnlyList<(int X, int Y, int Z)>? holdModels = null)
    {
        var install = new Install();
        using var fixture = new ClassicContainerFixture();
        install.Write("ARENA2/MAPS.BSA", Maps(cityByte105));
        if (palRaw is not null)
        {
            install.Write("ARENA2/PAL.RAW", palRaw);
        }

        if (sky)
        {
            DaggerfallSkyTestData.WriteSkyFiles(install.Arena2);
        }

        if (fmapPal is not null)
        {
            install.Write("ARENA2/FMAP_PAL.COL", fmapPal);
        }

        install.Write("ARENA2/BLOCKS.BSA", File.ReadAllBytes(fixture.WriteNamedBsa(
            ("N0000000.RDB", StartBlock(startMarker, holdModels), false), ("W0000001.RDB", OtherBlock(), false),
            ("RESIAA07.RMB", ResidenceBlock(smithOriginCode, residenceGround), false),
            ("TEMPGAH0.RMB", TempleBlock(), false),
            ("WALLAL12.RMB", WallBlock(), false))));
        install.Write("ARENA2/ARCH3D.BSA", File.ReadAllBytes(fixture.WriteNumberedBsa(
            (5090, DaggerfallSceneTestSupport.SolidMesh()))));
        install.Write("ARENA2/ART_PAL.COL", DaggerfallSceneTestSupport.Palette());
        install.Write("ARENA2/TEXTURE.210", DaggerfallSceneTestSupport.Sprites(0, (2, 4)));
        install.Write("ARENA2/TEXTURE.199",
            DaggerfallSceneTestSupport.Sprites(0, Enumerable.Repeat((4, 4), 11).ToArray()));
        if (rasters)
        {
            install.Write("ARENA2/WOODS.WLD", Woods());
            install.Write("ARENA2/CLIMATE.PAK", Pak(223, (ManorPixel.X + 1, ManorPixel.Y, 231)));
            install.Write("ARENA2/POLITIC.PAK",
                Pak(64, (ManorPixel.X + 1, ManorPixel.Y, 128), (HoldPixel.X + 1, HoldPixel.Y, 145)));
        }

        if (wilderness)
        {
            install.Write("ARENA2/REGFLAT.BIN", DaggerfallTerrainFixture.RegFlat());
            foreach (var ground in new[] { "303", "403" })
            {
                install.Write("ARENA2/TEXTURE." + ground,
                    DaggerfallSceneTestSupport.Sprites(0, Enumerable.Repeat((4, 4), 56).ToArray()));
            }

            foreach (var nature in new[] { "503", "505" })
            {
                install.Write("ARENA2/TEXTURE." + nature,
                    DaggerfallSceneTestSupport.Sprites(0, Enumerable.Repeat((2, 4), 33).ToArray()));
            }
        }

        return install;
    }

    /// <summary>N0000000.RDB (see the type remarks).</summary>
    /// <param name="startMarker">Whether to place the start marker as object 2.</param>
    /// <param name="models">
    ///     More unrotated models of 5090 in list 0 after the light, at (X, Y, Z) as stored (Y positive down), or null.
    /// </param>
    public static byte[] StartBlock(bool startMarker = true, IReadOnlyList<(int X, int Y, int Z)>? models = null)
    {
        var block = new DaggerfallTestBlockBuilder();
        block.Reference(0, "05090", "DOR");
        block.AddModel(0, (100, 0, 100), (0, 512, 0), 0);
        block.AddFlat(0, (50, -16, 50), 210, 0);
        if (startMarker)
        {
            block.AddFlat(0, (1000, -64, 600), 199, 10);
        }

        block.AddLight(0, (300, -100, 300), 50);
        if (models is not null)
        {
            foreach (var position in models)
            {
                block.AddModel(0, position, (0, 0, 0), 0);
            }
        }

        return block.Build();
    }

    /// <summary>W0000001.RDB (see the type remarks).</summary>
    public static byte[] OtherBlock()
    {
        var block = new DaggerfallTestBlockBuilder(4, 4);
        block.Reference(0, "05090", "LEV");
        block.AddModel(0, (200, 0, 1900), (0, 0, 0), 0, (2, 10, 512));
        block.AddModel(2, (500, 0, 500), (0, 0, 0), 0);
        block.AddFlat(0, (700, -32, 700), 199, 10);
        return block.Build();
    }

    /// <summary>RESIAA07.RMB (see the type remarks).</summary>
    /// <param name="smithOriginCode">
    ///     The automap code at the WeaponSmith's origin (3,000, 500): column 3,000 / 64 = 46, row 500 / 64 = 7.
    /// </param>
    /// <param name="ground">Ground tile bytes at (row, column) other than the default 0, or null for none.</param>
    public static byte[] ResidenceBlock(byte smithOriginCode = 0,
        IReadOnlyList<(int Row, int Column, byte Tile)>? ground = null)
    {
        var block = new DaggerfallTestRmbBuilder { Name = "RESIAA07.RMB" };
        var house = block.AddSubBlock(1000, 1500, 0);
        block.AddExteriorModel(house, 5090, (0, 0, 0)).SetBuilding(house, 0x11, 5, 7, 300);
        var smith = block.AddSubBlock(3000, 500, 512);
        block.AddExteriorModel(smith, 5090, (100, 0, 200)).SetBuilding(smith, 0x0D, 9);
        block.SetAutomap(0, 0, 19).SetAutomap(46, 7, smithOriginCode);
        foreach (var (row, column, tile) in ground ?? Array.Empty<(int Row, int Column, byte Tile)>())
        {
            block.SetGround(row, column, tile);
        }

        return block.Build();
    }

    /// <summary>TEMPGAH0.RMB (see the type remarks).</summary>
    public static byte[] TempleBlock()
    {
        var block = new DaggerfallTestRmbBuilder { Name = "TEMPGAH0.RMB" };
        var temple = block.AddSubBlock(2048, 2048, 0);
        block.AddExteriorModel(temple, 5090, (0, 0, 0)).SetBuilding(temple, 0x0E, 12);
        block.SetAutomap(20, 10, 22);
        return block.Build();
    }

    /// <summary>WALLAL12.RMB (see the type remarks).</summary>
    public static byte[] WallBlock()
    {
        var block = new DaggerfallTestRmbBuilder { Name = "WALLAL12.RMB" };
        block.AddMiscModel(5090, (2048, 0, -2048));
        block.SetAutomap(3, 5, 3).SetAutomap(63, 63, 7);
        return block.Build();
    }

    /// <summary>
    ///     A PAL.RAW for the automap tests: 768 bytes of 6-bit components, entry i (i &amp; 0x3F, (i &gt;&gt; 2) &amp; 0x3F,
    ///     63 - (i &amp; 0x3F)), so every index the town automap draws has its own color.
    /// </summary>
    public static byte[] PalRaw()
    {
        var bytes = new byte[768];
        for (var index = 0; index < 256; index++)
        {
            var (red, green, blue) = PalRawEntry(index);
            bytes[index * 3] = red;
            bytes[index * 3 + 1] = green;
            bytes[index * 3 + 2] = blue;
        }

        return bytes;
    }

    /// <summary>
    ///     Entry <paramref name="index" /> of <see cref="PalRaw" />, promoted to 8 bits as <c>(v &lt;&lt; 2) | (v &gt;&gt; 4)</c>.
    /// </summary>
    /// <param name="index">The palette index.</param>
    /// <returns>The color.</returns>
    public static (byte R, byte G, byte B) PalRawColor(int index)
    {
        var (red, green, blue) = PalRawEntry(index);
        return (Promote(red), Promote(green), Promote(blue));
    }

    /// <summary>
    ///     An FMAP_PAL.COL for the travel map tests: the COL file's 8-byte header (u32 776, u16 0xB123, u16 0), then entry i
    ///     stored as <see cref="FmapPalStored" />, which the travel map shows as <see cref="FmapPalShown" />.
    /// </summary>
    public static byte[] FmapPal()
    {
        var bytes = new byte[776];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, 776);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(4), 0xB123);
        for (var index = 0; index < 256; index++)
        {
            var (red, green, blue) = FmapPalStored(index);
            bytes[8 + index * 3] = red;
            bytes[8 + index * 3 + 1] = green;
            bytes[8 + index * 3 + 2] = blue;
        }

        return bytes;
    }

    /// <summary>
    ///     Entry <paramref name="index" /> of <see cref="FmapPal" /> as stored: (i, (i &amp; 3) &lt;&lt; 6 | 1, 2), full-range
    ///     8-bit components whose low two bits the travel map drops.
    /// </summary>
    /// <param name="index">The palette index.</param>
    /// <returns>The stored components.</returns>
    public static (byte R, byte G, byte B) FmapPalStored(int index)
    {
        return ((byte)index, (byte)(((index & 3) << 6) | 1), 2);
    }

    /// <summary>
    ///     Entry <paramref name="index" /> of <see cref="FmapPal" /> as the travel map shows it, worked out by hand from the
    ///     stored components shifted right by 2 and promoted as <c>(v &lt;&lt; 2) | (v &gt;&gt; 4)</c>:
    ///     ((i &amp; 0xFC) | (i &gt;&gt; 6), (i &amp; 3) x 65, 0). Every entry shows a different color (the red's high six bits
    ///     and the green carry i), and none shows its stored components (the blue's 2 becomes 0).
    /// </summary>
    /// <param name="index">The palette index.</param>
    /// <returns>The shown color.</returns>
    public static (byte R, byte G, byte B) FmapPalShown(int index)
    {
        return ((byte)((index & 0xFC) | (index >> 6)), (byte)((index & 3) * 65), 0);
    }

    /// <summary>MAPS.BSA (see the type remarks), written by the MAPS.BSA parser tests' own fixture.</summary>
    /// <param name="cityByte105">Test City's record header byte 105.</param>
    public static byte[] Maps(byte cityByte105 = 0)
    {
        var regions = new Dictionary<int, IReadOnlyList<DaggerfallMapsFixture.Location>>
        {
            [0] =
            [
                DaggerfallMapsFixture.Make("Test Manor", Longitude(ManorPixel.X), Latitude(ManorPixel.Y), 8, 26052,
                    buildings: [new DaggerfallMapsFixture.Building(0x11, 5, 0), new DaggerfallMapsFixture.Building(0x0F, 2, 0)]),
                DaggerfallMapsFixture.Make("Test Ruin", Longitude(598), Latitude(387), 10, 100, false, 0, dungeon: [],
                    exterior: new DaggerfallMapsFixture.Exterior(1, 1, (byte)'A',
                        [new DaggerfallMapsFixture.ExteriorSlot(23, 5, 0x0F)]))
            ],
            [HoldRegion] =
            [
                DaggerfallMapsFixture.Make("Test Hold", Longitude(HoldPixel.X), Latitude(HoldPixel.Y), 7, 100,
                    dungeonType: 2, width: 2,
                    dungeon:
                    [
                        new DaggerfallMapsFixture.DungeonBlock(0, 0, 0, 0, true),
                        new DaggerfallMapsFixture.DungeonBlock(1, -1, 1, 1, false),
                        new DaggerfallMapsFixture.DungeonBlock(0, 1, 99, 0, false)
                    ]),
                DaggerfallMapsFixture.Make("Test City", Longitude(CityPixel.X), Latitude(CityPixel.Y), 0, 200, width: 2,
                    height: 2, exterior: new DaggerfallMapsFixture.Exterior(2, 2, CityLetter,
                    [
                        new DaggerfallMapsFixture.ExteriorSlot(2, 7, 0x0F),
                        new DaggerfallMapsFixture.ExteriorSlot(13, 0, 0x17),
                        new DaggerfallMapsFixture.ExteriorSlot(41, 12, 0x2F),
                        new DaggerfallMapsFixture.ExteriorSlot(0, 3, 0x30)
                    ], cityByte105))
            ]
        };
        return DaggerfallMapsFixture.Archive(regions);
    }

    /// <summary>
    ///     WOODS.WLD in the retail layout: the 144-byte header (u32 2,000,000, 1,000, 500, 0, 2,000,144, 1, 22, 2,001,168),
    ///     the 500,000-entry offset table pointing every pixel at the default record, the threshold block at 2,000,144 (sets
    ///     0 to 2 as retail's), the byte map at 2,001,168 (every height 0 but Test Manor's pixel 200 and Test Hold's 90) and
    ///     the default record at 2,501,168 (seed 1, word +6 302, set 0, byte 9 = 32, grid all 50).
    /// </summary>
    public static byte[] Woods()
    {
        const int header = 144;
        const int pixels = 1000 * 500;
        const int thresholds = header + pixels * 4;
        const int heights = thresholds + 0x400;
        const int record = heights + pixels;
        var bytes = new byte[record + 47];
        uint[] words = [pixels * 4, 1000, 500, 0, thresholds, 1, 22, heights];
        for (var i = 0; i < words.Length; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4 * i), words[i]);
        }

        for (var i = 0; i < pixels; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(header + 4 * i), record);
        }

        byte[] sets = [3, 15, 75, 110, 3, 20, 90, 110, 3, 10, 20, 60];
        sets.CopyTo(bytes, thresholds);
        bytes[heights + ManorPixel.Y * 1000 + ManorPixel.X] = 200;
        bytes[heights + HoldPixel.Y * 1000 + HoldPixel.X] = 90;
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(record), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(record + 6), 302);
        bytes[record + 9] = 32;
        bytes.AsSpan(record + 22, 25).Fill(50);
        return bytes;
    }

    /// <summary>
    ///     A PAK overlay: a 500-row table of absolute row offsets, then per row (u16 count, u8 value) runs summing to 1,001,
    ///     every value <paramref name="fill" /> but the given pixels.
    /// </summary>
    public static byte[] Pak(byte fill, params (int X, int Y, byte Value)[] pixels)
    {
        using var stream = new MemoryStream();
        stream.Write(new byte[500 * 4]);
        var offsets = new int[500];
        for (var row = 0; row < 500; row++)
        {
            offsets[row] = (int)stream.Position;
            var x = 0;
            foreach (var pixel in pixels.Where(pixel => pixel.Y == row).OrderBy(static pixel => pixel.X))
            {
                Run(stream, pixel.X - x, fill);
                Run(stream, 1, pixel.Value);
                x = pixel.X + 1;
            }

            Run(stream, 1001 - x, fill);
        }

        var bytes = stream.ToArray();
        for (var row = 0; row < 500; row++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(row * 4), (uint)offsets[row]);
        }

        return bytes;
    }

    private static void Run(MemoryStream stream, int count, byte value)
    {
        if (count <= 0)
        {
            return;
        }

        Span<byte> run = stackalloc byte[3];
        BinaryPrimitives.WriteUInt16LittleEndian(run, (ushort)count);
        run[2] = value;
        stream.Write(run);
    }

    /// <summary>The MAPTABLE longitude of a map pixel column's center: 128 x + 64.</summary>
    private static int Longitude(int x)
    {
        return x * 128 + 64;
    }

    /// <summary>The MAPTABLE latitude of a map pixel row's center, counted up from the bottom row: 128 (499 - y) + 64.</summary>
    private static int Latitude(int y)
    {
        return (499 - y) * 128 + 64;
    }

    /// <summary>The 6-bit components of <see cref="PalRaw" />'s entry <paramref name="index" />.</summary>
    private static (byte R, byte G, byte B) PalRawEntry(int index)
    {
        return ((byte)(index & 0x3F), (byte)((index >> 2) & 0x3F), (byte)(63 - (index & 0x3F)));
    }

    private static byte Promote(byte value)
    {
        return (byte)((value << 2) | (value >> 4));
    }

    /// <summary>A temporary install root, deleted on disposal.</summary>
    internal sealed class Install : IDisposable
    {
        /// <summary>Creates an empty directory under the temporary folder.</summary>
        public Install()
        {
            Root = Path.Combine(Path.GetTempPath(), "bmt-daggerfall-world-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Root);
        }

        /// <summary>The install root (holding ARENA2).</summary>
        public string Root { get; }

        /// <summary>The data directory.</summary>
        public string Arena2 => Path.Combine(Root, "ARENA2");

        /// <summary>Writes one file under the root, creating its directory.</summary>
        /// <param name="relative">The path, with slashes.</param>
        /// <param name="bytes">The content.</param>
        public void Write(string relative, byte[] bytes)
        {
            var path = Path.Combine(Root, relative.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, bytes);
        }

        /// <inheritdoc />
        public void Dispose()
        {
            try
            {
                Directory.Delete(Root, recursive: true);
            }
            catch (IOException)
            {
                // A file still open on a slow machine; the folder is in the temporary directory.
            }
            catch (UnauthorizedAccessException)
            {
                // As above.
            }
        }
    }
}
