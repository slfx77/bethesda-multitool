using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Arena.Generation;

namespace BethesdaMultitool.Tests.Core.Formats.Arena.Generation;

/// <summary>
///     A synthetic load image shaped like ACD.EXE v1.07 (its length, its <c>mov dx, DGROUP</c> entry,
///     every generation table at that build's offsets) but holding made-up table CONTENTS, so a test
///     can tell a value read from the image from one compiled into the reader. Only the content
///     anchors the reader insists on are real strings (the first template format, the Imperial
///     skeleton, the first interior prefix, the first tavern prefix). The same contents can be planted
///     at another known build's offsets (<see cref="CreateImage(ArenaGenerationBuild)" />), which is how
///     a test reaches a build-dependent rule such as <see cref="ArenaGenerationBuild.ForcesFirstTemples" />. The exterior
///     sky's tables are planted on request (<see cref="PlantSkyTables" />): a synthetic sine table and star seed, and the
///     retail light and window ramps.
/// </summary>
internal static class ArenaSyntheticExecutable
{
    /// <summary>The build the image imitates.</summary>
    public static ArenaGenerationBuild Build => ArenaGenerationBuild.AcdExeV107;

    /// <summary>Coastal ids planted: the odd numbers 1..115 (58 of them).</summary>
    public static IReadOnlyList<int> CoastalIds { get; } = [.. Enumerable.Range(0, ArenaGenerationTables.CoastalIdCount).Select(i => 2 * i + 1)];

    /// <summary>The template formats planted, DGROUP order, then the dungeon extension.</summary>
    public static IReadOnlyList<string> Formats { get; } =
        ["town%d.mif", "tco%d.mif", "vil%d.mif", "vco%d.mif", "cit%d.mif", "cco%d.mif", ".dun"];

    /// <summary>Start positions planted, DGROUP order (town 5, townw 2, village 5, villagw 2, city 5, cityw 3).</summary>
    public static IReadOnlyList<(byte Column, byte Row)> StartPositions { get; } =
    [
        (1, 2), (3, 4), (5, 6), (7, 8), (9, 10),
        (11, 12), (13, 14),
        (2, 1), (4, 3), (6, 5), (8, 7), (10, 9),
        (12, 11), (14, 13),
        (0, 1), (1, 0), (2, 2), (3, 3), (4, 4),
        (5, 5), (6, 6), (7, 7)
    ];

    /// <summary>The reserved lists planted.</summary>
    public static IReadOnlyList<int[]> ReservedLists { get; } = [[], [3, 4], [5], [], [8, 8], [1, 2], [7], [6]];

    /// <summary>Variations per block type planted.</summary>
    public static IReadOnlyList<ushort> Variations { get; } = [3, 4, 5, 6, 7, 8, 12];

    /// <summary>The two-digit block template planted.</summary>
    public const string TwoDigitTemplate = "xxQZxxx.blk";

    /// <summary>The one-digit block template planted.</summary>
    public const string OneDigitTemplate = "xxQZxx.blk";

    /// <summary>Block codes planted.</summary>
    public static IReadOnlyList<string> Codes { get; } = ["aa", "bb", "cc", "dd", "ee", "ff", "gg"];

    /// <summary>Block thresholds planted.</summary>
    public static IReadOnlyList<(ushort Threshold, byte Type)> Thresholds { get; } = [(0x4000, 6), (0x8000, 4), (0xFFFF, 2)];

    /// <summary>Climate values planted (water last, as in the game).</summary>
    public static IReadOnlyList<byte> ClimateValues { get; } = [0x10, 0x11, 0x12, 0x13, 0x14, 0x15, 0x16];

    /// <summary>The wilderness chunk name template planted.</summary>
    public const string ChunkTemplate = "chnk001.rmd";

    /// <summary>The interior name format planted.</summary>
    public const string InteriorFormat = "%s%d.int";

    /// <summary>The two DGROUP bytes the Imperial start word reads.</summary>
    public const byte ImperialStartColumnByte = 0x10;

    /// <summary>The second of those bytes.</summary>
    public const byte ImperialStartRowByte = 0x20;

    /// <summary>The name generator's file name planted (twelve characters, as the layout requires).</summary>
    public const string NameGeneratorFileName = "syllabls.dat";

    /// <summary>The race-2 suffix planted.</summary>
    public const string NordSuffix = "son";

    /// <summary>The Imperial palace level planted.</summary>
    public const string ImperialPalaceLevel = "ipalace.mif";

    /// <summary>
    ///     The race list counts planted: the only counts the reader accepts, since each race needs the lists its branch
    ///     reads (five for race 1, six for the others) and together they must reach list 0x2F.
    /// </summary>
    public static IReadOnlyList<byte> RaceListCounts { get; } = [6, 5, 6, 6, 6, 6, 6, 6];

    /// <summary>The <c>%ct</c> words planted.</summary>
    public static IReadOnlyList<string> CityTypeWords { get; } = ["metro", "burg", "hamlet", "hamlet", "crypt"];

    /// <summary>The exterior sky's star seed <see cref="PlantSkyTables" /> plants (the retail seed is 0x12345679).</summary>
    public const uint SkyStarSeed = 0x2468ACE1;

    /// <summary>
    ///     The light ramp <see cref="PlantSkyTables" /> plants: the retail words (v1.07 DGROUP:3D46, equal in the three
    ///     builds), rows 10 down to 0. The synthetic golden states were emulated over ACD.EXE's own image, whose ramp this
    ///     is (the rig planted only the sine table and the star seed; review R-4).
    /// </summary>
    public static IReadOnlyList<ushort> SkyLightRampWords { get; } =
    [
        0x0A00, 0x0900, 0x0800, 0x0700, 0x0600, 0x0500, 0x0400, 0x0400, 0x0300, 0x0300, 0x0200, 0x0200, 0x0100, 0x0100,
        0x0000, 0x0000
    ];

    /// <summary>The window color ramp planted after the light ramp: the retail 6-bit colors, (63, 41, 0) down to (3, 3, 0).</summary>
    public static IReadOnlyList<(byte Red, byte Green, byte Blue)> SkyWindowRamp { get; } =
    [
        (63, 41, 0), (59, 39, 0), (55, 36, 0), (51, 34, 0), (47, 31, 0), (43, 29, 0), (39, 26, 0), (35, 24, 0),
        (31, 21, 0), (27, 19, 0), (23, 16, 0), (19, 14, 0), (15, 11, 0), (11, 8, 0), (7, 5, 0), (3, 3, 0)
    ];

    /// <summary>
    ///     The synthetic sine table (TestOutput/arena-exterior-sky-20261026/design/scripts/a_synth.py, sine_table): for t
    ///     0 to 639, round(32,767 sin(2 pi t / 512)) (no value lies within 0.007 of a rounding tie), plus ((d &gt;&gt; 8) %
    ///     3) - 1 when the xorshift32 stream of seed 2800 (one draw per entry, the new state) gives d &amp; 7 = 0, clamped
    ///     to 16 bits; then entries 0, 256 and 512 set to 0, 128 to 32,767 and 384 to -32,768. It differs from round(32,767
    ///     sin) on 61 entries and keeps the retail table's shape, so <see cref="ArenaSkyTables" /> accepts it.
    /// </summary>
    /// <returns>The 640 words.</returns>
    public static short[] SkySine()
    {
        var x = 2800u;
        var table = new short[ArenaSkyTables.SineEntries];
        for (var entry = 0; entry < table.Length; entry++)
        {
            var value = (int)Math.Round(32767 * Math.Sin(2 * Math.PI * entry / 512));
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            if ((x & 7) == 0)
            {
                value += (int)((x >> 8) % 3) - 1;
            }

            table[entry] = (short)Math.Clamp(value, short.MinValue, short.MaxValue);
        }

        table[0] = 0;
        table[256] = 0;
        table[512] = 0;
        table[128] = short.MaxValue;
        table[384] = short.MinValue;
        return table;
    }

    /// <summary>The planted image.</summary>
    public static byte[] CreateImage()
    {
        return CreateImage(Build);
    }

    /// <summary>The planted contents at the offsets of <paramref name="build" />, in an image of its length.</summary>
    public static byte[] CreateImage(ArenaGenerationBuild build)
    {
        ArgumentNullException.ThrowIfNull(build);
        var b = build;
        var image = new byte[b.ImageLength];
        image[0] = 0xBA;
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(1), b.DataSegment);
        var d = b.DataSegmentImageOffset;

        image[d] = ImperialStartColumnByte;
        image[d + 1] = ImperialStartRowByte;

        for (var i = 0; i < CoastalIds.Count; i++)
        {
            image[d + b.CoastalIds + i] = (byte)CoastalIds[i];
        }

        WriteStrings(image, d + b.TemplateFormats, Formats);

        var at = d + b.StartPositions;
        foreach (var (column, row) in StartPositions)
        {
            image[at++] = column;
            image[at++] = row;
        }

        at = WriteStrings(image, d + b.ImperialTemplate, ["imperial.mif"]);
        foreach (var list in ReservedLists)
        {
            foreach (var cell in list)
            {
                image[at++] = (byte)cell;
            }

            image[at++] = 0;
        }

        var blocks = d + b.BlockTables;
        for (var i = 0; i < Variations.Count; i++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(blocks + i * 2), Variations[i]);
        }

        WriteStrings(image, blocks + 0x0E, [TwoDigitTemplate, OneDigitTemplate]);
        Encoding.ASCII.GetBytes(string.Concat(Codes)).CopyTo(image, blocks + 0x25);
        at = blocks + 0x33;
        foreach (var (threshold, type) in Thresholds)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(at), threshold);
            image[at + 2] = type;
            at += 3;
        }

        for (var i = 0; i < ArenaGenerationTables.CityInfCount; i++)
        {
            WriteStrings(image, d + b.CityInfNames + i * 8, [$"c{i:D2}.inf"]);
        }

        for (var i = 0; i < ArenaGenerationTables.WildernessInfCount; i++)
        {
            WriteStrings(image, d + b.WildernessInfNames + i * 8, [$"w{i:D2}.inf"]);
        }

        for (var i = 0; i < ClimateValues.Count; i++)
        {
            image[d + b.ClimateValues + i] = ClimateValues[i];
        }

        // Two weighted lists: (0x8000, [5, 6]) and (0x9000, [9]), the lists right after the pairs.
        var weights = d + b.WildernessWeights;
        var firstList = (ushort)(b.WildernessWeights + 8);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(weights), 0x8000);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(weights + 2), firstList);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(weights + 4), 0x9000);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(weights + 6), (ushort)(firstList + 3));
        image[d + firstList] = 2;
        image[d + firstList + 1] = 5;
        image[d + firstList + 2] = 6;
        image[d + firstList + 3] = 1;
        image[d + firstList + 4] = 9;

        WriteStrings(image, d + b.WildernessChunkName, [ChunkTemplate]);
        ushort[] quarters = [0x0000, 0x0080, 0x4000, 0x4080];
        for (var i = 0; i < quarters.Length; i++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(d + b.QuarterOffsets + i * 2), quarters[i]);
        }

        WriteStrings(image, d + b.InteriorNameFormat, [InteriorFormat]);
        WriteStrings(image, d + b.InteriorPrefixes, ["palace", .. Enumerable.Range(1, 10).Select(i => $"p{i}")]);

        var pools = new List<string> { "Green" };
        pools.AddRange(Enumerable.Range(1, 125).Select(i => $"N{i}"));
        WriteStrings(image, b.NamePoolsImageOffset, pools);

        // The name generator: file name, the race list counts at +0x0D, the suffix at +0x15.
        WriteStrings(image, d + b.NameGenerator, [NameGeneratorFileName]);
        for (var i = 0; i < RaceListCounts.Count; i++)
        {
            image[d + b.NameGenerator + 0x0D + i] = RaceListCounts[i];
        }

        WriteStrings(image, d + b.NameGenerator + 0x15, [NordSuffix]);
        WriteStrings(image, d + b.CityTypeWords, CityTypeWords);
        WriteStrings(image, d + b.ImperialPalaceLevel, [ImperialPalaceLevel]);
        return image;
    }

    /// <summary>
    ///     Plants the exterior sky's tables at a build's offsets (<see cref="ArenaGenerationBuild.SkySineTable" />,
    ///     <see cref="ArenaGenerationBuild.SkyStarSeed" />, <see cref="ArenaGenerationBuild.SkyLightRamp" /> and the window
    ///     ramp 0x20 bytes after it): <see cref="SkySine" />, <see cref="SkyStarSeed" />, <see cref="SkyLightRampWords" />
    ///     and <see cref="SkyWindowRamp" />. None of them overlaps a generation table
    ///     <see cref="CreateImage(ArenaGenerationBuild)" /> plants (the wilderness .INF names end 6 bytes before the ramp in
    ///     v1.07).
    /// </summary>
    /// <param name="image">An image of the build's length.</param>
    /// <param name="build">The build whose offsets to plant at.</param>
    /// <returns>The same image.</returns>
    public static byte[] PlantSkyTables(byte[] image, ArenaGenerationBuild build)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(build);
        var d = build.DataSegmentImageOffset;
        var sine = SkySine();
        for (var entry = 0; entry < sine.Length; entry++)
        {
            BinaryPrimitives.WriteInt16LittleEndian(image.AsSpan(d + build.SkySineTable + 2 * entry), sine[entry]);
        }

        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(d + build.SkyStarSeed), SkyStarSeed);
        for (var step = 0; step < SkyLightRampWords.Count; step++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(d + build.SkyLightRamp + 2 * step),
                SkyLightRampWords[step]);
            var at = d + build.SkyLightRamp + ArenaSkyTables.WindowRampOffset + 3 * step;
            (image[at], image[at + 1], image[at + 2]) = SkyWindowRamp[step];
        }

        return image;
    }

    /// <summary>The planted image wrapped as a load image with the entry relocation.</summary>
    public static ArenaExeLoadImage CreateLoadImage(byte[]? image = null)
    {
        return new ArenaExeLoadImage(image ?? CreateImage(), [new ArenaExeRelocation(0, 1)], 1, 0x4A8F, 0x80, 0, 0, 0x339, 0xFFFF);
    }

    /// <summary>
    ///     A CITYDATA file: every province rectangle (10, 20, 160, 100); province 0 local 9 is
    ///     "Abcdef" at (100, 50) with visibility 0x10; province 8 local 0 is "Hub" at (200, 120).
    /// </summary>
    public static byte[] CreateCityData()
    {
        var file = new byte[ArenaCityDataFile.FileLength];
        for (var p = 0; p < ArenaCityDataFile.ProvinceCount; p++)
        {
            var record = file.AsSpan(p * ArenaCityDataFile.ProvinceRecordLength, ArenaCityDataFile.ProvinceRecordLength);
            Encoding.ASCII.GetBytes($"Province {p}").CopyTo(record);
            BinaryPrimitives.WriteUInt16LittleEndian(record[20..], 10);
            BinaryPrimitives.WriteUInt16LittleEndian(record[22..], 20);
            BinaryPrimitives.WriteUInt16LittleEndian(record[24..], 160);
            BinaryPrimitives.WriteUInt16LittleEndian(record[26..], 100);
        }

        WriteLocation(file, 0, 9, "Abcdef", 100, 50, 0x10);
        WriteLocation(file, 8, 0, "Hub", 200, 120, 0);
        return file;
    }

    /// <summary>A TERRAIN.IMG-sized file (12-byte header + 320x200) filled with climate 1.</summary>
    public static byte[] CreateTerrain()
    {
        var terrain = new byte[12 + 320 * 200];
        Array.Fill(terrain, ClimateValues[1]);
        return terrain;
    }

    private static void WriteLocation(byte[] file, int province, int local, string name, ushort x, ushort y, byte visibility)
    {
        var at = province * ArenaCityDataFile.ProvinceRecordLength + 28 + local * ArenaCityDataFile.LocationRecordLength;
        Encoding.ASCII.GetBytes(name).CopyTo(file, at);
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(at + 20), x);
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(at + 22), y);
        file[at + 24] = visibility;
    }

    private static int WriteStrings(byte[] image, int at, IEnumerable<string> strings)
    {
        foreach (var text in strings)
        {
            var bytes = Encoding.ASCII.GetBytes(text);
            bytes.CopyTo(image, at);
            at += bytes.Length;
            image[at++] = 0;
        }

        return at;
    }
}
