using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Imaging;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Xngine;

/// <summary>
///     The typed palettes of one XnGine document (cut-1c plan section 5, "Palette record"; Shared SA1): one
///     <see cref="ScenePalette" /> per distinct palette the document's textures and solid colors use, identified by its
///     document ordinal, each keeping the original bytes with their container and location, the reader-expanded RGBA
///     entries, the expansion rule with its provenance, the transparency rule, and (a BSI CMAP) the HICL and HTBL tables
///     as auxiliary tables.
/// </summary>
/// <remarks>
///     <para>
///         Two sources. A <c>.COL</c> file (Daggerfall's ART_PAL.COL, Redguard's world palettes): 776 bytes, a u32 length
///         of 776, a u16 magic 0xB123, a u16 version, then 768 full-range 8-bit RGB bytes; encoding
///         <see cref="ScenePaletteEncoding.Rgb8" />, the whole file as the original, entries copied as they are with alpha
///         255 (<see cref="ColRuleId" />; every one of the 22 retail .COL files in both games is laid out so and reaches
///         255 in some component, so a 6-bit reading is refuted). A Battlespire BSI image's 768-byte <c>CMAP</c> chunk:
///         encoding <see cref="ScenePaletteEncoding.Vga6" />, the chunk payload as the original, each component expanded
///         by bit replication <c>(v &lt;&lt; 2) | (v &gt;&gt; 4)</c> (<see cref="Vga6RuleId" />, Assumed per RE-10; every
///         component of the 689 referenced retail CMAPs is at most 63), and the image's <c>HICL</c> (128 15-bit colors)
///         and <c>HTBL</c> (the measured 16-step light ramp) retained as tables, never applied.
///     </para>
///     <para>
///         Identity and deduplication: one palette per distinct original within one container kind, where "distinct" is
///         the SHA-256 of the original bytes AND of every auxiliary table in order, so two BSI images whose CMAPs agree
///         but whose light ramps differ stay two palettes (retail: 689 referenced BSI entries carry 561 distinct CMAPs
///         but 664 distinct CMAP, HICL and HTBL triples; one mesh uses at most 26). The palette's location is the first
///         occurrence's; each image's own native row names the chunk its palette came from.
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

    /// <summary>The container kind of a Battlespire BSI image's <c>CMAP</c>.</summary>
    public const string BsiContainer = "BSI";

    /// <summary>The expansion rule of a <c>.COL</c> file.</summary>
    public const string ColRuleId = "bmt.xngine.palette.col-rgb8/1";

    /// <summary>The expansion rule of a BSI <c>CMAP</c>.</summary>
    public const string Vga6RuleId = "bmt.xngine.palette.vga6-bit-replication/1";

    /// <summary>The transparency rule every XnGine palette declares.</summary>
    public const string OpaqueRuleId = "bmt.xngine.palette.index0-opaque/1";

    /// <summary>The <c>HICL</c> table's declared encoding.</summary>
    public const string HighColorEncoding = "bmt.bsi.hicl/128xu16le-15bit";

    /// <summary>The <c>HTBL</c> table's declared encoding.</summary>
    public const string LightRampEncoding = "bmt.bsi.htbl/16x256xu16le-15bit";

    /// <summary>The evidence of <see cref="ColRuleId" />.</summary>
    public const string ColEvidence =
        "776-byte COL: u32 length 776, u16 magic 0xB123, u16 version, then 768 full-range 8-bit RGB bytes copied as they " +
        "are (DaggerfallConnect's palette reader; all 22 retail .COL files of Daggerfall and Redguard carry that header " +
        "and reach component 255, so they are not 6-bit VGA values); alpha 255 for every entry";

    /// <summary>The evidence of <see cref="Vga6RuleId" />.</summary>
    public const string Vga6Evidence =
        "768-byte BSI CMAP of 6-bit VGA components (every component of the 689 mesh-referenced retail CMAPs is at most " +
        "63), each expanded by bit replication (v << 2) | (v >> 4) so 0 maps to 0 and 63 to 255; the replication, as " +
        "opposed to a plain << 2, is Assumed pending RE-10; alpha 255 for every entry";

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
    ///     The palette of a BSI image's <c>CMAP</c> with its <c>HICL</c> and <c>HTBL</c> tables (see the type remarks),
    ///     added once per distinct byte triple.
    /// </summary>
    /// <param name="entry">The loaded (decompressed) BSI entry.</param>
    /// <param name="image">The image's header-only view, whose chunk ranges are used.</param>
    /// <param name="reason">Why the image carries no usable CMAP, or null.</param>
    /// <returns>The palette ordinal, or null with <paramref name="reason" />.</returns>
    public int? AddCmap(XnGineCompanionFile entry, BsiImageHeader image, out string? reason)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(image);
        if (image.ColorMap is not { } colorMap)
        {
            reason = string.Create(CultureInfo.InvariantCulture,
                $"{entry.FileName} image {image.Index} carries no 768-byte CMAP");
            return null;
        }

        reason = null;
        var bytes = entry.Bytes;
        var cmap = bytes.AsSpan(colorMap.Start, colorMap.End - colorMap.Start);
        var tables = new List<ScenePaletteTable>(2);
        var identity = BsiContainer + ":" + Sha(cmap);
        if (image.HighColor is { } highColor)
        {
            var content = bytes.AsSpan(highColor.Start, highColor.End - highColor.Start);
            identity += ":HICL=" + Sha(content);
            tables.Add(new ScenePaletteTable("HICL", HighColorEncoding, BsiContainer, content,
                new SceneSourceLocation(entry.Identity, "HICL", highColor.Start, content.Length, entry.Item.Reference),
                new ScenePaletteRule("bmt.bsi.hicl-even-slots/1", SceneValueProvenance.ReverseEngineered,
                    "128 15-bit colors the reference (ariscop/battlespire-tools) expands into the even slots of a " +
                    "256-entry palette; retained, never applied (retail images index all 256 entries)")));
        }

        if (image.HighColorTable is { } ramp)
        {
            var content = bytes.AsSpan(ramp.Start, ramp.End - ramp.Start);
            identity += ":HTBL=" + Sha(content);
            tables.Add(new ScenePaletteTable("HTBL", LightRampEncoding, BsiContainer, content,
                new SceneSourceLocation(entry.Identity, "HTBL", ramp.Start, content.Length, entry.Item.Reference),
                new ScenePaletteRule("bmt.bsi.htbl-light-ramp/1", SceneValueProvenance.ReverseEngineered,
                    "a 16-step linear light ramp of the palette, 256 15-bit colors per step (measured on all 1,937 " +
                    "retail BSI entries that carry one: step i is i/15 of full brightness to within a percent); " +
                    "retained, never applied (a static export has no light level to pick a step)")));
        }

        if (_byIdentity.TryGetValue(identity, out var known))
        {
            return known;
        }

        var palette = new ScenePalette(entry.FileName, ScenePaletteEncoding.Vga6, BsiContainer,
            new ReadOnlyMemory<byte>(cmap.ToArray()),
            ExpandVga6(cmap), new ScenePaletteRule(Vga6RuleId, SceneValueProvenance.Assumed, Vga6Evidence),
            new SceneSourceLocation(entry.Identity, string.Create(CultureInfo.InvariantCulture, $"image:{image.Index}:CMAP"),
                colorMap.Start, cmap.Length, entry.Item.Reference),
            transparentIndices: [], transparencyRule: TransparencyRule, auxiliaryTables: tables);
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
}
