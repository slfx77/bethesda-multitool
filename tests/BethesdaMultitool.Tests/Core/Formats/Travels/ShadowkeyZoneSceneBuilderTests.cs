using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels;

/// <summary>
///     What stays of <see cref="ShadowkeyZoneSceneBuilder" /> after its terrain path was retired (2026-10-26, owner decision
///     O5: the zone terrain is the model reader's, through the one face rule <see cref="ShadowkeyTileQuads" />, whose tests
///     re-pin what the retired builder tests meant: facing, walls and steps): the corner slot table the adjacency
///     measurement settled (<see cref="ShadowkeyZoneSceneRetailTests" /> re-measures it against the retail bytes), which
///     the builder forwards to the rule. Its placements are pinned by <c>ShadowkeyZonePlacementYawTests</c>.
/// </summary>
public sealed class ShadowkeyZoneSceneBuilderTests
{
    /// <summary>
    ///     The four corner offsets settled by the shared-edge measurement. This is the single most
    ///     consequential constant in the zone bridge: any other assignment shears the terrain, and
    ///     three of the 24 alternatives still score above 40% on retail, so a plausible-looking
    ///     result is not evidence of a correct one.
    /// </summary>
    [Theory]
    [InlineData(0, 0, 1)]
    [InlineData(1, 1, 1)]
    [InlineData(2, 1, 0)]
    [InlineData(3, 0, 0)]
    public void CornerOffset_IsTheOrderTheAdjacencyMeasurementSettled(int slot, int dx, int dy)
    {
        Assert.Equal((dx, dy), ShadowkeyZoneSceneBuilder.CornerOffset(slot));
        Assert.Equal(ShadowkeyTileQuads.CornerOffset(slot), ShadowkeyZoneSceneBuilder.CornerOffset(slot));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(4)]
    public void CornerOffset_RejectsASlotOutsideTheRecord(int slot)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ShadowkeyZoneSceneBuilder.CornerOffset(slot));
    }

    /// <summary>A tile is 256 mesh units, the measured scale every zone family shares.</summary>
    [Fact]
    public void MeshUnitsPerTile_IsTheEightPointEightTile()
    {
        Assert.Equal(256f, ShadowkeyZoneSceneBuilder.MeshUnitsPerTile);
        Assert.Equal(ShadowkeyZoneShading.UnitsPerTile, (int)ShadowkeyZoneSceneBuilder.MeshUnitsPerTile);
    }
}