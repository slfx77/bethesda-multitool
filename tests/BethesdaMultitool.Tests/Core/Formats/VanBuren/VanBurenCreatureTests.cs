using BethesdaMultitool.Core.Formats.VanBuren;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.VanBuren.VanBurenTestFigures;

namespace BethesdaMultitool.Tests.Core.Formats.VanBuren;

/// <summary>
///     What Van Buren's creature and item templates say about somebody's looks, over synthetic templates whose fields
///     that the readers pass over hold values of their own.
/// </summary>
public sealed class VanBurenCreatureTests
{
    /// <summary>
    ///     A creature's parts stand in the game's order of the twelve places, so a hair style is the second pair and a
    ///     vanity item the twelfth. A pair without a name is no part.
    /// </summary>
    [Fact]
    public void ACreature_StatesItsPartsGroupsAndItems()
    {
        var creature = ReadCreature(Creature([
            (VanBurenBodyPart.Hair, "HaiBob", "Hair.tga"), (VanBurenBodyPart.Vanity, "VanRing", string.Empty),
            (VanBurenBodyPart.Feet, string.Empty, "Lost.tga")
        ], ["ArmorSuit.ARM", "Pistol.WEA"], true, ["Gun", string.Empty, "Lamp"]))!;

        Assert.True(creature.Composed);
        Assert.Equal(["Gun", "Lamp"], creature.Groups);
        Assert.Equal([VanBurenBodyPart.Hair, VanBurenBodyPart.Vanity], creature.Parts.Keys.Order());
        Assert.Equal(new VanBurenWornPart("HaiBob", "Hair.tga"), creature.Parts[VanBurenBodyPart.Hair]);
        Assert.Equal(new VanBurenWornPart("VanRing", string.Empty), creature.Parts[VanBurenBodyPart.Vanity]);
        Assert.Equal(["ArmorSuit.ARM", "Pistol.WEA"], creature.Items);
    }

    /// <summary>
    ///     Only a natural weapon's chunk may follow the items. Another version is no creature this reads, and a chunk
    ///     that ends early or late is an error, not a creature without clothes.
    /// </summary>
    [Fact]
    public void ACreature_EndsWithItsItemsOrItsNaturalWeapon()
    {
        var bite = Chunk(VanBurenCreature.NestedTag, 1, static writer => writer.Write(new byte[9]));

        Assert.Equal(["A.ITM"], ReadCreature(Creature([], ["A.ITM"], tail: bite))!.Items);
        Assert.Null(ReadCreature(Creature([], ["A.ITM"], version: 3)));
        Assert.Null(ReadCreature(Item([], [])));
        Assert.Throws<InvalidDataException>(() => ReadCreature(Creature([], ["A.ITM"], tail: new byte[12])));
        Assert.Throws<InvalidDataException>(() => ReadCreature(Chunk(VanBurenCreature.Tag, 4,
            static writer => writer.Write(new byte[200]))));
    }

    /// <summary>
    ///     An item's pairs do not stand in the order of the places: the back follows the body and the hands come third.
    ///     ⚠ Near miss: in the order of a creature's pairs, gloves would sit on the back.
    /// </summary>
    [Fact]
    public void AnItem_StatesWhatItPutsOnAndTakesOff()
    {
        var parts = Enum.GetValues<VanBurenBodyPart>().Select(static part => (part, part + "1", part + ".tga"))
            .ToArray();

        var all = ReadItem(Item(parts, []))!;
        var helmet = ReadItem(Item([(VanBurenBodyPart.Head, "HeaCap", "Cap.tga")],
            [VanBurenBodyPart.Hair, VanBurenBodyPart.Ponytail, VanBurenBodyPart.Vanity]))!;

        Assert.Equal(12, all.Parts.Count);
        Assert.All(all.Parts, static pair => Assert.Equal(new VanBurenWornPart(pair.Key + "1", pair.Key + ".tga"),
            pair.Value));
        Assert.Empty(all.TakesOff);
        Assert.Empty(all.HeldModel);
        Assert.Null(all.Hold);
        Assert.Equal([VanBurenBodyPart.Head], helmet.Parts.Keys);
        Assert.Equal([VanBurenBodyPart.Hair, VanBurenBodyPart.Ponytail, VanBurenBodyPart.Vanity],
            helmet.TakesOff.Order());
    }

    /// <summary>A weapon names the model in the hand, and its class decides how it is held.</summary>
    [Theory]
    [InlineData(0, VanBurenWeaponHold.Unarmed)]
    [InlineData(1, VanBurenWeaponHold.OneHanded)]
    [InlineData(2, VanBurenWeaponHold.TwoHandedR)]
    [InlineData(3, VanBurenWeaponHold.TwoHandedR)]
    [InlineData(4, VanBurenWeaponHold.TwoHandedH)]
    [InlineData(5, VanBurenWeaponHold.TwoHandedS)]
    [InlineData(6, VanBurenWeaponHold.OneHanded)]
    [InlineData(7, VanBurenWeaponHold.TwoHandedO)]
    [InlineData(8, VanBurenWeaponHold.TwoHandedC)]
    [InlineData(9, VanBurenWeaponHold.Unarmed)]
    internal void AWeapon_StatesItsModelAndItsHold(uint weaponClass, VanBurenWeaponHold hold)
    {
        var weapon = ReadItem(Item([], [], "WP_Gun", weaponClass))!;

        Assert.Equal("WP_Gun", weapon.HeldModel);
        Assert.Equal(hold, weapon.Hold);
    }

    /// <summary>An item chunk of another length is an error.</summary>
    [Fact]
    public void AnItem_EndsWithItsChunk()
    {
        var bytes = Item([], [])[0];

        Assert.Throws<InvalidDataException>(() => ReadItem([
            Chunk(VanBurenItem.Tag, 1, writer => writer.Write((byte[])[.. bytes[12..], 0]))
        ]));
        Assert.Throws<InvalidDataException>(() => ReadItem([
            Chunk(VanBurenItem.Tag, 1, writer => writer.Write(bytes[12..^1]))
        ]));
    }

    /// <summary>The first chunk states the skin; one of a version the build does not hold says nothing.</summary>
    [Fact]
    public void TheFirstChunk_StatesTheSkin()
    {
        var bytes = Template("HumMTest", "Skin.tga");

        Assert.Equal("Skin.tga", VanBurenEntityOverride.Read(bytes, Parsed(bytes))!.Skin);
        var chunk = Chunk(VanBurenEntityOverride.Tag, 3, static writer => writer.Write(new byte[40]));
        Assert.Null(VanBurenEntityOverride.Read(chunk, new VanBurenEntityChunk("EEOV", 3, 0, chunk.Length)));
    }

    /// <summary>
    ///     A placed copy of version 0 or 1 ends earlier than a template: the two bytes came with version 1, the
    ///     belongings with version 2.
    /// </summary>
    [Fact]
    public void AnOlderFirstChunk_EndsEarlier()
    {
        Assert.Equal(("One", "S.tga", 0), Read(0, []));
        Assert.Equal(("One", "S.tga", 0), Read(1, [1, 1]));
        Assert.Equal(("One", "S.tga", 1), Read(2, [1, 1, 1, 0, 0, 0, 1, 0, (byte)'K']));
        Assert.Throws<InvalidDataException>(() => Read(1, []));
        Assert.Throws<InvalidDataException>(() => Read(0, [1, 1]));

        static (string Name, string Skin, int Belongings) Read(uint version, byte[] end)
        {
            byte[] body =
            [
                3, 0, .. "One"u8, .. new byte[11], 1, 0, (byte)'T', 0, 0, 1, 0, 0, 0, 1, 0, (byte)'P', 9, 0, 0, 0,
                .. new byte[5], 5, 0, .. "S.tga"u8, 1, 1, 0, (byte)'L', .. end
            ];
            var chunk = Chunk(VanBurenEntityOverride.Tag, version, writer => writer.Write(body));
            var read = VanBurenEntityOverride.Read(chunk,
                new VanBurenEntityChunk(VanBurenEntityOverride.Tag, version, 0, chunk.Length))!;
            return (read.Name, read.Skin, read.Belongings.Count);
        }
    }

    private static VanBurenEntityTemplate Parsed(byte[] bytes)
    {
        return VanBurenEntityTemplate.Parse(bytes, "Test");
    }

    private static VanBurenCreature? ReadCreature(params byte[][] chunks)
    {
        var bytes = Template("HumMTest", string.Empty, chunks);
        return VanBurenCreature.Read(bytes, Parsed(bytes));
    }

    private static VanBurenItem? ReadItem(params byte[][] chunks)
    {
        var bytes = Template("GD_Test", string.Empty, chunks);
        return VanBurenItem.Read(bytes, Parsed(bytes));
    }
}
