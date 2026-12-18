using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.RecordModel;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Schema;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Games;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Tes3.Tes3Bytes;

namespace BethesdaMultitool.Tests.Core.Formats.Tes3;

/// <summary>
///     The Morrowind schema's named enums: a class, a spell and an NPC decode with their coded values named, and the
///     name tables equal what TES3-CODED-VALUES/oracle/mw_coded_values_oracle.py read in the Steam Morrowind.exe and
///     its three masters (the SHA-256 of each list's names joined by line feeds, as the oracle prints it).
/// </summary>
public sealed class Tes3NamedEnumsTests
{
    /// <summary>
    ///     Acrobat's CLDT as Morrowind.esm stores it: Agility and Endurance, Stealth, five (minor, major) skill pairs,
    ///     playable. Near miss: the generated schema alone printed every one of these as its number.
    /// </summary>
    [Fact]
    public void AClassNamesItsAttributesSpecializationAndSkills()
    {
        var data = Join(S32(3), S32(5), S32(2), S32(25), S32(20), S32(11), S32(8), S32(7), S32(23), S32(26),
            S32(19), S32(21), S32(17), U32(1), U32(0));
        var nodes = Decode("CLAS", Sub("NAME", Z("Acrobat")), Sub("FNAM", Z("Acrobat")), Sub("CLDT", data));

        Assert.Equal(["Agility (3)", "Endurance (5)"], Values(nodes, "Attribute"));
        Assert.Equal(["Stealth (2)"], Values(nodes, "Specialization"));
        Assert.Equal(["Mercantile (24)", "Speechcraft (25)"],
            [Label("CLAS", "Minor Skill", 24), Label("CLAS", "Minor Skill", 25)]);
        Assert.Equal(["Speechcraft (25)", "Alteration (11)", "Spear (7)", "Hand-to-Hand (26)", "Light Armor (21)"],
            Values(nodes, "Minor Skill"));
        Assert.Equal(["Acrobatics (20)", "Athletics (8)", "Marksman (23)", "Sneak (19)", "Unarmored (17)"],
            Values(nodes, "Major Skill"));
        Assert.Equal(["True (1)"], Values(nodes, "Playable"));
    }

    /// <summary>
    ///     Fireball's effect: Fire Damage on a target, no skill or attribute (-1). Near miss: index 14 read one off is
    ///     Open (13) or Shock Damage (15).
    /// </summary>
    [Fact]
    public void ASpellNamesItsEffect()
    {
        var effect = Join([0x0E, 0x00, 0xFF, 0xFF], U32(2), U32(5), U32(1), U32(2), U32(20));
        var nodes = Decode("SPEL", Sub("NAME", Z("fireball")), Sub("FNAM", Z("Fireball")),
            Sub("SPDT", Join(U32(0), U32(5), U32(1))), Sub("ENAM", effect));

        Assert.Equal(["Fire Damage (14)"], Values(nodes, "Magic Effect"));
        Assert.Equal(["None (-1)"], Values(nodes, "Skill"));
        Assert.Equal(["None (-1)"], Values(nodes, "Attribute"));
    }

    /// <summary>
    ///     A Greeting 0 response of Morrowind.esm as stored (227322281661726892, a guard's line): its type and sex are
    ///     named, and its two conditions each hold their parts and their value, an INTV after the first and an FLTV
    ///     after the second. Near miss: each condition was a list of its own and both values were raw bytes
    ///     ("INTV: &lt;4 bytes&gt;"); position, type, function and operator were the stored character codes.
    /// </summary>
    [Fact]
    public void AResponseNamesItsConditionsAndKeepsTheirValues()
    {
        var nodes = Decode("INFO", Sub("INAM", Z("227322281661726892")), Sub("PNAM", Z("5532282632337618941")),
            Sub("NNAM", Z("62342927712254319")), Sub("DATA", [2, 0, 0, 0, 0, 0, 0, 0, 0xFF, 0xFF, 0xFF, 0]),
            Sub("CNAM", Z("Guard")), Sub("SCVR", "01490"u8.ToArray()), Sub("INTV", S32(1)),
            Sub("SCVR", "12fX1CharGenState"u8.ToArray()), Sub("FLTV", F32(-1f)));

        Assert.Equal(["Greeting (2)"], Values(nodes, "Dialog Type"));
        Assert.Equal(["None (-1)"], Values(nodes, "Sex"));
        Assert.Equal("2 item(s)", Assert.Single(nodes, node => node.Label == "Conditions").Value);
        Assert.Equal(["0 (48)", "1 (49)"], Values(nodes, "Position"));
        Assert.Equal(["Function (49)", "Global (50)"], Values(nodes, "Type"));
        Assert.Equal(["Alarmed (14644)", "fX (22630)"], Values(nodes, "Function"));
        Assert.Equal(["= (48)", "!= (49)"], Values(nodes, "Operator"));
        Assert.Equal(["CharGenState"], Values(nodes, "Variable/Object"));
        Assert.Equal(["1", "-1"], Values(nodes, "Value"));
        Assert.DoesNotContain(nodes, node => node.Label is "INTV" or "FLTV");
    }

    /// <summary>
    ///     NPC_ NPDT stores its 27 skill bytes in index order, so byte 24 is Mercantile and byte 25 Speechcraft
    ///     (xEdit's field names, which the generated schema copies, swap them). Measured by the oracle: over
    ///     Morrowind.esm's 908 NPCs with a full NPDT, bytes 24 and 25 against the class's major and minor skills agree
    ///     25,245 to 1,912 in index order and 22,146 to 4,067 swapped; SKIL INDX 24 describes Mercantile.
    /// </summary>
    [Fact]
    public void NpcSkillBytesAreNamedInIndexOrder()
    {
        var npc = Schema()["NPC_"];
        var skills = Walk(npc.Members).OfType<StructDef>().Single(member => member.Name == "Skills");
        var names = skills.Members.Select(member => member.Name).ToArray();

        Assert.Equal<string?>(Tes3RecordLabels.Skills, names);
        Assert.Equal("Mercantile", names[24]);
        Assert.Equal("Speechcraft", names[25]);
        var generated = Walk(Tes3Schema().Single(record => record.Signature == "NPC_").Members).OfType<StructDef>()
            .Single(member => member.Name == "Skills").Members.Select(member => member.Name).ToArray();
        Assert.Equal("Speechcraft", generated[24]);
        Assert.Equal("Mercantile", generated[25]);
    }

    /// <summary>
    ///     Every named enum or flags field of the Morrowind schema has its table but wbFRMRToString (a reference
    ///     index). Near miss: only the ones the generator inlines (the field's InlineEnum) had names before.
    /// </summary>
    [Fact]
    public void EveryNamedEnumHasItsTable()
    {
        var records = EsmSchemas.ForGame(BethesdaGame.Morrowind);
        Assert.NotNull(records);
        var fields = records.SelectMany(record => Walk(record.Members)).OfType<FieldDef>()
            .Where(field => field.EnumRefName is not null).ToList();

        Assert.Equal(48, fields.Count);
        Assert.All(fields.Where(field => field.EnumRefName != "wbFRMRToString"),
            field => Assert.True(field.InlineEnum is not null || field.InlineFlags is not null, field.Name));
        Assert.Null(Assert.Single(fields, field => field.EnumRefName == "wbFRMRToString").InlineEnum);
    }

    /// <summary>
    ///     The tables equal the game's names as the oracle read them. Skills: the oracle's list has the game's
    ///     Hand-to-hand where the views keep Hand-to-Hand.
    /// </summary>
    [Fact]
    public void TheTablesAreTheGamesNames()
    {
        Assert.Equal(143, Tes3NamedEnums.MagicEffects.Length);
        Assert.Equal("1495b810f7029a5db66e17d40487eca1f967f72d3b0d3c7f32429a68010f1aec",
            Sha(Tes3NamedEnums.MagicEffects));
        Assert.Equal("e2cfc5c42733f21b0257ed65a5fb1cf3993c43250e41039b93e45384afd0965f",
            Sha(Tes3RecordLabels.Attributes));
        Assert.Equal("e65c6befa2096d9143bda40d8ac1ef88cb6f360e2d7708bd402d5d75d54c12f2",
            Sha(Tes3NamedEnums.Specializations));
        string[] skills = [.. Tes3RecordLabels.Skills[..26], "Hand-to-hand"];
        Assert.Equal("e53f31a62fd3ac531c468854067404342af33a592d23d67381aed0cb751137c5", Sha(skills));
        Assert.Equal(("Fire Damage", "SlowFall", "Call Wolf", "sEffectSummonCreature05"),
            (Tes3NamedEnums.MagicEffects[14], Tes3NamedEnums.MagicEffects[11], Tes3NamedEnums.MagicEffects[138],
                Tes3NamedEnums.MagicEffects[142]));
    }

    private static string Label(string signature, string field, long value)
    {
        var def = Walk(Schema()[signature].Members).OfType<FieldDef>().First(member => member.Name == field);
        var meaning = SchemaRecordDecoder.CodedParts(def, value);
        return $"{meaning.Meaning} ({meaning.Code})";
    }

    private static IReadOnlyDictionary<string, RecordDef> Schema()
    {
        var schema = EsmSchemas.IndexForGame(BethesdaGame.Morrowind);
        Assert.NotNull(schema);
        return schema;
    }

    private static IReadOnlyList<RecordDef> Tes3Schema() =>
        BethesdaMultitool.Core.Formats.Esm.RecordModel.Generated.Tes3Schema.Records;

    private static List<DecodedNode> Decode(string signature, params RawSubrecord[] subrecords)
    {
        return [.. Flatten(SchemaRecordDecoder.Decode(Schema()[signature], subrecords, tes3Text: true))];
    }

    /// <summary>The values of the nodes labeled <paramref name="label" />, array elements ("label [n]") too.</summary>
    private static List<string?> Values(IEnumerable<DecodedNode> nodes, string label)
    {
        return
        [
            .. nodes.Where(node =>
                    node.Label == label || node.Label.StartsWith(label + " [", StringComparison.Ordinal))
                .Select(node => node.Value)
        ];
    }

    private static IEnumerable<DecodedNode> Flatten(IEnumerable<DecodedNode> nodes)
    {
        return nodes.SelectMany(node => Flatten(node.Children).Prepend(node));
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

    private static string Sha(IEnumerable<string> names)
    {
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', names))));
    }
}
