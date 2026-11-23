using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling.Starfield;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

public sealed class StarfieldMeshPreviewSourceTests
{
    [Theory]
    [InlineData("Starfield - Meshes01.ba2", true)]
    [InlineData("SFBGS008 - Main.ba2", true)]
    [InlineData("ShatteredSpace - Main01.ba2", true)]
    [InlineData("Fallout4 - Meshes.ba2", false)]
    [InlineData("SFBGSxyz - Main.ba2", false)]
    public void DetachedArchiveIdentificationPreservesOtherGames(string file, bool expected)
    {
        using var temporary = new CliExeRunner.TempDirectory();
        Assert.Equal(expected, StarfieldMeshPreviewSource.RecognizesSource(Path.Combine(temporary.Path, file)));
    }

    [Fact]
    public void OnlyGeometryInAQualifiedTreeIsOfferedToThePreviewAndTile()
    {
        using var fs = new FakeGameFileSystem((@"geometries\sample.MESH", 1), (@"misc\sample.mesh", 1));
        var known = AssetTreeBuilder.Build(fs, "Starfield", starfieldGeometry: true);
        var unknown = AssetTreeBuilder.Build(fs, "other");
        Assert.True(StarfieldMeshPreviewSource.IsCandidate(known.Children[0].Children[0]));
        Assert.Equal(AssetNodeKind.Raw, known.Children[1].Children[0].Kind);
        Assert.Equal(AssetNodeKind.Raw, unknown.Children[0].Children[0].Kind);
    }

    [Fact]
    public void SelectedGeometryUsesPrimaryTrianglesAndItsTileTracksTheReadContent()
    {
        using var directory = new CliExeRunner.TempDirectory();
        var geometry = Directory.CreateDirectory(Path.Combine(directory.Path, "geometries"));
        var path = Path.Combine(geometry.FullName, "sample.mesh");
        var builder = StarfieldMeshTestBuilder.Quad();
        File.WriteAllBytes(path, builder.Build());
        using var session = new AssetBrowseSession(new LooseFileSystem(directory.Path), "Data", directory.Path,
            sniffContent: false, starfieldGeometry: true);
        var node = Assert.Single(Assert.Single(session.Root.Children).Children);
        var token = TestContext.Current.CancellationToken;
        var scene = StarfieldMeshPreviewSource.Load(session, node, token);
        Assert.Equal(BethesdaGame.Starfield, scene.Game);
        Assert.Equal(BethesdaViewerScenePurpose.StandaloneGeometry, scene.Purpose);
        Assert.True(scene.Bounds!.Value.IsFinite);
        var part = Assert.Single(scene.MeshParts);
        Assert.Equal(builder.Indices, part.Submesh.Triangles);
        Assert.Null(part.Submesh.VertexColors);
        Assert.Empty(scene.TextureSourcePaths);
        Assert.Empty(scene.AnimationClips);
        var firstRead = StarfieldMeshPreviewSource.Read(session, node, token);
        var key = StarfieldMeshPreviewSource.TileKey(session, node, firstRead, 96, 1, Guid.Empty);
        Assert.NotNull(key);
        builder.Scale *= 2;
        File.WriteAllBytes(path, builder.Build());
        var changedRead = StarfieldMeshPreviewSource.Read(session, node, token);
        Assert.NotEqual(key, StarfieldMeshPreviewSource.TileKey(session, node, changedRead, 96, 1, Guid.Empty));

        File.WriteAllBytes(path, [0, 1, 2]);
        Assert.Throws<InvalidDataException>(() => StarfieldMeshPreviewSource.Load(session, node, token));
        Assert.Throws<OperationCanceledException>(() =>
            StarfieldMeshPreviewSource.Load(session, node, new CancellationToken(true)));
    }

    [Fact]
    public void AdmissionRejectsOversizeAndForeignSelectionsBeforeDecoding()
    {
        const string path = @"geometries\large.mesh";
        using var session = new AssetBrowseSession(new FakeGameFileSystem((path, 1L + StarfieldMeshModelReader.MaximumSourceBytes)),
            "Starfield", "Data", sniffContent: false, starfieldGeometry: true);
        var node = Assert.Single(Assert.Single(session.Root.Children).Children);
        Assert.Throws<InvalidDataException>(() => StarfieldMeshPreviewSource.Load(session, node, TestContext.Current.CancellationToken));
        var foreign = new AssetNode(node.Name, path, AssetNodeKind.Model, 1);
        Assert.Throws<ArgumentException>(() => StarfieldMeshPreviewSource.Load(session, foreign, TestContext.Current.CancellationToken));
    }
}
