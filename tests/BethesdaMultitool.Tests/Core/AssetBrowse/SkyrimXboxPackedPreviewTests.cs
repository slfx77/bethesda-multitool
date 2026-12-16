// SPDX-License-Identifier: 0BSD
using System.Numerics;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>The Assets pane and gallery tile prepare the same retail two-material cliff from its mesh archive.</summary>
[Collection(SequentialIntegrationGroup.Name)]
public sealed class SkyrimXboxPackedPreviewTests
{
    private const string Xbox = "Builds/The Elder Scrolls V - Skyrim (2011-9-27, X360 - Final)/extracted/Data";

    [Fact]
    [Trait("Category", TestCategories.BucketB)]
    public void MountainCliffRetainsBothPartsAndReadsItsXboxSlabTextures()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        const string pc = "Builds/The Elder Scrolls V - Skyrim (2011-10-6, Steam Disc - Final)/Game/Data";
        var xboxRoot = RealAssetPaths.SampleDirectory(Xbox);
        var pcRoot = RealAssetPaths.SampleDirectory(pc);
        Assert.SkipWhen(xboxRoot is null, RealAssetPaths.SkipMessage(Xbox));
        Assert.SkipWhen(pcRoot is null, RealAssetPaths.SkipMessage(pc));
        using var session = AssetBrowseSession.OpenArchive(Path.Combine(xboxRoot!, "Skyrim - Meshes.bsa"),
            cancellationToken: TestContext.Current.CancellationToken);
        var node = Find(session, "meshes/landscape/mountains/mountaincliff01.nif");
        var prepared = AssetNifPreviewSource.Load(session, node, TestContext.Current.CancellationToken,
            out var meshHash, out var meshSource);
        Assert.Equal("4a7da2bfc9deabde74c8b833c13fe59bae78efa68324c568cf7a1992b6349ba5", meshHash);
        var scene = Assert.IsType<BethesdaViewerScene>(prepared.Scene);
        Assert.Equal(2, scene.MeshParts.Count);
        Assert.Null(prepared.ConversionWarning);
        Assert.NotNull(AssetModelThumbnailPersistence.Identity(prepared, meshSource, node.VirtualPath, meshHash,
            128, 1, Guid.Empty));

        var plan = scene.TexturePlan ?? AssetSourcePlan.FromPaths(scene.TextureSourcePaths);
        using var textures = new NifTextureResolver(plan);
        using var gpuTextures = new NifGpuTextureResolver(plan);
        using var pcFiles = GameFileSystem.OpenDataFolder(pcRoot!);
        CheckPart("Mountainslab02", 1809, 8361, "e98ccbc26b93d5f280a8bc785921c1a82b093974ada5c5d28995f3b6410b52b8");
        CheckPart("Mountainslab01", 523, 1836, "0a42c114d928eebd9c4aa402da2ef57a55297949e2eb79c26e7f96a911c5caea");

        void CheckPart(string name, int vertices, int indices, string xboxTextureHash)
        {
            var part = Assert.Single(scene.MeshParts, item => item.Submesh.Positions.Length == vertices * 3);
            Assert.Equal(indices, part.Submesh.Triangles.Length);
            var requested = Assert.IsType<string>(part.Submesh.DiffuseTexturePath);
            Assert.EndsWith(name + ".dds", requested, StringComparison.OrdinalIgnoreCase);
            var image = Assert.IsType<DecodedTexture>(textures.GetTexture(requested));
            Assert.Contains(image.AssetReadReceipts, read => read.PayloadSha256 == xboxTextureHash);
            Assert.Equal((1024, 1024), (image.Width, image.Height));
            var pcDds = Assert.IsType<byte[]>(pcFiles.TryReadAllBytes("textures/landscape/mountains/" + name + ".dds"));
            var payload = Assert.IsType<GpuTexturePayload>(gpuTextures.GetTexture(requested));
            Assert.Equal(GpuTexturePayloadFormat.BC1, payload.Format);
            Assert.Equal(11, payload.MipLevels.Count);
            Assert.Contains(payload.AssetReadReceipts, read => read.PayloadSha256 == xboxTextureHash);
            Assert.True(payload.MipLevels[0].Bytes.Span.SequenceEqual(pcDds.AsSpan(128, 1024 * 1024 / 2)));
            var pcImage = Assert.IsType<DecodedTexture>(DdsTextureDecoder.Decode(pcDds));
            Assert.True(image.Pixels.AsSpan().SequenceEqual(pcImage.Pixels));
        }
    }

    [Fact]
    [Trait("Category", TestCategories.BucketB)]
    public void MarketKeepsItsPreviewAndReportsUnrecoverableTextureCoordinates()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.SampleDirectory(Xbox);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage(Xbox));
        using var session = AssetBrowseSession.OpenArchive(Path.Combine(root!, "Skyrim - Meshes.bsa"),
            cancellationToken: TestContext.Current.CancellationToken);
        var node = Find(session, "meshes/architecture/windhelm/tempassets/tempmarket.nif");
        var prepared = AssetNifPreviewSource.Load(session, node, TestContext.Current.CancellationToken,
            out var meshHash, out _);
        Assert.Equal("9f11812c99d40f8353c7c75006193a549abe82e313d612dbda32558da34d2c36", meshHash);
        var scene = Assert.IsType<BethesdaViewerScene>(prepared.Scene);
        Assert.NotEmpty(scene.MeshParts);
        Assert.Contains("UV", prepared.ConversionWarning, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    [Trait("Category", TestCategories.BucketB)]
    public void AModelWithVerticesThatNoPartitionMaps_DrawsThePcDiscsTriangles()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        const string pc = "Builds/The Elder Scrolls V - Skyrim (2011-10-6, Steam Disc - Final)/Game/Data";
        var (warning, mine) = Parts(Xbox);
        var (_, theirs) = Parts(pc);

        Assert.Null(warning);
        Assert.NotEmpty(mine);
        Assert.Equal(theirs, mine);

        static (string? Warning, (int Vertices, int Triangles)[] Parts) Parts(string folder)
        {
            var root = RealAssetPaths.SampleDirectory(folder);
            Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage(folder));
            using var session = AssetBrowseSession.OpenArchive(Path.Combine(root!, "Skyrim - Meshes.bsa"),
                cancellationToken: TestContext.Current.CancellationToken);
            var node = Find(session, "meshes/clutter/deadanimals/deadsalmon02.nif");
            var prepared = AssetNifPreviewSource.Load(session, node, TestContext.Current.CancellationToken, out _,
                out _);
            var scene = Assert.IsType<BethesdaViewerScene>(prepared.Scene);
            return (prepared.ConversionWarning,
                [.. scene.MeshParts.Select(static part =>
                    (part.Submesh.Positions.Length / 3, TrianglesWithArea(part.Submesh)))]);
        }

        // The PC file also lists two triangles without area on the vertices that its partition leaves out.
        static int TrianglesWithArea(RenderableSubmesh part)
        {
            return part.Triangles.Chunk(3).Count(corners =>
                Vector3.Cross(At(part, corners[1]) - At(part, corners[0]), At(part, corners[2]) - At(part, corners[0]))
                    .Length() > 1e-6f);
        }

        static Vector3 At(RenderableSubmesh part, int vertex)
        {
            return new Vector3(part.Positions.AsSpan(vertex * 3, 3));
        }
    }

    private static AssetNode Find(AssetBrowseSession session, string path)
    {
        var node = session.Root;
        foreach (var component in path.Split('/'))
        {
            node = Assert.Single(node.Children, child => component.Equals(child.Name, StringComparison.OrdinalIgnoreCase));
        }

        return node;
    }
}
