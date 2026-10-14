using BethesdaMultitool.Core.Formats.Xngine.Flic;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Xngine.Flic;

/// <summary>
///     <see cref="FlicPlaybackRouting" />: Arena's fill for an entry at the root of a source that declares Arena, the
///     format for everything else. Daggerfall's and Battlespire's players fill a pair correctly, and the Arena CD's demo
///     movies under DEMOS are drawn by other games' players.
/// </summary>
public sealed class FlicPlaybackRoutingTests
{
    /// <summary>Each game and place, with whether it takes Arena's fill.</summary>
    /// <param name="game">The game the source declares, or null for none.</param>
    /// <param name="path">The entry's path inside the source.</param>
    /// <param name="arenaFill">Whether the entry takes <see cref="FlicPlayback.ArenaAcd" />.</param>
    [Theory]
    [InlineData(BethesdaGame.Arena, "INTRO.FLC", true)]
    [InlineData(BethesdaGame.Arena, "MAGE.CEL", true)]
    [InlineData(BethesdaGame.Arena, "\\KING.FLC", true)]
    [InlineData(BethesdaGame.Arena, "/WALK.FLC", true)]
    [InlineData(BethesdaGame.Arena, "DEMOS\\NCAA2\\LOGO1.FLC", false)]
    [InlineData(BethesdaGame.Arena, "DEMOS/DELTAV/ANIM.001", false)]
    [InlineData(BethesdaGame.Arena, "", false)]
    [InlineData(BethesdaGame.Daggerfall, "INTRO.FLC", false)]
    [InlineData(BethesdaGame.Daggerfall, "ARENA2\\DAG2.VID", false)]
    [InlineData(BethesdaGame.Battlespire, "INTRO.FLC", false)]
    [InlineData(BethesdaGame.Redguard, "INTRO.FLC", false)]
    [InlineData(BethesdaGame.Unknown, "INTRO.FLC", false)]
    [InlineData(null, "INTRO.FLC", false)]
    public void SelectsArenasFillOnlyAtTheRootOfAnArenaSource(BethesdaGame? game, string path, bool arenaFill)
    {
        Assert.Equal(arenaFill ? FlicPlayback.ArenaAcd : FlicPlayback.Format, FlicPlaybackRouting.Select(game, path));
    }

    /// <summary>A missing path is a caller error, not the format.</summary>
    [Fact]
    public void NullPathThrows()
    {
        Assert.Throws<ArgumentNullException>(() => FlicPlaybackRouting.Select(BethesdaGame.Arena, null!));
    }
}
