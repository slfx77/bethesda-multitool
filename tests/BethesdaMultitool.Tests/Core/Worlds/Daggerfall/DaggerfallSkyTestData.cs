using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Worlds.Daggerfall;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Daggerfall;

/// <summary>
///     The Daggerfall sky tests' synthetic ARENA2 and their golden states, written from literal generators; no production
///     writer produces any byte of them.
/// </summary>
/// <remarks>
///     <para>
///         The synthetic files restate the design's generator (TestOutput/daggerfall-exterior-sky-20261026/design/scripts/
///         d_goldens.py, write_synthetic; the resource's header carries it too): one xorshift32 stream per file (x ^= x
///         &lt;&lt; 13; x ^= x &gt;&gt; 17; x ^= x &lt;&lt; 5 on 32 bits; each byte the new state's low 8 bits, the house
///         convention of <c>RedguardSkyTestData.Xorshift</c>): PAL.RAW seed 1001 (768 bytes, each &amp; 0x3F), HAZE.000
///         seed 1002 (16,384), NIGHTSKY.COL seed 1003 (the COL header u32 776, u16 0xB123, u16 0, not drawn from the
///         stream, then 768), NITE02I0.IMG seed 1004 (112,128) and SKY16.DAT seed 1016 (32 x (the header + 768), then
///         524,288, then 7,208,960; 7,758,080 in all). FALL.EXE was run over exactly these files for the resource's
///         synthetic rows, and the tests pin each file's SHA-256 before using it.
///     </para>
///     <para>
///         The golden states: Resources/Daggerfall/df-sky-golden-v1.tsv (its header names the protocol, the generators and
///         their SHA-256): one tab-separated row per state, every digest emitted by FALL.EXE's own sky pass under the
///         verifier's unicorn rig, never by BMT's code.
///     </para>
/// </remarks>
internal static class DaggerfallSkyTestData
{
    /// <summary>The synthetic PAL.RAW's SHA-256.</summary>
    public const string PalRawSha256 = "2d794c92212d16ce6481cc85aa6f8768c85c5b7e4b712570cf5c80cfc5a5b264";

    /// <summary>The synthetic HAZE.000's SHA-256.</summary>
    public const string Haze000Sha256 = "33b613e78d7b2cea3e5fed716d202c660043b66edc6d72548683dbd456e7c0af";

    /// <summary>The synthetic NIGHTSKY.COL's SHA-256.</summary>
    public const string NightSkySha256 = "156ae0998842e3fbbf996b8aa45f250d024c5536d5de0197b39076b2dfbbc907";

    /// <summary>The synthetic NITE02I0.IMG's SHA-256.</summary>
    public const string NightImageSha256 = "93671f76df1781b03bd8c788b3fbcab9b5485993c56766232e21f0a559deb903";

    /// <summary>The synthetic SKY16.DAT's SHA-256.</summary>
    public const string SkySha256 = "7019e8d55fd42481dc3c0d9c5ba9a86f8b1709cecf0e0bcc48dac08abd6d4cd7";

    /// <summary>The one synthetic set: the woods' (climate 231, class 5) day-363 clear set.</summary>
    public const string SkyName = "SKY16.DAT";

    /// <summary>The one synthetic night image: the woods' (class 5) NITE02I0.IMG.</summary>
    public const string NightImageName = "NITE02I0.IMG";

    private static readonly Lazy<byte[]> SkyBytes = new(BuildSky);

    /// <summary>The synthetic PAL.RAW: 768 bytes of the seed-1001 stream, each &amp; 0x3F.</summary>
    /// <returns>The file.</returns>
    public static byte[] PalRaw()
    {
        return XorshiftBytes(1001, 768, 0x3F);
    }

    /// <summary>The synthetic HAZE.000: 16,384 bytes of the seed-1002 stream.</summary>
    /// <returns>The file.</returns>
    public static byte[] Haze000()
    {
        return XorshiftBytes(1002, 16_384, 0xFF);
    }

    /// <summary>The synthetic NIGHTSKY.COL: the COL header, then 768 bytes of the seed-1003 stream.</summary>
    /// <returns>The file.</returns>
    public static byte[] NightSky()
    {
        return [.. ColHeader(), .. XorshiftBytes(1003, 768, 0xFF)];
    }

    /// <summary>The synthetic NITE02I0.IMG: 112,128 bytes of the seed-1004 stream.</summary>
    /// <returns>The file.</returns>
    public static byte[] NightImage()
    {
        return XorshiftBytes(1004, DaggerfallSkyRules.NightImageLength, 0xFF);
    }

    /// <summary>The synthetic SKY16.DAT (see the type remarks), built once; callers must not change it.</summary>
    /// <returns>The file.</returns>
    public static byte[] Sky()
    {
        return SkyBytes.Value;
    }

    /// <summary>
    ///     Writes the four synthetic sky files (HAZE.000, NIGHTSKY.COL, NITE02I0.IMG and SKY16.DAT) into a directory.
    /// </summary>
    /// <param name="arena2">The data directory.</param>
    public static void WriteSkyFiles(string arena2)
    {
        Directory.CreateDirectory(arena2);
        File.WriteAllBytes(Path.Combine(arena2, "HAZE.000"), Haze000());
        File.WriteAllBytes(Path.Combine(arena2, "NIGHTSKY.COL"), NightSky());
        File.WriteAllBytes(Path.Combine(arena2, NightImageName), NightImage());
        File.WriteAllBytes(Path.Combine(arena2, SkyName), Sky());
    }

    /// <summary>The synthetic PAL.RAW as the install's reader parses it.</summary>
    /// <returns>The palette.</returns>
    public static Palette PalRawPalette()
    {
        return DaggerfallPalRaw.Parse(PalRaw());
    }

    /// <summary>
    ///     The renderer of a state over the synthetic files, built through the renderer's own factories (no install):
    ///     SKY16.DAT's frame at the state's time step by day, HAZE.000's byte 0 in fog, NITE02I0.IMG and NIGHTSKY.COL by night.
    /// </summary>
    /// <param name="state">A state whose day set, if any, is SKY16.DAT and whose night image is NITE02I0.IMG.</param>
    /// <returns>The renderer.</returns>
    public static DaggerfallSkyRenderer Renderer(DaggerfallSkyState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var palRaw = PalRawPalette();
        if (!state.IsDay)
        {
            return DaggerfallSkyRenderer.Night(state, NightImage(), Palette.LoadDaggerfallCol(NightSky()), palRaw);
        }

        if (state.IsFog)
        {
            return DaggerfallSkyRenderer.Fog(state, Haze000()[0], palRaw);
        }

        using var stream = new MemoryStream(Sky(), false);
        return DaggerfallSkyRenderer.Day(state, DaggerfallSkyFile.ReadFrame(stream, state.TimeStep, SkyName), palRaw);
    }

    /// <summary>The state of a golden row, as the rig ran it: every zone the row's weather, star seed 1.</summary>
    /// <param name="row">The row.</param>
    /// <returns>The state.</returns>
    public static DaggerfallSkyState State(GoldenRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return new DaggerfallSkyState(row.Clock, row.Climate, row.Weather, row.Override, row.View,
            DaggerfallRandom.InitialState);
    }

    /// <summary>The SHA-256 of palette indices as a frame holds them (row major, one byte a pixel), lower-case hex.</summary>
    /// <param name="indices">The indices.</param>
    /// <returns>64 hex digits.</returns>
    public static string IndexSha256(ReadOnlySpan<byte> indices)
    {
        return Convert.ToHexStringLower(SHA256.HashData(indices));
    }

    /// <summary>
    ///     The SHA-256 of indices through packed colors, three bytes a pixel (red, green, blue): the resource's rgb digest
    ///     when the colors are the renderer's.
    /// </summary>
    /// <param name="indices">The indices.</param>
    /// <param name="colors">256 colors packed as <c>ScreenBackgroundPixels.Pack</c> packs them.</param>
    /// <returns>64 hex digits.</returns>
    public static string RgbSha256(ReadOnlySpan<byte> indices, IReadOnlyList<uint> colors)
    {
        ArgumentNullException.ThrowIfNull(colors);
        var bytes = new byte[indices.Length * 3];
        for (var k = 0; k < indices.Length; k++)
        {
            var color = colors[indices[k]];
            bytes[3 * k] = (byte)color;
            bytes[3 * k + 1] = (byte)(color >> 8);
            bytes[3 * k + 2] = (byte)(color >> 16);
        }

        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    /// <summary>
    ///     The golden states (Resources/Daggerfall/df-sky-golden-v1.tsv): set, name, clock, climate, weather, override,
    ///     view, yaw, pitch, h and the two digests; lines starting with # are comments, the column line starts with "set".
    /// </summary>
    /// <returns>The rows in file order.</returns>
    public static IReadOnlyList<GoldenRow> GoldenRows()
    {
        var path = Path.Combine(SourceContract.RepoRoot, "tests", "BethesdaMultitool.Tests", "Resources", "Daggerfall",
            "df-sky-golden-v1.tsv");
        Assert.True(File.Exists(path), $"the golden states are missing: {path}");
        var culture = CultureInfo.InvariantCulture;
        var rows = new List<GoldenRow>();
        foreach (var line in File.ReadLines(path))
        {
            if (line.Length == 0 || line[0] == '#' || line.StartsWith("set\t", StringComparison.Ordinal))
            {
                continue;
            }

            var fields = line.Split('\t');
            Assert.Equal(12, fields.Length);
            rows.Add(new GoldenRow(
                fields[0],
                fields[1],
                uint.Parse(fields[2], culture),
                int.Parse(fields[3], culture),
                byte.Parse(fields[4], culture),
                byte.Parse(fields[5], culture),
                fields[6] switch
                {
                    "full" => DaggerfallSkyView.Full,
                    "reduced" => DaggerfallSkyView.Reduced,
                    _ => throw new InvalidDataException("Not a view: " + fields[6])
                },
                int.Parse(fields[7], culture),
                int.Parse(fields[8], culture),
                int.Parse(fields[9], culture),
                fields[10],
                fields[11]));
        }

        return rows;
    }

    /// <summary>One xorshift32 stream's bytes, each masked.</summary>
    private static byte[] XorshiftBytes(uint seed, int length, byte mask)
    {
        var x = seed;
        var bytes = new byte[length];
        for (var k = 0; k < bytes.Length; k++)
        {
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            bytes[k] = (byte)(x & mask);
        }

        return bytes;
    }

    /// <summary>A COL file's 8-byte header: u32 776, u16 0xB123, u16 0.</summary>
    private static byte[] ColHeader()
    {
        var header = new byte[8];
        BinaryPrimitives.WriteUInt32LittleEndian(header, Palette.ColFileLength);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(4), Palette.DaggerfallColMagic);
        return header;
    }

    /// <summary>SKY16.DAT from one seed-1016 stream: 32 x (the header + 768), then the haze tables and the 64 frames.</summary>
    private static byte[] BuildSky()
    {
        var file = new byte[DaggerfallSkyFile.FileLength];
        var header = ColHeader();
        var x = 1016u;
        var at = 0;
        for (var record = 0; record < DaggerfallSkyFile.PaletteCount; record++)
        {
            header.CopyTo(file, at);
            at += header.Length;
            for (var k = 0; k < Palette.RgbByteCount; k++)
            {
                file[at++] = Next(ref x);
            }
        }

        while (at < file.Length)
        {
            file[at++] = Next(ref x);
        }

        return file;
    }

    private static byte Next(ref uint x)
    {
        x ^= x << 13;
        x ^= x >> 17;
        x ^= x << 5;
        return (byte)x;
    }

    /// <summary>One golden state.</summary>
    /// <param name="Set">"retail" or "synthetic".</param>
    /// <param name="Name">The state's name.</param>
    /// <param name="Clock">The game clock in minutes.</param>
    /// <param name="Climate">The climate value.</param>
    /// <param name="Weather">The weather of every zone.</param>
    /// <param name="Override">The region override byte.</param>
    /// <param name="View">The view.</param>
    /// <param name="Yaw">The yaw word B.</param>
    /// <param name="Pitch">The look pitch (the pitch word is its low 11 bits; the camera pitch is 0).</param>
    /// <param name="Anchor">The anchor the rig probed.</param>
    /// <param name="IndexDigest">The SHA-256 of FALL.EXE's R x 320 view bytes.</param>
    /// <param name="RgbDigest">The SHA-256 of those bytes through the displayed DAC state, three bytes a pixel.</param>
    internal sealed record GoldenRow(
        string Set,
        string Name,
        uint Clock,
        int Climate,
        byte Weather,
        byte Override,
        DaggerfallSkyView View,
        int Yaw,
        int Pitch,
        int Anchor,
        string IndexDigest,
        string RgbDigest);
}
