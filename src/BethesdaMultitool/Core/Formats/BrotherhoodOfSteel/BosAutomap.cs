using System.Buffers.Binary;
using System.Globalization;

namespace BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

/// <summary>How a level's automap stores its texels (<see cref="BosAutomap" />).</summary>
internal enum BosAutomapForm
{
    /// <summary>
    ///     PS2: one PSMT4 host transfer (texel BITBLTBUF DPSM 0x14), the texels one raster stream, low nibble first, no row
    ///     padding (10 retail levels, every one at most 512 x 512).
    /// </summary>
    Ps2Direct,

    /// <summary>
    ///     PS2: the GS memory image of the same PSMT4 pages, uploaded as a PSMCT32 rectangle (texel BITBLTBUF DPSM 0) in one
    ///     or two IMAGE packets (44 retail levels).
    /// </summary>
    Ps2Swizzled,

    /// <summary>Xbox: an ordinary P8 texture (<see cref="BosXboxTexture" />), 53 retail levels.</summary>
    XboxP8
}

/// <summary>
///     A Fallout: Brotherhood of Steel level's automap (world header <c>+0x6C</c>, docs/formats/bos-level-worlds.md section
///     13.4), decoded on either console: its size, its index raster, its palette and the RGBA a 2D map layer shows.
/// </summary>
/// <remarks>
///     <para>
///         <b>Source.</b> The PS2 rule is the V-PSMT4 verifier's binding brief (TestOutput/bos-vpsmt4-verify-20261013,
///         investigator TestOutput/bos-vpsmt4-20261013, 2026-10-13, both CONFIRMED against <c>SLUS_205.39</c> and the
///         disc): the automap draw 0x001B07B8, the upload 0x00138E24..0x00138F4C and the TEX0 build 0x00139088..0x001390C4,
///         which never test the texel transfer's DPSM, so both PS2 forms are one PSMT4 picture.
///     </para>
///     <para>
///         <b>PS2 header</b>, a BosTexture-shaped 4-bit texture: <c>+0</c> u16 width, <c>+2</c> u16 height, <c>+4</c> u16
///         GS allocation in 256-byte blocks (reported), <c>+6</c> u16 GIF qwords, <c>+8</c> u16 flags 0x2450 (54 of 54,
///         gated: bit 0x2000 makes the upload patch the texel transfer's DBP), <c>+0xC</c> the low word of TEX0 without TBP0
///         (TBW bits 0..5, PSM bits 6..11 = 0x14 PSMT4, TW, TH, TCC 1, TFX 0), <c>+0x10</c> the GIF offset (0x40 or 0x80).
///         The GIF packets are walked for exactly the <c>+6</c> qwords from the GIF offset (the game sends that many,
///         D2_QWC); a walk that does not end there is refused. The A+D packets are read by <see cref="BosGsAddressData" />;
///         a TRXDIR write starts a transfer and the IMAGE packets after it carry its data.
///     </para>
///     <para>
///         <b>Transfers</b> (54 of 54): the CLUT, BITBLTBUF DBW 1 DPSM 0 (PSMCT32), TRXREG 8 x 2, one IMAGE of 64 bytes: 16
///         little-endian words R, G, B, A (alpha 0..0x80); TEX0 asks for CSM1 with a 16-entry CLUT, so index i reads stored
///         word i (no CSM1 swap: that belongs to 256-entry CLUTs). Then the texels, routed on their BITBLTBUF DPSM, never on
///         the size or the level: 0x14 is <see cref="BosAutomapForm.Ps2Direct" /> (gates DBW == TBW, RRW x RRH == w x h,
///         bytes == 16 ceil(w h / 32); index(u, v) is nibble k = v w + u of the stream, low nibble first); 0 is
///         <see cref="BosAutomapForm.Ps2Swizzled" /> (gates DBW == TBW / 2, RRW == 64 DBW, RRH == 32 ceil(h / 128), bytes
///         == 4 RRW RRH; the closed form of <see cref="SwizzledWord" />); any other DPSM is refused with its value. Both
///         transfers start at TRXPOS (0, 0) with TRXDIR 0, and their BITBLTBUF data sits at GIF <c>+0x10</c> and
///         <c>+0xB0</c>, the two DBP fields the upload patches (<c>sh</c> at gif + 0x14 and gif + 0xB4, 0x00138ED0), so the
///         texel DBP is TEX0's TBP0 and the base cancels.
///     </para>
///     <para>
///         <b>Raster.</b> <see cref="Indices" /> is row-major, u right and v down as stored, exactly as the Xbox P8
///         automap's index raster (53 of 53; flips score NMI 0.10): stored row 0 is the map's SOUTH edge, because the game
///         draws stored rows bottom-up with world +y up (spec 13.4 and 16, V-HAND). <see cref="Palette" /> is packed
///         <c>R | G &lt;&lt; 8 | B &lt;&lt; 16 | A &lt;&lt; 24</c> as stored: 16 entries on the PS2, 256 on the Xbox.
///     </para>
///     <para>
///         <b>Layer color and alpha</b> (<see cref="Rgba" />): what the game draws once a texel is fully revealed. RGB is the
///         palette entry as stored (vertex RGB 0x80 under MODULATE leaves it unchanged; on the Xbox the entry the loader's
///         saturation boost made, see below). The draw (TCC 1, TFX MODULATE,
///         TEST_1 0x3001D, ALPHA_1 0x44) blends with As = (At x Af) &gt;&gt; 7, Af = trunc(reveal byte x edge fade); the
///         reveal grid (one byte per 32-texel cell vertex, set to 255 near the player) and the edge fade are run-time
///         state, so this layer takes Af = 255: alpha 0 where At &lt;= 1 (never drawn at any Af), else
///         min(255, round(255 x ((At x 255) &gt;&gt; 7) / 128)) (<see cref="LayerAlpha" />); As above 128 is clamped to
///         opaque by assumption (how the blend treats it, COLCLAMP, is not read).
///     </para>
///     <para>
///         <b>Xbox.</b> The automap at the Xbox world's <c>+0x6C</c> is an ordinary P8 texture, decoded by
///         <see cref="BosXboxTexture" /> (same width and height as the PS2 twin on 53 of 53). Its alpha scale is ASSUMED:
///         the stored a' reads back as At = a' &gt;&gt; 1 (<see cref="XboxGsAlpha" />), then the PS2 rule. Measured over the
///         53 twins' texels (this package's scratch/scripts/automap.py): the most common a' is 2 At for every PS2 At from
///         2 to 50, but no Xbox draw state was read.
///     </para>
///     <para>
///         <b>Xbox color.</b> The world loader creates the automap through the clump upload 0x00084EC0 (world
///         <c>+0x6C</c>, 0x000888BD), so its palette goes through the loader's saturation boost like every Xbox palette
///         (<see cref="BosXboxTexture.BoostPaletteEntry" />; TestOutput/bos-xbox-boost-re-20261014, independently verified):
///         the header's flags are 0xC454 on 53 of 53, bit 0x08 clear, so <see cref="Rgba" /> carries the boosted RGB
///         (<see cref="IsSaturationBoosted" />) while <see cref="Palette" /> stays as stored. The PS2 has no boost.
///     </para>
/// </remarks>
internal sealed class BosAutomap
{
    /// <summary>Bytes of the PS2 header fields read: through the relocation flag at <c>+0x1C</c>.</summary>
    public const int Ps2HeaderLength = 0x20;

    /// <summary>The flags every PS2 automap stores at <c>+8</c> (54 of 54).</summary>
    public const ushort Ps2Flags = 0x2450;

    /// <summary>Entries of the PS2 CLUT.</summary>
    public const int Ps2ClutEntries = 16;

    /// <summary>Bytes of the PS2 CLUT transfer: 8 x 2 PSMCT32 words.</summary>
    public const int Ps2ClutLength = 64;

    /// <summary>Where the CLUT transfer's BITBLTBUF data sits in the GIF stream (the upload patches its DBP at +0x14).</summary>
    public const int ClutBitbltbufOffset = 0x10;

    /// <summary>Where the texel transfer's BITBLTBUF data sits in the GIF stream (the upload patches its DBP at +0xB4).</summary>
    public const int TexelBitbltbufOffset = 0xB0;

    /// <summary>The largest width or height read (BosTexture's bound; the largest retail automap is 995 x 851).</summary>
    public const int MaximumSide = 2048;

    /// <summary>The lowest GS alpha the draw shows: TEST_1 GREATER 1 discards As &lt;= 1, and At 1 gives As &lt;= 1 at any Af.</summary>
    public const int DrawnAlpha = 2;

    private const int RegisterBitbltbuf = 0x50;
    private const int RegisterTrxpos = 0x51;
    private const int RegisterTrxreg = 0x52;
    private const int RegisterTrxdir = 0x53;
    private const int QwordLength = 16;
    private const int ImageFormat = 2;

    private BosAutomap(string name, BosPlatform platform, BosAutomapForm form, int width, int height, uint[] palette,
        byte[] indices, bool saturationBoosted)
    {
        Name = name;
        Platform = platform;
        Form = form;
        Width = width;
        Height = height;
        Palette = palette;
        Indices = indices;
        IsSaturationBoosted = saturationBoosted;
        Rgba = BuildRgba(platform, palette, saturationBoosted ? BosXboxTexture.BoostPalette(palette) : palette, indices);
    }

    /// <summary>Source name, for messages.</summary>
    public string Name { get; }

    /// <summary>The console the automap was read as.</summary>
    public BosPlatform Platform { get; }

    /// <summary>How the texels are stored.</summary>
    public BosAutomapForm Form { get; }

    /// <summary>The width in texels.</summary>
    public int Width { get; }

    /// <summary>The height in texels.</summary>
    public int Height { get; }

    /// <summary>The palette as stored, <c>R | G &lt;&lt; 8 | B &lt;&lt; 16 | A &lt;&lt; 24</c>: 16 entries (PS2) or 256 (Xbox).</summary>
    public uint[] Palette { get; }

    /// <summary>Row-major indices into <see cref="Palette" />, stored row 0 first (the map's south edge).</summary>
    public byte[] Indices { get; }

    /// <summary>
    ///     Row-major RGBA8 in the same order as <see cref="Indices" />: the palette's RGB as the game draws it (on the Xbox
    ///     through the loader's saturation boost, <see cref="IsSaturationBoosted" />; on the PS2 as stored) and the layer
    ///     alpha of the fully revealed map (see the type remarks).
    /// </summary>
    public byte[] Rgba { get; }

    /// <summary>
    ///     True when <see cref="Rgba" /> carries the Xbox loader's saturation boost: an Xbox automap whose header leaves bit
    ///     <see cref="BosXboxTexture.SaturationSuppressedFlag" /> clear (53 of 53 retail). False on the PS2, which has no
    ///     boost.
    /// </summary>
    public bool IsSaturationBoosted { get; }

    /// <summary>PS2: the header's <c>+4</c>, the GS allocation in 256-byte blocks (reported, not used); 0 on the Xbox.</summary>
    public int AllocationBlocks { get; private init; }

    /// <summary>PS2: the header's <c>+6</c>, the GIF qwords; 0 on the Xbox.</summary>
    public int GifQwords { get; private init; }

    /// <summary>PS2: the header's <c>+0x10</c>, the GIF offset (0x40 or 0x80); 0 on the Xbox.</summary>
    public int GifOffset { get; private init; }

    /// <summary>The header's flags: PS2 <c>+8</c> (0x2450), Xbox <c>+4</c> (0xC454 on 53 of 53).</summary>
    public uint Flags { get; private init; }

    /// <summary>PS2: the header's <c>+0xC</c>, the low word of TEX0 without TBP0; 0 on the Xbox.</summary>
    public uint Packed { get; private init; }

    /// <summary>PS2: TEX0 TBW, the texture buffer width in 64-texel units (2 ceil(w / 128) on 54 of 54); 0 on the Xbox.</summary>
    public int TextureBufferWidth => (int)(Packed & 0x3F);

    /// <summary>PS2: the texel transfer's BITBLTBUF DBW; 0 on the Xbox.</summary>
    public int TransferBufferWidth { get; private init; }

    /// <summary>PS2: the texel transfer's TRXREG RRW; 0 on the Xbox.</summary>
    public int TransferWidth { get; private init; }

    /// <summary>PS2: the texel transfer's TRXREG RRH; 0 on the Xbox.</summary>
    public int TransferHeight { get; private init; }

    /// <summary>PS2: the texel transfer's IMAGE packets (one or two on retail); 0 on the Xbox.</summary>
    public int TexelPackets { get; private init; }

    /// <summary>The GS alpha (0..0x80) of the texel at stored column <paramref name="u" />, row <paramref name="v" />.</summary>
    /// <param name="u">The column, 0 to width - 1.</param>
    /// <param name="v">The stored row, 0 to height - 1.</param>
    /// <returns>The PS2 CLUT alpha, or the Xbox palette alpha read back (<see cref="XboxGsAlpha" />).</returns>
    public int GsAlphaAt(int u, int v)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(u);
        ArgumentOutOfRangeException.ThrowIfNegative(v);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(u, Width);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(v, Height);
        return GsAlpha(Platform, Palette[Indices[v * Width + u]]);
    }

    /// <summary>
    ///     The alpha of a 2D layer showing the fully revealed map (Af = 255): 0 where the draw never shows the texel
    ///     (At &lt;= 1), else min(255, round(255 x ((At x 255) &gt;&gt; 7) / 128)). At 2 gives 6, 0x40 253, 0x41 and up 255.
    /// </summary>
    /// <param name="gsAlpha">The texel's GS alpha At, 0x80 = 1.0.</param>
    /// <returns>The 8-bit layer alpha.</returns>
    public static byte LayerAlpha(int gsAlpha)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(gsAlpha);
        if (gsAlpha < DrawnAlpha)
        {
            return 0;
        }

        var drawn = (gsAlpha * 255) >> 7;
        return (byte)Math.Min(255, (255 * drawn + 64) / 128);
    }

    /// <summary>The GS alpha an Xbox automap's stored palette alpha stands for: a' &gt;&gt; 1 (ASSUMED, see the type remarks).</summary>
    /// <param name="stored">The stored palette alpha a'.</param>
    /// <returns>At.</returns>
    public static int XboxGsAlpha(byte stored)
    {
        return stored >> 1;
    }

    /// <summary>
    ///     The swizzled form's closed form (V-PSMT4, equal to the GS model on all 44 retail levels, 0 of 22,122,962 texels
    ///     differ): texel (u, v) is nibble n of the PSMCT32 word at column x, row y of the uploaded rectangle, with
    ///     u' = u &amp; 127, v' = v &amp; 127, x = 64 (u &gt;&gt; 7) + 8 ((v' &gt;&gt; 4) &amp; 7) + ((u' &amp; 7) ^ 4 (((v' &gt;&gt; 1) ^ (v' &gt;&gt; 2)) &amp; 1)),
    ///     y = 32 (v &gt;&gt; 7) + 8 ((u' &gt;&gt; 5) &amp; 3) + 2 ((v' &gt;&gt; 2) &amp; 3) + (v' &amp; 1), n = 2 ((u' &gt;&gt; 3) &amp; 3) + ((v' &gt;&gt; 1) &amp; 1).
    /// </summary>
    /// <param name="u">The texel column.</param>
    /// <param name="v">The texel row.</param>
    /// <returns>The word's column and row in the PSMCT32 rectangle and the nibble in the word (0 = bits 0..3).</returns>
    public static (int X, int Y, int Nibble) SwizzledWord(int u, int v)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(u);
        ArgumentOutOfRangeException.ThrowIfNegative(v);
        var pu = u & 127;
        var pv = v & 127;
        var x = 64 * (u >> 7) + 8 * ((pv >> 4) & 7) + ((pu & 7) ^ (4 * (((pv >> 1) ^ (pv >> 2)) & 1)));
        var y = 32 * (v >> 7) + 8 * ((pu >> 5) & 3) + 2 * ((pv >> 2) & 3) + (pv & 1);
        var nibble = 2 * ((pu >> 3) & 3) + ((pv >> 1) & 1);
        return (x, y, nibble);
    }

    /// <summary>Decodes a world's automap as the world's console (see the type remarks), reporting why rather than throwing.</summary>
    /// <param name="world">The parsed world.</param>
    /// <param name="automap">The automap on success.</param>
    /// <param name="error">Why it does not decode, on failure.</param>
    /// <returns>True when the automap decodes.</returns>
    public static bool TryRead(BosWorldFile world, out BosAutomap automap, out string error)
    {
        ArgumentNullException.ThrowIfNull(world);
        automap = null!;
        var name = world.Name + " automap";
        if (world.Header.AutomapOffset == 0)
        {
            error = world.Name + ": the world has no automap (header +0x6C is 0).";
            return false;
        }

        if (world.Automap.IsEmpty)
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"{name}: its header at +0x{world.Header.AutomapOffset:X} gives no extent inside the {world.Section.Length}-byte world section.");
            return false;
        }

        return world.Platform == BosPlatform.Ps2
            ? TryParsePs2(world.Automap.Span, name, out automap, out error)
            : TryParseXbox(world.Automap.Span, name, out automap, out error);
    }

    /// <summary>Decodes an Xbox automap: a P8 texture (<see cref="BosXboxTexture" />), reporting why rather than throwing.</summary>
    /// <param name="bytes">The automap, from its header.</param>
    /// <param name="name">A name for messages.</param>
    /// <param name="automap">The automap on success.</param>
    /// <param name="error">Why it does not decode, on failure.</param>
    /// <returns>True when the automap decodes.</returns>
    public static bool TryParseXbox(ReadOnlySpan<byte> bytes, string name, out BosAutomap automap, out string error)
    {
        ArgumentNullException.ThrowIfNull(name);
        automap = null!;
        if (!BosXboxTexture.TryParse(bytes, name, out var texture, out error))
        {
            return false;
        }

        automap = new BosAutomap(name, BosPlatform.Xbox, BosAutomapForm.XboxP8, texture.Width, texture.Height,
            texture.Palette, texture.Indices, texture.IsSaturationBoosted)
        {
            Flags = texture.Flags
        };
        return true;
    }

    /// <summary>Decodes a PS2 automap (see the type remarks), reporting why rather than throwing.</summary>
    /// <param name="bytes">The automap, from its header; at least through its GIF packets.</param>
    /// <param name="name">A name for messages.</param>
    /// <param name="automap">The automap on success.</param>
    /// <param name="error">Why it does not decode, on failure.</param>
    /// <returns>True when the automap decodes.</returns>
    public static bool TryParsePs2(ReadOnlySpan<byte> bytes, string name, out BosAutomap automap, out string error)
    {
        ArgumentNullException.ThrowIfNull(name);
        automap = null!;
        var culture = CultureInfo.InvariantCulture;
        if (bytes.Length < Ps2HeaderLength)
        {
            error = string.Create(culture,
                $"{name}: {bytes.Length} bytes is shorter than the {Ps2HeaderLength}-byte automap header.");
            return false;
        }

        var width = (int)BinaryPrimitives.ReadUInt16LittleEndian(bytes);
        var height = (int)BinaryPrimitives.ReadUInt16LittleEndian(bytes[2..]);
        var allocation = (int)BinaryPrimitives.ReadUInt16LittleEndian(bytes[4..]);
        var qwords = (int)BinaryPrimitives.ReadUInt16LittleEndian(bytes[6..]);
        var flags = BinaryPrimitives.ReadUInt16LittleEndian(bytes[8..]);
        var packed = BinaryPrimitives.ReadUInt32LittleEndian(bytes[0xC..]);
        var gifOffset = BinaryPrimitives.ReadUInt32LittleEndian(bytes[0x10..]);
        var textureBufferWidth = (int)(packed & 0x3F);
        var pixelFormat = (int)((packed >> 6) & 0x3F);
        if (width is 0 or > MaximumSide || height is 0 or > MaximumSide)
        {
            error = string.Create(culture,
                $"{name}: {width} x {height} texels, outside 1 to {MaximumSide} on a side.");
            return false;
        }

        if (flags != Ps2Flags)
        {
            error = string.Create(culture,
                $"{name}: flags 0x{flags:X4} at +8, not the 0x{Ps2Flags:X4} every PS2 automap stores.");
            return false;
        }

        if (pixelFormat != BosGsLayout.Psmt4)
        {
            error = string.Create(culture,
                $"{name}: TEX0 at +0xC names PSM 0x{pixelFormat:X2}, not PSMT4 (0x{BosGsLayout.Psmt4:X2}).");
            return false;
        }

        if (64L * textureBufferWidth < width)
        {
            error = string.Create(culture,
                $"{name}: TEX0 TBW {textureBufferWidth} is {64 * textureBufferWidth} texels wide, narrower than the {width}-texel image.");
            return false;
        }

        if (gifOffset < Ps2HeaderLength || gifOffset % QwordLength != 0 || qwords == 0 ||
            gifOffset + (long)QwordLength * qwords > bytes.Length)
        {
            error = string.Create(culture,
                $"{name}: {qwords} GIF qwords at +0x{gifOffset:X} do not lie inside the {bytes.Length}-byte automap past its header.");
            return false;
        }

        var gif = bytes.Slice((int)gifOffset, QwordLength * qwords);
        if (!TryWalk(gif, name, qwords, out var transfers, out error) ||
            !TryCheckTransfers(transfers, name, out error) ||
            !TryReadClut(gif, transfers[0], name, out var palette, out error))
        {
            return false;
        }

        var texels = transfers[1];
        if (!TryReadTexels(gif, texels, width, height, textureBufferWidth, name, out var form, out var indices,
                out error))
        {
            return false;
        }

        automap = new BosAutomap(name, BosPlatform.Ps2, form, width, height, palette, indices, false)
        {
            AllocationBlocks = allocation,
            GifQwords = qwords,
            GifOffset = (int)gifOffset,
            Flags = flags,
            Packed = packed,
            TransferBufferWidth = texels.BufferWidth,
            TransferWidth = texels.Width,
            TransferHeight = texels.Height,
            TexelPackets = texels.Images.Count
        };
        return true;
    }

    /// <summary>The GS alpha a palette entry stands for: the PS2 CLUT alpha, or the Xbox alpha read back.</summary>
    private static int GsAlpha(BosPlatform platform, uint color)
    {
        var stored = (byte)(color >> 24);
        return platform == BosPlatform.Ps2 ? stored : XboxGsAlpha(stored);
    }

    /// <summary>The layer RGBA: RGB from the drawn palette, alpha from the stored one (the boost never changes alpha).</summary>
    private static byte[] BuildRgba(BosPlatform platform, uint[] palette, uint[] drawn, byte[] indices)
    {
        var alpha = new byte[palette.Length];
        for (var i = 0; i < palette.Length; i++)
        {
            alpha[i] = LayerAlpha(GsAlpha(platform, palette[i]));
        }

        var rgba = new byte[indices.Length * 4];
        for (var texel = 0; texel < indices.Length; texel++)
        {
            var index = indices[texel];
            var color = drawn[index];
            var at = texel * 4;
            rgba[at] = (byte)(color & 0xFF);
            rgba[at + 1] = (byte)((color >> 8) & 0xFF);
            rgba[at + 2] = (byte)((color >> 16) & 0xFF);
            rgba[at + 3] = alpha[index];
        }

        return rgba;
    }

    /// <summary>
    ///     Walks the GIF packets of exactly <paramref name="qwords" /> qwords: an IMAGE packet (FLG 2) carries data for the
    ///     transfer the last TRXDIR write started; any other packet must be one PACKED A+D packet (<see cref="BosGsAddressData" />)
    ///     writing only BITBLTBUF, TRXPOS, TRXREG and TRXDIR. A packet running past the declared end, an empty tag (the
    ///     packets ending before it) and an IMAGE packet before any transfer are refused.
    /// </summary>
    private static bool TryWalk(ReadOnlySpan<byte> gif, string name, int qwords, out List<Transfer> transfers,
        out string error)
    {
        var culture = CultureInfo.InvariantCulture;
        var found = new List<Transfer>(2);
        transfers = found;
        ulong bitbltbuf = 0;
        ulong trxpos = 0;
        ulong trxreg = 0;
        var bitbltbufOffset = -1;
        var at = 0;
        while (at < gif.Length)
        {
            var tag = BinaryPrimitives.ReadUInt64LittleEndian(gif[at..]);
            var loops = (int)(tag & 0x7FFF);
            var format = (int)((tag >> 58) & 3);
            if (loops == 0)
            {
                error = string.Create(culture,
                    $"{name}: an empty GIF tag at GIF +0x{at:X}: the packets end before the declared {qwords} qwords.");
                return false;
            }

            var length = QwordLength * (1 + loops);
            if (length > gif.Length - at)
            {
                error = string.Create(culture,
                    $"{name}: the GIF packet at GIF +0x{at:X} ({loops} qwords) runs past the declared {qwords} qwords.");
                return false;
            }

            if (format == ImageFormat)
            {
                if (found.Count == 0)
                {
                    error = string.Create(culture,
                        $"{name}: the IMAGE packet at GIF +0x{at:X} comes before any transfer starts (no TRXDIR written).");
                    return false;
                }

                found[^1].Images.Add((at + QwordLength, loops * QwordLength));
            }
            else if (BosGsAddressData.TryRead(gif.Slice(at, length), out var writes))
            {
                for (var i = 0; i < writes.Count; i++)
                {
                    var write = writes[i];
                    switch (write.Register)
                    {
                        case RegisterBitbltbuf:
                            bitbltbuf = write.Value;
                            bitbltbufOffset = at + QwordLength * (1 + i);
                            break;
                        case RegisterTrxpos:
                            trxpos = write.Value;
                            break;
                        case RegisterTrxreg:
                            trxreg = write.Value;
                            break;
                        case RegisterTrxdir:
                            found.Add(new Transfer(bitbltbuf, bitbltbufOffset, trxpos, trxreg, write.Value));
                            break;
                        default:
                            error = string.Create(culture,
                                $"{name}: the A+D packet at GIF +0x{at:X} writes GS register 0x{write.Register:X2}, which no automap transfer sets.");
                            return false;
                    }
                }
            }
            else
            {
                error = string.Create(culture,
                    $"{name}: the GIF tag at GIF +0x{at:X} is neither one PACKED A+D packet nor an IMAGE packet (FLG {format}).");
                return false;
            }

            at += length;
        }

        error = string.Empty;
        return true;
    }

    /// <summary>Two transfers, each host to local at TRXPOS (0, 0), their BITBLTBUF where the upload patches the DBP.</summary>
    private static bool TryCheckTransfers(List<Transfer> transfers, string name, out string error)
    {
        var culture = CultureInfo.InvariantCulture;
        if (transfers.Count != 2)
        {
            error = string.Create(culture,
                $"{name}: {transfers.Count} transfers, not the two every automap makes (the CLUT, then the texels).");
            return false;
        }

        for (var i = 0; i < transfers.Count; i++)
        {
            var transfer = transfers[i];
            if (transfer.Images.Count == 0)
            {
                error = string.Create(culture, $"{name}: transfer {i} carries no IMAGE packet.");
                return false;
            }

            if (transfer.Direction != 0)
            {
                error = string.Create(culture,
                    $"{name}: transfer {i} has TRXDIR {transfer.Direction}, not 0 (host to local).");
                return false;
            }

            if (transfer.Position != 0)
            {
                error = string.Create(culture,
                    $"{name}: transfer {i} has TRXPOS 0x{transfer.Position:X}; the decode needs (0, 0) with DIR 0.");
                return false;
            }
        }

        if (transfers[0].BitbltbufOffset != ClutBitbltbufOffset ||
            transfers[1].BitbltbufOffset != TexelBitbltbufOffset)
        {
            error = string.Create(culture,
                $"{name}: the BITBLTBUF writes sit at GIF +0x{transfers[0].BitbltbufOffset:X} and +0x{transfers[1].BitbltbufOffset:X}, not +0x{ClutBitbltbufOffset:X} and +0x{TexelBitbltbufOffset:X}, where the upload patches their DBP (0x00138ED0).");
            return false;
        }

        error = string.Empty;
        return true;
    }

    /// <summary>The CLUT: one 8 x 2 PSMCT32 transfer at DBW 1, index i = stored word i.</summary>
    private static bool TryReadClut(ReadOnlySpan<byte> gif, Transfer clut, string name, out uint[] palette,
        out string error)
    {
        palette = [];
        if (clut.BufferWidth != 1 || clut.PixelFormat != BosGsLayout.Psmct32 || clut.Width != 8 || clut.Height != 2 ||
            clut.Images.Count != 1 || clut.Length != Ps2ClutLength)
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"{name}: the first transfer is not the 8 x 2 PSMCT32 CLUT (BITBLTBUF DBW {clut.BufferWidth}, DPSM 0x{clut.PixelFormat:X2}, TRXREG {clut.Width} x {clut.Height}, {clut.Length} bytes in {clut.Images.Count} IMAGE packets).");
            return false;
        }

        var data = gif.Slice(clut.Images[0].Offset, Ps2ClutLength);
        palette = new uint[Ps2ClutEntries];
        for (var i = 0; i < palette.Length; i++)
        {
            palette[i] = BinaryPrimitives.ReadUInt32LittleEndian(data[(4 * i)..]);
        }

        error = string.Empty;
        return true;
    }

    /// <summary>The texels, routed on the second transfer's BITBLTBUF DPSM (see the type remarks).</summary>
    private static bool TryReadTexels(ReadOnlySpan<byte> gif, Transfer texels, int width, int height,
        int textureBufferWidth, string name, out BosAutomapForm form, out byte[] indices, out string error)
    {
        var culture = CultureInfo.InvariantCulture;
        form = BosAutomapForm.Ps2Direct;
        indices = [];
        var data = texels.Concatenate(gif);
        switch (texels.PixelFormat)
        {
            case BosGsLayout.Psmt4:
            {
                var expected = QwordLength * (((long)width * height + 31) / 32);
                if (texels.BufferWidth != textureBufferWidth || (long)texels.Width * texels.Height != (long)width * height ||
                    data.Length != expected)
                {
                    error = string.Create(culture,
                        $"{name}: the direct (PSMT4) transfer is DBW {texels.BufferWidth}, {texels.Width} x {texels.Height}, {data.Length} bytes; the {width} x {height} image needs DBW {textureBufferWidth} (TEX0 TBW), {width * height} texels and {expected} bytes.");
                    return false;
                }

                indices = new byte[width * height];
                for (var k = 0; k < indices.Length; k++)
                {
                    indices[k] = (byte)((data[k >> 1] >> (4 * (k & 1))) & 0xF);
                }

                break;
            }
            case BosGsLayout.Psmct32:
            {
                var pageRows = (height + 127) / 128;
                var expectedWidth = 64 * texels.BufferWidth;
                var expectedHeight = 32 * pageRows;
                if (2 * texels.BufferWidth != textureBufferWidth || texels.Width != expectedWidth ||
                    texels.Height != expectedHeight || data.Length != 4L * texels.Width * texels.Height)
                {
                    error = string.Create(culture,
                        $"{name}: the swizzled (PSMCT32) transfer is DBW {texels.BufferWidth}, {texels.Width} x {texels.Height}, {data.Length} bytes; TEX0 TBW {textureBufferWidth} and {height} rows need DBW {textureBufferWidth / 2}, {32 * textureBufferWidth} x {expectedHeight} and four bytes a word.");
                    return false;
                }

                form = BosAutomapForm.Ps2Swizzled;
                indices = new byte[width * height];
                var stride = texels.Width;
                for (var v = 0; v < height; v++)
                {
                    for (var u = 0; u < width; u++)
                    {
                        var (x, y, nibble) = SwizzledWord(u, v);
                        var word = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(4 * (y * stride + x)));
                        indices[v * width + u] = (byte)((word >> (4 * nibble)) & 0xF);
                    }
                }

                break;
            }
            default:
                error = string.Create(culture,
                    $"{name}: the texel transfer's BITBLTBUF DPSM is 0x{texels.PixelFormat:X2}, neither PSMT4 (0x14, direct) nor PSMCT32 (0, the PSMT4 pages' memory image).");
                return false;
        }

        error = string.Empty;
        return true;
    }

    /// <summary>One host-to-local transfer: the register state its TRXDIR write started it with, and its IMAGE packets.</summary>
    private sealed class Transfer(ulong bitbltbuf, int bitbltbufOffset, ulong position, ulong size, ulong direction)
    {
        /// <summary>Where the BITBLTBUF write in effect was made, in the GIF stream (-1 for none).</summary>
        public int BitbltbufOffset { get; } = bitbltbufOffset;

        /// <summary>TRXPOS as written.</summary>
        public ulong Position { get; } = position;

        /// <summary>TRXDIR as written.</summary>
        public ulong Direction { get; } = direction;

        /// <summary>BITBLTBUF DBW.</summary>
        public int BufferWidth { get; } = (int)((bitbltbuf >> 48) & 0x3F);

        /// <summary>BITBLTBUF DPSM.</summary>
        public int PixelFormat { get; } = (int)((bitbltbuf >> 56) & 0x3F);

        /// <summary>TRXREG RRW.</summary>
        public int Width { get; } = (int)(size & 0xFFF);

        /// <summary>TRXREG RRH.</summary>
        public int Height { get; } = (int)((size >> 32) & 0xFFF);

        /// <summary>The IMAGE packets' data, in order: offset in the GIF stream and length.</summary>
        public List<(int Offset, int Length)> Images { get; } = [];

        /// <summary>Bytes of IMAGE data.</summary>
        public long Length => Images.Sum(static image => (long)image.Length);

        /// <summary>The IMAGE packets' data concatenated, one transfer continuing across packets.</summary>
        public byte[] Concatenate(ReadOnlySpan<byte> gif)
        {
            var data = new byte[Length];
            var at = 0;
            foreach (var (offset, length) in Images)
            {
                gif.Slice(offset, length).CopyTo(data.AsSpan(at));
                at += length;
            }

            return data;
        }
    }
}
