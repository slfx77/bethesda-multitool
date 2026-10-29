using System.Numerics;
using System.Text;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12.Viewer;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Geometry;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering;

/// <summary>Exercises raw TES4 preview preparation with the independent flame-card writer.</summary>
public sealed class NifBrowserFlipbookTests
{
    [Fact]
    public void PrimarySceneKeepsGeometryAndStoredTextureWhileItsFlipbookPlays()
    {
        var card = Card(new Tes4FlameCardFlip());
        var scene = Build(card);
        var part = Assert.Single(scene.MeshParts);
        var positions = part.Submesh.Positions;
        var triangles = part.Submesh.Triangles;
        var storedTexture = part.Submesh.DiffuseTexturePath;
        var worlds = scene.Nodes.Select(static node => node.WorldTransform).ToArray();

        Assert.Empty(NifBrowserService.PreparePreviewFlipbooks(scene, card.Data, card.Info));

        Assert.Same(part, Assert.Single(scene.MeshParts));
        Assert.Same(positions, part.Submesh.Positions);
        Assert.Same(triangles, part.Submesh.Triangles);
        Assert.Equal(worlds, scene.Nodes.Select(static node => node.WorldTransform));
        Assert.Equal(storedTexture, part.Submesh.DiffuseTexturePath);
        Assert.Equal(Tes4FlameCardTestData.ShapeBlock, part.Submesh.SourceBlockIndex);
        var flipbook = Assert.IsType<NifFlipbook>(part.Submesh.Flipbook);
        Assert.Equal(card.FramePaths, flipbook.FramePaths);
        Assert.Equal([0, 1, 2, 0], new[] { 0.0, 0.1, 0.2, 0.3 }
            .Select(clock => flipbook.ResolveFrame(clock, true, -1, 0)));
        Assert.Equal(0, flipbook.ResolveFrame(0.2, false, -1, 0));

        var viewer = BethesdaViewerSceneGlbAdapter.FromGlbScene(scene, "flame",
            BethesdaViewerScenePurpose.RawNif, game: BethesdaGame.Oblivion);
        Assert.Same(flipbook, Assert.Single(viewer.MeshParts).Submesh.Flipbook);
        Assert.Equal(storedTexture, Assert.Single(viewer.MeshParts).Submesh.DiffuseTexturePath);
    }

    [Theory]
    [InlineData(4u, (ushort)0x8)]
    [InlineData(0u, (ushort)0x28)]
    [InlineData(0u, (ushort)0x0)]
    public void RefusedControllerKeepsTheRenderableBaseTexture(uint slot, ushort flags)
    {
        var card = Card(new Tes4FlameCardFlip(slot, flags));
        var scene = Build(card);
        var part = Assert.Single(scene.MeshParts);
        var positions = part.Submesh.Positions;
        var texture = part.Submesh.DiffuseTexturePath;

        Assert.Single(NifBrowserService.PreparePreviewFlipbooks(scene, card.Data, card.Info));

        Assert.Null(part.Submesh.Flipbook);
        Assert.Equal(texture, part.Submesh.DiffuseTexturePath);
        Assert.Same(positions, part.Submesh.Positions);
        Assert.NotEmpty(positions);
    }

    [Fact]
    public void OtherGameDoesNotAcquirePreviewPlayback()
    {
        var card = Card(new Tes4FlameCardFlip());
        var scene = Build(card);
        card.Info.BinaryVersion = 0x14020007;

        Assert.Empty(NifBrowserService.PreparePreviewFlipbooks(scene, card.Data, card.Info));

        Assert.Null(Assert.Single(scene.MeshParts).Submesh.Flipbook);
    }

    [Fact]
    public void ShapeWithoutAFlipbookKeepsItsGeometry()
    {
        var card = Card(null);
        var scene = Build(card);
        var part = Assert.Single(scene.MeshParts);
        var positions = part.Submesh.Positions;

        Assert.Empty(NifBrowserService.PreparePreviewFlipbooks(scene, card.Data, card.Info));

        Assert.Null(part.Submesh.Flipbook);
        Assert.Same(positions, part.Submesh.Positions);
    }

    /// <summary>The native route preserves the node frame through clone, adapter, decode and rigid posing.</summary>
    /// <param name="mode">The two TES4 node-frame billboard modes.</param>
    [Theory]
    [InlineData((ushort)1)]
    [InlineData((ushort)5)]
    public void NativePreviewPreservesBillboardFrameWithoutBakingItsRotation(ushort mode)
    {
        var card = new Tes4FlameCardTestData(0, 0, Vector3.One, billboardMode: mode,
            flip: new Tes4FlameCardFlip(), rootTranslation: new Vector3(10f, 20f, 30f),
            rootScale: 2f, rootTurnedAboutX: true);
        var bytes = CompleteFile(card);
        var original = bytes.ToArray();
        using var directory = CliExeRunner.CreateTempDirectory();
        BethesdaViewerScene viewer;
        using (var service = NifBrowserService.CreateFromDirectory(
                   Directory.CreateDirectory(Path.Combine(directory.Path, "meshes")).FullName, []))
        {
            viewer = Assert.IsType<BethesdaViewerScene>(
                service.BuildViewerSceneWithDiagnostics(bytes, "flame.nif").Scene);
        }

        var part = Assert.Single(viewer.MeshParts);
        var authored = new Matrix4x4(
            2, 0, 0, 0, 0, 0, 2, 0, 0, -2, 0, 0, 10, 20, 30, 1);
        var stripped = Matrix4x4.CreateScale(2f) * Matrix4x4.CreateTranslation(10f, 20f, 30f);
        Assert.True(part.Submesh.IsBillboard);
        Assert.Equal((NifBillboardMode)mode, part.Submesh.BillboardMode);
        MatrixAssert.Equal(authored, part.Submesh.BillboardNodeFrame!.Value);
        MatrixAssert.Equal(stripped, viewer.Nodes[part.NodeIndex!.Value].WorldTransform);
        Assert.Equal(Tes4FlameCardTestData.ShapeBlock, part.Submesh.SourceBlockIndex);
        Assert.Equal(card.FramePaths[0], part.Submesh.DiffuseTexturePath);
        Assert.Equal(2, part.Submesh.Flipbook!.ResolveFrame(0.2, true, -1, 0));
        Assert.Equal(original, bytes);

        var clone = RenderableSubmeshCloner.DeepClone(part.Submesh);
        Assert.True(clone.IsBillboard);
        Assert.Equal(part.Submesh.BillboardMode, clone.BillboardMode);
        Assert.Equal(part.Submesh.BillboardNodeFrame, clone.BillboardNodeFrame);
        Assert.NotSame(part.Submesh.Positions, clone.Positions);
        var decoded = BethesdaViewerSceneDecoder12.Decode(viewer);
        var posed = BethesdaViewerScenePoseMaterializer12.Materialize(decoded);
        Assert.Empty(posed.UnsupportedMeshParts);
        var native = Assert.Single(posed.Mesh.Submeshes);
        Assert.True(native.IsBillboard);
        Assert.Equal((NifBillboardMode)mode, native.BillboardMode);
        MatrixAssert.Equal(authored, native.BillboardNodeFrame!.Value);
        Assert.Equal(new Vector3(8f, 20f, 30f), native.Vertices[0].Position);
        Assert.Equal(new Vector3(12f, 24f, 30f), native.Vertices[2].Position);

        var facing = NifBillboardFacing.ResolveNodeFrameWorld(native.BillboardMode,
            native.BillboardNodeFrame.Value, Matrix4x4.Identity, new Vector3(310f, 320f, 30f), Vector3.Zero);
        var bottom = Vector3.Transform(native.Vertices[0].Position, facing);
        var top = Vector3.Transform(native.Vertices[3].Position, facing);
        Assert.InRange(top.Z - bottom.Z, 3.9999f, 4.0001f);
    }

    /// <summary>Both GLB build entry points retain the authored rotation that native facing strips.</summary>
    [Fact]
    public void GlbBuildRoutesKeepAuthoredBillboardTransforms()
    {
        var card = new Tes4FlameCardTestData(0, 0, Vector3.One, billboardMode: 5,
            rootTranslation: new Vector3(10f, 20f, 30f), rootScale: 2f, rootTurnedAboutX: true);
        var bytes = CompleteFile(card);
        var ordinary = Build(card);
        var part = Assert.Single(ordinary.MeshParts);
        var authored = new Matrix4x4(
            2, 0, 0, 0, 0, 0, 2, 0, 0, -2, 0, 0, 10, 20, 30, 1);
        Assert.False(part.Submesh.IsBillboard);
        Assert.Null(part.Submesh.BillboardNodeFrame);
        MatrixAssert.Equal(authored, ordinary.Nodes[part.NodeIndex!.Value].WorldTransform);
        using var directory = CliExeRunner.CreateTempDirectory();
        using var service = NifBrowserService.CreateFromDirectory(
            Directory.CreateDirectory(Path.Combine(directory.Path, "meshes")).FullName, []);
        var ordinaryViewer = BethesdaViewerSceneGlbAdapter.FromGlbScene(
            ordinary, "flame.nif", BethesdaViewerScenePurpose.RawNif);
        var expected = service.ExportViewerSceneToGlb(ordinaryViewer);
        Assert.Equal(expected, service.BuildGlbWithDiagnostics(bytes, "flame.nif").GlbBytes);
        Assert.Equal(expected, service.BuildExportGlbWithDiagnostics(
            bytes, "flame.nif", static (_, _) => false, TestContext.Current.CancellationToken).GlbBytes);
        Assert.True(Assert.Single(Assert.IsType<BethesdaViewerScene>(
            service.BuildViewerSceneWithDiagnostics(bytes, "flame.nif").Scene).MeshParts).Submesh.IsBillboard);
    }

    /// <summary>Adds the 20.0.0.4 header/footer to the independent fixture's already hand-laid blocks.</summary>
    /// <param name="card">The independent block data and original type identities.</param>
    /// <returns>A complete little-endian TES4 NIF; no production writer is used.</returns>
    private static byte[] CompleteFile(Tes4FlameCardTestData card)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true);
        writer.Write(Encoding.ASCII.GetBytes("Gamebryo File Format, Version 20.0.0.4\n"));
        writer.Write(0x14000004u);
        writer.Write((byte)1);
        writer.Write(11u);
        writer.Write((uint)card.Info.Blocks.Count);
        writer.Write(11u);
        for (var index = 0; index < 3; index++)
        {
            writer.Write((byte)1);
            writer.Write((byte)0);
        }
        var types = card.Info.Blocks.Select(static block => block.TypeName).Distinct().ToArray();
        writer.Write((ushort)types.Length);
        foreach (var type in types)
        {
            writer.Write((uint)type.Length);
            writer.Write(Encoding.ASCII.GetBytes(type));
        }
        foreach (var block in card.Info.Blocks)
        {
            writer.Write((ushort)Array.IndexOf(types, block.TypeName));
        }
        writer.Write(0u); // No groups; this stream has no block sizes or header string table.
        writer.Write(card.Data);
        writer.Write(1u); // One footer root.
        writer.Write(0);
        writer.Flush();
        return stream.ToArray();
    }

    private static Tes4FlameCardTestData Card(Tes4FlameCardFlip? flip) =>
        new(0, 0, Vector3.One, flip: flip);

    private static GlbScene Build(Tes4FlameCardTestData card) =>
        Assert.IsType<GlbScene>(NifExportSceneBuilder.Build(card.Data, card.Info, "flame"));
}
