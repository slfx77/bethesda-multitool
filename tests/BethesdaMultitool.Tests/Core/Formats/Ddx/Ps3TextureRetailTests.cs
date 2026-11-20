using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Ddx;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Ddx;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the New Vegas PlayStation 3 texture container's reader on the staged
///     PS3 final (<see cref="BuildDataFixtures.NewVegasPs3Final" />), with the 2022 Steam build as the twin, through
///     the builds' production Data mounts. The numbers were measured without BMT by the PS3-3PZO investigation and its
///     independent verifier (TestOutput/matrix-plan-20261116/PS3-3PZO, re/REPORT.md and verify/VERIFY.md, November 19
///     and 20, 2026), and each SHA-256 below by that package's tools/picks.py, a few-line rebuild of its own.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class Ps3TextureRetailTests
{
    private const string Ps3Data = BuildDataFixtures.NewVegasPs3FinalData;
    private const string PcData = BuildDataFixtures.NewVegasPcData;

    /// <summary>
    ///     The two texture archives hold 19,593 <c>.ddx</c> entries (11,466 and 8,127), every one a container that
    ///     rebuilds without a refusal, and no <c>.dds</c> entry of the build is a container. Fails on one refusal, one
    ///     entry more or less, or one <c>.ddx</c> without the mark.
    /// </summary>
    [Fact]
    public void EveryDdxIsAContainerAndRebuilds()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        using var files = BuildDataFixtures.OpenData(BuildDataFixtures.NewVegasPs3Final, out _);
        Assert.SkipWhen(files is null, "No staged New Vegas PS3 final at " + Ps3Data + ".");

        var perArchive = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var failures = new List<string>();
        var plainContainers = 0;
        foreach (var entry in files.EnumerateFiles())
        {
            var isDdx = entry.Path.EndsWith(".ddx", StringComparison.OrdinalIgnoreCase);
            if (!isDdx && !entry.Path.EndsWith(".dds", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var read = files.TryReadAllBytesBounded(entry.Path, BuildDataFixtureResolver.MaximumFixtureBytes);
            Assert.NotNull(read);
            if (!isDdx)
            {
                plainContainers += Ps3TextureContainer.IsContainer(read.Data) ? 1 : 0;
                continue;
            }

            var archive = Path.GetFileName(read.Entry.Source);
            perArchive[archive] = perArchive.GetValueOrDefault(archive) + 1;
            if (!Ps3TextureContainer.TryRebuild(read.Data, out _, out var refusal) && failures.Count < 20)
            {
                failures.Add(entry.Path + ": " + refusal);
            }
        }

        Assert.Empty(failures);
        Assert.Equal(0, plainContainers);
        Assert.Equal(11_466, perArchive.GetValueOrDefault("FALLOUT - TEXTURES.BSA"));
        Assert.Equal(8_127, perArchive.GetValueOrDefault("FALLOUT - TEXTURES2.BSA"));
        Assert.Equal(19_593, perArchive.Values.Sum());
    }

    /// <summary>
    ///     One texture per format (DXT1 in one and two streams, DXT3, DXT5, RGB24 and ARGB32 with mips 0, the 4096 x
    ///     2048 DXT5 that is the build's largest output) rebuilds into the PC build's file byte for byte, with the
    ///     SHA-256 an independent rebuild measured; the three runnerbox files with no PC twin at their path equal PC's
    ///     <c>weapons\modkits\</c> copies. <c>textures\clutter\chalk.ddx</c> is the reports' worked example.
    /// </summary>
    [Theory]
    [InlineData(@"textures\clutter\chalk.ddx", @"textures\clutter\chalk.dds", "DXT1",
        "7ca60faf572f013b57a626d63dff52841af5a569f5e78b36c2b14f6d60f03668")]
    [InlineData(@"textures\clutter\protectronpod\protectronglow_n.ddx",
        @"textures\clutter\protectronpod\protectronglow_n.dds", "DXT1",
        "074afe435b5869eb55213f905b585845652de43633b2768b248e8a3d4a769eee")]
    [InlineData(@"textures\effects\fxsoftglowbeammulti.ddx", @"textures\effects\fxsoftglowbeammulti.dds", "DXT3",
        "471ab80a489a88ea4c42208fee90f94325b6d2011ffbf280b11d7edeac8326bf")]
    [InlineData(@"textures\architecture\barracks\blackdoor_n.ddx", @"textures\architecture\barracks\blackdoor_n.dds",
        "DXT5", "1b918bfe8bc6cb4a94c5a41777c91ec82abf72d263e0599f91eda0f4ea10aaba")]
    [InlineData(@"textures\characters\head\earshuman_sk.ddx", @"textures\characters\head\earshuman_sk.dds", "RGB24",
        "89cdcce5e153359b96304edae95e92e991a2e81e806cf7f1e0aa9eaf4e5771b1")]
    [InlineData(@"textures\interface\hud\target_hor.ddx", @"textures\interface\hud\target_hor.dds", "ARGB32",
        "7e1553a37c368228181962eaa0b67ae6d52878224cbe47644e93f4565ee2cff1")]
    [InlineData(@"textures\terminals\nv_caravan\caravanmoney_d.ddx",
        @"textures\terminals\nv_caravan\caravanmoney_d.dds", "DXT5",
        "b92c6bf3ec9eda1cc79202a992308c21910e667dd253cf5b30a48fb4805e80a7")]
    [InlineData(@"textures\weapons\wmkweapons\modkits\runnerbox.ddx", @"textures\weapons\modkits\runnerbox.dds", "DXT3",
        "eb747f18c26f66b01dbe89a6569fa11402fdc26a1655e40d04e232bef1a80de0")]
    [InlineData(@"textures\weapons\wmkweapons\modkits\runnerbox_m.ddx", @"textures\weapons\modkits\runnerbox_m.dds",
        "DXT1", "1b24039842a1807ae4939befbf8239aafb5e75419d1554b03bf79010a1ec17a6")]
    [InlineData(@"textures\weapons\wmkweapons\modkits\runnerbox_n.ddx", @"textures\weapons\modkits\runnerbox_n.dds",
        "DXT5", "a6e423bd8c84b18629c624fa6fc69686308dafedd33bb8c8f040330f88c888f1")]
    public void NamedTextures_RebuildToThePcFiles(string ps3Path, string pcPath, string format, string sha256)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var ps3 = BuildDataFixtures.Read(Ps3Data + "/" + ps3Path);
        var pc = BuildDataFixtures.Read(PcData + "/" + pcPath);

        var rebuilt = Ps3TextureContainer.Rebuild(ps3.Data);

        Assert.Equal(format, FormatOf(rebuilt));
        Assert.Equal(sha256, Convert.ToHexStringLower(SHA256.HashData(rebuilt)));
        Assert.Equal(pc.Data, rebuilt);
        var decoded = DdsTextureDecoder.Decode(rebuilt);
        Assert.NotNull(decoded);
        Assert.Equal((BitConverter.ToInt32(rebuilt, 16), BitConverter.ToInt32(rebuilt, 12)),
            (decoded.Width, decoded.Height));
    }

    /// <summary>
    ///     The two textures the PS3 shipped as different pictures differ from PC in exactly the block rows of the top
    ///     level the verifier named (the chimera's rows 768 to 1023 are block rows 192 to 255; the UFO atlas's rows 368
    ///     to 1019 are block rows 92 to 254, every one of them), with the same header and the same mips 1 and smaller.
    /// </summary>
    [Theory]
    [InlineData(@"textures\dlcanch\creatures\dlcanchchimera\dlcanchchimera02_n", 16, 192, 255, 64)]
    [InlineData(@"textures\dlc05\vehicles\dlc05ufocrashb", 8, 92, 254, 163)]
    public void DifferentPictures_DifferInTheirNamedRowsOnly(string stem, int blockBytes, int first, int last,
        int count)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var rebuilt = Ps3TextureContainer.Rebuild(BuildDataFixtures.Read(Ps3Data + "/" + stem + ".ddx").Data);
        var pc = BuildDataFixtures.Read(PcData + "/" + stem + ".dds").Data;
        var width = BitConverter.ToInt32(rebuilt, 16);
        var height = BitConverter.ToInt32(rebuilt, 12);
        var rowBytes = width / 4 * blockBytes;
        var topBytes = rowBytes * (height / 4);

        var rows = Enumerable.Range(0, height / 4)
            .Where(row => !rebuilt.AsSpan(128 + (row * rowBytes), rowBytes)
                .SequenceEqual(pc.AsSpan(128 + (row * rowBytes), rowBytes)))
            .ToArray();

        Assert.Equal((1024, 1024), (width, height));
        Assert.Equal(pc.Length, rebuilt.Length);
        Assert.True(rebuilt.AsSpan(0, 128).SequenceEqual(pc.AsSpan(0, 128)));
        Assert.True(rebuilt.AsSpan(128 + topBytes).SequenceEqual(pc.AsSpan(128 + topBytes)));
        Assert.Equal((first, last, count), (rows[0], rows[^1], rows.Length));
    }

    /// <summary>The format a little-endian DDS header names: its FourCC, or RGB24 / ARGB32 by bit count.</summary>
    private static string FormatOf(byte[] dds)
    {
        if ((BitConverter.ToUInt32(dds, 80) & 0x4) != 0)
        {
            return System.Text.Encoding.ASCII.GetString(dds, 84, 4);
        }

        return BitConverter.ToUInt32(dds, 88) == 32 ? "ARGB32" : "RGB24";
    }
}
