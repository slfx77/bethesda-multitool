using BethesdaMultitool.Core.Formats.Classic;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     The still pictures of the Travels games in the actor view: Oblivion mobile's four facings are one clip's
///     directions; Stormhold's and Dawnstar's near, middle and far pictures, which are distances, are clips of their own.
/// </summary>
public sealed class ClassicPictureSetSpriteSourceTests
{
    private static readonly byte[] Pixel = [1, 2, 3, 255];

    private static readonly string[] FacingNames = ["Facing 1", "Facing 2, up-right", "Facing 3", "Facing 4"];

    private static readonly string[] DistanceNames = ["Near: the cell straight ahead", "Middle slots"];

    [Fact]
    public void FacingsAreTheDirectionsOfOneStandingClip()
    {
        ClassicActorFrame[] frames =
        [
            Drawn("facing1", FacingNames[0]),
            Drawn("facing2", FacingNames[1]),
            new("facing3", FacingNames[2], null, 0, 0, 0, "Facing 3 has no picture."),
            Drawn("facing4", FacingNames[3])
        ];

        var source = ClassicPictureSetSpriteSource.From(new ClassicActorPictureSet(frames, "Orc, four facings", "drawn"));

        var clip = Assert.Single(source.Catalog.Clips);
        Assert.Equal("Standing", clip.Label);
        Assert.Equal(FacingNames, source.Catalog.Directions.Select(static direction => direction.Label));
        var loaded = source.LoadClip(0, TestContext.Current.CancellationToken);
        Assert.Null(loaded.Runs[2]);
        Assert.Equal(Pixel, Assert.Single(loaded.Runs[3]!.Frames).Rgba);
        Assert.Contains("Facing 3 has no picture.", source.Catalog.Notes);
    }

    [Fact]
    public void DistancesAreClipsOfTheirOwn()
    {
        ClassicActorFrame[] frames =
        [
            Drawn("near", DistanceNames[0]),
            Drawn("mid", DistanceNames[1]),
            new("far", "Far slots", null, 0, 0, 0, "The far picture is not drawn.")
        ];

        var source = ClassicPictureSetSpriteSource.From(new ClassicActorPictureSet(frames, "Rat", "partly drawn"));

        Assert.Equal(DistanceNames, source.Catalog.Clips.Select(static clip => clip.Label));
        Assert.Equal("As drawn", Assert.Single(source.Catalog.Directions).Label);
        var middle = source.LoadClip(1, TestContext.Current.CancellationToken);
        Assert.Equal(Pixel, Assert.Single(middle.Runs[0]!.Frames).Rgba);
    }

    [Fact]
    public void NothingDrawnIsAnEmptyCatalogWithItsReason()
    {
        ClassicActorFrame[] frames = [new("near", "Near", null, 0, 0, 0, "The install has no picture.")];

        var source = ClassicPictureSetSpriteSource.From(new ClassicActorPictureSet(frames, "", "not drawn"));

        Assert.Empty(source.Catalog.Clips);
        Assert.Contains("The install has no picture.", Assert.Single(source.Catalog.Notes), StringComparison.Ordinal);
    }

    private static ClassicActorFrame Drawn(string key, string name) => new(key, name, Pixel, 1, 1, 0, null);
}
