using BethesdaMultitool.Core.Formats.Travels.View;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.View;

/// <summary>The checks of a game's picture set (TRAVELS-3D S6 2.1), on Stormhold's two pictures unless named.</summary>
public sealed class TravelsViewPicturesTests
{
    /// <summary>
    ///     Every specified picture is taken, and the indexer gives each name the picture whose blue byte is that name's tag.
    ///     Control: an indexer that returns one picture for every name.
    /// </summary>
    /// <param name="dawnstar">The game.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Constructor_TakesEverySpecifiedPicture(bool dawnstar)
    {
        var game = TravelsViewGame.Stormhold;
        if (dawnstar)
        {
            game = TravelsViewGame.Dawnstar;
        }

        var pictures = TravelsViewTestPictures.For(game);
        Assert.Same(game, pictures.Game);
        foreach (var spec in game.Pictures)
        {
            var picture = pictures[spec.Name];
            Assert.Equal(spec.Name, picture.Name);
            Assert.Equal(spec.Width, picture.Width);
            Assert.Equal(spec.Height, picture.Height);
            Assert.Equal(TravelsViewTestPictures.Tag(game, spec.Name), picture.Rgba[2]);
        }
    }

    /// <summary>
    ///     A sheet of 143 x 176 or 144 x 175 is refused with the size it has and the size the game fits. Control: a check
    ///     on the width only passes 144 x 175.
    /// </summary>
    [Fact]
    public void AnotherSize_IsRefused()
    {
        var narrow = Assert.Throws<InvalidDataException>(() => new TravelsViewPictures(TravelsViewGame.Stormhold,
            [Floor(), TravelsViewTestPictures.Picture("newwallsnok.png", 143, 176, 21, true)]));
        Assert.Equal("newwallsnok.png is 143 x 176 pixels; Stormhold draws its view from a 144 x 176 picture.",
            narrow.Message);
        var low = Assert.Throws<InvalidDataException>(() => new TravelsViewPictures(TravelsViewGame.Stormhold,
            [Floor(), TravelsViewTestPictures.Picture("newwallsnok.png", 144, 175, 21, true)]));
        Assert.Equal("newwallsnok.png is 144 x 175 pixels; Stormhold draws its view from a 144 x 176 picture.",
            low.Message);
    }

    /// <summary>
    ///     A pixel of alpha 128 at (2, 3) of the sheet is refused, with its position. Control: a check for alpha 0 only
    ///     accepts it.
    /// </summary>
    [Fact]
    public void PartlyTransparent_IsRefused()
    {
        var rgba = TravelsViewTestPictures.Picture("newwallsnok.png", 144, 176, 21, true).Rgba.ToArray();
        rgba[4 * (3 * 144 + 2) + 3] = 128;
        var sheet = new TravelsPicture("newwallsnok.png", 144, 176, rgba);
        var error = Assert.Throws<InvalidDataException>(
            () => new TravelsViewPictures(TravelsViewGame.Stormhold, [Floor(), sheet]));
        Assert.Equal(
            "newwallsnok.png has a partly transparent pixel at (2, 3); Stormhold's view pictures are opaque or fully " +
            "transparent, pixel by pixel.", error.Message);
    }

    /// <summary>
    ///     A floor with a transparent pixel is refused at the first one, (3, 0). Control: the floor check left out, the
    ///     constructor accepts the floor.
    /// </summary>
    [Fact]
    public void ATransparentFloor_IsRefused()
    {
        var floor = TravelsViewTestPictures.Picture("floor3.png", 36, 210, 20, true);
        var error = Assert.Throws<InvalidDataException>(() => new TravelsViewPictures(TravelsViewGame.Stormhold,
            [floor, TravelsViewTestPictures.Picture("newwallsnok.png", 144, 176, 21, true)]));
        Assert.Equal("floor3.png has a transparent pixel at (3, 0); Stormhold draws its floor picture opaque.",
            error.Message);
    }

    /// <summary>
    ///     A foreign name, a name given twice and a missing name are refused at construction. Control: a constructor that
    ///     keeps what it is given and fails only in the indexer (no exception at construction).
    /// </summary>
    [Fact]
    public void AMissingOrForeignName_IsRefused()
    {
        var sheet = TravelsViewTestPictures.Picture("newwallsnok.png", 144, 176, 21, true);
        var foreign = Assert.Throws<ArgumentException>(() => new TravelsViewPictures(TravelsViewGame.Stormhold,
            [Floor(), sheet, TravelsViewTestPictures.Picture("icon.png", 4, 4, 1, false)]));
        Assert.Contains("Stormhold's view takes floor3.png, newwallsnok.png; icon.png is not one of them.",
            foreign.Message, StringComparison.Ordinal);
        var twice = Assert.Throws<ArgumentException>(
            () => new TravelsViewPictures(TravelsViewGame.Stormhold, [Floor(), sheet, Floor()]));
        Assert.Contains("floor3.png was given twice.", twice.Message, StringComparison.Ordinal);
        var missing = Assert.Throws<ArgumentException>(
            () => new TravelsViewPictures(TravelsViewGame.Stormhold, [Floor()]));
        Assert.Contains("Stormhold's view needs newwallsnok.png; it was not given.", missing.Message,
            StringComparison.Ordinal);
    }

    /// <summary>Stormhold's opaque floor in the pattern.</summary>
    private static TravelsPicture Floor()
    {
        return TravelsViewTestPictures.Picture("floor3.png", 36, 210, 20, false);
    }
}
