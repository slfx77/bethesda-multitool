using System.Text;
using BethesdaMultitool.Core.Formats.Tactics;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Tactics;

/// <summary>
///     Vectors for Fallout Tactics' <c>.ent</c> / <c>.chr</c> property bags, shaped after
///     <c>entities_0.bos</c> measured 2026-09-06: 1,498 entities (23,740 properties) and 39
///     characters (886), every one consumed exactly; and after the 1.27 patch's four loose
///     enhancer <c>.ent</c> files, whose type name and one property name are written wide
///     (TAC-RECORDS-2, 2026-11-30).
/// </summary>
public sealed class TacticsPropertyBagTests
{
    private static readonly string[] WideBagNames = ["ValueBase", "esbin"];

    private static byte[] Bag(string kind, (string Name, uint Type, byte[] Value)[] properties,
        string tag = "<entity>", char version = '2', int trailing = 0)
    {
        var b = new List<byte>();
        b.AddRange(Encoding.ASCII.GetBytes(tag));
        b.Add(0);
        b.Add((byte)version);
        b.Add(0);
        b.AddRange(BitConverter.GetBytes((uint)kind.Length));
        b.AddRange(Encoding.ASCII.GetBytes(kind));

        b.AddRange("<esh>"u8);
        b.Add(0);
        b.Add((byte)'1');
        b.Add(0);
        b.AddRange(BitConverter.GetBytes((uint)properties.Length));

        foreach (var (name, type, value) in properties)
        {
            b.AddRange(BitConverter.GetBytes((uint)name.Length));
            b.AddRange(Encoding.ASCII.GetBytes(name));
            b.AddRange(BitConverter.GetBytes(type));
            b.AddRange(BitConverter.GetBytes((uint)value.Length));
            b.AddRange(value);
        }

        b.AddRange(new byte[trailing]);
        return [.. b];
    }

    [Fact]
    public void Parse_ReadsEveryPropertyFromItsOwnDeclaredSize()
    {
        var bag = TacticsPropertyBag.Parse(
            Bag("Actor",
            [
                ("Display Name", 4, Encoding.ASCII.GetBytes("Raider")),
                ("XP Reward", 3, [10, 0, 0, 0])
            ]), "raider.ent");

        Assert.Equal("Actor", bag.Kind);
        Assert.Equal(2, bag.Properties.Count);
        Assert.Equal("Display Name", bag.Properties[0].Name);
        Assert.Equal("Raider", bag.Properties[0].AsText);
        Assert.Equal(3u, bag.Properties[1].Type);
    }

    [Fact]
    public void Parse_NeedsNoTypeSizeTableEvenForTheNestedType()
    {
        // ⛔ The backlog called for a type-size table and for type 11 to be walked as a recursive
        // nested <esh>. Both are wrong: `size` already spans the nested content, and the special
        // case parses only 107 of the 1,498 retail files while the flat reading parses all of them.
        // Here type 11's payload IS a nested block, and the flat walk still consumes it.
        var nested = Bag("Inner", [("Leaf", 3, [1, 2, 3, 4])])[..];
        var bag = TacticsPropertyBag.Parse(
            Bag("Actor", [("Attached", 11, nested), ("After", 2, [9, 9, 9, 9])]), "x.ent");

        Assert.Equal(2, bag.Properties.Count);
        Assert.Equal(11u, bag.Properties[0].Type);
        Assert.Equal(nested.Length, bag.Properties[0].Value.Length);
        Assert.Equal("After", bag.Properties[1].Name);
    }

    [Fact]
    public void Parse_ReadsACharacterAsItsFlagByteAndAWholeEntity()
    {
        // Every retail .chr is <character> v1, one flag byte (0), then a whole <entity> v2 with its type name and
        // bag; FUN_005e92a0 takes the entity branch on a zero flag. Near miss: reading the type name straight after
        // the <character> tag, as an <entity> file has it, takes the flag byte as the first byte of a length.
        var bag = TacticsPropertyBag.Parse(
            Character(0, Bag("Actor", [("Race Type", 3, [1, 0, 0, 0])])), "hero.chr");

        Assert.Equal("Actor", bag.Kind);
        Assert.True(bag.IsCharacter);
        Assert.Equal((byte)0, bag.CharacterFlag);
        Assert.Equal("Race Type", Assert.Single(bag.Properties).Name);
        Assert.False(TacticsPropertyBag.Parse(Bag("Actor", []), "raider.ent").IsCharacter);
    }

    [Fact]
    public void Parse_RefusesACharacterWhoseFlagIsNotZero()
    {
        // Only the zero flag's branch is read; another flag takes a branch nothing here reads.
        var error = Assert.Throws<InvalidDataException>(() =>
            TacticsPropertyBag.Parse(Character(1, Bag("Actor", [])), "hero.chr"));
        Assert.Contains("flag byte is 1", error.Message, StringComparison.Ordinal);

        // The <character> tag followed straight by a type name (the shape an <entity> file has) is refused too.
        Assert.Throws<InvalidDataException>(() =>
            TacticsPropertyBag.Parse(Bag("Player", [("Race Type", 3, [1, 0, 0, 0])], "<character>"), "hero.chr"));
    }

    [Fact]
    public void Parse_ReadsAWideTypeNameAndAWidePropertyName()
    {
        // The 1.27 patch's loose doctorsBag.ent: <entity> v2, the type name 0x8000000F + "SkillConsumable" in
        // UTF-16LE, and an <esh> whose last property name is 0x80000005 + "esbin" in UTF-16LE. Near miss: an
        // ASCII-only walk reads 0x80000005 as a 2 GB name and refuses the copy the game loads.
        var bytes = TacticsSyntheticBytes.Concat(
            TacticsSyntheticBytes.Tag("entity", "2"),
            TacticsSyntheticBytes.Wide("SkillConsumable"),
            TacticsSyntheticBytes.Tag("esh", "1"),
            TacticsSyntheticBytes.U32(2),
            TacticsSyntheticBytes.Ascii("ValueBase"),
            TacticsSyntheticBytes.U32(3),
            TacticsSyntheticBytes.U32(4),
            TacticsSyntheticBytes.U32(1000),
            TacticsSyntheticBytes.Wide("esbin"),
            TacticsSyntheticBytes.U32(11),
            TacticsSyntheticBytes.U32(4),
            TacticsSyntheticBytes.U32(0));

        var bag = TacticsPropertyBag.Parse(bytes, "doctorsBag.ent");

        Assert.Equal("SkillConsumable", bag.Kind);
        Assert.Equal(WideBagNames, bag.Properties.Select(property => property.Name));
        Assert.Equal(11u, bag.Properties[1].Type);
    }

    [Fact]
    public void TryParseBlock_ReadsABareBlockThatTilesAndRefusesOneThatDoesNot()
    {
        // A type 11 payload's body: an <esh> with no outer tag. It must end where the bytes end.
        var block = TacticsSyntheticBytes.Concat(
            TacticsSyntheticBytes.Tag("esh", "1"),
            TacticsSyntheticBytes.U32(1),
            TacticsSyntheticBytes.Ascii("strength"),
            TacticsSyntheticBytes.U32(3),
            TacticsSyntheticBytes.U32(4),
            TacticsSyntheticBytes.U32(6));

        Assert.True(TacticsPropertyBag.TryParseBlock(block, "Stats", out var properties, out var error), error);
        Assert.Equal("strength", Assert.Single(properties).Name);

        byte[] trailing = [.. block, 0];
        Assert.False(TacticsPropertyBag.TryParseBlock(trailing, "Stats", out _, out error));
        Assert.Contains("end at", error, StringComparison.Ordinal);
        Assert.False(TacticsPropertyBag.TryParseBlock("<actor>\01\0"u8.ToArray(), "esbin", out _, out _));
    }

    [Fact]
    public void Parse_RejectsTrailingBytes()
    {
        // The properties must consume the file exactly — that is what makes the walk a proof.
        var error = Assert.Throws<InvalidDataException>(() =>
            TacticsPropertyBag.Parse(Bag("Actor", [("A", 3, [1, 2, 3, 4])], trailing: 4), "bad.ent"));
        Assert.Contains("end at", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_RejectsAPayloadThatRunsPastTheFile()
    {
        var bytes = Bag("Actor", [("A", 3, [1, 2, 3, 4])]);
        bytes[^8] = 0xFF; // inflate the declared size

        Assert.Throws<InvalidDataException>(() => TacticsPropertyBag.Parse(bytes, "bad.ent"));
    }

    [Fact]
    public void Parse_RejectsSomethingThatIsNotAPropertyBag()
    {
        Assert.Throws<InvalidDataException>(() => TacticsPropertyBag.Parse("<zar>\0"u8.ToArray(), "x.zar"));
    }

    [Fact]
    public void Find_ReturnsThePropertyByName()
    {
        var bag = TacticsPropertyBag.Parse(
            Bag("Actor", [("Sprite", 4, Encoding.ASCII.GetBytes("raider"))]), "x.ent");

        Assert.Equal("raider", bag.Find("Sprite")!.Value.AsText);
        Assert.Null(bag.Find("Missing"));
    }

    [Fact]
    public void IsPropertyBag_RecognisesBothTags()
    {
        Assert.True(TacticsPropertyBag.IsPropertyBag(Bag("A", [])));
        Assert.True(TacticsPropertyBag.IsPropertyBag(Bag("A", [], "<character>")));
        Assert.False(TacticsPropertyBag.IsPropertyBag("<zar>"u8.ToArray()));
    }

    /// <summary>A <c>&lt;character&gt;</c> v1 file: the tag, a flag byte, then a whole entity file.</summary>
    private static byte[] Character(byte flag, byte[] entity)
    {
        return [.. TacticsSyntheticBytes.Tag("character", "1"), flag, .. entity];
    }
}