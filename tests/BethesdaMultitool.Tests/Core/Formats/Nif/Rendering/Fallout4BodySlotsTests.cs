using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering;

/// <summary>How a Fallout 4 person's body and clothes share the body slots.</summary>
public sealed class Fallout4BodySlotsTests
{
    private const uint Body = 8;
    private const uint Hands = 0x30;
    private const uint SkinArmor = 1;

    private static readonly TextureSetRecord OldSkin = new() { FormId = 0x100, DiffuseTexture = "old_d.dds" };
    private static readonly TextureSetRecord Dirt = new() { FormId = 0x101, DiffuseTexture = "dirt_d.dds" };

    [Fact]
    public void ClothesReplaceTheBodyAndHandsAndKeepTheCap()
    {
        var body = Piece("body", SkinArmor, Body | Hands, 0x00C00008);
        var hands = Piece("hands", SkinArmor, Body | Hands, Hands);
        var clothes = Piece("clothes", 2, 0x40000008, 0x40000008);
        var gloves = Piece("gloves", 3, 0x00200030, 0x00200030);
        var cap = Piece("cap", 4, 1, 1);
        var appearance = new NpcAppearance
        {
            Game = BethesdaGame.Fallout4,
            SkinParts = [body, hands],
            EquippedItems = [clothes, gloves, cap]
        };
        Assert.Equal([clothes, gloves, cap], FalloutActorParts.Select(appearance, true));
        Assert.Equal([body, hands], FalloutActorParts.Select(appearance, false));
    }

    /// <summary>A ghoul's forearms below short sleeves are drawn with the clothes' mesh and the ghoul's texture.</summary>
    [Fact]
    public void ClothesWithoutASkinTextureShowTheSkinOfTheirWearer()
    {
        var body = Piece("body", SkinArmor, Body, Body, OldSkin);
        var plain = Piece("plain", 2, Body, Body);
        var dirty = Piece("dirty", 3, Body, Body, Dirt);

        var dressed = Assert.Single(Fallout4BodySlots.Dress([body], [plain]));
        Assert.Equal("plain", dressed.MeshPath);
        Assert.Same(OldSkin, dressed.FalloutArmature!.TextureSet);
        Assert.Equal(OldSkin.FormId, dressed.FalloutArmature.TextureSetFormId);
        Assert.Equal(2u, dressed.FalloutArmature.ArmorFormId);
        Assert.Null(plain.FalloutArmature!.TextureSet);

        Assert.Same(dirty, Assert.Single(Fallout4BodySlots.Dress([body], [dirty])));
    }

    [Fact]
    public void ASlotWithoutASkinTextureGivesNone()
    {
        var body = Piece("body", SkinArmor, Body | Hands, Body, OldSkin);
        var hands = Piece("hands", SkinArmor, Body | Hands, Hands);
        var gloves = Piece("gloves", 2, Hands, Hands);

        Assert.Equal([gloves, body], Fallout4BodySlots.Dress([body, hands], [gloves]));
    }

    /// <summary>Two clothes whose records share no slot, but whose meshes do: the priority decides.</summary>
    [Theory]
    [InlineData(5, 3, "first")]
    [InlineData(3, 5, "first,second")]
    [InlineData(4, 4, "first")]
    public void ASharedMeshSlotGoesToTheHigherPriority(int first, int second, string drawn)
    {
        ArgumentNullException.ThrowIfNull(drawn);
        var pipBoy = Piece("first", 2, 0x10, 0x18, priority: first);
        var shirt = Piece("second", 3, 8, 8, priority: second);

        Assert.Equal(drawn.Split(','), Fallout4BodySlots.Dress([], [pipBoy, shirt]).Select(static piece => piece.MeshPath));
    }

    [Fact]
    public void TwoMeshesOfOneRecordOnTheSameSlotLeaveTheFirstOn()
    {
        var hat = Piece("hat", 2, 1, 1);
        var other = Piece("other", 2, 1, 1);

        Assert.Same(hat, Assert.Single(Fallout4BodySlots.Dress([], [hat, other])));
    }

    /// <summary>MacCready's outfit lists raider clothes before his own; he wears his own.</summary>
    [Fact]
    public void ALaterRecordTakesOffTheEarlierOnesItSharesASlotWith()
    {
        var slots = new Dictionary<uint, uint> { [1] = 0x8, [2] = 0x40000008, [3] = 0x1, [4] = 0x40000000 };

        Assert.Equal([2u, 3u], Fallout4BodySlots.StayOn([1, 2, 3], armor => slots[armor]));
        Assert.Equal([1u, 4u], Fallout4BodySlots.StayOn([2, 1, 4], armor => slots[armor]));
        Assert.Equal([3u], Fallout4BodySlots.StayOn([3, 3], armor => slots[armor]));
    }

    private static EquippedItem Piece(string path, uint armor, uint armorSlots, uint slots,
        TextureSetRecord? skin = null, int priority = 0)
    {
        return new EquippedItem
        {
            MeshPath = path,
            BipedFlags = slots,
            FalloutArmature = new FalloutActorArmature(armor, armor + 0x50, skin?.FormId, skin)
            {
                ArmorBipedFlags = armorSlots,
                Priority = (byte)priority
            }
        };
    }
}
