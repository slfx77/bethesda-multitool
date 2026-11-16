using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData.Detail;
using BethesdaMultitool.Core.WorldData.TerrainClipmap;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData.Detail;

/// <summary>
///     The Ground detail row's widths (FO76-CLIPMAP-DRAW r2 5.6 and 7.2, addendum C1 and F1). Every expected value is
///     a literal written from the design: As the game is level 0 of 1,024 texels, 8 / 16 / 32 / 64 cells are 2,048 /
///     4,096 / 8,192 / 16,384 texels; never read back from the code under test.
/// </summary>
public sealed class GroundDetailTests
{
    private static readonly Func<string, string?> NoEnvironment = static _ => null;

    /// <summary>The design's widths in texels, in the card's order (5.6's W0 column).</summary>
    private static readonly int[] _widths = [1024, 2048, 4096, 8192, 16384];

    // Unknown and every plugin-era game but Fallout 76 (no classic game: the name says what it holds).
    private static readonly BethesdaGame[] _unknownAndOtherPluginEraGames =
    [
        BethesdaGame.Unknown,
        BethesdaGame.Morrowind,
        BethesdaGame.Oblivion,
        BethesdaGame.Fallout3,
        BethesdaGame.FalloutNewVegas,
        BethesdaGame.Skyrim,
        BethesdaGame.Fallout4,
        BethesdaGame.Starfield
    ];

    /// <summary>
    ///     Level0Width gives 1,024 / 2,048 / 4,096 / 8,192 / 16,384 texels for Game / 8 / 16 / 32 / 64 cells, and the
    ///     choices run in that order with ChoiceIndex their position. Near misses: cells x 128 (8 cells would be 1,024
    ///     texels: the row's cells are the reach, half the window), cells x 1,024, and the game's width taken from
    ///     the cells of "about 4" (4 x 256 is 1,024 too, so the Game case is asserted by kind, below).
    /// </summary>
    [Fact]
    public void Level0Width_IsTheDesignsWidthPerChoice()
    {
        Assert.Equal(5, GroundDetail.Choices.Count);
        Assert.Equal(DetailValue.Game, GroundDetail.Choices[0]);
        Assert.Equal(DetailValue.Of(8f), GroundDetail.Choices[1]);
        Assert.Equal(DetailValue.Of(16f), GroundDetail.Choices[2]);
        Assert.Equal(DetailValue.Of(32f), GroundDetail.Choices[3]);
        Assert.Equal(DetailValue.Of(64f), GroundDetail.Choices[4]);
        for (var index = 0; index < _widths.Length; index++)
        {
            Assert.Equal(_widths[index], GroundDetail.Level0Width(GroundDetail.Choices[index]));
            Assert.Equal(index, GroundDetail.ChoiceIndex(GroundDetail.Choices[index]));
        }

        Assert.Equal(1024, GroundDetail.GameLevel0Width);
        Assert.Equal(256, GroundDetail.TexelsPerCell);
    }

    /// <summary>
    ///     The widths are K1's: the game's width is <c>TerrainClipmapFrame.GameLevel0Width</c> and the widest choice
    ///     <c>TerrainClipmapFrame.LargestLevel0Width</c>, and every width is one K1's frame takes (a power of two from
    ///     1,024 to 16,384: the frame refuses any other). Near miss: a width K2 would hand the frame and have refused.
    /// </summary>
    [Fact]
    public void Widths_AreTheOnesTheClipmapFrameTakes()
    {
        Assert.Equal(TerrainClipmapFrame.GameLevel0Width, GroundDetail.GameLevel0Width);
        Assert.Equal(TerrainClipmapFrame.LargestLevel0Width, GroundDetail.Level0Width(DetailValue.Of(64f)));
        foreach (var width in _widths)
        {
            Assert.InRange(width, TerrainClipmapFrame.GameLevel0Width, TerrainClipmapFrame.LargestLevel0Width);
            Assert.Equal(0, width & (width - 1));
        }
    }

    /// <summary>
    ///     12 cells and Never are refused by the row, by Level0Width and by ChoiceIndex (addendum F1); so are Unset
    ///     and 4 cells. Near misses: 12 cells accepted by the range 8 to 64 alone (3,072 texels, a width the frame
    ///     refuses), and a Level0Width that turns any number into cells x 256.
    /// </summary>
    [Fact]
    public void ValuesTheRowDoesNotTake_AreRefused()
    {
        Assert.False(DetailRowSpec.GroundDetail.Accepts(DetailValue.Of(12f)));
        Assert.False(DetailRowSpec.GroundDetail.Accepts(DetailValue.Never));
        Assert.Throws<ArgumentOutOfRangeException>(() => GroundDetail.Level0Width(DetailValue.Of(12f)));
        Assert.Throws<ArgumentOutOfRangeException>(() => GroundDetail.Level0Width(DetailValue.Never));
        Assert.Throws<ArgumentOutOfRangeException>(() => GroundDetail.Level0Width(DetailValue.Of(4f)));
        Assert.Throws<ArgumentOutOfRangeException>(() => GroundDetail.Level0Width(default(DetailValue)));
        Assert.Throws<ArgumentOutOfRangeException>(() => GroundDetail.ChoiceIndex(DetailValue.Of(12f)));
        Assert.Throws<ArgumentOutOfRangeException>(() => GroundDetail.ChoiceIndex(DetailValue.Never));
    }

    /// <summary>
    ///     The resolved width: Fallout 76 under a perspective view gives the row's width (16,384 under Quality, 4,096
    ///     with 16 cells saved under Faithful, 1,024 under Faithful); with 64 cells saved, every other game under a
    ///     perspective view and Fallout 76 under an orthographic or an unnamed view give the game's 1,024. Near misses:
    ///     a width that ignores Applies (the saved 64 cells would widen another game's or a capture's ground), and the
    ///     row applied by the View rows' rule (every game).
    /// </summary>
    [Fact]
    public void ResolvedWidth_AppliesToFallout76PerspectiveOnly()
    {
        Assert.Equal(16384, GroundDetail.Level0Width(Resolve(
            new ViewerDetailSettings(), DetailMode.Quality, BethesdaGame.Fallout76, DetailView.Perspective)));
        Assert.Equal(4096, GroundDetail.Level0Width(Resolve(
            new ViewerDetailSettings { GroundDetail = DetailValue.Of(16f) }, DetailMode.Saved, BethesdaGame.Fallout76,
            DetailView.Perspective)));
        Assert.Equal(1024, GroundDetail.Level0Width(Resolve(
            new ViewerDetailSettings(), DetailMode.Saved, BethesdaGame.Fallout76, DetailView.Perspective)));

        var saved = new ViewerDetailSettings { GroundDetail = DetailValue.Of(64f) };
        foreach (var game in _unknownAndOtherPluginEraGames)
        {
            Assert.Equal(1024, GroundDetail.Level0Width(Resolve(
                saved, DetailMode.Saved, game, DetailView.Perspective)));
            Assert.Equal(1024, GroundDetail.Level0Width(Resolve(
                new ViewerDetailSettings(), DetailMode.Quality, game, DetailView.Perspective)));
        }

        Assert.Equal(1024, GroundDetail.Level0Width(Resolve(
            saved, DetailMode.Saved, BethesdaGame.Fallout76, DetailView.Orthographic)));
        Assert.Equal(1024, GroundDetail.Level0Width(Resolve(
            saved, DetailMode.Saved, BethesdaGame.Fallout76, DetailView.Unset)));
        Assert.Throws<ArgumentNullException>(() => GroundDetail.Level0Width((ResolvedViewerDetail)null!));
    }

    /// <summary>
    ///     The store writes no Ground detail key at the preset's value (the game's width under Faithful, 64 cells under
    ///     Quality) and "64" for Faithful with 64 cells, last of the keys (addendum F1). Near misses: the key written
    ///     for the preset's own value, and the width written in texels ("16384").
    /// </summary>
    [Fact]
    public void Store_WritesTheCellsOnlyWhereTheyDifferFromThePreset()
    {
        var faithful = ViewerDetailSettingsStore.Encode(ViewerDetailPresets.Settings(DetailPreset.Faithful));
        var quality = ViewerDetailSettingsStore.Encode(ViewerDetailPresets.Settings(DetailPreset.Quality));
        var sixtyFour = ViewerDetailSettingsStore.Encode(
            ViewerDetailPresets.Settings(DetailPreset.Faithful) with { GroundDetail = DetailValue.Of(64f) });

        Assert.Equal(new KeyValuePair<string, string?>("Viewer.Detail.GroundDetail", null), faithful[^1]);
        Assert.Equal(new KeyValuePair<string, string?>("Viewer.Detail.GroundDetail", null), quality[^1]);
        Assert.Equal(new KeyValuePair<string, string?>("Viewer.Detail.GroundDetail", "64"), sixtyFour[^1]);
    }

    /// <summary>The settings resolved with the production table.</summary>
    private static ResolvedViewerDetail Resolve(
        ViewerDetailSettings settings, DetailMode mode, BethesdaGame game, DetailView view)
    {
        return ViewerDetailResolver.Resolve(settings, mode, game, NoEnvironment, view);
    }
}
