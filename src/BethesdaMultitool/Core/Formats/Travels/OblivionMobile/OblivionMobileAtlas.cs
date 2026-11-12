using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using BethesdaMultitool.Core.Formats.Png;
using BethesdaMultitool.Core.Formats.Zip;

namespace BethesdaMultitool.Core.Formats.Travels.OblivionMobile;

/// <summary>
///     A <c>.cml</c> "composite list" from Oblivion Mobile (2006, J2ME, Vir2L Studios) — the atlas
///     that says how a <c>.jtm</c>'s tile ids cut out of the PNG sheets. Original RE, clean room:
///     the layout was established from the retail bytes by exact tiling, never transliterated.
///     <para>
///         Everything multi-byte is <b>big-endian</b> (the resources are read through a
///         <c>DataInputStream</c>-shaped byte reader). Layout:
///     </para>
///     <list type="bullet">
///         <item>
///             <c>u8 prefixLen</c> then that many bytes of path prefix, prepended to names that do
///             not start with '/'. Empty on 21/21 retail files, so every name is already absolute.
///         </item>
///         <item>
///             then image entries until EOF, each: <c>u8 defaultId</c>, <c>u8 nameLen</c>, the name
///             (a JAR resource path such as <c>/ts_lvl1.png</c>), an
///             <see cref="OblivionMobileAttributes">attribute block</see>, <c>u8 pairCount</c> and
///             <c>pairCount * 6</c> bytes of pair table, <c>u8 spriteCount</c>, then per sprite an
///             attribute block (id + loop), <c>u8 frameCount</c> and that many frame attribute
///             blocks (sx, sy, w, h, dx, dy, mirror).
///         </item>
///     </list>
///     <para>
///         <b>spriteCount == 0 means the whole image is one tile</b>: its id, size and offsets come
///         from the image's own attribute block instead. Eight entries do that in the English and China
///         2007-9-20 builds: the five <c>startup.cml</c> splash screens and <c>/c9.png</c> in l02_l2, l03_l3 and
///         l13_clrl (id 210, 16x37, dy -24). China 2007-9-10 has 11: those eight, <c>/b.png</c> in l01_1 and two
///         more <c>startup.cml</c> screens (<c>/main.png</c>, <c>/finale.png</c>). Every other entry is a sheet
///         cut into sprites and carries mask 0.
///     </para>
///     <para>
///         The 6-byte pair-table entries are empty on every English and China 2007-9-20 entry. In
///         the China 2007-9-10 build each pair is a find RGB and a replace RGB that its image loader
///         applies to the sheet's PNG palette (an entry equal to the first color takes the second);
///         <see cref="OblivionMobileAtlasSheet.ApplyPalettePairs" /> does the same before the 2D source
///         decodes a sheet, and <see cref="PairedTileIds" /> names the tiles cut from an entry with pairs.
///         <see cref="TryGetTileEntry" /> hands out the entry a tile is cut from: the entry, not the sheet
///         path, decides the colors.
///     </para>
///     <para>
///         Measured 2026-09-05 over all 21 retail atlases: every one tiles exactly to EOF, for 48
///         image entries, 513 sprites and 612 frames. All 1,173 attribute masks are &lt;= 0x3FE, i.e.
///         bits 15..10 are never set. Ids are unique within a file in the English and China
///         2007-9-20 builds; four China 2007-9-10 atlases repeat one id, and lookup keeps the first
///         definition, as every build's engine does (its loader appends, its lookup returns the
///         first match). Level atlases are single-frame and never
///         mirrored; the actor sheets (<c>oh_*</c>) use 2-frame cycles and the mirror flag for
///         facing pairs. One sprite in <c>oh_magic.cml</c> omits its id and so takes id 0.
///     </para>
///     <para>
///         Trap: a level's map and its atlas are <b>not paired by name</b> — l04_1 draws with
///         l01_1.cml, l06_1 with l03_l3.cml, l10_1 with l02_l2.cml. The pairing lives in the
///         <c>.scr</c> scripts and is not derivable from either file.
///     </para>
/// </summary>
internal sealed class OblivionMobileAtlas
{
    /// <summary>
    ///     Bytes in one pair-table entry: two big-endian u24s, a find RGB and a replace RGB that only
    ///     the China 2007-9-10 loader applies to the sheet's PNG palette. Empty in the other two builds.
    /// </summary>
    public const int PairLength = 6;

    private readonly Dictionary<byte, (OblivionMobileFrame Frame, OblivionMobileAtlasSheet Entry)> _tilesById;

    private OblivionMobileAtlas(
        string name,
        string prefix,
        IReadOnlyList<OblivionMobileAtlasSheet> sheets,
        Dictionary<byte, (OblivionMobileFrame Frame, OblivionMobileAtlasSheet Entry)> tilesById,
        IReadOnlyList<byte> repeatedTileIds,
        IReadOnlySet<byte> pairedTileIds)
    {
        Name = name;
        Prefix = prefix;
        Sheets = sheets;
        _tilesById = tilesById;
        RepeatedTileIds = repeatedTileIds;
        PairedTileIds = pairedTileIds;
    }

    /// <summary>Source file name, for messages.</summary>
    public string Name { get; }

    /// <summary>Path prefix for relative names. Empty on every retail file.</summary>
    public string Prefix { get; }

    /// <summary>
    ///     The image entries in file order; a level atlas of the English and China 2007-9-20 builds leads with a
    ///     <c>ts_lvlN.png</c> (l11_l11 with <c>ts_lvl9.png</c>), one of China 2007-9-10 with a sheet named for a
    ///     color (<c>ts_green</c>, <c>ts_red</c>, <c>brown</c>, <c>ts_blue_2</c> or <c>gray</c>).
    /// </summary>
    public IReadOnlyList<OblivionMobileAtlasSheet> Sheets { get; }

    /// <summary>Every tile id the atlas defines, across all its sheets. Unique by construction.</summary>
    public IReadOnlyCollection<byte> TileIds => _tilesById.Keys;

    /// <summary>
    ///     The ids a later sprite or whole-image entry defines again, one entry per repeated
    ///     definition, in file order. Lookup keeps the first definition; the repeated ones stay
    ///     listed in <see cref="Sheets" />. Empty on every English and China 2007-9-20 atlas.
    /// </summary>
    public IReadOnlyList<byte> RepeatedTileIds { get; }

    /// <summary>
    ///     The ids whose kept (first) definition is cut from an entry that carries pairs: the tiles
    ///     the China 2007-9-10 engine cuts from a sheet it loads through that entry's palette pairs.
    ///     The engine recolors them wherever a pair's first color is a palette entry of the sheet
    ///     (13 of the 14 retail entries with pairs; <c>oh_emperor.cml</c>'s one pair matches none),
    ///     and the 2D source draws them through the same pairs. Decided per entry, not per
    ///     sheet path (one atlas lists the same PNG twice, once with pairs). Empty on every English
    ///     and China 2007-9-20 atlas.
    /// </summary>
    public IReadOnlySet<byte> PairedTileIds { get; }

    /// <summary>Pair-table entries across every sheet (<see cref="PairLength" /> bytes each).</summary>
    public int PairCount
    {
        get
        {
            var total = 0;
            foreach (var sheet in Sheets)
            {
                total += sheet.Pairs.Count / PairLength;
            }

            return total;
        }
    }

    /// <summary>Sprites across every sheet (whole-image entries contribute none).</summary>
    public int SpriteCount
    {
        get
        {
            var total = 0;
            foreach (var sheet in Sheets)
            {
                total += sheet.Sprites.Count;
            }

            return total;
        }
    }

    /// <summary>Frames across every sprite of every sheet.</summary>
    public int FrameCount
    {
        get
        {
            var total = 0;
            foreach (var sheet in Sheets)
            {
                foreach (var sprite in sheet.Sprites)
                {
                    total += sprite.Frames.Count;
                }
            }

            return total;
        }
    }

    /// <summary>
    ///     Decodes a <c>.cml</c>, throwing <see cref="InvalidDataException" /> naming the file and
    ///     the byte position on truncation, a mask with bits 15..10 set, or a name length that runs
    ///     past EOF. A tile id defined twice keeps its first definition and is named in
    ///     <see cref="RepeatedTileIds" />.
    /// </summary>
    public static OblivionMobileAtlas Parse(ReadOnlySpan<byte> bytes, string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        var position = 0;
        var prefixLength = ReadByte(bytes, ref position, name, "the prefix length");
        var prefix = ReadAscii(bytes, ref position, prefixLength, name, "prefix");

        var sheets = new List<OblivionMobileAtlasSheet>();
        var tilesById = new Dictionary<byte, (OblivionMobileFrame Frame, OblivionMobileAtlasSheet Entry)>();
        var repeated = new List<byte>();
        var paired = new HashSet<byte>();
        while (position < bytes.Length)
        {
            var entryStart = position;
            var defaultId = ReadByte(bytes, ref position, name, "an image entry's default id");
            var nameLength = ReadByte(bytes, ref position, name, "an image entry's name length");
            var path = ReadAscii(
                bytes, ref position, nameLength, name, $"the name of the image entry at byte {entryStart}");
            var imageAttributes = ReadAttributes(bytes, ref position, name);

            var pairCount = ReadByte(bytes, ref position, name, $"the pair count of '{path}'");
            var pairBytes = pairCount * PairLength;
            if (position + pairBytes > bytes.Length)
            {
                throw new InvalidDataException(
                    $"'{name}': '{path}' declares {pairCount} pair(s) at byte {position}, needing {pairBytes} "
                    + $"bytes, past the {bytes.Length}-byte file.");
            }

            var pairs = bytes.Slice(position, pairBytes).ToArray();
            position += pairBytes;

            var spriteCount = ReadByte(bytes, ref position, name, $"the sprite count of '{path}'");
            var sprites = new List<OblivionMobileSprite>(spriteCount);
            var spriteTiles = new List<(byte Id, OblivionMobileFrame Tile)>(spriteCount);
            for (var s = 0; s < spriteCount; s++)
            {
                var spriteAttributes = ReadAttributes(bytes, ref position, name);
                var frameCount = ReadByte(bytes, ref position, name, $"the frame count of sprite {s} in '{path}'");
                var frames = new List<OblivionMobileFrame>(frameCount);
                for (var f = 0; f < frameCount; f++)
                {
                    frames.Add(ToFrame(ReadAttributes(bytes, ref position, name)));
                }

                var sprite = new OblivionMobileSprite(
                    spriteAttributes.Id ?? 0,
                    spriteAttributes.Loop is not (null or 0),
                    spriteAttributes,
                    frames);
                sprites.Add(sprite);

                // First frame is the tile the map draws; the rest are animation. The tiles are added
                // once their entry exists, in this same order, so the first definition still wins.
                spriteTiles.Add((sprite.Id, frames.Count > 0 ? frames[0] : ToFrame(spriteAttributes)));
            }

            var sheet = new OblivionMobileAtlasSheet(defaultId, path, imageAttributes, pairs, sprites);
            sheets.Add(sheet);
            foreach (var (spriteId, spriteTile) in spriteTiles)
            {
                AddTile(tilesById, repeated, paired, spriteId, spriteTile, sheet);
            }

            if (sheet.IsWholeImage)
            {
                // No sprites: the entry itself is the tile, and its id falls back to the entry's
                // default id when the attribute block omits one.
                AddTile(
                    tilesById, repeated, paired, imageAttributes.Id ?? defaultId, ToFrame(imageAttributes), sheet);
            }
        }

        return new OblivionMobileAtlas(name, prefix, sheets, tilesById, repeated, paired);
    }

    /// <summary>
    ///     Resolves a <c>.jtm</c> tile id to the rectangle to blit and the sheet to blit it from.
    ///     For an animated sprite this is the first frame, which is what a map cell draws.
    /// </summary>
    public bool TryGetTile(byte id, out OblivionMobileFrame frame, out string sheetPath)
    {
        if (_tilesById.TryGetValue(id, out var tile))
        {
            frame = tile.Frame;
            sheetPath = tile.Entry.Path;
            return true;
        }

        frame = default;
        sheetPath = string.Empty;
        return false;
    }

    /// <summary>
    ///     Resolves a tile id to its frame and the image entry it is cut from; the entry, not its path, decides the
    ///     colors (one atlas lists the same PNG twice, once with palette pairs). The frame is the one
    ///     <see cref="TryGetTile" /> gives; an id the atlas does not define gives false, a default frame and null.
    /// </summary>
    public bool TryGetTileEntry(
        byte id, out OblivionMobileFrame frame, [NotNullWhen(true)] out OblivionMobileAtlasSheet? entry)
    {
        if (_tilesById.TryGetValue(id, out var tile))
        {
            frame = tile.Frame;
            entry = tile.Entry;
            return true;
        }

        frame = default;
        entry = null;
        return false;
    }

    /// <summary>
    ///     Reads a presence-mask attribute block: a big-endian u16 mask, then only the flagged
    ///     fields in the fixed order id, sx, sy, w, h, dx, dy, loop, mirror, bit0. Absent fields
    ///     are null (they behave as 0). Bits 15..10 are never set on retail and are rejected — a
    ///     high bit means the walk has lost its place, and continuing would silently mis-tile the
    ///     rest of the file.
    /// </summary>
    private static OblivionMobileAttributes ReadAttributes(ReadOnlySpan<byte> bytes, ref int position, string name)
    {
        var maskStart = position;
        if (position + 2 > bytes.Length)
        {
            throw new InvalidDataException(
                $"'{name}': an attribute mask at byte {position} needs 2 bytes, past the {bytes.Length}-byte file.");
        }

        var mask = BinaryPrimitives.ReadUInt16BigEndian(bytes.Slice(position, 2));
        position += 2;
        if ((mask & OblivionMobileAttributes.ReservedBits) != 0)
        {
            throw new InvalidDataException(
                $"'{name}': the attribute mask at byte {maskStart} is 0x{mask:X4}; bits 15..10 are "
                + "reserved and never set on any retail file.");
        }

        byte? id = Flagged(mask, OblivionMobileAttributes.IdBit)
            ? ReadByte(bytes, ref position, name, $"the id of the attribute block at byte {maskStart}")
            : null;
        ushort? sourceX = Flagged(mask, OblivionMobileAttributes.SourceXBit)
            ? ReadUInt16(bytes, ref position, name, $"the source x of the attribute block at byte {maskStart}")
            : null;
        ushort? sourceY = Flagged(mask, OblivionMobileAttributes.SourceYBit)
            ? ReadUInt16(bytes, ref position, name, $"the source y of the attribute block at byte {maskStart}")
            : null;
        byte? width = Flagged(mask, OblivionMobileAttributes.WidthBit)
            ? ReadByte(bytes, ref position, name, $"the width of the attribute block at byte {maskStart}")
            : null;
        byte? height = Flagged(mask, OblivionMobileAttributes.HeightBit)
            ? ReadByte(bytes, ref position, name, $"the height of the attribute block at byte {maskStart}")
            : null;
        sbyte? offsetX = Flagged(mask, OblivionMobileAttributes.OffsetXBit)
            ? ReadSByte(bytes, ref position, name, $"the x offset of the attribute block at byte {maskStart}")
            : null;
        sbyte? offsetY = Flagged(mask, OblivionMobileAttributes.OffsetYBit)
            ? ReadSByte(bytes, ref position, name, $"the y offset of the attribute block at byte {maskStart}")
            : null;
        sbyte? loop = Flagged(mask, OblivionMobileAttributes.LoopBit)
            ? ReadSByte(bytes, ref position, name, $"the loop flag of the attribute block at byte {maskStart}")
            : null;
        sbyte? mirror = Flagged(mask, OblivionMobileAttributes.MirrorBit)
            ? ReadSByte(bytes, ref position, name, $"the mirror flag of the attribute block at byte {maskStart}")
            : null;
        sbyte? bit0 = Flagged(mask, OblivionMobileAttributes.UnusedBit)
            ? ReadSByte(bytes, ref position, name, $"the bit-0 field of the attribute block at byte {maskStart}")
            : null;

        return new OblivionMobileAttributes(
            mask, id, sourceX, sourceY, width, height, offsetX, offsetY, loop, mirror, bit0);
    }

    private static bool Flagged(ushort mask, int bit)
    {
        return (mask & (1 << bit)) != 0;
    }

    private static OblivionMobileFrame ToFrame(OblivionMobileAttributes attributes)
    {
        return new OblivionMobileFrame(
            attributes.SourceX ?? 0,
            attributes.SourceY ?? 0,
            attributes.Width ?? 0,
            attributes.Height ?? 0,
            attributes.OffsetX ?? 0,
            attributes.OffsetY ?? 0,
            attributes.Mirror is not (null or 0));
    }

    /// <summary>
    ///     Keeps the first definition of <paramref name="id" />, as every build's engine does (its
    ///     loader appends each record to one chain and its lookup returns the first match). A
    ///     repeat is recorded in <paramref name="repeated" /> and never changes
    ///     <paramref name="paired" />: the kept definition's entry decides whether the id is in
    ///     <see cref="PairedTileIds" />.
    /// </summary>
    private static void AddTile(
        Dictionary<byte, (OblivionMobileFrame Frame, OblivionMobileAtlasSheet Entry)> tiles,
        List<byte> repeated,
        HashSet<byte> paired,
        byte id,
        OblivionMobileFrame frame,
        OblivionMobileAtlasSheet entry)
    {
        if (!tiles.TryAdd(id, (frame, entry)))
        {
            repeated.Add(id);
        }
        else if (entry.Pairs.Count > 0)
        {
            paired.Add(id);
        }
    }

    private static byte ReadByte(ReadOnlySpan<byte> bytes, ref int position, string name, string what)
    {
        if (position + 1 > bytes.Length)
        {
            throw new InvalidDataException(
                $"'{name}': {what} would be read at byte {position}, past the {bytes.Length}-byte file.");
        }

        return bytes[position++];
    }

    private static sbyte ReadSByte(ReadOnlySpan<byte> bytes, ref int position, string name, string what)
    {
        return (sbyte)ReadByte(bytes, ref position, name, what);
    }

    private static ushort ReadUInt16(ReadOnlySpan<byte> bytes, ref int position, string name, string what)
    {
        if (position + 2 > bytes.Length)
        {
            throw new InvalidDataException(
                $"'{name}': {what} would be read at byte {position}, past the {bytes.Length}-byte file.");
        }

        var value = BinaryPrimitives.ReadUInt16BigEndian(bytes.Slice(position, 2));
        position += 2;
        return value;
    }

    private static string ReadAscii(ReadOnlySpan<byte> bytes, ref int position, int length, string name, string what)
    {
        if (position + length > bytes.Length)
        {
            throw new InvalidDataException(
                $"'{name}': {what} is {length} bytes at byte {position}, past the {bytes.Length}-byte file.");
        }

        var text = Encoding.ASCII.GetString(bytes.Slice(position, length));
        position += length;
        return text;
    }
}

/// <summary>
///     One image entry of a <c>.cml</c>: a PNG sheet plus how to cut it. An entry with no sprites
///     (<see cref="IsWholeImage" />) is itself a single tile drawn whole, taking its id and offsets
///     from <see cref="ImageAttributes" /> and falling back to <see cref="DefaultId" />.
/// </summary>
/// <param name="DefaultId">Id the entry takes when its attribute block carries none.</param>
/// <param name="Path">JAR resource path of the sheet, e.g. <c>/ts_lvl1.png</c>.</param>
/// <param name="ImageAttributes">The entry's own block; mask 0 for every sheet that has sprites.</param>
/// <param name="Pairs">
///     Raw <c>pairCount * 6</c> pair-table bytes. Each pair is a find RGB and a replace RGB that only
///     the China 2007-9-10 loader applies to the sheet's PNG palette; empty in the other two builds.
///     Applied by <see cref="ApplyPalettePairs" /> when the sheet is drawn.
/// </param>
/// <param name="Sprites">
///     The sprites cut from the sheet, in file order; lookup is by id, and when a file defines an id
///     twice the first definition in file order wins.
/// </param>
internal sealed record OblivionMobileAtlasSheet(
    byte DefaultId,
    string Path,
    OblivionMobileAttributes ImageAttributes,
    IReadOnlyList<byte> Pairs,
    IReadOnlyList<OblivionMobileSprite> Sprites)
{
    /// <summary>True when the entry declares no sprites, i.e. the whole PNG is one tile.</summary>
    public bool IsWholeImage => Sprites.Count == 0;

    /// <summary>
    ///     The key the decoded sheet is cached under: the path for an entry without pairs, else the path, a bar and the
    ///     pair bytes in hex. The China 2007-9-10 engine keys a plain listing by its path and a paired one by the path
    ///     plus a CRC-32 of its pairs (Read, javap <c>e.a(String, int[])</c> offsets 89 to 125 and 473 to 509), so a
    ///     paired and a plain listing of one PNG are two images, and two entries with the same pairs share one. The
    ///     pair bytes stand in for the CRC here: they cannot collide, and the CRC is only the engine's shortcut.
    /// </summary>
    public string ImageKey => Pairs.Count == 0 ? Path : Path + "|" + Convert.ToHexString(Pairs.ToArray());

    /// <summary>
    ///     The sheet's PNG bytes as this entry's image loader sees them (China 2007-9-10; Read, javap
    ///     <c>e.a(String, int[])</c> offsets 270 to 399): every palette entry whose stored RGB equals a pair's find
    ///     color takes that pair's replace color. Each entry is compared by its STORED color with every pair, in pair
    ///     order, so when two pairs share a find the last one wins, and a written color is never compared again (pairs
    ///     do not chain). <c>tRNS</c> is untouched, so an index keeps its alpha whatever its new color.
    ///     <para>
    ///         Returns <paramref name="png" /> itself when the entry has no pairs, when the bytes are not a palette PNG
    ///         or hold no whole <c>PLTE</c> chunk, or when no entry changes; otherwise a copy of the same length in
    ///         which only that chunk's data and CRC differ. It never throws but for null: a second <c>PLTE</c>, a
    ///         missing <c>IEND</c> or bytes after it are kept as they are.
    ///     </para>
    ///     <para>
    ///         Two stated differences from the engine. The engine leaves the <c>PLTE</c> CRC stale (Inferred, not
    ///         checked on a handset, that the handset's decoder ignores it); this rewrites it, because BMT's decoder
    ///         checks it. The engine edits the first <c>PLTE</c> byte run of the file; this walks the chunks, which
    ///         finds the same bytes on every retail sheet (Measured: each of the seven paired sheets holds one
    ///         <c>PLTE</c>, whose type is that first byte run).
    ///     </para>
    /// </summary>
    /// <param name="png">The sheet's file bytes.</param>
    /// <returns>The bytes to decode.</returns>
    public byte[] ApplyPalettePairs(byte[] png)
    {
        ArgumentNullException.ThrowIfNull(png);
        if (Pairs.Count == 0
            || PngImageDecoder.ReadInfo(png) is not { IsPalettized: true }
            || !TryFindPalette(png, out var dataOffset, out var dataLength))
        {
            return png;
        }

        ReadOnlySpan<byte> stored = png.AsSpan(dataOffset, dataLength);
        var palette = stored.ToArray();
        var pairCount = Pairs.Count / OblivionMobileAtlas.PairLength;
        for (var entry = 0; entry + 3 <= palette.Length; entry += 3)
        {
            var color = Rgb(stored[entry], stored[entry + 1], stored[entry + 2]);
            for (var pair = 0; pair < pairCount; pair++)
            {
                var at = pair * OblivionMobileAtlas.PairLength;
                if (Rgb(Pairs[at], Pairs[at + 1], Pairs[at + 2]) != color)
                {
                    continue;
                }

                palette[entry] = Pairs[at + 3];
                palette[entry + 1] = Pairs[at + 4];
                palette[entry + 2] = Pairs[at + 5];
            }
        }

        if (palette.AsSpan().SequenceEqual(stored))
        {
            return png;
        }

        var recolored = (byte[])png.Clone();
        palette.CopyTo(recolored, dataOffset);
        var crc = PkZipParser.ComputeCrc32(recolored.AsSpan(dataOffset - 4, dataLength + 4));
        BinaryPrimitives.WriteUInt32BigEndian(recolored.AsSpan(dataOffset + dataLength, 4), crc);
        return recolored;
    }

    /// <summary>A 24-bit color from its three bytes, high byte first.</summary>
    private static int Rgb(byte red, byte green, byte blue)
    {
        return (red << 16) | (green << 8) | blue;
    }

    /// <summary>
    ///     Walks the chunks from byte 8 (big-endian length, 4-byte type, data, CRC) to the first <c>PLTE</c> whose data
    ///     and CRC lie inside the bytes. False at <c>IEND</c>, at a length that runs past the end, or at the end of the
    ///     bytes. Never throws.
    /// </summary>
    private static bool TryFindPalette(ReadOnlySpan<byte> png, out int dataOffset, out int dataLength)
    {
        dataOffset = 0;
        dataLength = 0;
        var offset = 8;
        while (offset + 8 <= png.Length)
        {
            var length = BinaryPrimitives.ReadUInt32BigEndian(png[offset..]);
            var type = png.Slice(offset + 4, 4);
            if (type.SequenceEqual("IEND"u8))
            {
                return false;
            }

            var end = offset + 12L + length;
            if (end > png.Length)
            {
                return false;
            }

            if (type.SequenceEqual("PLTE"u8))
            {
                dataOffset = offset + 8;
                dataLength = (int)length;
                return true;
            }

            offset = (int)end;
        }

        return false;
    }
}

/// <summary>
///     One sprite of a sheet: an id-keyed animation. A map cell draws <see cref="Frames" />[0];
///     the actor sheets use the later frames for walk/attack cycles. Level atlases are single-frame
///     on 10/10.
/// </summary>
/// <param name="Id">The id a <c>.jtm</c> cell or a script refers to. 0 when the block omits it.</param>
/// <param name="Loops">True when the animation loops rather than holding its last frame.</param>
/// <param name="Attributes">The sprite header's raw block, for callers that need the mask itself.</param>
/// <param name="Frames">The frames in order.</param>
internal sealed record OblivionMobileSprite(
    byte Id,
    bool Loops,
    OblivionMobileAttributes Attributes,
    IReadOnlyList<OblivionMobileFrame> Frames);

/// <summary>
///     One frame rectangle in a sheet, plus the draw offset added to the isometric cell origin.
///     <see cref="OffsetY" /> is negative on tall wall tiles so they rise above their diamond.
///     Five of the 612 retail frames overhang their PNG (the engine clips them); a consumer should
///     clip rather than assume the rectangle fits.
/// </summary>
internal readonly record struct OblivionMobileFrame(
    ushort SourceX,
    ushort SourceY,
    byte Width,
    byte Height,
    sbyte OffsetX,
    sbyte OffsetY,
    bool Mirror);

/// <summary>
///     A decoded presence-mask attribute block. The u16 <see cref="Mask" /> says which of the ten
///     fields follow it, and only those are present in the bytes; an absent field is null here and
///     behaves as 0 in the engine. Bit numbering is from the low end: bit 9 is the id, bit 0 the
///     unused slot. Bits 15..10 are never set (1,173/1,173 retail masks).
/// </summary>
internal readonly record struct OblivionMobileAttributes(
    ushort Mask,
    byte? Id,
    ushort? SourceX,
    ushort? SourceY,
    byte? Width,
    byte? Height,
    sbyte? OffsetX,
    sbyte? OffsetY,
    sbyte? Loop,
    sbyte? Mirror,
    sbyte? Bit0)
{
    /// <summary>Bit 9 (0x200): <c>u8</c> tile/sprite id.</summary>
    public const int IdBit = 9;

    /// <summary>Bit 8 (0x100): <c>u16</c> source x of the frame rectangle.</summary>
    public const int SourceXBit = 8;

    /// <summary>Bit 7 (0x080): <c>u16</c> source y.</summary>
    public const int SourceYBit = 7;

    /// <summary>Bit 6 (0x040): <c>u8</c> frame width. Set on 612/612 retail frames.</summary>
    public const int WidthBit = 6;

    /// <summary>Bit 5 (0x020): <c>u8</c> frame height. Set on 612/612 retail frames.</summary>
    public const int HeightBit = 5;

    /// <summary>Bit 4 (0x010): <c>s8</c> draw offset x.</summary>
    public const int OffsetXBit = 4;

    /// <summary>Bit 3 (0x008): <c>s8</c> draw offset y (negative rises above the cell).</summary>
    public const int OffsetYBit = 3;

    /// <summary>Bit 2 (0x004): <c>s8</c> loop flag; sprite headers only, set on 513/513.</summary>
    public const int LoopBit = 2;

    /// <summary>Bit 1 (0x002): <c>s8</c> mirror flag; actor sheets only, never a level atlas.</summary>
    public const int MirrorBit = 1;

    /// <summary>Bit 0 (0x001): <c>s8</c> slot the reader has but no retail file sets.</summary>
    public const int UnusedBit = 0;

    /// <summary>Bits 15..10, never set on any retail mask; a set bit means the walk is lost.</summary>
    public const ushort ReservedBits = 0xFC00;
}
