using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Vfs;
using Slfx77.Multitool.Core.Media;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     The gallery admits movies: <see cref="AssetThumbnailSource.CanRender" /> takes every movie this build plays
///     and renders its poster, while <see cref="AssetThumbnailSource.IsPicture" /> keeps the image decoders and
///     the image preview to textures and sprites.
/// </summary>
public sealed class AssetThumbnailSourceVideoTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("bmt-thumb-video-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    /// <summary>Every playable movie name is a thumbnail kind but not a picture, and the image preview loads none.</summary>
    [Theory]
    [InlineData("intro.flc")]
    [InlineData("MAGE.CEL")]
    [InlineData("ANIM0000.VID")]
    [InlineData("intro.bik")]
    [InlineData("logo.mve")]
    [InlineData("Scene3.smk")]
    public void MoviesAreThumbnailKindsButNotPictures(string name)
    {
        Write(name, VideoPosterFixtures.Flic(4, 10));
        using var session = Open();
        var node = Node(session, name);

        Assert.Equal(AssetNodeKind.Video, node.Kind);
        Assert.True(AssetThumbnailSource.CanRender(node));
        Assert.False(AssetThumbnailSource.IsPicture(node));
        Assert.Null(AssetImagePreviewSource.TryLoad(session, node, TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     The gallery path renders a movie's poster: frame 4 of the 40-frame fixture, scaled to the cell, and
    ///     describes the movie at its stored size with every frame.
    /// </summary>
    [Fact]
    public void TryRenderReturnsThePosterAndDescribesTheMovie()
    {
        Write("MOVIE.FLC", VideoPosterFixtures.Flic(40, 10));
        using var session = Open();

        var thumbnail = AssetThumbnailSource.TryRender(session, Node(session, "MOVIE.FLC"), 4, null, 1,
            TestContext.Current.CancellationToken, out var info);

        Assert.True(thumbnail.HasValue);
        Assert.Equal((4, 2), (thumbnail.Value.Width, thumbnail.Value.Height));
        Assert.Equal(VideoPosterFixtures.SolidRgba(4, 8), thumbnail.Value.Rgba);
        Assert.Equal(new AssetImageInfo(2, 1, 40), info);
    }

    /// <summary>The full result carries the movie's metadata for the tile; a picture carries none.</summary>
    [Fact]
    public void RenderCarriesMovieMetadataAndPicturesCarryNone()
    {
        Write("MOVIE.FLC", VideoPosterFixtures.Flic(40, 10));
        Write("COLOR.PAL", new byte[768]);
        using var session = Open();

        var movie = AssetThumbnailSource.Render(session, Node(session, "MOVIE.FLC"), 4, null, null, 1,
            TestContext.Current.CancellationToken);

        Assert.Equal(new MediaFileMetadata(TimeSpan.FromMilliseconds(400), 0, 1, 2, 1), movie.Media);
        Assert.Null(movie.Diagnostic);
        Assert.Same(AssetThumbnailResult.None, AssetThumbnailSource.Render(session, Node(session, "COLOR.PAL"), 4,
            null, null, 1, TestContext.Current.CancellationToken));
    }

    private void Write(string name, byte[] bytes) => File.WriteAllBytes(Path.Combine(_root, name), bytes);

    private AssetBrowseSession Open()
    {
        var fileSystem = new LooseFileSystem(_root);
        return new AssetBrowseSession(fileSystem, "fixture", _root, AssetTreeBuilder.Build(fileSystem, "fixture"));
    }

    private static AssetNode Node(AssetBrowseSession session, string name) =>
        Assert.Single(session.Root.Children, node => node.Name == name);
}
