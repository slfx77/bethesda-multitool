using System.IO.Compression;
using System.Text;
using BethesdaMultitool.Core.Formats.Travels.OblivionMobile;
using BethesdaMultitool.Core.Imaging;

namespace BethesdaMultitool.Tests.Core.Media.Sprite;

/// <summary>
///     A synthetic Oblivion mobile atlas and its sheets. <c>s.png</c> is 3 x 2, indexed, no tRNS, palette
///     A (10, 20, 30), B (40, 50, 60), C (70, 80, 90), D (100, 110, 120), rows A B C and D A B. <c>w.png</c> is 1 x 1 of
///     (1, 2, 3). <c>fixture.cml</c>: entry 0 <c>/s.png</c> with the pair 0A141E to FF0000 (A becomes red), sprite id 5
///     (loop flag 1) with frames (0, 0, 2, 1, dx -1, dy 2) and (1, 1, 2, 1, dx 2, mirrored), sprite id 6 with frame
///     (2, 1, 2, 2);
///     entry 1 <c>/s.png</c> again, without pairs, sprite id 7 with frame (0, 0, 2, 1); entry 2 <c>/w.png</c>, a whole
///     image of id 9 at (3, -4) whose block stores no width or height.
///     <para>
///         <see cref="ImageEntry" />, <see cref="IdBlock" /> and <see cref="RectBlock" /> build the whole-image entries
///         the default-id and stated-rectangle facts need (an entry's own default id, a block that stores id 0, a block
///         that states a source rectangle and a mirror flag); <see cref="BlankImage" /> the large sheet of the pixel-bound
///         fact.
///     </para>
/// </summary>
internal static class OblivionMobileAtlasFixture
{
    public const string AtlasName = "fixture.cml";

    private static readonly byte[] SheetIndices = [0, 1, 2, 3, 0, 1];

    private static readonly byte[] SheetPalette = [10, 20, 30, 40, 50, 60, 70, 80, 90, 100, 110, 120];

    private static readonly byte[] WholeIndices = [0];

    private static readonly byte[] WholePalette = [1, 2, 3];

    /// <summary>One pair: find 0A 14 1E (A), replace FF 00 00.</summary>
    private static readonly byte[] RedPair = [0x0A, 0x14, 0x1E, 0xFF, 0x00, 0x00];

    /// <summary>An entry's empty pair table.</summary>
    private static readonly byte[] NoPairs = [];

    public static byte[] Sheet() => IndexedPngEncoder.Encode(3, 2, SheetIndices, SheetPalette);

    public static byte[] WholeImage() => IndexedPngEncoder.Encode(1, 1, WholeIndices, WholePalette);

    /// <summary>A <paramref name="width" /> x <paramref name="height" /> PNG all of (1, 2, 3).</summary>
    public static byte[] BlankImage(int width, int height) =>
        IndexedPngEncoder.Encode(width, height, new byte[width * height], WholePalette);

    public static byte[] Atlas() => Cml(
        Entry("/s.png", RedPair,
            SpriteBlock(5, 1, Frame(0, 0, 2, 1, dx: -1, dy: 2), Frame(1, 1, 2, 1, dx: 2, mirror: true)),
            SpriteBlock(6, 0, Frame(2, 1, 2, 2))),
        PlainEntry("/s.png", SpriteBlock(7, 0, Frame(0, 0, 2, 1))),
        WholeEntry("/w.png", 9, 3, -4));

    /// <summary>The atlas and both sheets, keyed by their resource names relative to the JAR root.</summary>
    public static Dictionary<string, byte[]> Files() => new(StringComparer.Ordinal)
    {
        [AtlasName] = Atlas(),
        ["s.png"] = Sheet(),
        ["w.png"] = WholeImage()
    };

    /// <summary>Writes <paramref name="files" /> into a folder.</summary>
    public static void WriteFolder(string directory, IReadOnlyDictionary<string, byte[]> files)
    {
        foreach (var (name, bytes) in files)
        {
            File.WriteAllBytes(Path.Combine(directory, name), bytes);
        }
    }

    /// <summary>Writes <paramref name="files" /> as a JAR (plain PKZIP) at <paramref name="path" />.</summary>
    public static void WriteJar(string path, IReadOnlyDictionary<string, byte[]> files)
    {
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (name, bytes) in files)
        {
            using var stream = zip.CreateEntry(name, CompressionLevel.Optimal).Open();
            stream.Write(bytes);
        }
    }

    public static byte[] Cml(params byte[][] entries) => [0, .. entries.SelectMany(static entry => entry)];

    /// <summary>A sheet entry: default id 0, the name, mask 0, the pairs, the sprites.</summary>
    public static byte[] Entry(string path, byte[] pairs, params byte[][] sprites)
    {
        var name = Encoding.ASCII.GetBytes(path);
        return
        [
            0, (byte)name.Length, .. name, 0, 0, (byte)(pairs.Length / 6), .. pairs, (byte)sprites.Length,
            .. sprites.SelectMany(static sprite => sprite)
        ];
    }

    /// <summary>A sheet entry without palette pairs (<see cref="Entry" /> with an empty pair table).</summary>
    public static byte[] PlainEntry(string path, params byte[][] sprites) => Entry(path, NoPairs, sprites);

    /// <summary>A whole-image entry: default id 0, the name, a block of id, dx and dy, no pairs, no sprites.</summary>
    public static byte[] WholeEntry(string path, int id, int dx, int dy) => ImageEntry(0, path,
        Attributes((OblivionMobileAttributes.IdBit, [id]), (OblivionMobileAttributes.OffsetXBit, [dx & 0xFF]),
            (OblivionMobileAttributes.OffsetYBit, [dy & 0xFF])));

    /// <summary>A whole-image entry: the default id, the name, the given attribute block, no pairs, no sprites.</summary>
    public static byte[] ImageEntry(int defaultId, string path, byte[] block)
    {
        var name = Encoding.ASCII.GetBytes(path);
        return [(byte)defaultId, (byte)name.Length, .. name, .. block, 0, 0];
    }

    /// <summary>An attribute block that stores only an id (which may be 0).</summary>
    public static byte[] IdBlock(int id) => Attributes((OblivionMobileAttributes.IdBit, [id]));

    /// <summary>An attribute block that stores an id, a source rectangle and, when set, the mirror byte 1.</summary>
    public static byte[] RectBlock(int id, int sx, int sy, int w, int h, bool mirror)
    {
        List<(int Bit, int[] Bytes)> fields =
        [
            (OblivionMobileAttributes.IdBit, [id]),
            (OblivionMobileAttributes.SourceXBit, [sx >> 8, sx & 0xFF]),
            (OblivionMobileAttributes.SourceYBit, [sy >> 8, sy & 0xFF]),
            (OblivionMobileAttributes.WidthBit, [w]),
            (OblivionMobileAttributes.HeightBit, [h])
        ];
        if (mirror)
        {
            fields.Add((OblivionMobileAttributes.MirrorBit, [1]));
        }

        return Attributes(fields.ToArray());
    }

    /// <summary>A sprite: the mask 0x204 header (id, loop) the retail atlases use, the frame count, the frames.</summary>
    public static byte[] SpriteBlock(int id, int loop, params byte[][] frames) =>
    [
        .. Attributes((OblivionMobileAttributes.IdBit, [id]), (OblivionMobileAttributes.LoopBit, [loop])),
        (byte)frames.Length, .. frames.SelectMany(static frame => frame)
    ];

    /// <summary>A frame block: sx, sy, w, h, dx, dy and, when set, the mirror byte 1.</summary>
    public static byte[] Frame(int sx, int sy, int w, int h, int dx = 0, int dy = 0, bool mirror = false)
    {
        List<(int Bit, int[] Bytes)> fields =
        [
            (OblivionMobileAttributes.SourceXBit, [sx >> 8, sx & 0xFF]),
            (OblivionMobileAttributes.SourceYBit, [sy >> 8, sy & 0xFF]),
            (OblivionMobileAttributes.WidthBit, [w]),
            (OblivionMobileAttributes.HeightBit, [h]),
            (OblivionMobileAttributes.OffsetXBit, [dx & 0xFF]),
            (OblivionMobileAttributes.OffsetYBit, [dy & 0xFF])
        ];
        if (mirror)
        {
            fields.Add((OblivionMobileAttributes.MirrorBit, [1]));
        }

        return Attributes(fields.ToArray());
    }

    /// <summary>A presence-mask block: big-endian u16 mask, then the flagged fields from bit 9 down.</summary>
    public static byte[] Attributes(params (int Bit, int[] Bytes)[] fields)
    {
        var mask = 0;
        var payload = new List<byte>();
        foreach (var (bit, value) in fields.OrderByDescending(static field => field.Bit))
        {
            mask |= 1 << bit;
            payload.AddRange(value.Select(static b => (byte)b));
        }

        return [(byte)(mask >> 8), (byte)(mask & 0xFF), .. payload];
    }
}
