using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles;
using BethesdaMultitool.Core.Formats.Esm.RecordModel;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.RecordModel;

/// <summary>
///     Default-suite cases for the Skyrim branch of the WEAP and ARMO profiles (SK-VIEWS-2,
///     <see cref="SkyrimItemProfileFields" />). The subrecords are retail records as the three masters store them
///     (SK-VIEWS-2 measure/fixture-bytes.txt, tools/fixture_bytes.py): Firiniel's End (DB05ElvenBow 00017059), the Iron
///     Helmet (00012E4D) and the Elven Shield of Eminent Blocking (0010FC28), each from the original PC master, the
///     Xbox 360 master and, where its layout differs, Special Edition's, plus SkinDraugr's 8-byte BODT (00016EE3).
///     The synthetic variants (two CRDTs with an effect, the zeroed DNAMs of three theories) are marked so. They go
///     through the real <see cref="SchemaRecordDecoder" /> with the generated Skyrim schema and the registered
///     profile, the route the Records panel and `show` take. The near miss of each case is the reading every Skyrim
///     weapon and armor took before: the New Vegas branch, which the same tree still reaches when its game is unknown
///     (a memory dump).
/// </summary>
public sealed class SkyrimItemProfileTests
{
    private const uint BowFormId = 0x00017059;
    private const uint HelmetFormId = 0x00012E4D;
    private const uint ShieldFormId = 0x0010FC28;

    // Every row a New Vegas weapon has and a Skyrim weapon must not show.
    private static readonly string[] FalloutOnlyWeaponRows =
    [
        "Health", "Clip Size", "Shots / Sec", "DPS", "Strength Requirement", "Skill Requirement", "Ammo",
        "Projectile", "Attack Speed", "Min Range", "Max Range", "Critical Chance Multiplier"
    ];

    // DB05ElvenBow on the original PC master (little-endian).
    private static readonly (string Signature, byte[] Data)[] PcBow =
    [
        ("EDID", Z("DB05ElvenBow")),
        ("MODL", Z(@"Weapons\Elven\ElvenBowSkinned.nif")),
        ("EITM", Convert.FromHexString("4B5D0400")),
        ("EAMT", Convert.FromHexString("9001")),
        ("ETYP", Convert.FromHexString("453F0100")),
        ("INAM", Convert.FromHexString("B9930100")),
        ("NAM9", Convert.FromHexString("8CD70300")),
        ("NAM8", Convert.FromHexString("82D80300")),
        ("DATA", Convert.FromHexString("F4010000000040410D00")),
        ("DNAM", Convert.FromHexString(
            "070000000000303F0000803F40009100000000000000000000FF01000000FA430000FA44"
            + "00000000000100000000803F0000A0400000003F0000803FC3F5A83E0000000000000000"
            + "00000000080000000000000000000000FFFFFFFF0000000000000000")),
        ("CRDT", Convert.FromHexString("060000000000803F01FFFFFF00000000")),
        ("CNAM", Convert.FromHexString("9D390100"))
    ];

    // The same weapon on the Xbox 360 master: big-endian, its DNAM +12 flags little-endian (SkyrimFixedLeFields).
    private static readonly (string Signature, byte[] Data)[] Xbox360Bow =
    [
        ("EDID", Z("DB05ElvenBow")),
        ("MODL", Z(@"Weapons\Elven\ElvenBowSkinned.nif")),
        ("EITM", Convert.FromHexString("00045D4B")),
        ("EAMT", Convert.FromHexString("0190")),
        ("ETYP", Convert.FromHexString("00013F45")),
        ("INAM", Convert.FromHexString("000193B9")),
        ("NAM9", Convert.FromHexString("0003D78C")),
        ("NAM8", Convert.FromHexString("0003D882")),
        ("DATA", Convert.FromHexString("000001F441400000000D")),
        ("DNAM", Convert.FromHexString(
            "0791F3273F3000003F8000004000F327000000000000000000FF010043FA000044FA0000"
            + "00000000000001003F80000040A000003F0000003F8000003EA8F5C30000000000000000"
            + "00000000000000080000000000000000FFFFFFFF0000000000000000")),
        ("CRDT", Convert.FromHexString("000627013F800000018C060000000000")),
        ("CNAM", Convert.FromHexString("0001399D"))
    ];

    // ArmorIronHelmet on the original PC master: a 12-byte BODT (slots 0x1002, armor type 1), rating 1500.
    private static readonly (string Signature, byte[] Data)[] PcHelmet =
    [
        ("EDID", Z("ArmorIronHelmet")),
        ("MOD2", Z(@"Armor\Iron\Male\HelmetGND.nif")),
        ("BODT", Convert.FromHexString("021000000064730001000000")),
        ("RNAM", Convert.FromHexString("40370100")),
        ("MODL", Convert.FromHexString("4C2E0100")),
        ("MODL", Convert.FromHexString("FEAB0B00")),
        ("MODL", Convert.FromHexString("FFAB0B00")),
        ("DATA", Convert.FromHexString("3C0000000000A040")),
        ("DNAM", Convert.FromHexString("DC050000"))
    ];

    // The same helmet on the Xbox 360 master: big-endian, its DNAM the rating as a big-endian u16 and two zero bytes.
    private static readonly (string Signature, byte[] Data)[] Xbox360Helmet =
    [
        ("EDID", Z("ArmorIronHelmet")),
        ("MOD2", Z(@"Armor\Iron\Male\HelmetGND.nif")),
        ("BODT", Convert.FromHexString("000010020064730000000001")),
        ("RNAM", Convert.FromHexString("00013740")),
        ("MODL", Convert.FromHexString("00012E4C")),
        ("MODL", Convert.FromHexString("000BABFE")),
        ("MODL", Convert.FromHexString("000BABFF")),
        ("DATA", Convert.FromHexString("0000003C40A00000")),
        ("DNAM", Convert.FromHexString("05DC0000"))
    ];

    // EnchArmorElvenShieldBlock04 on the Special Edition master: BOD2 instead of BODT, enchanted, templated.
    private static readonly (string Signature, byte[] Data)[] SpecialEditionShield =
    [
        ("EDID", Z("EnchArmorElvenShieldBlock04")),
        ("EITM", Convert.FromHexString("34E00B00")),
        ("BOD2", Convert.FromHexString("0002000000000000")),
        ("ETYP", Convert.FromHexString("E8410100")),
        ("RNAM", Convert.FromHexString("19000000")),
        ("MODL", Convert.FromHexString("78720900")),
        ("DATA", Convert.FromHexString("7300000000008040")),
        ("DNAM", Convert.FromHexString("34080000")),
        ("TNAM", Convert.FromHexString("1E390100"))
    ];

    [Fact]
    public void Weapon_Skyrim_ReadsEveryFieldByItsOwnLabel()
    {
        var tree = Decode("WEAP", PcBow, bigEndian: false);
        var model = Weapon(tree, BethesdaGame.Skyrim, null);

        Assert.Equal("Bow", Row(model, "Type"));
        Assert.Equal("7", Entry(model, "Type")?.CodeText);
        Assert.Equal("Archery", Row(model, "Skill"));
        Assert.Equal("8", Entry(model, "Skill")?.CodeText);
        Assert.Equal("13", Row(model, "Damage"));
        Assert.Equal("0.69", Row(model, "Speed"));
        Assert.Equal("1.00", Row(model, "Reach"));
        Assert.Equal("500.0", Row(model, "Range Min"));
        Assert.Equal("2000.0", Row(model, "Range Max"));
        Assert.Equal("0.00", Row(model, "Stagger"));
        Assert.Equal("6", Row(model, "Critical Damage"));
        Assert.Equal("x1", Row(model, "Critical % Mult"));
        Assert.Null(Entry(model, "Critical Effect"));
        Assert.Equal("0x0040 (Don't Use 1st Person IS Anim (unused))", Row(model, "Flags"));
        Assert.Equal("12.0", Row(model, "Weight"));
        Assert.Equal("500", Row(model, "Value"));
        Assert.Equal(0x00045D4Bu, Entry(model, "Enchantment")?.LinkedFormId);
        Assert.Equal("400", Row(model, "Enchantment Amount"));
        Assert.Equal(0x0001399Du, Entry(model, "Template")?.LinkedFormId);
        Assert.Equal(0x00013F45u, Entry(model, "Equipment Type")?.LinkedFormId);
        Assert.Equal(0x000193B9u, Entry(model, "Impact Data Set")?.LinkedFormId);
        Assert.Equal(0x0003D78Cu, Entry(model, "Equip Sound")?.LinkedFormId);
        Assert.Equal(0x0003D882u, Entry(model, "Unequip Sound")?.LinkedFormId);
        Assert.Null(Entry(model, "Attack Sound"));
        Assert.Equal(@"Weapons\Elven\ElvenBowSkinned.nif", Row(model, "Model"));
        Assert.All(FalloutOnlyWeaponRows, label => Assert.Null(Entry(model, label)));

        // The Records panel: the type's name up front, its stored number under Advanced.
        var panel = RecordDetailPropertyAdapter.Convert(model);
        Assert.Equal("Bow", PanelValue(panel, "Type", advanced: false));
        Assert.Equal("7", PanelValue(panel, "Type", advanced: true));

        // Near miss: the New Vegas reading every Skyrim weapon took ("Base Damage" is no Skyrim label).
        var head = Weapon(tree, BethesdaGame.Unknown, null);
        Assert.Equal("0", Row(head, "Damage"));
        Assert.Equal("0", Row(head, "Clip Size"));
        Assert.Null(Entry(head, "Reach"));
    }

    [Fact]
    public void Weapon_Xbox360_ReadsTheSameRowsInItsByteOrder()
    {
        var pc = Weapon(Decode("WEAP", PcBow, bigEndian: false), BethesdaGame.Skyrim, null);
        var tree = Decode("WEAP", Xbox360Bow, bigEndian: true);
        var console = Weapon(tree, BethesdaGame.Skyrim, BigEndianSet("WEAP", BowFormId));

        Assert.Equal(Rows(pc), Rows(console));
        Assert.Equal("0x0040 (Don't Use 1st Person IS Anim (unused))", Row(console, "Flags"));

        // Near miss: the raw EITM and EAMT read little-endian (no record set to name the byte order).
        var littleEndian = Weapon(tree, BethesdaGame.Skyrim, null);
        Assert.Equal(0x4B5D0400u, Entry(littleEndian, "Enchantment")?.LinkedFormId);
        Assert.Equal("36865", Row(littleEndian, "Enchantment Amount"));
        Assert.Equal("13", Row(littleEndian, "Damage"));
    }

    [Fact]
    public void Weapon_SpecialEditionCrdt_ReadsTheEffectAtSixteen()
    {
        // Special Edition's 24-byte CRDT: every retail weapon stores a nonzero word at +12 (2,484 of 2,484,
        // measure/se-crdt.txt) and its effect at +16. A read of +12 would show the effect 0x00000001 on all of them.
        var retail = Weapon(Decode("WEAP",
            [("CRDT", Convert.FromHexString("060015000000803F01000000010000000000000000000000"))],
            bigEndian: false), BethesdaGame.Skyrim, null);
        Assert.Null(Entry(retail, "Critical Effect"));
        Assert.Equal("6", Row(retail, "Critical Damage"));
        Assert.Equal("x1", Row(retail, "Critical % Mult"));

        // Synthetic: the same CRDT with an effect at +16 (no retail weapon stores one).
        var withEffect = Weapon(Decode("WEAP",
            [("CRDT", Convert.FromHexString("060015000000803F010000000100000034E00B0000000000"))],
            bigEndian: false), BethesdaGame.Skyrim, null);
        Assert.Equal(0x000BE034u, Entry(withEffect, "Critical Effect")?.LinkedFormId);

        // Synthetic: the original's 16 bytes with an effect at +12, where they keep it (every retail one is 0).
        var original = Weapon(Decode("WEAP", [("CRDT", Convert.FromHexString("060000000000803F01FFFFFF34E00B00"))],
            bigEndian: false), BethesdaGame.Skyrim, null);
        Assert.Equal(0x000BE034u, Entry(original, "Critical Effect")?.LinkedFormId);
    }

    [Theory]
    [InlineData(0, "HandToHandMelee")]
    [InlineData(1, "OneHandSword")]
    [InlineData(2, "OneHandDagger")]
    [InlineData(3, "OneHandAxe")]
    [InlineData(4, "OneHandMace")]
    [InlineData(5, "TwoHandSword")]
    [InlineData(6, "TwoHandAxe")]
    [InlineData(7, "Bow")]
    [InlineData(8, "Staff")]
    [InlineData(9, "Crossbow")]
    [InlineData(10, "Unknown (10)")]
    public void Weapon_SkyrimType_NamesTheTenTypes(int type, string expected)
    {
        // Synthetic: a zeroed 100-byte DNAM with only the type set.
        var dnam = new byte[100];
        dnam[0] = (byte)type;
        var model = Weapon(Decode("WEAP", [("DNAM", dnam)], bigEndian: false), BethesdaGame.Skyrim, null);

        Assert.Equal(expected, Row(model, "Type"));
        // An unknown type is its own text, not a coded row.
        Assert.Equal(type < 10 ? type.ToString(CultureInfo.InvariantCulture) : null, Entry(model, "Type")?.CodeText);
    }

    [Theory]
    [InlineData(-1, "None")]
    [InlineData(6, "One Handed")]
    [InlineData(7, "Two Handed")]
    [InlineData(8, "Archery")]
    [InlineData(20, "Destruction")]
    [InlineData(23, "Enchanting")]
    [InlineData(5, "Unknown (5)")]
    public void Weapon_SkyrimSkill_NamesTheActorValue(int skill, string expected)
    {
        // Synthetic: a zeroed 100-byte DNAM with only the skill (+76) set.
        var dnam = new byte[100];
        BinaryPrimitives.WriteInt32LittleEndian(dnam.AsSpan(76), skill);
        var model = Weapon(Decode("WEAP", [("DNAM", dnam)], bigEndian: false), BethesdaGame.Skyrim, null);

        Assert.Equal(expected, Row(model, "Skill"));
    }

    [Fact]
    public void Armor_SkyrimBodt_ReadsRatingTypeSlotsAndArmatures()
    {
        var tree = Decode("ARMO", PcHelmet, bigEndian: false);
        var model = Armor(tree, BethesdaGame.Skyrim, null);

        Assert.Equal("15", Row(model, "Armor Rating"));
        Assert.Equal("1500", Entry(model, "Armor Rating")?.CodeText);
        Assert.Equal("Heavy Armor", Row(model, "Armor Type"));
        Assert.Equal("1", Entry(model, "Armor Type")?.CodeText);
        Assert.Equal("0x00001002 (31 - Hair, 42 - Circlet)", Row(model, "Biped Slots"));
        Assert.Equal("0x00", Row(model, "General Flags"));
        Assert.Equal("5.0", Row(model, "Weight"));
        Assert.Equal("60", Row(model, "Value"));
        Assert.Equal(0x00013740u, Entry(model, "Race")?.LinkedFormId);
        Assert.Equal(new uint[] { 0x00012E4C, 0x000BABFE, 0x000BABFF },
            Entry(model, "Armatures")?.Items?.Select(item => item.LinkedFormId ?? 0).ToArray());
        Assert.Equal(@"Armor\Iron\Male\HelmetGND.nif", Row(model, "Male World Model"));
        Assert.Null(Entry(model, "Female World Model"));
        Assert.Null(Entry(model, "Enchantment"));
        Assert.Null(Entry(model, "Damage Threshold"));
        Assert.Null(Entry(model, "Damage Resistance"));
        Assert.Null(Entry(model, "Health"));
        Assert.Null(Entry(model, "Model"));

        // The Records panel: the rating as the editor shows it, the stored number under Advanced.
        var panel = RecordDetailPropertyAdapter.Convert(model);
        Assert.Equal("15", PanelValue(panel, "Armor Rating", advanced: false));
        Assert.Equal("1500", PanelValue(panel, "Armor Rating", advanced: true));
        Assert.Equal("31 - Hair, 42 - Circlet", PanelValue(panel, "Biped Slots", advanced: false));

        // Near miss: the New Vegas reading every Skyrim armor took (DNAM "DR" and "DT", a BMDT Skyrim lacks).
        var head = Armor(tree, BethesdaGame.Unknown, null);
        Assert.NotNull(Entry(head, "Damage Threshold"));
        Assert.Equal("0", Row(head, "Damage Resistance"));
        Assert.Equal("0x00000000", Row(head, "Biped Flags"));
        Assert.Null(Entry(head, "Armor Rating"));
    }

    [Fact]
    public void Armor_Xbox360_ReadsTheU16RatingAndTheBodtInItsByteOrder()
    {
        var pc = Armor(Decode("ARMO", PcHelmet, bigEndian: false), BethesdaGame.Skyrim, null);
        var tree = Decode("ARMO", Xbox360Helmet, bigEndian: true);
        var console = Armor(tree, BethesdaGame.Skyrim, BigEndianSet("ARMO", HelmetFormId));

        Assert.Equal(Rows(pc), Rows(console));

        // Near misses: the schema's s32 read big-endian is 65,536 times the rating; the BODT read little-endian
        // names other slots and no armor type.
        var dnam = Assert.Single(tree, node => node.Signature == "DNAM");
        Assert.Equal(0x05DC0000L, SkyrimItemProfileFields.StoredArmorRating(dnam, bigEndian: false));
        Assert.Equal(1500L, SkyrimItemProfileFields.StoredArmorRating(dnam, bigEndian: true));
        var littleEndian = Armor(tree, BethesdaGame.Skyrim, null);
        Assert.Equal("983040", Row(littleEndian, "Armor Rating"));
        Assert.Equal("0x02100000 (50 - DecapitateHead, 55 - Unnamed)", Row(littleEndian, "Biped Slots"));
        Assert.Equal("Unknown (16777216)", Row(littleEndian, "Armor Type"));
    }

    [Fact]
    public void Armor_SpecialEditionBod2_ReadsTypeAndSlotsWithoutGeneralFlags()
    {
        var model = Armor(Decode("ARMO", SpecialEditionShield, bigEndian: false), BethesdaGame.Skyrim, null);

        Assert.Equal("21", Row(model, "Armor Rating"));
        Assert.Equal("Light Armor", Row(model, "Armor Type"));
        Assert.Equal("0x00000200 (39 - Shield)", Row(model, "Biped Slots"));
        Assert.Null(Entry(model, "General Flags"));
        Assert.Equal(0x000BE034u, Entry(model, "Enchantment")?.LinkedFormId);
        Assert.Null(Entry(model, "Enchantment Amount"));
        Assert.Equal(0x0001391Eu, Entry(model, "Template Armor")?.LinkedFormId);
        Assert.Equal(0x000141E8u, Entry(model, "Equipment Type")?.LinkedFormId);
        Assert.Equal("4.0", Row(model, "Weight"));
        Assert.Equal("115", Row(model, "Value"));
    }

    [Fact]
    public void Armor_EightByteBodt_HasNoArmorTypeAndNamesTheNonPlayableFlag()
    {
        // Nine armors of the original PC master store an 8-byte BODT (their Xbox 360 twins 12 bytes with a type). These
        // are the retail BODT and DNAM of SkinDraugr (00016EE3) and four other creature skins (SK-VIEWS-2
        // measure/armo-bodt8.txt).
        var model = Armor(Decode("ARMO",
            [("BODT", Convert.FromHexString("0400000010000000")), ("DNAM", new byte[4])],
            bigEndian: false), BethesdaGame.Skyrim, null);

        Assert.Null(Entry(model, "Armor Type"));
        Assert.Equal("0x00000004 (32 - Body)", Row(model, "Biped Slots"));
        Assert.Equal("0x10 ((ARMO)Non-Playable)", Row(model, "General Flags"));
        Assert.Equal("0", Row(model, "Armor Rating"));
    }

    [Theory]
    [InlineData(1500, "15")]
    [InlineData(1525, "15.25")]
    [InlineData(50, "0.5")]
    [InlineData(0, "0")]
    public void Armor_Rating_IsTheStoredNumberOverAHundred(int stored, string expected)
    {
        // Synthetic: a DNAM alone (1500 is the Iron Helmet's; 1525 and 50 are no retail rating).
        var dnam = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(dnam, stored);
        var model = Armor(Decode("ARMO", [("DNAM", dnam)], bigEndian: false), BethesdaGame.Skyrim, null);

        // Near miss: the stored number itself (2,762 of 2,762 retail ratings are multiples of 100).
        Assert.Equal(expected, Row(model, "Armor Rating"));
        Assert.Equal(stored.ToString(CultureInfo.InvariantCulture), Entry(model, "Armor Rating")?.CodeText);
    }

    [Fact]
    public void ByteOrder_IsTheRecordSetsOwn()
    {
        var records = BigEndianSet("WEAP", BowFormId);

        Assert.True(SkyrimRecordByteOrder.IsBigEndian(records, BowFormId));
        // Near misses: another FormID of the set, a little-endian record, no record set at all.
        Assert.False(SkyrimRecordByteOrder.IsBigEndian(records, ShieldFormId));
        Assert.False(SkyrimRecordByteOrder.IsBigEndian(new RecordCollection
        {
            Game = BethesdaGame.Skyrim,
            GenericRecords = [new GenericEsmRecord { FormId = BowFormId, RecordType = "WEAP" }]
        }, BowFormId));
        Assert.False(SkyrimRecordByteOrder.IsBigEndian(null, BowFormId));
        Assert.Equal(0x00045D4Bu, SkyrimRecordByteOrder.U32(Convert.FromHexString("00045D4B"), 0, bigEndian: true));
        Assert.Equal(0x4B5D0400u, SkyrimRecordByteOrder.U32(Convert.FromHexString("00045D4B"), 0, bigEndian: false));
        Assert.Null(SkyrimRecordByteOrder.U16([0x01], 0, bigEndian: true));
    }

    private static RecordCollection BigEndianSet(string recordType, uint formId)
    {
        return new RecordCollection
        {
            Game = BethesdaGame.Skyrim,
            GenericRecords = [new GenericEsmRecord { FormId = formId, RecordType = recordType, IsBigEndian = true }]
        };
    }

    private static IReadOnlyList<DecodedNode> Decode(
        string recordType, (string Signature, byte[] Data)[] subrecords, bool bigEndian)
    {
        return SchemaRecordDecoder.Decode(EsmSchemas.IndexForGame(BethesdaGame.Skyrim)![recordType],
            subrecords.Select(s => new RawSubrecord(s.Signature, s.Data)).ToList(), bigEndian,
            game: BethesdaGame.Skyrim);
    }

    private static RecordDetailModel Weapon(
        IReadOnlyList<DecodedNode> tree, BethesdaGame game, RecordCollection? records)
    {
        return new WeaponProfile().Build(BowFormId, "DB05ElvenBow", "Firiniel's End", tree, game,
            FormIdResolver.Empty, records);
    }

    private static RecordDetailModel Armor(
        IReadOnlyList<DecodedNode> tree, BethesdaGame game, RecordCollection? records)
    {
        return new ArmorProfile().Build(HelmetFormId, "ArmorIronHelmet", "Iron Helmet", tree, game,
            FormIdResolver.Empty, records);
    }

    // Every row as "section|label|value|link|code", in order, to compare two models whole.
    private static List<string> Rows(RecordDetailModel model)
    {
        return model.Sections.SelectMany(section => section.Entries.Select(entry =>
                $"{section.Title}|{entry.Label}|{entry.Value}|{entry.LinkedFormId}|{entry.CodeText}|"
                + string.Join(",", entry.Items?.Select(item => item.LinkedFormId) ?? [])))
            .ToList();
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

    private static byte[] Z(string text)
    {
        return [.. Encoding.ASCII.GetBytes(text), 0];
    }
}
