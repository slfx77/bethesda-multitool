using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     The capture gate's pending count of the terrain grids (fix pass, after review BEH-6; part C R3): a wider width
///     asked for is pending until the live frame draws its set, whatever its residency says.
/// </summary>
public sealed class TerrainClipmapGatePendingTests
{
    /// <summary>
    ///     The first frames a wider set is whole: its residency reports 0, but the frame still draws the game-width
    ///     fallback (the settle frames), so the gate reads 1. Near miss: 0 pending in the first frame a wider set is
    ///     whole, so a capture taken then takes the fallback.
    /// </summary>
    [Fact]
    public void AWholeWiderSetNotYetDrawn_IsStillPending()
    {
        Assert.Equal(1, TerrainClipmapGatePending.LevelsPending(0, widerWidthRequested: true,
            liveChoiceIsRequestedSet: false));
        Assert.Equal(3, TerrainClipmapGatePending.LevelsPending(3, widerWidthRequested: true,
            liveChoiceIsRequestedSet: false));
    }

    /// <summary>
    ///     The game's width asked for never takes the rule (its set is always the fallback itself), and a wider set
    ///     the frame draws reports its residency's count, so a settled wide view releases the gate. Near misses: a
    ///     gate held at the game's width for ever; a settled wider set still held at 1.
    /// </summary>
    [Fact]
    public void TheGamesWidth_AndADrawnWiderSet_ReportTheResidencysCount()
    {
        Assert.Equal(0, TerrainClipmapGatePending.LevelsPending(0, widerWidthRequested: false,
            liveChoiceIsRequestedSet: false));
        Assert.Equal(0, TerrainClipmapGatePending.LevelsPending(0, widerWidthRequested: true,
            liveChoiceIsRequestedSet: true));
        Assert.Equal(2, TerrainClipmapGatePending.LevelsPending(2, widerWidthRequested: true,
            liveChoiceIsRequestedSet: true));
    }
}
