using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Numerics;
using System.Text;
using BethesdaMultitool.Core.Formats.Dds;
using DDXConv;
using Slfx77.Multitool.Media.Images;

namespace BethesdaMultitool.Core.Formats.Ddx;

/// <summary>
///     The texture containers of The Elder Scrolls IV: Oblivion on Xbox 360 (the 2006-2-13 final's
///     <c>data\Textures\Oblivion - Textures.bsa</c>: 7,734 XDDO and 4,607 XDDC entries, every one named <c>.ddx</c>,
///     and 3 plain DDS), rebuilt into a PC DDS so that every texture consumer reads them unchanged, as a DDX is relaid
///     out by DDXConv and a PlayStation 3 3PZO is rebuilt (<see cref="Ps3TextureContainer" />).
///     <para>
///         The layout, as two independent readers measured it over all 12,344 entries and 17,997 textures
///         (OB-X360-MEASURE MEASURE.md and verify/VERIFY.md, December 1, 2026), every entry walking to its exact end:
///         XDDO is <c>XDDO</c>, a big-endian path length, the path (no NUL, no extension), a fixed 16-byte head
///         (<c>00 03 00 01 00 00 00 00 FF FF 00 00 FF FF 00 00</c> on every texture), the 24-byte Xenos texture fetch
///         constant (six big-endian words), then the payload to the end of the entry. XDDC is a texture SET:
///         <c>XDDC</c>, the path length and path, n (the diffuse names) and k (the companions) as bytes, n names each a
///         length byte and a suffix (<c>""</c> for the base, else <c>_Black.dds</c>, <c>_Snow.dds</c>, ...), k
///         companion kind bytes, then n + k textures, each the head, the fetch constant, a big-endian payload size and
///         the payload. Companion kinds: 1 is the PC <c>_n.dds</c>'s normal (k_DXN, X then Y), 6 its alpha (k_DXT5A), 5
///         the PC <c>_g.dds</c> (k_8); kinds 8 and 9 (4 textures each, DXT1 and DXT5), beside whose sets the PC has a
///         <c>_hh.dds</c> and an <c>_n.dds</c>, were not compared with them (Unknown), and no name reaches them.
///     </para>
///     <para>
///         The payload is raw Xenos GPU memory. Level 0 is tiled by the Xenos 2D address rule
///         (<see cref="XenosTextureLayout" />, the rule DDXConv's <c>TiledOffset2DRow</c> and
///         <c>TiledOffset2DColumn</c> state) over a surface padded to 32 x 32 elements (a 4 x 4 block, or one texel for
///         k_8 and k_5_6_5), each surface rounded up to 4 KB; levels 1 to T - 1 follow one surface each and one surface
///         holds levels T and smaller, T = max(0, ceil(log2(min edge)) - 4), level T + i at DDXConv's
///         <see cref="TextureUtilities.ComputeTailLevelOffset" /> (i, w >> T, h >> T); with T = 0 every level, level 0
///         included, sits in one surface at its tail offset (16 texels along x, or along y when the width is the wider
///         edge). The stored size equals that footprint on 17,997 of 17,997 textures and the fetch constant's mip
///         address x 4,096 the level-0 surface on all 13,970 with mips and T above 0 (0 on the 244 chains with T = 0).
///         Byte order: endian 1 swaps every 16-bit word, after which the blocks are standard little-endian BC1 to BC5;
///         k_8 is not swapped. k_8_8_8_8 (50 textures) is LINEAR: rows of 256 bytes, each texel's 32-bit word reversed
///         (endian 2), then read as B, G, R, A, the tail origin applying the same way.
///     </para>
///     <para>
///         Levels: every level of a tiled texture is rebuilt. Level 0 is the measurement's (right reading beats every
///         wrong one on 246 of 257 PC twins, ties on 11); the levels after it were measured for this reader on 19 tiled
///         textures, 133 levels (OB-X360-XDDO measure/mips.txt, against the Steam twin's level of the same size): at
///         most 2.70 on the 52 levels of 256 texels or more that are not DXN, where the same level read at the
///         payload's start gives 2.78 to 152 and a tail level read at its surface's origin 25.7 to 186. A LINEAR
///         texture keeps level 0 alone: the 12 linear textures with a chain are all 4 x 4 or 2 x 2, and their smaller
///         levels' place was not measured.
///     </para>
///     <para>
///         Output: the block formats keep their blocks (DXT1, DXT3, DXT5, ATI2 for k_DXN, ATI1 for k_DXT5A), k_8
///         becomes an 8-bit luminance DDS, k_5_6_5 an R5G6B5 one and k_8_8_8_8 A8R8G8B8: a relayout, no pixel changed.
///         The one decoded output is the normal map of a set that stores kind 6
///         (<see cref="OblivionXboxTextureRole.Normal" />): kind 1 and kind 6 decoded by
///         <see cref="DdsTextureDecoder" /> and written as A8R8G8B8, X and Y in red and green, Z rebuilt in blue by the
///         decoder's BC5 rule (Assumed), kind 6 in alpha.
///     </para>
///     <para>
///         Guards, each a one-sentence refusal, never an exception: the walk tiles the entry exactly; the head is the
///         fixed one; the fetch constant is a 2D texture of type 2 with packed mips, of one of the eight (format, byte
///         order, tiling) combinations the build stores; the stored size equals the footprint; the mip address agrees;
///         a level count no larger than the edges allow; the rebuilt file within <see cref="MaximumOutputBytes" />.
///     </para>
/// </summary>
internal static class OblivionXboxTextureContainer
{
    /// <summary>The mark of a single texture.</summary>
    public const string SingleMagic = "XDDO";

    /// <summary>The mark of a texture set.</summary>
    public const string SetMagic = "XDDC";

    /// <summary>The rebuild rule's version, named in every identity that stores a rebuilt texture's pixels.</summary>
    public const string RebuildVersion = "bmt-xddo-xddc-rebuild/v1";

    /// <summary>The largest DDS file a rebuild writes, magic and header included (64 MiB).</summary>
    public const long MaximumOutputBytes = 64L * 1024 * 1024;

    /// <summary>The longest stored path a container may declare.</summary>
    public const int MaximumPathBytes = 1024;

    /// <summary>Companion kind 1: the normal map's X and Y (k_DXN; the PC <c>_n.dds</c>'s RGB).</summary>
    public const byte NormalKind = 1;

    /// <summary>Companion kind 5: the glow map (k_8; the PC <c>_g.dds</c>).</summary>
    public const byte GlowKind = 5;

    /// <summary>Companion kind 6: the normal map's alpha (k_DXT5A; the PC <c>_n.dds</c>'s alpha).</summary>
    public const byte NormalAlphaKind = 6;

    private const int HeadBytes = 16;
    private const int FetchConstantBytes = 24;
    private const int DdsFileHeaderBytes = 128;
    private const int TileElements = 32;
    private const int SurfaceAlignment = 4096;
    private const int LinearRowAlignment = 256;
    private const int MipAddressUnit = 4096;
    private const int FetchType = 2;
    private const int Dimension2D = 1;

    // DDS_HEADER and DDS_PIXELFORMAT flags (Microsoft's DDS programming guide).
    private const uint DdsdCaps = 0x1;
    private const uint DdsdHeight = 0x2;
    private const uint DdsdWidth = 0x4;
    private const uint DdsdPitch = 0x8;
    private const uint DdsdPixelFormat = 0x1000;
    private const uint DdsdMipMapCount = 0x20000;
    private const uint DdsdLinearSize = 0x80000;
    private const uint DdscapsComplex = 0x8;
    private const uint DdscapsTexture = 0x1000;
    private const uint DdscapsMipMap = 0x400000;

    private static readonly DdsPixelFormat Argb32 =
        new(0x41, 0, 32, 0x00FF0000, 0x0000FF00, 0x000000FF, 0xFF000000, false);

    /// <summary>
    ///     The eight (format, byte order, tiling) combinations the build stores (MEASURE.md section 1.2: format bytes
    ///     0x54 5,140, 0x53 3,745, 0x71 3,473, 0x52 3,441, 0x7B 1,748, 0x02 399, 0x86 50, 0x44 1), each with its DDS.
    /// </summary>
    private static readonly XenosFormat[] Formats =
    [
        new(0x12, 1, true, 4, 8, "k_DXT1", FourCc("DXT1")),
        new(0x13, 1, true, 4, 16, "k_DXT2_3", FourCc("DXT3")),
        new(0x14, 1, true, 4, 16, "k_DXT4_5", FourCc("DXT5")),
        new(0x31, 1, true, 4, 16, "k_DXN", FourCc("ATI2")),
        new(0x3B, 1, true, 4, 8, "k_DXT5A", FourCc("ATI1")),
        new(0x02, 0, true, 1, 1, "k_8", new DdsPixelFormat(0x20000, 0, 8, 0xFF, 0, 0, 0, false)),
        new(0x04, 1, true, 1, 2, "k_5_6_5", new DdsPixelFormat(0x40, 0, 16, 0xF800, 0x07E0, 0x001F, 0, false)),
        new(0x06, 2, false, 1, 4, "k_8_8_8_8", Argb32)
    ];

    /// <summary>The fixed 16 bytes before every texture's fetch constant.</summary>
    private static ReadOnlySpan<byte> FixedHead =>
        [0x00, 0x03, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0xFF, 0xFF, 0x00, 0x00, 0xFF, 0xFF, 0x00, 0x00];

    /// <summary>Whether the bytes open with either mark (<c>XDDO</c> or <c>XDDC</c>); nothing else is read.</summary>
    /// <param name="bytes">The leading bytes of a file or entry.</param>
    /// <returns>True for either mark.</returns>
    public static bool IsContainer(ReadOnlySpan<byte> bytes) => bytes.StartsWith("XDDO"u8) || IsSet(bytes);

    /// <summary>Whether the bytes open with the texture set's mark (<c>XDDC</c>).</summary>
    /// <param name="bytes">The leading bytes of a file or entry.</param>
    /// <returns>True for <c>XDDC</c>.</returns>
    public static bool IsSet(ReadOnlySpan<byte> bytes) => bytes.StartsWith("XDDC"u8);

    /// <summary>The first stored texture's size, from its fetch constant, without rebuilding anything.</summary>
    /// <param name="container">The whole container.</param>
    /// <param name="width">The first texture's width.</param>
    /// <param name="height">The first texture's height.</param>
    /// <returns>False when the bytes are not a container whose walk succeeds.</returns>
    public static bool TryReadSize(byte[] container, out int width, out int height)
    {
        ArgumentNullException.ThrowIfNull(container);
        width = 0;
        height = 0;
        if (!IsContainer(container) || !TryReadParts(container, out _, out var parts, out _))
        {
            return false;
        }

        width = parts[0].Fetch.Width;
        height = parts[0].Fetch.Height;
        return true;
    }

    /// <summary>
    ///     Walks a container: its stored path and every texture's place, kind and fetch constant, without reading a
    ///     payload. An XDDO has one part (suffix <c>""</c>, no kind); an XDDC its n diffuse parts (each with its
    ///     suffix) then its k companions (each with its kind), in stored order.
    /// </summary>
    /// <param name="container">The whole container.</param>
    /// <param name="path">The stored path (Latin-1, no extension).</param>
    /// <param name="parts">The textures in stored order.</param>
    /// <param name="refusal">Why the walk failed, one sentence a log can carry.</param>
    /// <returns>True when the bytes walk to their exact end.</returns>
    public static bool TryReadParts(byte[] container, [NotNullWhen(true)] out string? path,
        [NotNullWhen(true)] out IReadOnlyList<OblivionXboxTexturePart>? parts, [NotNullWhen(false)] out string? refusal)
    {
        ArgumentNullException.ThrowIfNull(container);
        path = null;
        parts = null;
        var span = container.AsSpan();
        if (!IsContainer(span))
        {
            refusal = "The bytes do not open with the XDDO or XDDC mark.";
            return false;
        }

        var magic = IsSet(span) ? SetMagic : SingleMagic;
        if (span.Length < 8)
        {
            refusal = string.Create(CultureInfo.InvariantCulture,
                $"The {magic} container is {span.Length} bytes, shorter than its mark and path length.");
            return false;
        }

        var pathLength = BinaryPrimitives.ReadUInt32BigEndian(span[4..]);
        if (pathLength > MaximumPathBytes || pathLength > (uint)(span.Length - 8))
        {
            refusal = string.Create(CultureInfo.InvariantCulture,
                $"The {magic} container declares a {pathLength}-byte path in {span.Length} bytes (at most " +
                $"{MaximumPathBytes}).");
            return false;
        }

        path = Encoding.Latin1.GetString(span.Slice(8, (int)pathLength));
        var position = 8 + (int)pathLength;
        var list = new List<OblivionXboxTexturePart>();
        if (magic == SingleMagic)
        {
            if (!TryReadTextureHead(span, position, magic, 0, out var fetch, out refusal))
            {
                return false;
            }

            var payloadOffset = position + HeadBytes + FetchConstantBytes;
            list.Add(new OblivionXboxTexturePart(0, string.Empty, null, fetch, payloadOffset,
                span.Length - payloadOffset));
            parts = list;
            return true;
        }

        if (span.Length - position < 2)
        {
            refusal = "The XDDC set ends before its name and companion counts.";
            return false;
        }

        int names = span[position];
        int companions = span[position + 1];
        position += 2;
        if (names == 0)
        {
            refusal = "The XDDC set names no diffuse texture.";
            return false;
        }

        var suffixes = new string[names];
        for (var name = 0; name < names; name++)
        {
            if (position >= span.Length || span[position] > span.Length - position - 1)
            {
                refusal = string.Create(CultureInfo.InvariantCulture,
                    $"The XDDC set's diffuse name {name} runs past its {span.Length} bytes.");
                return false;
            }

            suffixes[name] = Encoding.Latin1.GetString(span.Slice(position + 1, span[position]));
            position += 1 + span[position];
        }

        if (companions > span.Length - position)
        {
            refusal = "The XDDC set's companion kinds run past its end.";
            return false;
        }

        var kinds = span.Slice(position, companions).ToArray();
        position += companions;
        for (var part = 0; part < names + companions; part++)
        {
            if (!TryReadTextureHead(span, position, magic, part, out var fetch, out refusal))
            {
                return false;
            }

            if (span.Length - position < HeadBytes + FetchConstantBytes + 4)
            {
                refusal = string.Create(CultureInfo.InvariantCulture,
                    $"The XDDC set's texture {part} has no payload size.");
                return false;
            }

            var size = BinaryPrimitives.ReadUInt32BigEndian(span[(position + HeadBytes + FetchConstantBytes)..]);
            position += HeadBytes + FetchConstantBytes + 4;
            if (size > (uint)(span.Length - position))
            {
                refusal = string.Create(CultureInfo.InvariantCulture,
                    $"The XDDC set's texture {part} declares {size} bytes where {span.Length - position} remain.");
                return false;
            }

            list.Add(part < names
                ? new OblivionXboxTexturePart(part, suffixes[part], null, fetch, position, (int)size)
                : new OblivionXboxTexturePart(part, null, kinds[part - names], fetch, position, (int)size));
            position += (int)size;
        }

        if (position != span.Length)
        {
            refusal = string.Create(CultureInfo.InvariantCulture,
                $"The XDDC set ends at byte {position} of its {span.Length}.");
            return false;
        }

        parts = list;
        refusal = null;
        return true;
    }

    /// <summary>
    ///     Rebuilds one texture of a container as a PC DDS: the member's part relaid out (untiled, its byte order
    ///     undone, every level of a tiled texture), or for <see cref="OblivionXboxTextureRole.Normal" /> with a stored
    ///     kind 6 the decoded composite. A member the container does not hold is refused, never substituted.
    /// </summary>
    /// <param name="container">The whole container.</param>
    /// <param name="member">Which texture.</param>
    /// <param name="dds">The DDS file: magic, little-endian header, top level first.</param>
    /// <param name="refusal">Why nothing was rebuilt, one sentence a log can carry.</param>
    /// <returns>True when rebuilt.</returns>
    public static bool TryRebuild(byte[] container, OblivionXboxTextureMember member,
        [NotNullWhen(true)] out byte[]? dds, [NotNullWhen(false)] out string? refusal)
    {
        ArgumentNullException.ThrowIfNull(container);
        dds = null;
        if (!TryReadParts(container, out _, out var parts, out refusal))
        {
            return false;
        }

        var magic = IsSet(container) ? SetMagic : SingleMagic;
        switch (member.Role)
        {
            case OblivionXboxTextureRole.FirstStored:
                return TryRebuildPart(container, parts[0], out dds, out refusal);
            case OblivionXboxTextureRole.Diffuse:
                foreach (var part in parts)
                {
                    if (part.Suffix is { } suffix && suffix.Equals(member.Suffix, StringComparison.OrdinalIgnoreCase))
                    {
                        return TryRebuildPart(container, part, out dds, out refusal);
                    }
                }

                var held = string.Join(", ",
                    parts.Where(static p => p.Suffix is not null).Select(static p => "'" + p.Suffix + "'"));
                refusal = string.Create(CultureInfo.InvariantCulture,
                    $"The {magic} container holds no diffuse texture named '{member.Suffix}' (it holds {held}).");
                return false;
            case OblivionXboxTextureRole.Normal:
                return TryRebuildNormal(container, parts, magic, out dds, out refusal);
            case OblivionXboxTextureRole.Glow:
                if (Companion(parts, GlowKind) is { } glow)
                {
                    return TryRebuildPart(container, glow, out dds, out refusal);
                }

                refusal = string.Create(CultureInfo.InvariantCulture,
                    $"The {magic} container holds no companion of kind {GlowKind} (the glow map).");
                return false;
            default:
                refusal = string.Create(CultureInfo.InvariantCulture, $"Unknown member role {member.Role}.");
                return false;
        }
    }

    /// <summary>
    ///     Rebuilds one stored texture as a PC DDS: untiled (or read linearly), its byte order undone, every level of a
    ///     tiled texture (level 0 alone for a linear one), in the DDS format of its Xenos format.
    /// </summary>
    /// <param name="container">The whole container.</param>
    /// <param name="part">One of the container's parts (<see cref="TryReadParts" />).</param>
    /// <param name="dds">The DDS file.</param>
    /// <param name="refusal">Why nothing was rebuilt.</param>
    /// <returns>True when rebuilt.</returns>
    public static bool TryRebuildPart(byte[] container, OblivionXboxTexturePart part,
        [NotNullWhen(true)] out byte[]? dds, [NotNullWhen(false)] out string? refusal)
    {
        ArgumentNullException.ThrowIfNull(container);
        dds = null;
        if (part.PayloadOffset < 0 || part.PayloadBytes < 0 ||
            part.PayloadOffset > container.Length - part.PayloadBytes)
        {
            refusal = string.Create(CultureInfo.InvariantCulture,
                $"Texture {part.Index}'s payload lies outside the container's {container.Length} bytes.");
            return false;
        }

        return TryRebuildSurface(container.AsSpan(part.PayloadOffset, part.PayloadBytes), part.Fetch, part.Index,
            out dds, out refusal);
    }

    /// <summary>The padded allocation for level zero, including a packed tail when it shares that surface.</summary>
    internal static long BaseSurfaceBytes(OblivionXboxFetch fetch)
    {
        if (!TryFormat(fetch, 0, out var format, out var refusal))
            throw new InvalidDataException(refusal);
        return SurfaceBytes(fetch.Width, fetch.Height, format);
    }

    /// <summary>Checks the declared GPU allocation and mip address without reading or inflating its contents.</summary>
    internal static bool FitsAllocation(OblivionXboxFetch fetch, int payloadBytes) =>
        TryFormat(fetch, 0, out var format, out _) && TryPlaceLevels(fetch, format, payloadBytes, 0, out _, out _);

    /// <summary>Rebuilds a complete original Xenon GPU allocation using its six-word fetch constant.</summary>
    internal static bool TryRebuildSurface(ReadOnlySpan<byte> payload, OblivionXboxFetch fetch, int index,
        [NotNullWhen(true)] out byte[]? dds, [NotNullWhen(false)] out string? refusal)
    {
        dds = null;
        if (!TryFormat(fetch, index, out var format, out refusal) ||
            !TryPlaceLevels(fetch, format, payload.Length, index, out var places, out refusal))
        {
            return false;
        }

        var written = format.Tiled ? places.Length : 1;
        long body = 0;
        for (var level = 0; level < written; level++)
        {
            body += LevelBytes(places[level].Width, places[level].Height, format);
        }

        if (DdsFileHeaderBytes + body > MaximumOutputBytes)
        {
            refusal = string.Create(CultureInfo.InvariantCulture,
                $"Texture {index} would rebuild to a {DdsFileHeaderBytes + body}-byte DDS, over the " +
                $"{MaximumOutputBytes}-byte bound.");
            return false;
        }

        var output = new byte[DdsFileHeaderBytes + body];
        WriteHeader(output, fetch.Width, fetch.Height, written, format.Dds,
            format.Dds.Compressed
                ? (uint)LevelBytes(fetch.Width, fetch.Height, format)
                : (uint)(Elements(fetch.Width, format.UnitEdge) * format.ElementBytes));
        var cursor = DdsFileHeaderBytes;
        for (var level = 0; level < written; level++)
        {
            var place = places[level];
            var levelBytes = (int)LevelBytes(place.Width, place.Height, format);
            var destination = output.AsSpan(cursor, levelBytes);
            var surface = payload.Slice((int)place.SurfaceOffset, (int)place.SurfaceBytes);
            refusal = format.Tiled
                ? Untile(surface, destination, place, format, index, level)
                : ReadLinear(surface, destination, place, format, index);
            if (refusal is not null)
            {
                return false;
            }

            Swap(destination, format.Endian);
            cursor += levelBytes;
        }

        dds = output;
        refusal = null;
        return true;
    }

    /// <summary>
    ///     The PC <c>_n.dds</c> of a set: kind 1 alone as stored (ATI2: X and Y, no alpha, as the PC twin is an
    ///     alpha-less DXT1 on 7 of 7 sampled kind-1-only sets), or with kind 6 the decoded composite in A8R8G8B8 (the
    ///     PC twin is a DXT5 or DXT3 on 7 of 7 sampled sets with both). Kind 6 is half kind 1's size on 53 of the 1,748
    ///     sets with both (every one a character head); its level L - s then gives level L's alpha, level 0's read at
    ///     the texel (x >> s, y >> s): the console samples the two separately, and how it filters the smaller one is
    ///     not read (Inferred).
    /// </summary>
    private static bool TryRebuildNormal(byte[] container, IReadOnlyList<OblivionXboxTexturePart> parts, string magic,
        [NotNullWhen(true)] out byte[]? dds, [NotNullWhen(false)] out string? refusal)
    {
        dds = null;
        if (Companion(parts, NormalKind) is not { } normalPart)
        {
            refusal = string.Create(CultureInfo.InvariantCulture,
                $"The {magic} container holds no companion of kind {NormalKind} (the normal map).");
            return false;
        }

        var alphaPart = Companion(parts, NormalAlphaKind);

        // The composite's size follows from kind 1's fetch constant alone (the levels its rebuild writes), so the bound
        // refuses before anything is rebuilt or decoded: a 4,096-edge decode is about 85 MB with its levels.
        var body = alphaPart is null ? 0 : CompositeBodyBytes(normalPart.Fetch);
        if (DdsFileHeaderBytes + body > MaximumOutputBytes)
        {
            refusal = string.Create(CultureInfo.InvariantCulture,
                $"The set's normal map would compose to a {DdsFileHeaderBytes + body}-byte DDS, over the " +
                $"{MaximumOutputBytes}-byte bound.");
            return false;
        }

        if (!TryRebuildPart(container, normalPart, out var normalDds, out refusal))
        {
            return false;
        }

        if (alphaPart is not { } alphaStored)
        {
            dds = normalDds;
            return true;
        }

        if (!TryRebuildPart(container, alphaStored, out var alphaDds, out refusal))
        {
            return false;
        }

        var normal = DdsTextureDecoder.Decode(normalDds);
        var alpha = DdsTextureDecoder.Decode(alphaDds);
        if (normal is null || alpha is null)
        {
            refusal = "The set's normal map or its kind 6 alpha was rebuilt, but does not decode here.";
            return false;
        }

        long decodedBytes = 0;
        foreach (var level in normal.MipLevels)
        {
            decodedBytes += (long)level.Width * level.Height * 4;
        }

        if (decodedBytes != body)
        {
            refusal = string.Create(CultureInfo.InvariantCulture,
                $"The set's normal map decodes to {decodedBytes} bytes of levels where its fetch constant implies " +
                $"{body}.");
            return false;
        }

        var shift = 0;
        while ((alpha.Width << shift) < normal.Width && shift < 16)
        {
            shift++;
        }

        if (alpha.Width << shift != normal.Width || alpha.Height << shift != normal.Height)
        {
            refusal = string.Create(CultureInfo.InvariantCulture,
                $"The set's kind 6 alpha is {alpha.Width} x {alpha.Height} and its normal map {normal.Width} x " +
                $"{normal.Height}: not the same size or a power of two smaller on both edges.");
            return false;
        }

        var output = new byte[DdsFileHeaderBytes + body];
        WriteHeader(output, normal.Width, normal.Height, normal.MipCount, Argb32, (uint)(normal.Width * 4));
        var cursor = DdsFileHeaderBytes;
        for (var index = 0; index < normal.MipCount; index++)
        {
            var level = normal.MipLevels[index];
            var source = alpha.MipLevels[Math.Clamp(index - shift, 0, alpha.MipCount - 1)];
            for (var y = 0; y < level.Height; y++)
            {
                var alphaRow = Math.Min(source.Height - 1, (int)((long)y * source.Height / level.Height));
                for (var x = 0; x < level.Width; x++)
                {
                    var alphaColumn = Math.Min(source.Width - 1, (int)((long)x * source.Width / level.Width));
                    var texel = ((y * level.Width) + x) * 4;
                    output[cursor] = level.Pixels[texel + 2];
                    output[cursor + 1] = level.Pixels[texel + 1];
                    output[cursor + 2] = level.Pixels[texel];
                    output[cursor + 3] = source.Pixels[((alphaRow * source.Width) + alphaColumn) * 4];
                    cursor += 4;
                }
            }
        }

        dds = output;
        return true;
    }

    /// <summary>
    ///     The bytes of a composite normal map's levels, four per texel, from kind 1's fetch constant: every level of a
    ///     tiled kind 1, level 0 alone for a linear one (what <see cref="TryRebuildPart" /> writes and the decoder
    ///     returns).
    /// </summary>
    private static long CompositeBodyBytes(OblivionXboxFetch fetch)
    {
        var levels = fetch.Tiled ? fetch.Levels : 1;
        long body = 0;
        for (var level = 0; level < levels; level++)
        {
            body += (long)Math.Max(1, fetch.Width >> level) * Math.Max(1, fetch.Height >> level) * 4;
        }

        return body;
    }

    /// <summary>The first companion of a kind, or null.</summary>
    private static OblivionXboxTexturePart? Companion(IReadOnlyList<OblivionXboxTexturePart> parts, byte kind)
    {
        foreach (var part in parts)
        {
            if (part.Kind == kind)
            {
                return part;
            }
        }

        return null;
    }

    /// <summary>Reads one texture's fixed head and fetch constant at a position.</summary>
    private static bool TryReadTextureHead(ReadOnlySpan<byte> span, int position, string magic, int part,
        out OblivionXboxFetch fetch, [NotNullWhen(false)] out string? refusal)
    {
        fetch = default;
        if (span.Length - position < HeadBytes + FetchConstantBytes)
        {
            refusal = string.Create(CultureInfo.InvariantCulture,
                $"The {magic} container ends inside texture {part}'s head and fetch constant.");
            return false;
        }

        if (!span.Slice(position, HeadBytes).SequenceEqual(FixedHead))
        {
            refusal = string.Create(CultureInfo.InvariantCulture,
                $"Texture {part}'s 16-byte head is {Convert.ToHexString(span.Slice(position, HeadBytes))}, not the " +
                $"head every measured texture carries.");
            return false;
        }

        fetch = OblivionXboxFetch.Read(span.Slice(position + HeadBytes, FetchConstantBytes));
        refusal = null;
        return true;
    }

    /// <summary>The admitted format of a fetch constant, or the reason it is refused.</summary>
    private static bool TryFormat(OblivionXboxFetch fetch, int part, out XenosFormat format,
        [NotNullWhen(false)] out string? refusal)
    {
        format = default;
        if (fetch.Type != FetchType || fetch.Dimension != Dimension2D || !fetch.PackedMips)
        {
            refusal = string.Create(CultureInfo.InvariantCulture,
                $"Texture {part}'s fetch constant is type {fetch.Type}, dimension {fetch.Dimension}, packed mips " +
                $"{fetch.PackedMips}; every measured texture is type 2, 2D, with packed mips.");
            return false;
        }

        foreach (var candidate in Formats)
        {
            if (candidate.Code == fetch.Format && candidate.Endian == fetch.Endian && candidate.Tiled == fetch.Tiled)
            {
                format = candidate;
                refusal = null;
                return true;
            }
        }

        refusal = string.Create(CultureInfo.InvariantCulture,
            $"Texture {part}'s Xenos format 0x{fetch.Format:X2} (byte order {fetch.Endian}, " +
            $"{(fetch.Tiled ? "tiled" : "linear")}) is not one the build stores.");
        return false;
    }

    /// <summary>
    ///     Places every level of a texture in its payload by the footprint rule, and checks the stored size and the mip
    ///     address against it.
    /// </summary>
    private static bool TryPlaceLevels(OblivionXboxFetch fetch, XenosFormat format, int payloadBytes, int part,
        out LevelPlace[] places, [NotNullWhen(false)] out string? refusal)
    {
        places = [];
        var width = fetch.Width;
        var height = fetch.Height;
        var levels = fetch.Levels;
        if (levels > CeilLog2(Math.Max(width, height)) + 1)
        {
            refusal = string.Create(CultureInfo.InvariantCulture,
                $"Texture {part} declares {levels} levels for {width} x {height}.");
            return false;
        }

        var tail = TailBaseLevel(width, height);
        var list = new LevelPlace[levels];
        long footprint;
        if (tail == 0)
        {
            var surface = SurfaceBytes(width, height, format);
            for (var level = 0; level < levels; level++)
            {
                var (x, y) = TailOffsetTexels(level, width, height);
                list[level] = new LevelPlace(Math.Max(1, width >> level), Math.Max(1, height >> level), 0, surface,
                    width, x, y);
            }

            footprint = surface;
        }
        else
        {
            long offset = 0;
            for (var level = 0; level < Math.Min(levels, tail); level++)
            {
                var levelWidth = Math.Max(1, width >> level);
                var levelHeight = Math.Max(1, height >> level);
                var surface = SurfaceBytes(levelWidth, levelHeight, format);
                list[level] = new LevelPlace(levelWidth, levelHeight, offset, surface, levelWidth, 0, 0);
                offset += surface;
            }

            if (levels > tail)
            {
                var tailWidth = Math.Max(1, width >> tail);
                var tailHeight = Math.Max(1, height >> tail);
                var surface = SurfaceBytes(tailWidth, tailHeight, format);
                for (var level = tail; level < levels; level++)
                {
                    var (x, y) = TailOffsetTexels(level - tail, tailWidth, tailHeight);
                    list[level] = new LevelPlace(Math.Max(1, width >> level), Math.Max(1, height >> level), offset,
                        surface, tailWidth, x, y);
                }

                offset += surface;
            }

            footprint = offset;
        }

        if (footprint != payloadBytes)
        {
            refusal = string.Create(CultureInfo.InvariantCulture,
                $"Texture {part} stores {payloadBytes} bytes where its fetch constant ({format.Name}, {width} x " +
                $"{height}, a {levels}-level chain) implies {footprint}.");
            return false;
        }

        long expectedMipAddress = levels > 1 && tail > 0 ? list[1].SurfaceOffset / MipAddressUnit : 0;
        if (levels > 1 && fetch.MipAddress != expectedMipAddress)
        {
            refusal = string.Create(CultureInfo.InvariantCulture,
                $"Texture {part}'s mip address is {fetch.MipAddress} where its level-0 surface implies " +
                $"{expectedMipAddress}.");
            return false;
        }

        places = list;
        refusal = null;
        return true;
    }

    /// <summary>Copies one tiled level out of its surface into a row-major destination.</summary>
    /// <returns>Null when copied; else why not.</returns>
    private static string? Untile(ReadOnlySpan<byte> surface, Span<byte> destination, LevelPlace place,
        XenosFormat format, int part, int level)
    {
        var columns = Elements(place.Width, format.UnitEdge);
        var rows = Elements(place.Height, format.UnitEdge);
        var pitch = Align(Elements(place.SurfaceWidth, format.UnitEdge), TileElements);
        try
        {
            XenosTextureLayout.Untile(surface, destination, columns, rows, pitch, format.ElementBytes,
                columns * format.ElementBytes, place.OriginX / format.UnitEdge, place.OriginY / format.UnitEdge);
            return null;
        }
        catch (Exception failure) when (failure is InvalidDataException or ArgumentException or OverflowException)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"Texture {part}'s level {level} does not fit its surface ({failure.Message}).");
        }
    }

    /// <summary>Copies level 0 of a linear surface (rows of 256 bytes) from its origin.</summary>
    /// <returns>Null when copied; else why not.</returns>
    private static string? ReadLinear(ReadOnlySpan<byte> surface, Span<byte> destination, LevelPlace place,
        XenosFormat format, int part)
    {
        var rowBytes = Align((long)Elements(place.SurfaceWidth, format.UnitEdge) * format.ElementBytes,
            LinearRowAlignment);
        var activeBytes = Elements(place.Width, format.UnitEdge) * format.ElementBytes;
        var rows = Elements(place.Height, format.UnitEdge);
        var originX = place.OriginX / format.UnitEdge * format.ElementBytes;
        var originY = place.OriginY / format.UnitEdge;
        for (var row = 0; row < rows; row++)
        {
            var start = ((originY + row) * rowBytes) + originX;
            if (start + activeBytes > surface.Length)
            {
                return string.Create(CultureInfo.InvariantCulture,
                    $"Texture {part}'s linear row {row} runs past its {surface.Length}-byte surface.");
            }

            surface.Slice((int)start, activeBytes).CopyTo(destination.Slice(row * activeBytes, activeBytes));
        }

        return null;
    }

    /// <summary>
    ///     Undoes the stored byte order in place: endian 1 swaps each 16-bit word, endian 2 reverses each 32-bit one.
    /// </summary>
    private static void Swap(Span<byte> bytes, int endian)
    {
        if (endian == 1)
        {
            for (var i = 0; i + 1 < bytes.Length; i += 2)
            {
                (bytes[i], bytes[i + 1]) = (bytes[i + 1], bytes[i]);
            }
        }
        else if (endian == 2)
        {
            for (var i = 0; i + 3 < bytes.Length; i += 4)
            {
                bytes.Slice(i, 4).Reverse();
            }
        }
    }

    /// <summary>Writes the DDS magic and its 124-byte little-endian header.</summary>
    private static void WriteHeader(Span<byte> output, int width, int height, int levels, DdsPixelFormat pixels,
        uint pitchOrLinearSize)
    {
        "DDS "u8.CopyTo(output);
        var flags = DdsdCaps | DdsdHeight | DdsdWidth | DdsdPixelFormat |
                    (pixels.Compressed ? DdsdLinearSize : DdsdPitch) | (levels > 1 ? DdsdMipMapCount : 0);
        Write(output, 4, 124);
        Write(output, 8, flags);
        Write(output, 12, (uint)height);
        Write(output, 16, (uint)width);
        Write(output, 20, pitchOrLinearSize);
        Write(output, 28, (uint)levels);
        Write(output, 76, 32);
        Write(output, 80, pixels.Flags);
        Write(output, 84, pixels.FourCc);
        Write(output, 88, pixels.Bits);
        Write(output, 92, pixels.Red);
        Write(output, 96, pixels.Green);
        Write(output, 100, pixels.Blue);
        Write(output, 104, pixels.Alpha);
        Write(output, 108, DdscapsTexture | (levels > 1 ? DdscapsComplex | DdscapsMipMap : 0));
    }

    private static void Write(Span<byte> output, int offset, uint value) =>
        BinaryPrimitives.WriteUInt32LittleEndian(output[offset..], value);

    /// <summary>
    ///     The level's place in the tail surface, in texels: DDXConv's XG rule, whose block units are 4 texels.
    /// </summary>
    private static (int X, int Y) TailOffsetTexels(int levelInTail, int tailWidth, int tailHeight)
    {
        var (x, y) = TextureUtilities.ComputeTailLevelOffset(levelInTail, tailWidth, tailHeight);
        return (x * 4, y * 4);
    }

    /// <summary>
    ///     The first level kept in the packed tail: max(0, ceil(log2(min edge)) - 4) (XGGetMipTailBaseLevel).
    /// </summary>
    private static int TailBaseLevel(int width, int height) => Math.Max(0, CeilLog2(Math.Min(width, height)) - 4);

    /// <summary>
    ///     One surface's bytes: elements padded to 32 x 32 (a linear row to 256 bytes), rounded up to 4 KB.
    /// </summary>
    private static long SurfaceBytes(int width, int height, XenosFormat format)
    {
        var columns = Elements(width, format.UnitEdge);
        var rows = Elements(height, format.UnitEdge);
        var rowBytes = format.Tiled
            ? Align(columns, TileElements) * (long)format.ElementBytes
            : Align((long)columns * format.ElementBytes, LinearRowAlignment);
        return Align(rowBytes * Align(rows, TileElements), SurfaceAlignment);
    }

    /// <summary>One level's bytes in the DDS: its elements, densely packed.</summary>
    private static long LevelBytes(int width, int height, XenosFormat format) =>
        (long)Elements(width, format.UnitEdge) * Elements(height, format.UnitEdge) * format.ElementBytes;

    private static int Elements(int texels, int unitEdge) => Math.Max(1, (texels + unitEdge - 1) / unitEdge);

    private static int Align(int value, int alignment) => (value + alignment - 1) / alignment * alignment;

    private static long Align(long value, long alignment) => (value + alignment - 1) / alignment * alignment;

    private static int CeilLog2(int value) => value <= 1 ? 0 : 32 - BitOperations.LeadingZeroCount((uint)(value - 1));

    private static DdsPixelFormat FourCc(string fourCc) =>
        new(0x4, BinaryPrimitives.ReadUInt32LittleEndian(Encoding.ASCII.GetBytes(fourCc)), 0, 0, 0, 0, 0, true);

    /// <summary>
    ///     A DDS_PIXELFORMAT: flags, FourCC, bit count and masks; whether its levels are block-compressed.
    /// </summary>
    private readonly record struct DdsPixelFormat(
        uint Flags,
        uint FourCc,
        uint Bits,
        uint Red,
        uint Green,
        uint Blue,
        uint Alpha,
        bool Compressed);

    /// <summary>
    ///     One admitted Xenos format: its code (fetch constant word 1, bits 0 to 5), byte order (bits 6 and 7),
    ///     tiling, element edge in texels and bytes, name, and the DDS it becomes.
    /// </summary>
    private readonly record struct XenosFormat(
        int Code,
        int Endian,
        bool Tiled,
        int UnitEdge,
        int ElementBytes,
        string Name,
        DdsPixelFormat Dds);

    /// <summary>
    ///     Where one level lies: its size, its surface's offset and bytes in the payload, the width the surface was
    ///     sized for (its pitch), and the level's origin in that surface, in texels.
    /// </summary>
    private readonly record struct LevelPlace(
        int Width,
        int Height,
        long SurfaceOffset,
        long SurfaceBytes,
        int SurfaceWidth,
        int OriginX,
        int OriginY);
}

/// <summary>
///     One texture's Xenos texture fetch constant as the container stores it: six big-endian words, read as BMT's
///     DDXConv reads a DDX's (<c>DdxXdrChainRebuilder</c>): word 0 bits 0 and 1 the type and bit 31 tiling; word 1 bits
///     0 to 5 the format and 6 and 7 the byte order; word 2 the width and height less one (13 bits each); word 4 bits 6
///     to 9 the last mip level; word 5 bits 9 and 10 the dimension, bit 11 packed mips, bits 12 and up the mip address.
/// </summary>
/// <param name="Type">The fetch type (2 on every measured texture).</param>
/// <param name="Tiled">Whether the surface is tiled.</param>
/// <param name="Format">The Xenos format code.</param>
/// <param name="Endian">The byte order: 0 none, 1 8-in-16, 2 8-in-32.</param>
/// <param name="Width">The width in texels.</param>
/// <param name="Height">The height in texels.</param>
/// <param name="MaxMip">The last mip level.</param>
/// <param name="Dimension">The dimension (1 is 2D).</param>
/// <param name="PackedMips">Whether the small levels are packed into a tail.</param>
/// <param name="MipAddress">Where the mips start, in 4 KB units.</param>
internal readonly record struct OblivionXboxFetch(
    int Type,
    bool Tiled,
    int Format,
    int Endian,
    int Width,
    int Height,
    int MaxMip,
    int Dimension,
    bool PackedMips,
    long MipAddress)
{
    /// <summary>The number of stored levels.</summary>
    public int Levels => MaxMip + 1;

    /// <summary>Reads the six big-endian words.</summary>
    /// <param name="words">The 24 bytes.</param>
    /// <returns>The fields.</returns>
    public static OblivionXboxFetch Read(ReadOnlySpan<byte> words)
    {
        var d0 = BinaryPrimitives.ReadUInt32BigEndian(words);
        var d1 = BinaryPrimitives.ReadUInt32BigEndian(words[4..]);
        var d2 = BinaryPrimitives.ReadUInt32BigEndian(words[8..]);
        var d4 = BinaryPrimitives.ReadUInt32BigEndian(words[16..]);
        var d5 = BinaryPrimitives.ReadUInt32BigEndian(words[20..]);
        return new OblivionXboxFetch(
            (int)(d0 & 3),
            (d0 >> 31) != 0,
            (int)(d1 & 0x3F),
            (int)((d1 >> 6) & 3),
            (int)(d2 & 0x1FFF) + 1,
            (int)((d2 >> 13) & 0x1FFF) + 1,
            (int)((d4 >> 6) & 0xF),
            (int)((d5 >> 9) & 3),
            ((d5 >> 11) & 1) != 0,
            d5 >> 12);
    }
}

/// <summary>One stored texture of a container (<see cref="OblivionXboxTextureContainer.TryReadParts" />).</summary>
/// <param name="Index">Its place in stored order.</param>
/// <param name="Suffix">
///     A diffuse texture's name suffix (<c>""</c> for the base; an XDDO's one texture), else null.
/// </param>
/// <param name="Kind">A companion's kind byte, else null.</param>
/// <param name="Fetch">Its fetch constant.</param>
/// <param name="PayloadOffset">Where its payload starts in the container.</param>
/// <param name="PayloadBytes">Its payload's stored size.</param>
internal readonly record struct OblivionXboxTexturePart(
    int Index,
    string? Suffix,
    byte? Kind,
    OblivionXboxFetch Fetch,
    int PayloadOffset,
    int PayloadBytes);
