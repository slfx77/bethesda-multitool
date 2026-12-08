using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.D3D12;

public sealed class OblivionStarVisibilityTests
{
    [Theory]
    [InlineData(BethesdaGame.Oblivion, 0f, true)]
    [InlineData(BethesdaGame.Oblivion, 0.0001f, false)]
    [InlineData(BethesdaGame.Oblivion, 0.001f, false)]
    [InlineData(BethesdaGame.Skyrim, 0.0001f, true)]
    [InlineData(BethesdaGame.Skyrim, 0.002f, false)]
    public void CullThresholdFollowsTheSelectedGame(BethesdaGame game, float alpha, bool culled) =>
        Assert.Equal(culled, SkyRenderPassPolicy12.CullStars(game, alpha));
}
