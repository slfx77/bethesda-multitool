using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Inspection;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assets;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>
///     The Fallout 3 and New Vegas teeth alpha (F8): the engine replaces the alpha property of both sets of teeth with
///     one shared NiAlphaProperty, flags 0x12EC and threshold 100, so the teeth draw as an alpha-test GREATER 100
///     cutout with blending off. The teeth NIFs author 0x10ED with threshold 0 (blend on, test off). Wrong readings
///     rejected: keeping the NIF state (a blend), a test threshold of 0 or the default 128, a LESS or GEQUAL test, or
///     touching the mouth, the tongue, the ears or another game's teeth.
/// </summary>
public sealed class FalloutFacePartAlphaPolicyTests
{
    /// <summary>The flags the human teeth NIFs author: blend on, SRC_ALPHA, INV_SRC_ALPHA, test off.</summary>
    private const ushort AuthoredTeethFlags = 0x10ED;

    [Theory]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    public void Teeth_TakeTheEngineSharedAlphaTestCutout(BethesdaGame game)
    {
        Assert.True(FalloutFacePartAlphaPolicy.AppliesTo(game, NpcFacePartKind.LowerTeeth));
        Assert.True(FalloutFacePartAlphaPolicy.AppliesTo(game, NpcFacePartKind.UpperTeeth));
        var submesh = AuthoredTeeth();
        Assert.Equal(NifAlphaRenderMode.Blend, NifAlphaClassifier.Classify(submesh, null).RenderMode);

        FalloutFacePartAlphaPolicy.Apply(submesh);

        Assert.False(submesh.HasAlphaBlend);
        Assert.True(submesh.HasAlphaTest);
        Assert.Equal(100, submesh.AlphaTestThreshold);
        Assert.Equal(4, submesh.AlphaTestFunction);
        Assert.Equal(6, submesh.SrcBlendMode);
        Assert.Equal(7, submesh.DstBlendMode);
        var state = NifAlphaClassifier.Classify(submesh, null);
        Assert.Equal(NifAlphaRenderMode.Cutout, state.RenderMode);
        Assert.Equal(100, state.AlphaTestThreshold);
        Assert.Equal(4, state.AlphaTestFunction);
    }

    /// <summary>
    ///     The part is its RACE INDX; NpcFacePartKind is internal, so the theory data carries the number.
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Fallout3, 2)]
    [InlineData(BethesdaGame.Fallout3, 5)]
    [InlineData(BethesdaGame.Fallout3, 1)]
    [InlineData(BethesdaGame.FalloutNewVegas, 2)]
    [InlineData(BethesdaGame.FalloutNewVegas, 5)]
    [InlineData(BethesdaGame.Oblivion, 3)]
    [InlineData(BethesdaGame.Oblivion, 4)]
    [InlineData(BethesdaGame.Skyrim, 3)]
    public void OtherPartsAndGames_KeepTheirAuthoredAlpha(BethesdaGame game, int raceHeadPartIndex)
    {
        Assert.False(FalloutFacePartAlphaPolicy.AppliesTo(game, (NpcFacePartKind)raceHeadPartIndex));
    }

    [Fact]
    public void EngineConstants_DecodeToTestGreaterWithBlendingOff()
    {
        // 0xEC | 0x200, then (flags & 0xE3FF) | 0x1000, as the manager constructor builds them.
        Assert.Equal((ushort)(((0xEC | 0x200) & 0xE3FF) | 0x1000), FalloutFacePartAlphaPolicy.EngineTeethAlphaFlags);
        Assert.Equal(100, FalloutFacePartAlphaPolicy.EngineTeethAlphaThreshold);
        Assert.Equal(0, FalloutFacePartAlphaPolicy.EngineTeethAlphaFlags & 1);
        Assert.Equal(0x200, FalloutFacePartAlphaPolicy.EngineTeethAlphaFlags & 0x200);
        Assert.Equal(4, (FalloutFacePartAlphaPolicy.EngineTeethAlphaFlags >> 10) & 0x7);
    }

    private static RenderableSubmesh AuthoredTeeth()
    {
        return new RenderableSubmesh
        {
            Positions = [0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f],
            Triangles = [0, 1, 2],
            ShapeName = "TeethLowerHuman:0",
            DiffuseTexturePath = @"textures\Characters\Mouth\TeethLowerHuman.dds",
            HasAlphaBlend = (AuthoredTeethFlags & 1) != 0,
            HasAlphaTest = (AuthoredTeethFlags & 0x200) != 0,
            AlphaTestThreshold = 0,
            AlphaTestFunction = (byte)((AuthoredTeethFlags >> 10) & 0x7),
            SrcBlendMode = (byte)((AuthoredTeethFlags >> 1) & 0xF),
            DstBlendMode = (byte)((AuthoredTeethFlags >> 5) & 0xF)
        };
    }
}
