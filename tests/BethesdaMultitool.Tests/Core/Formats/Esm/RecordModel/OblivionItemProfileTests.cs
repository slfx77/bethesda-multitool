using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles;
using BethesdaMultitool.Core.Formats.Esm.RecordModel;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.RecordModel;

/// <summary>
///     Default-suite cases for the Oblivion branch of the WEAP and ARMO profiles (OB-WEAP-SHOW, 2026-11-17;
///     <see cref="OblivionItemProfileFields" />). Every case runs synthetic subrecords through the real
///     <see cref="SchemaRecordDecoder" /> with the generated Oblivion schema, builds the profile, and writes every
///     expected row out literally. The near miss is the New Vegas reading of the same tree, which is what `show` and
///     the Records panel printed for every Oblivion weapon and armor before (a katana as "Hand-to-Hand", damage 0, a
///     clip size): each case asserts that reading too, so it fails if the Oblivion branch is not taken. The Records
///     panel's rows are checked through its own adapter (RecordDetailPropertyAdapter.Convert, PanelRowRules): a coded
///     row shows its meaning and keeps the stored code under Advanced.
/// </summary>
public sealed class OblivionItemProfileTests
{
    private const uint FormId = 0x000229B3;
    private const uint Enchantment = 0x00092768;
    private const uint Script = 0x00012345;

    // Every row a New Vegas weapon has and an Oblivion weapon must not show.
    private static readonly string[] FalloutOnlyWeaponRows =
    [
        "Equipment", "Skill", "Critical Chance Multiplier", "Critical Damage", "Attack Speed", "Shots / Sec",
        "Clip Size", "DPS", "Min Range", "Max Range", "Strength Requirement", "Skill Requirement", "Ammo",
        "Projectile", "Critical Effect", "Impact Data Set"
    ];

    // New Vegas's WeaponType names for 0, 1 and 5, which the New Vegas reading would give these bytes.
    private static readonly string[] FalloutTypeNames = ["Hand-to-Hand", "Melee (1H)", "Rifle"];

    [Fact]
    public void Weapon_OblivionData_ReadsEveryFieldAtItsOffset()
    {
        var tree = Decode("WEAP",
            ("EDID", Text("WeapElvenLongSword")),
            ("FULL", Text("Elven Long Sword")),
            ("MODL", Text(@"Weapons\Elven\LongSword.NIF")),
            ("ICON", Text(@"Weapons\ElvenLongsword.dds")),
            ("SCRI", U32(Script)),
            ("ENAM", U32(Enchantment)),
            ("ANAM", new byte[] { 0x1A, 0x04 }),
            ("DATA", WeaponData(3, 0.9f, 1.3f, 1, 420, 396, 36f, 18)));

        var model = Weapon(tree, BethesdaGame.Oblivion);

        // Type 3 and the flag 1 differ, so a Type / flag mix-up reads "Blade Two Hand" or "No".
        Assert.Equal("Blunt Two Hand", Row(model, "Type"));
        Assert.Equal("Blunt Two Hand", Entry(model, "Type")?.CodeMeaning);
        Assert.Equal("3", Entry(model, "Type")?.CodeText);
        Assert.Equal("18", Row(model, "Damage"));
        Assert.Equal("0.90", Row(model, "Speed"));
        Assert.Equal("1.30", Row(model, "Reach"));
        Assert.Equal("Yes", Row(model, "Ignores Normal Weapon Resistance"));
        Assert.Equal("36.0", Row(model, "Weight"));
        Assert.Equal("420", Row(model, "Value"));
        Assert.Equal("396", Row(model, "Health"));
        Assert.Equal(Enchantment, Entry(model, "Enchantment")?.LinkedFormId);
        Assert.Equal("1050", Row(model, "Enchantment Points"));
        Assert.Equal(Script, Entry(model, "Script")?.LinkedFormId);
        Assert.Equal(@"Weapons\Elven\LongSword.NIF", Row(model, "Model"));
        Assert.Equal(@"Weapons\ElvenLongsword.dds", Row(model, "Inventory Icon"));
        Assert.All(FalloutOnlyWeaponRows, label => Assert.Null(Entry(model, label)));

        // The Records panel: the type's name up front, its stored number under Advanced.
        var panel = RecordDetailPropertyAdapter.Convert(model);
        Assert.Equal("Blunt Two Hand", PanelValue(panel, "Type", advanced: false));
        Assert.Equal("3", PanelValue(panel, "Type", advanced: true));

        // The reading `show` printed before: the New Vegas branch on this tree.
        var head = Weapon(tree, BethesdaGame.FalloutNewVegas);
        Assert.Equal("Hand-to-Hand", Row(head, "Type"));
        Assert.Equal("0", Row(head, "Damage"));
        Assert.Equal("0", Row(head, "Clip Size"));
        Assert.NotNull(Entry(head, "Shots / Sec"));
        Assert.Null(Entry(head, "Reach"));
    }

    [Theory]
    [InlineData(0, "Blade One Hand")]
    [InlineData(1, "Blade Two Hand")]
    [InlineData(2, "Blunt One Hand")]
    [InlineData(3, "Blunt Two Hand")]
    [InlineData(4, "Staff")]
    [InlineData(5, "Bow")]
    [InlineData(6, "Unknown (6)")]
    public void Weapon_OblivionType_NamesTheSixTypes(int type, string expected)
    {
        var model = Weapon(Decode("WEAP", ("DATA", WeaponData((byte)type, 1f, 1f, 0, 5, 50, 2f, 7))),
            BethesdaGame.Oblivion);

        Assert.Equal(expected, Row(model, "Type"));
        // Near miss: New Vegas's WeaponType names (0 "Hand-to-Hand", 1 "Melee (1H)", 5 "Rifle").
        Assert.DoesNotContain(Row(model, "Type"), FalloutTypeNames);
    }

    [Fact]
    public void Weapon_OblivionWithoutEnchantment_HasNoEnchantmentRows()
    {
        var model = Weapon(Decode("WEAP", ("DATA", WeaponData(5, 1f, 0f, 0, 105, 200, 13f, 11))),
            BethesdaGame.Oblivion);

        Assert.Equal("Bow", Row(model, "Type"));
        Assert.Equal("11", Row(model, "Damage"));
        Assert.Equal("0.00", Row(model, "Reach"));
        Assert.Equal("13.0", Row(model, "Weight"));
        Assert.Equal("No", Row(model, "Ignores Normal Weapon Resistance"));
        Assert.Null(Entry(model, "Enchantment"));
        Assert.Null(Entry(model, "Enchantment Points"));
        Assert.Null(Entry(model, "Script"));
    }

    [Theory]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    [InlineData(BethesdaGame.Fallout3)]
    public void Weapon_FalloutData_KeepsTheFalloutRows(BethesdaGame game)
    {
        // A 15-byte Fallout DATA: Value 45, Health 100, Weight 3.0, Base Damage 18, Clip Size 12. (The New Vegas
        // branch formats its floats in the current culture, so only the integer rows are pinned.)
        var data = new byte[15];
        BinaryPrimitives.WriteInt32LittleEndian(data, 45);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(4), 100);
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(8), 3f);
        BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(12), 18);
        data[14] = 12;

        var tree = SchemaRecordDecoder.Decode(EsmSchemas.IndexForGame(game)!["WEAP"],
            [new RawSubrecord("DATA", data)], game: game);
        var model = Weapon(tree, game);

        Assert.Equal("18", Row(model, "Damage"));
        Assert.Equal("12", Row(model, "Clip Size"));
        Assert.Equal("45", Row(model, "Value"));
        Assert.Equal("100", Row(model, "Health"));
        Assert.Equal("Hand-to-Hand", Row(model, "Type"));
        // Near miss: the Oblivion branch on a Fallout tree has no Clip Size and a Reach row.
        Assert.Null(Entry(model, "Reach"));
        Assert.Null(Entry(model, "Enchantment Points"));
    }

    [Fact]
    public void Armor_OblivionData_ReadsRatingFlagsAndModels()
    {
        var tree = Decode("ARMO",
            ("EDID", Text("SE32CirionsHelmet4")),
            ("FULL", Text("Count Cirion's Helmet")),
            ("ENAM", U32(Enchantment)),
            ("BMDT", new byte[] { 0x03, 0x00, 0x80, 0x00 }),
            ("MODL", Text(@"Armor\Madness\HelmetCirion.NIF")),
            ("MODB", new byte[] { 0xFC, 0x4D, 0x68, 0x41 }),
            ("MOD2", Text(@"Armor\Madness\HelmetCirion_gnd.NIF")),
            ("MO2B", new byte[] { 0xFC, 0x4D, 0x68, 0x41 }),
            ("ICON", Text(@"Armor\Madness\M\SE32CirionsHelmet.dds")),
            ("DATA", ArmorData(575, 400, 775, 9.8f)));

        var model = Armor(tree, BethesdaGame.Oblivion);

        Assert.Equal("5.75", Row(model, "Armor Rating"));
        Assert.Equal("9.8", Row(model, "Weight"));
        Assert.Equal("400", Row(model, "Value"));
        Assert.Equal("775", Row(model, "Health"));
        Assert.Equal("0x0003 (Head, Hair)", Row(model, "Biped Flags"));
        Assert.Equal("0x80 (Heavy armor)", Row(model, "General Flags"));
        Assert.Equal("Head, Hair", Entry(model, "Biped Flags")?.CodeMeaning);
        Assert.Equal("0x0003", Entry(model, "Biped Flags")?.CodeText);
        Assert.Equal("Heavy armor", Entry(model, "General Flags")?.CodeMeaning);
        Assert.Equal("0x80", Entry(model, "General Flags")?.CodeText);
        Assert.Equal("575", Entry(model, "Armor Rating")?.CodeText);
        Assert.Equal(Enchantment, Entry(model, "Enchantment")?.LinkedFormId);
        Assert.Null(Entry(model, "Enchantment Points"));
        Assert.Equal(@"Armor\Madness\HelmetCirion.NIF", Row(model, "Male Biped Model"));
        Assert.Equal(@"Armor\Madness\HelmetCirion_gnd.NIF", Row(model, "Male World Model"));
        Assert.Equal(@"Armor\Madness\M\SE32CirionsHelmet.dds", Row(model, "Male Icon"));
        Assert.Null(Entry(model, "Female Biped Model"));
        Assert.Null(Entry(model, "Damage Threshold"));
        Assert.Null(Entry(model, "Damage Resistance"));
        Assert.Null(Entry(model, "Equipment Type"));

        // The Records panel: the slots, flags and rating up front; the stored codes under Advanced.
        var panel = RecordDetailPropertyAdapter.Convert(model);
        Assert.Equal("Head, Hair", PanelValue(panel, "Biped Flags", advanced: false));
        Assert.Equal("0x0003", PanelValue(panel, "Biped Flags", advanced: true));
        Assert.Equal("Heavy armor", PanelValue(panel, "General Flags", advanced: false));
        Assert.Equal("0x80", PanelValue(panel, "General Flags", advanced: true));
        Assert.Equal("5.75", PanelValue(panel, "Armor Rating", advanced: false));
        Assert.Equal("575", PanelValue(panel, "Armor Rating", advanced: true));

        // The reading `show` printed before: the New Vegas branch on this tree.
        var head = Armor(tree, BethesdaGame.FalloutNewVegas);
        Assert.NotNull(Entry(head, "Damage Threshold"));
        Assert.Equal("0", Row(head, "Damage Resistance"));
        Assert.Null(Entry(head, "Armor Rating"));
    }

    [Theory]
    [InlineData(15.75f, "15.75")]
    [InlineData(110.25f, "110.25")]
    [InlineData(9.8f, "9.8")]
    [InlineData(2f, "2.0")]
    public void Armor_OblivionWeight_KeepsItsSecondDecimal(float weight, string expected)
    {
        var model = Armor(Decode("ARMO", ("DATA", ArmorData(1000, 75, 300, weight))), BethesdaGame.Oblivion);

        // Near miss: one decimal ("F1") reads 15.75 as "15.8" and 110.25 as "110.3" (19 Steam ARMO store such a
        // weight, 0x0007EB0A among them).
        Assert.Equal(expected, Row(model, "Weight"));
        Assert.Equal("10.00", Row(model, "Armor Rating"));
    }

    [Fact]
    public void Armor_OblivionWithoutSlots_HasHexOnlyFlags()
    {
        var model = Armor(
            Decode("ARMO", ("BMDT", new byte[] { 0x00, 0x00, 0x00, 0x00 }), ("DATA", ArmorData(0, 1, 2, 3f))),
            BethesdaGame.Oblivion);

        Assert.Equal("0x0000", Row(model, "Biped Flags"));
        Assert.Equal("0x00", Row(model, "General Flags"));
        Assert.Null(Entry(model, "Biped Flags")?.CodeMeaning);
        Assert.Equal("0.00", Row(model, "Armor Rating"));
    }

    private static byte[] WeaponData(
        byte type, float speed, float reach, uint flags, uint value, uint health, float weight, ushort damage)
    {
        var data = new byte[30];
        data[0] = type;
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(4), speed);
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(8), reach);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(12), flags);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(16), value);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(20), health);
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(24), weight);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(28), damage);
        return data;
    }

    private static byte[] ArmorData(ushort armor, uint value, uint health, float weight)
    {
        var data = new byte[14];
        BinaryPrimitives.WriteUInt16LittleEndian(data, armor);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(2), value);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(6), health);
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(10), weight);
        return data;
    }

    private static byte[] Text(string value)
    {
        return Encoding.ASCII.GetBytes(value + "\0");
    }

    private static byte[] U32(uint value)
    {
        var data = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(data, value);
        return data;
    }

    private static IReadOnlyList<DecodedNode> Decode(
        string recordType, params (string Signature, byte[] Data)[] subrecords)
    {
        return SchemaRecordDecoder.Decode(EsmSchemas.IndexForGame(BethesdaGame.Oblivion)![recordType],
            subrecords.Select(s => new RawSubrecord(s.Signature, s.Data)).ToList(), game: BethesdaGame.Oblivion);
    }

    private static RecordDetailModel Weapon(IReadOnlyList<DecodedNode> tree, BethesdaGame game)
    {
        return new WeaponProfile().Build(FormId, "Weapon", null, tree, game, FormIdResolver.Empty, null);
    }

    private static RecordDetailModel Armor(IReadOnlyList<DecodedNode> tree, BethesdaGame game)
    {
        return new ArmorProfile().Build(FormId, "Armor", null, tree, game, FormIdResolver.Empty, null);
    }

    private static string? PanelValue(List<EsmPropertyEntry> rows, string name, bool advanced)
    {
        return rows.SingleOrDefault(row => row.Name == name && row.IsAdvanced == advanced)?.Value;
    }

    private static RecordDetailEntry? Entry(RecordDetailModel model, string label)
    {
        return model.Sections.SelectMany(section => section.Entries).SingleOrDefault(entry => entry.Label == label);
    }

    private static string? Row(RecordDetailModel model, string label)
    {
        return Entry(model, label)?.Value;
    }
}
