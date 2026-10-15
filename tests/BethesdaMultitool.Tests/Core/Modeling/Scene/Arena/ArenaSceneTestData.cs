using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene.Arena;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Arena;

/// <summary>
///     Synthetic Arena data for the scene readers: a MIF builder whose voxel planes are real LZHUF streams
///     (<see cref="LzhufTestEncoder" />), plain or enciphered .INF text (with an @FLATS section when a test needs one), a
///     PAL.COL, 64 x 64 wall images, headered flat .IMG and .DFA sprites, raw and RLE RMD chunks, a GLOBAL.BSA, the
///     in-memory read both readers take, and a spy codec. The layouts are restated from the format documentation (MHDR at
///     +2 start x, +10 start z, +18 starting level, +19 level count, +21 width, +23 depth; chunks of a 4-byte tag and a u16
///     size; a plane chunk's payload is its u16 decompressed size then the stream; a headered .IMG is x, y, width, height,
///     flags, data length (six LE u16) then the pixels; a .DFA is a u16 frame count, two u16, width, height, the first
///     frame's RLE length, the RLE first frame, then per later frame a u16 group size, a u16 chunk count and its chunks)
///     and share no code with the parsers.
/// </summary>
internal static class ArenaSceneTestData
{
    /// <summary>The name a single-file test map is read under.</summary>
    public const string MapName = "TEST.MIF";

    /// <summary>The .INF the fixture maps name in their INFO chunk.</summary>
    public const string InfName = "TEST.INF";

    /// <summary>
    ///     An .INF with one floor (slot 0, FLOOR.IMG), one wall (slot 1, WALL.IMG), a *LEVELUP wall (slot 2, UP.IMG) and
    ///     @TEXT id 0.
    /// </summary>
    public const string InfText =
        "@FLOORS\r\nFLOOR.IMG\r\n\r\n@WALLS\r\nWALL.IMG\r\n*LEVELUP\r\nUP.IMG\r\n\r\n@TEXT\r\n*TEXT 0\r\nHello\r\n";

    /// <summary>A plain .INF (the loose form).</summary>
    public static byte[] Inf(string text = InfText)
    {
        return Encoding.Latin1.GetBytes(text);
    }

    /// <summary>The fixture .INF with an @FLATS section of the given lines (flats and <c>*ITEM</c> directives), CRLF.</summary>
    /// <param name="flatLines">The @FLATS lines, in order.</param>
    /// <returns>The .INF text.</returns>
    public static string InfWithFlats(params string[] flatLines)
    {
        return InfText + "\r\n@FLATS\r\n" + string.Join("\r\n", flatLines) + "\r\n";
    }

    /// <summary>
    ///     A headered, uncompressed flat .IMG: header x 7, y 9 (offsets the flat path never reads), the size, flags 0 and
    ///     the data length, then texel (x, y) = seed + x + y, except index 0 in every corner (the cut-out).
    /// </summary>
    /// <param name="width">The width in texels.</param>
    /// <param name="height">The height in texels.</param>
    /// <param name="seed">The first texel value.</param>
    /// <returns>The file.</returns>
    public static byte[] FlatImg(int width, int height, byte seed)
    {
        var bytes = new byte[12 + width * height];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, 7);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2), 9);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(4), (ushort)width);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(6), (ushort)height);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(10), (ushort)(width * height));
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var corner = (x == 0 || x == width - 1) && (y == 0 || y == height - 1);
                bytes[12 + y * width + x] = corner ? (byte)0 : (byte)Math.Max(1, (seed + x + y) & 0xFF);
            }
        }

        return bytes;
    }

    /// <summary>
    ///     A .DFA of <paramref name="frames" /> frames: frame 0 is one RLE literal packet per 128 texels of value seed + i
    ///     (index 0 at texel 0), and every later frame k patches texel 1 to 200 + k.
    /// </summary>
    /// <param name="frames">The frame count (at least 1).</param>
    /// <param name="width">The width in texels.</param>
    /// <param name="height">The height in texels.</param>
    /// <param name="seed">The first texel value after texel 0.</param>
    /// <returns>The file.</returns>
    public static byte[] Dfa(int frames, int width, int height, byte seed)
    {
        var pixels = width * height;
        var rle = new List<byte>();
        for (var start = 0; start < pixels; start += 128)
        {
            var count = Math.Min(128, pixels - start);
            rle.Add((byte)(count - 1));
            for (var i = start; i < start + count; i++)
            {
                rle.Add(i == 0 ? (byte)0 : (byte)Math.Max(1, (seed + i) & 0xFF));
            }
        }

        var bytes = new List<byte>();
        foreach (var word in new[] { frames, 0, 0, width, height, rle.Count })
        {
            bytes.Add((byte)(word & 0xFF));
            bytes.Add((byte)(word >> 8));
        }

        bytes.AddRange(rle);
        for (var frame = 1; frame < frames; frame++)
        {
            foreach (var word in new[] { 9, 1, 1, 1 })
            {
                bytes.Add((byte)word);
                bytes.Add(0);
            }

            bytes.Add((byte)(200 + frame));
        }

        return [.. bytes];
    }

    /// <summary>An enciphered .INF (the GLOBAL.BSA form): the cipher is its own inverse.</summary>
    public static byte[] EncipheredInf(string text = InfText)
    {
        return ArenaInfFile.Decrypt(Encoding.Latin1.GetBytes(text));
    }

    /// <summary>A 776-byte COL palette: entry i is (i, 255 - i, i / 2).</summary>
    public static byte[] PalCol()
    {
        var bytes = new byte[Palette.ColFileLength];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, Palette.ColFileLength);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(4), Palette.DaggerfallColMagic);
        for (var i = 0; i < Palette.EntryCount; i++)
        {
            bytes[8 + i * 3] = (byte)i;
            bytes[8 + i * 3 + 1] = (byte)(255 - i);
            bytes[8 + i * 3 + 2] = (byte)(i / 2);
        }

        return bytes;
    }

    /// <summary>A raw 64 x 64 wall image (4,096 bytes, no header) whose texel (x, y) is seed + x + y.</summary>
    public static byte[] Wall(byte seed)
    {
        return Coded(static (x, y) => x + y, seed);
    }

    /// <summary>
    ///     A raw 64 x 64 image whose texel (x, y), written in file order (row y, then column x, as the file stores the
    ///     picture), is x + 1: a pixel's value names the image column it shows (1 to 64, never the cut-out index 0).
    /// </summary>
    public static byte[] ColumnCoded()
    {
        return Coded(static (x, _) => x + 1);
    }

    /// <summary>A raw 64 x 64 image whose texel (x, y), written in file order, is y + 1: a pixel's value names its image row.</summary>
    public static byte[] RowCoded()
    {
        return Coded(static (_, y) => y + 1);
    }

    /// <summary>
    ///     A raw 64 x 64 image whose texel (x, y), written in file order, is (1 + x + 3y) mod 256: no texel is 0, and its
    ///     eight dihedral images are pairwise distinct (any two agree on at most 64 of the 4,096 texels), so a picture read
    ///     back through a wrong turn or mirror cannot pass for the right one.
    /// </summary>
    public static byte[] Dihedral()
    {
        return Coded(static (x, y) => DihedralTexel(x, y));
    }

    /// <summary>The value of <see cref="Dihedral" />'s texel (x, y).</summary>
    /// <param name="x">The image column.</param>
    /// <param name="y">The image row.</param>
    /// <returns>The value.</returns>
    public static byte DihedralTexel(int x, int y)
    {
        return (byte)((1 + x + 3 * y) & 0xFF);
    }

    /// <summary>
    ///     A raw 64 x 64 image in file order: texel (x, y) at offset 64 y + x holds <paramref name="seed" /> plus
    ///     <paramref name="value" />(x, y), modulo 256.
    /// </summary>
    /// <param name="value">The texel's value before the seed.</param>
    /// <param name="seed">The value added to every texel.</param>
    /// <returns>The image.</returns>
    private static byte[] Coded(Func<int, int, int> value, int seed = 0)
    {
        var bytes = new byte[64 * 64];
        for (var y = 0; y < 64; y++)
        {
            for (var x = 0; x < 64; x++)
            {
                bytes[y * 64 + x] = (byte)((seed + value(x, y)) & 0xFF);
            }
        }

        return bytes;
    }

    /// <summary>A raw 64 x 64 image whose every texel is <paramref name="value" />.</summary>
    /// <param name="value">The texel value.</param>
    /// <returns>The image.</returns>
    public static byte[] Solid(byte value)
    {
        var bytes = new byte[64 * 64];
        Array.Fill(bytes, value);
        return bytes;
    }

    /// <summary>The companions of the fixture maps: the plain .INF, its three images and PAL.COL.</summary>
    public static Dictionary<string, byte[]> Companions(bool enciphered = false)
    {
        return new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            [InfName] = enciphered ? EncipheredInf() : Inf(),
            ["FLOOR.IMG"] = Wall(1),
            ["WALL.IMG"] = Wall(70),
            ["UP.IMG"] = Wall(140),
            ["PAL.COL"] = PalCol()
        };
    }

    /// <summary>
    ///     A raw RMD (24,576 bytes): FLOR, MAP1 and MAP2 as stored words; the first floor word is the length word, so it is
    ///     0. MAP1 holds a wall (0x0101) at index <paramref name="wallIndex" />.
    /// </summary>
    public static byte[] RawRmd(int wallIndex)
    {
        var bytes = new byte[ArenaRmdFile.UncompressedFileLength];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(ArenaRmdFile.BytesPerLayer + wallIndex * 2), 0x0101);
        return bytes;
    }

    /// <summary>
    ///     A raw RMD of three given 64 x 64 planes, row-major (index = column + 64 row); the first floor word is the length
    ///     word, so it must be 0.
    /// </summary>
    /// <param name="floor">The FLOR words.</param>
    /// <param name="map1">The MAP1 words.</param>
    /// <param name="map2">The MAP2 words.</param>
    /// <returns>The chunk.</returns>
    public static byte[] RawRmd(ushort[] floor, ushort[] map1, ushort[] map2)
    {
        ArgumentNullException.ThrowIfNull(floor);
        ArgumentNullException.ThrowIfNull(map1);
        ArgumentNullException.ThrowIfNull(map2);
        if (floor[0] != 0)
        {
            throw new ArgumentException("A raw RMD's first floor word is its length word, 0.", nameof(floor));
        }

        var bytes = new byte[ArenaRmdFile.UncompressedFileLength];
        var offset = 0;
        ushort[][] planes = [floor, map1, map2];
        foreach (var plane in planes)
        {
            for (var i = 0; i < ArenaRmdFile.VoxelsPerLayer; i++)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(offset + i * 2), plane[i]);
            }

            offset += ArenaRmdFile.BytesPerLayer;
        }

        return bytes;
    }

    /// <summary>
    ///     A word-RLE RMD: 12,288 words of FLOR (a run of 0), MAP1 (4,096 literal words, a wall 0x0101 at
    ///     <paramref name="wallIndex" />) and MAP2 (a run of 0), then <paramref name="trailing" /> bytes after the stream.
    /// </summary>
    public static byte[] RleRmd(int wallIndex, int trailing = 0)
    {
        var words = new List<short> { 12288, -4096, 0, 4096 };
        for (var i = 0; i < 4096; i++)
        {
            words.Add((short)(i == wallIndex ? 0x0101 : 0));
        }

        words.Add(-4096);
        words.Add(0);
        var bytes = new byte[words.Count * 2 + trailing];
        for (var i = 0; i < words.Count; i++)
        {
            BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(i * 2), words[i]);
        }

        for (var i = 0; i < trailing; i++)
        {
            bytes[words.Count * 2 + i] = 0xAA;
        }

        return bytes;
    }

    /// <summary>
    ///     An Arena GLOBAL.BSA: a u16 entry count, the payloads concatenated from offset 2, then the 18-byte directory at
    ///     the end (12-byte NUL-padded name, u16 flag 0, u32 size).
    /// </summary>
    public static byte[] GlobalBsa(params (string Name, byte[] Payload)[] entries)
    {
        using var stream = new MemoryStream();
        Span<byte> word = stackalloc byte[4];
        BinaryPrimitives.WriteUInt16LittleEndian(word, (ushort)entries.Length);
        stream.Write(word[..2]);
        foreach (var (_, payload) in entries)
        {
            stream.Write(payload);
        }

        foreach (var (name, payload) in entries)
        {
            var record = new byte[18];
            Encoding.ASCII.GetBytes(name).CopyTo(record, 0);
            BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(14), (uint)payload.Length);
            stream.Write(record);
        }

        return stream.ToArray();
    }

    /// <summary>Reads one map or chunk with in-memory companions (the source's own resolver) and validates the document.</summary>
    /// <param name="bytes">The map or chunk.</param>
    /// <param name="name">The name it is read under (the RMD probe and the stem depend on it).</param>
    /// <param name="companions">The companions, beside it in the same source.</param>
    /// <param name="purpose">The read's purpose.</param>
    /// <param name="codec">The pixel codec, or null for the production one.</param>
    /// <param name="options">The app options, or null.</param>
    /// <param name="detail">The native detail.</param>
    /// <param name="resolver">A companion resolver to use instead of the source's own (a retail data root), or null.</param>
    /// <returns>The document and the census.</returns>
    public static ModelReadResult Read(byte[] bytes, string name = MapName,
        IReadOnlyDictionary<string, byte[]>? companions = null, ModelReadPurpose purpose = ModelReadPurpose.Inspection,
        IArenaSceneTextureCodec? codec = null, IReadOnlyDictionary<string, string>? options = null,
        ModelNativeDetail detail = ModelNativeDetail.Metadata, ModelCompanionResolver? resolver = null)
    {
        var source = new InMemoryAssetSource("arena-scene");
        foreach (var pair in companions ?? new Dictionary<string, byte[]>())
        {
            source.Add(pair.Key, pair.Value);
        }

        var item = new ModelSourceItem(source, source.Add(name, bytes));
        using var stream = new MemoryStream(bytes, false);
        var cache = BethesdaModelRegistration.CreateCache();
        try
        {
            var context = new ModelReadContext(item, stream, cache, detail, options, resolver, purpose);
            IModelSourceReader reader = name.EndsWith(".RMD", StringComparison.OrdinalIgnoreCase)
                ? new ArenaRmdSceneModelReader(codec ?? ArenaSceneTextureCodec.Instance)
                : new ArenaMifSceneModelReader(codec ?? ArenaSceneTextureCodec.Instance);
            var result = reader.Read(item, context, TestContext.Current.CancellationToken);
            SceneValidation.ValidateStructure(result.Document, TestContext.Current.CancellationToken);
            return result;
        }
        finally
        {
            cache.DisposeAsync().AsTask().GetAwaiter().GetResult();
            source.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }

    /// <summary>A spy over the production codec that counts every pixel operation.</summary>
    internal sealed class SpyCodec : IArenaSceneTextureCodec
    {
        /// <summary>The images decoded.</summary>
        public int Decodes { get; private set; }

        /// <summary>The PNGs encoded.</summary>
        public int Encodes { get; private set; }

        /// <inheritdoc />
        public IndexedBitmap DecodeImage(ReadOnlySpan<byte> file, string fileName, int image)
        {
            Decodes++;
            return ArenaSceneTextureCodec.Instance.DecodeImage(file, fileName, image);
        }

        /// <inheritdoc />
        public IndexedBitmap DecodeDfaFrame(ReadOnlySpan<byte> file, string fileName, int frame)
        {
            Decodes++;
            return ArenaSceneTextureCodec.Instance.DecodeDfaFrame(file, fileName, frame);
        }

        /// <inheritdoc />
        public byte[] EncodeIndexedPng(int width, int height, ReadOnlySpan<byte> indices, ReadOnlySpan<byte> paletteRgb,
            ReadOnlySpan<byte> transparency)
        {
            Encodes++;
            return ArenaSceneTextureCodec.Instance.EncodeIndexedPng(width, height, indices, paletteRgb, transparency);
        }
    }

    /// <summary>A MIF map under construction: its header, start points and levels.</summary>
    internal sealed class Map
    {
        /// <summary>Creates an empty map of the given size.</summary>
        public Map(int width, int depth)
        {
            Width = width;
            Depth = depth;
        }

        /// <summary>The width in voxels (columns; column 0 is the east edge).</summary>
        public int Width { get; }

        /// <summary>The depth in voxels (rows; row 0 is the north edge).</summary>
        public int Depth { get; }

        /// <summary>MHDR +18, the level the player enters on.</summary>
        public int StartingLevel { get; set; }

        /// <summary>MHDR +19; null writes the actual level count.</summary>
        public int? DeclaredLevels { get; set; }

        /// <summary>Up to four start points, in A.EXE position units (x west, z south).</summary>
        public List<(ushort X, ushort Z)> StartPoints { get; } = [];

        /// <summary>The levels, in file order.</summary>
        public List<Level> Levels { get; } = [];

        /// <summary>Adds a level whose INFO chunk names <paramref name="info" /> (null writes no INFO chunk).</summary>
        public Level AddLevel(string? info = InfName)
        {
            var level = new Level(Width, Depth) { Info = info };
            Levels.Add(level);
            return level;
        }

        /// <summary>The map's bytes.</summary>
        public byte[] Build()
        {
            var header = new byte[ArenaMifFile.HeaderPayloadSize];
            for (var slot = 0; slot < StartPoints.Count; slot++)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(2 + slot * 2), StartPoints[slot].X);
                BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(10 + slot * 2), StartPoints[slot].Z);
            }

            header[18] = (byte)StartingLevel;
            header[19] = (byte)(DeclaredLevels ?? Levels.Count);
            BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(21), (ushort)Width);
            BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(23), (ushort)Depth);
            var bytes = Chunk("MHDR", header);
            foreach (var level in Levels)
            {
                bytes.AddRange(Chunk("LEVL", level.Build()));
            }

            return [.. bytes];
        }
    }

    /// <summary>One LEVL block under construction.</summary>
    internal sealed class Level
    {
        /// <summary>Creates an empty level of the map's size.</summary>
        public Level(int width, int depth)
        {
            Width = width;
            Depth = depth;
        }

        /// <summary>The width in voxels.</summary>
        public int Width { get; }

        /// <summary>The depth in voxels.</summary>
        public int Depth { get; }

        /// <summary>The NAME chunk, or null for none.</summary>
        public string? Name { get; set; }

        /// <summary>The INFO chunk, or null for none (a city block).</summary>
        public string? Info { get; set; }

        /// <summary>The FLOR plane, or null for none.</summary>
        public ushort[]? Floor { get; set; }

        /// <summary>The MAP1 plane, or null for none.</summary>
        public ushort[]? Map1 { get; set; }

        /// <summary>The MAP2 plane, or null for none.</summary>
        public ushort[]? Map2 { get; set; }

        /// <summary>LOCK entries: (x, y, lock level).</summary>
        public List<(byte X, byte Y, byte LockLevel)> Locks { get; } = [];

        /// <summary>TRIG entries: (x, y, @TEXT id, @SOUND id), -1 for none.</summary>
        public List<(byte X, byte Y, sbyte Text, sbyte Sound)> Triggers { get; } = [];

        /// <summary>TARG entries: (x, y).</summary>
        public List<(byte X, byte Y)> Targets { get; } = [];

        /// <summary>Raw chunks written after the others (FLAT, INNS and the like).</summary>
        public List<(string Tag, byte[] Payload)> Extra { get; } = [];

        /// <summary>Sets one MAP1 voxel, creating the plane.</summary>
        public Level SetMap1Voxel(int column, int row, ushort value)
        {
            Map1 ??= new ushort[Width * Depth];
            Map1[column + row * Width] = value;
            return this;
        }

        /// <summary>Sets one FLOR voxel, creating the plane.</summary>
        public Level SetFloorVoxel(int column, int row, ushort value)
        {
            Floor ??= new ushort[Width * Depth];
            Floor[column + row * Width] = value;
            return this;
        }

        /// <summary>The level's chunks.</summary>
        public List<byte> Build()
        {
            var bytes = new List<byte>();
            if (Name is not null)
            {
                bytes.AddRange(Chunk("NAME", Encoding.ASCII.GetBytes(Name + "\0")));
            }

            if (Info is not null)
            {
                bytes.AddRange(Chunk("INFO", Encoding.ASCII.GetBytes(Info + "\0")));
            }

            foreach (var (tag, plane) in new[] { ("FLOR", Floor), ("MAP1", Map1), ("MAP2", Map2) })
            {
                if (plane is not null)
                {
                    bytes.AddRange(Chunk(tag, Plane(plane)));
                }
            }

            if (Locks.Count > 0)
            {
                bytes.AddRange(Chunk("LOCK", Locks.SelectMany(static entry => new[] { entry.X, entry.Y, entry.LockLevel })));
            }

            if (Triggers.Count > 0)
            {
                bytes.AddRange(Chunk("TRIG", Triggers.SelectMany(static entry =>
                    new[] { entry.X, entry.Y, unchecked((byte)entry.Text), unchecked((byte)entry.Sound) })));
            }

            if (Targets.Count > 0)
            {
                bytes.AddRange(Chunk("TARG", Targets.SelectMany(static entry => new[] { entry.X, entry.Y })));
            }

            foreach (var (tag, payload) in Extra)
            {
                bytes.AddRange(Chunk(tag, payload));
            }

            return bytes;
        }

        /// <summary>A plane chunk's payload: the u16 decompressed size, then the literal-only LZHUF stream.</summary>
        private static byte[] Plane(ushort[] plane)
        {
            var raw = new byte[plane.Length * 2];
            for (var i = 0; i < plane.Length; i++)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(raw.AsSpan(i * 2), plane[i]);
            }

            var stream = LzhufTestEncoder.Compress(raw);
            var payload = new byte[2 + stream.Length];
            BinaryPrimitives.WriteUInt16LittleEndian(payload, (ushort)raw.Length);
            stream.CopyTo(payload, 2);
            return payload;
        }
    }

    /// <summary>A chunk: four tag bytes, a u16 payload size, the payload.</summary>
    private static List<byte> Chunk(string tag, IEnumerable<byte> payload)
    {
        var body = payload.ToArray();
        var bytes = new List<byte>(Encoding.ASCII.GetBytes(tag)) { (byte)(body.Length & 0xFF), (byte)(body.Length >> 8) };
        bytes.AddRange(body);
        return bytes;
    }
}
