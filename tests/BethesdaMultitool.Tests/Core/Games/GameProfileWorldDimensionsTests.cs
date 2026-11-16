using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Games;

/// <summary>
///     Pins <see cref="GameProfile.WorldDimensions" /> (design section 6 of the one world viewer): the isometric Fallouts,
///     Fallout Tactics and Oblivion mobile are two-dimensional, every other game is three-dimensional, and a profile
///     that states nothing (the Unknown fallback) is three-dimensional.
/// </summary>
public sealed class GameProfileWorldDimensionsTests
{
    /// <summary>The design's list since D3: Oblivion mobile (J2ME), Fallout 1 and 2, Tactics.</summary>
    private static readonly HashSet<BethesdaGame> TwoDimensionalGames =
    [
        BethesdaGame.Fallout1, BethesdaGame.Fallout2, BethesdaGame.FalloutTactics, BethesdaGame.OblivionMobile
    ];

    /// <summary>Exactly the four two-dimensional games say so; every other profile and the fallback are 3D.</summary>
    [Fact]
    public void TwoDimensionalGames_AreExactlyTheIsometricTitlesAndOblivionMobile()
    {
        var twoDimensional = GameProfiles.All
            .Where(static profile => profile.WorldDimensions == WorldDimensions.TwoDimensional)
            .Select(static profile => profile.Game).ToHashSet();

        Assert.Equal(TwoDimensionalGames, twoDimensional);
        Assert.All(GameProfiles.All.Where(static profile => !TwoDimensionalGames.Contains(profile.Game)),
            static profile => Assert.Equal(WorldDimensions.ThreeDimensional, profile.WorldDimensions));
        Assert.Equal(WorldDimensions.ThreeDimensional, GameProfiles.For(BethesdaGame.Unknown).WorldDimensions);
    }

    /// <summary>
    ///     The near miss "a Travels or console title is 2D" fails here: Shadowkey (N-Gage, first-person zones with a scene
    ///     builder), Oblivion PSP and Brotherhood of Steel are 3D games whose scenes are merely undecoded or partly decoded,
    ///     which their entries' capabilities state, not their profiles. Arena, the first adapter, is 3D. Stormhold
    ///     and Dawnstar are 3D since their maps are modeled from their cells.
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Shadowkey)]
    [InlineData(BethesdaGame.OblivionPsp)]
    [InlineData(BethesdaGame.FalloutBrotherhoodOfSteel)]
    [InlineData(BethesdaGame.Arena)]
    [InlineData(BethesdaGame.Daggerfall)]
    [InlineData(BethesdaGame.Stormhold)]
    [InlineData(BethesdaGame.Dawnstar)]
    public void ThreeDimensionalClassics_IncludeTheHandheldAndConsoleTitles(BethesdaGame game)
    {
        Assert.Equal(WorldDimensions.ThreeDimensional, GameProfiles.For(game).WorldDimensions);
    }
}
