using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Modeling.Scene.Arena;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Arena;

/// <summary>
///     Palette index 0 on the faces ACD.EXE draws with DGROUP:BA7F set (docs/formats/arena-texture-directions-20261009.md):
///     a solid wall (0x0202) and an edge plate (0xA002) draw the same slot, WALL.IMG, so the document carries two materials
///     for it: the wall's opaque one through PAL.COL as shipped, and the plate's masked one through PAL.COL with index 0
///     transparent, whose palette states the rule.
/// </summary>
public sealed class ArenaSceneKeyedTests
{
    /// <summary>The wall's material is opaque, the plate's masks index 0, each bound to its own palette.</summary>
    [Theory]
    [InlineData(ModelReadPurpose.Inspection)]
    [InlineData(ModelReadPurpose.Conversion)]
    public void EdgePlate_MasksIndexZero_WhereTheSolidWallDrawsIt(ModelReadPurpose purpose)
    {
        var map = new ArenaSceneTestData.Map(3, 1);
        map.AddLevel().SetMap1Voxel(0, 0, 0x0202).SetMap1Voxel(2, 0, 0xA002);
        var document = ArenaSceneTestData.Read(map.Build(), companions: ArenaSceneTestData.Companions(), purpose: purpose)
            .Document;

        var wall = Assert.Single(document.Materials, static material => material.Name == "WALL.IMG");
        var plate = Assert.Single(document.Materials,
            static material => material.Name == "WALL.IMG" + ArenaSceneTextures.KeyedSuffix);
        Assert.Equal(SceneAlphaMode.Opaque, wall.AlphaMode);
        Assert.Equal(SceneAlphaMode.Mask, plate.AlphaMode);
        var wallPalette = document.Palettes[PaletteOf(document, wall)];
        var platePalette = document.Palettes[PaletteOf(document, plate)];
        Assert.Empty(wallPalette.TransparentIndices);
        Assert.Equal([0], platePalette.TransparentIndices);
        Assert.Equal(ArenaSceneTextures.KeyedRuleId, platePalette.TransparencyRule!.Id);
        Assert.Equal(wallPalette.Entries, platePalette.Entries);
    }

    private static int PaletteOf(ModelDocument document, SceneMaterial material)
    {
        var binding = Assert.NotNull(material.Texture);
        var source = document.Images[binding.ImageIndex].Source;
        Assert.NotNull(source);
        return Assert.NotNull(source.PaletteIndex);
    }
}
