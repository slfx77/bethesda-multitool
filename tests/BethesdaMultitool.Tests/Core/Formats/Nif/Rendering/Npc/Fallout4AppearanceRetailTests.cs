using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>Checks the normal appearance index against Piper's original installed-game record chain.</summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class Fallout4AppearanceRetailTests
{
    [Fact]
    public void PiperResolvesOriginalBakedHeadSkeletonSkinAndThreeOutfitArmatures()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = RealAssetPaths.Masters.Fallout4();
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage("Fallout4.esm"));
        var bytes = File.ReadAllBytes(path);
        var index = NpcAppearanceIndexBuilder.Build(bytes, false,
            cancellationToken: TestContext.Current.CancellationToken, sourcePath: path);
        Assert.Equal(BethesdaGame.Fallout4, index.Game);
        var appearance = new NpcAppearanceFactory(index).Build(0x2F1E, index.Npcs[0x2F1E], "Fallout4.esm");
        Assert.Empty(appearance.SourcePreparationIssues);
        Assert.True(appearance.IsFemale);
        Assert.Equal("CompanionPiper", appearance.EditorId);
        Assert.Equal(0x19EE5Eu, appearance.Fallout4HairColor!.FormId);
        Assert.Equal("HairColor11WarmBlack", appearance.Fallout4HairColor.EditorId);
        Assert.Equal(0.675f, appearance.Fallout4HairColor.RemappingIndex);
        Assert.Null(appearance.Fallout4HairColor.PackedColor);
        Assert.False(appearance.Fallout4HairColor.UsesExtendedLookup);
        Assert.Equal(@"meshes\actors\character\facegendata\facegeom\Fallout4.esm\00002F1E.nif", appearance.FaceGenNifPath);
        Assert.Equal(@"meshes\actors\Character\CharacterAssets\skeleton.nif", appearance.SkeletonNifPath);
        Assert.Equal(0xD64u, appearance.SkinFormId);
        Assert.Equal(0x9F253u, appearance.DefaultOutfitFormId);
        Assert.Equal(new uint[] { 0xD6C, 0xD67 }, appearance.SkinParts.Select(part => part.FalloutArmature!.AddonFormId));
        Assert.Equal(new uint[] { 0xA81AD, 0x9F251, 0x2306B6 },
            appearance.EquippedItems!.Select(part => part.FalloutArmature!.AddonFormId));
        Assert.Equal(new uint[] { 1, 0x40000008, 0x00200030 }, appearance.EquippedItems!.Select(part => part.BipedFlags));
        Assert.Equal(new[] { @"meshes\Clothes\Piper\PiperCapF.nif", @"meshes\Clothes\Piper\PiperBodyF.nif",
            @"meshes\Clothes\Piper\Gloves.nif" }, appearance.EquippedItems!.Select(part => part.MeshPath));
        var body = Assert.Single(appearance.SkinParts, part => part.FalloutArmature!.AddonFormId == 0xD67);
        Assert.Equal(0xF7E66u, body.FalloutArmature!.TextureSetFormId);
        Assert.Equal(@"Actors\Character\BaseHumanFemale\FemaleBody_d.dds", body.FalloutArmature!.TextureSet!.DiffuseTexture);
    }
}
