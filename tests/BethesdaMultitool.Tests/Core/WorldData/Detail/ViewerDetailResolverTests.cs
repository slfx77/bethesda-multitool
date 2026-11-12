using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData.Detail;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData.Detail;

/// <summary>
///     The Performance resolver (design PERF-SECTION 3.3), step P1: Merged models. Every expected value is a literal
///     written from the design (Fallout 4 only; default on, the game's bUseCombinedObjects; saved off wins only in
///     <see cref="DetailMode.Saved" />), never read back from the code under test.
/// </summary>
public sealed class ViewerDetailResolverTests
{
    private static readonly Func<string, string?> NoEnvironment = static _ => null;

    /// <summary>
    ///     Fallout 4 with nothing saved: on, from the default, applying, the game's value. Catches a GameRead of false (the
    ///     default called BMT's choice), a Source of Saved for an unchanged value, or Applies keyed to the wrong game.
    /// </summary>
    [Fact]
    public void Fallout4Defaults_AreOnFromTheGame()
    {
        var resolved = ViewerDetailResolver.Resolve(
            new ViewerDetailSettings(), DetailMode.Saved, BethesdaGame.Fallout4, NoEnvironment);

        Assert.Equal(BethesdaGame.Fallout4, resolved.Game);
        Assert.Equal(DetailMode.Saved, resolved.Mode);
        Assert.True(resolved.MergedModels.Value);
        Assert.Equal(DetailSource.Default, resolved.MergedModels.Source);
        Assert.True(resolved.MergedModels.Applies);
        Assert.True(resolved.MergedModels.GameRead);
    }

    /// <summary>
    ///     Fallout 4 with Merged models saved off: off, from the saved value. Catches a resolver that ignores the
    ///     settings, or one that reports the source as Default whatever it chose.
    /// </summary>
    [Fact]
    public void Fallout4SavedOff_IsOffFromTheSavedValue()
    {
        var resolved = ViewerDetailResolver.Resolve(
            new ViewerDetailSettings { MergedModels = false }, DetailMode.Saved, BethesdaGame.Fallout4, NoEnvironment);

        Assert.False(resolved.MergedModels.Value);
        Assert.Equal(DetailSource.Saved, resolved.MergedModels.Source);
        Assert.True(resolved.MergedModels.Applies);
        Assert.True(resolved.MergedModels.GameRead);
    }

    /// <summary>
    ///     A saved value equal to the default (on) reports Default, not Saved: the store never writes it, so nothing
    ///     saved differs. Catches a resolver that marks every Saved-mode value as Saved.
    /// </summary>
    [Fact]
    public void Fallout4SavedOn_ReportsTheDefault()
    {
        var resolved = ViewerDetailResolver.Resolve(
            new ViewerDetailSettings { MergedModels = true }, DetailMode.Saved, BethesdaGame.Fallout4, NoEnvironment);

        Assert.Equal(new ResolvedDetailValue<bool>(true, DetailSource.Default, true, true), resolved.MergedModels);
    }

    /// <summary>
    ///     <see cref="DetailMode.Defaults" /> (the command-line capture) ignores saved settings that say off. Catches a
    ///     Defaults mode that reads the caller's settings, which would make a capture follow what someone saved in the app.
    /// </summary>
    [Fact]
    public void DefaultsMode_IgnoresSavedSettings()
    {
        var resolved = ViewerDetailResolver.Resolve(
            new ViewerDetailSettings { MergedModels = false }, DetailMode.Defaults, BethesdaGame.Fallout4,
            NoEnvironment);

        Assert.Equal(DetailMode.Defaults, resolved.Mode);
        Assert.Equal(new ResolvedDetailValue<bool>(true, DetailSource.Default, true, true), resolved.MergedModels);
    }

    /// <summary>
    ///     Every other game, even with off saved: Merged models does not apply, its value is the default (on, the value
    ///     WorldRenderCache ignores outside Fallout 4), from the default, and nothing was read from that game. Fallout 76
    ///     is listed on purpose: its merged-model data is not read, so the row must not apply there. Catches Applies
    ///     true for Fallout 76 or Skyrim, and a value that follows the saved off for a game without merged models.
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Fallout76)]
    [InlineData(BethesdaGame.Skyrim)]
    [InlineData(BethesdaGame.Starfield)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.Oblivion)]
    [InlineData(BethesdaGame.Morrowind)]
    [InlineData(BethesdaGame.Unknown)]
    public void OtherGames_MergedModelsDoesNotApply(BethesdaGame game)
    {
        var resolved = ViewerDetailResolver.Resolve(
            new ViewerDetailSettings { MergedModels = false }, DetailMode.Saved, game, NoEnvironment);

        Assert.Equal(game, resolved.Game);
        Assert.Equal(new ResolvedDetailValue<bool>(true, DetailSource.Default, false, false), resolved.MergedModels);
    }

    /// <summary>
    ///     Merged models has no developer override: an environment that answers every name with "1" or "0" changes
    ///     nothing. Catches a resolver that reads an invented variable (for example one that turns "0" into off).
    /// </summary>
    [Theory]
    [InlineData("0")]
    [InlineData("1")]
    public void Environment_DoesNotOverrideMergedModels(string answer)
    {
        var resolved = ViewerDetailResolver.Resolve(
            new ViewerDetailSettings { MergedModels = false }, DetailMode.Saved, BethesdaGame.Fallout4, _ => answer);

        Assert.Equal(new ResolvedDetailValue<bool>(false, DetailSource.Saved, true, true), resolved.MergedModels);
    }

    /// <summary>
    ///     A mode outside the enum is refused rather than read as Saved or Defaults. Catches a switch whose fallback
    ///     silently picks one of them.
    /// </summary>
    [Fact]
    public void UnknownMode_IsRefused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ViewerDetailResolver.Resolve(
            new ViewerDetailSettings(), (DetailMode)99, BethesdaGame.Fallout4, NoEnvironment));
    }

    /// <summary>
    ///     The two inputs every caller must supply are checked. Catches a resolver that accepts a null environment and
    ///     would only fail once a later row reads it.
    /// </summary>
    [Fact]
    public void NullInputs_AreRefused()
    {
        Assert.Throws<ArgumentNullException>(() => ViewerDetailResolver.Resolve(
            null!, DetailMode.Saved, BethesdaGame.Fallout4, NoEnvironment));
        Assert.Throws<ArgumentNullException>(() => ViewerDetailResolver.Resolve(
            new ViewerDetailSettings(), DetailMode.Saved, BethesdaGame.Fallout4, null!));
    }
}
