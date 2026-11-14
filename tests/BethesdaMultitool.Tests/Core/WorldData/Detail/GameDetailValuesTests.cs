using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData.Detail;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData.Detail;

/// <summary>
///     The games' own values of the View rows (design PERF-P3A 5.2), step P3a, test T21. Every number and label is a
///     literal written from the design's table, which quotes the preset files PERF-PRESETS2's survey measured
///     (<c>presets.tsv</c>, <c>presets_distance_extra.tsv</c>), never read back from the code under test.
/// </summary>
public sealed class GameDetailValuesTests
{
    /// <summary>
    ///     T21: Fallout 4's Low.ini and Ultra.ini fBlockMaximumDistance, 100,000 and 250,000 units, Read (its use is
    ///     read in Fallout4.exe). Catches the two levels swapped, High.ini's 180,000 taken for the best file, and the
    ///     label Inferred (GameRead would then be false for the one game whose draw distance is read).
    /// </summary>
    [Fact]
    public void Fallout4_IsLowAndUltraFiles_Read()
    {
        AssertValue(BethesdaGame.Fallout4, DetailValueKind.GameLow, 100_000f, GameValueLabel.Read,
            "fBlockMaximumDistance");
        AssertValue(BethesdaGame.Fallout4, DetailValueKind.GameBest, 250_000f, GameValueLabel.Read,
            "fBlockMaximumDistance");
    }

    /// <summary>
    ///     T21: Fallout 76 has Fallout 4's numbers, 100,000 and 250,000 units, labeled Inferred: that it limits how far
    ///     far object stand-ins load is inferred from Fallout 4, and the ground ignores it. Catches the label Read (a
    ///     claim no read of Fallout76.exe supports) and a Fallout 76 entry missing (null: Our choice).
    /// </summary>
    [Fact]
    public void Fallout76_IsFallout4sNumbers_Inferred()
    {
        AssertValue(BethesdaGame.Fallout76, DetailValueKind.GameLow, 100_000f, GameValueLabel.Inferred,
            "fBlockMaximumDistance");
        AssertValue(BethesdaGame.Fallout76, DetailValueKind.GameBest, 250_000f, GameValueLabel.Inferred,
            "fBlockMaximumDistance");
    }

    /// <summary>
    ///     T21: Skyrim (the original's files) low.ini 75,000 and VeryHigh.ini 250,000 units, ValueOnly. Catches Skyrim
    ///     Special Edition's Low, 100,000 (the near miss), and medium.ini's 100,000 taken for the Low file.
    /// </summary>
    [Fact]
    public void Skyrim_IsTheOriginalsLowAndVeryHighFiles_ValueOnly()
    {
        AssertValue(BethesdaGame.Skyrim, DetailValueKind.GameLow, 75_000f, GameValueLabel.ValueOnly,
            "fBlockMaximumDistance");
        AssertValue(BethesdaGame.Skyrim, DetailValueKind.GameBest, 250_000f, GameValueLabel.ValueOnly,
            "fBlockMaximumDistance");
    }

    /// <summary>
    ///     T21: Fallout 3 and New Vegas take fBlockLoadDistance, 125,000 units in every preset file, ValueOnly. Catches
    ///     81,920 (uGridDistantCount 20 read as cells of 4,096 units, the near miss), fBlockLoadDistanceLow's 25,000 or
    ///     50,000, and fBlockMaximumDistance named as their key.
    /// </summary>
    [Fact]
    public void Fallout3AndNewVegas_AreFBlockLoadDistanceInEveryFile_ValueOnly()
    {
        foreach (var game in new[] { BethesdaGame.Fallout3, BethesdaGame.FalloutNewVegas })
        {
            AssertValue(game, DetailValueKind.GameLow, 125_000f, GameValueLabel.ValueOnly, "fBlockLoadDistance");
            AssertValue(game, DetailValueKind.GameBest, 125_000f, GameValueLabel.ValueOnly, "fBlockLoadDistance");
        }
    }

    /// <summary>
    ///     T21: Oblivion's uGridDistantCount = 25 read as a radius of 25 cells of 4,096 units (25 x 4,096 = 102,400) at
    ///     both levels, Inferred (the count is the file's; reading it as cells is ours). Catches 100,000 (the near
    ///     miss), the Xbox 360 file's 24 (98,304) and the label ValueOnly.
    /// </summary>
    [Fact]
    public void Oblivion_IsUGridDistantCountAsCells_Inferred()
    {
        AssertValue(BethesdaGame.Oblivion, DetailValueKind.GameLow, 102_400f, GameValueLabel.Inferred,
            "uGridDistantCount");
        AssertValue(BethesdaGame.Oblivion, DetailValueKind.GameBest, 102_400f, GameValueLabel.Inferred,
            "uGridDistantCount");
    }

    /// <summary>
    ///     T21: Morrowind and Starfield have no draw distance key (Our choice), and neither has <c>Unknown</c> or a
    ///     classic game. Catches a fallback to another game's number (for example Fallout 4's for Starfield) and a
    ///     default arm that returns a value.
    /// </summary>
    [Fact]
    public void GamesWithoutTheKey_HaveNoValue()
    {
        foreach (var game in new[]
                 {
                     BethesdaGame.Morrowind, BethesdaGame.Starfield, BethesdaGame.Unknown, BethesdaGame.Daggerfall
                 })
        {
            Assert.Null(GameDetailValues.DrawDistance(game, DetailValueKind.GameLow));
            Assert.Null(GameDetailValues.DrawDistance(game, DetailValueKind.GameBest));
        }
    }

    /// <summary>
    ///     T21: a level that names no preset file is refused, whatever the game. Catches a DrawDistance that reads Game
    ///     as Best (or Unset as Low) and so returns a number for a kind that has none.
    /// </summary>
    [Fact]
    public void DrawDistance_RefusesALevelThatIsNotLowOrBest()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            GameDetailValues.DrawDistance(BethesdaGame.Fallout4, DetailValueKind.Game));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            GameDetailValues.DrawDistance(BethesdaGame.Fallout4, DetailValueKind.Unset));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            GameDetailValues.DrawDistance(BethesdaGame.Fallout4, DetailValueKind.Number));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            GameDetailValues.DrawDistance(BethesdaGame.Morrowind, DetailValueKind.Never));
    }

    /// <summary>
    ///     T21: the app draws no game's own far models in step P3a, so Cell LODs applies to no game: false for every
    ///     member of <see cref="BethesdaGame" />. Catches Fallout 76 true (the November 11 far-land lane taken for the
    ///     game's cell LODs, the near miss).
    /// </summary>
    [Fact]
    public void DrawsGameFarModels_IsFalseForEveryGame()
    {
        foreach (var game in Enum.GetValues<BethesdaGame>())
        {
            Assert.False(GameDetailValues.DrawsGameFarModels(game), game.ToString());
        }
    }

    /// <summary>
    ///     The 3D view's full-detail default, 16 cells (Ours). Catches a constant moved off the 3D view's default
    ///     (DefaultRenderDistanceCells, 16).
    /// </summary>
    [Fact]
    public void OursFullDetailCells_IsSixteen()
    {
        Assert.Equal(16f, GameDetailValues.OursFullDetailCells);
    }

    private static void AssertValue(
        BethesdaGame game, DetailValueKind level, float units, GameValueLabel label, string key)
    {
        var value = GameDetailValues.DrawDistance(game, level);
        Assert.NotNull(value);
        Assert.Equal(units, value.Units);
        Assert.Equal(label, value.Label);
        Assert.Contains(key, value.Source, StringComparison.Ordinal);
    }
}
