using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Bsa;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>Exercises the actual Assets NIF route with independent geometry and source-lifetime controls.</summary>
public sealed class AssetNifPreviewSourceTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("bmt-assets-nif-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void LooseAndArchiveModelsProduceOwnedNativeGeometry(bool bigEndian, bool archived)
    {
        var dataRoot = Directory.CreateDirectory(Path.Combine(_root, "Data")).FullName;
        var bytes = Triangle(bigEndian);
        string source;
        if (archived)
        {
            source = Path.Combine(dataRoot, "Meshes.bsa");
            using var writer = new BsaWriter();
            writer.AddFile(@"meshes\triangle.nif", bytes);
            writer.Write(source);
        }
        else
        {
            source = Directory.CreateDirectory(Path.Combine(dataRoot, "meshes")).FullName;
            File.WriteAllBytes(Path.Combine(source, "triangle.nif"), bytes);
        }

        BethesdaViewerScene scene;
        using (var session = archived ? AssetBrowseSession.OpenArchive(source) : AssetBrowseSession.OpenFolder(source))
        {
            var node = archived ? Assert.Single(Assert.Single(session.Root.Children).Children)
                : Assert.Single(session.Root.Children);
            var prepared = AssetNifPreviewSource.Load(session, node, TestContext.Current.CancellationToken,
                out var primaryHash, out var selectedSource);
            scene = Assert.IsType<BethesdaViewerScene>(prepared.Scene);
            Assert.NotNull(prepared.PreparationSha256);
            Assert.Equal(64, prepared.PreparationSha256.Length);
            Assert.Equal(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes)), primaryHash);
            Assert.Equal(source, selectedSource);
            Assert.True(prepared.ExternalGeometry.IsComplete);
            Assert.True(AssetNifPreviewSource.IsCandidate(node));
        }
        // The service and browse filesystem have retired; no archive handle is needed for these arrays.
        Assert.Equal(BethesdaViewerScenePurpose.RawNif, scene.Purpose);
        var part = Assert.Single(scene.MeshParts);
        Assert.Equal([0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f], part.Submesh.Positions);
        Assert.Equal([0, 1, 2], part.Submesh.Triangles.Select(static index => (int)index));
    }

    [Fact]
    public void ReplacementBytesAreReadInsteadOfCatalogMetadata()
    {
        var path = Path.Combine(_root, "triangle.nif");
        File.WriteAllBytes(path, Triangle(false));
        using var session = AssetBrowseSession.OpenFolder(_root);
        var node = Assert.Single(session.Root.Children);
        File.WriteAllBytes(path, "not a NIF"u8.ToArray());
        Assert.Throws<InvalidDataException>(() => AssetNifPreviewSource.Load(session, node,
            TestContext.Current.CancellationToken));
    }

    [Fact]
    public void ForeignOccurrenceCannotReadAnotherSource()
    {
        var path = Path.Combine(_root, "triangle.nif");
        File.WriteAllBytes(path, Triangle(false));
        using var first = AssetBrowseSession.OpenFolder(_root);
        using var second = AssetBrowseSession.OpenFolder(_root);
        Assert.Throws<ArgumentException>(() => AssetNifPreviewSource.Load(second, Assert.Single(first.Root.Children),
            TestContext.Current.CancellationToken));
    }

    [Fact]
    public void CancellationPrecedesAnySourceAccess()
    {
        File.WriteAllBytes(Path.Combine(_root, "triangle.nif"), Triangle(false));
        var session = AssetBrowseSession.OpenFolder(_root);
        var node = Assert.Single(session.Root.Children);
        session.Dispose();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => AssetNifPreviewSource.Load(session, node, cancellation.Token));
    }

    [Fact]
    public void OversizedInputIsRefusedBeforeAllocation()
    {
        using (var file = File.Create(Path.Combine(_root, "oversized.nif")))
            file.SetLength(AssetNifPreviewSource.MaximumSourceBytes + 1L);
        using var session = AssetBrowseSession.OpenFolder(_root);
        var failure = Assert.Throws<InvalidDataException>(() => AssetNifPreviewSource.Load(session,
            Assert.Single(session.Root.Children), TestContext.Current.CancellationToken));
        Assert.Contains("64 MiB", failure.Message);
    }

    /// <summary>One independently laid-out FNV triangle; the test never round-trips an export as its oracle.</summary>
    internal static byte[] Triangle(bool bigEndian, string? texturePath = null)
    {
        var builder = new NifTestFileBuilder(bigEndian, 34);
        var rootName = builder.AddString("Root");
        var shapeName = builder.AddString("Triangle");
        var textureName = texturePath is null ? -1 : builder.AddString(texturePath);
        builder.AddBlock("NiNode", writer => NifTestBlockLayouts.Node(writer, 34, rootName, [1]));
        builder.AddBlock("NiTriShape", writer =>
            NifTestBlockLayouts.GeometryShape(writer, 34, shapeName, 2, properties: [3]));
        builder.AddBlock("NiTriShapeData", writer =>
        {
            NifTestBlockLayouts.GeometryData(writer, new NifTestGeometryStreams
            {
                Vertices = [0, 0, 0, 1, 0, 0, 0, 1, 0],
                Normals = [0, 0, 1, 0, 0, 1, 0, 0, 1],
                Uvs = texturePath is null ? null : [0, 0, 1, 0, 0, 1]
            });
            NifTestBlockLayouts.TriShapeDataTail(writer, [0, 1, 2]);
        });
        builder.AddBlock("NiTexturingProperty", writer =>
            NifTestBlockLayouts.TexturingProperty(writer, applyMode: 2,
                baseMap: texturePath is null ? null : map => NifTestBlockLayouts.TexDesc(map, 4)));
        if (texturePath is not null)
            builder.AddBlock("NiSourceTexture", writer => NifTestBlockLayouts.SourceTexture(writer, textureName));
        return builder.Build();
    }
}
