using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Core.Modeling.Shadowkey;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Shadowkey.ShadowkeyModelTestSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.Shadowkey;

/// <summary>
///     Bucket B for SETTINGS-SKY slice B1 (<c>RUN_BUCKET_B=1</c>): the 21 retail <c>.zsk</c> skies on the one decode path
///     left after the 512-wide legacy parser and scene builder were retired (the zone reader's <c>ShadowkeyMesh</c> skin),
///     pinned against the misreading they replace. Every number was measured by this slice's own Python receipt
///     (<c>TestOutput/cut2-small-slices-20261003/B1/measure/sky_encoding.py</c>, <c>sky_encoding.json</c>), which reads the
///     files without BMT code; its RGBA digests also equal the cut-2 gate oracle's for the five painted skies in that
///     cover (azra, dstar_e, dstar_w, glaciercrawl, stouttp).
/// </summary>
/// <remarks>
///     The pins that tell the readings apart: the image is 256 x 256 (the legacy reading is 512 x 256); every stored word
///     has a clear top nibble (control: the <c>.ztx</c> banks, 8-bit indices, never do); and the horizontal mean absolute
///     difference is at most 3.2 (1.265 to 3.072 measured) where the legacy reading of the same bytes measures 6.451 to
///     72.502. The vertical measure is not used: a 512-byte legacy row is one 256-texel row, so it barely separates them
///     (azra 2.689 against 1.314). The image's orientation is pinned only as stored (top row first, as the reader keeps
///     it); whether the sky is mirrored in x is not settled here (SETTINGS-SKY B3).
/// </remarks>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class ShadowkeySkyEncodingRetailTests
{
    private const int Side = 256;

    /// <summary>Every zone stem, as the retail application directory names the files.</summary>
    private static readonly string[] Stems =
    [
        "azra", "broken1", "broken2", "crypt1", "crypt2", "crypt3", "delfhide", "drgnfld", "dstar_e", "dstar_w",
        "erthcave", "fearfrst", "ffarena", "ghstpass", "glaciercrawl", "lakvan", "lothcav", "raiders", "snowline",
        "stouttp", "twilite"
    ];

    /// <summary>The nine interior zones, whose sky record has the uncounted texture header.</summary>
    private static readonly string[] Interiors =
        ["broken1", "broken2", "crypt1", "crypt2", "crypt3", "erthcave", "ffarena", "lothcav", "twilite"];

    /// <summary>The eight zones whose sky image is painted (any non-zero word).</summary>
    private static readonly string[] Painted =
        ["azra", "drgnfld", "dstar_e", "dstar_w", "ghstpass", "glaciercrawl", "snowline", "stouttp"];

    /// <summary>
    ///     Each painted sky, read by the real zone reader, is a 256 x 256 <c>shadowkey-skin-rgb444</c> image whose stored
    ///     block is the measured 131,072 bytes, every word with a clear top nibble, whose indexed PNG has the measured
    ///     colors and RGBA digest, and whose horizontal difference sum is the measured one (mean at most 3.2). Control on
    ///     the same stored bytes: the legacy reading (512 x 256 indices through the zone's <c>.pal</c>) has the measured,
    ///     far larger sum (mean at least 6.45).
    /// </summary>
    [Theory]
    [InlineData("azra", "230bf411bbd2ebe61055f09be4e750632132cd65ab05e8620b598b50eed59912", 247792L, 2531522L, 117,
        "0abb8884c9df188c42ca62ac4d1e6b836ba0130e0c07836f4798219280497ef0")]
    [InlineData("drgnfld", "6f722046d207b491549effa7fef77882c302b1533b2ca825f47c6f423190c298", 601596L, 26789598L, 90,
        "b2725b6bdd055fbfe32ca1871ea6f9e329734fec9481d2348cfd843021092c5d")]
    [InlineData("dstar_e", "d0980af6d2648300832d8af5dab7dd8ab82e940e815acb747c057457e7b56e3c", 319056L, 28453450L, 68,
        "31973840f1ca3c1bcf4874dc4920922b6fcfeccbdc74e6da85ec51f6e5e08062")]
    [InlineData("dstar_w", "d0980af6d2648300832d8af5dab7dd8ab82e940e815acb747c057457e7b56e3c", 319056L, 28453450L, 68,
        "31973840f1ca3c1bcf4874dc4920922b6fcfeccbdc74e6da85ec51f6e5e08062")]
    [InlineData("ghstpass", "6f722046d207b491549effa7fef77882c302b1533b2ca825f47c6f423190c298", 601596L, 26789598L,
        90, "b2725b6bdd055fbfe32ca1871ea6f9e329734fec9481d2348cfd843021092c5d")]
    [InlineData("glaciercrawl", "977d846afd0e6ba289e559761e3352f02c9c216d5dab5912df2fa6f25653c04d", 409054L,
        28403410L, 52, "349a996309903754ced83917f512871b2ecb886399a599789e7b2812833c6128")]
    [InlineData("snowline", "6f722046d207b491549effa7fef77882c302b1533b2ca825f47c6f423190c298", 601596L, 26789598L,
        90, "b2725b6bdd055fbfe32ca1871ea6f9e329734fec9481d2348cfd843021092c5d")]
    [InlineData("stouttp", "6f722046d207b491549effa7fef77882c302b1533b2ca825f47c6f423190c298", 601596L, 26789598L, 90,
        "b2725b6bdd055fbfe32ca1871ea6f9e329734fec9481d2348cfd843021092c5d")]
    public void PaintedSky_Is256SquareRgb444_AndTheLegacyReadingIsNot(string stem, string storedSha256,
        long horizontalSum, long legacySum, int colors, string rgbaSha256)
    {
        var root = Root();
        var document = ReadRetailZone(root, stem).Document;

        var image = SkyImage(document);
        var source = image.Source!;
        Assert.Equal(ShadowkeyModelImages.SkinContainer, source.Container);
        Assert.Equal(Side, source.Descriptor.Width);
        Assert.Equal(Side, source.Descriptor.Height);
        var original = source.Original!;
        var stored = original.CopyContent();
        Assert.Equal(Side * Side * 2, stored.Length);
        Assert.Equal(storedSha256, original.Sha256);
        Assert.Equal((Side * Side, Side * Side), ShadowkeySkyEncoding.TopNibbleClear(stored));
        var png = StandardPng(image);
        Assert.Equal(3, png.ColorType);
        Assert.Equal(colors, png.Palette.Length / 3);
        var rgba = png.Rgba();
        Assert.Equal(rgbaSha256, Digest(rgba));
        Assert.Equal((horizontalSum, 3L * (Side - 1) * Side), ShadowkeySkyEncoding.HorizontalDifferences(rgba, Side, Side));
        Assert.True(ShadowkeySkyEncoding.HorizontalMean(rgba, Side, Side) <= ShadowkeySkyEncoding.SmoothBound);

        // Control: the retired legacy reading of the same stored bytes.
        var legacy = ShadowkeySkyEncoding.LegacyRgba(stored, File.ReadAllBytes(Path.Combine(root, stem + ".pal")));
        Assert.Equal((legacySum, 3L * (ShadowkeySkyEncoding.LegacyWidth - 1) * ShadowkeySkyEncoding.LegacyHeight),
            ShadowkeySkyEncoding.HorizontalDifferences(legacy, ShadowkeySkyEncoding.LegacyWidth,
                ShadowkeySkyEncoding.LegacyHeight));
        Assert.True(ShadowkeySkyEncoding.HorizontalMean(legacy, ShadowkeySkyEncoding.LegacyWidth,
            ShadowkeySkyEncoding.LegacyHeight) >= ShadowkeySkyEncoding.LegacyFloor);
    }

    /// <summary>
    ///     Control for the top-nibble pin: the 21 <c>.ztx</c> banks (8-bit indices after their count byte) read as words
    ///     never keep the top nibble clear everywhere; the measured extremes are delfhide (2 of 147,456) and dstar_w (46,675
    ///     of 155,648, just under 30%), far from the 65,536 of 65,536 every painted sky shows.
    /// </summary>
    [Fact]
    public void ZtxBanks_FailTheTopNibblePin()
    {
        var root = Root();

        var counts = new Dictionary<string, (int Clear, int Words)>(StringComparer.Ordinal);
        foreach (var stem in Stems)
        {
            var name = stem + ".ztx";
            var bank = ShadowkeyCompressedFile.Inflate(File.ReadAllBytes(Path.Combine(root, name)), name);
            var count = ShadowkeySkyEncoding.TopNibbleClear(bank.AsSpan(1));
            Assert.True(count.Clear < count.Words, $"{name}: {count.Clear} of {count.Words} words have a clear top nibble");
            counts[stem] = count;
        }

        Assert.Equal((2, 147456), counts["delfhide"]);
        Assert.Equal((46675, 155648), counts["dstar_w"]);
        Assert.All(counts.Values, static count => Assert.True(count.Clear * 10L < count.Words * 3L));
    }

    /// <summary>
    ///     Every sky walks as a mesh record with the retail shapes the retired legacy tests pinned, re-measured on the one
    ///     decode path: the 12 outdoor domes counted (30 vertices, 168 uv pairs, 56 faces, 132,624 bytes, 44 distinct uv
    ///     pairs except raiders' 35) and the 9 interior boxes uncounted (98, 145, 192, 134,570 bytes, 110 distinct), every
    ///     one a single 256 x 256 skin with one sequence (0, 1) at rate 10 on azra and glaciercrawl and 1 elsewhere (the
    ///     legacy "footer"), and exactly the eight painted skies non-zero.
    /// </summary>
    [Fact]
    public void EverySky_IsAMeshRecord_WithTheRetailShapes()
    {
        var root = Root();

        var painted = new List<string>();
        foreach (var stem in Stems)
        {
            var (payload, mesh) = Parse(root, stem);
            var interior = Interiors.Contains(stem, StringComparer.Ordinal);
            Assert.Equal(interior ? ShadowkeyTextureHeader.Uncounted : ShadowkeyTextureHeader.Counted,
                mesh.TextureHeader);
            Assert.Equal(interior ? 134570 : 132624, payload.Length);
            Assert.Equal(interior ? 98 : 30, mesh.VertexCount);
            Assert.Equal(interior ? 145 : 168, mesh.Uvs.Count);
            Assert.Equal(interior ? 192 : 56, mesh.Faces.Count);
            Assert.Equal((Side, Side, 1), (mesh.Textures.Width, mesh.Textures.Height, mesh.Textures.Skins.Count));
            var rate = stem is "azra" or "glaciercrawl" ? 10 : 1;
            Assert.Equal(new ShadowkeySequence(0, 1, (ushort)rate), Assert.Single(mesh.Sequences));
            Assert.Equal(interior ? 110 : stem == "raiders" ? 35 : 44, mesh.Uvs.Distinct().Count());
            if (mesh.Textures.Skins[0].Any(static texel => texel != 0))
            {
                painted.Add(stem);
            }
        }

        Assert.Equal(Painted, painted.Order(StringComparer.Ordinal).ToArray());
    }

    /// <summary>
    ///     The sky's up axis, re-derived on the one decode path from the retired legacy test: on every outdoor dome the two
    ///     poles (the vertices on the axis) are y = +40 and y = -290, every uv corner of the +40 pole lies 1/256 from the
    ///     texture's center and the -290 pole reaches its rim (0.5), uv pairs read as 8.8 texels over the 256-texel skin.
    ///     So the zenith is the +y pole, the reading the zone document's basis keeps.
    /// </summary>
    [Fact]
    public void OutdoorDomes_PutThePositiveYPoleAtTheTextureCenter()
    {
        var root = Root();

        foreach (var stem in Stems.Where(stem => !Interiors.Contains(stem, StringComparer.Ordinal)))
        {
            var (_, mesh) = Parse(root, stem);
            var radius = mesh.Vertices.Select(static v => Math.Sqrt(v.X * (double)v.X + v.Z * (double)v.Z)).ToArray();
            var widest = radius.Max();
            var poles = Enumerable.Range(0, mesh.VertexCount).Where(i => radius[i] < widest * 0.05).ToArray();
            Assert.Equal(2, poles.Length);
            var high = poles.MaxBy(i => mesh.Vertices[i].Y);
            var low = poles.MinBy(i => mesh.Vertices[i].Y);
            Assert.Equal((short)40, mesh.Vertices[high].Y);
            Assert.Equal((short)-290, mesh.Vertices[low].Y);
            Assert.Equal(1.0 / 256, Reach(mesh, high));
            Assert.Equal(0.5, Reach(mesh, low));
        }
    }

    /// <summary>The Bucket-B guard, then the application directory (or a skip naming it).</summary>
    private static string Root()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        return Cut2ShadowkeyFixtureResolver.RequireRoot();
    }

    /// <summary>The inflated sky payload and its parse, exactly as the zone reader parses it.</summary>
    private static (byte[] Payload, ShadowkeyMesh Mesh) Parse(string root, string stem)
    {
        var name = stem + ".zsk";
        var payload = ShadowkeyCompressedFile.Inflate(File.ReadAllBytes(Path.Combine(root, name)), name);
        return (payload, ShadowkeyMesh.Parse(payload, name, ShadowkeyMesh.DetectTextureHeader(payload, name)));
    }

    /// <summary>The largest distance from the texture center, on either axis, of the uv corners at one vertex.</summary>
    private static double Reach(ShadowkeyMesh mesh, int vertex)
    {
        var reach = 0.0;
        foreach (var face in mesh.Faces)
        {
            ReadOnlySpan<int> vertices = [face.V0, face.V1, face.V2];
            ReadOnlySpan<int> uvs = [face.T0, face.T1, face.T2];
            for (var k = 0; k < 3; k++)
            {
                if (vertices[k] != vertex)
                {
                    continue;
                }

                var uv = mesh.Uvs[uvs[k]];
                reach = Math.Max(reach, Math.Max(Math.Abs(uv.TexelU / Side - 0.5), Math.Abs(uv.TexelV / Side - 0.5)));
            }
        }

        return reach;
    }

    /// <summary>The sky's image: the one the sky mesh's material binds.</summary>
    private static SceneImage SkyImage(ModelDocument document)
    {
        var sky = document.Meshes.Single(static m => m.Name.EndsWith(" sky", StringComparison.Ordinal));
        var material = document.Materials[Assert.IsType<int>(sky.Primitives[0].MaterialIndex)];
        return document.Images[material.Texture!.Value.ImageIndex];
    }

    /// <summary>Reads a retail zone through the real directory, as the shell reads a loose <c>.zmp</c>.</summary>
    private static ModelReadResult ReadRetailZone(string root, string stem)
    {
        var source = new FolderAssetSource(root);
        var path = Path.Combine(root, stem + ".zmp");
        var item = new ModelSourceItem(source,
            new AssetEntry(new AssetReference(source.Id, stem + ".zmp"), new FileInfo(path).Length, Provenance: path));
        using var input = File.OpenRead(path);
        var context = new ModelReadContext(item, input, new NoCacheScope());
        return new ShadowkeyZoneModelReader().Read(item, context, CancellationToken.None);
    }
}
