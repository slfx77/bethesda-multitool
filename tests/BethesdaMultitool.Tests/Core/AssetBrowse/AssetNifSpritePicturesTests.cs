using System.Buffers.Binary;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Esm.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     The Assets preview's sprite pictures (AssetNifSpritePictures): the names Model Tools wrote, the chosen file deleted
///     only when four views were written beside it, and real renders of an independently laid-out NIF through the
///     preview's own read and reader.
/// </summary>
public sealed class AssetNifSpritePicturesTests : IDisposable
{
    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private readonly string _root = Directory.CreateTempSubdirectory("bmt-assets-sprites-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    /// <summary>
    ///     One view is written under the chosen name; four are written beside it as the chosen stem with each view's
    ///     suffix. Near miss: a single front view written as "sign_.png" or the four views named after the model rather
    ///     than the chosen file.
    /// </summary>
    [Fact]
    public void ViewsAreNamedAsModelToolsNamedThem()
    {
        var folder = Path.Combine(_root, "shots");
        var chosen = Path.Combine(folder, "sign.png");

        Assert.Equal(new[] { chosen },
            AssetNifSpritePictures.PathsFor(chosen, AssetSpriteViews.ToCamera(AssetSpriteViewSet.Front, 30)));
        Assert.Equal(Names(folder, "sign_front", "sign_back", "sign_left", "sign_right"),
            AssetNifSpritePictures.PathsFor(chosen, AssetSpriteViews.ToCamera(AssetSpriteViewSet.FrontBackLeftRight, 30)));
        Assert.Equal(Names(folder, "sign_ne", "sign_nw", "sign_sw", "sign_se"),
            AssetNifSpritePictures.PathsFor(chosen, AssetSpriteViews.ToCamera(AssetSpriteViewSet.Isometric, 30)));
        Assert.Equal(Names(folder, "sign_tri_ne", "sign_tri_nw", "sign_tri_sw", "sign_tri_se"),
            AssetNifSpritePictures.PathsFor(chosen, AssetSpriteViews.ToCamera(AssetSpriteViewSet.Trimetric, 30)));
        Assert.Equal(chosen, AssetNifSpritePictures.ViewPath(chosen, "_ne", 1));
    }

    /// <summary>
    ///     The chosen file goes only when several views were written beside it; one view keeps it, as it holds that view,
    ///     and a file already gone is no failure. Near miss: the single front picture deleted after it was written.
    /// </summary>
    [Fact]
    public void ThePlaceholderIsDeletedOnlyForSeveralViews()
    {
        var chosen = Path.Combine(_root, "chosen.png");
        File.WriteAllBytes(chosen, []);

        AssetNifSpritePictures.DeleteMultiViewPlaceholder(chosen, 1);
        Assert.True(File.Exists(chosen));
        AssetNifSpritePictures.DeleteMultiViewPlaceholder(chosen, 4);
        Assert.False(File.Exists(chosen));
        AssetNifSpritePictures.DeleteMultiViewPlaceholder(chosen, 4);

        File.WriteAllBytes(chosen, PngSignature);
        AssetNifSpritePictures.DeleteMultiViewPlaceholder(chosen, 4);
        Assert.Equal(PngSignature, File.ReadAllBytes(chosen));
    }

    /// <summary>
    ///     The front view of a loose NIF is drawn and written under the chosen name, its longest edge the chosen size, and
    ///     the chosen file the picker created is kept. Near miss: nothing written because the reader was opened on the
    ///     wrong route.
    /// </summary>
    [Fact]
    public async Task TheFrontViewIsWrittenUnderTheChosenName()
    {
        using var session = AssetBrowseSession.OpenFolder(Source());
        var node = Assert.Single(session.Root.Children);
        var chosen = Placeholder("triangle.png");

        var written = await AssetNifSpritePictures.RenderAsync(session, node, chosen, 64,
            AssetSpriteViews.ToCamera(AssetSpriteViewSet.Front, 30), null, TestContext.Current.CancellationToken);

        Assert.Equal(new[] { chosen }, written);
        AssertPicture(chosen, 64);
    }

    /// <summary>
    ///     Four isometric views of a loose NIF are written beside the chosen file, which is then deleted. Near miss: the
    ///     empty file the picker created left beside the four pictures.
    /// </summary>
    [Fact]
    public async Task FourIsometricViewsReplaceTheChosenFile()
    {
        using var session = AssetBrowseSession.OpenFolder(Source());
        var node = Assert.Single(session.Root.Children);
        var chosen = Placeholder("triangle.png");
        var camera = AssetSpriteViews.ToCamera(AssetSpriteViewSet.Isometric, 30);

        var written = await AssetNifSpritePictures.RenderAsync(session, node, chosen, 64, camera, null,
            TestContext.Current.CancellationToken);

        Assert.Equal(AssetNifSpritePictures.PathsFor(chosen, camera), written);
        Assert.Equal(4, written.Count);
        foreach (var path in written)
        {
            AssertPicture(path, 64);
        }

        Assert.False(File.Exists(chosen));
    }

    /// <summary>
    ///     A mesh recovered from a memory dump is a preview candidate but has no NIF to draw: it is no sprite candidate and
    ///     its render is refused before any read. Near miss: the recovered GLB bytes handed to the NIF renderer.
    /// </summary>
    [Fact]
    public async Task ARecoveredRuntimeMeshIsNoSpriteCandidate()
    {
        var token = TestContext.Current.CancellationToken;
        var dump = Path.Combine(_root, "capture.dmp");
        File.WriteAllBytes(dump, [.. "MDMP"u8, .. new byte[60]]);
        var captured = new ExtractedMesh
        {
            VertexCount = 3, Vertices = [0, 0, 0, 1, 0, 0, 0, 1, 0], TriangleIndices = [0, 1, 2]
        };
        var analysis = new AnalysisResult { FilePath = dump, FileSize = 64, RuntimeMeshes = [captured] };
        await using var source = BethesdaBrowseSource.Open(ExploreSourcePlanner.Create(dump), dumpAnalysis: analysis);
        var tree = await source.Session.EnsureTreeAsync(token);
        var node = Assert.Single(DumpAssetBrowseTests.Leaves(tree), static n => n.IsRecoveredRuntimeMesh);

        Assert.True(AssetNifPreviewSource.IsCandidate(node));
        Assert.False(AssetNifSpritePictures.IsCandidate(node));
        await Assert.ThrowsAsync<ArgumentException>(() => AssetNifSpritePictures.RenderAsync(source.Session, node,
            Path.Combine(_root, "mesh.png"), 64, AssetSpriteViews.ToCamera(AssetSpriteViewSet.Front, 0), null, token));
    }

    /// <summary>A loose folder holding the one triangle NIF.</summary>
    private string Source()
    {
        var folder = Directory.CreateDirectory(Path.Combine(_root, "meshes")).FullName;
        // A declared texture exercises the sprite renderer's flat fallback when its file is missing.
        File.WriteAllBytes(Path.Combine(folder, "triangle.nif"),
            AssetNifPreviewSourceTests.Triangle(false, @"textures\triangle.dds"));
        return folder;
    }

    /// <summary>The empty file a save picker creates for the chosen name.</summary>
    private string Placeholder(string name)
    {
        var folder = Directory.CreateDirectory(Path.Combine(_root, "shots")).FullName;
        var path = Path.Combine(folder, name);
        File.WriteAllBytes(path, []);
        return path;
    }

    /// <summary>The paths of the given stems as PNGs in a folder.</summary>
    private static string[] Names(string folder, params string[] stems) =>
        stems.Select(stem => Path.Combine(folder, stem + ".png")).ToArray();

    /// <summary>A PNG whose longest edge is the chosen size, read from its header.</summary>
    private static void AssertPicture(string path, int size)
    {
        var bytes = File.ReadAllBytes(path);
        Assert.True(bytes.Length > 24);
        Assert.Equal(PngSignature, bytes[..8]);
        var width = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16, 4));
        var height = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20, 4));
        Assert.Equal(size, Math.Max(width, height));
    }
}
