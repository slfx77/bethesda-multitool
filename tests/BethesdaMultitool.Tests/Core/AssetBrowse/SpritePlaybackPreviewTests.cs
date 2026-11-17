using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Media.Sprite;
using BethesdaMultitool.Tests.Core.Media.Sprite;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     The animation reaches the image pane: a loose folder holding the synthetic FRM and a COLOR.PAL, opened as the
///     Assets browser opens it, previews with the decoder's sequences and rate. Near miss: AssetImageDecoding or
///     AssetImagePreviewSource dropping the animation between the pipeline and the pane.
/// </summary>
public sealed class SpritePlaybackPreviewTests : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("bmt-sprite-playback-");

    /// <inheritdoc />
    public void Dispose()
    {
        _folder.Delete(recursive: true);
    }

    /// <summary>
    ///     The preview carries both direction runs and the FRM's own 12 frames per second, waited as the game waits it
    ///     (83 ms; re-pinned by SPRITE-RATES).
    /// </summary>
    [Fact]
    public void ThePreviewCarriesTheDecodersAnimation()
    {
        File.WriteAllBytes(Path.Combine(_folder.FullName, SpriteAnimationFixtures.FrmName),
            SpriteAnimationFixtures.Frm(12));
        File.WriteAllBytes(Path.Combine(_folder.FullName, "COLOR.PAL"), SpriteAnimationFixtures.ColorPal());
        using var session = AssetBrowseSession.OpenFolder(_folder.FullName);
        var node = session.Root.Children.Single(static child =>
            child.Name.Equals(SpriteAnimationFixtures.FrmName, StringComparison.OrdinalIgnoreCase));

        var preview = AssetImagePreviewSource.TryLoad(session, node, TestContext.Current.CancellationToken);

        Assert.NotNull(preview);
        Assert.Equal(6, preview.Frames.Count);
        var animation = preview.Animation;
        Assert.NotNull(animation);
        Assert.Equal(2, animation.Sequences.Count(static sequence => sequence.Frames.Count > 1));
        Assert.Equal(new SpriteFrameRate(12, 83, SpriteRateSource.Stored, 0, 830_000), animation.Rate);
        Assert.Equal(SpriteFramePlacement.BottomCenter, animation.Placement);
    }
}
