using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>Original Duchess records through the normal appearance index, without native rendering.</summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class Fallout76AppearanceRetailTests
{
    [Fact]
    public void DuchessResolvesOriginalBakedHeadSkeletonSkinAndOutfit()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = RealAssetPaths.Masters.SeventySix();
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage("SeventySix.esm"));
        var bytes = File.ReadAllBytes(path);
        var index = NpcAppearanceIndexBuilder.Build(bytes, false,
            cancellationToken: TestContext.Current.CancellationToken, sourcePath: path);
        Assert.Equal(BethesdaGame.Fallout76, index.Game);
        var appearance = new NpcAppearanceFactory(index).Build(0x405EA1, index.Npcs[0x405EA1], "SeventySix.esm");
        Assert.Empty(appearance.SourcePreparationIssues);
        Assert.Equal("W05_Wayward_Duchess", appearance.EditorId);
        Assert.True(appearance.IsFemale);
        Assert.Null(appearance.Fallout4HairColor);
        Assert.Equal(@"meshes\actors\character\facegendata\facegeom\SeventySix.esm\00405EA1.nif", appearance.FaceGenNifPath);
        Assert.Equal(@"meshes\actors\Character\CharacterAssets\skeleton.nif", appearance.SkeletonNifPath);
        Assert.Equal(0xD64u, appearance.SkinFormId);
        Assert.Equal(0x405EA4u, appearance.DefaultOutfitFormId);
        Assert.Equal(new uint[] { 0xD6C, 0xD67 }, appearance.SkinParts.Select(part => part.FalloutArmature!.AddonFormId));
        Assert.Equal(new uint[] { 0xD6C, 0x58C581 }, appearance.EquippedItems!.Select(part => part.FalloutArmature!.AddonFormId));
        Assert.Equal(new uint[] { 0x30, 0x4800F808 }, appearance.EquippedItems!.Select(part => part.BipedFlags));
        Assert.Equal(@"meshes\Clothes\Duchess\Duchess_F.nif", appearance.EquippedItems![1].MeshPath);
        Assert.Equal(38, appearance.EquippedItems[1].FalloutArmature!.Priority);
        var hands = appearance.SkinParts[0].FalloutArmature!;
        Assert.Equal(0x37237u, hands.TextureSetFormId);
        Assert.Equal(@"Actors\Character\BaseHumanFemale\BaseFemaleHands_d.dds", hands.TextureSet!.DiffuseTexture);
        Assert.Equal(@"Actors\Character\BaseHumanFemale\basefemalehands_r.DDS", hands.TextureSet.Texture08);
        Assert.Equal(@"Actors\Character\BaseHumanFemale\basefemalehands_l.DDS", hands.TextureSet.Texture09);
        Assert.Contains(appearance.HeadParts, part => part.Definition.EditorId == "HairFemale01");
        Assert.Contains(appearance.HeadParts, part => part.Definition.EditorId == "HairLong01_hairline");
        Assert.Null(appearance.HeadPartNifPaths);
    }
}
