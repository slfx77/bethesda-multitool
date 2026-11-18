using System.Buffers.Binary;
using System.Globalization;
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
///     Default-suite cases for the Oblivion branch of the CREA and NPC_ profiles (OB-ACTOR-SHOW, 2026-11-17;
///     <see cref="OblivionActorProfileFields" />). Every case runs synthetic subrecords through the real
///     <see cref="SchemaRecordDecoder" /> with the generated Oblivion schema, builds the profile, and writes every
///     expected row out literally. The two main fixtures carry the bytes the Steam master stores for Uncle Leo (CREA
///     0x0009661A) and the Knight of Order (NPC_ 0x00096765), read outside BMT by the lane's bounded reader
///     (TestOutput/matrix-plan-20261116/OB-ACTOR-SHOW/measure/tools/actor_census.py), with fewer AI packages. The near
///     miss is what `show` and the Records panel printed for every Oblivion creature and NPC before, New Vegas's
///     reading ("Mutated Insect", attack damage 0, level "(unknown)", "Unknown (5)"): each case asserts that its
///     Oblivion row is not that text beside the stored value, without pinning New Vegas's own wording. Fixtures the
///     lane writes give neighboring fields different values, so a swapped pair of offsets fails. The Records panel's
///     rows are checked through its own adapter (RecordDetailPropertyAdapter.Convert, PanelRowRules).
/// </summary>
public sealed class OblivionActorProfileTests
{
    private const uint FormId = 0x0009661A;

    // Rows a New Vegas actor has and an Oblivion actor must not show.
    private static readonly string[] FalloutOnlyRows =
    [
        "Assistance", "Mood", "Voice Type", "Template", "Height", "Weight", "Level Multiplier (stored)",
        "Level (encoded)", "Minimum Level", "Maximum Level", "Template Flags", "Original Race", "Face NPC"
    ];

    [Fact]
    public void Creature_UncleLeo_ReadsEveryFieldAsStored()
    {
        var tree = UncleLeo();

        var model = Creature(tree, BethesdaGame.Oblivion);

        Assert.Equal("Undead", Row(model, "Type"));
        Assert.Equal("Undead", Entry(model, "Type")?.CodeMeaning);
        Assert.Equal("2", Entry(model, "Type")?.CodeText);
        // The PC Level Offset flag (bit 7) is clear in 0x00010248: the stored 2 is the level, not an offset.
        Assert.Equal("2", Row(model, "Level"));
        Assert.Null(Entry(model, "Level Offset"));
        Assert.Equal("1", Row(model, "Calc Min"));
        Assert.Equal("0", Row(model, "Calc Max"));
        Assert.Equal("0x00010248 (Respawn, Walks, No Low Level Processing, No Right Arm)", Row(model, "Actor Flags"));
        Assert.Equal("Respawn, Walks, No Low Level Processing, No Right Arm", Entry(model, "Actor Flags")?.CodeMeaning);
        Assert.Equal("0x00010248", Entry(model, "Actor Flags")?.CodeText);

        Assert.Equal("80", Row(model, "Health"));
        Assert.Equal("10", Row(model, "Attack Damage"));
        Assert.Equal("40", Row(model, "Combat Skill"));
        Assert.Equal("5", Row(model, "Magic Skill"));
        Assert.Equal("5", Row(model, "Stealth Skill"));
        Assert.Equal("Lesser", Row(model, "Soul"));
        Assert.Equal("2", Entry(model, "Soul")?.CodeText);
        Assert.Equal("0", Row(model, "Base Spell Points"));
        Assert.Equal("165", Row(model, "Fatigue"));
        Assert.Equal("0", Row(model, "Barter Gold"));
        Assert.Equal("60", Row(model, "Attack Reach"));
        Assert.Equal("0.0", Row(model, "Turning Speed"));
        Assert.Equal("1.0", Row(model, "Base Scale"));
        Assert.Equal("9.0", Row(model, "Foot Weight"));
        Assert.Equal(
            ["Strength 50", "Intelligence 30", "Willpower 35", "Agility 20", "Speed 12", "Endurance 60",
                "Personality 10", "Luck 25"],
            Items(model, "Attributes"));

        Assert.Equal("5", Row(model, "Aggression"));
        Assert.Equal("30", Row(model, "Confidence"));
        Assert.Equal("80", Row(model, "Energy Level"));
        Assert.Equal("0", Row(model, "Responsibility"));
        Assert.Null(Entry(model, "Buys/Sells and Services"));
        Assert.Null(Entry(model, "Teaches"));

        Assert.Equal(0x00086E39u, Entry(model, "Combat Style")?.LinkedFormId);
        Assert.Equal(0x00097A36u, Entry(model, "Inherits Sounds From")?.LinkedFormId);
        Assert.Null(Entry(model, "Script"));
        Assert.Null(Entry(model, "Death Item"));
        Assert.Equal(["0x00019F10 Rank 0"], Items(model, "Factions"));
        Assert.Equal(["0x0002B53D 0x0002B53D", "0x00181D0F 0x00181D0F"], Items(model, "Spells"));
        Assert.Equal(["0x0003FAEE x1", "0x00033685 x1"], Items(model, "Inventory"));
        Assert.Equal(["0x000AA01D 0x000AA01D", "0x000AA01C 0x000AA01C"], Items(model, "AI Packages"));
        Assert.Equal(0x00019F10u, ListEntry(model, "Factions")?.Items?[0].LinkedFormId);
        Assert.Equal(0x00033685u, ListEntry(model, "Inventory")?.Items?[1].LinkedFormId);
        Assert.Equal(@"Creatures\Zombie\Skeleton.NIF", Row(model, "Model"));
        Assert.Equal(
            ["hair01.nif", "head01.nif", "leftarm01.nif", "lefthand01.nif", "leftleg01.nif", "lefttorso01.nif",
                "rightleg01.nif", "righttorso01.nif"],
            Items(model, "Model List"));
        Assert.All(FalloutOnlyRows, label => Assert.Null(Entry(model, label)));

        // The Records panel: the names up front, the stored codes under Advanced.
        var panel = RecordDetailPropertyAdapter.Convert(model);
        Assert.Equal("Undead", PanelValue(panel, "Type", advanced: false));
        Assert.Equal("2", PanelValue(panel, "Type", advanced: true));
        Assert.Equal("Lesser", PanelValue(panel, "Soul", advanced: false));
        Assert.Equal("2", PanelValue(panel, "Soul", advanced: true));
        Assert.Equal("Respawn, Walks, No Low Level Processing, No Right Arm",
            PanelValue(panel, "Actor Flags", advanced: false));
        Assert.Equal("0x00010248", PanelValue(panel, "Actor Flags", advanced: true));

        // Near miss: what `show` printed before for these bytes (build 35, out-b35/show-steam-0x0009661A.txt), New
        // Vegas's reading; the Oblivion rows are not that text (New Vegas's own wording is pinned by its own tests).
        Assert.NotEqual("Mutated Insect", Row(model, "Type"));
        Assert.NotEqual("0", Row(model, "Attack Damage"));
        Assert.NotEqual("(unknown)", Row(model, "Level"));
        Assert.NotEqual("Unknown (5)", Row(model, "Aggression"));
        Assert.NotEqual("Unknown (30)", Row(model, "Confidence"));
        Assert.Null(Entry(model, "Assistance"));
        Assert.Null(Entry(model, "Mood"));
    }

    [Theory]
    [InlineData(0, "Creature")]
    [InlineData(1, "Daedra")]
    [InlineData(2, "Undead")]
    [InlineData(3, "Humanoid")]
    [InlineData(4, "Horse")]
    [InlineData(5, "Giant")]
    [InlineData(6, "Unknown (6)")]
    public void Creature_OblivionType_NamesTheSixTypes(int type, string expected)
    {
        var tree = Decode("CREA", ("DATA", CreatureData((byte)type, 3, 100, 12)));

        var model = Creature(tree, BethesdaGame.Oblivion);

        Assert.Equal(expected, Row(model, "Type"));
        Assert.Equal(type < 6 ? type.ToString(CultureInfo.InvariantCulture) : null,
            Entry(model, "Type")?.CodeText);
        // Every neighboring field holds its own value, so a swapped pair of offsets fails.
        Assert.Equal("Common", Row(model, "Soul"));
        Assert.Equal("31", Row(model, "Combat Skill"));
        Assert.Equal("32", Row(model, "Magic Skill"));
        Assert.Equal("33", Row(model, "Stealth Skill"));
        Assert.Equal("100", Row(model, "Health"));
        Assert.Equal("12", Row(model, "Attack Damage"));
        Assert.Equal(
            ["Strength 41", "Intelligence 42", "Willpower 43", "Agility 44", "Speed 45", "Endurance 46",
                "Personality 47", "Luck 48"],
            Items(model, "Attributes"));
        // Near miss: New Vegas's names for the same byte (0 Animal .. 5 Feral Ghoul, 6 Robot).
        Assert.NotEqual(Row(Creature(tree, BethesdaGame.FalloutNewVegas), "Type"), Row(model, "Type"));
    }

    [Theory]
    [InlineData(0x80u, -3, "Level Offset", "Level")]
    [InlineData(0x00u, 12, "Level", "Level Offset")]
    [InlineData(0x81u, 40, "Level Offset", "Level")]
    public void Actor_PcLevelOffsetFlag_NamesTheStoredNumber(uint flags, int stored, string shown, string absent)
    {
        var acbs = Acbs(flags, 61, 72, 9, (short)stored, 4, 20);
        var creature = Creature(Decode("CREA", ("ACBS", acbs)), BethesdaGame.Oblivion);
        var npc = Npc(Decode("NPC_", ("ACBS", acbs)), BethesdaGame.Oblivion);

        foreach (var model in new[] { creature, npc })
        {
            // Near miss: the s16 read as a u16 would give 65533 for -3.
            Assert.Equal(stored.ToString(CultureInfo.InvariantCulture), Row(model, shown));
            Assert.Null(Entry(model, absent));
            Assert.Equal("4", Row(model, "Calc Min"));
            Assert.Equal("20", Row(model, "Calc Max"));
            Assert.Equal("61", Row(model, "Base Spell Points"));
            Assert.Equal("72", Row(model, "Fatigue"));
            Assert.Equal("9", Row(model, "Barter Gold"));
            // Near miss: the reading before printed no level at all for Oblivion's 16-byte ACBS.
            Assert.NotEqual("(unknown)", Row(model, shown));
        }
    }

    [Theory]
    // 0x170 is the flags value ActorFlagsDetailTests held for Oblivion's CREA (it pinned New Vegas's empty row): bit 8
    // has no name in the Oblivion schema and prints as its own value (92 Steam creatures set it).
    [InlineData(0x170u, "0x00000170 (Swims, Flies, Walks, 0x00000100)", "Swims, Flies, Walks, 0x00000100")]
    [InlineData(0x2C8u, "0x000002C8 (Respawn, Walks, PC Level Offset, No Low Level Processing)",
        "Respawn, Walks, PC Level Offset, No Low Level Processing")]
    [InlineData(0u, "0x00000000", null)]
    public void Creature_ActorFlags_ByOblivionsNames(uint flags, string expected, string? meaning)
    {
        var model = Creature(Decode("CREA", ("ACBS", Acbs(flags, 0, 0, 0, 1, 0, 0))), BethesdaGame.Oblivion);

        Assert.Equal(expected, Row(model, "Actor Flags"));
        Assert.Equal(meaning, Entry(model, "Actor Flags")?.CodeMeaning);
        // Near miss: New Vegas's names ("Unknown 8", "PC Level Mult") are never used for Oblivion.
        Assert.DoesNotContain("PC Level Mult", Row(model, "Actor Flags"), StringComparison.Ordinal);
        Assert.DoesNotContain("Unknown 8", Row(model, "Actor Flags"), StringComparison.Ordinal);
    }

    [Fact]
    public void Npc_KnightOfOrder_ReadsEveryFieldAsStored()
    {
        var tree = KnightOfOrder();

        var model = Npc(tree, BethesdaGame.Oblivion);

        Assert.Equal(0x00000907u, Entry(model, "Race")?.LinkedFormId);
        Assert.Equal(0x00081E0Bu, Entry(model, "Class")?.LinkedFormId);
        Assert.Equal("No", Row(model, "Female"));
        // Bit 7 set in 0x00100098: the stored -5 is an offset from the player's level, not a level.
        Assert.Equal("-5", Row(model, "Level Offset"));
        Assert.Null(Entry(model, "Level"));
        Assert.Equal("3", Row(model, "Calc Min"));
        Assert.Equal("0", Row(model, "Calc Max"));
        Assert.Equal("0x00100098 (Respawn, Auto-calc stats, PC Level Offset, Can Corpse Check)",
            Row(model, "Actor Flags"));

        Assert.Equal(0x0018A891u, Entry(model, "Hair")?.LinkedFormId);
        Assert.Equal("0.58", Row(model, "Hair Length"));
        Assert.Equal("#4F4B46 (79, 75, 70)", Row(model, "Hair Color"));
        Assert.Equal(0x00027306u, Entry(model, "Eyes")?.LinkedFormId);

        Assert.Equal("42", Row(model, "Health"));
        Assert.Equal("102", Row(model, "Base Spell Points"));
        Assert.Equal("162", Row(model, "Fatigue"));
        Assert.Equal("5", Row(model, "Barter Gold"));
        Assert.Equal(
            ["Strength 49", "Intelligence 41", "Willpower 31", "Agility 33", "Speed 44", "Endurance 49",
                "Personality 20", "Luck 50"],
            Items(model, "Attributes"));
        Assert.Equal(
            ["Armorer 11", "Athletics 33", "Blade 38", "Block 33", "Blunt 16", "Hand to Hand 38", "Heavy Armor 43",
                "Alchemy 5", "Alteration 5", "Conjuration 5", "Destruction 5", "Illusion 5", "Mysticism 5",
                "Restoration 5", "Acrobatics 27", "Light Armor 5", "Marksman 5", "Mercantile 15", "Security 5",
                "Sneak 27", "Speechcraft 15"],
            Items(model, "Skills"));

        Assert.Equal("90", Row(model, "Aggression"));
        Assert.Equal("100", Row(model, "Confidence"));
        Assert.Equal("50", Row(model, "Energy Level"));
        Assert.Equal("0", Row(model, "Responsibility"));
        Assert.Equal(0x000134E0u, Entry(model, "Death Item")?.LinkedFormId);
        Assert.Equal(0x00078C35u, Entry(model, "Combat Style")?.LinkedFormId);
        Assert.Equal(["0x000134D4 Rank 0", "0x0000AA3C Rank 0"], Items(model, "Factions"));
        Assert.Equal(["0x00041F3E 0x00041F3E"], Items(model, "Spells"));
        Assert.Equal(["0x00078C33 x1", "0x00041F35 x1"], Items(model, "Inventory"));
        Assert.Equal(["0x00096BC9 0x00096BC9", "0x00096BE0 0x00096BE0", "0x000983B1 0x000983B1"],
            Items(model, "AI Packages"));
        Assert.Equal(@"Characters\_Male\skeleton.nif", Row(model, "Model"));
        Assert.All(FalloutOnlyRows, label => Assert.Null(Entry(model, label)));

        var panel = RecordDetailPropertyAdapter.Convert(model);
        Assert.Equal("Respawn, Auto-calc stats, PC Level Offset, Can Corpse Check",
            PanelValue(panel, "Actor Flags", advanced: false));
        Assert.Equal("0x00100098", PanelValue(panel, "Actor Flags", advanced: true));

        // Near miss: `show` printed "Level: (unknown)" before (out-b35/show-steam-0x00096765.txt) and no eyes, health,
        // inventory, AI packages or skills, all asserted above.
        Assert.NotEqual("(unknown)", Row(model, "Level Offset"));
    }

    [Theory]
    [InlineData(0x00100011u, "Yes")]
    [InlineData(0x00100010u, "No")]
    public void Npc_Female_ReadsAcbsBitZero(uint flags, string expected)
    {
        // The two prisoners 0x00092A81 (female) and 0x00092A88 (male) store these flags.
        var tree = Decode("NPC_", ("ACBS", Acbs(flags, 110, 170, 3, 4, 1, 0)));

        var model = Npc(tree, BethesdaGame.Oblivion);

        Assert.Equal(expected, Row(model, "Female"));
        Assert.Equal(expected == "Yes", Row(model, "Actor Flags")!.Contains("Female", StringComparison.Ordinal));
        // Near miss: the reading before printed "No" for every Oblivion NPC (no Template Flags in a 16-byte ACBS);
        // the female row above is "Yes".
    }

    [Fact]
    public void Npc_Merchant_ShowsServicesByName_AndNoTeaching()
    {
        // Horkvir Bear-Arm, 0x00016569: services 0x00020483, Teaches 0 and training level 0 without the Training bit.
        var model = Npc(Decode("NPC_", ("AIDT", Aidt(0, 100, 75, 60, 0x00020483, 0, 0))), BethesdaGame.Oblivion);

        Assert.Equal("0x00020483 (Weapons, Armor, Lights, Miscellaneous, Repair)",
            Row(model, "Buys/Sells and Services"));
        Assert.Equal("Weapons, Armor, Lights, Miscellaneous, Repair",
            Entry(model, "Buys/Sells and Services")?.CodeMeaning);
        // Near miss: Teaches 0 is "Armorer" by name; without the Training service it is not shown.
        Assert.Null(Entry(model, "Teaches"));
        Assert.Null(Entry(model, "Maximum Training Level"));
        // Four different values: a swapped pair of AIDT bytes fails.
        Assert.Equal("0", Row(model, "Aggression"));
        Assert.Equal("100", Row(model, "Confidence"));
        Assert.Equal("75", Row(model, "Energy Level"));
        Assert.Equal("60", Row(model, "Responsibility"));
    }

    [Fact]
    public void Npc_Inventory_KeepsAStoredNegativeCount()
    {
        // 197 Steam CNTO entries store a negative count, 190 of them -1: shown as stored, never as its absolute value.
        var model = Npc(Decode("NPC_",
                ("CNTO", Hex("ee fa 03 00 ff ff ff ff")),
                ("CNTO", Hex("85 36 03 00 02 00 00 00"))),
            BethesdaGame.Oblivion);

        Assert.Equal(["0x0003FAEE x-1", "0x00033685 x2"], Items(model, "Inventory"));
    }

    [Theory]
    // The Wood Elf 0x00054B43 teaches Illusion (11) to 70.
    [InlineData((sbyte)11, (byte)70, "Illusion", "11")]
    [InlineData((sbyte)0, (byte)40, "Armorer", "0")]
    [InlineData((sbyte)-1, (byte)40, "None", "-1")]
    [InlineData((sbyte)21, (byte)40, "Unknown (21)", null)]
    public void Npc_Trainer_ShowsWhatItTeaches(sbyte teaches, byte level, string expected, string? code)
    {
        var model = Npc(Decode("NPC_", ("AIDT", Aidt(0, 10, 100, 50, 0x4000, teaches, level))),
            BethesdaGame.Oblivion);

        Assert.Equal("0x00004000 (Training)", Row(model, "Buys/Sells and Services"));
        Assert.Equal(expected, Row(model, "Teaches"));
        Assert.Equal(code, Entry(model, "Teaches")?.CodeText);
        Assert.Equal(level.ToString(CultureInfo.InvariantCulture),
            Row(model, "Maximum Training Level"));
    }

    [Fact]
    public void Fallout_CreatureAndNpc_KeepTheirRows()
    {
        // A 24-byte New Vegas ACBS (flags 0x41: Biped, Walks; and Female for the NPC; level 7 at +8, Template Flags
        // present) and a 17-byte creature DATA (type 2, health 120 at +4, damage 18 at +8).
        var acbs = new byte[24];
        BinaryPrimitives.WriteUInt32LittleEndian(acbs, 0x41);
        BinaryPrimitives.WriteUInt16LittleEndian(acbs.AsSpan(8), 7);
        var data = new byte[17];
        data[0] = 2;
        BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(4), 120);
        BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(8), 18);

        var creature = Creature(DecodeFor(BethesdaGame.FalloutNewVegas, "CREA", ("ACBS", acbs), ("DATA", data)),
            BethesdaGame.FalloutNewVegas);
        var npc = Npc(DecodeFor(BethesdaGame.FalloutNewVegas, "NPC_", ("ACBS", acbs)), BethesdaGame.FalloutNewVegas);

        Assert.Equal("Mutated Insect", Row(creature, "Type"));
        Assert.Equal("18", Row(creature, "Attack Damage"));
        Assert.Equal("7", Row(creature, "Level"));
        Assert.Equal("Yes", Row(npc, "Female"));
        Assert.Equal("7", Row(npc, "Level"));
        // Near miss: the Oblivion branch names creature type 2 "Undead" and has a Soul and a Calc Min row.
        Assert.Null(Entry(creature, "Soul"));
        Assert.Null(Entry(npc, "Calc Min"));
    }

    // Uncle Leo, CREA 0x0009661A, as the Steam master stores it (every subrecord but MODB's bytes and KFFZ).
    private static IReadOnlyList<DecodedNode> UncleLeo()
    {
        return Decode("CREA",
            ("EDID", Text("SEUncleLeo")),
            ("FULL", Text("Uncle Leo")),
            ("MODL", Text(@"Creatures\Zombie\Skeleton.NIF")),
            ("MODB", new byte[] { 0x86, 0x1C, 0x89, 0x42 }),
            ("SPLO", U32(0x0002B53D)),
            ("SPLO", U32(0x00181D0F)),
            ("NIFZ", Encoding.ASCII.GetBytes("hair01.nif\0head01.nif\0leftarm01.nif\0lefthand01.nif\0" +
                                             "leftleg01.nif\0lefttorso01.nif\0rightleg01.nif\0righttorso01.nif\0\0")),
            ("NIFT", new byte[4]),
            ("ACBS", Hex("48 02 01 00 00 00 a5 00 00 00 02 00 01 00 00 00")),
            ("SNAM", Hex("10 9f 01 00 00 49 46 5a")),
            ("CNTO", Hex("ee fa 03 00 01 00 00 00")),
            ("CNTO", Hex("85 36 03 00 01 00 00 00")),
            ("AIDT", Hex("05 1e 50 00 00 00 00 00 00 00 00 00")),
            ("PKID", U32(0x000AA01D)),
            ("PKID", U32(0x000AA01C)),
            ("DATA", Hex("02 28 05 05 02 00 50 00 00 00 0a 00 32 1e 23 14 0c 3c 0a 19")),
            ("RNAM", new byte[] { 0x3C }),
            ("ZNAM", U32(0x00086E39)),
            ("TNAM", Hex("00 00 00 00")),
            ("BNAM", Hex("00 00 80 3f")),
            ("WNAM", Hex("00 00 10 41")),
            ("CSCR", U32(0x00097A36)));
    }

    // The Knight of Order, NPC_ 0x00096765, as the Steam master stores it, with three of its 17 AI packages and
    // without its FaceGen data.
    private static IReadOnlyList<DecodedNode> KnightOfOrder()
    {
        return Decode("NPC_",
            ("EDID", Text("SEKnightOfOrderPatrol1")),
            ("FULL", Text("Knight of Order")),
            ("MODL", Text(@"Characters\_Male\skeleton.nif")),
            ("MODB", new byte[] { 0x2F, 0x47, 0x90, 0x42 }),
            ("ACBS", Hex("98 00 10 00 66 00 a2 00 05 00 fb ff 03 00 00 00")),
            ("SNAM", Hex("d4 34 01 00 00 4f 44 42")),
            ("SNAM", Hex("3c aa 00 00 00 4f 44 42")),
            ("INAM", U32(0x000134E0)),
            ("RNAM", U32(0x00000907)),
            ("SPLO", U32(0x00041F3E)),
            ("CNTO", Hex("33 8c 07 00 01 00 00 00")),
            ("CNTO", Hex("35 1f 04 00 01 00 00 00")),
            ("AIDT", Hex("5a 64 32 00 00 00 00 00 00 00 00 00")),
            ("PKID", U32(0x00096BC9)),
            ("PKID", U32(0x00096BE0)),
            ("PKID", U32(0x000983B1)),
            ("CNAM", U32(0x00081E0B)),
            ("DATA", Hex("0b 21 26 21 10 26 2b 05 05 05 05 05 05 05 1b 05 05 0f 05 1b 0f 2a 00 00 00 31 29 1f 21 " +
                         "2c 31 14 32")),
            ("HNAM", U32(0x0018A891)),
            ("LNAM", Hex("e1 7a 14 3f")),
            ("ENAM", U32(0x00027306)),
            ("HCLR", Hex("4f 4b 46 00")),
            ("ZNAM", U32(0x00078C35)),
            ("FNAM", new byte[] { 0x8E, 0x35 }));
    }

    private static byte[] CreatureData(byte type, byte soul, ushort health, ushort damage)
    {
        // Combat, Magic and Stealth Skill 31, 32, 33; the attributes 41 to 48: no two neighbors are equal.
        var data = new byte[20];
        data[0] = type;
        data[1] = 31;
        data[2] = 32;
        data[3] = 33;
        data[4] = soul;
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(6), health);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(10), damage);
        for (var i = 0; i < 8; i++)
        {
            data[12 + i] = (byte)(41 + i);
        }

        return data;
    }

    private static byte[] Acbs(uint flags, ushort spellPoints, ushort fatigue, ushort gold, short level,
        ushort calcMin, ushort calcMax)
    {
        var data = new byte[16];
        BinaryPrimitives.WriteUInt32LittleEndian(data, flags);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(4), spellPoints);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(6), fatigue);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(8), gold);
        BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(10), level);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(12), calcMin);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(14), calcMax);
        return data;
    }

    private static byte[] Aidt(byte aggression, byte confidence, byte energy, byte responsibility, uint services,
        sbyte teaches, byte trainingLevel)
    {
        var data = new byte[12];
        data[0] = aggression;
        data[1] = confidence;
        data[2] = energy;
        data[3] = responsibility;
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(4), services);
        data[8] = unchecked((byte)teaches);
        data[9] = trainingLevel;
        return data;
    }

    private static byte[] Hex(string text)
    {
        return Convert.FromHexString(text.Replace(" ", "", StringComparison.Ordinal));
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
        return DecodeFor(BethesdaGame.Oblivion, recordType, subrecords);
    }

    private static IReadOnlyList<DecodedNode> DecodeFor(
        BethesdaGame game, string recordType, params (string Signature, byte[] Data)[] subrecords)
    {
        return SchemaRecordDecoder.Decode(EsmSchemas.IndexForGame(game)![recordType],
            subrecords.Select(s => new RawSubrecord(s.Signature, s.Data)).ToList(), game: game);
    }

    private static RecordDetailModel Creature(IReadOnlyList<DecodedNode> tree, BethesdaGame game)
    {
        return new CreatureProfile().Build(FormId, "Creature", null, tree, game, FormIdResolver.Empty, null);
    }

    private static RecordDetailModel Npc(IReadOnlyList<DecodedNode> tree, BethesdaGame game)
    {
        return new NpcProfile().Build(FormId, "Npc", null, tree, game, FormIdResolver.Empty, null);
    }

    private static string? PanelValue(List<EsmPropertyEntry> rows, string name, bool advanced)
    {
        return rows.SingleOrDefault(row => row.Name == name && row.IsAdvanced == advanced)?.Value;
    }

    private static RecordDetailEntry? Entry(RecordDetailModel model, string label)
    {
        return model.Sections.SelectMany(section => section.Entries)
            .SingleOrDefault(entry => entry.Label == label && entry.Kind != RecordDetailEntryKind.List);
    }

    private static RecordDetailEntry? ListEntry(RecordDetailModel model, string label)
    {
        return model.Sections.SelectMany(section => section.Entries)
            .SingleOrDefault(entry => entry.Label == label && entry.Kind == RecordDetailEntryKind.List);
    }

    private static string? Row(RecordDetailModel model, string label)
    {
        return Entry(model, label)?.Value;
    }

    // A list's items as "{label} {value}" (with FormIdResolver.Empty a link's label is its form ID).
    private static List<string> Items(RecordDetailModel model, string label)
    {
        return ListEntry(model, label)?.Items?.Select(item => (item.Label + " " + item.Value).TrimEnd()).ToList() ??
               [];
    }
}
