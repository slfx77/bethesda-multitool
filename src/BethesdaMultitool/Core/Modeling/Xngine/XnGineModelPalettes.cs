using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Xngine;
using BethesdaMultitool.Core.Imaging;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Xngine;

/// <summary>
///     The typed palettes of one XnGine document (cut-1c plan section 5, "Palette record"; Shared SA1): one
///     <see cref="ScenePalette" /> per distinct palette the document's textures and solid colors use, identified by its
///     document ordinal, each keeping the original bytes with their container and location, the reader-expanded RGBA
///     entries, the expansion rule with its provenance, the transparency rule, and (a BSI image) the image's other
///     palette chunks as auxiliary tables.
/// </summary>
/// <remarks>
///     <para>
///         Two sources. A <c>.COL</c> file (Daggerfall's ART_PAL.COL, Redguard's world palettes): 776 bytes, a u32 length
///         of 776, a u16 magic 0xB123, a u16 version, then 768 full-range 8-bit RGB bytes; encoding
///         <see cref="ScenePaletteEncoding.Rgb8" />, the whole file as the original, entries copied as they are with alpha
///         255 (<see cref="ColRuleId" />; every one of the 22 retail .COL files in both games is laid out so and reaches
///         255 in some component, so a 6-bit reading is refuted). A Battlespire BSI image: the chunk
///         <see cref="BsiDisplayPalette" /> decides, which is its 256-byte <c>HICL</c> on 2,620 of the 2,621 retail
///         images: encoding <see cref="ScenePaletteEncoding.X555" />, the chunk payload as the original, entry <c>t</c>
///         word <c>t &gt;&gt; 1</c> shifted right one bit, read x555 and widened by bit replication
///         <c>(v &lt;&lt; 3) | (v &gt;&gt; 2)</c> (<see cref="BsiDisplayPalette.HighColorRuleId" />, Assumed for the
///         widening; the order and the shift are GAME.EXE's), with the image's <c>CMAP</c> (<see cref="ColorMapEncoding" />)
///         and <c>HTBL</c> (GAME.EXE's light ramp: 32 rows of 128 x555 words whose row 31 is <c>HICL &gt;&gt; 1</c>, see
///         <see cref="BsiLightRamp" />) retained as tables, never applied. An image without an HICL (retail: WHITE.BSI)
///         takes its 768-byte <c>CMAP</c> instead: encoding <see cref="ScenePaletteEncoding.Vga6" />, each component
///         expanded by bit replication <c>(v &lt;&lt; 2) | (v &gt;&gt; 4)</c> (<see cref="Vga6RuleId" />, Assumed per
///         RE-10), its HTBL, if any, retained as a table. Since DF1995-TEXTURES a third: Daggerfall's <c>PAL.RAW</c>,
///         drawn only where the source holds no ART_PAL.COL (<see cref="DaggerfallTexturePalette" />: the 1995 demos):
///         768 bytes of 6-bit VGA components with no header, read by <see cref="DaggerfallPalRaw.Parse" /> (a file of
///         another length or with a component above 63 is refused), encoding <see cref="ScenePaletteEncoding.Vga6" />,
///         container <see cref="PalRawContainer" />, the whole file as the original, each component expanded by bit
///         replication (<see cref="PalRawRuleId" />, Assumed as every BMT 6-bit palette is).
///     </para>
///     <para>
///         ⛔ Until 2026-10-08 every BSI palette was the CMAP, with the HICL as a table. The CMAP holds the HICL's colors
///         in another order and neither of GAME.EXE's draw paths reads it (its 3D renderer reads the HTBL, whose row 31
///         is the HICL, and its 2D picture blitter the HICL itself; see <see cref="BsiDisplayPalette" />), so every
///         Battlespire PNG was a permutation of its picture.
///     </para>
///     <para>
///         Identity and deduplication: one palette per distinct original within one container kind, where "distinct" is
///         the SHA-256 of the original bytes AND of every auxiliary table in order, so two BSI images whose HICLs agree
///         but whose CMAPs or light ramps differ stay two palettes (retail: 689 referenced BSI entries carry 561 distinct
///         CMAPs but 664 distinct CMAP, HICL and HTBL triples; one mesh uses at most 26). The palette's location is the
///         first occurrence's; each image's own native row names the chunk its palette came from.
///     </para>
///     <para>
///         Transparency: no index is transparent (<see cref="OpaqueRuleId" />, Assumed): index 0 stays opaque, as BMT's
///         palettes have always treated these games (alpha is opt-in), and index 0 is rare on mesh textures (slice-2
///         measurement M-I: 29 of 628 referenced Daggerfall records, 5 of 2,030 Redguard records, 62 of 689 Battlespire
///         images). The rule is declared with its empty index list, so the choice is recorded rather than unspecified.
///     </para>
/// </remarks>
internal sealed class XnGineModelPalettes
{
    /// <summary>The container kind of a <c>.COL</c> palette file.</summary>
    public const string ColContainer = "COL";

    /// <summary>The container kind of a Battlespire BSI image's palette chunk.</summary>
    public const string BsiContainer = "BSI";

    /// <summary>The container kind of Daggerfall's headerless 6-bit <c>PAL.RAW</c>.</summary>
    public const string PalRawContainer = "RAW";

    /// <summary>The expansion rule of a Daggerfall <c>PAL.RAW</c>.</summary>
    public const string PalRawRuleId = "bmt.xngine.palette.pal-raw-vga6/1";

    /// <summary>The evidence of <see cref="PalRawRuleId" />.</summary>
    public const string PalRawEvidence =
        "768-byte PAL.RAW of 6-bit VGA components with no header (DaggerfallPalRaw: every component at most 63, as on " +
        "the PAL.RAW of the four Daggerfall demos and the Steam build, measured 2026-11-25), each expanded by bit " +
        "replication (v << 2) | (v >> 4) so 0 maps to 0 and 63 to 255, as every BMT 6-bit palette is (Assumed: the DAC " +
        "holds 6 bits and the 8-bit widening is BMT's); alpha 255 for every entry";

    /// <summary>The expansion rule of a <c>.COL</c> file.</summary>
    public const string ColRuleId = "bmt.xngine.palette.col-rgb8/1";

    /// <summary>The expansion rule of a BSI <c>CMAP</c>, the palette of a BSI image that carries no <c>HICL</c>.</summary>
    public const string Vga6RuleId = "bmt.xngine.palette.vga6-bit-replication/1";

    /// <summary>The transparency rule every XnGine palette declares.</summary>
    public const string OpaqueRuleId = "bmt.xngine.palette.index0-opaque/1";

    /// <summary>The declared encoding of a <c>CMAP</c> retained as a table beside an HICL palette.</summary>
    public const string ColorMapEncoding = "bmt.bsi.cmap/256xrgb6";

    /// <summary>The interpretation rule a retained <c>CMAP</c> table declares.</summary>
    public const string ColorMapTableRuleId = "bmt.bsi.cmap-unread/1";

    /// <summary>The evidence of <see cref="ColorMapTableRuleId" />.</summary>
    public const string ColorMapTableEvidence =
        "256 6-bit VGA RGB triplets holding the HICL's colours in another order (all 128 HICL colours occur in it as " +
        "CMAP >> 1 on 2,618 of 2,620 retail images, at entry 2k on only 12,000 of 335,360 slots); GAME.EXE's 2D picture " +
        "loader copies it to +0x2A of its picture object and nothing draws through it (the 2D blitter sub_14E1C takes the " +
        "HICL on all 101 call sites, the 3D renderer the HTBL; reverse engineering, 2026-10-08); retained, never applied";

    /// <summary>
    ///     The declared encoding of an 8,192-byte <c>HTBL</c>: 32 rows of 128 little-endian x555 words, row-major
    ///     (<see cref="BsiLightRamp" />). Declared <c>bmt.bsi.htbl/16x256xu16le-15bit</c> until 2026-10-08, the
    ///     near-miss reading of the same bytes.
    /// </summary>
    public const string LightRampEncoding = "bmt.bsi.htbl/32x128xu16le-x555";

    /// <summary>The declared encoding of an <c>HTBL</c> of any other length: its bytes, with no shape claimed.</summary>
    public const string LightRampBytesEncoding = "bmt.bsi.htbl/bytes";

    /// <summary>The interpretation rule an 8,192-byte <c>HTBL</c> declares.</summary>
    public const string LightRampRuleId = "bmt.bsi.htbl-light-ramp/2";

    /// <summary>The evidence of <see cref="LightRampRuleId" />.</summary>
    public const string LightRampEvidence =
        "32 rows of 128 x555 words, 8,192 bytes on all 2,517 retail images that carry one; row r channel c is " +
        "floor(H_c (r + 1) / 32) with H = HICL >> 1, so row 31 equals HICL >> 1 (2,517 of 2,517); GAME.EXE's 3D " +
        "renderer (video mode 0x10) draws texel t at light L (1/512-row units, clamped to 0..0x3F00) as the u16 at " +
        "HTBL + 256 (L >> 9) + t, word t / 2 of row L >> 9 since every retail texel is even (GAME.EXE reverse " +
        "engineering and independent verification, 2026-10-08); the 16 x 256 reading of the same bytes is a near " +
        "miss; retained, never applied (a static export has no light level to pick a row)";

    /// <summary>The evidence of <see cref="ColRuleId" />.</summary>
    public const string ColEvidence =
        "776-byte COL: u32 length 776, u16 magic 0xB123, u16 version, then 768 full-range 8-bit RGB bytes copied as they " +
        "are (DaggerfallConnect's palette reader; all 22 retail .COL files of Daggerfall and Redguard carry that header " +
        "and reach component 255, so they are not 6-bit VGA values); alpha 255 for every entry";

    /// <summary>The evidence of <see cref="Vga6RuleId" />.</summary>
    public const string Vga6Evidence =
        "768-byte BSI CMAP of 6-bit VGA components (every component of the 689 mesh-referenced retail CMAPs is at most " +
        "63), each expanded by bit replication (v << 2) | (v >> 4) so 0 maps to 0 and 63 to 255; the replication, as " +
        "opposed to a plain << 2, is Assumed pending RE-10; alpha 255 for every entry; the palette of a BSI image only " +
        "when it carries no HICL (retail: WHITE.BSI alone)";

    /// <summary>The evidence of <see cref="OpaqueRuleId" />.</summary>
    public const string OpaqueEvidence =
        "no palette index is transparent: index 0 stays opaque, as BMT has always drawn these games' mesh textures; " +
        "index 0 is rare on them (slice-2 measurement M-I: 29 of 628 referenced Daggerfall records, 5 of 2,030 Redguard " +
        "records, 62 of 689 Battlespire images) and the transparent reading is not established";

    private readonly Dictionary<string, int> _byIdentity = new(StringComparer.Ordinal);
    private readonly List<ScenePalette> _palettes = [];

    /// <summary>The palettes in document order.</summary>
    public IReadOnlyList<ScenePalette> Palettes => _palettes;

    /// <summary>The transparency rule every palette declares.</summary>
    public static ScenePaletteRule TransparencyRule { get; } =
        new(OpaqueRuleId, SceneValueProvenance.Assumed, OpaqueEvidence);

    /// <summary>The entries of a 768-byte full-range RGB block, alpha 255 (the <see cref="ColRuleId" /> expansion).</summary>
    public static ScenePaletteEntry[] ExpandRgb8(ReadOnlySpan<byte> rgb768)
    {
        return Entries(Palette.FromRgb8(rgb768));
    }

    /// <summary>The entries of a 768-byte 6-bit VGA block, bit-replicated, alpha 255 (the <see cref="Vga6RuleId" /> expansion).</summary>
    public static ScenePaletteEntry[] ExpandVga6(ReadOnlySpan<byte> rgb768)
    {
        return Entries(Palette.FromVga6Bit(rgb768));
    }

    /// <summary>The palette's entries as PLTE bytes (RGB triples in index order).</summary>
    public static byte[] PlteBytes(ScenePalette palette)
    {
        ArgumentNullException.ThrowIfNull(palette);
        var bytes = new byte[palette.Entries.Count * 3];
        for (var i = 0; i < palette.Entries.Count; i++)
        {
            var entry = palette.Entries[i];
            bytes[i * 3] = entry.R;
            bytes[i * 3 + 1] = entry.G;
            bytes[i * 3 + 2] = entry.B;
        }

        return bytes;
    }

    /// <summary>
    ///     The palette's tRNS bytes: empty when it declares no transparent index, else one alpha byte per entry up to the
    ///     last transparent one (0 at a transparent index, the entry's own alpha elsewhere).
    /// </summary>
    public static byte[] TransparencyBytes(ScenePalette palette)
    {
        ArgumentNullException.ThrowIfNull(palette);
        if (palette.TransparentIndices.Count == 0)
        {
            return [];
        }

        var bytes = new byte[palette.TransparentIndices.Max() + 1];
        for (var i = 0; i < bytes.Length; i++)
        {
            bytes[i] = palette.Entries[i].A;
        }

        foreach (var index in palette.TransparentIndices)
        {
            bytes[index] = 0;
        }

        return bytes;
    }

    /// <summary>
    ///     The palette of a <c>.COL</c> file (see the type remarks), added once per distinct file.
    /// </summary>
    /// <param name="file">The loaded file.</param>
    /// <param name="reason">Why the file is not a COL palette, or null.</param>
    /// <returns>The palette ordinal, or null with <paramref name="reason" />.</returns>
    public int? AddCol(XnGineCompanionFile file, out string? reason)
    {
        ArgumentNullException.ThrowIfNull(file);
        var bytes = file.Bytes;
        if (bytes.Length != Palette.ColFileLength ||
            BinaryPrimitives.ReadUInt32LittleEndian(bytes) != Palette.ColFileLength ||
            BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(4)) != Palette.DaggerfallColMagic)
        {
            reason = string.Create(CultureInfo.InvariantCulture,
                $"{file.FileName} is not a 776-byte COL palette (length {bytes.Length}, header u32 " +
                $"{(bytes.Length >= 4 ? BinaryPrimitives.ReadUInt32LittleEndian(bytes) : 0)}, magic 0x" +
                $"{(bytes.Length >= 6 ? BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(4)) : 0):X4})");
            return null;
        }

        reason = null;
        var identity = ColContainer + ":" + file.Sha256;
        if (_byIdentity.TryGetValue(identity, out var known))
        {
            return known;
        }

        var palette = new ScenePalette(file.FileName, ScenePaletteEncoding.Rgb8, ColContainer,
            new ReadOnlyMemory<byte>(bytes),
            ExpandRgb8(bytes.AsSpan(8, Palette.RgbByteCount)), new ScenePaletteRule(ColRuleId,
                SceneValueProvenance.ReverseEngineered, ColEvidence),
            new SceneSourceLocation(file.Identity, "palette", 0, bytes.Length, file.Item.Reference),
            transparentIndices: [], transparencyRule: TransparencyRule);
        return Add(identity, palette);
    }

    /// <summary>
    ///     The palette of a Daggerfall <c>PAL.RAW</c> (see the type remarks), added once per distinct file: the palette
    ///     <c>XnGineModelTextures</c> draws a Daggerfall read's textures and solid colors through when the source holds no
    ///     ART_PAL.COL.
    /// </summary>
    /// <param name="file">The loaded file.</param>
    /// <param name="reason">Why the file is not a 6-bit 768-byte palette, or null.</param>
    /// <returns>The palette ordinal, or null with <paramref name="reason" />.</returns>
    public int? AddPalRaw(XnGineCompanionFile file, out string? reason)
    {
        ArgumentNullException.ThrowIfNull(file);
        var identity = PalRawContainer + ":" + file.Sha256;
        if (_byIdentity.TryGetValue(identity, out var known))
        {
            reason = null;
            return known;
        }

        var palette = CreatePalRaw(file, [], TransparencyRule, out reason);
        return palette is null ? null : Add(identity, palette);
    }

    /// <summary>
    ///     A typed palette of a Daggerfall <c>PAL.RAW</c> (see the type remarks) with the caller's transparency, outside
    ///     any document's palette list: the scene flats build theirs with index 0 transparent, as they build ART_PAL.COL's.
    /// </summary>
    /// <param name="file">The loaded file.</param>
    /// <param name="transparentIndices">The indices the palette declares transparent.</param>
    /// <param name="transparencyRule">The rule those indices follow.</param>
    /// <param name="reason">Why the file is not a 6-bit 768-byte palette, or null.</param>
    /// <returns>The palette, or null with <paramref name="reason" />.</returns>
    public static ScenePalette? CreatePalRaw(XnGineCompanionFile file, IReadOnlyList<int> transparentIndices,
        ScenePaletteRule transparencyRule, out string? reason)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(transparentIndices);
        ArgumentNullException.ThrowIfNull(transparencyRule);
        Palette parsed;
        try
        {
            parsed = DaggerfallPalRaw.Parse(file.Bytes, file.FileName);
        }
        catch (InvalidDataException refusal)
        {
            reason = refusal.Message;
            return null;
        }

        reason = null;
        return new ScenePalette(file.FileName, ScenePaletteEncoding.Vga6, PalRawContainer,
            new ReadOnlyMemory<byte>(file.Bytes), Entries(parsed),
            new ScenePaletteRule(PalRawRuleId, SceneValueProvenance.Assumed, PalRawEvidence),
            new SceneSourceLocation(file.Identity, "palette", 0, file.Bytes.Length, file.Item.Reference),
            transparentIndices: transparentIndices, transparencyRule: transparencyRule);
    }

    /// <summary>
    ///     The palette of a BSI image from the chunk <see cref="BsiDisplayPalette" /> decides (its <c>HICL</c>, else its
    ///     <c>CMAP</c>), with the image's other palette chunks as tables (see the type remarks), added once per distinct
    ///     CMAP, HICL and HTBL.
    /// </summary>
    /// <param name="entry">The loaded (decompressed) BSI entry.</param>
    /// <param name="image">The image's header-only view, whose chunk ranges are used.</param>
    /// <param name="reason">Why the image carries no usable palette chunk, or null.</param>
    /// <returns>The palette ordinal, or null with <paramref name="reason" />.</returns>
    public int? AddBsi(XnGineCompanionFile entry, BsiImageHeader image, out string? reason)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(image);
        var source = BsiDisplayPalette.SourceOf(image);
        if (source == BsiDisplayPaletteSource.None)
        {
            reason = string.Create(CultureInfo.InvariantCulture,
                $"{entry.FileName} image {image.Index} carries neither a 256-byte HICL nor a 768-byte CMAP");
            return null;
        }

        reason = null;
        var bytes = entry.Bytes;
        var identity = BsiContainer + ":" + source + ":CMAP=" + Sha(bytes, image.ColorMap) + ":HICL=" +
                       Sha(bytes, image.HighColor) + ":HTBL=" + Sha(bytes, image.HighColorTable);
        if (_byIdentity.TryGetValue(identity, out var known))
        {
            return known;
        }

        var tables = new List<ScenePaletteTable>(2);
        if (source == BsiDisplayPaletteSource.HighColor && image.ColorMap is { } colorMap)
        {
            var content = bytes.AsSpan(colorMap.Start, colorMap.Length);
            tables.Add(new ScenePaletteTable("CMAP", ColorMapEncoding, BsiContainer, content,
                new SceneSourceLocation(entry.Identity, "CMAP", colorMap.Start, content.Length, entry.Item.Reference),
                new ScenePaletteRule(ColorMapTableRuleId, SceneValueProvenance.ReverseEngineered, ColorMapTableEvidence)));
        }

        if (image.HighColorTable is { } ramp)
        {
            var content = bytes.AsSpan(ramp.Start, ramp.Length);
            var location = new SceneSourceLocation(entry.Identity, "HTBL", ramp.Start, content.Length, entry.Item.Reference);
            tables.Add(content.Length == BsiLightRamp.Length
                ? new ScenePaletteTable("HTBL", LightRampEncoding, BsiContainer, content, location,
                    new ScenePaletteRule(LightRampRuleId, SceneValueProvenance.ReverseEngineered, LightRampEvidence))
                : new ScenePaletteTable("HTBL", LightRampBytesEncoding, BsiContainer, content, location));
        }

        var chunk = source == BsiDisplayPaletteSource.HighColor ? image.HighColor!.Value : image.ColorMap!.Value;
        var original = bytes.AsSpan(chunk.Start, chunk.Length);
        var chunkLocation = new SceneSourceLocation(entry.Identity,
            string.Create(CultureInfo.InvariantCulture, $"image:{image.Index}:{chunk.Name}"), chunk.Start, original.Length,
            entry.Item.Reference);
        var palette = source == BsiDisplayPaletteSource.HighColor
            ? new ScenePalette(entry.FileName, ScenePaletteEncoding.X555, BsiContainer,
                new ReadOnlyMemory<byte>(original.ToArray()), Entries(BsiDisplayPalette.FromHighColor(original)),
                new ScenePaletteRule(BsiDisplayPalette.HighColorRuleId, SceneValueProvenance.Assumed,
                    BsiDisplayPalette.HighColorEvidence),
                chunkLocation, transparentIndices: [], transparencyRule: TransparencyRule, auxiliaryTables: tables)
            : new ScenePalette(entry.FileName, ScenePaletteEncoding.Vga6, BsiContainer,
                new ReadOnlyMemory<byte>(original.ToArray()), ExpandVga6(original),
                new ScenePaletteRule(Vga6RuleId, SceneValueProvenance.Assumed, Vga6Evidence),
                chunkLocation, transparentIndices: [], transparencyRule: TransparencyRule, auxiliaryTables: tables);
        return Add(identity, palette);
    }

    private int Add(string identity, ScenePalette palette)
    {
        if (_palettes.Count == ModelDocument.MaximumPalettes)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"The document would declare more than {ModelDocument.MaximumPalettes} palettes."));
        }

        _palettes.Add(palette);
        _byIdentity[identity] = _palettes.Count - 1;
        return _palettes.Count - 1;
    }

    private static ScenePaletteEntry[] Entries(Palette palette)
    {
        var rgba = palette.Rgba;
        var entries = new ScenePaletteEntry[Palette.EntryCount];
        for (var i = 0; i < entries.Length; i++)
        {
            entries[i] = new ScenePaletteEntry(rgba[i * 4], rgba[i * 4 + 1], rgba[i * 4 + 2], rgba[i * 4 + 3]);
        }

        return entries;
    }

    private static string Sha(ReadOnlySpan<byte> bytes)
    {
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    /// <summary>The SHA-256 of a chunk's payload, or <c>-</c> when the image carries no such chunk.</summary>
    private static string Sha(byte[] bytes, ByteArea? area)
    {
        return area is { } chunk ? Sha(bytes.AsSpan(chunk.Start, chunk.Length)) : "-";
    }
}
