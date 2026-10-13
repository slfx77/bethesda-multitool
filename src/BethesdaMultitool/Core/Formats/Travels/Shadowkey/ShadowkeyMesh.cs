using System.Buffers.Binary;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Imaging;

namespace BethesdaMultitool.Core.Formats.Travels.Shadowkey;

/// <summary>One vertex of one frame, in the mesh's own integer units (the second component is up).</summary>
internal readonly record struct ShadowkeyVertex(short X, short Y, short Z)
{
    /// <summary>The position as a vector, component order unchanged (Y is the up axis).</summary>
    public Vector3 ToVector3()
    {
        return new Vector3(X, Y, Z);
    }
}

/// <summary>
///     One texture coordinate pair. The stored words are <b>8.8 fixed point in texels</b>, not
///     normalised: <see cref="TexelU" /> is <c>U / 256</c>. Values beyond the texture size occur
///     (1,092 of the pack's 36,109 pairs, up to 7.875 x the texture width), so sampling wraps.
/// </summary>
internal readonly record struct ShadowkeyUv(ushort U, ushort V)
{
    /// <summary>Horizontal coordinate in texels (<c>U / 256</c>).</summary>
    public float TexelU => U / 256f;

    /// <summary>Vertical coordinate in texels (<c>V / 256</c>).</summary>
    public float TexelV => V / 256f;

    /// <summary>The pair in texels, as a vector.</summary>
    public Vector2 ToTexels()
    {
        return new Vector2(TexelU, TexelV);
    }
}

/// <summary>
///     One triangle: three vertex indices into the per-frame vertex block and three indices into
///     the UV block. There is <b>no texture index</b> — see <see cref="ShadowkeyTextureSet" />.
/// </summary>
internal readonly record struct ShadowkeyFace(ushort V0, ushort V1, ushort V2, ushort T0, ushort T1, ushort T2);

/// <summary>
///     One animation range, <c>[Start, EndExclusive)</c> over the frame list. <see cref="Rate" />
///     is a playback speed in unknown units (values 1, 3..7, 10, 11, 14, 15, 17, 29 across the 402
///     retail sequences); which range is walk/attack/death is not recorded in the pack.
/// </summary>
internal readonly record struct ShadowkeySequence(ushort Start, ushort EndExclusive, ushort Rate)
{
    /// <summary>Frames the range covers.</summary>
    public int Length => EndExclusive - Start;
}

/// <summary>
///     A mesh's textures: one shared size and <see cref="Skins" /> blocks of <c>width * height</c>
///     0x0RGB 4:4:4 texels, row-major from the top row.
///     <para>
///         Faces carry no texture index, so extra textures are <b>alternative whole-mesh skins</b>,
///         not per-face materials (the 19 multi-texture retail records are all animated character
///         bodies — <c>male_long_tunic.bin</c> alone carries 19 recolours). Which skin the game
///         picks comes from the entity table, not from the pack.
///     </para>
/// </summary>
internal sealed record ShadowkeyTextureSet(int Width, int Height, IReadOnlyList<ushort[]> Skins);

/// <summary>A decoded skin: 8-bit indices plus the palette built from that skin's own texels.</summary>
internal sealed record ShadowkeySkinImage(IndexedBitmap Bitmap, Palette Palette)
{
    /// <summary>Resolves the indices through the palette into RGBA.</summary>
    public DecodedTexture ToDecodedTexture()
    {
        return Bitmap.ToDecodedTexture(Palette);
    }
}

/// <summary>
///     One frame of a mesh unrolled for an exporter: <c>3 * faceCount</c> positions and texel UVs
///     in draw order, with the trivial <c>0, 1, 2, ...</c> index list.
/// </summary>
internal sealed record ShadowkeyMeshTriangles(Vector3[] Positions, Vector2[] TexelUvs, int[] Indices);

/// <summary>
///     One record of Shadowkey's <c>models.huge</c> (N-Gage, little-endian): a keyframe-animated
///     triangle mesh with its own texture set and animation ranges. Original RE 2026-09-05 from the
///     retail pack; there is no licensable reader for this format.
///     <para>
///         Layout, all little-endian, every section immediately after the last:
///     </para>
///     <list type="number">
///         <item>
///             a 14-byte header of seven u16: format tag (7), frame count, vertex count per frame,
///             UV-pair count, face count, <c>3 * vertexCount</c> (a redundant coordinate count) and
///             a constant 1. Tag and the two constants hold on all 226 retail records, so they are
///             checked, not guessed at.
///         </item>
///         <item>
///             <c>frames * vertexCount</c> triples of i16 — <b>frame-major</b>: every frame is a
///             full copy of every position, so the animation is keyframes, not deltas (adjacent
///             frames differ 3-8x less than random pairs across the 33 animated records).
///         </item>
///         <item><c>uvCount</c> pairs of u16 (8.8 fixed point in texels).</item>
///         <item><c>faceCount</c> triangles of six u16: three vertex indices then three UV indices.</item>
///         <item>
///             u16 texture count, u16 width, u16 height, then that many <c>width * height</c> blocks
///             of 0x0RGB 4:4:4 texels (R = bits 11..8, G = 7..4, B = 3..0).
///         </item>
///         <item>u16 sequence count, then that many (start, end, rate) u16 triples.</item>
///     </list>
///     <para>
///         Measured on the retail pack 2026-09-05: all 226 non-empty entries tile to the byte under
///         this walk (678 B <c>arrow.bin</c> to 257,784 B <c>male_long_tunic.bin</c>); every face
///         index is in range; all 1,302,848 texels have a clear top nibble; all 402 sequences satisfy
///         <c>start &lt; end &lt;= frames</c> and every record carries one ending at the last frame.
///         Texture sizes are 64x64 (165 records), 32x32 (31), 16x16 (13), 128x128 (12) and single
///         oddities; no skin uses more than 233 distinct colours, which is why
///         <see cref="DecodeSkin" /> can hand back a 256-entry indexed image.
///     </para>
///     <para>
///         Traps: the second vertex component is the <b>up</b> axis (pine tree 1,897 units tall,
///         humanoid tunic 657) and the unit scale is unknown; UVs are in texels and wrap; the top
///         nibble of a texel is not validated here so a caller can inspect the raw
///         <see cref="ShadowkeyTextureSet.Skins" /> words itself.
///     </para>
///     <para>
///         ⚑ The <c>.zsk</c> sky payload IS a mesh record (measured 2026-09-28, cut-2 plan decision D8): the
///         12 outdoor payloads walk with the counted texture header <c>(1, 256, 256)</c> and the 9 interior
///         ones with an uncounted <c>(256, 256)</c> and one implied skin, both ending on a one-row sequence
///         table; so the sky image is a 256x256 0x0RGB skin, not 512x256 palette indices. One decode path
///         serves both: <see cref="Parse" /> takes the <see cref="ShadowkeyTextureHeader" /> variant (Counted
///         by default, which is every pack record) and <see cref="DetectTextureHeader" /> chooses it for a
///         sky payload from the length alone. <see cref="Sections" /> records the walk, section by section.
///     </para>
///     <para>
///         ⚑⚑ The game DRAWS a pack record's skin one word later than it is stored, and keys 0x0F0F out of it
///         (reverse-engineered from <c>6R51.APP</c> 2026-10-12, an investigator and an independent verifier whose
///         report is binding: <c>TestOutput/shadowkey-colorkey-re-20261012</c> and its <c>-verify-</c> sibling).
///         <see cref="DisplayedSkinTexels" /> is what the engine samples and <see cref="DecodeSkin" /> decodes it;
///         <see cref="Textures" /> keeps the stored words, and the parse and the tiling do not change. A <c>.zsk</c> sky
///         has a drawer of its own that ignores the texture header and shows a fixed 256 x 256 window
///         (<see cref="SkyTexels" />, reverse-engineered and verified 2026-10-12: <c>TestOutput/shadowkey-sky-offset-re-20261012</c>
///         and its <c>-verify-</c> sibling).
///     </para>
/// </summary>
internal sealed class ShadowkeyMesh
{
    /// <summary>Bytes of record header: seven u16.</summary>
    public const int HeaderLength = 14;

    /// <summary>Header word 0 — 7 on all 226 retail records.</summary>
    public const ushort FormatTag = 7;

    /// <summary>Header word 6 — 1 on all 226 retail records; meaning unknown.</summary>
    public const ushort HeaderTrailer = 1;

    /// <summary>
    ///     The engine's color key, pure magenta in 4:4:4 (reverse-engineered from <c>6R51.APP</c> 2026-10-12). All 10
    ///     mesh span rasterizers the mesh drawer reaches compare the fetched skin texel with 0x0F0F on all 16 bits (for
    ///     example <c>cmp r3, r7</c> at 0x10051194, the key built as <c>mov #0xf00; add #0xf</c>) BEFORE the light
    ///     nibble, the tint lookup and the shade table, and a match writes neither color nor depth: a cutout (alpha 0,
    ///     glTF MASK), never a blend. Emulated: 0x0F0F dropped, the near misses 0x0F0E, 0x0F1F, 0x0E0F, 0x1F0F and
    ///     0x8F0F drawn. The sprite blitters key a sprite palette ENTRY equal to it (<see cref="ShadowkeySprite" />).
    ///     The zone <c>.ztx</c> rasterizers do NOT compare: a zone texel whose light-table value is 0x0F0F is drawn
    ///     magenta (<see cref="ShadowkeyZonePalette" />). The sky rasterizer does not compare either.
    /// </summary>
    public const ushort MagentaColourKey = 0x0F0F;

    /// <summary>
    ///     Bytes from a skin's stored texel to the texel the engine draws in its place: one u16 word
    ///     (<see cref="DisplayedSkinTexels" />, <see cref="DisplayedSkinTexelBlock" />).
    /// </summary>
    public const int DisplayedTexelShiftBytes = 2;

    /// <summary>The side of the window the sky drawer shows: 256 x 256 texels, whatever the texture header declares.</summary>
    public const int SkySide = 256;

    /// <summary>
    ///     Bytes from the start of the texture-header section to the first texel the sky drawer shows: record word
    ///     <c>T + 4</c>, <c>T</c> being the section's offset / 2 (<see cref="SkyTexelBlock" />).
    /// </summary>
    public const int SkyWindowOffsetBytes = 8;

    /// <summary>Palette entries an indexed decode can address.</summary>
    private const int MaxPaletteEntries = Palette.EntryCount;

    private ShadowkeyMesh(
        string name,
        int frameCount,
        int vertexCount,
        IReadOnlyList<ShadowkeyVertex> vertices,
        IReadOnlyList<ShadowkeyUv> uvs,
        IReadOnlyList<ShadowkeyFace> faces,
        ShadowkeyTextureSet textures,
        IReadOnlyList<ShadowkeySequence> sequences,
        ShadowkeyTextureHeader textureHeader,
        IReadOnlyList<ShadowkeyMeshSection> sections)
    {
        Name = name;
        FrameCount = frameCount;
        VertexCount = vertexCount;
        Vertices = vertices;
        Uvs = uvs;
        Faces = faces;
        Textures = textures;
        Sequences = sequences;
        TextureHeader = textureHeader;
        Sections = sections;
    }

    /// <summary>Source name, for messages.</summary>
    public string Name { get; }

    /// <summary>Frames of animation; 1 on the 193 static retail records.</summary>
    public int FrameCount { get; }

    /// <summary>Vertices in one frame.</summary>
    public int VertexCount { get; }

    /// <summary>All frames' vertices, frame-major: frame f vertex k is at <c>f * VertexCount + k</c>.</summary>
    public IReadOnlyList<ShadowkeyVertex> Vertices { get; }

    /// <summary>The UV block the faces index (8.8 fixed point in texels).</summary>
    public IReadOnlyList<ShadowkeyUv> Uvs { get; }

    /// <summary>The triangles.</summary>
    public IReadOnlyList<ShadowkeyFace> Faces { get; }

    /// <summary>The alternative skins and their shared size.</summary>
    public ShadowkeyTextureSet Textures { get; }

    /// <summary>The animation ranges.</summary>
    public IReadOnlyList<ShadowkeySequence> Sequences { get; }

    /// <summary>The texture-header layout the record was walked with.</summary>
    public ShadowkeyTextureHeader TextureHeader { get; }

    /// <summary>
    ///     The walk, section by section in stream order (<see cref="ShadowkeyMeshSection" />): header,
    ///     positions, uvs, faces, texture-header, texels, sequence-count, sequences. They tile the record.
    /// </summary>
    public IReadOnlyList<ShadowkeyMeshSection> Sections { get; }

    /// <summary>The section with the given name (one of the eight <see cref="Sections" /> names).</summary>
    /// <exception cref="ArgumentException">No section has that name.</exception>
    public ShadowkeyMeshSection Section(string sectionName)
    {
        foreach (var section in Sections)
        {
            if (string.Equals(section.Name, sectionName, StringComparison.Ordinal))
            {
                return section;
            }
        }

        throw new ArgumentException($"'{Name}': the record has no section named '{sectionName}'.", nameof(sectionName));
    }

    /// <summary>The byte offset and length of one skin's STORED texel block inside the record.</summary>
    public (int Offset, int Length) SkinTexelBlock(int skin)
    {
        RequireSkin(skin);
        var length = Textures.Width * Textures.Height * 2;
        return (Section("texels").Offset + skin * length, length);
    }

    /// <summary>
    ///     The byte offset and length of the block the game DISPLAYS for one skin: the stored block
    ///     (<see cref="SkinTexelBlock" />) one word later, with the same length (<see cref="DisplayedSkinTexels" />). It
    ///     stays inside the record: the final skin's block ends on the sequence-count word.
    /// </summary>
    public (int Offset, int Length) DisplayedSkinTexelBlock(int skin)
    {
        var (offset, length) = SkinTexelBlock(skin);
        return (offset + DisplayedTexelShiftBytes, length);
    }

    /// <summary>
    ///     The texels the game draws for one skin of a pack record, row-major from the top row: the u16 at record word
    ///     <c>T + 4 + skin * w * h + v * w + u</c> for texel (u, v), where <c>T</c> is the counted texture header's
    ///     skin-count word and the stored texels begin at <c>T + 3</c>. So displayed texel n is stored texel n + 1 read
    ///     across the whole texel area: a row's last texel shows the next row's first, a skin's last shows the next skin's
    ///     first, and the final skin's last shows the sequence-count word.
    ///     <para>
    ///         Reverse-engineered from <c>6R51.APP</c> 2026-10-12 and verified independently: the mesh drawer 0x10056EB0
    ///         computes the skin pointer as <c>record + 2 x (T + 4 + skin x w x h)</c> (<c>add r1, r1, #4</c> at
    ///         0x10056F88, <c>mla</c> at 0x10056F8C) and passes it to the rasterizer at 0x100577E4, while its own
    ///         sequence readers (0x100655E8, 0x100036A0) put the count at T, the width at T + 1, the height at T + 2;
    ///         emulating the whole drawer on synthetic records, UV (0x0780, 0x0780) read word T + 4 + 119 on all 10
    ///         routes (0 of 20 runs read T + 3 + 119). Retail: the key state differs between the two readings at 15,866
    ///         texel positions in 44 records, the color at 66.8% of positions. This is the game's behavior, reproduced on
    ///         purpose: do NOT "fix" it back to the stored texel.
    ///     </para>
    ///     <para>
    ///         Pack records only. A <c>.zsk</c> sky is drawn by the sky drawer, which reads no skin index and no texture
    ///         header: <see cref="SkyTexels" />.
    ///     </para>
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="skin" /> is outside the record.</exception>
    public ushort[] DisplayedSkinTexels(int skin)
    {
        RequireSkin(skin);
        var stored = Textures.Skins[skin];
        var displayed = new ushort[stored.Length];
        if (stored.Length == 0)
        {
            return displayed;
        }

        Array.Copy(stored, 1, displayed, 0, stored.Length - 1);
        displayed[^1] = skin + 1 < Textures.Skins.Count
            ? Textures.Skins[skin + 1][0]
            : (ushort)Sequences.Count;
        return displayed;
    }

    /// <summary>
    ///     The words from the first texel of the sky window <see cref="SkyTexels" /> shows to the first stored texel's
    ///     position: 1 for the counted header (three words), 2 for the uncounted one (two words). The window always starts
    ///     at record word <c>T + 4</c>; only where the stored texels start depends on the header.
    /// </summary>
    public int SkyShiftWords => (SkyWindowOffsetBytes - Section("texture-header").Length) / 2;

    /// <summary>
    ///     The byte offset and length of the window the game's sky drawer shows for a <c>.zsk</c> payload: bytes
    ///     <c>[header + 8, header + 8 + 131,072)</c>, <c>header</c> being the texture-header section's offset, whatever the
    ///     header declares (<see cref="SkyTexels" />). On a counted sky it is <c>SkinTexelBlock(0)</c> two bytes later
    ///     (<see cref="DisplayedSkinTexelBlock" /> for skin 0), on an uncounted one the texels four bytes later; both end
    ///     inside a retail payload, in its sequence words.
    /// </summary>
    /// <exception cref="InvalidDataException">
    ///     The payload ends before the window does: the game would read past its buffer, so nothing can be drawn as it does
    ///     (no retail sky: the window ends 6 bytes before a counted payload's end and 4 before an uncounted one's).
    /// </exception>
    public (int Offset, int Length) SkyTexelBlock()
    {
        var header = Section("texture-header");
        const int length = SkySide * SkySide * 2;
        var offset = header.Offset + SkyWindowOffsetBytes;
        var end = Sections[^1].Offset + Sections[^1].Length;
        if ((long)offset + length > end)
        {
            throw new InvalidDataException(
                $"'{Name}': the sky drawer shows {SkySide} x {SkySide} texels from byte {offset} (the texture header " +
                $"at byte {header.Offset} plus {SkyWindowOffsetBytes}), {length} bytes, but the payload ends at byte {end}.");
        }

        return (offset, length);
    }

    /// <summary>
    ///     The texels the game's sky drawer shows for a <c>.zsk</c> payload, row-major from the top row: always 256 x 256,
    ///     texel (u, v) the u16 at record word <c>T + 4 + 256 v + u</c>, <c>T</c> the texture-header section's offset / 2.
    ///     The header's skin count, width and height are ignored. Counted (the 12 outdoor skies): shown texel n is stored
    ///     texel n + 1 (<see cref="DisplayedSkinTexels" /> of skin 0), the last one the sequence-count word. Uncounted (the
    ///     9 interior skies): shown texel n is stored texel n + 2 for n up to 65,533, n = 65,534 is the sequence-count
    ///     word and n = 65,535 the first sequence's start word. Unkeyed: 0x0F0F is drawn as a color.
    ///     <para>
    ///         Reverse-engineered from <c>6R51.APP</c> 2026-10-12 and verified independently: the sky drawer 0x10057890
    ///         computes <c>T</c> from the header words and the face table alone and adds 4 at 0x10057938 (no skin index, no
    ///         width x height term); it passes <c>record + 2 x (T + 4)</c> per face at 0x10058170 to 0x10056AA0, which
    ///         passes it unmodified to the span loop at 0x10056EA0; the span loop 0x10055F38 addresses
    ///         <c>tex + 2 x ((V &amp; 0xFF00) + ((U &gt;&gt; 8) &amp; 0xFF))</c> at 0x10056288..0x100562A8 (a fixed 256
    ///         stride, both axes wrapping at 8 bits) and stores <c>texel | 0x7FFF0000</c> at 0x100562B0 with no compare.
    ///         Emulated on marker records: every drawn pixel showed word <c>T + 4 + n</c> on both shapes and on headers
    ///         (3, 64, 64), (0, 0, 0), (128, 128) and (0, 0). Retail: the window changes 137,096 positions of the 12
    ///         counted skies against the stored reading (8 painted skies visibly) and 9 of the 9 uncounted ones (all
    ///         0x0000, nothing visible).
    ///     </para>
    /// </summary>
    /// <exception cref="InvalidDataException">The payload ends before the window does (<see cref="SkyTexelBlock" />).</exception>
    public ushort[] SkyTexels()
    {
        var (_, length) = SkyTexelBlock();
        var texelWords = Textures.Skins.Sum(static skin => skin.Length);
        var stream = new ushort[texelWords + 1 + 3 * Sequences.Count];
        var at = 0;
        foreach (var skin in Textures.Skins)
        {
            skin.CopyTo(stream, at);
            at += skin.Length;
        }

        stream[at++] = (ushort)Sequences.Count;
        foreach (var sequence in Sequences)
        {
            stream[at++] = sequence.Start;
            stream[at++] = sequence.EndExclusive;
            stream[at++] = sequence.Rate;
        }

        return stream.AsSpan(SkyShiftWords, length / 2).ToArray();
    }

    /// <summary>
    ///     Chooses the texture-header layout of a payload by walking it both ways: <see cref="ShadowkeyTextureHeader.Counted" />
    ///     when the counted walk (skin count, width, height, the texels, the sequence table) ends exactly at the payload's
    ///     last byte, otherwise <see cref="ShadowkeyTextureHeader.Uncounted" /> when the uncounted walk (width, height,
    ///     one skin) does. On the retail tree this picks Counted for the 226 pack records and the 12 outdoor skies and
    ///     Uncounted for the 9 interior skies; the length is the only discriminator the bytes offer.
    /// </summary>
    /// <exception cref="InvalidDataException">The header does not walk, or neither layout tiles the payload.</exception>
    public static ShadowkeyTextureHeader DetectTextureHeader(ReadOnlySpan<byte> bytes, string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (bytes.Length < HeaderLength)
        {
            throw new InvalidDataException(
                $"'{name}': the record is {bytes.Length} bytes, too short for the {HeaderLength}-byte header.");
        }

        long frames = BinaryPrimitives.ReadUInt16LittleEndian(bytes[2..]);
        long vertices = BinaryPrimitives.ReadUInt16LittleEndian(bytes[4..]);
        long uvs = BinaryPrimitives.ReadUInt16LittleEndian(bytes[6..]);
        long faces = BinaryPrimitives.ReadUInt16LittleEndian(bytes[8..]);
        var afterFaces = HeaderLength + 6 * frames * vertices + 4 * uvs + 12 * faces;
        if (TilesAfterFaces(bytes, afterFaces, counted: true))
        {
            return ShadowkeyTextureHeader.Counted;
        }

        if (TilesAfterFaces(bytes, afterFaces, counted: false))
        {
            return ShadowkeyTextureHeader.Uncounted;
        }

        throw new InvalidDataException(
            $"'{name}': neither texture-header layout tiles the {bytes.Length}-byte payload after the face table ends at byte {afterFaces}.");
    }

    /// <summary>
    ///     Parses one mesh record, throwing <see cref="InvalidDataException" /> when it does not walk.
    ///     <paramref name="textureHeader" /> is <see cref="ShadowkeyTextureHeader.Counted" /> for every pack
    ///     record; a <c>.zsk</c> sky payload takes the variant <see cref="DetectTextureHeader" /> chooses.
    /// </summary>
    public static ShadowkeyMesh Parse(
        ReadOnlySpan<byte> bytes,
        string name,
        ShadowkeyTextureHeader textureHeader = ShadowkeyTextureHeader.Counted)
    {
        ArgumentNullException.ThrowIfNull(name);

        if (bytes.Length < HeaderLength)
        {
            throw new InvalidDataException(
                $"'{name}': the record is {bytes.Length} bytes, too short for the {HeaderLength}-byte header.");
        }

        var tag = BinaryPrimitives.ReadUInt16LittleEndian(bytes);
        int frameCount = BinaryPrimitives.ReadUInt16LittleEndian(bytes[2..]);
        int vertexCount = BinaryPrimitives.ReadUInt16LittleEndian(bytes[4..]);
        int uvCount = BinaryPrimitives.ReadUInt16LittleEndian(bytes[6..]);
        int faceCount = BinaryPrimitives.ReadUInt16LittleEndian(bytes[8..]);
        int coordinateCount = BinaryPrimitives.ReadUInt16LittleEndian(bytes[10..]);
        var trailer = BinaryPrimitives.ReadUInt16LittleEndian(bytes[12..]);

        if (tag != FormatTag)
        {
            throw new InvalidDataException(
                $"'{name}': header word 0 at byte 0 is {tag}, expected the format tag {FormatTag}.");
        }

        if (frameCount == 0)
        {
            throw new InvalidDataException(
                $"'{name}': the frame count at byte 2 is 0; a record has at least one frame.");
        }

        if (coordinateCount != 3 * vertexCount)
        {
            throw new InvalidDataException(
                $"'{name}': the coordinate count at byte 10 is {coordinateCount}, expected 3 x {vertexCount} vertices = {3 * vertexCount}.");
        }

        if (trailer != HeaderTrailer)
        {
            throw new InvalidDataException(
                $"'{name}': header word 6 at byte 12 is {trailer}, expected the constant {HeaderTrailer}.");
        }

        var position = (long)HeaderLength;
        var sections = new List<ShadowkeyMeshSection>(8) { new("header", 0, HeaderLength) };

        var vertices = ReadVertices(bytes, name, frameCount, vertexCount, ref position);
        AddSection(sections, "positions", position);
        var uvs = ReadUvs(bytes, name, uvCount, ref position);
        AddSection(sections, "uvs", position);
        var faces = ReadFaces(bytes, name, faceCount, vertexCount, uvCount, ref position);
        AddSection(sections, "faces", position);
        var textures = ReadTextures(bytes, name, textureHeader, ref position, sections);
        var sequences = ReadSequences(bytes, name, frameCount, ref position, sections);

        if (position != bytes.Length)
        {
            throw new InvalidDataException(
                $"'{name}': the record's sections end at byte {position} but the entry is {bytes.Length} bytes.");
        }

        return new ShadowkeyMesh(name, frameCount, vertexCount, vertices, uvs, faces, textures, sequences,
            textureHeader, sections.AsReadOnly());
    }

    /// <summary>Appends a section that starts where the previous one ended and ends at <paramref name="end" />.</summary>
    private static void AddSection(List<ShadowkeyMeshSection> sections, string sectionName, long end)
    {
        var previous = sections[^1];
        var offset = previous.Offset + previous.Length;
        sections.Add(new ShadowkeyMeshSection(sectionName, offset, (int)(end - offset)));
    }

    /// <summary>
    ///     Whether the texture header, the texels and the sequence table, read with one layout from
    ///     <paramref name="afterFaces" />, end exactly at the last byte (every count checked against the bytes first).
    /// </summary>
    private static bool TilesAfterFaces(ReadOnlySpan<byte> bytes, long afterFaces, bool counted)
    {
        var headerLength = counted ? 6 : 4;
        if (afterFaces + headerLength > bytes.Length)
        {
            return false;
        }

        var at = (int)afterFaces;
        long skins = counted ? BinaryPrimitives.ReadUInt16LittleEndian(bytes[at..]) : 1;
        long width = BinaryPrimitives.ReadUInt16LittleEndian(bytes[(at + (counted ? 2 : 0))..]);
        long height = BinaryPrimitives.ReadUInt16LittleEndian(bytes[(at + (counted ? 4 : 2))..]);
        var sequenceCountAt = afterFaces + headerLength + 2 * skins * width * height;
        if (sequenceCountAt + 2 > bytes.Length)
        {
            return false;
        }

        long sequenceCount = BinaryPrimitives.ReadUInt16LittleEndian(bytes[(int)sequenceCountAt..]);
        return sequenceCountAt + 2 + 6 * sequenceCount == bytes.Length;
    }

    /// <summary>The positions of one frame, in file order (Y up, integer mesh units).</summary>
    public Vector3[] FramePositions(int frame)
    {
        RequireFrame(frame);

        var positions = new Vector3[VertexCount];
        var start = frame * VertexCount;
        for (var i = 0; i < VertexCount; i++)
        {
            positions[i] = Vertices[start + i].ToVector3();
        }

        return positions;
    }

    /// <summary>
    ///     Unrolls one frame into per-corner positions and texel UVs — the shape a GLB/OBJ writer
    ///     wants, since a corner's vertex and UV indices are independent and cannot share one
    ///     index buffer. UVs stay in <b>texels</b>: divide by
    ///     <see cref="ShadowkeyTextureSet.Width" />/<see cref="ShadowkeyTextureSet.Height" /> for
    ///     normalised coordinates, and let the sampler wrap — values past the texture size are
    ///     normal here.
    /// </summary>
    public ShadowkeyMeshTriangles ToUnrolledTriangles(int frame)
    {
        RequireFrame(frame);

        var corners = Faces.Count * 3;
        var positions = new Vector3[corners];
        var uvs = new Vector2[corners];
        var indices = new int[corners];
        var frameBase = frame * VertexCount;

        for (var f = 0; f < Faces.Count; f++)
        {
            var face = Faces[f];
            var corner = f * 3;
            positions[corner] = Vertices[frameBase + face.V0].ToVector3();
            positions[corner + 1] = Vertices[frameBase + face.V1].ToVector3();
            positions[corner + 2] = Vertices[frameBase + face.V2].ToVector3();
            uvs[corner] = Uvs[face.T0].ToTexels();
            uvs[corner + 1] = Uvs[face.T1].ToTexels();
            uvs[corner + 2] = Uvs[face.T2].ToTexels();
            indices[corner] = corner;
            indices[corner + 1] = corner + 1;
            indices[corner + 2] = corner + 2;
        }

        return new ShadowkeyMeshTriangles(positions, uvs, indices);
    }

    /// <summary>
    ///     Decodes one skin AS THE GAME DRAWS IT (<see cref="DisplayedSkinTexels" />, the stored texels one word later)
    ///     into an <see cref="IndexedBitmap" /> plus the <see cref="Palette" /> built from those texels: the distinct 4:4:4
    ///     values in first-appearance order, each nibble replicated to 8 bits (<c>c8 = c4 * 17</c>, so 0xF maps to 0xFF).
    ///     <para>
    ///         The palette slot holding <see cref="MagentaColourKey" /> (exactly 0x0F0F, all 16 bits) gets alpha 0: the
    ///         engine's mesh rasterizers skip that pixel, a cutout. A near miss such as 0x0F0E or 0x1F0F is its own slot
    ///         and stays opaque. This is the one skin decode every pack-record path uses (the viewer scene, the neutral
    ///         snapshot of the Assets preview and the native capture); a sky is not decoded here, its drawer shows
    ///         <see cref="SkyTexels" />.
    ///     </para>
    ///     <para>
    ///         Throws when a skin holds more than 256 distinct colours. No retail skin does (the
    ///         worst is 233 of 319), but the texel encoding allows 4,096.
    ///     </para>
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="skin" /> is outside the record.</exception>
    public ShadowkeySkinImage DecodeSkin(int skin)
    {
        var texels = DisplayedSkinTexels(skin);
        var indices = new byte[texels.Length];
        var lookup = new Dictionary<ushort, byte>(MaxPaletteEntries);
        var colours = new ushort[MaxPaletteEntries];
        var used = 0;

        for (var i = 0; i < texels.Length; i++)
        {
            var texel = texels[i];
            if (!lookup.TryGetValue(texel, out var index))
            {
                if (used == MaxPaletteEntries)
                {
                    throw new InvalidDataException(
                        $"'{Name}': skin {skin} uses more than {MaxPaletteEntries} distinct colours; texel {i} is the {MaxPaletteEntries + 1}st.");
                }

                index = (byte)used;
                lookup[texel] = index;
                colours[used] = texel;
                used++;
            }

            indices[i] = index;
        }

        var rgb = new byte[Palette.RgbByteCount];
        for (var i = 0; i < used; i++)
        {
            var texel = colours[i];
            rgb[i * 3] = Expand4Bit((texel >> 8) & 0xF);
            rgb[i * 3 + 1] = Expand4Bit((texel >> 4) & 0xF);
            rgb[i * 3 + 2] = Expand4Bit(texel & 0xF);
        }

        var palette = Palette.FromRgb8(rgb);
        if (lookup.TryGetValue(MagentaColourKey, out var key))
        {
            palette = palette.WithTransparentIndex(key);
        }

        var bitmap = new IndexedBitmap(Textures.Width, Textures.Height, indices);
        return new ShadowkeySkinImage(bitmap, palette);
    }

    /// <summary>The number of texels of one skin the game keys out: displayed texels equal to <see cref="MagentaColourKey" />.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="skin" /> is outside the record.</exception>
    public int KeyedTexelCount(int skin)
    {
        var count = 0;
        foreach (var texel in DisplayedSkinTexels(skin))
        {
            if (texel == MagentaColourKey)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Replicates a 4-bit channel into 8 bits (<c>v * 17</c>), so 0 -&gt; 0 and 0xF -&gt; 0xFF.</summary>
    private static byte Expand4Bit(int value)
    {
        return (byte)(value * 17);
    }

    private static ShadowkeyVertex[] ReadVertices(
        ReadOnlySpan<byte> bytes, string name, int frameCount, int vertexCount, ref long position)
    {
        var count = (long)frameCount * vertexCount;
        RequireRoom(bytes, name, position, count * 6, "the vertex block");

        var vertices = new ShadowkeyVertex[count];
        var offset = (int)position;
        for (var i = 0; i < count; i++)
        {
            vertices[i] = new ShadowkeyVertex(
                BinaryPrimitives.ReadInt16LittleEndian(bytes[offset..]),
                BinaryPrimitives.ReadInt16LittleEndian(bytes[(offset + 2)..]),
                BinaryPrimitives.ReadInt16LittleEndian(bytes[(offset + 4)..]));
            offset += 6;
        }

        position = offset;
        return vertices;
    }

    private static ShadowkeyUv[] ReadUvs(
        ReadOnlySpan<byte> bytes, string name, int uvCount, ref long position)
    {
        RequireRoom(bytes, name, position, (long)uvCount * 4, "the UV block");

        var uvs = new ShadowkeyUv[uvCount];
        var offset = (int)position;
        for (var i = 0; i < uvCount; i++)
        {
            uvs[i] = new ShadowkeyUv(
                BinaryPrimitives.ReadUInt16LittleEndian(bytes[offset..]),
                BinaryPrimitives.ReadUInt16LittleEndian(bytes[(offset + 2)..]));
            offset += 4;
        }

        position = offset;
        return uvs;
    }

    private static ShadowkeyFace[] ReadFaces(
        ReadOnlySpan<byte> bytes, string name, int faceCount, int vertexCount, int uvCount, ref long position)
    {
        RequireRoom(bytes, name, position, (long)faceCount * 12, "the face block");

        var faces = new ShadowkeyFace[faceCount];
        var offset = (int)position;
        for (var i = 0; i < faceCount; i++)
        {
            var face = new ShadowkeyFace(
                BinaryPrimitives.ReadUInt16LittleEndian(bytes[offset..]),
                BinaryPrimitives.ReadUInt16LittleEndian(bytes[(offset + 2)..]),
                BinaryPrimitives.ReadUInt16LittleEndian(bytes[(offset + 4)..]),
                BinaryPrimitives.ReadUInt16LittleEndian(bytes[(offset + 6)..]),
                BinaryPrimitives.ReadUInt16LittleEndian(bytes[(offset + 8)..]),
                BinaryPrimitives.ReadUInt16LittleEndian(bytes[(offset + 10)..]));

            if (face.V0 >= vertexCount || face.V1 >= vertexCount || face.V2 >= vertexCount)
            {
                throw new InvalidDataException(
                    $"'{name}': face {i} at byte {offset} indexes vertex {Math.Max(face.V0, Math.Max(face.V1, face.V2))} of {vertexCount}.");
            }

            if (face.T0 >= uvCount || face.T1 >= uvCount || face.T2 >= uvCount)
            {
                throw new InvalidDataException(
                    $"'{name}': face {i} at byte {offset} indexes UV {Math.Max(face.T0, Math.Max(face.T1, face.T2))} of {uvCount}.");
            }

            faces[i] = face;
            offset += 12;
        }

        position = offset;
        return faces;
    }

    private static ShadowkeyTextureSet ReadTextures(
        ReadOnlySpan<byte> bytes,
        string name,
        ShadowkeyTextureHeader textureHeader,
        ref long position,
        List<ShadowkeyMeshSection> sections)
    {
        var offset = (int)position;
        int textureCount;
        int width;
        int height;
        if (textureHeader == ShadowkeyTextureHeader.Counted)
        {
            RequireRoom(bytes, name, position, 6, "the texture header");
            textureCount = BinaryPrimitives.ReadUInt16LittleEndian(bytes[offset..]);
            width = BinaryPrimitives.ReadUInt16LittleEndian(bytes[(offset + 2)..]);
            height = BinaryPrimitives.ReadUInt16LittleEndian(bytes[(offset + 4)..]);
            offset += 6;
        }
        else if (textureHeader == ShadowkeyTextureHeader.Uncounted)
        {
            RequireRoom(bytes, name, position, 4, "the uncounted texture header");
            textureCount = 1;
            width = BinaryPrimitives.ReadUInt16LittleEndian(bytes[offset..]);
            height = BinaryPrimitives.ReadUInt16LittleEndian(bytes[(offset + 2)..]);
            offset += 4;
        }
        else
        {
            throw new ArgumentOutOfRangeException(nameof(textureHeader), textureHeader, "Unknown texture-header layout.");
        }

        AddSection(sections, "texture-header", offset);
        var texelsPerSkin = (long)width * height;
        RequireRoom(bytes, name, offset, texelsPerSkin * textureCount * 2, "the texture block");

        var skins = new List<ushort[]>(textureCount);
        for (var t = 0; t < textureCount; t++)
        {
            var texels = new ushort[texelsPerSkin];
            for (var i = 0; i < texels.Length; i++)
            {
                texels[i] = BinaryPrimitives.ReadUInt16LittleEndian(bytes[(offset + i * 2)..]);
            }

            skins.Add(texels);
            offset += (int)(texelsPerSkin * 2);
        }

        position = offset;
        AddSection(sections, "texels", position);
        return new ShadowkeyTextureSet(width, height, skins);
    }

    private static ShadowkeySequence[] ReadSequences(
        ReadOnlySpan<byte> bytes, string name, int frameCount, ref long position, List<ShadowkeyMeshSection> sections)
    {
        RequireRoom(bytes, name, position, 2, "the sequence count");

        var offset = (int)position;
        int sequenceCount = BinaryPrimitives.ReadUInt16LittleEndian(bytes[offset..]);
        offset += 2;
        AddSection(sections, "sequence-count", offset);

        RequireRoom(bytes, name, offset, (long)sequenceCount * 6, "the sequence table");

        var sequences = new ShadowkeySequence[sequenceCount];
        for (var i = 0; i < sequenceCount; i++)
        {
            var sequence = new ShadowkeySequence(
                BinaryPrimitives.ReadUInt16LittleEndian(bytes[offset..]),
                BinaryPrimitives.ReadUInt16LittleEndian(bytes[(offset + 2)..]),
                BinaryPrimitives.ReadUInt16LittleEndian(bytes[(offset + 4)..]));

            if (sequence.Start >= sequence.EndExclusive || sequence.EndExclusive > frameCount)
            {
                throw new InvalidDataException(
                    $"'{name}': sequence {i} at byte {offset} is [{sequence.Start}, {sequence.EndExclusive}) over {frameCount} frames.");
            }

            sequences[i] = sequence;
            offset += 6;
        }

        position = offset;
        AddSection(sections, "sequences", position);
        return sequences;
    }

    private static void RequireRoom(ReadOnlySpan<byte> bytes, string name, long position, long length, string what)
    {
        if (position + length > bytes.Length)
        {
            throw new InvalidDataException(
                $"'{name}': {what} needs {length} bytes at byte {position}, past the {bytes.Length}-byte record.");
        }
    }

    private void RequireSkin(int skin)
    {
        if (skin < 0 || skin >= Textures.Skins.Count)
        {
            throw new ArgumentOutOfRangeException(
                nameof(skin), skin, $"'{Name}': the record has {Textures.Skins.Count} skins.");
        }
    }

    private void RequireFrame(int frame)
    {
        if (frame < 0 || frame >= FrameCount)
        {
            throw new ArgumentOutOfRangeException(
                nameof(frame), frame, $"'{Name}': the record has {FrameCount} frames.");
        }
    }
}
