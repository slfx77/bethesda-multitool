using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Arena.Generation;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Worlds.Arena;
using BethesdaMultitool.Tests.Core.Formats.Arena.Generation;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Arena;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Arena;

/// <summary>
///     The Arena sky tests' synthetic files and their golden states, written from literal generators; no production writer
///     produces any byte of them.
/// </summary>
/// <remarks>
///     <para>
///         The synthetic files restate the design's generator (TestOutput/arena-exterior-sky-20261026/design/scripts/
///         a_synth.py; the resource's header names it with its SHA-256): one xorshift32 stream per file (x ^= x &lt;&lt; 13;
///         x ^= x &gt;&gt; 17; x ^= x &lt;&lt; 5 on 32 bits; each draw the new state, a byte its low 8 bits; the convention of
///         <c>DaggerfallSkyTestData</c>). PAL.COL seed 2001, DAYTIME.COL 2002 (entries 0 to 15 and 240 to 255 masked &amp;
///         0x3F: a dark night window), DREARY.COL 2003 (each the COL header u32 776, u16 0xB123, u16 0, then 768 stream
///         bytes); DITHER.IMG 2004 and DITHER2.IMG 2005 (800 bytes, each 1 + b % 8); IMG files with the 12-byte header (x 0,
///         y 0, w, h, flags 0, w x h) and w x h opaque bytes: SUN.IMG 2006 (w = 12 + b % 20, h = 10 + b % 16), STARn.IMG
///         2010 + n (1 + b % 6, 1 + b % 5), MOUNT0nn.IMG 2100 + n (64 + b % 192, 24 + b % 72: large, so the page limit
///         skips some), DESERTn.IMG 2200 + n and TEMPnn.IMG 2300 + n (16 + b % 128, 8 + b % 64), CLOUDnn.IMG 2400 + n (8 + b
///         % 128, 4 + b % 32, with sky indices), VOLCANO3.IMG 2501 (60 + b % 120, 20 + b % 50, flags 0: index 0 opaque); DFA
///         files of 36 x 28 (MOON01.DFA 2020, MOON02.DFA 2021, 36 frames) and VOLCANO2.DFA 2500 (6 frames of 40 + b % 82 by
///         30 + b % 70); WATERANI.RCI 2600 (160,000 bytes, each 1 + b % 255); NORMAL.LGT 2700 and FOG.LGT 2701 (13 rows of
///         256: row 0 the identity, rows 1 to 12 keeping 0 to 15 and a stream byte elsewhere, one draw per entry). An opaque
///         byte is a stream byte b, 0 (transparent) when b % 4 is 0; a cloud's is 1 + b % 8 when b % 16 is 1. The executable
///         data is <see cref="ArenaSyntheticExecutable.PlantSkyTables" />'s.
///     </para>
///     <para>
///         ACD.EXE v1.07 was run over exactly these files and that sine table and star seed for the resource's synthetic
///         rows, and the tests pin each file's SHA-256 before using it. The golden states:
///         Resources/Arena/arena-sky-golden-v1.tsv, one tab-separated row per state, every digest emitted by ACD.EXE's own
///         exterior pass under the binding verifier's unicorn rig, never by BMT's code.
///     </para>
/// </remarks>
internal static class ArenaSkyTestData
{
    /// <summary>The synthetic sine table's SHA-256 (its 1,280 little-endian bytes).</summary>
    public const string SineSha256 = "0189202d936422ad4789b661296ba57d8b2bc789ab2f2b11a6a453060a64788a";

    /// <summary>Rows 0 to 145 of the 320-wide view: the bytes a golden index digest covers (46,720).</summary>
    public const int GoldenBytes = 146 * ArenaSkyRules.ViewWidth;

    private static readonly Lazy<IReadOnlyDictionary<string, byte[]>> SyntheticFiles = new(BuildFiles);

    private static readonly Lazy<ArenaSkyTables> SyntheticTables = new(() =>
        ArenaSkyTables.Read(PlantedImage(ArenaGenerationBuild.AcdExeV107), ArenaGenerationBuild.AcdExeV107));

    /// <summary>The SHA-256 of every synthetic file, from the design's manifest (design/out/a_golden_manifest.json).</summary>
    public static IReadOnlyDictionary<string, string> FileSha256 { get; } = new Dictionary<string, string>
    {
        ["CLOUD01.IMG"] = "ea1db2dce6dceb434cc0d45b781b435510baac7b071848f2a8ef776e73c5ba32",
        ["CLOUD02.IMG"] = "3911a34884f6ab9f2548ffc606a08b6e1e2dca8395206e7aa6cbc34502cea72b",
        ["CLOUD03.IMG"] = "75525fbb3b98129d30846317bb6ecac7823bedea8fea7a4314d3f1bfd9db5f12",
        ["CLOUD04.IMG"] = "2567f8cf4b98926c7939fb26529968eb5005250145d13b642e7fb6ec5883012f",
        ["CLOUD05.IMG"] = "7ec77a424581bdf10a70a3628cf533a21f6269b5f439c3df8fbc93d42f0d3ac0",
        ["CLOUD06.IMG"] = "886e05a483a081c348b6c2d39d98d1834171bde567138383723d15fa0da7d5e5",
        ["CLOUD07.IMG"] = "4e69449f0f9d77dd89aff34f3a027fcab334f53ab60b02ea55c4c9f4b1a69980",
        ["CLOUD08.IMG"] = "783196b6dff5e831104b886795dc6f0de88d4bfd8e7c7f7dfae893cf2d627615",
        ["CLOUD09.IMG"] = "d476acdee761fc4b4d60d1d02ae6b40e37f7ea8caacedbb729480d59948ab449",
        ["CLOUD10.IMG"] = "01c326fedf5bc5d8debc4b44c9e9b827aff95b676d7446fa723a25760b9e8dea",
        ["CLOUD11.IMG"] = "3371acc82de0be13a64042cd56405c61ab3aaaf111ee9ea0d95ecbd3314118dc",
        ["CLOUD12.IMG"] = "e7528349405b3ceafc1126e110a7a61cb918fbafe9f63d066b6997402ae72b8b",
        ["CLOUD13.IMG"] = "c983b7bb68c712463995e32caddbc18b129e9e608fa0bf01d94d3c63a0debcb8",
        ["CLOUD14.IMG"] = "199f6634c1661160d35c650d362e3255e5d945e736839afd319b006380aaa67d",
        ["CLOUD15.IMG"] = "e6fa2728e191c727d2c781c5dc7cbf71c759a6d04cce43d5778122e33db72a0c",
        ["CLOUD16.IMG"] = "107761b48de8ac55030b63afbf35db0940743eb4f1c197f2cc98ac1f17221abd",
        ["CLOUD17.IMG"] = "29ca10c5c9ad3a4100b37078a1e7c2f45ae8272aaf5c57c1025dcf28cde69dbd",
        ["DAYTIME.COL"] = "8de42e9dd6216c2841db238d028ab20615124f8bc4ae8178f460d38c0f0e25f0",
        ["DESERT1.IMG"] = "519bdfd7eba560c7b332ff3c537023682d5241fd21db7138633f21e60fe1ebaf",
        ["DESERT2.IMG"] = "194ef12ac70ace068b877b713754abf7c3f4ff34b2cc1c3a150b61fb15564534",
        ["DESERT3.IMG"] = "a26b6303215fcd74c131fabc56f1b0a616524b2d03d961d9b62350790032772e",
        ["DESERT4.IMG"] = "a87903421f248347a2a3cbe8a276700a41d7fc842a7fdbd26ea83259c5c8400d",
        ["DITHER.IMG"] = "c7cfe9fed0df43a1b88153dbf95f6ee445d917358c3de5536f0f84710738cb3b",
        ["DITHER2.IMG"] = "60535b956e3927c76b70560d60a6696ccf8efd4215767d66df9920c8c0606c37",
        ["DREARY.COL"] = "793fb1503c79144293891c9416339032a23a3368bc4c0a411646a48ec556d6fa",
        ["FOG.LGT"] = "ebe4d7fffebc50eefd08a300bed407f3e333c9713dc307c56be85458dd087474",
        ["MOON01.DFA"] = "a8e3f3e09154da2fe7d80a33deb04aac66d03b223e9de98229dc1e0dbe6ba604",
        ["MOON02.DFA"] = "ecc46f7906c95915ba6e7f0cc8ec045d039ca378682f6a6de2036b6f11bd5b53",
        ["MOUNT001.IMG"] = "141b71efacb8793ef96710c26d51c849d61095148f0f96539aa54c890d87a0d4",
        ["MOUNT002.IMG"] = "cb962c3d97bac2a63b584f406988ad496b9e2bd5dbbefe03949b659ff7315552",
        ["MOUNT003.IMG"] = "c139f6aa121f02e9175daef4342727e5a46278648545a84098afa836ce555bf0",
        ["MOUNT004.IMG"] = "d2c0be06871f8048b727aab3ea342d8d7c9ed9ff1e31ce3012e0a9151eb84fed",
        ["MOUNT005.IMG"] = "0cb7d02c70b2eefa99b08e325684217037c6a3eac7aa7f4b887e14b66358c1bd",
        ["MOUNT006.IMG"] = "a9d3a35b4a93b546400a4222475aa6167d143b84c19cd04bae0f7c0ccbe5d57c",
        ["MOUNT007.IMG"] = "e8080dbcc5a2801808535127f0aacebc734d3429d81a05a07a1c7fd2cf27a144",
        ["MOUNT008.IMG"] = "99f860b596c2e03ed2e803173f1ee290c58178bf993e2a744c32d4ed69c98af6",
        ["MOUNT009.IMG"] = "2f2cd7c1904b7925f2fe78c907ca4e2b9974b497e2ba24cd40cb36c8b66c81fa",
        ["MOUNT010.IMG"] = "ffb94b0d7f50a2622c27e8201ee1492b157b0fe6b15f9f58cccd7a3125db7af1",
        ["MOUNT011.IMG"] = "cef454a780c0964db045fb726c531fa262d695b454f07cf32da7e6cf0b323036",
        ["NORMAL.LGT"] = "b8fd3831ddb4685ba25c0f39a8fd2f8e53f7a232d133ab6dc837c340419d0251",
        ["PAL.COL"] = "55506a0d1fac672304d619833501a7787c967025abc7cb19cf57f18a27b71915",
        ["STAR1.IMG"] = "ba3e4a2aa130d12bf779151f12f3244f8e3339573bbaba81c702a0bea9a4bc81",
        ["STAR2.IMG"] = "a6b2aea4f34726f1e70deb6cd1dc55f413516075e43ca6de00a8df65b89ae23a",
        ["STAR3.IMG"] = "4b6090da02fa2fe0b635642ff09661d327e71ad6e79df431bec75e03ea15f54d",
        ["STAR4.IMG"] = "29f5b1c70ad1a61fc114dd28dd3c1688ff1a852225754e53c27cec5439e7abfa",
        ["STAR5.IMG"] = "d0140290cf69ebe384568e0bb9db488c8e07f0ab1f511f0b37a3b631d435519a",
        ["STAR6.IMG"] = "8060020d23d5a9eb445beaff81e53a6f9140dac0b463f8d728a83617217abbc8",
        ["STAR7.IMG"] = "739de1ce3673524f7359a27f7bc30425fdcc49d8ef031dfc1f121ed1973963f3",
        ["STAR8.IMG"] = "e3f54080ac7523f709e16be3f93a0ea8172e955a4d438920a9e62776bc106571",
        ["SUN.IMG"] = "e0d7605bde337f9b8ad1e75135e63cc06e76a12cad138f470862ea0efdaf160d",
        ["TEMP01.IMG"] = "7c083410199fe7778cf4bb485336ed094ebd0db68adb30cd91906324b57dded3",
        ["TEMP02.IMG"] = "fd6e28ed6829d1788d0d81ba841df8308997e4b26cfb517c5c46f675c932005d",
        ["TEMP03.IMG"] = "eb0582a755b924f7cd638121f8f967fc5f4f5f870c55d2097549562a14b5f985",
        ["TEMP04.IMG"] = "196ed8488fe7244564d9a69a90b893b7eeb78f695f07943a688f54ff45ee1553",
        ["TEMP05.IMG"] = "544ce4100106d642071abf94bd180222fe52d6675b72b5e17d00e5a29f5d736d",
        ["TEMP06.IMG"] = "4cc752f6f878b8d7056d2f8b031e3a60337424feeef46cfc7893a68aa83590cd",
        ["TEMP07.IMG"] = "d6d2f34b58361399632f9d884a46a2e5e7f17c66256967621eeea181cd53e0c8",
        ["TEMP08.IMG"] = "aae660c693aeadf0333c8cbf9c29261daba96ba83ffbd54fba0361a6fc09fa7d",
        ["TEMP09.IMG"] = "58ec828f782d2117bde529bd4952218e33c893b39cce0620853d846537ed4e81",
        ["TEMP10.IMG"] = "0b70fc62ca646ac7dda320e630e229f698abd2173d2436ca30c3d68383d5a3b0",
        ["VOLCANO2.DFA"] = "4caaa506435035d06cb6833fb670fcf81de00ac3e99ab1a5ffee17065e4253bc",
        ["VOLCANO3.IMG"] = "59bd22fb6c6b4149ea040675024a0d5e2b89f15d5deaa51fb3545f96059a1c3e",
        ["WATERANI.RCI"] = "8c2f478eb3c1cd0a48cda52fe2dbc1608930e045a7f9c284436fad53f6cd336d"
    };

    /// <summary>The files a retail install keeps loose (the rest are in GLOBAL.BSA), as the world sky's test lays them out.</summary>
    public static IReadOnlyList<string> LooseFiles { get; } =
        ["DAYTIME.COL", "DREARY.COL", "PAL.COL", "NORMAL.LGT", "FOG.LGT", "WATERANI.RCI"];

    /// <summary>Every synthetic file by its upper-case name, built once; callers must not change the bytes.</summary>
    public static IReadOnlyDictionary<string, byte[]> Files => SyntheticFiles.Value;

    /// <summary>The synthetic sky tables: ACD.EXE v1.07's offsets in a synthetic image (<see cref="PlantedImage" />).</summary>
    public static ArenaSkyTables Tables => SyntheticTables.Value;

    /// <summary>A synthetic load image of a build with the generation tables and the sky's planted.</summary>
    /// <param name="build">The build.</param>
    /// <returns>The image.</returns>
    public static byte[] PlantedImage(ArenaGenerationBuild build)
    {
        return ArenaSyntheticExecutable.PlantSkyTables(ArenaSyntheticExecutable.CreateImage(build), build);
    }

    /// <summary>A file of the synthetic set by name, or null (the shape <see cref="ArenaSkyAssets.Read" /> takes).</summary>
    /// <param name="name">The file name, in any case.</param>
    /// <returns>The bytes, or null.</returns>
    public static byte[]? ReadFile(string name)
    {
        return Files.TryGetValue(name.ToUpperInvariant(), out var bytes) ? bytes : null;
    }

    /// <summary>The renderer of a state over the synthetic files and tables, through the production reader.</summary>
    /// <param name="state">The state.</param>
    /// <param name="readFile">The files, or the synthetic set.</param>
    /// <returns>The renderer.</returns>
    public static ArenaSkyRenderer Renderer(ArenaSkyState state, Func<string, byte[]?>? readFile = null)
    {
        if (readFile is null)
        {
            readFile = ReadFile;
        }

        return ArenaSkyRenderer.Create(state, Tables, ArenaSkyAssets.Read(state, Tables, readFile));
    }

    /// <summary>The state of a golden row, as the rig ran it.</summary>
    /// <param name="row">The row.</param>
    /// <returns>The state.</returns>
    public static ArenaSkyState State(GoldenRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return new ArenaSkyState(row.Minutes, row.Weather, row.Fog, row.SkyWord, row.Climate, row.Province, row.X, row.Y,
            row.Seed);
    }

    /// <summary>The synthetic default the renderer tests share: noon of the new game's day, latitude word 87, clear.</summary>
    /// <returns>The state (climate 1, province 0 at (40, 40), seed 0x6A09E667).</returns>
    public static ArenaSkyState NoonLatitude87()
    {
        return new ArenaSkyState(ArenaSkyRules.NewGameMinutes, 0, false, 87, 1, 0, 40, 40, 0x6A09E667);
    }

    /// <summary>The SHA-256 of rows 0 to 145 of a native frame (the golden index digest), lower-case hex.</summary>
    /// <param name="frame">A 320-wide frame of at least 146 rows.</param>
    /// <returns>64 hex digits.</returns>
    public static string IndexSha256(ReadOnlySpan<byte> frame)
    {
        return Convert.ToHexStringLower(SHA256.HashData(frame[..GoldenBytes]));
    }

    /// <summary>The SHA-256 of all of a buffer, lower-case hex.</summary>
    /// <param name="bytes">The bytes.</param>
    /// <returns>64 hex digits.</returns>
    public static string Sha256(ReadOnlySpan<byte> bytes)
    {
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    /// <summary>The SHA-256 of indices through packed colors, three bytes a pixel (red, green, blue).</summary>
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
    ///     The golden states (Resources/Arena/arena-sky-golden-v1.tsv): set, name, minute, weather, fog, heading, latitude
    ///     word, climate, province, x, y, seed, CCFE, date, light row and the two digests; lines starting with # are
    ///     comments, the column line starts with "set".
    /// </summary>
    /// <returns>The rows in file order.</returns>
    public static IReadOnlyList<GoldenRow> GoldenRows()
    {
        var path = Path.Combine(SourceContract.RepoRoot, "tests", "BethesdaMultitool.Tests", "Resources", "Arena",
            "arena-sky-golden-v1.tsv");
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
            Assert.Equal(17, fields.Length);
            rows.Add(new GoldenRow(
                fields[0],
                fields[1],
                uint.Parse(fields[2], culture),
                byte.Parse(fields[3].AsSpan(2), NumberStyles.HexNumber, culture),
                fields[4] == "1",
                int.Parse(fields[5].AsSpan(2), NumberStyles.HexNumber, culture),
                int.Parse(fields[6], culture),
                int.Parse(fields[7], culture),
                int.Parse(fields[8], culture),
                int.Parse(fields[9], culture),
                int.Parse(fields[10], culture),
                uint.Parse(fields[11], NumberStyles.HexNumber, culture),
                int.Parse(fields[12].AsSpan(2), NumberStyles.HexNumber, culture),
                int.Parse(fields[13], culture),
                fields[14] == "-" ? null : int.Parse(fields[14], culture),
                fields[15],
                fields[16]));
        }

        return rows;
    }

    /// <summary>
    ///     Writes a temporary ARENA as a retail install stores these files: <see cref="LooseFiles" /> loose and the rest in a
    ///     GLOBAL.BSA (<see cref="ArenaSceneTestData.GlobalBsa" />), with one extra archive entry when given.
    /// </summary>
    /// <param name="omit">A file to leave out entirely, or null.</param>
    /// <param name="archivedExtra">An entry added to GLOBAL.BSA (a second copy of a loose file, say), or null.</param>
    /// <returns>The install, which the caller disposes.</returns>
    public static ArenaWorldTestData.Install WriteInstall(string? omit = null, (string Name, byte[] Bytes)? archivedExtra = null)
    {
        var install = new ArenaWorldTestData.Install();
        var archived = new List<(string Name, byte[] Payload)>();
        foreach (var (name, bytes) in Files.OrderBy(static pair => pair.Key, StringComparer.Ordinal))
        {
            if (string.Equals(name, omit, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (LooseFiles.Contains(name))
            {
                install.Write(name, bytes);
            }
            else
            {
                archived.Add((name, bytes));
            }
        }

        if (archivedExtra is { } extra)
        {
            archived.Add((extra.Name, extra.Bytes));
        }

        install.Write(ArenaLevelLibrary.GlobalArchiveName, ArenaSceneTestData.GlobalBsa([.. archived]));
        return install;
    }

    private static Dictionary<string, byte[]> BuildFiles()
    {
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["PAL.COL"] = Col(2001, false),
            ["DAYTIME.COL"] = Col(2002, true),
            ["DREARY.COL"] = Col(2003, false),
            ["DITHER.IMG"] = Dither(2004),
            ["DITHER2.IMG"] = Dither(2005),
            ["SUN.IMG"] = Img(2006, 20, 12, 16, 10),
            ["MOON01.DFA"] = Dfa(2020, 36),
            ["MOON02.DFA"] = Dfa(2021, 36),
            ["VOLCANO2.DFA"] = Dfa(2500, 6, 82, 40, 70, 30),
            ["VOLCANO3.IMG"] = Img(2501, 120, 60, 50, 20),
            ["WATERANI.RCI"] = Stream(2600, 160_000, static b => (byte)(1 + b % 255)),
            ["NORMAL.LGT"] = Lgt(2700),
            ["FOG.LGT"] = Lgt(2701)
        };
        for (var n = 1; n <= ArenaSkyStars.Images; n++)
        {
            files[string.Create(CultureInfo.InvariantCulture, $"STAR{n}.IMG")] = Img((uint)(2010 + n), 6, 1, 5, 1);
        }

        for (var n = 1; n <= 11; n++)
        {
            files[string.Create(CultureInfo.InvariantCulture, $"MOUNT0{n:D2}.IMG")] = Img((uint)(2100 + n), 192, 64, 72, 24);
        }

        for (var n = 1; n <= 4; n++)
        {
            files[string.Create(CultureInfo.InvariantCulture, $"DESERT{n}.IMG")] = Img((uint)(2200 + n), 128, 16, 64, 8);
        }

        for (var n = 1; n <= 10; n++)
        {
            files[string.Create(CultureInfo.InvariantCulture, $"TEMP{n:D2}.IMG")] = Img((uint)(2300 + n), 128, 16, 64, 8);
        }

        for (var n = 1; n <= ArenaSkyRules.CloudFiles; n++)
        {
            files[string.Create(CultureInfo.InvariantCulture, $"CLOUD{n:D2}.IMG")] =
                Img((uint)(2400 + n), 128, 8, 32, 4, cloud: true);
        }

        return files;
    }

    private static byte[] Col(uint seed, bool dark)
    {
        var body = Stream(seed, Palette.RgbByteCount, static b => b);
        if (dark)
        {
            foreach (var entry in Enumerable.Range(0, 16).Concat(Enumerable.Range(240, 16)))
            {
                for (var channel = 0; channel < 3; channel++)
                {
                    body[3 * entry + channel] &= 0x3F;
                }
            }
        }

        var file = new byte[Palette.ColFileLength];
        BinaryPrimitives.WriteUInt32LittleEndian(file, Palette.ColFileLength);
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(4), Palette.DaggerfallColMagic);
        body.CopyTo(file, 8);
        return file;
    }

    private static byte[] Dither(uint seed)
    {
        return Stream(seed, ArenaSkyRules.DitherWidth * ArenaSkyRules.DitherRows, static b => (byte)(1 + b % 8));
    }

    /// <summary>An IMG: the header (x 0, y 0, w, h, flags 0, w x h) and w x h opaque bytes of one stream.</summary>
    private static byte[] Img(uint seed, int widthModulus, int widthBase, int heightModulus, int heightBase,
        bool cloud = false)
    {
        var stream = new Xorshift(seed);
        var width = widthBase + stream.Byte() % widthModulus;
        var height = heightBase + stream.Byte() % heightModulus;
        var file = new byte[12 + width * height];
        WriteHeader(file, 0, 0, width, height, 0, width * height);
        for (var k = 0; k < width * height; k++)
        {
            file[12 + k] = Opaque(stream, cloud);
        }

        return file;
    }

    /// <summary>
    ///     A DFA: the header (count, 0, 0, w, h, the first frame's compressed length), the RLE first frame, then per later
    ///     frame a u16 size and a u16 run count and the runs (u16 offset, u16 length, the bytes), each against the first
    ///     frame (a_synth.py, dfa).
    /// </summary>
    private static byte[] Dfa(uint seed, int frames, int widthModulus = 0, int widthBase = 36, int heightModulus = 0,
        int heightBase = 28)
    {
        var stream = new Xorshift(seed);
        var width = widthBase + (widthModulus != 0 ? stream.Byte() % widthModulus : 0);
        var height = heightBase + (heightModulus != 0 ? stream.Byte() % heightModulus : 0);
        var pixels = width * height;
        var first = new List<byte>(pixels + 9);
        while (first.Count < pixels)
        {
            var value = Opaque(stream, false);
            var run = 1 + stream.Byte() % 9;
            for (var k = 0; k < run; k++)
            {
                first.Add(value);
            }
        }

        var firstFrame = first.Take(pixels).ToArray();
        var body = RleEncode(firstFrame, stream);
        var chunks = new List<byte>();
        for (var frame = 1; frame < frames; frame++)
        {
            var payload = new List<byte>();
            var count = stream.Byte() % 6;
            var runs = new List<(int Offset, byte[] Bytes)>();
            for (var k = 0; k < count; k++)
            {
                var offset = (int)((stream.Next() >> 8) % (uint)pixels);
                var length = Math.Min(1 + stream.Byte() % 40, pixels - offset);
                var bytes = new byte[length];
                for (var b = 0; b < length; b++)
                {
                    bytes[b] = Opaque(stream, false);
                }

                runs.Add((offset, bytes));
            }

            AddWord(payload, runs.Count);
            foreach (var (offset, bytes) in runs)
            {
                AddWord(payload, offset);
                AddWord(payload, bytes.Length);
                payload.AddRange(bytes);
            }

            AddWord(chunks, payload.Count);
            chunks.AddRange(payload);
        }

        var file = new byte[12 + body.Length + chunks.Count];
        WriteHeader(file, frames, 0, 0, width, height, body.Length);
        body.CopyTo(file, 12);
        chunks.CopyTo(file, 12 + body.Length);
        return file;
    }

    /// <summary>
    ///     The DFA first-frame RLE the decoders read: b &lt; 0x80 gives b + 1 literal bytes, else (b &amp; 0x7F) + 1 copies
    ///     of the next byte; runs of 3 or more equal bytes become repeats, and literal runs are cut at a stream-chosen length
    ///     1 to 128 so both forms occur (a_synth.py, rle_encode).
    /// </summary>
    private static byte[] RleEncode(byte[] frame, Xorshift stream)
    {
        var output = new List<byte>();
        var i = 0;
        var n = frame.Length;
        while (i < n)
        {
            var j = i;
            while (j < n && j - i < 128 && frame[j] == frame[i])
            {
                j++;
            }

            if (j - i >= 3)
            {
                output.Add((byte)(0x80 | (j - i - 1)));
                output.Add(frame[i]);
                i = j;
                continue;
            }

            var cut = 1 + stream.Byte() % 128;
            var k = i;
            while (k < n && k - i < cut)
            {
                if (k + 2 < n && frame[k] == frame[k + 1] && frame[k + 1] == frame[k + 2])
                {
                    break;
                }

                k++;
            }

            if (k == i)
            {
                k = i + 1;
            }

            output.Add((byte)(k - i - 1));
            for (var m = i; m < k; m++)
            {
                output.Add(frame[m]);
            }

            i = k;
        }

        return [.. output];
    }

    /// <summary>A .LGT: row 0 the identity, rows 1 to 12 keeping 0 to 15 and a stream byte elsewhere (one draw per entry).</summary>
    private static byte[] Lgt(uint seed)
    {
        var stream = new Xorshift(seed);
        var table = new byte[ArenaLightTable.FileLength];
        for (var entry = 0; entry < 256; entry++)
        {
            table[entry] = (byte)entry;
        }

        for (var row = 1; row < ArenaLightTable.LevelCount; row++)
        {
            for (var entry = 0; entry < 256; entry++)
            {
                var value = stream.Byte();
                table[row * 256 + entry] = entry < 16 ? (byte)entry : value;
            }
        }

        return table;
    }

    /// <summary>An image's opaque byte: a stream byte, 0 when it is a multiple of 4; a cloud's 1 + b % 8 when b % 16 is 1.</summary>
    private static byte Opaque(Xorshift stream, bool cloud)
    {
        var b = stream.Byte();
        if (cloud && b % 16 == 1)
        {
            return (byte)(1 + b % 8);
        }

        return b % 4 == 0 ? (byte)0 : b;
    }

    private static byte[] Stream(uint seed, int length, Func<byte, byte> map)
    {
        var stream = new Xorshift(seed);
        var bytes = new byte[length];
        for (var k = 0; k < bytes.Length; k++)
        {
            bytes[k] = map(stream.Byte());
        }

        return bytes;
    }

    private static void WriteHeader(byte[] file, int a, int b, int c, int d, int e, int f)
    {
        int[] words = [a, b, c, d, e, f];
        for (var k = 0; k < words.Length; k++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(2 * k), (ushort)words[k]);
        }
    }

    private static void AddWord(List<byte> bytes, int value)
    {
        bytes.Add((byte)value);
        bytes.Add((byte)(value >> 8));
    }

    /// <summary>One golden state.</summary>
    /// <param name="Set">"retail" or "synthetic".</param>
    /// <param name="Name">The state's name.</param>
    /// <param name="Minutes">The game clock in minutes.</param>
    /// <param name="Weather">The weather byte BB09.</param>
    /// <param name="Fog">The fog flag F81.</param>
    /// <param name="Heading">The heading C3DA.</param>
    /// <param name="SkyWord">The latitude word CB66.</param>
    /// <param name="Climate">The climate.</param>
    /// <param name="Province">The province.</param>
    /// <param name="X">The province-local x.</param>
    /// <param name="Y">The province-local y.</param>
    /// <param name="Seed">The record's +0x34 dword.</param>
    /// <param name="Ccfe">CCFE, as the rig computed it.</param>
    /// <param name="Date">The date byte, as the rig computed it.</param>
    /// <param name="LightRow">The light row the rig remapped through, or null by full day.</param>
    /// <param name="IndexDigest">The SHA-256 of ACD.EXE's rows 0 to 145 (46,720 bytes).</param>
    /// <param name="RgbDigest">The SHA-256 of those bytes through the design's colors, three bytes a pixel.</param>
    internal sealed record GoldenRow(
        string Set,
        string Name,
        uint Minutes,
        byte Weather,
        bool Fog,
        int Heading,
        int SkyWord,
        int Climate,
        int Province,
        int X,
        int Y,
        uint Seed,
        int Ccfe,
        int Date,
        int? LightRow,
        string IndexDigest,
        string RgbDigest);

    /// <summary>One xorshift32 stream: each draw the new state.</summary>
    private sealed class Xorshift(uint seed)
    {
        private uint _state = seed;

        public uint Next()
        {
            _state ^= _state << 13;
            _state ^= _state >> 17;
            _state ^= _state << 5;
            return _state;
        }

        public byte Byte()
        {
            return (byte)Next();
        }
    }
}
