using System.Globalization;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Worlds.Redguard;
using BethesdaMultitool.Tests.Core.Formats.Redguard;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Redguard;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the Redguard sky on the retail Steam install against RG.EXE's own output,
///     run under emulation by two independent RE agents (2026-10-15) and pinned here as digests, since TestOutput is not
///     durable.
/// </summary>
/// <remarks>
///     <para>
///         <b>Golden frames.</b> The 2026-10-15 verifier ran RG.EXE's sky dispatcher 0xA2237 under unicorn on the retail
///         inputs of worlds 1, 6, 27 and 28 (scale 256, sky_move 1, n 1, A 0, B 0) in 320 x 400 and 640 x 480 and wrote the
///         viewports through each world COL's stored bytes (TestOutput/rg-exe-sky-re-20261015-verify/out/frames,
///         scripts/vframes.py); the investigator, sharing no code, wrote the same states and A 100, B 512
///         (TestOutput/rg-exe-sky-re-20261015/frames, its 320 x 400 frames with columns doubled for viewing, which the digests
///         below undo by taking the even columns). The two emulations agree on all eight shared frames. Pinned: the SHA-256
///         of the decoded RGB bytes, row major, three a pixel (this slice's evidence/pngdigests.json lists the PNG files' own
///         SHA-256 too), and the SHA-256 of the index frame itself (<see cref="RedguardSkyTestData.IndexSha256" />), which
///         also sees two indices of equal color: all 16 states re-emulated through the 2026-10-19 verifier's runner
///         (TestOutput/redguard-sky-digests-20261019, digests.json group "golden16"), whose frames reproduce all 16 RGB
///         digests.
///     </para>
///     <para>
///         <b>Golden states.</b> The 2026-10-15 verifier's own states as RG.EXE's index-frame digests
///         (Resources/Redguard/rg-sky-golden-v1.tsv, emitted from RG.EXE's code by
///         TestOutput/redguard-sky-digests-20261019/scripts/d_emit.py, never by BMT's): its 288 retail states (its item 23,
///         re-drawn with its own generator; the re-emulation reproduces its near-miss table to the pixel), its 12
///         sky_move 2 states (C1) and its 60 256-wide states (item 24, the texture re-emitted as the xorshift32 stream of
///         a stated seed over the world's own HAZE table), 320 x 200 included. With RedguardSkyBandTests' synthetic
///         digests that meets the 2026-10-19 verdict's item 9 (a).
///     </para>
///     <para>
///         <b>Load remap.</b> The verifier emulated 0xB5C90 / 0x4C09FA on necrosky.gxa over necro.COL
///         (out/necrosky_remap_verify.json "engine_table"); a plain nearest-RGB search from entry 1 misses entry 255 (191
///         against RG.EXE's 207), so the table discriminates the metric.
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class RedguardSkyRetailTests
{
    /// <summary>RG.EXE's load remap of necrosky.gxa over necro.COL, emulated (all 256 entries).</summary>
    private static readonly byte[] NecroskyEngineTable =
    [
        255, 254, 253, 252, 251, 250, 249, 248, 247, 246, 245, 244, 243, 242, 241, 240, 239, 238, 237, 236, 235, 234,
        233, 232, 231, 230, 229, 228, 227, 226, 225, 224, 223, 222, 221, 220, 219, 218, 217, 216, 215, 214, 213, 212,
        211, 210, 209, 208, 159, 206, 205, 204, 203, 202, 201, 200, 199, 198, 197, 196, 195, 194, 193, 192, 191, 190,
        189, 188, 187, 186, 185, 184, 183, 182, 181, 180, 179, 178, 177, 176, 175, 174, 173, 172, 171, 170, 169, 168,
        6, 5, 165, 164, 163, 162, 161, 160, 159, 158, 157, 156, 155, 154, 153, 152, 151, 150, 149, 148, 147, 146, 145,
        144, 143, 142, 141, 140, 139, 138, 137, 136, 135, 134, 133, 132, 131, 130, 129, 128, 127, 126, 125, 124, 123,
        122, 121, 120, 119, 118, 117, 116, 115, 114, 113, 112, 111, 110, 109, 108, 107, 106, 105, 104, 103, 102, 101,
        100, 99, 98, 97, 96, 95, 94, 93, 92, 91, 90, 89, 88, 87, 86, 85, 84, 83, 82, 81, 80, 79, 78, 77, 76, 75, 74, 73,
        72, 71, 70, 69, 68, 67, 66, 65, 64, 63, 62, 61, 60, 59, 58, 57, 56, 55, 54, 53, 52, 51, 50, 49, 48, 47, 46, 45,
        44, 43, 42, 41, 40, 39, 38, 37, 36, 35, 34, 33, 32, 31, 30, 29, 28, 27, 26, 25, 24, 23, 22, 21, 20, 19, 18, 17,
        16, 15, 14, 13, 12, 11, 10, 9, 8, 7, 6, 5, 4, 3, 2, 1, 207
    ];

    /// <summary>RG.EXE's remap of necrosky's used entries 82 to 87.</summary>
    private static readonly byte[] NecroskyLowEntries = [173, 172, 171, 170, 169, 168];

    /// <summary>RG.EXE's remap of necrosky's used entries 242 to 247.</summary>
    private static readonly byte[] NecroskyHighEntries = [13, 12, 11, 10, 9, 8];

    /// <summary>The entries where a plain nearest-RGB search from entry 1 misses RG.EXE's table.</summary>
    private static readonly int[] PlainMisses = [255];

    /// <summary>The seven worlds that open a sky: (world, sky, HAZE, background, down rotate, load remap).</summary>
    private static readonly (int World, string Sky, int Haze, int Background, int YRotate, bool Remap)[] SkyWorlds =
    [
        (0, "system\\sunset.GXA", 28, 2, 40, false), (1, "system\\sky61.GXA", 1, 2, 40, false),
        (6, "system\\necrosky.GXA", 6, 171, 20, true), (14, "system\\sky61.GXA", 1, 2, 40, false),
        (27, "system\\nightsky.GXA", 10, 189, 40, false), (28, "system\\sunset.GXA", 28, 2, 40, false),
        (30, "system\\sunset.GXA", 28, 2, 40, false)
    ];

    /// <summary>
    ///     BMT's proof frame (the band at the pixel grid, W x H) equals RG.EXE's emulated frame, for 4 worlds x 2 modes x 2
    ///     cameras, the remap of world 6 and the drift at n 1 included: its indices hash to RG.EXE's index frame, and through
    ///     the world COL's stored bytes to RG.EXE's RGB frame.
    /// </summary>
    [Theory]
    [InlineData(1, 320, 400, 0, 0, "44ff8a653341f52e3ed5124efd241476742537f98211ffcac9ddda44be014e48",
        "674c892733d518e9181f8987cb0421b0116bddc5ba39b178eeee32688bf5ef81")]
    [InlineData(1, 640, 480, 0, 0, "399e9a69781d0df125fe69d48099a7da3d7b8e219a38d92db1ee34ce469d1ebe",
        "cf68fb93ef9e502825de3678889ac4aa012446dce71b9d66e74dd351746c2fc6")]
    [InlineData(6, 320, 400, 0, 0, "a919c9bf271848f6855cab7390912e970df8559f5538cd0ed4bb335ad555bcd2",
        "4cc148b62ee8398c0fbdd4ddd3b3f8f19d30f131172b1afd14d00f5103e31ab3")]
    [InlineData(6, 640, 480, 0, 0, "8fb06a2b8c3ff233a7a638e2740f99f9b6e97263d153906b78cefd1efcb50c77",
        "66c43cea62a4daf3e7c5314f18f8af9c2e2632034cf2494ad684162f3c245422")]
    [InlineData(27, 320, 400, 0, 0, "22748c9c6a2f6a3945dd105d2b4ef5169ec35c0aa82ec08b6de9f0edaa5f7c75",
        "b7aa2080f0ea50c440b2f12b60235028bf283d8d076dede22da4d593e153a244")]
    [InlineData(27, 640, 480, 0, 0, "35f08a32490ed37989f9f81df176a1df8cd0e4cd155dc916a9bde851e93caa9a",
        "f3dd8b688b7b8575897a5c444738c8f71a4628e8586a42cb7fe865a80a461462")]
    [InlineData(28, 320, 400, 0, 0, "d60a5c097a4cc246b5a26867c8ac6cb649055275bf0f9d1059ecb4f8500ca51a",
        "74a5f872f849bc8974c991d1c96732912b3a6c2d28528828918e28c138849fb9")]
    [InlineData(28, 640, 480, 0, 0, "220816001da89fd97cdf204a08054cd17878ec9ca7b24790d8ee6a0639f781fc",
        "a69a6ecb4be501c60c4b7be178970b9cd46a21a67c3cd7310587e0c0f855c6c0")]
    [InlineData(1, 320, 400, 100, 512, "c4789076fa803610ef115154ba683bed1b476c70ab9f5ec3305f412e733685fb",
        "3d3b4e8aff3c703a3d8904d19f0ec25e0f44d474be764485d8f485f36c173bda")]
    [InlineData(1, 640, 480, 100, 512, "b96a8f8fcb48c6abe08742290df98974a047aa3c9bff7af58c18d0c1d165420e",
        "569eaef325f184262907a540ee972631c02190323bf6a5580f3f3001ec8769ba")]
    [InlineData(6, 320, 400, 100, 512, "cc0349de93e30ceca7557105d107b6b39d399017638f6fd8bd805ebb3264409c",
        "ad9867cfcd29e89fbf6c3dcd3c053eae7e53295688982c14c1d479cf72bca9b1")]
    [InlineData(6, 640, 480, 100, 512, "3a493bbdeb86dcfe264784e2d20cd4cc1f6e5cacb884cde01fcedc6dfd62c7f7",
        "abb5966eb4a2f96f24d8885f93766e5f153b92c3bb5c48033e855d94cceba2c1")]
    [InlineData(27, 320, 400, 100, 512, "fe08278e474d7a18d5e76f4f9dbdf810b4ff30fee967735e16adac4415451f68",
        "e37c5e9915b2f6cca92b929601ec64e13a10b5fb4d3b14fbb370c02ac7e628b2")]
    [InlineData(27, 640, 480, 100, 512, "c977cb6f9ce546466302788b4a92649e4fd906117b4309f935b933b7445fbea2",
        "d1f76eeb2b6fbee6af8e4a0ef25d39a1c503f77e28da51ec8cb96f6487a7d4c1")]
    [InlineData(28, 320, 400, 100, 512, "8dc8c2578d26bcd9af4cc7fceb31739dab2debf84177b5bdf0a4fb2d7132fcfb",
        "21423f1bb7fb923e58c4da7bda191527da8e02c448fbc1fc87835a81603463e6")]
    [InlineData(28, 640, 480, 100, 512, "3f8cf1149a3639f4a16fa829b551d870afdec7de3ca1f73d5f57f2f5c3b839d1",
        "6aed792bf9b1938f2f25dc246b010112967bbdd2c41b562483715067ad1b21f9")]
    public void NativeFrame_IsRgExesEmulatedFrame(int world, int width, int height, int pitch, int yaw, string rgbSha256,
        string indexSha256)
    {
        var (root, registry) = Retail();
        var (sky, reason) = new RedguardWorldSky().Load(RedguardWorldInstall.Open(root), World(registry, world));
        Assert.True(sky is not null, reason);
        var mode = width == 640 ? RedguardScreenMode.Mode640x480 : RedguardScreenMode.Mode320x400;
        Assert.Equal(height, mode.Height());

        var frame = sky.WithScreenMode(mode).NativeFrame(pitch, yaw, 1);

        Assert.Equal(width * height, frame.Length);
        Assert.Equal(indexSha256, RedguardSkyTestData.IndexSha256(frame));
        Assert.Equal(rgbSha256, RgbSha256(frame, StoredColors(root, World(registry, world))));
    }

    /// <summary>
    ///     RG.EXE's own frames of the golden states (see the type remarks; 288 retail, 12 sky_move 2 and 60 256-wide rows):
    ///     BMT's proof frame over the world's own tables (the sky after the load remap, its HAZE table) hashes to RG.EXE's
    ///     index frame in every row, in all three modes; and the 2026-10-19 verdict's C10a controls, scored against the same
    ///     digests, fail exactly where they must: the 400-row halving applied at 320 x 200 fails exactly the 320 x 200 rows
    ///     (123 of the 360), and a truthy sky_move exactly the 12 sky_move 2 rows.
    /// </summary>
    [Fact]
    public void GoldenStates_AreRgExesFrames()
    {
        var (root, registry) = Retail();
        var install = RedguardWorldInstall.Open(root);
        var loader = new RedguardWorldSky();
        var rows = GoldenRows();
        Assert.Equal((288, 12, 60), (rows.Count(static row => row.Group == "retail"),
            rows.Count(static row => row.Group == "move2"), rows.Count(static row => row.Group == "w256")));

        var worldTables = new Dictionary<int, RedguardSkyTables>();
        var halving = new List<int>();
        var truthy = new List<int>();
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            if (!worldTables.TryGetValue(row.WorldIndex, out var retail))
            {
                var (sky, reason) = loader.Load(install, World(registry, row.WorldIndex));
                Assert.True(sky is not null, $"world {row.WorldIndex}: {reason}");
                var loaded = sky.Tables;
                Assert.NotNull(loaded);
                retail = loaded;
                worldTables.Add(row.WorldIndex, retail);
            }

            var tables = row.Seed is { } seed
                ? RedguardSkyTables.Create(row.Size, RedguardSkyTestData.Xorshift(seed, row.Size).Texels, HazeTable(retail),
                    RedguardSkyTestData.DistinctPalette())
                : retail;
            var frame = new RedguardSkyFrame
            {
                Mode = Mode(row.ScreenWidth, row.ScreenHeight),
                ScreenScale = row.Scale,
                Pitch = row.Pitch,
                Yaw = row.Yaw,
                Counter = row.Counter,
                SkyMove = row.SkyMove,
                XRotate = row.XRotate,
                YRotate = row.YRotate,
                TextureSize = row.Size
            };
            var constants = RedguardSkyConstants.Of(frame);
            var label = string.Create(CultureInfo.InvariantCulture,
                $"{row.Group} row {i}: world {row.WorldIndex}, {row.ScreenWidth} x {row.ScreenHeight}");
            Assert.Equal((label, row.Width, row.Height), (label, constants.Width, constants.Height));
            Assert.Equal((label, row.Sha256), (label, Digest(constants, tables, row.Background)));

            var halved = constants is { ScreenWidth: 320, ScreenHeight: 200 }
                ? constants with { Dv0 = constants.Dv0 >> 1, Ddv = constants.Ddv >> 1 }
                : constants;
            if (halved != constants && Digest(halved, tables, row.Background) != row.Sha256)
            {
                halving.Add(i);
            }

            var drifting = row.SkyMove is 0 or 1 ? constants : RedguardSkyConstants.Of(frame with { SkyMove = 1 });
            if (drifting != constants && Digest(drifting, tables, row.Background) != row.Sha256)
            {
                truthy.Add(i);
            }
        }

        Assert.Equal(Enumerable.Range(0, rows.Count).Where(i => rows[i].ScreenHeight == 200), halving);
        Assert.Equal(Enumerable.Range(0, rows.Count).Where(i => rows[i].SkyMove == 2), truthy);
        Assert.Equal((123, 12), (halving.Count, truthy.Count));
    }

    /// <summary>
    ///     The load remap of necrosky.gxa is RG.EXE's emulated table entry for entry; its 12 used entries map 82..87 to
    ///     173..168 and 242..247 to 13..8; a plain nearest-RGB search from entry 1 differs at entry 255 only.
    /// </summary>
    [Fact]
    public void NecroskyLoadRemap_IsRgExesTable()
    {
        var (root, registry) = Retail();
        var install = RedguardWorldInstall.Open(root);
        var world = World(registry, 6);
        var image = RedguardGxaFile.Parse(File.ReadAllBytes(install.FindRegistryFile(world.SkyPath!)!), "necrosky.gxa");
        var palette = Palette.LoadDaggerfallCol(File.ReadAllBytes(install.FindRegistryFile(world.PalettePath!)!));
        var world6 = RedguardSkyTables.SixBit(palette);

        var table = RedguardNearestColor.RemapTable(image.RawPalette, world6);

        Assert.Equal(NecroskyEngineTable, table);
        Assert.Equal(NecroskyLowEntries, table.AsSpan(82, 6).ToArray());
        Assert.Equal(NecroskyHighEntries, table.AsSpan(242, 6).ToArray());
        var imagePalette = image.RawPalette.ToArray();
        var plain = Enumerable.Range(0, 256).Select(entry => PlainNearest(world6, imagePalette, entry)).ToArray();
        Assert.Equal(PlainMisses, Enumerable.Range(0, 256).Where(entry => plain[entry] != table[entry]).ToArray());
    }

    /// <summary>
    ///     Every WORLD.INI world resolves as RG.EXE resolves it: the seven sky worlds (0, 1, 6, 14, 27, 28, 30) draw bands
    ///     in 320 x 400 at scale 256, drifting, rotates 3 and 40 (world 6: its own 3 and 20), with their HAZE tables and
    ///     backgrounds, world 6 alone remapped (12 used entries); the other 22 draw the clear of background 0, black.
    /// </summary>
    [Fact]
    public void EveryWorld_ResolvesAsRgExeResolvesIt()
    {
        var (root, registry) = Retail();
        var install = RedguardWorldInstall.Open(root);
        var loader = new RedguardWorldSky();
        var clears = 0;
        foreach (var world in registry.Worlds)
        {
            var (sky, reason) = loader.Load(install, world);
            Assert.True(sky is not null, $"world {world.Index}: {reason}");
            var settings = sky.Settings;
            Assert.Equal((RedguardScreenMode.Mode320x400, 256, true), (settings.ScreenMode, settings.ScreenScale,
                settings.Drifts));
            var expected = SkyWorlds.Where(row => row.World == world.Index).ToArray();
            if (expected.Length == 0)
            {
                clears++;
                Assert.False(sky.IsBand, world.Index.ToString(CultureInfo.InvariantCulture));
                Assert.Equal(0, settings.Background);
                var image = sky.Describe(1920, 1080, 0, 0, 1);
                var pixel = new uint[1];
                sky.Fill(image, 0, pixel);
                Assert.Equal(RedguardSkyTables.Pack(0, 0, 0), pixel[0]);
                continue;
            }

            var row = expected[0];
            Assert.True(sky.IsBand);
            Assert.Equal((row.Sky, row.Haze, row.Background, 3, row.YRotate),
                (settings.SkyPath, settings.HazeNumber, (int)settings.Background, settings.XRotate, settings.YRotate));
            var tables = sky.Tables;
            Assert.NotNull(tables);
            Assert.Equal(RedguardSkyTables.LargeSize, tables.Size);
            Assert.Equal(row.Remap, tables.LoadRemap);
            Assert.Equal(row.Remap ? 12 : -1, tables.RemappedEntries);
        }

        Assert.Equal(22, clears);
    }

    /// <summary>
    ///     Through the world viewer's own loading (the world source, as Explore > Maps opens a document): ISLAND under
    ///     world 1 and NECRISLE under world 6 draw RG.EXE's 320 x 400 frames (the retail SYSTEM.INI's mode), CATACOMB the
    ///     black clear.
    /// </summary>
    [Fact]
    public async Task WorldSource_DrawsRgExesFrames()
    {
        var (root, registry) = Retail();
        var token = TestContext.Current.CancellationToken;
        await using var source = RedguardWorldSource.Open(root);
        await source.LoadCatalogAsync(token);

        var island = await source.LoadLevelAsync("redguard/map/ISLAND", token);
        var necrisle = await source.LoadLevelAsync("redguard/map/NECRISLE", token);
        var catacomb = await source.LoadLevelAsync("redguard/map/CATACOMB", token);

        Assert.NotNull(island);
        Assert.NotNull(necrisle);
        Assert.NotNull(catacomb);
        var islandSky = island.Sky;
        var necrisleSky = necrisle.Sky;
        Assert.True(islandSky is not null, island.SkyReason);
        Assert.True(necrisleSky is not null, necrisle.SkyReason);
        Assert.Equal("44ff8a653341f52e3ed5124efd241476742537f98211ffcac9ddda44be014e48",
            RgbSha256(islandSky.NativeFrame(0, 0, 1), StoredColors(root, World(registry, 1))));
        Assert.Equal("a919c9bf271848f6855cab7390912e970df8559f5538cd0ed4bb335ad555bcd2",
            RgbSha256(necrisleSky.NativeFrame(0, 0, 1), StoredColors(root, World(registry, 6))));
        Assert.True(catacomb.Sky is { IsBand: false, Settings.Background: 0 }, catacomb.SkyReason);
    }

    private static (string Root, RedguardWorldIni Registry) Retail()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Redguard();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("The Elder Scrolls Adventures: Redguard"));
        Assert.SkipWhen(!File.Exists(Path.Combine(root, RedguardSystemIni.FileName)),
            RealAssetPaths.SkipMessage("SYSTEM.INI"));
        return (root, RedguardWorldIni.Load(root));
    }

    private static RedguardWorld World(RedguardWorldIni registry, int index)
    {
        return registry.Worlds.Single(world => world.Index == index);
    }

    /// <summary>The world COL's stored 768 bytes, read here without the production palette path.</summary>
    private static byte[] StoredColors(string root, RedguardWorld world)
    {
        var path = RedguardWorldInstall.Open(root).FindRegistryFile(world.PalettePath!);
        Assert.NotNull(path);
        return File.ReadAllBytes(path).AsSpan(8, 768).ToArray();
    }

    /// <summary>The SHA-256 of the indices mapped through stored RGB bytes, row major, three bytes a pixel.</summary>
    private static string RgbSha256(byte[] indices, byte[] rgb)
    {
        var bytes = new byte[indices.Length * 3];
        for (var k = 0; k < indices.Length; k++)
        {
            rgb.AsSpan(3 * indices[k], 3).CopyTo(bytes.AsSpan(3 * k));
        }

        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    /// <summary>The control: the smallest plain L1 distance over entries 1 to 255, the first one winning a tie.</summary>
    private static int PlainNearest(byte[] world6, byte[] image, int entry)
    {
        var best = int.MaxValue;
        var bestIndex = 0;
        for (var candidate = 1; candidate < 256; candidate++)
        {
            var distance = Math.Abs(world6[3 * candidate] - image[3 * entry]) +
                           Math.Abs(world6[3 * candidate + 1] - image[3 * entry + 1]) +
                           Math.Abs(world6[3 * candidate + 2] - image[3 * entry + 2]);
            if (distance < best)
            {
                best = distance;
                bestIndex = candidate;
            }
        }

        return bestIndex;
    }

    /// <summary>The screen mode of an RG.EXE screen size.</summary>
    private static RedguardScreenMode Mode(int width, int height)
    {
        return (width, height) switch
        {
            (320, 200) => RedguardScreenMode.Mode320x200,
            (320, 400) => RedguardScreenMode.Mode320x400,
            (640, 480) => RedguardScreenMode.Mode640x480,
            _ => throw new ArgumentOutOfRangeException(nameof(width), width, "No RG.EXE screen mode has this size.")
        };
    }

    /// <summary>The index-frame digest of the band at the pixel grid, W x H (the proof frame of these constants).</summary>
    private static string Digest(in RedguardSkyConstants constants, RedguardSkyTables tables, byte background)
    {
        return RedguardSkyTestData.IndexSha256(RedguardSkyBand.RenderIndices(constants,
            RedguardSkyPresentation.PixelGrid, tables, background, constants.Width, constants.Height));
    }

    /// <summary>A world's HAZE table as the 64 x 256 indices the band reads, read back through its tables.</summary>
    private static byte[] HazeTable(RedguardSkyTables tables)
    {
        var haze = new byte[RedguardShadeTable.FileLength];
        for (var row = 0; row < RedguardSkyTables.HazeRows; row++)
        {
            for (var texel = 0; texel < RedguardShadeTable.RowLength; texel++)
            {
                haze[row * RedguardShadeTable.RowLength + texel] = tables.Haze(row, (byte)texel);
            }
        }

        return haze;
    }

    /// <summary>
    ///     The golden states (Resources/Redguard/rg-sky-golden-v1.tsv; its header names the columns, the generator and the
    ///     generator's SHA-256): one tab-separated row per state, A and B as 32-bit hex words, the texture "retail" or a
    ///     xorshift32 seed.
    /// </summary>
    private static List<GoldenRow> GoldenRows()
    {
        var path = Path.Combine(SourceContract.RepoRoot, "tests", "BethesdaMultitool.Tests", "Resources", "Redguard",
            "rg-sky-golden-v1.tsv");
        Assert.True(File.Exists(path), $"the golden states are missing: {path}");
        var culture = CultureInfo.InvariantCulture;
        var rows = new List<GoldenRow>();
        foreach (var line in File.ReadLines(path))
        {
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            var fields = line.Split('\t');
            Assert.Equal(17, fields.Length);
            rows.Add(new GoldenRow(
                fields[0],
                int.Parse(fields[1], culture),
                int.Parse(fields[2], culture),
                int.Parse(fields[3], culture),
                int.Parse(fields[4], culture),
                unchecked((int)uint.Parse(fields[5], NumberStyles.HexNumber, culture)),
                unchecked((int)uint.Parse(fields[6], NumberStyles.HexNumber, culture)),
                uint.Parse(fields[7], culture),
                int.Parse(fields[8], culture),
                int.Parse(fields[9], culture),
                int.Parse(fields[10], culture),
                byte.Parse(fields[11], culture),
                int.Parse(fields[12], culture),
                fields[13] == "retail" ? default(uint?) : uint.Parse(fields[13], culture),
                int.Parse(fields[14], culture),
                int.Parse(fields[15], culture),
                fields[16]));
        }

        return rows;
    }

    /// <summary>One golden state: group, world, RG.EXE's inputs, the sky's width and texture, W x H and the digest.</summary>
    private sealed record GoldenRow(
        string Group,
        int WorldIndex,
        int ScreenWidth,
        int ScreenHeight,
        int Scale,
        int Pitch,
        int Yaw,
        uint Counter,
        int SkyMove,
        int XRotate,
        int YRotate,
        byte Background,
        int Size,
        uint? Seed,
        int Width,
        int Height,
        string Sha256);
}
