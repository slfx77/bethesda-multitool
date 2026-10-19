using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Tests.Helpers;

namespace BethesdaMultitool.Tests.Core.Formats.Redguard;

/// <summary>
///     Synthetic inputs for the Redguard sky tests, written from literal layouts and generators; no production writer
///     produces any byte of them.
/// </summary>
/// <remarks>
///     The sky images and HAZE tables come from the verifiers' xorshift32 stream (TestOutput/redguard-sky-adaptive-re-
///     20261016-verify/scripts/wassets.py, xorshift32_tables): x ^= x &lt;&lt; 13, x ^= x &gt;&gt; 17, x ^= x &lt;&lt; 5 on
///     32 bits, each step's low byte, size x size texels first and then the 64 x 256 table.
/// </remarks>
internal static class RedguardSkyTestData
{
    /// <summary>
    ///     A SYSTEM.INI shaped like the shipped one where the sky reads it: resolution 2 in [screen], the [xngine] sky keys
    ///     (scale 256, the sky on and drifting, rotates 3 and 40), and the [3dfx] resolution=7 that must never win.
    /// </summary>
    public const string ShippedSystemIni =
        "[screen]\r\nresolution=2\r\nsmk_interlace=0\r\n[system]\r\nrtx_filename=ENGLISH.RTX\r\n" +
        "[xngine]\r\nambient_light=0\r\nscreen_scale=256\r\nsky_disable=0\r\nsky_move=1\r\nsky_xrotate=3\r\n" +
        "sky_yrotate=40\r\n[3dfx]\r\nresolution=7\r\n";

    /// <summary>The xorshift32 texels and HAZE table of one seed.</summary>
    /// <param name="seed">The seed (0 is taken as 1).</param>
    /// <param name="size">The sky's width and height.</param>
    /// <returns>size x size texels and the 64 x 256 table.</returns>
    public static (byte[] Texels, byte[] Haze) Xorshift(uint seed, int size)
    {
        var x = seed == 0 ? 1u : seed;
        var texels = new byte[size * size];
        var haze = new byte[RedguardShadeTable.FileLength];
        for (var k = 0; k < texels.Length + haze.Length; k++)
        {
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            if (k < texels.Length)
            {
                texels[k] = (byte)x;
            }
            else
            {
                haze[k - texels.Length] = (byte)x;
            }
        }

        return (texels, haze);
    }

    /// <summary>
    ///     The digest every RG.EXE index-frame pin uses: the SHA-256 of the palette indices as the frame holds them (row
    ///     major from the top row, one byte a pixel), in lower-case hex. RG.EXE's digests were emitted from its own code
    ///     under emulation (TestOutput/redguard-sky-digests-20261019, digests.json "digest": the 3D view's W x H region of
    ///     the frame buffer, the same bytes the proof frame holds).
    /// </summary>
    /// <param name="indices">The frame's palette indices.</param>
    /// <returns>64 lower-case hex digits.</returns>
    public static string IndexSha256(ReadOnlySpan<byte> indices)
    {
        return Convert.ToHexStringLower(SHA256.HashData(indices));
    }

    /// <summary>A palette whose 256 entries are all different colors: entry i = (i, 255 - i, 37 i mod 256).</summary>
    /// <returns>The stored 768 bytes.</returns>
    public static byte[] DistinctRgb()
    {
        return XnGineTestTextureBuilder.Rgb768(static i => ((byte)i, (byte)(255 - i), (byte)(i * 37)));
    }

    /// <summary>The palette of <see cref="DistinctRgb" />, as the COL reader loads it.</summary>
    /// <returns>The palette.</returns>
    public static Palette DistinctPalette()
    {
        return Palette.LoadDaggerfallCol(XnGineTestTextureBuilder.ColFile(DistinctRgb()));
    }

    /// <summary>The tables of one xorshift seed over <see cref="DistinctPalette" />, without a load remap.</summary>
    /// <param name="seed">The seed.</param>
    /// <param name="size">512 or 256.</param>
    /// <returns>The tables.</returns>
    public static RedguardSkyTables Tables(uint seed, int size)
    {
        var (texels, haze) = Xorshift(seed, size);
        return RedguardSkyTables.Create(size, texels, haze, DistinctPalette());
    }

    /// <summary>A one-frame GXA: BMHD (the banner and a count of 1), BPAL, BBMP (an 18-byte frame header) and END.</summary>
    /// <param name="width">The frame width.</param>
    /// <param name="height">The frame height.</param>
    /// <param name="pixels">width x height indices.</param>
    /// <param name="palette">The 768 palette bytes, stored as given.</param>
    /// <returns>The file.</returns>
    public static byte[] Gxa(int width, int height, byte[] pixels, byte[] palette)
    {
        var header = new byte[RedguardGxaFile.ImageHeaderLength];
        Encoding.ASCII.GetBytes(RedguardGxaFile.Banner.PadRight(RedguardGxaFile.BannerLength)).CopyTo(header, 0);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(RedguardGxaFile.BannerLength), 1);
        var frame = new byte[RedguardGxaFile.FrameHeaderLength + pixels.Length];
        BinaryPrimitives.WriteUInt16LittleEndian(frame, 1);
        BinaryPrimitives.WriteUInt16LittleEndian(frame.AsSpan(2), (ushort)width);
        BinaryPrimitives.WriteUInt16LittleEndian(frame.AsSpan(4), (ushort)height);
        pixels.CopyTo(frame, RedguardGxaFile.FrameHeaderLength);
        return [.. Chunk("BMHD", header), .. Chunk("BPAL", palette), .. Chunk("BBMP", frame), .. "END "u8];
    }

    /// <summary>A 6-bit palette: every byte of the stored palette shifted right 2, as RG.EXE loads a COL.</summary>
    /// <param name="rgb">The stored 768 bytes.</param>
    /// <returns>The 6-bit bytes.</returns>
    public static byte[] SixBit(byte[] rgb)
    {
        return [.. rgb.Select(static value => (byte)(value >> 2))];
    }

    private static byte[] Chunk(string tag, byte[] payload)
    {
        var length = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(length, (uint)payload.Length);
        return [.. Encoding.ASCII.GetBytes(tag), .. length, .. payload];
    }
}
