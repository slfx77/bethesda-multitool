using System.Buffers.Binary;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Bsa.Ba2;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Media.Sprite;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Caching;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) that the pictures the 2026-10-21 thumbnail investigation found refused, unread
///     or misrouted now decode, on the corpus builds the investigation counted
///     (<c>TestOutput/owner-notes-20261021/thumbnails/REPORT.md</c>, section 4, P1), and that each test fails when one
///     picture of its population does not. The counts pinned here were measured without BMT, from the bytes, by the
///     receipts in <c>TestOutput/thumbnails-wave1-20261021/receipts/</c>: the archive walks (archives in
///     ordinal-ignore-case name order, an entry counted once, first wins) by <c>bucket_b_expectations.py</c>, Skyrim SE's
///     terrain formats by <c>sse_terrain_masks.py</c>, the Xbox 360 DDX headers by <c>ddx_header_census.py</c>, the
///     XnGine numbered entries by <c>xngine_nameless.py</c>, the still images by <c>still_images.py</c>, and the Fallout
///     direction files and plates by the investigation's census (<c>census.json</c>).
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class ThumbnailCoverageRetailTests
{
    private const string SkyrimSeData =
        @"Builds\The Elder Scrolls V - Skyrim Special Edition (2026-8-31, Steam - Final)\Data";

    private const string OblivionData = @"Builds\The Elder Scrolls IV - Oblivion (2022-6-18, Steam - Final)\Data";
    private const string NewVegasX360Data = BuildDataFixtures.NewVegasX360FinalData;
    private const string Fallout3X360Data = @"Builds\Fallout 3 (2008-8-22, X360 - Final)\Data";
    private const string Fallout3PcData = @"Builds\Fallout 3 (2026-2-15, Steam - Final)\Data";
    private const string MorrowindXboxBsa =
        @"Builds\The Elder Scrolls III - Morrowind (2002-5-18, Xbox - Final)\Data Files\Morrowind.bsa";

    private const string MorrowindSplash =
        @"Builds\The Elder Scrolls III - Morrowind (2026-6-15, Steam - Final)\Data Files\Splash";

    private const string DaggerfallRoot = @"Builds\The Elder Scrolls II - Daggerfall (2026-8-31, Steam - Final)\DF\DAGGER";
    private const string BattlespireRoot = @"Builds\An Elder Scrolls Legend - Battlespire (2026-8-31, Steam - Final)";
    private const string ArenaCdRoot = @"Builds\The Elder Scrolls - Arena (1994-10-18, PC - Final)";
    private const string Fallout1Root = @"Builds\Fallout (2023-6-13, Steam - Final)";
    private const string Fallout2Root = @"Builds\Fallout 2 (2022-7-1, Steam - Final)";
    private const string TacticsGui =
        @"Builds\Fallout Tactics - Brotherhood of Steel (2023-6-13, Steam - Final)\core\gui_0.bos";

    /// <summary>Arena's two chasm-surface RCIs, each five raw 320 x 100 frames.</summary>
    private static readonly string[] ArenaChasmSurfaces = ["WATERANI.RCI", "LAVAANI.RCI"];

    /// <summary>
    ///     Skyrim SE's terrain LOD textures (Textures5/6/7.bsa): the 9,326 stored X8R8G8B8 (masks FF0000/FF00/FF, alpha
    ///     mask 0, padding byte 0) decode, every pixel opaque; the 40 other terrain diffuse maps are counted, not
    ///     decoded. Near miss: the refusal these took until now, and reading the padding byte as alpha (all transparent).
    /// </summary>
    [Fact]
    public void SkyrimSeTerrainLodTextures_DecodeOpaque()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var data = RealAssetPaths.SampleDirectory(SkyrimSeData);
        Assert.SkipWhen(data is null, RealAssetPaths.SkipMessage("The Skyrim Special Edition 2026-8-31 build"));

        var stored = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var others = 0;
        var failures = new List<string>();
        foreach (var archive in new[] { "Skyrim - Textures5.bsa", "Skyrim - Textures6.bsa", "Skyrim - Textures7.bsa" })
        {
            using var handle = ArchiveReader.Open(Path.Combine(data, archive));
            foreach (var entry in handle.ListFiles())
            {
                var path = Normalize(entry.FullPath);
                if (!path.StartsWith(@"textures\terrain\", StringComparison.Ordinal) ||
                    !path.EndsWith(".dds", StringComparison.Ordinal) || path.EndsWith("_n.dds", StringComparison.Ordinal))
                {
                    continue;
                }

                var bytes = handle.Extract(entry);
                if (!IsX8R8G8B8(bytes))
                {
                    others++;
                    continue;
                }

                stored[archive] = stored.GetValueOrDefault(archive) + 1;
                if (DdsTextureDecoder.Decode(bytes) is not { } texture || !IsOpaque(texture.Pixels))
                {
                    failures.Add(archive + ":" + path);
                }
            }
        }

        Assert.Empty(failures);
        Assert.Equal((1_950, 4_461, 2_915),
            (stored.GetValueOrDefault("Skyrim - Textures5.bsa"), stored.GetValueOrDefault("Skyrim - Textures6.bsa"),
                stored.GetValueOrDefault("Skyrim - Textures7.bsa")));
        Assert.Equal(40, others);
    }

    /// <summary>
    ///     Skyrim's noisevolume.dds (an L8 128 x 128 x 128 volume, eight declared levels) decodes as its first slice, one
    ///     level; skyhavenremanswall02.dds (8192 x 2048) still refuses, as the edge limit stands until mip selection.
    /// </summary>
    [Fact]
    public void SkyrimSeVolumeDecodesItsFirstSlice_AndTheOversizedTextureStillRefuses()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var data = RealAssetPaths.SampleDirectory(SkyrimSeData);
        Assert.SkipWhen(data is null, RealAssetPaths.SkipMessage("The Skyrim Special Edition 2026-8-31 build"));

        var volume = DdsTextureDecoder.Decode(
            Read(Path.Combine(data, "Skyrim - Textures5.bsa"), @"textures\effects\noisevolume.dds"));
        var oversized = DdsTextureDecoder.Decode(Read(Path.Combine(data, "Skyrim - Textures1.bsa"),
            @"textures\architecture\skyhaventemple\skyhavenremanswall02.dds"));

        Assert.NotNull(volume);
        Assert.Equal((128, 128, 1), (volume.Width, volume.Height, volume.MipCount));
        Assert.Null(oversized);
    }

    /// <summary>
    ///     Oblivion (2022 Steam build), every BSA: the 478 L8 glow maps, the 48 A4R4G4B4 menu textures and the R5G6B5
    ///     healthbar3dbw.dds decode (527, all refused until now).
    /// </summary>
    [Fact]
    public void OblivionLuminanceAndSixteenBitTextures_Decode()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var data = RealAssetPaths.SampleDirectory(OblivionData);
        Assert.SkipWhen(data is null, RealAssetPaths.SkipMessage("The Oblivion 2022-6-18 build"));

        var classes = new Dictionary<string, int>(StringComparer.Ordinal);
        var failures = new List<string>();
        foreach (var (archive, path, bytes) in FirstWinsDdsEntries(data, ".bsa"))
        {
            if (Classify(bytes) is not { } kind)
            {
                continue;
            }

            classes[kind] = classes.GetValueOrDefault(kind) + 1;
            if (DdsTextureDecoder.Decode(bytes) is null)
            {
                failures.Add(archive + ":" + path);
            }
        }

        Assert.Empty(failures);
        Assert.Equal((478, 48, 1),
            (classes.GetValueOrDefault("L8"), classes.GetValueOrDefault("RGB16 0F00/00F0/000F/F000"),
                classes.GetValueOrDefault("RGB16 F800/07E0/001F/0000")));
    }

    /// <summary>
    ///     The eight A4R4G4B4 <c>textures\fonts\*_lod_a.dds</c> of each Fallout 3 and New Vegas build, PC and Xbox 360,
    ///     decode (32, all refused until now).
    /// </summary>
    [Theory]
    [InlineData(@"Builds\Fallout 3 (2026-2-15, Steam - Final)\Data\Fallout - Textures.bsa")]
    [InlineData(@"Builds\Fallout - New Vegas (2022-5-24, Steam - Final)\Data\Fallout - Textures2.bsa")]
    [InlineData(Fallout3X360Data + @"\Fallout - Textures.bsa")]
    [InlineData(NewVegasX360Data + @"\Fallout - Textures.bsa")]
    public void FalloutFontLodTextures_Decode(string archive)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = RealAssetPaths.SampleFile(archive);
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage(archive));

        using var handle = ArchiveReader.Open(path);
        var fonts = handle.ListFiles()
            .Where(entry => Normalize(entry.FullPath) is var name &&
                            name.StartsWith(@"textures\fonts\", StringComparison.Ordinal) &&
                            name.EndsWith("_lod_a.dds", StringComparison.Ordinal))
            .Select(handle.Extract)
            .ToArray();

        Assert.Equal(8, fonts.Length);
        Assert.All(fonts, font => Assert.Equal("RGB16 0F00/00F0/000F/F000", Classify(font)));
        Assert.All(fonts, font => Assert.NotNull(DdsTextureDecoder.Decode(font)));
    }

    /// <summary>
    ///     Starfield and Fallout 4 (live installs, outside the corpus by the 2026-09-07 exclusion), every BA2: every DX10
    ///     entry in DXGI 10, 11, 31 and 61 decodes as the BA2 reader writes its header, and each format measured present on
    ///     2026-10-21 (Starfield 13 + 2 + 63 + 321, Fallout 4's 2 R8) is still present. A Steam install changes under the
    ///     test, so the counts are written to the test output, not pinned: a content patch must not read as a decoder
    ///     regression. Control: Starfield's debugmips.dds, 8192 x 8192, still refuses.
    /// </summary>
    [Theory]
    [InlineData("Starfield", 13, 2, 63, 321)]
    [InlineData("Fallout 4", 0, 0, 0, 2)]
    public void Ba2Dx10Forms_Decode(string game, int rgba16Float, int rgba16Unorm, int rgba8Snorm, int r8)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var data = RealAssetPaths.SteamGameDirectory(game, "Data");
        Assert.SkipWhen(data is null, RealAssetPaths.SkipMessage(game));

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var formats = new Dictionary<int, int>();
        var failures = new List<string>();
        byte[]? debugMips = null;
        foreach (var archive in FilesWithExtension(data, ".ba2", SearchOption.TopDirectoryOnly))
        {
            using var extractor = new Ba2Extractor(archive);
            foreach (var file in extractor.Archive.Files)
            {
                var path = Normalize(file.FullPath);
                if (!seen.Add(path) || file.Texture is not { } texture ||
                    !path.EndsWith(".dds", StringComparison.Ordinal))
                {
                    continue;
                }

                if (path == @"textures\debug\debugmips.dds")
                {
                    debugMips = extractor.ExtractFile(file);
                }

                if (texture.Width > 4096 || texture.Height > 4096 || texture.Format is not (10 or 11 or 31 or 61))
                {
                    continue;
                }

                formats[texture.Format] = formats.GetValueOrDefault(texture.Format) + 1;
                if (DdsTextureDecoder.Decode(extractor.ExtractFile(file)) is null)
                {
                    failures.Add(Path.GetFileName(archive) + ":" + path);
                }
            }
        }

        var counts = (formats.GetValueOrDefault(10), formats.GetValueOrDefault(11), formats.GetValueOrDefault(31),
            formats.GetValueOrDefault(61));
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"{game}: DXGI 10/11/31/61 = {counts} (measured 2026-10-21: {(rgba16Float, rgba16Unorm, rgba8Snorm, r8)})");
        Assert.Empty(failures);
        Assert.True(rgba16Float == 0 || counts.Item1 > 0, $"{game}: no DXGI 10 entry left");
        Assert.True(rgba16Unorm == 0 || counts.Item2 > 0, $"{game}: no DXGI 11 entry left");
        Assert.True(rgba8Snorm == 0 || counts.Item3 > 0, $"{game}: no DXGI 31 entry left");
        Assert.True(r8 == 0 || counts.Item4 > 0, $"{game}: no DXGI 61 entry left");
        if (game == "Starfield")
        {
            Assert.NotNull(debugMips);
            Assert.Null(DdsTextureDecoder.Decode(debugMips));
        }
    }

    /// <summary>
    ///     Every DDX of the two Fallout Xbox 360 finals' <c>Fallout - Textures.bsa</c> takes the texture route (New Vegas
    ///     21,750 3XDO + 866 3XDR, Fallout 3 12,089 + 1,801): the strips whose format byte DDXConv does not map (0x43,
    ///     0x86: 10 and 6) are declined with the reason, and every other DDX decodes. The 0x86 strips' outside oracle is
    ///     their PC twin: the PC build ships each as uncompressed A8R8G8B8 at the same size (Xenos k_8_8_8_8), so a picture
    ///     drawn from DDXConv's DXT1 reading of those bytes would be wrong. New Vegas's 3XDR are not labeled: every one
    ///     passes the gate (<c>NifDdxThreeXdrChainRetailTests</c>). The labeled (base level approximate, never stored)
    ///     counts by magic are written to the test output, Fallout 3's unpinned. Near misses: the DDS decoder alone, which
    ///     decodes none of them, and the labeled DXT1 picture of the strips the wave first drew.
    /// </summary>
    [Theory]
    [InlineData(NewVegasX360Data, 21_750, 866, 10, true, BuildDataFixtures.NewVegasPcData,
        "Fallout - Textures.bsa|Fallout - Textures2.bsa")]
    [InlineData(Fallout3X360Data, 12_089, 1_801, 6, false, Fallout3PcData, "Fallout - Textures.bsa")]
    public void XboxDdxTextures_DecodeAndTheUnmappedStripsAreDeclined(string build, int threeXdo, int threeXdr,
        int strips, bool threeXdrPassesTheGate, string pcData, string pcArchives)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = RealAssetPaths.SampleFile(build + @"\Fallout - Textures.bsa");
        var pc = RealAssetPaths.SampleDirectory(pcData);
        Assert.SkipWhen(path is null || pc is null, RealAssetPaths.SkipMessage(build + " and " + pcData));

        var magics = new Dictionary<string, int>(StringComparer.Ordinal);
        var labeled = new Dictionary<string, int>(StringComparer.Ordinal);
        var failures = new List<string>();
        var undeclinedStrips = new List<string>();
        var labeledThreeXdr = new List<string>();
        var argbStrips = new List<(string Path, int Width, int Height)>();
        var stripCount = 0;
        using (var handle = ArchiveReader.Open(path))
        {
            foreach (var entry in handle.ListFiles())
            {
                var name = Normalize(entry.FullPath);
                if (!name.EndsWith(".ddx", StringComparison.Ordinal))
                {
                    continue;
                }

                var ddx = handle.Extract(entry);
                var magic = System.Text.Encoding.ASCII.GetString(ddx, 0, 4);
                magics[magic] = magics.GetValueOrDefault(magic) + 1;
                var decode = AssetTextureDecoding.Decode(ddx, TestContext.Current.CancellationToken);
                var format = ddx[0x2B] != 0 ? ddx[0x2B] : ddx[0x24];
                if (format is 0x43 or 0x86)
                {
                    stripCount++;
                    if (!decode.Declined || decode.Texture is not null)
                    {
                        undeclinedStrips.Add(name);
                    }

                    if (format == 0x86)
                    {
                        var size = BinaryPrimitives.ReadUInt32BigEndian(ddx.AsSpan(0x2C));
                        argbStrips.Add((name, (int)(size & 0x1FFF) + 1, (int)((size >> 13) & 0x1FFF) + 1));
                    }

                    continue;
                }

                if (decode.Texture is null)
                {
                    failures.Add(name);
                    continue;
                }

                if (decode.ApproximationReason is not null)
                {
                    labeled[magic] = labeled.GetValueOrDefault(magic) + 1;
                    if (magic == "3XDR")
                    {
                        labeledThreeXdr.Add(name + ": " + decode.ApproximationReason);
                    }
                }
            }
        }

        TestContext.Current.TestOutputHelper?.WriteLine(
            $"{build}: labeled approximate (never stored) 3XDO {labeled.GetValueOrDefault("3XDO")}, " +
            $"3XDR {labeled.GetValueOrDefault("3XDR")}");
        var twins = PcTwins(pc, pcArchives.Split('|'), argbStrips.Select(strip => strip.Path));
        Assert.Empty(failures);
        Assert.Equal((threeXdo, threeXdr), (magics.GetValueOrDefault("3XDO"), magics.GetValueOrDefault("3XDR")));
        Assert.Equal(strips, stripCount);
        Assert.Empty(undeclinedStrips);
        Assert.Equal(5, argbStrips.Count);
        Assert.All(argbStrips, strip =>
        {
            Assert.True(twins.TryGetValue(strip.Path[..^4] + ".dds", out var twin), strip.Path);
            Assert.Equal((0x41u, 32u), (Mask(twin, 80), Mask(twin, 88)));
            Assert.Equal((0xFF0000u, 0xFF00u, 0xFFu, 0xFF000000u),
                (Mask(twin, 92), Mask(twin, 96), Mask(twin, 100), Mask(twin, 104)));
            Assert.Equal((strip.Width, strip.Height), ((int)Mask(twin, 16), (int)Mask(twin, 12)));
        });
        if (threeXdrPassesTheGate)
        {
            Assert.Empty(labeledThreeXdr);
        }
    }

    /// <summary>
    ///     The Xbox 360 DDX route draws the picture the PC build ships. For a deterministic sample of the New Vegas Xbox 360
    ///     final's DXT1, DXT3 and DXT5 3XDO (every 41st DDX entry, normal maps left out) whose PC twin in the 2022 Steam
    ///     build is a DXT1, DXT3 or DXT5 DDS of the same size, the decoded base level is nearer the PC base level (the mean
    ///     absolute difference of red, green and blue) than its own horizontal mirror, vertical flip, red-blue swap and,
    ///     when square, transposition are. The comparison is relative, so it holds through the two builds' independent
    ///     compressions; a near miss counts on a sample only when it moves the decode itself by more than 2 levels, and the
    ///     decode must win on at least 90% of at least 40 counted samples. Near miss: a mirrored, flipped, transposed or
    ///     channel-swapped relayout, which loses nearly every sample. The mean differences are written to the test output;
    ///     an absolute bound is not pinned, as none was measured.
    /// </summary>
    [Fact]
    public void XboxDdxPictures_MatchTheirPcTwins()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var xbox = RealAssetPaths.SampleFile(NewVegasX360Data + @"\Fallout - Textures.bsa");
        var pc = RealAssetPaths.SampleDirectory(BuildDataFixtures.NewVegasPcData);
        Assert.SkipWhen(xbox is null || pc is null,
            RealAssetPaths.SkipMessage("The New Vegas Xbox 360 final and 2022-5-24 Steam builds"));

        var samples = new List<(string Path, byte[] Ddx)>();
        using (var handle = ArchiveReader.Open(xbox))
        {
            var entries = handle.ListFiles()
                .Where(entry => Normalize(entry.FullPath).EndsWith(".ddx", StringComparison.Ordinal))
                .ToArray();
            for (var index = 0; index < entries.Length; index += 41)
            {
                var name = Normalize(entries[index].FullPath);
                if (!name.EndsWith("_n.ddx", StringComparison.Ordinal))
                {
                    samples.Add((name, handle.Extract(entries[index])));
                }
            }
        }

        var twins = PcTwins(pc, ["Fallout - Textures.bsa", "Fallout - Textures2.bsa"],
            samples.Select(sample => sample.Path));
        var counted = 0;
        var wins = 0;
        var differences = new List<double>();
        foreach (var (path, ddx) in samples)
        {
            var format = ddx[0x2B] != 0 ? ddx[0x2B] : ddx[0x24];
            if (!ddx.AsSpan(0, 4).SequenceEqual("3XDO"u8) || format is not (0x52 or 0x53 or 0x54) ||
                !twins.TryGetValue(path[..^4] + ".dds", out var twin) || twin.Length < 128 ||
                Mask(twin, 84) is not (0x31545844 or 0x33545844 or 0x35545844))
            {
                continue;
            }

            var xboxTexture = AssetTextureDecoding.Decode(ddx, TestContext.Current.CancellationToken).Texture;
            var pcTexture = DdsTextureDecoder.Decode(twin);
            if (xboxTexture is null || pcTexture is null || xboxTexture.Width != pcTexture.Width ||
                xboxTexture.Height != pcTexture.Height)
            {
                continue;
            }

            var (width, height) = (xboxTexture.Width, xboxTexture.Height);
            var decoded = xboxTexture.Pixels;
            var reference = pcTexture.Pixels;
            // Each map takes a destination x, y and channel and returns the decoded byte it reads.
            var correct = MeanRgbDifference(decoded, reference, width, height, (x, y, channel) =>
                (y * width + x) * 4 + channel);
            var nearMisses = new List<Func<int, int, int, int>>
            {
                (x, y, channel) => (y * width + (width - 1 - x)) * 4 + channel,
                (x, y, channel) => ((height - 1 - y) * width + x) * 4 + channel,
                (x, y, channel) => (y * width + x) * 4 + (channel == 1 ? 1 : 2 - channel)
            };
            if (width == height)
            {
                nearMisses.Add((x, y, channel) => (x * width + y) * 4 + channel);
            }

            var discriminating = nearMisses
                .Where(nearMiss => MeanRgbDifference(decoded, decoded, width, height, nearMiss) > 2)
                .ToArray();
            if (discriminating.Length == 0)
            {
                continue;
            }

            counted++;
            differences.Add(correct);
            if (discriminating.All(nearMiss =>
                    correct < MeanRgbDifference(decoded, reference, width, height, nearMiss)))
            {
                wins++;
            }
        }

        differences.Sort();
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"{samples.Count} sampled, {counted} counted, {wins} won; mean absolute difference to the PC twin: " +
            (differences.Count == 0
                ? "none"
                : string.Create(System.Globalization.CultureInfo.InvariantCulture,
                    $"median {differences[differences.Count / 2]:F2}, largest {differences[^1]:F2}")));
        Assert.True(counted >= 40, $"only {counted} samples could discriminate");
        Assert.True(wins * 10 >= counted * 9, $"the decode beat its near misses on {wins} of {counted} samples");
    }

    /// <summary>
    ///     Morrowind's Xbox BSA stores only each path's TES3 hash, and its entries list under the names the build
    ///     around it gives them, else as <c>unknown_</c>, the hash and the extension the payload implies
    ///     (Tes3ArchiveNamer, BsaFileRecord.PayloadExtension). So every one of the 2002 archive's 10,954 leaves has an
    ///     extension and is classified by it, with no head read: 5,161 textures (<c>.dds</c>), 5,696 models
    ///     (<c>.nif</c>) and the 97 NetImmerse KeyFrame files (<c>.kf</c>) unclassified (Raw), the kinds the content
    ///     sniff gave them before. Opened as Explore opens it (with the sniff) and as the CLI does (without), the trees
    ///     agree leaf for leaf; every texture decodes on the pane's route, and the first 50 on the gallery's persistent
    ///     route. The counts are the package mirror's (console-morrowind-xbox-names-20261022,
    ///     receipts/out/listing_kinds.txt). Near misses: the hash-only listing, whose 10,954 leaves had no extension
    ///     and were all Raw unless sniffed; a <c>.kf</c> listed as a <c>.nif</c>, which counts 97 more models.
    /// </summary>
    [Fact]
    public void MorrowindXboxEntries_ListWithAnExtensionAndAreClassifiedByIt()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var bsa = RealAssetPaths.SampleFile(MorrowindXboxBsa);
        Assert.SkipWhen(bsa is null, RealAssetPaths.SkipMessage("The Morrowind 2002-5-18 Xbox build"));

        using var session = AssetBrowseSession.OpenArchive(bsa, sniffContent: true, TestContext.Current.CancellationToken);
        using var unsniffed = AssetBrowseSession.OpenArchive(bsa,
            cancellationToken: TestContext.Current.CancellationToken);
        var leaves = Leaves(session.Root).ToArray();
        var textures = leaves.Where(node => node.Kind == AssetNodeKind.Texture).ToArray();
        var models = leaves.Where(node => node.Kind == AssetNodeKind.Model).ToArray();
        var unclassified = leaves.Where(node => node.Kind == AssetNodeKind.Raw).ToArray();
        var undecoded = textures.Where(node => AssetImageDecoding.TryDecodeFrames(session, node) is not { Count: 1 })
            .Select(node => node.VirtualPath)
            .ToArray();
        var cache = Directory.CreateTempSubdirectory("bmt-mwxbox-tiles-").FullName;
        try
        {
            var producer = new DdsThumbnailProducer(new ApplicationThumbnailCache("BmtThumbnailCoverageRetailTests",
                cache));
            var untiled = textures.Take(50)
                .Where(node => AssetThumbnailSource.Render(session, node, 96, producer, null, 1,
                    TestContext.Current.CancellationToken).Thumbnail is null)
                .Select(node => node.VirtualPath)
                .ToArray();

            Assert.Empty(untiled);
        }
        finally
        {
            Directory.Delete(cache, true);
        }

        Assert.Equal(10_954, leaves.Length);
        Assert.DoesNotContain(leaves, node => Path.GetExtension(node.Name).Length == 0);
        Assert.Equal(5_161, textures.Length);
        Assert.All(textures, node => Assert.Equal(".dds", Path.GetExtension(node.Name)));
        Assert.Equal(5_696, models.Length);
        Assert.All(models, node => Assert.Equal(".nif", Path.GetExtension(node.Name)));
        Assert.Equal(97, unclassified.Length);
        Assert.All(unclassified, node => Assert.Equal(".kf", Path.GetExtension(node.Name)));
        Assert.Empty(undecoded);
        Assert.Equal(leaves.Select(node => (node.VirtualPath, node.Kind)),
            Leaves(unsniffed.Root).Select(node => (node.VirtualPath, node.Kind)));
    }

    /// <summary>
    ///     XnGine's numbered entries take their kind from their archive and content: Daggerfall's ARCH3D.BSA records
    ///     (10,251, XnGine v2.x meshes) are models and the 280 DAGGER.SND records the tree lists (459, less the 179 whose
    ///     numbers an ARCH3D record already holds) audio; Battlespire's 370 SPIRE.SND records are audio. One nameless entry
    ///     each of BLOCKS.BSA, BS6.BSA and BSI.BSA stays unclassified.
    /// </summary>
    [Theory]
    [InlineData(DaggerfallRoot, "ARCH3D.BSA", 10_251, AssetNodeKind.Model)]
    [InlineData(DaggerfallRoot, "DAGGER.SND", 280, AssetNodeKind.Audio)]
    [InlineData(DaggerfallRoot, "BLOCKS.BSA", 1, AssetNodeKind.Raw)]
    [InlineData(BattlespireRoot, "SPIRE.SND", 370, AssetNodeKind.Audio)]
    [InlineData(BattlespireRoot, "BS6.BSA", 1, AssetNodeKind.Raw)]
    [InlineData(BattlespireRoot, "BSI.BSA", 1, AssetNodeKind.Raw)]
    public void XnGineNumberedEntries_AreNamedByTheirArchive(string root, string archive, int count,
        AssetNodeKind kind)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var directory = RealAssetPaths.SampleDirectory(root);
        Assert.SkipWhen(directory is null, RealAssetPaths.SkipMessage(root));

        using var session = AssetBrowseSession.TryOpenGameRoot(directory, sniffContent: true,
            TestContext.Current.CancellationToken);
        Assert.NotNull(session);
        var entries = Leaves(session.Root)
            .Where(node => Path.GetExtension(node.Name).Length == 0 &&
                           Path.GetFileName(node.Source).Equals(archive, StringComparison.OrdinalIgnoreCase))
            .ToArray();

        Assert.Equal(count, entries.Length);
        Assert.All(entries, node => Assert.Equal(kind, node.Kind));
    }

    /// <summary>
    ///     Fallout 1 and 2: the .FR0-.FR5 direction files (2,862 and 2,970) are sprites and a sample of 20 each decodes as
    ///     FRM through COLOR.PAL; every .RIX plate (15 and 7) is a sprite and decodes through its own palette. Near miss:
    ///     both families were Raw, with no artwork asked.
    /// </summary>
    [Theory]
    [InlineData(Fallout1Root, 2_862, 15)]
    [InlineData(Fallout2Root, 2_970, 7)]
    public void FalloutDirectionFilesAndPlates_AreSpritesThatDecode(string root, int directionFiles, int plates)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var directory = RealAssetPaths.SampleDirectory(root);
        Assert.SkipWhen(directory is null, RealAssetPaths.SkipMessage(root));

        using var session = AssetBrowseSession.TryOpenGameRoot(directory,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.NotNull(session);
        var leaves = Leaves(session.Root).ToArray();
        var directions = leaves.Where(node => IsDirectionFile(node.Name)).ToArray();
        var rix = leaves.Where(node => Path.GetExtension(node.Name).Equals(".rix", StringComparison.OrdinalIgnoreCase))
            .ToArray();

        Assert.Equal(directionFiles, directions.Length);
        Assert.All(directions, node => Assert.Equal(AssetNodeKind.Sprite, node.Kind));
        Assert.All(directions.Take(20), node => Assert.NotNull(AssetImageDecoding.TryDecodeFrames(session, node)));
        Assert.Equal(plates, rix.Length);
        Assert.All(rix, node => Assert.Equal(AssetNodeKind.Sprite, node.Kind));
        Assert.All(rix, node => Assert.NotNull(AssetImageDecoding.TryDecodeFrames(session, node)));
    }

    /// <summary>
    ///     The published still images in scope decode through Magick.NET: Morrowind's 11 splash TGAs (1024 x 1024), the
    ///     Fallout Xbox 360 finals' TGA stubs (New Vegas 5, Fallout 3 1) and Fallout Tactics' 18 JPEGs in gui_0.bos. Near
    ///     miss: the NotSupportedException Arena's codec raised for every TGA, and the Raw row of the JPEGs.
    /// </summary>
    [Fact]
    public void RetailStillImages_Decode()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var splash = RealAssetPaths.SampleDirectory(MorrowindSplash);
        var newVegas = RealAssetPaths.SampleFile(NewVegasX360Data + @"\Fallout - Textures.bsa");
        var fallout3 = RealAssetPaths.SampleFile(Fallout3X360Data + @"\Fallout - Textures.bsa");
        var tactics = RealAssetPaths.SampleFile(TacticsGui);
        Assert.SkipWhen(splash is null || newVegas is null || fallout3 is null || tactics is null,
            RealAssetPaths.SkipMessage("The Morrowind 2026-6-15, Fallout Xbox 360 and Fallout Tactics 2023-6-13 builds"));

        var splashScreens = FilesWithExtension(splash, ".tga", SearchOption.TopDirectoryOnly)
            .Select(file => Decode(File.ReadAllBytes(file), Path.GetFileName(file)))
            .ToArray();
        var stubs = new[] { newVegas, fallout3 }
            .SelectMany(archive => Entries(archive, ".tga"))
            .Select(entry => Decode(entry.Bytes, entry.Name))
            .ToArray();
        var jpegs = Entries(tactics, ".jpg").Select(entry => Decode(entry.Bytes, entry.Name)).ToArray();

        Assert.Equal(11, splashScreens.Length);
        Assert.All(splashScreens, texture => Assert.Equal((1024, 1024), (texture.Width, texture.Height)));
        Assert.Equal(6, stubs.Length);
        Assert.Equal(18, jpegs.Length);
        Assert.All(jpegs, texture => Assert.True(texture.Width > 0 && texture.Height > 0));
    }

    /// <summary>
    ///     Shadowkey's global.spr (1,646,707 bytes: 384 slots, 253 sprites) decodes through its pack reader, one frame per
    ///     sprite, as its own game; Arena's WATERANI.RCI and LAVAANI.RCI (160,000 bytes each) decode on the browser's route
    ///     as five 320 x 100 frames, and SPPARTS.RCI (81 bytes) stays undecoded. Near miss: the Fallout Tactics reader and
    ///     Arena's codec, which refused all of them.
    /// </summary>
    [Fact]
    public void ShadowkeySpritePackAndArenaChasmSurfaces_Decode()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var shadowkey = RealAssetPaths.Travels.ShadowkeyRoot();
        var arena = RealAssetPaths.SampleDirectory(ArenaCdRoot);
        Assert.SkipWhen(shadowkey is null || arena is null,
            RealAssetPaths.SkipMessage("The Shadowkey 2004-10-27 and Arena 1994-10-18 builds"));

        var pack = SpriteRenderPipeline.DecodeBytes(File.ReadAllBytes(Path.Combine(shadowkey, "global.spr")),
            "global.spr", _ => null);
        using var session = AssetBrowseSession.TryOpenGameRoot(arena,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.NotNull(session);
        var leaves = Leaves(session.Root).ToArray();
        var surfaces = ArenaChasmSurfaces
            .Select(name => AssetImageDecoding.TryDecodeFrames(session, Named(leaves, name)))
            .ToArray();

        Assert.Equal(ClassicSpriteGame.Shadowkey, pack.Game);
        Assert.Equal(253, pack.Frames.Count);
        Assert.All(surfaces, frames =>
        {
            Assert.NotNull(frames);
            Assert.Equal(5, frames.Count);
            Assert.All(frames, frame => Assert.Equal((320, 100), (frame.Width, frame.Height)));
        });
        Assert.Null(AssetImageDecoding.TryDecodeFrames(session, Named(leaves, "SPPARTS.RCI")));
    }

    /// <summary>
    ///     Starfield's TIFF overlay masks (live install, <c>Data\Source</c>; 463 on 2026-10-21, 8-bit gray): every one at
    ///     most 4096 on an edge decodes at its stated size, and every larger one is refused from its header before a pixel
    ///     is decoded (one on 2026-10-21, TestRocksRoughWorld01.tif, 10,500 x 12,400). The sizes come from the files' own
    ///     first IFD, read here; the counts are written to the test output, not pinned, as the install changes under the
    ///     test. Near miss: decoding the 130-million-pixel file whole, as the first route did.
    /// </summary>
    [Fact]
    public void StarfieldSourceTiffs_DecodeOrAreRefusedAboveTheEdgeLimit()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var source = RealAssetPaths.SteamGameDirectory("Starfield", @"Data\Source");
        Assert.SkipWhen(source is null, RealAssetPaths.SkipMessage("Starfield"));

        var tiffs = FilesWithExtension(source, ".tif", SearchOption.AllDirectories)
            .Concat(FilesWithExtension(source, ".tiff", SearchOption.AllDirectories))
            .ToArray();
        var wrong = new List<string>();
        var refused = 0;
        foreach (var file in tiffs)
        {
            var bytes = File.ReadAllBytes(file);
            var (width, height) = TiffSize(bytes);
            var oversized = width > StandardImageDecoder.MaximumEdge || height > StandardImageDecoder.MaximumEdge;
            try
            {
                var texture = StandardImageDecoder.Decode(bytes, file);
                if (oversized || (texture.Width, texture.Height) != (width, height))
                {
                    wrong.Add($"{file}: decoded {texture.Width} x {texture.Height}, stated {width} x {height}");
                }
            }
            catch (InvalidDataException error)
            {
                if (oversized && error.Message.Contains("edge limit", StringComparison.Ordinal))
                {
                    refused++;
                }
                else
                {
                    wrong.Add(file + ": " + error.Message);
                }
            }
        }

        TestContext.Current.TestOutputHelper?.WriteLine(
            $"Starfield: {tiffs.Length} TIFF, {refused} refused above the edge limit (measured 2026-10-21: 463, 1)");
        Assert.NotEmpty(tiffs);
        Assert.Empty(wrong);
    }

    /// <summary>
    ///     The files of a directory with exactly this extension, in ordinal-ignore-case order (a search pattern such as
    ///     <c>*.tif</c> is not used: on Windows it also matches longer extensions that begin the same way).
    /// </summary>
    private static string[] FilesWithExtension(string directory, string extension, SearchOption option) =>
        Directory.GetFiles(directory, "*", option)
            .Where(file => Path.GetExtension(file).Equals(extension, StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToArray();

    /// <summary>A path as the receipts key it: backslashes, lower case.</summary>
    private static string Normalize(string path) => path.Replace('/', '\\').ToLowerInvariant();

    /// <summary>One entry of an archive by its normalized path.</summary>
    private static byte[] Read(string archive, string path)
    {
        using var handle = ArchiveReader.Open(archive);
        var entry = Assert.Single(handle.ListFiles(), candidate => Normalize(candidate.FullPath) == path);
        return handle.Extract(entry);
    }

    /// <summary>Every entry of an archive with the given extension, by name.</summary>
    private static List<(string Name, byte[] Bytes)> Entries(string archive, string extension)
    {
        using var handle = ArchiveReader.Open(archive);
        return handle.ListFiles()
            .Where(entry => Normalize(entry.FullPath).EndsWith(extension, StringComparison.Ordinal))
            .Select(entry => (Path.GetFileName(Normalize(entry.FullPath)), handle.Extract(entry)))
            .ToList();
    }

    /// <summary>The DDS entries of a Data folder's archives in name order, each path once, first wins.</summary>
    private static IEnumerable<(string Archive, string Path, byte[] Bytes)> FirstWinsDdsEntries(string data,
        string extension)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var archive in FilesWithExtension(data, extension, SearchOption.TopDirectoryOnly))
        {
            using var handle = ArchiveReader.Open(archive);
            foreach (var entry in handle.ListFiles())
            {
                var path = Normalize(entry.FullPath);
                if (seen.Add(path) && path.EndsWith(".dds", StringComparison.Ordinal))
                {
                    yield return (Path.GetFileName(archive), path, handle.Extract(entry));
                }
            }
        }
    }

    /// <summary>
    ///     The PC twins of the given Xbox 360 paths (<c>.ddx</c> read as <c>.dds</c>) in a PC Data folder's archives, the
    ///     first archive that holds one winning, as whole files.
    /// </summary>
    private static Dictionary<string, byte[]> PcTwins(string data, IEnumerable<string> archives,
        IEnumerable<string> xboxPaths)
    {
        var wanted = new HashSet<string>(xboxPaths.Select(path => path[..^4] + ".dds"), StringComparer.Ordinal);
        var twins = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var archive in archives)
        {
            using var handle = ArchiveReader.Open(Path.Combine(data, archive));
            foreach (var entry in handle.ListFiles())
            {
                var path = Normalize(entry.FullPath);
                if (wanted.Contains(path) && !twins.ContainsKey(path))
                {
                    twins[path] = handle.Extract(entry);
                }
            }
        }

        return twins;
    }

    /// <summary>
    ///     The mean absolute difference of red, green and blue between <paramref name="decoded" />, read through
    ///     <paramref name="source" /> (a destination x, y and channel to the decoded byte offset it reads), and
    ///     <paramref name="reference" />.
    /// </summary>
    private static double MeanRgbDifference(byte[] decoded, byte[] reference, int width, int height,
        Func<int, int, int, int> source)
    {
        long sum = 0;
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                for (var channel = 0; channel < 3; channel++)
                {
                    sum += Math.Abs(decoded[source(x, y, channel)] -
                                    reference[(y * width + x) * 4 + channel]);
                }
            }
        }

        return sum / (3.0 * width * height);
    }

    /// <summary>A TIFF's width (tag 256) and height (tag 257) from its first IFD, either byte order.</summary>
    private static (int Width, int Height) TiffSize(byte[] tiff)
    {
        var little = tiff[0] == (byte)'I';
        var ifd = (int)U32(tiff, 4, little);
        var width = 0;
        var height = 0;
        for (var index = 0; index < U16(tiff, ifd, little); index++)
        {
            var field = ifd + 2 + 12 * index;
            var value = U16(tiff, field + 2, little) == 3 ? U16(tiff, field + 8, little) : (int)U32(tiff, field + 8, little);
            switch (U16(tiff, field, little))
            {
                case 256:
                    width = value;
                    break;
                case 257:
                    height = value;
                    break;
            }
        }

        return (width, height);
    }

    private static uint U32(byte[] bytes, int offset, bool little) => little
        ? BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(offset))
        : BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(offset));

    private static ushort U16(byte[] bytes, int offset, bool little) => little
        ? BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(offset))
        : BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(offset));

    /// <summary>The one-frame decode a still image's tile takes.</summary>
    private static DecodedTexture Decode(byte[] bytes, string name) =>
        Assert.Single(SpriteRenderPipeline.DecodeBytes(bytes, name, _ => null).Frames).Texture;

    /// <summary>The header classes the new arms key on, as the receipt names them; null for any other DDS.</summary>
    private static string? Classify(byte[] dds)
    {
        if (dds.Length < 128 || !dds.AsSpan(0, 4).SequenceEqual("DDS "u8))
        {
            return null;
        }

        var flags = BinaryPrimitives.ReadUInt32LittleEndian(dds.AsSpan(80));
        var bits = BinaryPrimitives.ReadUInt32LittleEndian(dds.AsSpan(88));
        var noFourCc = (flags & 0x4) == 0 || BinaryPrimitives.ReadUInt32LittleEndian(dds.AsSpan(84)) == 0;
        if (noFourCc && (flags & 0x20000) != 0 && bits == 8)
        {
            return "L8";
        }

        if (!noFourCc || (flags & 0x40) == 0 || bits != 16)
        {
            return null;
        }

        return string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"RGB16 {Mask(dds, 92):X4}/{Mask(dds, 96):X4}/{Mask(dds, 100):X4}/{Mask(dds, 104):X4}");
    }

    private static uint Mask(byte[] dds, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(dds.AsSpan(offset));

    /// <summary>DDPF_RGB alone, 32 bits, an alpha mask of 0 and the red, green and blue byte masks of X8R8G8B8.</summary>
    private static bool IsX8R8G8B8(byte[] dds) =>
        dds.Length >= 128 && dds.AsSpan(0, 4).SequenceEqual("DDS "u8) &&
        BinaryPrimitives.ReadUInt32LittleEndian(dds.AsSpan(80)) == 0x40 &&
        BinaryPrimitives.ReadUInt32LittleEndian(dds.AsSpan(88)) == 32 &&
        Mask(dds, 92) == 0xFF0000 && Mask(dds, 96) == 0xFF00 && Mask(dds, 100) == 0xFF && Mask(dds, 104) == 0;

    /// <summary>Whether every pixel's alpha is 255.</summary>
    private static bool IsOpaque(byte[] rgba)
    {
        for (var index = 3; index < rgba.Length; index += 4)
        {
            if (rgba[index] != 255)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The one leaf with this name, compared ignoring case.</summary>
    private static AssetNode Named(IEnumerable<AssetNode> leaves, string name) =>
        Assert.Single(leaves, node => node.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>A Fallout direction file, .FR0 to .FR5.</summary>
    private static bool IsDirectionFile(string name)
    {
        var extension = Path.GetExtension(name);
        return extension.Length == 4 && extension.StartsWith(".fr", StringComparison.OrdinalIgnoreCase) &&
               extension[3] is >= '0' and <= '5';
    }

    /// <summary>Every non-folder node under a root, children in their sorted order.</summary>
    private static IEnumerable<AssetNode> Leaves(AssetNode root)
    {
        var pending = new Stack<AssetNode>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            var node = pending.Pop();
            if (node.Kind != AssetNodeKind.Folder)
            {
                yield return node;
                continue;
            }

            for (var index = node.Children.Count - 1; index >= 0; index--)
            {
                pending.Push(node.Children[index]);
            }
        }
    }
}
