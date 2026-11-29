using System.Globalization;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Nif.Conversion;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Conversion;

/// <summary>
///     The legacy converter on the PlayStation 3 retail build: the platform is located from the install that holds the
///     serving archive (<see cref="NifPackedPlatformSources" />, the real resolver on the build's
///     FALLOUT - MESHES.BSA), and a PS3 file converted with it reproduces the vertex colors of the PC Steam Final file
///     of the same path, each component within 1/255, every array read through the schema decoder
///     (<see cref="NifStoredFrameArrays" />). The service the Assets preview, the Assets tiles and Model Tools share
///     (<see cref="NifBrowserService" />) is checked on the same file: its scene colors equal the PC scene's.
/// </summary>
/// <remarks>
///     <para>
///         Rows: the two PS3 files whose colors tell the consoles apart, as <c>NifPackedGeometryOracleTests</c> pins
///         them (<c>colorsDiscriminatePlatform: true</c>, measured 2026-09-24): potdockbg3way01.nif (L1, static) and
///         streettrog.nif (L3 and L4, skinned). The pins are the SHA-256 of the archived bytes, taken from that test.
///     </para>
///     <para>
///         Controls: the Xbox 360 reading of the same bytes (<see cref="NifConverter.Convert(byte[])" />, and the
///         service over an empty folder, which is no install) disagrees with the PC colors on at least one vertex, and
///         the PC colors hold at least one vertex whose R, G and B are not all equal, so the comparison cannot pass
///         vacuously. A shape whose converted file or PC twin stores no colors is skipped and counted (an L3 shape has
///         no packed color stream); the platform never changes whether a shape stores colors.
///     </para>
/// </remarks>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class NifConverterPs3ColorRetailTests
{
    private const string Potdock = "meshes/architecture/wasteland/docks/potdockbg3way01.nif";
    private const string Ps3PotdockSha256 = "6eb4552597753451ebb755c61e287ebdfa798a19173fe57eb552a3745ebd19fe";
    private const string PcPotdockSha256 = "e4c5116ca978e4dbd2c085c990c34e8dc770f48cc89d6be719249996ba1f4461";
    private const float ColorTolerance = 1f / 255f + 1e-6f;

    /// <summary>
    ///     The real locator: the PS3 build's archive reads PS3 and the Xbox 360 Final build's archive of the same path
    ///     reads X360.
    /// </summary>
    [Fact]
    public void Locator_ReadsThePs3BuildAsPs3_AndTheX360BuildAsX360()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var ps3 = BuildDataFixtures.Read(BuildDataFixtures.NewVegasPs3FinalData + "/" + Potdock);
        var x360 = BuildDataFixtures.Read(BuildDataFixtures.NewVegasX360FinalData + "/" + Potdock);
        Assert.True(ps3.FromArchive, ps3.Provenance);
        Assert.True(x360.FromArchive, x360.Provenance);

        Assert.Equal(NifPackedPlatform.Ps3, NifPackedPlatformSources.ForSource(ps3.Source));
        Assert.Equal(NifPackedPlatform.X360, NifPackedPlatformSources.ForSource(x360.Source));
    }

    [Theory]
    [InlineData(Potdock, Ps3PotdockSha256, PcPotdockSha256)]
    [InlineData("meshes/dlcpitt/creatures/streettrog/streettrog.nif",
        "c4024b35891bee4f88d9a49e94aabb375102e153a0bfdee62eaf646ebea5929c",
        "912f071c55f97ef4a8162f0d4e13e78fe55c3d9ce0fe2727c98ec85e120fabf5")]
    public void ConvertedVertexColors_ReproduceThePcColors_InTheLocatedOrder(string relativePath, string ps3Sha256,
        string pcSha256)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var ps3 = BuildDataFixtures.Read(BuildDataFixtures.NewVegasPs3FinalData + "/" + relativePath);
        var pc = BuildDataFixtures.Read(BuildDataFixtures.NewVegasPcData + "/" + relativePath);
        Assert.Equal(ps3Sha256, Convert.ToHexStringLower(SHA256.HashData(ps3.Data)));
        Assert.Equal(pcSha256, Convert.ToHexStringLower(SHA256.HashData(pc.Data)));
        var platform = NifPackedPlatformSources.ForSource(ps3.Source);
        Assert.Equal(NifPackedPlatform.Ps3, platform);

        var located = NifConverter.Convert(ps3.Data, platform);
        var assumed = NifConverter.Convert(ps3.Data);
        Assert.True(located.Success, $"{relativePath}: {located.ErrorMessage}");
        Assert.True(assumed.Success, $"{relativePath}: {assumed.ErrorMessage}");
        var console = NifStoredFrameArrays.Read(ps3.Data);
        var converted = NifStoredFrameArrays.Read(Assert.IsType<byte[]>(located.OutputData));
        var misread = NifStoredFrameArrays.Read(Assert.IsType<byte[]>(assumed.OutputData));
        var reference = NifStoredFrameArrays.Read(pc.Data);
        Assert.Equal(reference.Count, console.Count);
        Assert.Equal(reference.Count, converted.Count);
        Assert.Equal(reference.Count, misread.Count);

        var shapes = 0;
        var skipped = 0;
        var compared = 0;
        var agrees = 0;
        var misreadAgrees = 0;
        var colored = 0;
        for (var ordinal = 0; ordinal < console.Count; ordinal++)
        {
            if (!console[ordinal].Packed)
            {
                continue;
            }

            shapes++;
            var where = $"{relativePath} shape {ordinal}";
            var colors = converted[ordinal].VertexColors;
            var misreadColors = misread[ordinal].VertexColors;
            var pcColors = reference[ordinal].VertexColors;
            Assert.True((colors is null) == (misreadColors is null),
                $"{where}: the platform changed whether the shape stores vertex colors.");
            if (colors is null || misreadColors is null || pcColors is null)
            {
                skipped++;
                continue;
            }

            Assert.Equal(pcColors.Count, colors.Count);
            Assert.Equal(pcColors.Count, misreadColors.Count);
            for (var i = 0; i < pcColors.Count; i++)
            {
                compared++;
                agrees += ColorAgrees(colors, pcColors, i) ? 1 : 0;
                misreadAgrees += ColorAgrees(misreadColors, pcColors, i) ? 1 : 0;
                colored += IsColored(pcColors, i) ? 1 : 0;
            }
        }

        var summary = string.Create(CultureInfo.InvariantCulture,
            $"{relativePath}: {shapes} packed shape(s), {skipped} without colors; {compared} vertices, of which the " +
            $"located ({platform}) reading agrees with PC on {agrees} and the X360 reading on {misreadAgrees}; " +
            $"{colored} PC vertices have R, G and B not all equal.");
        TestContext.Current.TestOutputHelper?.WriteLine(summary);
        Assert.True(compared > 0, summary);
        Assert.True(agrees == compared, summary);

        // Control: the population where the order is visible is non-empty, and there the X360 reading disagrees.
        Assert.True(colored > 0, summary);
        Assert.True(misreadAgrees < compared, summary);
    }

    /// <summary>
    ///     The route: the service opened on the PS3 archive builds the potdock scene with the PC scene's colors, part
    ///     for part within one byte. Control: the same PS3 bytes through a service over an empty folder (no install, so
    ///     the X360 order) disagree.
    /// </summary>
    [Fact]
    public void BrowserService_OnThePs3Archive_DrawsThePcColors()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var ps3 = BuildDataFixtures.Read(BuildDataFixtures.NewVegasPs3FinalData + "/" + Potdock);
        var pc = BuildDataFixtures.Read(BuildDataFixtures.NewVegasPcData + "/" + Potdock);
        Assert.Equal(Ps3PotdockSha256, Convert.ToHexStringLower(SHA256.HashData(ps3.Data)));
        Assert.Equal(PcPotdockSha256, Convert.ToHexStringLower(SHA256.HashData(pc.Data)));
        Assert.True(ps3.FromArchive, ps3.Provenance);
        Assert.True(pc.FromArchive, pc.Provenance);

        List<byte[]?> located;
        using (var service = NifBrowserService.CreateFromBsa(ps3.Source))
        {
            located = SceneColors(service, ps3.Data);
        }

        List<byte[]?> reference;
        using (var service = NifBrowserService.CreateFromBsa(pc.Source))
        {
            reference = SceneColors(service, pc.Data);
        }

        var empty = Directory.CreateTempSubdirectory("bmt-ps3-colors-");
        List<byte[]?> misread;
        try
        {
            var loose = Directory.CreateDirectory(Path.Combine(empty.FullName, "loose")).FullName;
            using var service = NifBrowserService.CreateFromDirectory(loose);
            misread = SceneColors(service, ps3.Data);
        }
        finally
        {
            empty.Delete(recursive: true);
        }

        Assert.Equal(reference.Count, located.Count);
        Assert.Equal(reference.Count, misread.Count);
        var coloredParts = 0;
        var misreadParts = 0;
        for (var part = 0; part < reference.Count; part++)
        {
            Assert.True((reference[part] is null) == (located[part] is null),
                $"{Potdock} part {part}: the PS3 scene and the PC scene disagree on whether it carries vertex colors.");
            if (reference[part] is not { } pcColors || located[part] is not { } colors)
            {
                continue;
            }

            coloredParts++;
            Assert.Equal(pcColors.Length, colors.Length);
            for (var k = 0; k < pcColors.Length; k++)
            {
                Assert.True(Math.Abs(colors[k] - pcColors[k]) <= 1,
                    $"{Potdock} part {part} byte {k}: PS3 scene {colors[k]}, PC scene {pcColors[k]}.");
            }

            if (misread[part] is { } misreadColors && !SameWithinOneByte(misreadColors, pcColors))
            {
                misreadParts++;
            }
        }

        Assert.True(coloredParts > 0, $"{Potdock}: no scene part carries vertex colors.");

        // Control: without the install the same bytes read in the X360 order and disagree with PC.
        Assert.True(misreadParts > 0, $"{Potdock}: the X360 reading agreed with PC on every colored part.");
    }

    /// <summary>The vertex colors of every part of the service's scene for <paramref name="data" />.</summary>
    private static List<byte[]?> SceneColors(NifBrowserService service, byte[] data)
    {
        var scene = Assert.IsType<BethesdaViewerScene>(service.BuildViewerSceneWithDiagnostics(data, Potdock).Scene);
        return scene.MeshParts.Select(static part => part.Submesh.VertexColors).ToList();
    }

    private static bool SameWithinOneByte(byte[] a, byte[] b)
    {
        if (a.Length != b.Length)
        {
            return false;
        }

        for (var k = 0; k < a.Length; k++)
        {
            if (Math.Abs(a[k] - b[k]) > 1)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>All four components of element <paramref name="i" /> agree within one byte (1/255).</summary>
    private static bool ColorAgrees(NifFloatArrayValue converted, NifFloatArrayValue pc, int i)
    {
        for (var c = 0; c < 4; c++)
        {
            var delta = Math.Abs(converted.Get(i, c) - pc.Get(i, c));
            if (float.IsNaN(delta) || delta > ColorTolerance)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>R, G and B of element <paramref name="i" /> are not all the same byte (the order shows).</summary>
    private static bool IsColored(NifFloatArrayValue colors, int i)
    {
        var r = MathF.Round(colors.Get(i, 0) * 255f);
        var g = MathF.Round(colors.Get(i, 1) * 255f);
        var b = MathF.Round(colors.Get(i, 2) * 255f);
        return r != g || g != b;
    }
}
