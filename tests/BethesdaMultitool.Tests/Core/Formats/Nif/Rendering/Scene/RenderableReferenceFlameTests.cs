using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Scene;

/// <summary>
///     The REFR header bit 7 route (design OB-FIRE2 R1): an Oblivion "Turn Off Fire" placement is its own flame variant
///     (detached flames) with its own MeshId; every other game ignores the bit.
/// </summary>
public sealed class RenderableReferenceFlameTests
{
    [Fact]
    public void OblivionTurnOffFire_IsItsOwnFlameVariant()
    {
        var lit = Placement(turnOffFire: false);
        var dark = Placement(turnOffFire: true);

        var litReference = RenderableReference.TryBuild(lit, game: BethesdaGame.Oblivion)!.Value;
        var darkReference = RenderableReference.TryBuild(dark, game: BethesdaGame.Oblivion)!.Value;

        Assert.False(litReference.FlamesOff);
        Assert.True(darkReference.FlamesOff);
        Assert.NotEqual(litReference.MeshId, darkReference.MeshId);
        Assert.Equal(RenderableReference.ComputeMeshId(lit.ModelPath! + "#flames-off"), darkReference.MeshId);
        Assert.Equal(RenderableReference.ComputeMeshId(lit.ModelPath!), litReference.MeshId);
    }

    // Near miss: honoring the bit outside Oblivion would split New Vegas meshes on a flag Load3D never read there.
    [Theory]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.Skyrim)]
    [InlineData(BethesdaGame.Unknown)]
    internal void OtherGames_IgnoreTheBit(BethesdaGame game)
    {
        var dark = RenderableReference.TryBuild(Placement(turnOffFire: true), game: game)!.Value;
        var lit = RenderableReference.TryBuild(Placement(turnOffFire: false), game: game)!.Value;

        Assert.False(dark.FlamesOff);
        Assert.Equal(lit.MeshId, dark.MeshId);
    }

    [Fact]
    public void TurnOffFire_RidesTheSideTableOnlyWhenSet()
    {
        Assert.Null(Placement(turnOffFire: false).Extras);
        Assert.True(Placement(turnOffFire: true).Extras!.TurnOffFire);
        Assert.True((Placement(turnOffFire: true) with { OwnerFormId = 7 }).TurnOffFire);
    }

    private static PlacedReference Placement(bool turnOffFire)
    {
        return new PlacedReference
        {
            FormId = 0x0005E29A,
            BaseFormId = 0x0007505D,
            ModelPath = @"Lights\TorchTall01.nif",
            RecordType = "REFR",
            Scale = 1f,
            TurnOffFire = turnOffFire
        };
    }
}
