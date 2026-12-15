using System.Buffers.Binary;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Imaging;

namespace BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

/// <summary>One host-to-local IMAGE transfer inside a <see cref="BosTexture" />.</summary>
/// <param name="Index">Position among the texture's transfers (0 is the CLUT when the texture has one).</param>
/// <param name="BasePointer">
///     BITBLTBUF DBP — the destination in 256-byte GS words-of-64 units (0 in every file; relocated
///     at run time).
/// </param>
/// <param name="BufferWidth">BITBLTBUF DBW — the destination buffer width in 64-pixel pages.</param>
/// <param name="PixelFormat">BITBLTBUF DPSM — 0 (PSMCT32) on every shipped transfer.</param>
/// <param name="X">TRXPOS DSAX — destination x in PSMCT32 pixels.</param>
/// <param name="Y">TRXPOS DSAY — destination y.</param>
/// <param name="Width">TRXREG RRW.</param>
/// <param name="Height">TRXREG RRH.</param>
/// <param name="DataOffset">Offset of the image data inside the section.</param>
/// <param name="Length">Bytes of image data (== Width × Height × 4).</param>
internal readonly record struct BosTextureUpload(
    int Index,
    int BasePointer,
    int BufferWidth,
    int PixelFormat,
    int X,
    int Y,
    int Width,
    int Height,
    int DataOffset,
    int Length);

/// <summary>
///     A <c>.tex</c> texture of Fallout: Brotherhood of Steel — a 128-byte header followed by the
///     GS GIF packets that upload it, kept as a memory image the engine relocates in place
///     (<c>0x0019F0E8</c>: <c>+0x1c</c> 0 → −1, <c>+0x10</c> += base). Original RE 2026-09-07 against
///     <c>SLUS_205.39</c> and the disc; visual oracle passed on the logo, the perk drawings and the
///     loading screen.
///     <para>
///         Header (LE): <c>+0</c> u16 width · <c>+2</c> u16 height · <c>+4</c> u16 · <c>+6</c> u16
///         payload QWORDS, <c>+6 × 16 + 0x80</c> the section size or, on 107 sections, followed by a zero pad
///         (see below) · <c>+8</c> u32 flags (bit
///         <c>0x20</c> = true colour, 3 of 2,983; <c>0x100</c> = font glyph ranges, only inside
///         <c>.fnt</c>) · <c>+0xc</c> the low word of a TEX0 without its TBP0: bits 0–5 TBW (the PSMT8
///         buffer width in 64-texel units, 2 × the transfer's DBW), 6–11 PSM (0x13 = PSMT8, 0 on the
///         three true-colour),
///         <b>
///             12–15 TW = ceil(log2 width) and 16–19 TH = ceil(log2 height) on
///             2,983 of 2,983
///         </b>
///         , bit 20 TCC = 1 (RGBA) on all, bits 21–22 TFX = 3 (HIGHLIGHT2) on 2,631
///         / 0 (MODULATE) on 352, nothing above (measured 2026-09-07, re-counted 2026-10-12) · <c>+0x10</c>
///         = 0x80, the GIF offset · <c>+0x1c</c> = 0, the relocation flag. Then, from <c>+0x80</c>:
///         an A+D packet (<c>BITBLTBUF</c>/<c>TRXPOS</c>/<c>TRXREG</c>/<c>TRXDIR</c>) and an IMAGE
///         packet per transfer — the first a 16×16 PSMCT32 image that is the 256-entry CLUT in CSM1
///         order, the rest the pixels <b>as PSMCT32 at half the width and height</b>, i.e. PSMT8
///         texels in the GS block layout (<see cref="BosGsLayout" />). Non-power-of-two art splits
///         the pixels over several rectangles placed by <c>TRXPOS</c>.
///     </para>
///     <para>
///         ⚑ Measured over all 227 clumps: 2,983 sections are <c>.tex</c>-shaped (2,876 exact, 107 padded); the
///         packet walk consumes every declared payload exactly (2,983/2,983); every transfer is PSMCT32 with
///         <c>RRW × RRH × 4</c> bytes; 2,980 open with the CLUT and 3 (flag 0x20) are true colour;
///         the pixel rectangles cover the full <c>w/2 × h/2</c> on 2,518 of the 2,980 CLUT textures
///         (the 3 true-colour ones cover their full <c>w × h</c>, so <see cref="IsFullyCovered" />
///         holds on 2,521) and leave part of it un-uploaded on 462 (those texels are reported as
///         uncovered and rendered transparent — the game never samples them). Decoding through the GS layout is what turns
///         the "speckle"
///         of a linear read into the authored image; the game's own 256-entry block table
///         (<c>0x0019F400</c>) reproduces the same swizzle 256/256.
///     </para>
///     <para>
///         ⚑ <b>A ZERO PAD AFTER THE DECLARED PAYLOAD</b> (measured 2026-10-12 over every section of every clump on
///         both discs, TestOutput/bos-texture-trailing-pad-20261012/scratch/scripts/census_rules.py). 109 PS2
///         sections pass every header gate but are LONGER than <c>+6 × 16 + 0x80</c>, every one of them 1,616 bytes
///         and every extra byte zero: 107 decode as textures (a pad of 64 bytes on 8, 96 on 97, 224 on 2) and 2 do not
///         (below). Each of the 107 has one pixel transfer 8 PSMCT32 pixels wide and 6, 5 or 1 rows high, and its pad
///         is exactly the rows it leaves of one 8 × 8 PSMCT32 block, 32 bytes a row: the section was sized for a full
///         block and the header declares only what the transfer fills (two exact 1,616-byte sections carry the full
///         8 × 8 transfer and no pad). [C] The game never reads the pad: it sends <c>+6</c> qwords from <c>+0x10</c>
///         to the GS, writing D2_MADR, D2_QWC and D2_CHCR = 0x141 itself at <c>0x00138F38</c> and through the send
///         wrapper <c>0x001B6D98</c> (its third argument, <c>+6</c>, stored as QWC) at <c>0x0012E058</c>,
///         <c>0x0012ED9C</c> and <c>0x001A9104</c>; the clump loader keeps the whole section. So
///         <see cref="IsTexture" /> accepts a zero pad of whole qwords up to <see cref="MaximumTrailingPadLength" />
///         (224, the largest on a section that decodes) and the walk runs over the declared payload. The 107 decode
///         to their Xbox twins' RGB byte for byte (6 tags): the fly-swarm #CCA91BA3 and #E8C8EA5F (10 × 10, 8
///         sections), the class-1 <c>+0x34</c> and <c>+0xBC</c> textures #E2662366 and #1BCBB26E (8 × 8, 97
///         sections) and the 1 × 1 #B5A4C73F and #FBBE7388 of GLOBAL.CLP (class 12 and class 4 records).
///     </para>
///     <para>
///         ⚠ <b>NEAR MISS.</b> A rule accepting ANY zero tail would also type SFX.CLP #2B6F780D and #65389D9E
///         (128 × 128 and 128 × 64, flags 0x280 and 0x80): 1,616-byte sections that declare one empty A+D packet and
///         carry 1,472 zero bytes, with no IMAGE transfer, so <see cref="Parse(ReadOnlySpan{byte}, string)" /> refuses them and a clump render that
///         parses every probe hit would throw. ⛔ A bound fitted to the fly-swarm alone (64 bytes) leaves 99 decodable,
///         DDF-referenced textures refused. The type control holds for every rule from exact to any tail: none claims
///         a VAGp sound, a PS2 object mesh, an Xbox texture or a streamed pack, and none claims an Xbox section. The
///         one DDF-typed texture still refused is GLOBAL.CLP #B3D41265, a 0 × 0 CLUT-only placeholder (336 zero bytes
///         after its declared 1,280) that the dimension gate refuses, as BosXboxTexture refuses its Xbox twin.
///     </para>
///     <para>
///         ⚑⚑ <b>WHAT THE ALPHA MEANS DEPENDS ON THE TFX</b> (OBJ-ALPHA 2026-10-12, investigator and verifier, binding;
///         <see cref="BosObjectAlpha" />). The header's TFX (bits 21..22) is 3, HIGHLIGHT2, on 2,631 sections, every
///         object and actor texture, and 0, MODULATE, on 352 (HUD, INVENTRY, INV_SWAP, most of SFX, the level water and
///         icons; 349 CLUT and the 3 true-colour). A TFX-0 texture draws through the sprite path (TEST GREATER 1,
///         ALPHA (Cs - Cd) As + Cd, 0x001414EC..0x001415EC): NORMAL polarity, 0x80 opaque, scaled a x 255 / 128 as before.
///         A TFX-3 texture is drawn by the object draw, whose TEST_1 0x507F5 discards At &gt;= 0x7F in every blend class
///         and whose ALPHA_1 0x01 makes low alpha SOLID: a TRANSPARENCY, 1 opaque, 0x80 a hole. ⛔ The old scaled branch
///         made a graded TFX-3 texture's opaque body (At = 1) about 1% visible and its holes solid; the export now differs
///         on 356 of the 389 graded TFX-3 sections (189 Transparency, 148 Auxiliary, 19 Additive; scratch census).
///         So <see cref="Rgba" /> lowers a TFX-3 texture by <see cref="BosObjectAlpha.StandaloneAlpha" /> with the texture's
///         <see cref="AlphaBinding" /> (the default <see cref="BosObjectTextureBinding.Transparency" />; a caller that knows
///         the texture's tag passes <see cref="BosObjectAlphaTable.Binding" />): a transparency, or an additive intensity
///         of normal polarity for the 9 textures bound only to ALPHA_1 0x48 meshes, or opaque apart from the holes for the
///         53 bound only to 0x09 and 0x29 meshes. The 2,242 TFX-3 sections whose every covered alpha is exactly 1 export
///         opaque under every reading, as <see cref="AlphaIsFlag" /> made them.
///     </para>
///     <para>
///         ⚠ The streamed <c>&lt;level&gt;.tex</c> sections of the <c>_T</c> clumps are NOT this
///         format: they are PACKS of textures indexed by the level's <c>.lmp</c> (open); none of
///         the 54 passes <see cref="IsTexture" />.
///     </para>
/// </summary>
internal sealed class BosTexture
{
    /// <summary>Bytes of header before the GIF packets.</summary>
    public const int HeaderLength = 0x80;

    /// <summary>Flag bit set on the three true-colour textures (no CLUT; the pixels are the image).</summary>
    public const uint TrueColourFlag = 0x20;

    /// <summary>Bytes of a 256-entry CLUT transfer.</summary>
    public const int ClutLength = 1024;

    /// <summary>GS alpha meaning fully opaque (0x80 = 1.0) on a TFX-0 texture.</summary>
    public const byte OpaqueAlpha = 0x80;

    /// <summary>TEX0 TFX 0, MODULATE: a sprite-path texture whose alpha has normal polarity (352 retail sections).</summary>
    public const int TfxModulate = 0;

    /// <summary>TEX0 TFX 3, HIGHLIGHT2: an object or actor texture, As = At (2,631 retail sections).</summary>
    public const int TfxHighlight2 = 3;

    /// <summary>
    ///     Most zero bytes a section may carry after its declared payload: 224, the pad of a 1,616-byte section whose
    ///     single pixel transfer is one 8-pixel PSMCT32 row, i.e. one 256-byte block less one 32-byte row (see the
    ///     type remarks). The largest retail pad on a section that decodes; the next one up, 1,472, is on two
    ///     image-less sections that are not textures in this layout.
    /// </summary>
    public const int MaximumTrailingPadLength = 224;

    private const int RegisterBitbltbuf = 0x50;
    private const int RegisterTrxpos = 0x51;
    private const int RegisterTrxreg = 0x52;
    private const ulong AdRegisterList = 0xE;

    private BosTexture(string name, int width, int height, ushort unknown4, ushort payloadQwords, uint flags,
        uint packed,
        IReadOnlyList<BosTextureUpload> uploads, uint[]? clut, byte[]? indices, byte[] rgba, int coveredTexels,
        bool alphaIsFlag, int trailingPadLength, BosObjectTextureBinding alphaBinding)
    {
        Name = name;
        Width = width;
        Height = height;
        Unknown4 = unknown4;
        PayloadQwords = payloadQwords;
        Flags = flags;
        Packed = packed;
        Uploads = uploads;
        Clut = clut;
        Indices = indices;
        Rgba = rgba;
        CoveredTexels = coveredTexels;
        AlphaIsFlag = alphaIsFlag;
        TrailingPadLength = trailingPadLength;
        AlphaBinding = alphaBinding;
    }

    /// <summary>Source name, for messages.</summary>
    public string Name { get; }

    public int Width { get; }

    public int Height { get; }

    /// <summary>The header's <c>+4</c> — not established (20 on 1,020 of 2,983, then 260, 24, 68, …; 5 on every padded section).</summary>
    public ushort Unknown4 { get; }

    /// <summary>The header's <c>+6</c>: qwords of GIF data after the header.</summary>
    public ushort PayloadQwords { get; }

    /// <summary>The header's <c>+8</c>.</summary>
    public uint Flags { get; }

    /// <summary>The header's <c>+0xc</c>: the low word of a TEX0 without TBP0 (TBW, PSM, TW, TH, TCC, TFX).</summary>
    public uint Packed { get; }

    /// <summary>The PSM the packed word names (bits 6–11).</summary>
    public int PixelStorageFormat => (int)((Packed >> 6) & 0x3F);

    /// <summary>TEX0 TW, bits 12–15: <c>ceil(log2 Width)</c> on every shipped texture.</summary>
    public int WidthLog2 => (int)((Packed >> 12) & 0xF);

    /// <summary>TEX0 TH, bits 16–19: <c>ceil(log2 Height)</c> on every shipped texture.</summary>
    public int HeightLog2 => (int)((Packed >> 16) & 0xF);

    /// <summary>TEX0 TFX, bits 21–22: <see cref="TfxHighlight2" /> on every object texture, <see cref="TfxModulate" /> elsewhere.</summary>
    public int TextureFunction => (int)((Packed >> 21) & 3);

    /// <summary>True for a TFX-3 (HIGHLIGHT2) texture, whose alpha the object rule lowers (see the type remarks).</summary>
    public bool IsHighlight2 => TextureFunction == TfxHighlight2;

    /// <summary>The binding a TFX-3 texture's <see cref="Rgba" /> alpha was lowered with (ignored on any other TFX).</summary>
    public BosObjectTextureBinding AlphaBinding { get; }

    /// <summary>Every IMAGE transfer, in packet order.</summary>
    public IReadOnlyList<BosTextureUpload> Uploads { get; }

    /// <summary>The 256-entry CLUT in LOGICAL order as stored (R | G≪8 | B≪16 | A≪24, alpha 0–0x80), or null for true colour.</summary>
    public uint[]? Clut { get; }

    /// <summary>Row-major PSMT8 texel indices, or null for true colour.</summary>
    public byte[]? Indices { get; }

    /// <summary>
    ///     Row-major RGBA8; uncovered texels are transparent black. A TFX-0 texture's alpha is rescaled from the GS
    ///     0x80-opaque convention, except where every sampled alpha is 0 or 1 (<see cref="AlphaIsFlag" />), 1 opaque; a
    ///     TFX-3 texture's alpha is lowered by <see cref="BosObjectAlpha.StandaloneAlpha" /> with <see cref="AlphaBinding" />
    ///     (a transparency by default: At &lt;= 1 opaque, 0x7F and up a hole). See the type remarks.
    /// </summary>
    public byte[] Rgba { get; }

    /// <summary>Texels whose GS address was written by a pixel transfer; <c>Width × Height</c> when fully covered.</summary>
    public int CoveredTexels { get; }

    /// <summary>
    ///     True when every sampled texel's GS alpha is 0 or 1: 2,244 of the 2,980 CLUT textures on the disc, 2,242 TFX-3
    ///     sections whose every covered alpha is exactly 1 and 2 TFX-0 sections whose every one is 0. On a TFX-0 texture
    ///     <see cref="Rgba" /> then writes 0 or 255 and a graded texture is scaled from 0x80 = opaque; on a TFX-3 texture the
    ///     flag does not choose the lowering (the object rule does, and gives the all-1 textures 255 as well).
    /// </summary>
    public bool AlphaIsFlag { get; }

    /// <summary>
    ///     Zero bytes the section carries after its declared payload (<c>+6 × 16 + 0x80</c>): 0 on an exact section,
    ///     else a whole number of qwords up to <see cref="MaximumTrailingPadLength" />. Never part of the GIF stream.
    /// </summary>
    public int TrailingPadLength { get; }

    public bool IsTrueColour => Clut is null;

    public bool IsFullyCovered => CoveredTexels == Width * Height;

    /// <summary>
    ///     Shape probe: <c>+0x10 == 0x80</c>, <c>+0x1c == 0</c>, a plausible size, at least one declared qword,
    ///     and <c>+6 × 16 + 0x80</c> equal to the length or followed only by a zero pad of whole qwords, at most
    ///     <see cref="MaximumTrailingPadLength" /> bytes. Accepts 2,983 retail sections (2,876 exact, 107 padded),
    ///     every one of which decodes; the 54 streamed texture packs, the two image-less SFX.CLP placeholders and
    ///     every other section family fail it, and it accepts no Xbox section (see the type remarks).
    /// </summary>
    public static bool IsTexture(ReadOnlySpan<byte> bytes)
    {
        return TryReadPayloadLength(bytes, out _);
    }

    /// <summary>
    ///     <see cref="IsTexture" /> for a section whose first bytes alone are read: the same header relations against
    ///     the section's whole length, and the zero pad where the head reaches it. ⚑ With 16,384 bytes it claims
    ///     exactly the 2,983 textures among the PS2 disc's 21,092 sections (no padded one is longer than 1,616 bytes)
    ///     and none of the Xbox disc's 21,905 (BOS-CLUMP-ASSETS oracle/heads.py, 2026-12-15).
    /// </summary>
    /// <param name="head">The section's first bytes, at least the header.</param>
    /// <param name="length">The section's length.</param>
    public static bool IsTextureHead(ReadOnlySpan<byte> head, long length)
    {
        return TryReadPayloadLength(head, length, out _);
    }

    /// <summary>Every section of <paramref name="clump" /> that passes <see cref="IsTexture" />, in file order.</summary>
    public static IEnumerable<BosClumpSection> FindTextureSections(ReadOnlyMemory<byte> bytes, BosClumpFile clump)
    {
        ArgumentNullException.ThrowIfNull(clump);
        return clump.Sections.Where(section => IsTexture(bytes.Span.Slice(section.Offset, section.Size)));
    }

    /// <summary>Parses and decodes a texture, throwing <see cref="InvalidDataException" /> when it does not fit.</summary>
    public static BosTexture Parse(ReadOnlySpan<byte> bytes, string name)
    {
        return Parse(bytes, name, BosObjectTextureBinding.Transparency);
    }

    /// <summary>
    ///     Parses and decodes a texture whose binding is known (a TFX-3 texture's alpha is lowered by it, see the type
    ///     remarks), throwing <see cref="InvalidDataException" /> when it does not fit.
    /// </summary>
    public static BosTexture Parse(ReadOnlySpan<byte> bytes, string name, BosObjectTextureBinding binding)
    {
        if (!TryParse(bytes, name, binding, out var texture, out var error))
        {
            throw new InvalidDataException(error);
        }

        return texture;
    }

    /// <summary>Parses and decodes a texture, reporting why rather than throwing.</summary>
    public static bool TryParse(ReadOnlySpan<byte> bytes, string name, out BosTexture texture, out string error)
    {
        return TryParse(bytes, name, BosObjectTextureBinding.Transparency, out texture, out error);
    }

    /// <summary>Parses and decodes a texture whose binding is known, reporting why rather than throwing.</summary>
    public static bool TryParse(ReadOnlySpan<byte> bytes, string name, BosObjectTextureBinding binding,
        out BosTexture texture, out string error)
    {
        texture = null!;
        if (!TryReadPayloadLength(bytes, out var payloadLength))
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"{name}: not a .tex (needs +0x10 == 0x80, +0x1c == 0 and +6 × 16 + 0x80 == {bytes.Length}, or that followed by at most {MaximumTrailingPadLength} zero bytes in whole qwords).");
            return false;
        }

        var width = BinaryPrimitives.ReadUInt16LittleEndian(bytes);
        var height = BinaryPrimitives.ReadUInt16LittleEndian(bytes[2..]);
        var unknown4 = BinaryPrimitives.ReadUInt16LittleEndian(bytes[4..]);
        var qwords = BinaryPrimitives.ReadUInt16LittleEndian(bytes[6..]);
        var flags = BinaryPrimitives.ReadUInt32LittleEndian(bytes[8..]);
        var packed = BinaryPrimitives.ReadUInt32LittleEndian(bytes[0xc..]);
        var textureFunction = (int)((packed >> 21) & 3);

        // The packets are walked over the DECLARED payload only: the zero pad after it is the
        // section's, never the GIF stream's (the game sends +6 qwords; see the type remarks).
        if (!TryWalkPackets(bytes[..payloadLength], name, out var uploads, out error))
        {
            return false;
        }

        if (uploads.Count == 0)
        {
            error = $"{name}: the GIF packets carry no IMAGE transfer.";
            return false;
        }

        // ⚑ The CLUT is the first transfer, a 16×16 PSMCT32 image (2,980 of 2,983); the three
        // true-colour textures carry flag 0x20 and no CLUT. The flag and the content agree on
        // 2,983/2,983, and a disagreement means this is not the layout measured here.
        var first = uploads[0];
        var hasClut = first.Width == 16 && first.Height == 16 && first.Length == ClutLength &&
                      (flags & TrueColourFlag) == 0;
        if (!hasClut && (flags & TrueColourFlag) == 0)
        {
            error =
                $"{name}: the first transfer is {first.Width}×{first.Height}, not a 16×16 CLUT, yet flag 0x20 is clear.";
            return false;
        }

        var pixelUploads = hasClut ? uploads.Skip(1).ToList() : uploads.ToList();
        if (pixelUploads.Count == 0)
        {
            error = $"{name}: a CLUT with no pixel transfer.";
            return false;
        }

        foreach (var upload in pixelUploads)
        {
            if (upload.PixelFormat != BosGsLayout.Psmct32)
            {
                error =
                    $"{name}: transfer {upload.Index} is PSM 0x{upload.PixelFormat:X}, not the PSMCT32 every shipped transfer uses.";
                return false;
            }

            if (upload.BufferWidth <= 0)
            {
                error = $"{name}: transfer {upload.Index} has a zero buffer width.";
                return false;
            }
        }

        var pixelBase = pixelUploads[0].BasePointer;
        var pixelBufferWidth = pixelUploads[0].BufferWidth;
        var memoryLength = RequiredMemory(pixelUploads, height, pixelBase, pixelBufferWidth);
        var memory = new byte[memoryLength];
        var written = new byte[memoryLength];
        foreach (var upload in pixelUploads)
        {
            var data = bytes.Slice(upload.DataOffset, upload.Length);
            for (var y = 0; y < upload.Height; y++)
            {
                for (var x = 0; x < upload.Width; x++)
                {
                    var address = upload.BasePointer * 256 +
                                  BosGsLayout.Psmct32WordAddress(upload.X + x, upload.Y + y, upload.BufferWidth) * 4;
                    var source = (y * upload.Width + x) * 4;
                    data.Slice(source, 4).CopyTo(memory.AsSpan(address, 4));
                    written.AsSpan(address, 4).Fill(1);
                }
            }
        }

        var rgba = new byte[width * height * 4];
        var covered = 0;
        var alphaIsFlag = false;
        byte[]? indices = null;
        uint[]? clut = null;
        if (hasClut)
        {
            clut = BosGsLayout.ReadClut256(bytes.Slice(first.DataOffset, first.Length));
            indices = new byte[width * height];
            var coveredTexels = new bool[width * height];
            var maxSampledAlpha = 0;
            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    var address = pixelBase * 256 + BosGsLayout.Psmt8ByteAddress(x, y, pixelBufferWidth);
                    var texel = y * width + x;
                    if (written[address] == 0)
                    {
                        continue;
                    }

                    covered++;
                    coveredTexels[texel] = true;
                    var index = memory[address];
                    indices[texel] = index;
                    var colour = clut[index];
                    var gsAlpha = (byte)(colour >> 24);
                    maxSampledAlpha = Math.Max(maxSampledAlpha, gsAlpha);
                    rgba[texel * 4] = (byte)colour;
                    rgba[texel * 4 + 1] = (byte)(colour >> 8);
                    rgba[texel * 4 + 2] = (byte)(colour >> 16);
                    rgba[texel * 4 + 3] = gsAlpha;
                }
            }

            // ⚑ ALPHA IS A FLAG ON 2,244 OF THE 2,980 CLUT TEXTURES (measured 2026-09-07, the 107
            // padded sections added 2026-10-12): every texel they sample carries a GS alpha of 0 or
            // 1, 1,885 of them from a CLUT whose every entry is ≤ 1 and 359 (252, and all 107 padded
            // ones) from the low entries of a graded CLUT. ⚑ OBJ-ALPHA (2026-10-12): 2,242 of them are
            // TFX-3 object textures whose every covered alpha is exactly 1, which the object draw shows
            // OPAQUE (TEST LESS 0x7F, ALPHA_1 0x01), and the other 2 TFX-0 textures whose every alpha is
            // 0. A TFX-0 texture keeps the GS convention below; a TFX-3 one is lowered by the object
            // rule (LowerAlpha), which gives the all-1 textures 255 as the flag reading did.
            alphaIsFlag = maxSampledAlpha <= 1;
            for (var texel = 0; texel < coveredTexels.Length; texel++)
            {
                if (coveredTexels[texel])
                {
                    var at = texel * 4 + 3;
                    rgba[at] = LowerAlpha(textureFunction, alphaIsFlag, binding, rgba[at]);
                }
            }
        }
        else
        {
            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    var address = pixelBase * 256 + BosGsLayout.Psmct32WordAddress(x, y, pixelBufferWidth) * 4;
                    var texel = y * width + x;
                    if (written[address] == 0)
                    {
                        continue;
                    }

                    covered++;
                    rgba[texel * 4] = memory[address];
                    rgba[texel * 4 + 1] = memory[address + 1];
                    rgba[texel * 4 + 2] = memory[address + 2];
                    rgba[texel * 4 + 3] = LowerAlpha(textureFunction, false, binding, memory[address + 3]);
                }
            }
        }

        texture = new BosTexture(name, width, height, unknown4, qwords, flags, packed, uploads, clut, indices, rgba,
            covered, alphaIsFlag, bytes.Length - payloadLength, binding);
        error = string.Empty;
        return true;
    }

    /// <summary>The GS alpha convention: 0x80 is opaque, so 8-bit alpha is <c>a × 255 / 128</c>, saturated.</summary>
    public static byte ScaleAlpha(byte gsAlpha)
    {
        return (byte)Math.Min(255, (gsAlpha * 255 + 64) / 128);
    }

    /// <summary>
    ///     Counts the texels a texture UPLOADS by stored GS alpha (256 bins): for a CLUT texture, the CLUT alpha of every
    ///     index byte its pixel transfers carry, read in transfer order, no GS layout and no image decoded; for a
    ///     true-colour one, every pixel's alpha byte. ⚑ Measured: the object alpha decision these counts give equals the
    ///     one the decoded covered texels give on all 1,496 object documents of the 54 PS2 levels (and the covered texels'
    ///     equals the sampled texels' on 524 of 524 pairs, <see cref="BosObjectAlpha" />), though 245 of those textures
    ///     upload index bytes that land outside the image or twice. False when the section is not a texture this reads.
    /// </summary>
    /// <param name="bytes">The section.</param>
    /// <param name="counts">256 bins, added to.</param>
    /// <returns>Whether the section's transfers were counted.</returns>
    public static bool TryCountStoredAlpha(ReadOnlySpan<byte> bytes, Span<int> counts)
    {
        if (counts.Length != 256)
        {
            throw new ArgumentException("A stored-alpha histogram has 256 bins.", nameof(counts));
        }

        if (!TryReadPayloadLength(bytes, out var payloadLength) ||
            !TryWalkPackets(bytes[..payloadLength], "count", out var uploads, out _) || uploads.Count == 0)
        {
            return false;
        }

        var flags = BinaryPrimitives.ReadUInt32LittleEndian(bytes[8..]);
        var first = uploads[0];
        var trueColour = (flags & TrueColourFlag) != 0;
        var hasClut = first.Width == 16 && first.Height == 16 && first.Length == ClutLength && !trueColour;
        if (!hasClut && !trueColour)
        {
            return false;
        }

        if (trueColour)
        {
            foreach (var upload in uploads)
            {
                var data = bytes.Slice(upload.DataOffset, upload.Length);
                for (var at = 3; at < data.Length; at += 4)
                {
                    counts[data[at]]++;
                }
            }

            return true;
        }

        if (uploads.Count < 2)
        {
            return false;
        }

        var clut = BosGsLayout.ReadClut256(bytes.Slice(first.DataOffset, first.Length));
        for (var u = 1; u < uploads.Count; u++)
        {
            foreach (var index in bytes.Slice(uploads[u].DataOffset, uploads[u].Length))
            {
                counts[(int)(clut[index] >> 24)]++;
            }
        }

        return true;
    }

    /// <summary>The decoded image as the texture seam the PNG writer and GUI consume.</summary>
    public DecodedTexture ToDecodedTexture()
    {
        return DecodedTexture.FromBaseLevel(Rgba, Width, Height, false);
    }

    /// <summary>The PSMT8 indices as a bitmap (all zero for a true-colour texture, which has none).</summary>
    public IndexedBitmap ToIndexedBitmap()
    {
        return new IndexedBitmap(Width, Height, Indices ?? new byte[Width * Height]);
    }

    /// <summary>
    ///     A covered texel's 8-bit alpha (see the type remarks): TFX 3 by <see cref="BosObjectAlpha.StandaloneAlpha" />
    ///     with the binding; any other TFX by the GS convention, 0 or 255 on a flag texture, else <see cref="ScaleAlpha" />.
    /// </summary>
    private static byte LowerAlpha(int textureFunction, bool alphaIsFlag, BosObjectTextureBinding binding, byte gsAlpha)
    {
        if (textureFunction == TfxHighlight2)
        {
            return BosObjectAlpha.StandaloneAlpha(binding, gsAlpha);
        }

        if (alphaIsFlag)
        {
            return gsAlpha == 0 ? (byte)0 : (byte)255;
        }

        return ScaleAlpha(gsAlpha);
    }

    /// <summary>
    ///     Walks the GIF packets from <c>+0x80</c>: A+D packets (FLG 0, NREG 1, REGS 0xE) set the
    ///     transfer registers, IMAGE packets (FLG 2) carry the data. The walk must end exactly at
    ///     the end of what it is given, the declared payload: it does on 2,983/2,983.
    /// </summary>
    private static bool TryWalkPackets(ReadOnlySpan<byte> bytes, string name, out List<BosTextureUpload> uploads,
        out string error)
    {
        uploads = [];
        ulong bitbltbuf = 0;
        ulong trxpos = 0;
        ulong trxreg = 0;
        var at = HeaderLength;
        while (at < bytes.Length)
        {
            if (at + 16 > bytes.Length)
            {
                error = $"{name}: {bytes.Length - at} stray bytes after the last GIF packet.";
                return false;
            }

            var tagLow = BinaryPrimitives.ReadUInt64LittleEndian(bytes[at..]);
            var tagHigh = BinaryPrimitives.ReadUInt64LittleEndian(bytes[(at + 8)..]);
            var loops = (int)(tagLow & 0x7FFF);
            var flag = (int)((tagLow >> 58) & 3);
            var registerCount = (int)((tagLow >> 60) & 0xF);
            at += 16;

            if (flag == 0 && registerCount == 1 && tagHigh == AdRegisterList)
            {
                if (at + loops * 16 > bytes.Length)
                {
                    error = $"{name}: an A+D packet of {loops} registers runs past the section.";
                    return false;
                }

                for (var i = 0; i < loops; i++)
                {
                    var data = BinaryPrimitives.ReadUInt64LittleEndian(bytes[at..]);
                    var register = bytes[at + 8];
                    switch (register)
                    {
                        case RegisterBitbltbuf:
                            bitbltbuf = data;
                            break;
                        case RegisterTrxpos:
                            trxpos = data;
                            break;
                        case RegisterTrxreg:
                            trxreg = data;
                            break;
                    }

                    at += 16;
                }

                continue;
            }

            if (flag == 2)
            {
                var length = loops * 16;
                if (at + length > bytes.Length)
                {
                    error = $"{name}: an IMAGE packet of {length} bytes runs past the section.";
                    return false;
                }

                var upload = new BosTextureUpload(
                    uploads.Count,
                    (int)((bitbltbuf >> 32) & 0x3FFF),
                    (int)((bitbltbuf >> 48) & 0x3F),
                    (int)((bitbltbuf >> 56) & 0x3F),
                    (int)((trxpos >> 32) & 0x7FF),
                    (int)((trxpos >> 48) & 0x7FF),
                    (int)(trxreg & 0xFFF),
                    (int)((trxreg >> 32) & 0xFFF),
                    at,
                    length);
                if (upload.Width * upload.Height * 4 != length)
                {
                    error =
                        $"{name}: IMAGE packet {uploads.Count} carries {length} bytes for a {upload.Width}×{upload.Height} PSMCT32 transfer.";
                    return false;
                }

                uploads.Add(upload);
                at += length;
                continue;
            }

            error =
                $"{name}: GIF tag at +0x{at - 16:X} has FLG {flag} / NREG {registerCount} / REGS 0x{tagHigh:X}, which is neither A+D nor IMAGE.";
            return false;
        }

        error = string.Empty;
        return true;
    }

    /// <summary>
    ///     The header gates and the length relation (see <see cref="IsTexture" />): on success
    ///     <paramref name="payloadLength" /> is <c>+6 × 16 + 0x80</c>, at least one qword past the header, and every byte
    ///     after it is a zero of a pad of whole qwords no longer than <see cref="MaximumTrailingPadLength" />.
    /// </summary>
    private static bool TryReadPayloadLength(ReadOnlySpan<byte> bytes, out int payloadLength)
    {
        return TryReadPayloadLength(bytes, bytes.Length, out payloadLength);
    }

    /// <summary>The same test from a section's first bytes: the pad is checked as far as they reach.</summary>
    private static bool TryReadPayloadLength(ReadOnlySpan<byte> bytes, long length, out int payloadLength)
    {
        payloadLength = 0;
        if (length < HeaderLength + 16 || bytes.Length < HeaderLength)
        {
            return false;
        }

        var width = BinaryPrimitives.ReadUInt16LittleEndian(bytes);
        var height = BinaryPrimitives.ReadUInt16LittleEndian(bytes[2..]);
        var qwords = BinaryPrimitives.ReadUInt16LittleEndian(bytes[6..]);
        if (width is 0 or > 2048 || height is 0 or > 2048 ||
            BinaryPrimitives.ReadUInt32LittleEndian(bytes[0x10..]) != HeaderLength ||
            BinaryPrimitives.ReadUInt32LittleEndian(bytes[0x1c..]) != 0)
        {
            return false;
        }

        // ⚑ The declared payload must hold at least one qword, as the exact relation implied before a pad
        // was allowed: a header declaring none followed by a zero pad is not a texture.
        var declared = qwords * 16 + HeaderLength;
        var pad = length - declared;
        if (qwords == 0 || pad < 0 || pad > MaximumTrailingPadLength || pad % 16 != 0 ||
            (declared < bytes.Length && bytes[declared..].ContainsAnyExcept((byte)0)))
        {
            return false;
        }

        payloadLength = declared;
        return true;
    }

    /// <summary>
    ///     Bytes of emulated GS memory the transfers and the read-back can touch: PSMCT32 pages are
    ///     64×32 pixels and PSMT8 pages 128×64 texels, both 8,192 bytes; one extra page row covers a
    ///     transfer whose x reaches past the buffer width.
    /// </summary>
    private static int RequiredMemory(List<BosTextureUpload> pixelUploads, int height, int pixelBase,
        int pixelBufferWidth)
    {
        var bytes = pixelBase * 256L + ((height + 63) / 64 + 1L) * pixelBufferWidth * 8192;
        foreach (var upload in pixelUploads)
        {
            var rows = (upload.Y + upload.Height + 31) / 32 + 1L;
            bytes = Math.Max(bytes, upload.BasePointer * 256L + rows * upload.BufferWidth * 8192);
        }

        return checked((int)bytes);
    }
}
