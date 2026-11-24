using BethesdaMultitool.Core.Formats.Esm.RecordModel.Generated;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Schema;
using BethesdaMultitool.Core.Formats.Tes3;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Tes3;

/// <summary>
///     The Morrowind views' enum and flag names equal the generated schema's inline enums and flags (walked here in
///     <see cref="Tes3Schema.Records" />), so a hand-copied table cannot drift from a regenerated schema; the function
///     names follow xEdit's table with the three corrections, and flags format as the views show them.
/// </summary>
public sealed class Tes3RecordLabelsTests
{
    [Fact]
    public void WeaponTypesEqualTheSchema()
    {
        var members = FindField("WEAP", "WPDT", "Type").InlineEnum!.Members;

        Assert.Equal(14, members.Count);
        Assert.All(members, member => Assert.Equal(member.Label, Tes3RecordLabels.WeaponType((int)member.Value)));
    }

    [Fact]
    public void ArmorTypesEqualTheSchema()
    {
        var members = FindField("ARMO", "AODT", "Type").InlineEnum!.Members;

        Assert.Equal(11, members.Count);
        Assert.All(members, member => Assert.Equal(member.Label, Tes3RecordLabels.ArmorType(member.Value)));
    }

    [Fact]
    public void BodyPartsEqualTheSchema()
    {
        var members = FindField("ARMO", "INDX", null).InlineEnum!.Members;

        Assert.Equal(27, members.Count);
        Assert.All(members, member => Assert.Equal(member.Label, Tes3RecordLabels.BodyPart((int)member.Value)));
    }

    [Fact]
    public void CreatureTypesEqualTheSchema()
    {
        var members = FindField("CREA", "NPDT", "Type").InlineEnum!.Members;

        Assert.Equal(4, members.Count);
        Assert.All(members, member => Assert.Equal(member.Label, Tes3RecordLabels.CreatureType(member.Value)));
    }

    [Fact]
    public void FlagNamesEqualTheSchema()
    {
        Assert.Equal(Bits(FindField("NPC_", "FLAG", null)), Tes3RecordLabels.NpcFlags);
        Assert.Equal(Bits(FindField("CREA", "FLAG", null)), Tes3RecordLabels.CreatureFlags);
        Assert.Equal(Bits(FindField("WEAP", "WPDT", "Flags")), Tes3RecordLabels.WeaponFlags);
    }

    /// <summary>
    ///     xEdit's values as two characters ("50" is 12341 = 0x3035, Choice), and the three corrections. Near miss: the
    ///     characters in the other order would make "05" Choice and "01" PC Strength.
    /// </summary>
    [Fact]
    public void FunctionNamesReadTheTwoStoredCharacters()
    {
        Assert.Equal("Choice", Tes3RecordLabels.FunctionName("50"));
        Assert.Equal("PC Strength", Tes3RecordLabels.FunctionName("10"));
        Assert.Equal("Alarmed", Tes3RecordLabels.FunctionName("49"));
        Assert.Equal("PC Mysticism", Tes3RecordLabels.FunctionName("25"));
        Assert.Equal("PC Mercantile", Tes3RecordLabels.FunctionName("35"));
        Assert.Equal("PC Security", Tes3RecordLabels.FunctionName("29"));
        Assert.Null(Tes3RecordLabels.FunctionName("99"));
    }

    [Fact]
    public void FlagsListSetBitsInOrderAndNameUnnamedBits()
    {
        Assert.Equal("0x0000000A (Essential, Can Hold Items)",
            Tes3RecordLabels.Flags(0x0A, Tes3RecordLabels.NpcFlags));
        Assert.Equal("0x00A00000 (bit 21, bit 23)", Tes3RecordLabels.Flags(0x00A00000, Tes3RecordLabels.ServiceFlags));
        Assert.Equal("0x00004000 (Training)", Tes3RecordLabels.Flags(0x4000, Tes3RecordLabels.ServiceFlags));
        Assert.Equal("0x00000000", Tes3RecordLabels.Flags(0, Tes3RecordLabels.NpcFlags));
    }

    /// <summary>
    ///     FlagsParts gives Flags' two halves for the record panel: "Essential, Can Hold Items" and "0x0000000A", whose
    ///     "code (meaning)" is Flags' own text; a zero value is "None" beside "0x00000000" (RECORDS-POLISH-1: the
    ///     word the Fallout 3 and New Vegas flag rows read when no bit is set); no parts for an unnamed set bit
    ///     ("bit 21"). Near misses: parts that differ from the text the CLI prints; no parts for 0 (HEAD before).
    /// </summary>
    [Fact]
    public void FlagsPartsAreTheTwoHalvesOfFlags()
    {
        var (meaning, code) = Tes3RecordLabels.FlagsParts(0x0A, Tes3RecordLabels.NpcFlags);
        Assert.Equal("Essential, Can Hold Items", meaning);
        Assert.Equal("0x0000000A", code);
        Assert.Equal(Tes3RecordLabels.Flags(0x0A, Tes3RecordLabels.NpcFlags), $"{code} ({meaning})");
        Assert.Equal((null, null), Tes3RecordLabels.FlagsParts(0x00A00000, Tes3RecordLabels.ServiceFlags));
        Assert.Equal(("None", "0x00000000"), Tes3RecordLabels.FlagsParts(0, Tes3RecordLabels.NpcFlags));
    }

    private static List<(int Bit, string Label)> Bits(FieldDef field)
    {
        return [.. field.InlineFlags!.Bits.Select(bit => (bit.Bit, bit.Label))];
    }

    /// <summary>
    ///     The field named <paramref name="name" /> inside the member whose subrecord is <paramref name="subrecord" />
    ///     (the member itself when <paramref name="name" /> is null).
    /// </summary>
    private static FieldDef FindField(string recordSignature, string subrecord, string? name)
    {
        var record = Assert.Single(Tes3Schema.Records, candidate => candidate.Signature == recordSignature);
        var owner = Walk(record.Members).First(member => member.Signature == subrecord);
        return name is null
            ? Assert.IsType<FieldDef>(owner)
            : Walk([owner]).OfType<FieldDef>().First(field => field.Name == name);
    }

    private static IEnumerable<MemberDef> Walk(IEnumerable<MemberDef> members)
    {
        foreach (var member in members)
        {
            yield return member;
            IReadOnlyList<MemberDef> children = member switch
            {
                StructDef structDef => structDef.Members,
                ArrayDef arrayDef => [arrayDef.Element],
                UnionDef unionDef => unionDef.Variants,
                _ => []
            };
            foreach (var child in Walk(children))
            {
                yield return child;
            }
        }
    }
}
