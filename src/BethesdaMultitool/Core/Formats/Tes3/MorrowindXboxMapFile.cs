using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Tes3;

/// <summary>
///     The Xbox Morrowind's baked maps, <c>Data Files\Morrowind.esm.map</c> on the 2002 disc and on the Game of the
///     Year disc (no PC build ships one). Little-endian, in TES3 records: a TES3 record, then one CMAP record per cell
///     of the master beside it (2,538 on the 2002 disc, 2,887 on the Game of the Year disc), exteriors first, and one
///     XMAP record, the world map, among them (after the first interior's CMAP on both discs).
///     <para>
///         A CMAP's first HEDR (84 bytes) holds the interior flag (byte 0), the name (bytes 1 to 64, zero padded,
///         Windows-1252: the cell's name, or an unnamed exterior's region name) and, at 68, two int32 and two float32.
///         An exterior (flag 0) stores its grid X and Y in the ints and its south-west corner, the grid times 8,192, in
///         the floats (Y up to 1/128 lower), then one DATA. An interior (flag 1) stores two tile counts, north then
///         east, and two zero floats; then per tile a HEDR (flag 0, no name, the same two counts, and the tile's
///         south-west corner) and a DATA. On the cell's axes, turned by the z rotation n of its NorthMarker (east =
///         (cos -n, sin -n), north = (sin n, cos n); no turn without one), tile k lies k / north tiles east and k mod
///         north tiles north of tile 0, 8,192 units a tile: 54 of 54 interiors of several tiles on the 2002 disc and
///         100 of 100 on the Game of the Year disc, none with the counts swapped. Every DATA is one 256 x 256 DXT1
///         picture, 32,768 bytes, its blocks in rows (not swizzled), of the 8,192 units east and north of its corner on
///         those axes, row 0 north and column 0 west: in the exteriors with ten or more placed houses, the houses fall
///         on brighter pixels (their roofs) as stored than mirrored or turned in 21 of 23 on the 2002 disc and 16 of 24
///         on the Game of the Year disc; in the interiors of one tile with ten or more placed objects on the picture,
///         the objects do so in 974 of 1,058 and 1,086 of 1,199 (taking the stored point as the tile's middle instead:
///         638 of 1,019). No block uses DXT1's transparent index. The XMAP holds MAPH, two int32 (the side, 512, and 9,
///         not read), and MAPD, the world picture as side x side RGB triples, row 0 north.
///     </para>
/// </summary>
internal sealed class MorrowindXboxMapFile
{
    internal const string FileName = "Morrowind.esm.map";
    internal const int MaximumSourceBytes = 256 * 1024 * 1024;

    /// <summary>The side of a cell's or a tile's picture, in pixels.</summary>
    public const int TileSide = 256;

    /// <summary>The bytes of one DXT1 picture of <see cref="TileSide" /> pixels a side.</summary>
    public const int TileBytes = TileSide * TileSide / 2;

    private const int RecordHeaderLength = 16;
    private const int SubrecordHeaderLength = 8;
    private const int CellHeaderLength = 84;
    private const int NameOffset = 1;
    private const int NameLength = 64;
    private const int CountsOffset = 68;
    private const int MaximumTiles = 64;
    private const int MaximumWorldSide = 4096;

    private MorrowindXboxMapFile(IReadOnlyList<MorrowindXboxCellMap> cells, MorrowindXboxWorldMap world)
    {
        Cells = cells;
        World = world;
    }

    /// <summary>Every CMAP record, in the file's order.</summary>
    public IReadOnlyList<MorrowindXboxCellMap> Cells { get; }

    /// <summary>The XMAP record.</summary>
    public MorrowindXboxWorldMap World { get; }

    /// <summary>A TES3 record followed by a CMAP or XMAP record: the bytes, never the name, decide.</summary>
    public static bool IsMapFile(ReadOnlySpan<byte> data)
    {
        if (data.Length < RecordHeaderLength || !data[..4].SequenceEqual("TES3"u8))
            return false;

        var next = RecordHeaderLength + (long)BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);
        if (next + 4 > data.Length)
            return false;

        var tag = data.Slice((int)next, 4);
        return tag.SequenceEqual("CMAP"u8) || tag.SequenceEqual("XMAP"u8);
    }

    /// <summary>Reads every record; refuses a file whose records or subrecords do not fit as described above.</summary>
    /// <param name="data">The whole file.</param>
    /// <param name="name">The file's name, for messages.</param>
    public static MorrowindXboxMapFile Parse(byte[] data, string name)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (!IsMapFile(data))
            throw new InvalidDataException($"'{name}' is not a Morrowind Xbox map file (TES3, then CMAP or XMAP).");

        var cells = new List<MorrowindXboxCellMap>();
        MorrowindXboxWorldMap? world = null;
        var position = 0;
        while (position < data.Length)
        {
            if (data.Length - position < RecordHeaderLength)
                throw Refuse(name, position, "a record header runs past the end");

            var length = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(position + 4));
            if (length > (uint)(data.Length - position - RecordHeaderLength))
                throw Refuse(name, position, "a record runs past the end");

            var tag = data.AsSpan(position, 4);
            var body = position + RecordHeaderLength;
            var subrecords = Subrecords(data, body, (int)length, name);

            if (tag.SequenceEqual("CMAP"u8))
                cells.Add(ReadCell(data, subrecords, name, position));
            else if (tag.SequenceEqual("XMAP"u8))
                world = world is null
                    ? ReadWorld(data, subrecords, name, position)
                    : throw Refuse(name, position, "a second XMAP record");
            else if (position != 0)
                throw Refuse(name, position, "a record is neither CMAP nor XMAP");

            position = body + (int)length;
        }

        return new MorrowindXboxMapFile(cells,
            world ?? throw new InvalidDataException($"Morrowind Xbox map '{name}' holds no XMAP record."));
    }

    private static List<(string Tag, int Offset, int Length)> Subrecords(byte[] data, int start, int length,
        string name)
    {
        var list = new List<(string, int, int)>();
        var position = start;
        var end = start + length;
        while (position < end)
        {
            if (end - position < SubrecordHeaderLength)
                throw Refuse(name, position, "a subrecord header runs past its record");

            var size = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(position + 4));
            if (size > (uint)(end - position - SubrecordHeaderLength))
                throw Refuse(name, position, "a subrecord runs past its record");

            list.Add((System.Text.Encoding.ASCII.GetString(data, position, 4), position + SubrecordHeaderLength,
                (int)size));
            position += SubrecordHeaderLength + (int)size;
        }

        return list;
    }

    private static MorrowindXboxCellMap ReadCell(byte[] data, List<(string Tag, int Offset, int Length)> subrecords,
        string name, int record)
    {
        var header = Header(subrecords, 0, name, record);
        var flag = data[header];
        var first = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(header + CountsOffset));
        var second = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(header + CountsOffset + 4));
        var cellName = Name(data, header);
        if (flag == 0)
        {
            if (subrecords.Count != 2)
                throw Refuse(name, record, "an exterior CMAP does not hold exactly HEDR and DATA");

            return new MorrowindXboxCellMap(false, cellName, first, second,
                [Tile(data, subrecords, 0, name, record)]);
        }

        if (flag != 1)
            throw Refuse(name, record, $"a CMAP's interior flag is {flag}");

        var tiles = (long)first * second;
        if (first <= 0 || second <= 0 || tiles > MaximumTiles || subrecords.Count != 1 + 2 * tiles)
            throw Refuse(name, record,
                $"an interior CMAP of {first} x {second} tiles holds {subrecords.Count} subrecords");

        var list = new List<MorrowindXboxMapTile>((int)tiles);
        for (var index = 0; index < tiles; index++)
        {
            var tileHeader = Header(subrecords, 1 + 2 * index, name, record);
            if (data[tileHeader] != 0 ||
                BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(tileHeader + CountsOffset)) != first ||
                BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(tileHeader + CountsOffset + 4)) != second)
                throw Refuse(name, record, $"tile {index + 1}'s HEDR does not repeat its cell's counts");

            list.Add(Tile(data, subrecords, 1 + 2 * index, name, record));
        }

        return new MorrowindXboxCellMap(true, cellName, first, second, list);
    }

    private static int Header(List<(string Tag, int Offset, int Length)> subrecords, int index, string name,
        int record)
    {
        var (tag, offset, length) = subrecords[index];
        if (tag != "HEDR" || length != CellHeaderLength)
            throw Refuse(name, record, $"subrecord {index + 1} is not an 84-byte HEDR");

        return offset;
    }

    private static MorrowindXboxMapTile Tile(byte[] data, List<(string Tag, int Offset, int Length)> subrecords,
        int headerIndex, string name, int record)
    {
        var header = subrecords[headerIndex].Offset;
        var (tag, offset, length) = subrecords[headerIndex + 1];
        if (tag != "DATA" || length != TileBytes)
            throw Refuse(name, record, $"subrecord {headerIndex + 2} is not a {TileBytes}-byte DATA");

        return new MorrowindXboxMapTile(data, offset,
            BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(header + CountsOffset + 8)),
            BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(header + CountsOffset + 12)));
    }

    private static MorrowindXboxWorldMap ReadWorld(byte[] data, List<(string Tag, int Offset, int Length)> subrecords,
        string name, int record)
    {
        if (subrecords.Count != 2 || subrecords[0] is not { Tag: "MAPH", Length: 8 } || subrecords[1].Tag != "MAPD")
            throw Refuse(name, record, "the XMAP does not hold an 8-byte MAPH and a MAPD");

        var side = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(subrecords[0].Offset));
        var second = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(subrecords[0].Offset + 4));
        if (side <= 0 || side > MaximumWorldSide || subrecords[1].Length != side * side * 3)
            throw Refuse(name, record, $"the XMAP's MAPD of {subrecords[1].Length} bytes is not {side} x {side} RGB");

        return new MorrowindXboxWorldMap(data, subrecords[1].Offset, side, second);
    }

    private static string Name(byte[] data, int header) =>
        EsmStringUtils.DecodeGameText(TrimAtNul(data.AsSpan(header + NameOffset, NameLength)));

    private static ReadOnlySpan<byte> TrimAtNul(ReadOnlySpan<byte> bytes)
    {
        var nul = bytes.IndexOf((byte)0);
        return nul >= 0 ? bytes[..nul] : bytes;
    }

    private static InvalidDataException Refuse(string name, int offset, string what) =>
        new($"Morrowind Xbox map '{name}': at byte {offset}, {what}.");
}

/// <summary>
///     One CMAP record of <see cref="MorrowindXboxMapFile" />. <paramref name="First" /> and <paramref name="Second" />
///     are an exterior's grid X and Y, or an interior's tile counts along its north and along its east.
/// </summary>
internal sealed record MorrowindXboxCellMap(
    bool IsInterior,
    string Name,
    int First,
    int Second,
    IReadOnlyList<MorrowindXboxMapTile> Tiles);

/// <summary>One 256 x 256 DXT1 picture of a CMAP record, kept in the file's bytes until it is decoded.</summary>
internal sealed class MorrowindXboxMapTile
{
    private readonly byte[] _file;
    private readonly int _offset;

    internal MorrowindXboxMapTile(byte[] file, int offset, float x, float y)
    {
        _file = file;
        _offset = offset;
        X = x;
        Y = y;
    }

    /// <summary>
    ///     The HEDR's first float: an exterior's grid X times 8,192, an interior tile's position in its cell.
    /// </summary>
    public float X { get; }

    /// <summary>The HEDR's second float.</summary>
    public float Y { get; }

    /// <summary>The picture's DXT1 bytes as stored.</summary>
    public ReadOnlySpan<byte> Dxt1 => _file.AsSpan(_offset, MorrowindXboxMapFile.TileBytes);

    /// <summary>RGBA rows, row 0 north, by the decoder the app's DDS textures take.</summary>
    public byte[] DecodeRgba() =>
        DdsTextureDecoder.DecodeDxt1(_file, _offset, MorrowindXboxMapFile.TileSide, MorrowindXboxMapFile.TileSide) ??
        throw new InvalidDataException("A Morrowind Xbox map tile is shorter than its DXT1 picture.");
}

/// <summary>The XMAP record: the world picture, side x side RGB triples, row 0 north.</summary>
internal sealed class MorrowindXboxWorldMap
{
    private readonly byte[] _file;
    private readonly int _offset;

    internal MorrowindXboxWorldMap(byte[] file, int offset, int side, int second)
    {
        _file = file;
        _offset = offset;
        Side = side;
        Second = second;
    }

    /// <summary>MAPH's first int32, the picture's side (512 on both discs).</summary>
    public int Side { get; }

    /// <summary>MAPH's second int32 (9 on both discs), not read.</summary>
    public int Second { get; }

    /// <summary>The RGB triples as stored.</summary>
    public ReadOnlySpan<byte> Rgb => _file.AsSpan(_offset, Side * Side * 3);

    /// <summary>RGBA rows with alpha 255.</summary>
    public byte[] DecodeRgba()
    {
        var rgb = Rgb;
        var pixels = new byte[Side * Side * 4];
        for (int source = 0, target = 0; source < rgb.Length; source += 3, target += 4)
        {
            pixels[target] = rgb[source];
            pixels[target + 1] = rgb[source + 1];
            pixels[target + 2] = rgb[source + 2];
            pixels[target + 3] = 255;
        }

        return pixels;
    }
}
