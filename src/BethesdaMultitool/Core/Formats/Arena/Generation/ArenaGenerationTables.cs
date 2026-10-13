using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace BethesdaMultitool.Core.Formats.Arena.Generation;

/// <summary>The game's city type byte (location record +0x25): 0 city-state, 1 town, 2 village.</summary>
internal enum ArenaCityType
{
    /// <summary>Locals 0-7.</summary>
    CityState = 0,

    /// <summary>Locals 8-15.</summary>
    Town = 1,

    /// <summary>Locals 16-31.</summary>
    Village = 2
}

/// <summary>A skeleton start position: the column and row of the first block's top-left voxel.</summary>
internal readonly record struct ArenaStartPosition(int Column, int Row);

/// <summary>One entry of the block type table (v1.07 DGROUP:3731): a draw at or below the threshold picks the type.</summary>
internal readonly record struct ArenaBlockThreshold(ushort Threshold, int BlockType);

/// <summary>One weighted wilderness list (v1.07 DGROUP:3900): its weight and the block numbers it draws from.</summary>
internal sealed record ArenaWildernessBlockList(ushort Weight, IReadOnlyList<byte> Blocks);

/// <summary>
///     One skeleton family as 1194:3D05 selects it: a city type, inland or coastal, a name format
///     with one <c>%d</c>, and one start position per skeleton (the family's count is the number of
///     skeletons, the <c>mov cx, n</c> of its branch).
/// </summary>
internal sealed record ArenaCityTemplateFamily(
    ArenaCityType Type,
    bool Coastal,
    string NameFormat,
    IReadOnlyList<ArenaStartPosition> StartPositions)
{
    /// <summary>Skeletons in the family.</summary>
    public int Count => StartPositions.Count;

    /// <summary>The skeleton name for a zero-based template index (1194:3BDF formats index + 1).</summary>
    public string SkeletonName(int index)
    {
        return ArenaGenerationTables.FormatNumber(NameFormat, index + 1);
    }
}

/// <summary>
///     The building name pools (v1.07 segment 3276 from 3276:3CB6): nine runs of NUL-terminated
///     strings, back to back, which the name composers walk with 0000:5585 (skip N strings).
/// </summary>
internal sealed record ArenaBuildingNamePools(
    IReadOnlyList<string> TavernPrefixes,
    IReadOnlyList<string> TavernSuffixesCoastal,
    IReadOnlyList<string> TavernSuffixesInland,
    IReadOnlyList<string> TemplePrefixes,
    IReadOnlyList<IReadOnlyList<string>> TempleSuffixes,
    IReadOnlyList<string> EquipmentPrefixes,
    IReadOnlyList<string> EquipmentSuffixes);

/// <summary>
///     The tables Arena's city and wilderness generation reads from the executable, taken from the
///     unpacked load image of a known build (<see cref="ArenaGenerationBuild" />) and validated table
///     by table. Nothing here is game data compiled into this program: every string and number is
///     read from the user's executable at run time.
///     <para>
///         Counts that are code immediates rather than data (the skeleton family sizes, the coastal
///         list length, the name pool sizes) are constants of the routines that use them and are
///         cited where they are declared. A table that fails its anchor or structure check refuses
///         the whole image with <see cref="InvalidDataException" />; an executable that is not a
///         measured build is refused with <see cref="NotSupportedException" />.
///     </para>
/// </summary>
internal sealed class ArenaGenerationTables
{
    /// <summary>Coastal location ids (1194:3D16 <c>mov cx, 0x3a</c>; also 1194:E580).</summary>
    public const int CoastalIdCount = 0x3A;

    /// <summary>Reserved-block lists the game can select: inland index 0-4, coastal index 5-7 (1194:3BCA adds 5).</summary>
    public const int ReservedListCount = 8;

    /// <summary>Block types: eq mg nb tp tv ts bs in the retail order (plan cell = type + 2).</summary>
    public const int BlockTypeCount = 7;

    /// <summary>City .INF names: four weathers for each of three climate groups (0000:0896).</summary>
    public const int CityInfCount = 12;

    /// <summary>Wilderness .INF names: three weathers for each of three climate groups.</summary>
    public const int WildernessInfCount = 9;

    /// <summary>Bytes per .INF name slot (the selector scales its index by 8).</summary>
    public const int InfNameSlotLength = 8;

    /// <summary>TERRAIN.IMG values, one per climate (1194:32BB scans 7; DGROUP:1926 is the water value, index 6).</summary>
    public const int ClimateCount = 7;

    /// <summary>City quarters (217B:02DE <c>mov cx, 4</c>).</summary>
    public const int QuarterCount = 4;

    /// <summary>Interior name prefixes (palace through tower; 0000:506D indexes up to 10).</summary>
    public const int InteriorPrefixCount = 11;

    /// <summary>Tavern prefixes and each suffix list (1194:3FD7 <c>mov bx, 0x17</c>, 1194:3FDA <c>mov dx, 0x17</c>).</summary>
    public const int TavernPoolSize = 23;

    /// <summary>Temple prefixes (the temple pass draws <c>r % 3</c>).</summary>
    public const int TemplePrefixCount = 3;

    /// <summary>Equipment prefixes (1194:3FFD <c>mov bx, 0x14</c>).</summary>
    public const int EquipmentPrefixCount = 20;

    /// <summary>Equipment suffixes (1194:4000 <c>mov dx, 0xa</c>).</summary>
    public const int EquipmentSuffixCount = 10;

    /// <summary>Temple suffix list sizes by prefix (1194:412C..413C: 5, 9 and 10).</summary>
    public static IReadOnlyList<int> TempleSuffixCounts { get; } = [5, 9, 10];

    /// <summary>
    ///     The <c>%ct</c> words as stored (v1.07 DGROUP:8A1B): one per city type (0 city-state, 1 town, 2 village)
    ///     and two more the list holds after them (a second village word and a dungeon word).
    /// </summary>
    public const int CityTypeWordCount = 5;

    /// <summary>Per-race list counts the name generator reads (v1.07 DGROUP:3985, eight bytes): races 0-7.</summary>
    public const int NameGeneratorRaceCount = 8;

    /// <summary>
    ///     The six skeleton families in DGROUP order (town, townw, village, villagw, city, cityw):
    ///     type, coastal, and the count each 1194:3D05 branch loads into CX (3D52 5, 3D5D 2, 3D6F 5,
    ///     3D7A 2, 3D31 5, 3D3C 3). The format strings and start tables are laid out in this order.
    /// </summary>
    private static readonly (ArenaCityType Type, bool Coastal, int Count)[] FamilyLayout =
    [
        (ArenaCityType.Town, false, 5),
        (ArenaCityType.Town, true, 2),
        (ArenaCityType.Village, false, 5),
        (ArenaCityType.Village, true, 2),
        (ArenaCityType.CityState, false, 5),
        (ArenaCityType.CityState, true, 3)
    ];

    /// <summary>Block table layout relative to <see cref="ArenaGenerationBuild.BlockTables" />, read off 1194:03A2 and 1194:0354.</summary>
    private const int TwoDigitTemplateOffset = 0x0E;

    private const int OneDigitTemplateOffset = 0x1A;
    private const int BlockCodesOffset = 0x25;
    private const int ThresholdsOffset = 0x33;
    private const int MaxThresholds = 16;

    /// <summary>
    ///     Name generator layout relative to <see cref="ArenaGenerationBuild.NameGenerator" />: the file name's
    ///     terminator, the race list counts (v1.07 DGROUP:3985 = 3978 + 0x0D) and the race-2 suffix (v1.07
    ///     DGROUP:398D = 3978 + 0x15), as 1194:080B addresses them; the same layout in all three builds.
    /// </summary>
    private const int NameFileTerminatorOffset = 0x0C;

    private const int RaceListCountsOffset = 0x0D;
    private const int NordSuffixOffset = 0x15;

    private readonly HashSet<int> _coastal;
    private readonly ArenaCityTemplateFamily[] _families;

    private ArenaGenerationTables(
        ArenaGenerationBuild build,
        HashSet<int> coastal,
        ArenaCityTemplateFamily[] families,
        string imperialSkeleton,
        string dungeonNameExtension,
        ushort imperialStartWord,
        IReadOnlyList<IReadOnlyList<int>> reservedLists,
        IReadOnlyList<ushort> blockVariations,
        IReadOnlyList<string> blockCodes,
        string blockTemplateTwoDigit,
        string blockTemplateOneDigit,
        IReadOnlyList<ArenaBlockThreshold> blockThresholds,
        IReadOnlyList<string> cityInfNames,
        IReadOnlyList<string> wildernessInfNames,
        IReadOnlyList<byte> climateValues,
        IReadOnlyList<ArenaWildernessBlockList> wildernessLists,
        string wildernessChunkTemplate,
        IReadOnlyList<ushort> quarterOffsets,
        string interiorNameFormat,
        IReadOnlyList<string> interiorPrefixes,
        ArenaBuildingNamePools namePools,
        ArenaNameGeneratorTables nameGenerator,
        IReadOnlyList<string> cityTypeWords,
        string imperialPalaceLevel)
    {
        Build = build;
        _coastal = coastal;
        _families = families;
        ImperialSkeleton = imperialSkeleton;
        DungeonNameExtension = dungeonNameExtension;
        ImperialStartWord = imperialStartWord;
        ReservedLists = reservedLists;
        BlockVariations = blockVariations;
        BlockCodes = blockCodes;
        BlockTemplateTwoDigit = blockTemplateTwoDigit;
        BlockTemplateOneDigit = blockTemplateOneDigit;
        BlockThresholds = blockThresholds;
        CityInfNames = cityInfNames;
        WildernessInfNames = wildernessInfNames;
        ClimateValues = climateValues;
        WildernessLists = wildernessLists;
        WildernessChunkTemplate = wildernessChunkTemplate;
        QuarterOffsets = quarterOffsets;
        InteriorNameFormat = interiorNameFormat;
        InteriorPrefixes = interiorPrefixes;
        NamePools = namePools;
        NameGenerator = nameGenerator;
        CityTypeWords = cityTypeWords;
        ImperialPalaceLevel = imperialPalaceLevel;
    }

    /// <summary>The build the tables were read from.</summary>
    public ArenaGenerationBuild Build { get; }

    /// <summary>The six skeleton families in DGROUP order (town, townw, village, villagw, city, cityw).</summary>
    public IReadOnlyList<ArenaCityTemplateFamily> Families => _families;

    /// <summary>The Imperial City skeleton (v1.07 DGROUP:48BB, 1194:3D84 <c>mov si, 0x48bb</c>).</summary>
    public string ImperialSkeleton { get; }

    /// <summary>
    ///     The extension 1194:3B7B appends to a dungeon's eight seed digits (v1.07 DGROUP:4866, the
    ///     string right after the six template formats).
    /// </summary>
    public string DungeonNameExtension { get; }

    /// <summary>
    ///     The Imperial City's start word. 1194:3D84 returns a start table pointer of 0, so 1194:3BE9
    ///     reads DGROUP:0000 and DGROUP:0001 as (column, row): the two bytes at the start of the data
    ///     segment, whatever they are (0x42, 0x65 in all three retail builds, giving 0x6584).
    ///     Nothing uses it: the Imperial City has no block plan.
    /// </summary>
    public ushort ImperialStartWord { get; }

    /// <summary>
    ///     Reserved-block lists 0-7 (v1.07 DGROUP:48C8, after the Imperial name): list k starts after
    ///     k NUL terminators (0000:5585), each entry a plan cell index (1194:3CD3 increments it).
    /// </summary>
    public IReadOnlyList<IReadOnlyList<int>> ReservedLists { get; }

    /// <summary>Variations per block type (v1.07 DGROUP:36FE; 1194:03CD <c>div word [si + 0x36fe]</c>).</summary>
    public IReadOnlyList<ushort> BlockVariations { get; }

    /// <summary>Two-letter block codes per type (v1.07 DGROUP:3723; 1194:03AB).</summary>
    public IReadOnlyList<string> BlockCodes { get; }

    /// <summary>The block name template for a variation above 9 (v1.07 DGROUP:370C), before 1194:03A2 patches it.</summary>
    public string BlockTemplateTwoDigit { get; }

    /// <summary>The block name template for a variation of 9 or less (v1.07 DGROUP:3718).</summary>
    public string BlockTemplateOneDigit { get; }

    /// <summary>The block type thresholds, ascending, ending at 0xFFFF (v1.07 DGROUP:3731).</summary>
    public IReadOnlyList<ArenaBlockThreshold> BlockThresholds { get; }

    /// <summary>The twelve city .INF names (v1.07 DGROUP:3C98).</summary>
    public IReadOnlyList<string> CityInfNames { get; }

    /// <summary>The nine wilderness .INF names (v1.07 DGROUP:3CF8).</summary>
    public IReadOnlyList<string> WildernessInfNames { get; }

    /// <summary>The TERRAIN.IMG value of each climate (v1.07 DGROUP:1920); index 6 is water.</summary>
    public IReadOnlyList<byte> ClimateValues { get; }

    /// <summary>The weighted wilderness block lists (v1.07 DGROUP:3900), in walk order.</summary>
    public IReadOnlyList<ArenaWildernessBlockList> WildernessLists { get; }

    /// <summary>The wilderness chunk name template as stored (v1.07 DGROUP:3889); digits at +4..+6.</summary>
    public string WildernessChunkTemplate { get; }

    /// <summary>The four city-quarter BYTE offsets into a 128x128 plane (v1.07 DGROUP:3963).</summary>
    public IReadOnlyList<ushort> QuarterOffsets { get; }

    /// <summary>The interior name format (v1.07 DGROUP:871C).</summary>
    public string InteriorNameFormat { get; }

    /// <summary>The interior name prefixes, menu type 1 first (v1.07 DGROUP:876E).</summary>
    public IReadOnlyList<string> InteriorPrefixes { get; }

    /// <summary>The building name pools.</summary>
    public ArenaBuildingNamePools NamePools { get; }

    /// <summary>The name generator's file name, per-race list counts and race-2 suffix (v1.07 DGROUP:3978).</summary>
    public ArenaNameGeneratorTables NameGenerator { get; }

    /// <summary>The <c>%ct</c> words, city type first, lower case as stored (v1.07 DGROUP:8A1B).</summary>
    public IReadOnlyList<string> CityTypeWords { get; }

    /// <summary>
    ///     The level the Imperial City's palace gate requests at main-quest stage 8, <c>imppal.mif</c> (v1.07
    ///     DGROUP:88C5; <see cref="ArenaCityDoors.ImperialPalaceNote" />).
    /// </summary>
    public string ImperialPalaceLevel { get; }

    /// <summary>Whether a location id byte is in the coastal list (1194:3D1B <c>repne scasb</c>).</summary>
    public bool IsCoastal(int locationIdByte)
    {
        return _coastal.Contains(locationIdByte & 0xFF);
    }

    /// <summary>The skeleton family for a city type and coast.</summary>
    public ArenaCityTemplateFamily Family(ArenaCityType type, bool coastal)
    {
        return _families.First(f => f.Type == type && f.Coastal == coastal);
    }

    /// <summary>The name of wilderness chunk <paramref name="number" /> (217B:0199..01BA writes three decimal digits).</summary>
    public string WildernessChunkName(int number)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(number);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(number, 999);
        var chars = WildernessChunkTemplate.ToCharArray();
        chars[4] = (char)('0' + number / 100);
        chars[5] = (char)('0' + number / 10 % 10);
        chars[6] = (char)('0' + number % 10);
        return new string(chars);
    }

    /// <summary>
    ///     Reads and validates every generation table of a known build.
    /// </summary>
    /// <exception cref="NotSupportedException">The executable is not a measured build.</exception>
    /// <exception cref="InvalidDataException">A table fails its anchor or structure check.</exception>
    public static ArenaGenerationTables Read(ArenaExeLoadImage exe)
    {
        ArgumentNullException.ThrowIfNull(exe);
        var build = ArenaGenerationBuild.Identify(exe)
                    ?? throw new NotSupportedException(
                        $"Unknown Arena executable build (load image {exe.Image.Length:N0} bytes, DGROUP "
                        + $"{ArenaGenerationBuild.ReadDataSegment(exe)?.ToString("X4", CultureInfo.InvariantCulture) ?? "not found"}). Known builds: "
                        + string.Join(", ", ArenaGenerationBuild.Known.Select(b => $"{b.Name} ({b.ImageLength:N0} bytes)"))
                        + ".");
        return Read(exe.Image, build);
    }

    /// <summary>Reads the tables of <paramref name="build" /> from a load image (see <see cref="Read(ArenaExeLoadImage)" />).</summary>
    internal static ArenaGenerationTables Read(byte[] image, ArenaGenerationBuild build)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(build);
        var reader = new TableReader(image, build);

        var coastal = reader.ReadCoastalIds();
        var (families, extension) = reader.ReadFamilies();
        var (imperial, reserved) = reader.ReadImperialAndReserved();
        var imperialStart = (ushort)(reader.DataByte(0) * 2 + (reader.DataByte(1) << 8));
        var (variations, codes, twoDigit, oneDigit, thresholds) = reader.ReadBlockTables();
        var cityInfs = reader.ReadInfNames(build.CityInfNames, CityInfCount, "city .INF names");
        var wildInfs = reader.ReadInfNames(build.WildernessInfNames, WildernessInfCount, "wilderness .INF names");
        var climates = reader.ReadClimateValues();
        var lists = reader.ReadWildernessLists();
        var chunkTemplate = reader.ReadChunkTemplate();
        var quarters = reader.ReadQuarterOffsets();
        var (format, prefixes) = reader.ReadInteriorNames();
        var pools = reader.ReadNamePools();
        var nameGenerator = reader.ReadNameGeneratorTables();
        var cityTypeWords = reader.ReadCityTypeWords();
        var imperialPalace = reader.ReadImperialPalaceLevel();

        return new ArenaGenerationTables(build, coastal, families, imperial, extension, imperialStart, reserved, variations, codes,
            twoDigit, oneDigit, thresholds, cityInfs, wildInfs, climates, lists, chunkTemplate, quarters, format,
            prefixes, pools, nameGenerator, cityTypeWords, imperialPalace);
    }

    /// <summary>
    ///     Replaces the single <c>%d</c> of a format read from the executable with a decimal number,
    ///     the way the game's <c>sprintf</c> does for the values generation passes (small and
    ///     non-negative).
    /// </summary>
    internal static string FormatNumber(string format, int value)
    {
        var at = format.IndexOf("%d", StringComparison.Ordinal);
        return format[..at] + value.ToString(CultureInfo.InvariantCulture) + format[(at + 2)..];
    }

    /// <summary>Reads the tables of one build, refusing on the first table that fails validation.</summary>
    private sealed class TableReader
    {
        private readonly ArenaGenerationBuild _build;
        private readonly byte[] _image;
        private readonly int _data;

        public TableReader(byte[] image, ArenaGenerationBuild build)
        {
            if (image.Length != build.ImageLength)
            {
                throw new NotSupportedException(
                    $"The load image is {image.Length:N0} bytes; {build.Name} is {build.ImageLength:N0}.");
            }

            _image = image;
            _build = build;
            _data = build.DataSegmentImageOffset;
        }

        public byte DataByte(int offset)
        {
            return _image[_data + offset];
        }

        public HashSet<int> ReadCoastalIds()
        {
            // The list ends exactly where the template formats begin (both builds' code addresses
            // agree: 0x47E2 + 0x3A = 0x481C), and it is strictly ascending.
            if (_build.CoastalIds + CoastalIdCount != _build.TemplateFormats)
            {
                throw Fail("coastal ids", "the list does not end where the template formats begin");
            }

            var ids = new HashSet<int>();
            var previous = -1;
            for (var i = 0; i < CoastalIdCount; i++)
            {
                int id = DataByte(_build.CoastalIds + i);
                if (id <= previous)
                {
                    throw Fail("coastal ids", $"entry {i} ({id}) is not above the one before it");
                }

                ids.Add(id);
                previous = id;
            }

            return ids;
        }

        public (ArenaCityTemplateFamily[] Families, string DungeonExtension) ReadFamilies()
        {
            var formats = ReadStrings(_data + _build.TemplateFormats, FamilyLayout.Length + 1, "template formats");
            var extension = formats[^1];
            if (extension.Length < 2 || extension[0] != '.' || !IsFileNameText(extension))
            {
                throw Fail("template formats", $"the dungeon extension after the formats is '{extension}'");
            }

            if (formats[0] != "town%d.mif")
            {
                throw Fail("template formats", $"the first format is '{formats[0]}', not the town format");
            }

            foreach (var format in formats[..^1])
            {
                if (CountOf(format, "%d") != 1 || format.Count(c => c == '%') != 1 || !IsFileNameText(format.Replace("%d", "0", StringComparison.Ordinal)))
                {
                    throw Fail("template formats", $"'{format}' is not a file name with one %d");
                }
            }

            var families = new ArenaCityTemplateFamily[FamilyLayout.Length];
            var at = _build.StartPositions;
            for (var f = 0; f < FamilyLayout.Length; f++)
            {
                var (type, coastal, count) = FamilyLayout[f];
                var dimension = 6 - (int)type;
                var positions = new ArenaStartPosition[count];
                for (var i = 0; i < count; i++)
                {
                    var column = DataByte(at);
                    var row = DataByte(at + 1);
                    at += 2;

                    // Every block of the plan must land inside the 128x128 planes.
                    if (column + 20 * dimension > 128 || row + 20 * dimension > 128)
                    {
                        throw Fail("start positions", $"({column}, {row}) puts a {dimension}x{dimension} plan off the map");
                    }

                    positions[i] = new ArenaStartPosition(column, row);
                }

                families[f] = new ArenaCityTemplateFamily(type, coastal, formats[f], positions);
            }

            if (at != _build.ImperialTemplate)
            {
                throw Fail("start positions", "the tables do not end where the Imperial template begins");
            }

            return (families, extension);
        }

        public (string Imperial, IReadOnlyList<IReadOnlyList<int>> Reserved) ReadImperialAndReserved()
        {
            var imperial = ReadString(_data + _build.ImperialTemplate, "Imperial template", out var next);
            if (imperial != "imperial.mif")
            {
                throw Fail("Imperial template", $"found '{imperial}'");
            }

            var lists = new List<IReadOnlyList<int>>(ReservedListCount);
            for (var k = 0; k < ReservedListCount; k++)
            {
                var cells = new List<int>();
                while (_image[next] != 0)
                {
                    if (_image[next] >= ArenaCityPlanner.MaxPlanCells)
                    {
                        throw Fail("reserved blocks", $"list {k} names cell {_image[next]}, outside the 36-cell plan");
                    }

                    cells.Add(_image[next]);
                    next++;
                }

                next++;
                lists.Add(cells);
            }

            return (imperial, lists);
        }

        public (IReadOnlyList<ushort> Variations, IReadOnlyList<string> Codes, string TwoDigit, string OneDigit,
            IReadOnlyList<ArenaBlockThreshold> Thresholds) ReadBlockTables()
        {
            var at = _data + _build.BlockTables;
            var variations = new ushort[BlockTypeCount];
            for (var i = 0; i < BlockTypeCount; i++)
            {
                variations[i] = BinaryPrimitives.ReadUInt16LittleEndian(_image.AsSpan(at + i * 2));
                if (variations[i] is 0 or > 99)
                {
                    throw Fail("block variations", $"type {i} declares {variations[i]} variations");
                }
            }

            var twoDigit = ReadString(at + TwoDigitTemplateOffset, "block templates", out var afterTwo);
            var oneDigit = ReadString(at + OneDigitTemplateOffset, "block templates", out var afterOne);

            // The templates sit back to back before the codes, and the bytes 1194:03A2 does not
            // patch (the infix at +2..+3 and the tail after the rotation) must agree between them.
            if (afterTwo != at + OneDigitTemplateOffset || afterOne != at + BlockCodesOffset
                || twoDigit.Length != 11 || oneDigit.Length != 10
                || !twoDigit.AsSpan(2, 2).SequenceEqual(oneDigit.AsSpan(2, 2))
                || !twoDigit.AsSpan(7).SequenceEqual(oneDigit.AsSpan(6)))
            {
                throw Fail("block templates", $"'{twoDigit}' and '{oneDigit}' are not the block name templates");
            }

            var codes = new string[BlockTypeCount];
            for (var i = 0; i < BlockTypeCount; i++)
            {
                var a = (char)_image[at + BlockCodesOffset + i * 2];
                var b = (char)_image[at + BlockCodesOffset + i * 2 + 1];
                if (a is < 'a' or > 'z' || b is < 'a' or > 'z')
                {
                    throw Fail("block codes", $"code {i} is not two lower-case letters");
                }

                codes[i] = $"{a}{b}";
            }

            if (codes.Distinct(StringComparer.Ordinal).Count() != BlockTypeCount)
            {
                throw Fail("block codes", "two types share a code");
            }

            var thresholds = new List<ArenaBlockThreshold>();
            var cursor = at + ThresholdsOffset;
            var last = -1;
            while (true)
            {
                var threshold = BinaryPrimitives.ReadUInt16LittleEndian(_image.AsSpan(cursor));
                int type = _image[cursor + 2];
                if (threshold <= last || type >= BlockTypeCount || thresholds.Count >= MaxThresholds)
                {
                    throw Fail("block thresholds", $"entry {thresholds.Count} ({threshold:X4}, {type}) is out of order or range");
                }

                thresholds.Add(new ArenaBlockThreshold(threshold, type));
                last = threshold;
                cursor += 3;
                if (threshold == 0xFFFF)
                {
                    break;
                }
            }

            return (variations, codes, twoDigit, oneDigit, thresholds);
        }

        public string[] ReadInfNames(int offset, int count, string what)
        {
            var names = new string[count];
            for (var i = 0; i < count; i++)
            {
                var slot = _data + offset + i * InfNameSlotLength;
                var name = ReadString(slot, what, out var next);
                if (next > slot + InfNameSlotLength || !name.EndsWith(".inf", StringComparison.OrdinalIgnoreCase)
                    || !IsFileNameText(name))
                {
                    throw Fail(what, $"slot {i} holds '{name}'");
                }

                names[i] = name;
            }

            return names;
        }

        public byte[] ReadClimateValues()
        {
            var values = _image.AsSpan(_data + _build.ClimateValues, ClimateCount).ToArray();
            if (values.Distinct().Count() != ClimateCount)
            {
                throw Fail("climate values", "two climates share a TERRAIN.IMG value");
            }

            return values;
        }

        public List<ArenaWildernessBlockList> ReadWildernessLists()
        {
            // The entries run until the first list begins: 217B:0506 walks (weight, pointer)
            // pairs and the lists follow the pairs (v1.07 0x3900 + 5 x 4 = 0x3914).
            var firstList = BinaryPrimitives.ReadUInt16LittleEndian(_image.AsSpan(_data + _build.WildernessWeights + 2));
            var span = firstList - _build.WildernessWeights;
            if (span <= 0 || span % 4 != 0 || span / 4 > 16)
            {
                throw Fail("wilderness weights", $"the first list pointer {firstList:X4} does not follow the table");
            }

            var lists = new List<ArenaWildernessBlockList>(span / 4);
            long total = 0;
            for (var i = 0; i < span / 4; i++)
            {
                var entry = _data + _build.WildernessWeights + i * 4;
                var weight = BinaryPrimitives.ReadUInt16LittleEndian(_image.AsSpan(entry));
                var pointer = BinaryPrimitives.ReadUInt16LittleEndian(_image.AsSpan(entry + 2));
                var count = _image[_data + pointer];
                if (weight == 0 || count == 0 || pointer < firstList)
                {
                    throw Fail("wilderness weights", $"entry {i} (weight {weight}, list {pointer:X4}) is empty or misplaced");
                }

                lists.Add(new ArenaWildernessBlockList(weight, _image.AsSpan(_data + pointer + 1, count).ToArray()));
                total += weight;
            }

            // Any 16-bit draw must stop inside the table (217B:050E 'sub ax, [si]; jb').
            if (total <= 0xFFFF)
            {
                throw Fail("wilderness weights", $"the weights sum to {total}, so a draw could walk off the table");
            }

            return lists;
        }

        public string ReadChunkTemplate()
        {
            var name = ReadString(_data + _build.WildernessChunkName, "wilderness chunk name", out _);
            if (name.Length < 8 || !char.IsAsciiDigit(name[4]) || !char.IsAsciiDigit(name[5]) || !char.IsAsciiDigit(name[6])
                || !IsFileNameText(name))
            {
                throw Fail("wilderness chunk name", $"found '{name}'");
            }

            return name;
        }

        public ushort[] ReadQuarterOffsets()
        {
            var offsets = new ushort[QuarterCount];
            for (var i = 0; i < QuarterCount; i++)
            {
                offsets[i] = BinaryPrimitives.ReadUInt16LittleEndian(_image.AsSpan(_data + _build.QuarterOffsets + i * 2));

                // A quarter is 64 rows of 64 words at a 128-word pitch; it must fit in the plane.
                if (offsets[i] % 2 != 0 || offsets[i] / 2 + 63 * 128 + 63 >= 0x4000)
                {
                    throw Fail("quarter offsets", $"quarter {i} at {offsets[i]:X4} does not fit a 128x128 plane");
                }
            }

            if (offsets.Distinct().Count() != QuarterCount)
            {
                throw Fail("quarter offsets", "two quarters share an offset");
            }

            return offsets;
        }

        public (string Format, IReadOnlyList<string> Prefixes) ReadInteriorNames()
        {
            var format = ReadString(_data + _build.InteriorNameFormat, "interior name format", out _);
            if (!format.StartsWith("%s%d", StringComparison.Ordinal) || format.Count(c => c == '%') != 2)
            {
                throw Fail("interior name format", $"found '{format}'");
            }

            var prefixes = ReadStrings(_data + _build.InteriorPrefixes, InteriorPrefixCount, "interior prefixes");
            if (prefixes[0] != "palace")
            {
                throw Fail("interior prefixes", $"the first prefix is '{prefixes[0]}'");
            }

            return (format, prefixes);
        }

        public ArenaBuildingNamePools ReadNamePools()
        {
            var at = _build.NamePoolsImageOffset;
            var tavernPrefixes = ReadRun(ref at, TavernPoolSize);
            if (tavernPrefixes[0] != "Green")
            {
                throw Fail("building name pools", $"the first tavern prefix is '{tavernPrefixes[0]}'");
            }

            var coastal = ReadRun(ref at, TavernPoolSize);
            var inland = ReadRun(ref at, TavernPoolSize);
            var templePrefixes = ReadRun(ref at, TemplePrefixCount);
            var templeSuffixes = TempleSuffixCounts.Select(n => (IReadOnlyList<string>)ReadRun(ref at, n)).ToList();
            var equipmentPrefixes = ReadRun(ref at, EquipmentPrefixCount);
            var equipmentSuffixes = ReadRun(ref at, EquipmentSuffixCount);
            return new ArenaBuildingNamePools(tavernPrefixes, coastal, inland, templePrefixes, templeSuffixes,
                equipmentPrefixes, equipmentSuffixes);
        }

        /// <summary>
        ///     The name generator's tables: the NUL-terminated file name ending right before the race list counts, the
        ///     eight counts, and the race-2 suffix. The counts are the cursor steps 1194:080B takes between races: each
        ///     must cover the lists its race's branch reads (<see cref="ArenaNameGenerator.ListsRead" />) and together
        ///     they must reach the first Imperial list, 0x2F (the skip 1194:086E takes for races 8 and up).
        /// </summary>
        public ArenaNameGeneratorTables ReadNameGeneratorTables()
        {
            var at = _data + _build.NameGenerator;
            var fileName = ReadString(at, "name generator", out var next);
            if (next != at + NameFileTerminatorOffset + 1 || !IsFileNameText(fileName)
                || !fileName.EndsWith(".dat", StringComparison.OrdinalIgnoreCase))
            {
                throw Fail("name generator", $"the file name is '{fileName}'");
            }

            var counts = _image.AsSpan(at + RaceListCountsOffset, NameGeneratorRaceCount).ToArray();
            var sum = 0;
            for (var race = 0; race < counts.Length; race++)
            {
                if (counts[race] < ArenaNameGenerator.ListsRead(race))
                {
                    throw Fail("name generator", $"race {race} spans {counts[race]} lists, fewer than its branch reads");
                }

                sum += counts[race];
            }

            if (sum != ArenaNameGenerator.FirstImperialList)
            {
                throw Fail("name generator",
                    $"the race list counts sum to {sum}, not the Imperial cursor {ArenaNameGenerator.FirstImperialList}");
            }

            var suffix = ReadString(at + NordSuffixOffset, "name generator", out _);
            if (suffix.Length == 0 || !suffix.All(char.IsAsciiLetterLower))
            {
                throw Fail("name generator", $"the race-2 suffix is '{suffix}'");
            }

            return new ArenaNameGeneratorTables(fileName, counts, suffix);
        }

        /// <summary>The <c>%ct</c> words: five non-empty runs of lower-case letters and hyphens, back to back.</summary>
        public string[] ReadCityTypeWords()
        {
            var words = ReadStrings(_data + _build.CityTypeWords, CityTypeWordCount, "city type words");
            if (words.Any(word => !word.All(c => char.IsAsciiLetterLower(c) || c == '-')))
            {
                throw Fail("city type words", "a word is not lower-case text");
            }

            return words;
        }

        /// <summary>The Imperial palace level: a .MIF file name.</summary>
        public string ReadImperialPalaceLevel()
        {
            var name = ReadString(_data + _build.ImperialPalaceLevel, "Imperial palace level", out _);
            if (!IsFileNameText(name) || !name.EndsWith(".mif", StringComparison.OrdinalIgnoreCase))
            {
                throw Fail("Imperial palace level", $"found '{name}'");
            }

            return name;
        }

        private string[] ReadRun(ref int at, int count)
        {
            var strings = new string[count];
            for (var i = 0; i < count; i++)
            {
                strings[i] = ReadString(at, "building name pools", out at);
                if (strings[i].Length == 0 || strings[i].Any(c => c is < ' ' or > '~'))
                {
                    throw Fail("building name pools", $"entry {i} of a pool is not printable text");
                }
            }

            return strings;
        }

        private string[] ReadStrings(int at, int count, string what)
        {
            var strings = new string[count];
            for (var i = 0; i < count; i++)
            {
                strings[i] = ReadString(at, what, out at);
                if (strings[i].Length == 0)
                {
                    throw Fail(what, $"entry {i} is empty");
                }
            }

            return strings;
        }

        private string ReadString(int at, string what, out int next)
        {
            var end = Array.IndexOf(_image, (byte)0, at, Math.Min(256, _image.Length - at));
            if (end < 0)
            {
                throw Fail(what, $"no terminator within 256 bytes of image offset {at:X5}");
            }

            next = end + 1;
            return Encoding.Latin1.GetString(_image, at, end - at);
        }

        private static bool IsFileNameText(string text)
        {
            return text.Length > 0 && text.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '$');
        }

        private static int CountOf(string text, string token)
        {
            var count = 0;
            for (var i = text.IndexOf(token, StringComparison.Ordinal); i >= 0; i = text.IndexOf(token, i + token.Length, StringComparison.Ordinal))
            {
                count++;
            }

            return count;
        }

        private InvalidDataException Fail(string table, string detail)
        {
            return new InvalidDataException($"{_build.Name}: the {table} table failed validation ({detail}).");
        }
    }
}
