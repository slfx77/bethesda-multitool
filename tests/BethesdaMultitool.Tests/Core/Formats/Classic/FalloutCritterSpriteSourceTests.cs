using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Media.Sprite;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     A Fallout critter in the actor view: every animation file as a clip, the six FRM directions in the game's order,
///     each direction its own art (direction d holds palette index d + 1 and only index 3 is lit, so only the
///     south-east run is red), opening on the unarmed stand facing south-east.
/// </summary>
public sealed class FalloutCritterSpriteSourceTests : IDisposable
{
    private const string Key = "0x01000002";

    private static readonly byte[] Red = [255, 0, 0, 255];

    private static readonly string[] StandAndWalk = ["Stand (aa)", "Walk (ab)"];

    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("bmt-critter-sprites-");

    [Fact]
    public void ListsEachAnimationAndPlaysEveryDirectionAtTheFilesRate()
    {
        var art = FalloutCritterFrmFixture.WriteInstall(_root.FullName, BethesdaGame.Fallout2, "reserv", "wrong", "rat");
        File.WriteAllBytes(Path.Combine(art, "rataa.frm"), FalloutCritterFrmFixture.SixDirections(2, 0, 0));
        File.WriteAllBytes(Path.Combine(art, "ratab.frm"), FalloutCritterFrmFixture.SixDirections(3, 15, 2));
        using var pictures = new FalloutCritterPictures(BethesdaGame.Fallout2, _root.FullName);
        var token = TestContext.Current.CancellationToken;

        var source = FalloutCritterSpriteSource.Open(pictures, Key, token);

        var catalog = source.Catalog;
        Assert.Equal(StandAndWalk, catalog.Clips.Select(static clip => clip.Label));
        Assert.Equal((0, 2), (catalog.DefaultClip, catalog.DefaultDirection));
        Assert.Equal("South-east", catalog.Directions[catalog.DefaultDirection].Label);
        Assert.Null(catalog.VariantHeading);
        var stand = source.LoadClip(0, token);
        Assert.Same(catalog.Clips[0], stand.Entry);
        Assert.Equal(6, stand.Runs.Count);
        Assert.All(stand.Runs, static run => Assert.Equal(2, run!.Frames.Count));
        Assert.Equal(Red, stand.Runs[2]!.Frames[0].Rgba);
        Assert.NotEqual(Red, stand.Runs[0]!.Frames[0].Rgba);
        Assert.Equal(SpriteAnimation.FalloutRate(0), stand.Runs[2]!.Rate);
        Assert.Equal("RATAA.FRM", stand.Runs[2]!.Source);

        var walk = source.LoadClip(1, token);
        Assert.Equal(SpriteAnimation.FalloutRate(15), walk.Runs[0]!.Rate);
        Assert.Equal(2, walk.ActionFrame);
        Assert.Equal(3, walk.Runs[5]!.Frames.Count);
    }

    [Fact]
    public void SplitDeathTakesEachDirectionsOwnFileAndFallsBackToFr0()
    {
        var art = FalloutCritterFrmFixture.WriteInstall(_root.FullName, BethesdaGame.Fallout1, "reserv", "wrong", "rat");
        File.WriteAllBytes(Path.Combine(art, "ratba.fr0"), FalloutCritterFrmFixture.OneDirection(1));
        File.WriteAllBytes(Path.Combine(art, "ratba.fr2"), FalloutCritterFrmFixture.OneDirection(3));
        using var pictures = new FalloutCritterPictures(BethesdaGame.Fallout1, _root.FullName);
        var token = TestContext.Current.CancellationToken;

        var source = FalloutCritterSpriteSource.Open(pictures, Key, token);

        var entry = Assert.Single(source.Catalog.Clips);
        Assert.Equal("Fall back (ba)", entry.Label);
        // No stand exists, so the view opens on the first clip, still facing south-east.
        Assert.Equal((0, 2), (source.Catalog.DefaultClip, source.Catalog.DefaultDirection));
        var clip = source.LoadClip(0, token);
        Assert.Equal(Red, clip.Runs[2]!.Frames[0].Rgba);
        Assert.Equal("RATBA.FR2", clip.Runs[2]!.Source);
        Assert.Equal("RATBA.FR0", clip.Runs[1]!.Source);
        Assert.NotEqual(Red, clip.Runs[1]!.Frames[0].Rgba);
    }

    [Fact]
    public void AWeaponThatChangesAFileIsAVariant()
    {
        var art = FalloutCritterFrmFixture.WriteInstall(_root.FullName, BethesdaGame.Fallout2, "reserv", "wrong", "rat");
        File.WriteAllBytes(Path.Combine(art, "rataa.frm"), FalloutCritterFrmFixture.SixDirections(1, 0, 0));
        File.WriteAllBytes(Path.Combine(art, "ratda.frm"), FalloutCritterFrmFixture.SixDirections(1, 0, 0));
        using var pictures = new FalloutCritterPictures(BethesdaGame.Fallout2, _root.FullName);

        var catalog = FalloutCritterSpriteSource.Open(pictures, Key, TestContext.Current.CancellationToken).Catalog;

        Assert.Equal("Weapon", catalog.VariantHeading);
        Assert.Equal(2, catalog.Variants.Count);
        Assert.Equal("Unarmed", catalog.Variants[0]);
        Assert.Equal("Weapon code 1 (d)", catalog.Variants[1]);
        Assert.Equal(1, catalog.Clips[1].Variant);
        Assert.Equal("Stand (da)", catalog.Clips[1].Label);
    }

    [Fact]
    public void ACritterWithoutArtHasAnEmptyCatalogThatSaysSo()
    {
        FalloutCritterFrmFixture.WriteInstall(_root.FullName, BethesdaGame.Fallout2, "reserv", "wrong", "rat");
        using var pictures = new FalloutCritterPictures(BethesdaGame.Fallout2, _root.FullName);

        var catalog = FalloutCritterSpriteSource.Open(pictures, Key, TestContext.Current.CancellationToken).Catalog;

        Assert.Empty(catalog.Clips);
        Assert.Equal(-1, catalog.DefaultClip);
        Assert.Contains(Key, Assert.Single(catalog.Notes), StringComparison.Ordinal);
    }

    public void Dispose() => _root.Delete(recursive: true);
}
