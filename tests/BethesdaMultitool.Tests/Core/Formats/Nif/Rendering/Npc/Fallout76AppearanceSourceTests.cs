using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Actors;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic.LoadOrder;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc.Fallout4AppearanceSourceTests;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

public sealed class Fallout76AppearanceSourceTests
{
    [Fact]
    public void NormalFactoryUsesFemaleOutfitAndSeventySixBakedHead()
    {
        var index = Actor(BethesdaGame.Fallout76);
        var appearance = Build(index);
        Assert.Empty(appearance.SourcePreparationIssues);
        Assert.Equal(BethesdaGame.Fallout76, appearance.Game);
        Assert.True(appearance.IsFemale);
        Assert.Equal(@"meshes\actors\character\facegendata\facegeom\SeventySix.esm\00000001.nif", appearance.FaceGenNifPath);
        Assert.Equal(@"meshes\female-skeleton.nif", appearance.SkeletonNifPath);
        Assert.Equal(4u, appearance.DefaultOutfitFormId);
        Assert.Equal(@"meshes\female-clothes.nif", Assert.Single(appearance.EquippedItems!).MeshPath);
        Assert.Equal(6u, appearance.EquippedItems![0].FalloutArmature!.AddonFormId);
        Assert.Null(appearance.Fallout4HairColor);
    }

    /// <summary>A woman wears the male model where the armature has no female one, as Fallout76.exe chooses.</summary>
    [Fact]
    public void AWomanWearsTheMaleModelWhereThereIsNoFemaleOne()
    {
        var index = Actor(BethesdaGame.Fallout76);
        Read(index, "ARMA", 6, ("BOD2", U32(8)), ("RNAM", U32(2)), ("DNAM", new byte[12]), ("MOD2", Text("male-clothes.nif")));
        var appearance = Build(index);
        Assert.Empty(appearance.SourcePreparationIssues);
        var clothes = Assert.Single(appearance.EquippedItems!);
        Assert.Equal(@"meshes\male-clothes.nif", clothes.MeshPath);
        Assert.False(clothes.FalloutArmature!.IsFemaleModel);
    }

    [Theory]
    [InlineData(8)]
    [InlineData(11)]
    [InlineData(13)]
    public void Fallout76ArmorRequiresItsOwnTwelveByteField(int size)
    {
        var index = Actor(BethesdaGame.Fallout76);
        Read(index, "ARMO", 7, ("BOD2", U32(8)), ("INDX", new byte[2]), ("MODL", U32(6)), ("FNAM", new byte[size]));
        Assert.Contains(Build(index).SourcePreparationIssues,
            issue => issue.Contains("Fallout 76 FNAM must be one complete 12-byte field", StringComparison.Ordinal));
    }

    [Fact]
    public void UnsupportedFnamExtensionIsExplicitlyRefusedAndValidWinnerClearsIt()
    {
        var source = Actor(BethesdaGame.Fallout76);
        var target = new NpcAppearanceIndex { Game = BethesdaGame.Fallout76 };
        var fnam = new byte[12];
        fnam[8] = 1;
        Read(source, "ARMO", 7, ("BOD2", U32(8)), ("INDX", new byte[2]), ("MODL", U32(6)), ("FNAM", fnam));
        NpcAppearanceSelection.Append(target, source, static id => id);
        Assert.Contains(Build(target).SourcePreparationIssues, issue => issue.Contains("FNAM extension", StringComparison.Ordinal));
        NpcAppearanceSelection.Append(target, Actor(BethesdaGame.Fallout76), static id => id);
        Assert.Empty(Build(target).SourcePreparationIssues);
    }

    [Fact]
    public void TextureSlotsEightAndNineSurviveScannerSelectionAndAssetOwnership()
    {
        var source = Actor(BethesdaGame.Fallout76);
        Read(source, "TXST", 0x20, ("TX00", Text("hands_d.dds")), ("TX07", Text("hands_s.dds")),
            ("TX08", Text("hands_r.dds")), ("TX09", Text("hands_l.dds")));
        var target = new NpcAppearanceIndex { Game = BethesdaGame.Fallout76 };
        static uint Map(uint id) => id == 0 ? 0 : id | 0x03000000;
        NpcAppearanceSelection.Append(target, source, Map);
        target.Sources[Map(1)] = new LoadOrderRecordVersion("Faces.esp", @"C:\Game\Faces.esp", 1,
            Map(1), "NPC_", "Actor", 0, 24);
        var appearance = new NpcAppearanceFactory(target).Build(Map(1), target.Npcs[Map(1)], "Wrong.esm");
        Assert.Empty(appearance.SourcePreparationIssues);
        Assert.Equal(@"meshes\actors\character\facegendata\facegeom\Faces.esp\00000001.nif", appearance.FaceGenNifPath);
        var skin = Assert.Single(appearance.SkinParts).FalloutArmature!;
        Assert.Equal(Map(0x20), skin.TextureSetFormId);
        Assert.Equal("hands_r.dds", skin.TextureSet!.Texture08);
        Assert.Equal("hands_l.dds", skin.TextureSet.Texture09);
        Assert.Contains(appearance.AssetUses.Nodes, use => use.RequestedPath == @"textures\hands_r.dds");
        Assert.Contains(appearance.AssetUses.Nodes, use => use.RequestedPath == @"textures\hands_l.dds");
        Assert.True(NpcAppearanceIndexBuilder.IsAppearanceRecord("TXST", BethesdaGame.Fallout76));
    }

    [Fact]
    public void Fallout4DoesNotAcquireUnmeasuredFallout76TextureSlots()
    {
        var index = Actor();
        Read(index, "TXST", 0x20, ("TX00", Text("hands.dds")), ("TX08", Text("unused.dds")), ("TX09", Text("unused.dds")));
        Assert.Null(index.TextureSets[0x20].Texture08);
        Assert.Null(index.TextureSets[0x20].Texture09);
    }

    [Fact]
    public void OriginalDuchessMaskPriorityAndForwardSlashModelAreRetained()
    {
        var index = Actor(BethesdaGame.Fallout76);
        var dnam = new byte[12];
        dnam[0] = dnam[1] = 38;
        Read(index, "ARMA", 6, ("BOD2", U32(0x4800F808)), ("RNAM", U32(2)), ("DNAM", dnam),
            ("MOD2", Text("Clothes/Duchess/Duchess_M.nif")), ("MOD3", Text("Clothes/Duchess/Duchess_F.nif")),
            ("MOD5", Text("Clothes/Duchess/Duchess_F_p1.nif")));
        var item = Assert.Single(Build(index).EquippedItems!);
        Assert.Equal(0x4800F808u, item.BipedFlags);
        Assert.Equal(38, item.FalloutArmature!.Priority);
        Assert.Equal(@"meshes\Clothes\Duchess\Duchess_F.nif", item.MeshPath);
    }

    [Fact]
    public void HeadPartRolesAndExtrasUseOriginalReferencesWithoutDuplicateMeshes()
    {
        var index = Actor(BethesdaGame.Fallout76);
        var acbs = new byte[20];
        acbs[0] = 1;
        Read(index, "NPC_", 1, ("ACBS", acbs), ("RNAM", U32(2)), ("DOFT", U32(4)), ("PNAM", U32(40)));
        Read(index, "HDPT", 40, ("EDID", Text("HairFemale01")), ("PNAM", U32(3)),
            ("MODL", Text("HairLong01.nif")), ("HNAM", U32(41)));
        Read(index, "HDPT", 41, ("EDID", Text("HairLong01_hairline")), ("PNAM", U32(0)), ("MODL", Text("Hairline.nif")));
        var appearance = Build(index);
        Assert.Empty(appearance.SourcePreparationIssues);
        Assert.Equal(new uint[] { 40, 41 }, appearance.HeadParts.Select(part => part.FormId));
        Assert.Equal(SkyrimHeadPartType.Hair, appearance.HeadParts[0].Definition.PartType);
        Assert.Equal(0u, (uint)appearance.HeadParts[1].Definition.PartType!);
        Assert.Null(appearance.HeadPartNifPaths);
    }

    [Fact]
    public void APersonTakesLooksAndOutfitFromTheTemplatesOfTheRecord()
    {
        var index = Actor(BethesdaGame.Fallout76);
        var acbs = new byte[20];
        BinaryPrimitives.WriteUInt16LittleEndian(acbs.AsSpan(14), 0x101);
        var groups = new byte[56];
        BinaryPrimitives.WriteUInt32LittleEndian(groups.AsSpan(8 * 4), 1);
        Read(index, "NPC_", 10, ("ACBS", acbs), ("RNAM", U32(98)), ("TPLT", U32(1)), ("TPTA", groups));
        var appearance = new NpcAppearanceFactory(index).Build(10, index.Npcs[10], "SeventySix.esm");
        Assert.Empty(appearance.SourcePreparationIssues);
        Assert.True(appearance.IsFemale);
        Assert.Equal(@"meshes\actors\character\facegendata\facegeom\SeventySix.esm\00000001.nif", appearance.FaceGenNifPath);
        Assert.Equal(4u, appearance.DefaultOutfitFormId);
    }

    [Fact]
    public void APersonWhoseTemplateIsMissingIsRefused()
    {
        var index = Actor(BethesdaGame.Fallout76);
        var acbs = new byte[20];
        BinaryPrimitives.WriteUInt16LittleEndian(acbs.AsSpan(14), 1);
        Read(index, "NPC_", 1, ("ACBS", acbs), ("RNAM", U32(2)), ("TPLT", U32(77)));
        Assert.Contains(Build(index).SourcePreparationIssues,
            static issue => issue.StartsWith("Fallout 76 template 0000004D", StringComparison.Ordinal));
    }

    [Fact]
    public void ThePersonKeepsTheStoredBodyColor()
    {
        var index = Actor(BethesdaGame.Fallout76);
        var acbs = new byte[20];
        acbs[0] = 1;
        var color = new byte[16];
        BinaryPrimitives.WriteSingleLittleEndian(color, 0.5f);
        BinaryPrimitives.WriteSingleLittleEndian(color.AsSpan(12), 1f);
        Read(index, "NPC_", 1, ("ACBS", acbs), ("RNAM", U32(2)), ("DOFT", U32(4)), ("QNAM", color));
        Assert.Equal(new System.Numerics.Vector4(127f / 255f, 0f, 0f, 1f), Build(index).Fallout4BodyTint);
    }

    /// <summary>The stored head has the hair color; only a man's beard color that is another one is not applied.</summary>
    /// <param name="female">Whether the person is a woman.</param>
    /// <param name="hair">The hair color, or zero.</param>
    /// <param name="beard">The beard color, or zero.</param>
    /// <param name="refused">Whether the preview must refuse the person.</param>
    [Theory]
    [InlineData(false, 9u, 0u, false)]
    [InlineData(false, 9u, 9u, false)]
    [InlineData(false, 9u, 8u, true)]
    [InlineData(false, 0u, 8u, true)]
    [InlineData(true, 9u, 8u, false)]
    public void OnlyABeardColorOfItsOwnIsRefused(bool female, uint hair, uint beard, bool refused)
    {
        var index = Actor(BethesdaGame.Fallout76);
        var acbs = new byte[20];
        acbs[0] = female ? (byte)1 : (byte)0;
        Read(index, "NPC_", 1, ("ACBS", acbs), ("RNAM", U32(2)), ("DOFT", U32(4)), ("HCLF", U32(hair)), ("BCLF", U32(beard)));
        Assert.Equal(refused, index.FalloutActorIssues.TryGetValue(1, out var issues) &&
                              issues.Any(static issue => issue.Contains("BCLF", StringComparison.Ordinal)));
        Assert.DoesNotContain(Build(index).SourcePreparationIssues, static issue => issue.Contains("HCLF", StringComparison.Ordinal));
    }

    [Fact]
    public void GeneratedInventoryCannotSilentlyUseTheAuthoredDefaultOutfit()
    {
        var index = Actor(BethesdaGame.Fallout76);
        var appearance = new NpcAppearanceFactory(index).Build(1, index.Npcs[1], "SeventySix.esm",
            generation: new ActorInventoryGeneration(42, 10, [], true) { SourceActorFormId = 1 });
        Assert.Contains(appearance.SourcePreparationIssues,
            issue => issue.Contains("Generated Fallout 76 inventory", StringComparison.Ordinal));
    }

    private static NpcAppearance Build(NpcAppearanceIndex index) =>
        new NpcAppearanceFactory(index).Build(1, index.Npcs[1], "SeventySix.esm");

    private static byte[] Text(string value) => Encoding.ASCII.GetBytes(value + '\0');

    private static byte[] U32(uint value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        return bytes;
    }
}
