using System.Runtime.InteropServices;
using System.Security.Cryptography;
using BethesdaMultitool.CLI.Commands.Render;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Browsing;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) checks that Explore &gt; Assets previews a Skyrim Special Edition, a Fallout 4
///     and a Fallout 76 model as their archives hold them: each install folder is opened as Explore opens it, the
///     model is prepared through the preview's own route (<see cref="AssetNifPreviewSource" />), and every shape of
///     the scene has the stored vertex count, the stored triangles and the stored diffuse texture, which the scene's
///     texture plan reads at its stored size.
/// </summary>
/// <remarks>
///     Measured December 17, 2026 by <c>TestOutput/matrix-plan-20261116/NEWGEN-MODEL-PREVIEW/oracle/models.py</c>
///     (its JSON beside it): Python read each NIF from its archive by the archive's own directory (BSA 105 with LZ4
///     frames, BA2 GNRL with zlib), walked the blocks by the header's block sizes and read every BSTriShape's name,
///     vertex and triangle counts and stored triangle indices; the diffuse texture is the first path of Special
///     Edition's texture set, or the first <c>.dds</c> of Fallout 4's or 76's <c>.bgsm</c>, and its size comes from
///     the texture's own DDS header (BSA) or archive record (BA2 DX10). The Special Edition model is the Whiterun
///     house the original release's look H drew; the Fallout 4 and 76 ones are the 10mm pistol (Fallout 4's drawn in
///     look H).
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class NewerGameModelPreviewRetailTests
{
    private const string SpecialEdition =
        "Builds/The Elder Scrolls V - Skyrim Special Edition (2026-8-31, Steam - Final)";

    /// <summary>The nine shapes of Special Edition's <c>wrhouse02.nif</c> (Skyrim - Meshes0.bsa).</summary>
    private static readonly Shape[] House =
        [
            new("L2_WRHouse02Parts:13", 1652, 1652,
                "e76f6c329eb94ba7bd28992c5fbff881b8ef1abbe78847a3ee0d288ea88489cd",
                @"textures\architecture\whiterun\WRDragonCarvings01.dds", 2048, 2048),
            new("L2_WRHouse02Parts:11", 259, 352,
                "81b688eb82ccaf61b9c6ce1ee42cd60534997304499910fd26b2b23f4d75bd01",
                @"textures\architecture\whiterun\WRSlate01.dds", 2048, 2048),
            new("WRHouse02:2", 3649, 2299,
                "0b98ce38e177d2156e484c3c82497644ca40c60c41f18234a15db49a0fdfc300",
                @"textures\architecture\whiterun\WRWoodPlanks01.dds", 2048, 2048),
            new("WRHouse02:5", 833, 564,
                "7f40c2ae6604c6744fa52b60afe23e3dc56209982022328e9a7c1b2424dad27d",
                @"textures\architecture\whiterun\WRWoodPlaster01.dds", 2048, 2048),
            new("WRHouse02:6", 140, 98,
                "eb4c81783c38092465ff2d79a02f4040dda49a99e38bb80a7c2dd3ad5ce25a89",
                @"textures\architecture\whiterun\WRWoodLattice01.dds", 2048, 2048),
            new("WRHouse02:7", 76, 66,
                "d900194d8f7f2e369c1b5a3f22944ca498db82afd8fa46bbfd88f514412c33d8",
                @"textures\architecture\whiterun\WRWindows01.dds", 2048, 2048),
            new("WRHouse02:0 - L2_WRHouse02Parts:0", 252, 148,
                "52738d41946b75f6cc7648ea210a46093c053e26a1b48d90ba98301997847b61",
                @"textures\architecture\whiterun\WRDragonTile01.dds", 2048, 2048),
            new("WRHouse02:10 - L2_WRHouse02Parts:10", 558, 350,
                "05ccde5cfce5e8510fee2cb5c61c826a8c98d51b36e57a29b7c7ab9b3b033838",
                @"textures\architecture\whiterun\WRTrims01.dds", 2048, 2048),
            new("WRHouse02:1 - L2_WRHouse02Parts:1", 2346, 1806,
                "c2dc69f14cd63ddc928fb75c0368b5306ba4b024260e29736d7560f8dcc56e0a",
                @"textures\architecture\whiterun\WRWoodBeam01.dds", 1024, 2048)
        ];

    /// <summary>The six shapes of Fallout 4's <c>10MMPistol.nif</c> (Fallout4 - Meshes.ba2).</summary>
    private static readonly Shape[] Fallout4Pistol =
        [
            new("Pistol10mmBolt:0", 576, 600,
                "ed490672005717cd7b74f8bdceba9acd29a014f0d1568c236bebece860fae7bf",
                @"textures\Weapons\10mmPistol\10mmPistol02_d.dds", 2048, 2048),
            new("Pistol10mmRelease:0", 242, 226,
                "bc639605c62f25ed4956e3709ecd7b9cd6889251b11f3f43c75fc6c634ec6d53",
                @"textures\Weapons\10mmPistol\10mmPistol02_d.dds", 2048, 2048),
            new("Pistol10mmHammer:0", 76, 68,
                "f334e93cf7b5743f192d66018f76879c891f76e6811c116a9798dcd4caa8e0a9",
                @"textures\Weapons\10mmPistol\10mmPistol02_d.dds", 2048, 2048),
            new("Pistol10mmBoltRelease:0", 59, 53,
                "443e3fd66e3702f25eed877b1e3343127608f9d13a89cb41c7f679f9f7c62009",
                @"textures\Weapons\10mmPistol\10mmPistol02_d.dds", 2048, 2048),
            new("10mmTrigger:0", 27, 26,
                "602a65b4eaa3de23f0d185a99ccaeabb0c4fac00327c6b62f5c0c2ae43fdc066",
                @"textures\Weapons\10mmPistol\10mmPistol02_d.dds", 2048, 2048),
            new("Pistol10mmReceiver:0", 810, 845,
                "56322d6921ee8a2c4c4458c687d5138915cbed97ef27062447406a38df663e32",
                @"textures\Weapons\10mmPistol\10mmPistol02_d.dds", 2048, 2048)
        ];

    /// <summary>The six shapes of Fallout 76's <c>10mmpistol.nif</c> (SeventySix - Meshes.ba2).</summary>
    private static readonly Shape[] Fallout76Pistol =
        [
            new("Pistol10mmBolt:0", 576, 600,
                "ed490672005717cd7b74f8bdceba9acd29a014f0d1568c236bebece860fae7bf",
                @"textures\Weapons\10mmPistol\10mmPistol_d.DDS", 1024, 1024),
            new("Pistol10mmRelease:0", 242, 226,
                "bc639605c62f25ed4956e3709ecd7b9cd6889251b11f3f43c75fc6c634ec6d53",
                @"textures\Weapons\10mmPistol\10mmPistol_d.DDS", 1024, 1024),
            new("Pistol10mmHammer:0", 76, 68,
                "f334e93cf7b5743f192d66018f76879c891f76e6811c116a9798dcd4caa8e0a9",
                @"textures\Weapons\10mmPistol\10mmPistol_d.DDS", 1024, 1024),
            new("Pistol10mmBoltRelease:0", 59, 53,
                "443e3fd66e3702f25eed877b1e3343127608f9d13a89cb41c7f679f9f7c62009",
                @"textures\Weapons\10mmPistol\10mmPistol_d.DDS", 1024, 1024),
            new("10mmTrigger:0", 27, 26,
                "602a65b4eaa3de23f0d185a99ccaeabb0c4fac00327c6b62f5c0c2ae43fdc066",
                @"textures\Weapons\10mmPistol\10mmPistol_d.DDS", 1024, 1024),
            new("Pistol10mmReceiver:0", 810, 845,
                "56322d6921ee8a2c4c4458c687d5138915cbed97ef27062447406a38df663e32",
                @"textures\Weapons\10mmPistol\10mmPistol_d.DDS", 1024, 1024)
        ];

    /// <summary>Special Edition's Whiterun house previews with its stored shapes and textures.</summary>
    [Fact]
    public async Task SpecialEditionHousePreviewsAsItsArchivesHoldIt()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var folder = RealAssetPaths.SampleDirectory(SpecialEdition);
        Assert.SkipWhen(folder is null, RealAssetPaths.SkipMessage(SpecialEdition));
        await AssertPreviewAsync(folder!, @"meshes\architecture\whiterun\wrbuildings\wrhouse02.nif", House);
    }

    /// <summary>Fallout 4's 10mm pistol previews with its stored shapes and the textures its materials name.</summary>
    [Fact]
    public async Task Fallout4PistolPreviewsAsItsArchivesHoldIt()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var master = RealAssetPaths.Masters.Fallout4();
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("Fallout 4 Fallout4.esm"));
        var install = Path.GetDirectoryName(Path.GetDirectoryName(master))!;
        await AssertPreviewAsync(install, @"meshes\weapons\10mmpistol\10mmpistol.nif", Fallout4Pistol);
    }

    /// <summary>Fallout 76's 10mm pistol previews with its stored shapes and the textures its materials name.</summary>
    [Fact]
    public async Task Fallout76PistolPreviewsAsItsArchivesHoldIt()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var master = RealAssetPaths.Masters.SeventySix();
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("Fallout 76 SeventySix.esm"));
        var install = Path.GetDirectoryName(Path.GetDirectoryName(master))!;
        await AssertPreviewAsync(install, @"meshes\weapons\10mmpistol\10mmpistol.nif", Fallout76Pistol);
    }

    private static async Task AssertPreviewAsync(string folder, string model, Shape[] expected)
    {
        var token = TestContext.Current.CancellationToken;
        var plan = ExploreSourcePlanner.Create(folder, token);
        await using var browser = new BrowserSession();
#pragma warning disable CA2000 // ownership passes to the browser on publication, which disposes it
        var source = BethesdaBrowseSource.Open(plan, sniffContent: true, token);
        await browser.ReplaceAsync(source, token);
#pragma warning restore CA2000
        var session = source.Session;
        var node = Assert.Single(Files(session.Root), candidate =>
            candidate.VirtualPath.Replace('/', '\\').EndsWith(model, StringComparison.OrdinalIgnoreCase));
        Assert.True(AssetNifPreviewSource.IsCandidate(node));

        var prepared = AssetNifPreviewSource.Load(session, node, token);
        var scene = Assert.IsType<BethesdaViewerScene>(prepared.Scene);
        var shown = scene.MeshParts.Select(static part => new Shape(part.Submesh.ShapeName ?? part.Name,
                part.Submesh.Positions.Length / 3, part.Submesh.Triangles.Length / 3,
                Convert.ToHexStringLower(SHA256.HashData(MemoryMarshal.AsBytes(part.Submesh.Triangles.AsSpan()))),
                Texture(part.Submesh.DiffuseTexturePath), 0, 0))
            .OrderBy(static shape => shape.Name, StringComparer.Ordinal).ToArray();
        Assert.Equal(expected
            .Select(static shape => shape with { Diffuse = Texture(shape.Diffuse), Width = 0, Height = 0 })
            .OrderBy(static shape => shape.Name, StringComparer.Ordinal), shown);

        // The resolver the preview's render session builds (BethesdaViewerRenderSession12): the scene's plan when it
        // has one, else its texture archives.
        Assert.True(scene.TexturePlan is not null || scene.TextureSourcePaths.Count > 0);
        using var textures = scene.TexturePlan is { } texturePlan
            ? new NifGpuTextureResolver(texturePlan, scene.GeneratedTextures)
            : new NifGpuTextureResolver(scene.TextureSourcePaths, scene.GeneratedTextures);
        foreach (var part in scene.MeshParts)
        {
            var shape = Assert.Single(expected, shape => shape.Name == (part.Submesh.ShapeName ?? part.Name));
            var texture = textures.GetTexture(part.Submesh.DiffuseTexturePath!);
            Assert.True(texture is not null, shape.Name + ": " + part.Submesh.DiffuseTexturePath);
            Assert.Equal((shape.Name, shape.Width, shape.Height),
                (shape.Name, (texture.FileSize ?? (texture.Width, texture.Height)).Width,
                    (texture.FileSize ?? (texture.Width, texture.Height)).Height));
        }
    }

    /// <summary>A texture path compared without its case, slash form or leading <c>textures\</c>.</summary>
    private static string Texture(string? path)
    {
        var text = (path ?? string.Empty).Replace('/', '\\').ToLowerInvariant();
        return text.StartsWith(@"textures\", StringComparison.Ordinal) ? text[9..] : text;
    }

    private static IEnumerable<AssetNode> Files(AssetNode node) =>
        node.Children.Count == 0 ? [node] : node.Children.SelectMany(Files);

    /// <summary>One shape: name, vertices, triangles, SHA-256 of its u16 indices, diffuse texture and size.</summary>
    private sealed record Shape(
        string Name, int Vertices, int Triangles, string TrianglesSha256, string Diffuse, int Width, int Height);
}
