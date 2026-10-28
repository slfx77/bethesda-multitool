namespace BethesdaMultitool.Core.Formats.Arena.Generation;

/// <summary>
///     Where one build of Arena's executable keeps the tables city and wilderness generation read.
///     Every offset except <see cref="NamePoolsImageOffset" /> is relative to DGROUP (the data
///     segment the start-up code loads with <c>mov dx, DGROUP</c> at the entry point, image offset 0).
///     <para>
///         Measured 2026-10-07 on the three retail executables (TestOutput/arena-city-re-20261007,
///         tables/xversion.json): each v1.07 table was located in the other two builds by content,
///         and the tables that carry near pointers (the wilderness weights) by the lists they point
///         at. An offset alone is never trusted: <see cref="ArenaGenerationTables.Read(ArenaExeLoadImage)" /> validates
///         every table by a content anchor or its structure and refuses the image otherwise, the
///         rule <see cref="ArenaExeData" /> follows. No relocated word falls inside any of these
///         tables in any of the three builds (checked against each relocation table).
///     </para>
///     <para>
///         The name generator's tables, the city-type words and the Imperial palace level name were
///         measured 2026-10-12 the same way (TestOutput/arena-building-names-re-20261012, SPEC section
///         7; re-checked by TestOutput/arena-building-names-re-verify-20261012): each is found exactly
///         once by content in each build, at the offsets below.
///     </para>
///     <para>
///         The exterior sky's tables were measured 2026-10-27 the same way (TestOutput/arena-exterior-sky-20261026, design
///         check D1, confirmed by its review's check R1): the 640-word sine table, the star seed and the light ramp, with
///         the window color ramp 0x20 bytes after it, each found exactly once by content in each build and byte-identical
///         in the three, no relocated word inside any; <see cref="ArenaSkyTables.Read(ArenaExeLoadImage)" /> validates
///         them.
///     </para>
/// </summary>
/// <param name="Name">Display name of the build.</param>
/// <param name="ImageLength">Bytes in the unpacked load image (<see cref="ArenaExeLoadImage.Image" />).</param>
/// <param name="DataSegment">DGROUP, as the image-relative paragraph the entry point's <c>mov dx</c> loads.</param>
/// <param name="CoastalIds">The 58 coastal location ids (v1.07 DGROUP:47E2; 1194:3D0E <c>mov di, 0x47e2</c>).</param>
/// <param name="TemplateFormats">The six skeleton name formats, town first (v1.07 DGROUP:481C).</param>
/// <param name="StartPositions">The skeleton start (column, row) tables (v1.07 DGROUP:488F).</param>
/// <param name="ImperialTemplate">The Imperial City skeleton name, then the reserved-block lists (v1.07 DGROUP:48BB).</param>
/// <param name="BlockTables">Block variations, the two block name templates, the block codes and the type thresholds (v1.07 DGROUP:36FE).</param>
/// <param name="CityInfNames">Twelve 8-byte city .INF names (v1.07 DGROUP:3C98).</param>
/// <param name="WildernessInfNames">Nine 8-byte wilderness .INF names (v1.07 DGROUP:3CF8).</param>
/// <param name="ClimateValues">Seven TERRAIN.IMG values, one per climate (v1.07 DGROUP:1920).</param>
/// <param name="WildernessWeights">The weighted wilderness block lists (v1.07 DGROUP:3900; 217B:050B <c>mov si, 0x3900</c>).</param>
/// <param name="WildernessChunkName">The <c>wild001.rmd</c> name template (v1.07 DGROUP:3889; 217B:039B).</param>
/// <param name="QuarterOffsets">The four city-quarter plane offsets (v1.07 DGROUP:3963; 217B:02E1).</param>
/// <param name="InteriorNameFormat">The interior name format <c>%s%d.mif</c> (v1.07 DGROUP:871C; 0000:5099).</param>
/// <param name="InteriorPrefixes">The eleven interior name prefixes (v1.07 DGROUP:876E; 0000:508E).</param>
/// <param name="NamePoolsImageOffset">IMAGE offset of the building name pools (v1.07 3276:3CB6; 1194:E547).</param>
/// <param name="NameGenerator">
///     The name generator's file name <c>namechnk.dat</c> (v1.07 DGROUP:3978; 1194:081E <c>mov si, 0x3978</c>),
///     followed by its eight per-race list counts (DGROUP:3985, 1194:083A) and the race-2 surname suffix
///     (DGROUP:398D, 1194:085F).
/// </param>
/// <param name="CityTypeWords">The five words the <c>%ct</c> token takes (v1.07 DGROUP:8A1B; 2DA2:03C3 <c>mov si, 0x8a1b</c>).</param>
/// <param name="ImperialPalaceLevel">
///     The level the Imperial City's palace gate requests, <c>imppal.mif</c> (v1.07 DGROUP:88C5; 0000:4232).
/// </param>
/// <param name="ForcesFirstTemples">
///     Whether the record builder forces the first temple of location id 0x02 to (1, 7) and of id 0xE0 to
///     (2, 8) (v1.07 and v1.06 1194:4071..1194:409B). The v1.04 record builder has no such override
///     (TestOutput/arena-building-names-re-verify-20261012, REPORT section 6).
/// </param>
/// <param name="SkySineTable">The exterior sky's 640-word sine table (v1.07 DGROUP:B03C; 0000:93F0, 9388 and 93BC read it).</param>
/// <param name="SkyStarSeed">The star field's u32 seed (v1.07 DGROUP:CB6E; 0000:E77A reads it, no code writes it).</param>
/// <param name="SkyLightRamp">
///     The sky's 16-word dawn and dusk light ramp (v1.07 DGROUP:3D46; the schedule 0000:039F..04ED), followed 0x20 bytes
///     later by its 16 window colors (v1.07 DGROUP:3D66).
/// </param>
internal sealed record ArenaGenerationBuild(
    string Name,
    int ImageLength,
    ushort DataSegment,
    int CoastalIds,
    int TemplateFormats,
    int StartPositions,
    int ImperialTemplate,
    int BlockTables,
    int CityInfNames,
    int WildernessInfNames,
    int ClimateValues,
    int WildernessWeights,
    int WildernessChunkName,
    int QuarterOffsets,
    int InteriorNameFormat,
    int InteriorPrefixes,
    int NamePoolsImageOffset,
    int NameGenerator,
    int CityTypeWords,
    int ImperialPalaceLevel,
    bool ForcesFirstTemples,
    int SkySineTable,
    int SkyStarSeed,
    int SkyLightRamp)
{
    /// <summary>The CD-ROM release, ACD.EXE v1.07 (image 305,520 bytes; the build the retail saves were made with).</summary>
    public static ArenaGenerationBuild AcdExeV107 { get; } = new(
        "ACD.EXE v1.07", 305_520, 0x3BA0,
        0x47E2, 0x481C, 0x488F, 0x48BB, 0x36FE, 0x3C98, 0x3CF8, 0x1920, 0x3900, 0x3889, 0x3963, 0x871C, 0x876E,
        0x36416, 0x3978, 0x8A1B, 0x88C5, true,
        0xB03C, 0xCB6E, 0x3D46);

    /// <summary>The Steam A.EXE v1.06 (image 304,624 bytes).</summary>
    public static ArenaGenerationBuild AExeV106 { get; } = new(
        "A.EXE v1.06", 304_624, 0x3B80,
        0x46A8, 0x46E2, 0x4755, 0x4781, 0x360E, 0x3B5C, 0x3BBC, 0x18EE, 0x3818, 0x37A1, 0x387B, 0x8578, 0x85CA,
        0x36216, 0x3890, 0x8877, 0x8721, true,
        0xAEA6, 0xC9E0, 0x3C0A);

    /// <summary>The v1.04 floppy A.EXE (image 299,840 bytes).</summary>
    public static ArenaGenerationBuild AExeV104 { get; } = new(
        "A.EXE v1.04", 299_840, 0x3AA9,
        0x454A, 0x4584, 0x45F7, 0x4623, 0x3602, 0x39F4, 0x3A54, 0x18EE, 0x3706, 0x368F, 0x3769, 0x83FA, 0x844C,
        0x354B4, 0x377E, 0x86B5, 0x85A3, false,
        0xA96A, 0xC4A4, 0x3AA2);

    /// <summary>Every build whose tables have been measured.</summary>
    public static IReadOnlyList<ArenaGenerationBuild> Known { get; } = [AcdExeV107, AExeV106, AExeV104];

    /// <summary>Image offset of DGROUP.</summary>
    public int DataSegmentImageOffset => DataSegment * 16;

    /// <summary>
    ///     The DGROUP paragraph an image's entry point loads: the image must open with
    ///     <c>mov dx, imm16</c> (<c>BA lo hi</c>) at CS:IP 0000:0000 and that immediate must be a
    ///     relocated word (relocation 0000:0001), as all three retail builds are. Null otherwise.
    /// </summary>
    public static ushort? ReadDataSegment(ArenaExeLoadImage exe)
    {
        ArgumentNullException.ThrowIfNull(exe);
        var image = exe.Image;
        if (exe.EntryImageOffset != 0 || image.Length < 3 || image[0] != 0xBA
            || !exe.Relocations.Contains(new ArenaExeRelocation(0, 1)))
        {
            return null;
        }

        return (ushort)(image[1] | (image[2] << 8));
    }

    /// <summary>
    ///     The known build an image is, matched on its load-image length and its DGROUP paragraph.
    ///     Null for any other executable: a build that has not been measured is refused, never
    ///     read at a guessed offset.
    /// </summary>
    public static ArenaGenerationBuild? Identify(ArenaExeLoadImage exe)
    {
        ArgumentNullException.ThrowIfNull(exe);
        var dataSegment = ReadDataSegment(exe);
        return dataSegment is null
            ? null
            : Known.FirstOrDefault(b => b.ImageLength == exe.Image.Length && b.DataSegment == dataSegment);
    }
}
