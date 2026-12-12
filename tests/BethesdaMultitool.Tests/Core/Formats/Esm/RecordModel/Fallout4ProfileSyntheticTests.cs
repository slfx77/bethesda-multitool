using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Localization;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles;
using BethesdaMultitool.Core.Formats.Esm.RecordModel;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.RecordModel;

/// <summary>
///     Default-suite cases for the Fallout 4 and Fallout 76 branches of the QUST, WEAP, ARMO and NPC_ profiles
///     (FO4-PROFILES, 2026-10-29; docs/formats/fallout4-record-profiles-20261029.md). Every case runs synthetic
///     subrecords through the real <see cref="SchemaRecordDecoder" /> with the game's generated schema (Fallout 4
///     at form version 131, the version of every retail WEAP and ARMO; Fallout 76 with no version, the decoder's
///     length-bounded mode), builds the profile, writes every expected row out literally, and asserts the near
///     miss on the same bytes: the value a wrong offset, width, scale or gate would show.
/// </summary>
public sealed class Fallout4ProfileSyntheticTests
{
    private const uint FormId = 0x00012340;

    // MQ101's stored DNAM shape (flags 0x0500, priority 85 at +2, an unused 0x80 at +3, type 6) with a delay of 2.5
    // at +4, which no retail quest has (the delay is 0.0 on every Fallout 4 and Fallout 76 quest).
    private static readonly byte[] QuestDnam = [0x00, 0x05, 0x55, 0x80, 0x00, 0x00, 0x20, 0x40, 0x06, 0, 0, 0];

    // The priority a wrong reading of QuestDnam shows: +0 (0), +1 (5, the New Vegas DATA layout), a u16 at +2 (32853).
    private static readonly string[] QuestPriorityNearMisses = ["0", "5", "32853"];

    // The damage a wrong reading of the weapon case shows: the u16 one byte late (256), DAMA's first value (24).
    private static readonly string[] WeaponDamageNearMisses = ["256", "24"];

    [Fact]
    public void Quest_Fallout4Dnam_ReadsTheEngineOffsets()
    {
        var tree = Decode(BethesdaGame.Fallout4, "QUST", ("DNAM", QuestDnam));
        var model = Quest(tree, BethesdaGame.Fallout4);

        Assert.Equal("85", Row(model, "Priority"));
        Assert.Equal("0x0500 (Run Once, Warn on alias fill failure)", Row(model, "Flags"));
        Assert.Equal("2.50", Row(model, "Delay Time"));
        Assert.Equal("Miscellaneous (6)", Row(model, "Type"));
        Assert.Null(Row(model, "Quest Delay"));
        Assert.Null(Row(model, "General (stored)"));

        // Near misses on the same bytes: priority at +0 (0), at +1 (5, the New Vegas DATA layout), a u16 at +2
        // (32853), the flags read as a byte (0x00), and the delay read one byte early (+3) or at the type (+8),
        // both "0.00".
        Assert.DoesNotContain(Row(model, "Priority"), QuestPriorityNearMisses);
        Assert.NotEqual("0x00", Row(model, "Flags"));
        Assert.NotEqual("0.00", Row(model, "Delay Time"));

        // The branch is Fallout 4's: the same tree through New Vegas keeps HEAD's DATA reading.
        var newVegas = Quest(tree, BethesdaGame.FalloutNewVegas);
        Assert.Equal("0", Row(newVegas, "Priority"));
        Assert.Equal("0x00", Row(newVegas, "Flags"));
    }

    [Fact]
    public void Quest_Fallout4_NamesOnlyTheBitsAndTypesThePdbNames()
    {
        byte[] dnam = [0x01, 0x02, 0x32, 0x00, 0, 0, 0, 0, 0x0B, 0, 0, 0];
        var model = Quest(Decode(BethesdaGame.Fallout4, "QUST", ("DNAM", dnam)), BethesdaGame.Fallout4);

        Assert.Equal("0x0201 (Start Game Enabled, bit 9)", Row(model, "Flags"));
        Assert.Equal("11", Row(model, "Type"));
        Assert.Equal("50", Row(model, "Priority"));

        // The schema's (xEdit) names for bit 9 and type 11 are not the executable's and must not appear.
        Assert.DoesNotContain("Exclude from dialogue export", Row(model, "Flags"), StringComparison.Ordinal);
        Assert.DoesNotContain("DLC04", Row(model, "Type"), StringComparison.Ordinal);
    }

    [Fact]
    public void Quest_Fallout4LegacyData_ReadsItsOwnOffsets_AndTheLastChunkWins()
    {
        byte[] data = [0x11, 0x46, 0, 0, 0x00, 0x00, 0x20, 0x40, 0x07, 0, 0, 0];

        var alone = Quest(Decode(BethesdaGame.Fallout4, "QUST", ("DATA", data)), BethesdaGame.Fallout4);
        Assert.Equal("70", Row(alone, "Priority"));
        Assert.Equal("0x0011 (Start Game Enabled, Starts Enabled)", Row(alone, "Flags"));
        Assert.Equal("Side Quests (7)", Row(alone, "Type"));
        Assert.Equal("2.50", Row(alone, "Delay Time"));
        // Near misses: DNAM's priority offset (+2) on DATA bytes reads 0; the delay at +3 or +8 reads "0.00".
        Assert.NotEqual("0", Row(alone, "Priority"));
        Assert.NotEqual("0.00", Row(alone, "Delay Time"));

        var dataThenDnam = Quest(
            Decode(BethesdaGame.Fallout4, "QUST", ("DATA", data), ("DNAM", QuestDnam)), BethesdaGame.Fallout4);
        var dnamThenData = Quest(
            Decode(BethesdaGame.Fallout4, "QUST", ("DNAM", QuestDnam), ("DATA", data)), BethesdaGame.Fallout4);
        Assert.Equal("85", Row(dataThenDnam, "Priority"));
        Assert.Equal("70", Row(dnamThenData, "Priority"));
    }

    [Fact]
    public void Quest_Fallout76Data20_IsShownAsStoredBytes()
    {
        byte[] data = [0x00, 0x81, 0, 0, 0x01, 0, 0, 0, 0x32, 0, 0, 0, 0, 0, 0, 0, 0x02, 0, 0, 0];
        var tree = Decode(BethesdaGame.Fallout76, "QUST", ("DATA", data));

        // The decoder leaves Fallout 76's record-level union raw, labeled "General" with its own signature.
        var general = Assert.Single(tree);
        Assert.Equal("General", general.Label);
        Assert.Equal("DATA", general.Signature);
        Assert.True(general.IsRaw);

        var model = Quest(tree, BethesdaGame.Fallout76);
        Assert.Equal("DATA, 20 bytes: 0081000001000000320000000000000002000000", Row(model, "General (stored)"));
        // Near miss: Fallout 4's DNAM offsets would print priority 0 (the byte at +2); no field is decoded.
        Assert.Null(Row(model, "Priority"));
        Assert.Null(Row(model, "Flags"));
        Assert.Null(Row(model, "Type"));
    }

    [Fact]
    public void Quest_Fallout76Dnam12_TakesFallout4Offsets_WithoutNames()
    {
        byte[] dnam = [0x00, 0x01, 0x50, 0x00, 0x00, 0x00, 0x20, 0x40, 0x02, 0, 0, 0];
        var tree = Decode(BethesdaGame.Fallout76, "QUST", ("DNAM", dnam));
        Assert.True(Assert.Single(tree).IsRaw);

        var model = Quest(tree, BethesdaGame.Fallout76);
        Assert.Equal("80", Row(model, "Priority"));
        Assert.Equal("0x0100", Row(model, "Flags"));
        Assert.Equal("2", Row(model, "Type"));
        Assert.Equal("2.50", Row(model, "Delay Time"));
        Assert.Null(Row(model, "General (stored)"));
        // Near miss: the delay read at +3 or +8 is "0.00".
        Assert.NotEqual("0.00", Row(model, "Delay Time"));
    }

    [Fact]
    public void Quest_Fallout76_KeepsDisplayTextAfterQost()
    {
        const BethesdaGame game = BethesdaGame.Fallout76;
        var tables = LocalizedStringTables.Create(new Dictionary<uint, string>
        {
            [0x00040EFC] = "First objective",
            [0x00040EFD] = "Second objective notes",
            [0x00040EFE] = "Second objective",
            [0x00040F00] = "Objective with SNAM"
        }, new Dictionary<uint, string>(), new Dictionary<uint, string>(), false);
        RawSubrecord[] subrecords =
        [
            new("QOBJ", [0x32, 0x00]),
            new("FNAM", [0, 0, 0, 0]),
            new("QOST", [0, 0]),
            new("NNAM", [0xFC, 0x0E, 0x04, 0]),
            new("QSTA", [0x27, 0, 0, 0, 0, 2, 0, 0, 0, 0, 0xD0, 7, 0, 0]),
            new("QOBJ", [0x64, 0x00]),
            new("FNAM", [0, 0, 0, 0]),
            new("QOST", [0, 0]),
            new("QOTM", [0x00, 0x10, 0, 0]),
            new("NAM1", [0xFD, 0x0E, 0x04, 0]),
            new("NNAM", [0xFE, 0x0E, 0x04, 0]),
            new("QOBJ", [0x96, 0x00]),
            new("FNAM", [0, 0, 0, 0]),
            new("SNAM", [0, 0]),
            new("NNAM", [0x00, 0x0F, 0x04, 0])
        ];
        var schema = EsmSchemas.IndexForGame(game)!["QUST"];
        var tree = SchemaRecordDecoder.Decode(schema, subrecords, game: game, localizedStrings: tables);

        Assert.Equal(["[50]|First objective|", "[100]|Second objective|", "[150]|Objective with SNAM|"],
            Items(Quest(tree, game), "Objectives"));
        var objectives = Assert.Single(tree, node => node.Label == "Objectives").Children;
        var qost = Assert.Single(objectives[0].Children, node => node.Signature == "QOST");
        Assert.True(qost.IsRaw);
        Assert.Equal(new byte[] { 0, 0 }, Assert.IsType<byte[]>(qost.RawValue));
        var targets = Assert.Single(objectives[0].Children, node => node.Label == "Targets");
        Assert.Equal("QSTA", Assert.Single(Assert.Single(targets.Children).Children).Signature);
        Assert.Equal(0x00001000u, Assert.Single(objectives[1].Children, node => node.Signature == "QOTM").FormId);
        Assert.Equal("Second objective notes",
            Assert.Single(objectives[1].Children, node => node.Signature == "NAM1").Value);
        Assert.DoesNotContain(tree, node => node.Signature is "QOST" or "QOTM" or "NNAM" or "QSTA");
    }

    [Fact]
    public void Quest_Fallout4_ReadsNestedStageIndexAndDisplayText()
    {
        var tree = Decode(BethesdaGame.Fallout4, "QUST",
            ("DNAM", QuestDnam),
            ("INDX", new byte[] { 0x0A, 0x00, 0x02, 0x00 }),
            ("QSDT", new byte[] { 0x01 }),
            ("CNAM", new byte[] { 0x05, 0, 0, 0 }),
            ("INDX", new byte[] { 0x14, 0x00, 0x00, 0x00 }),
            ("QSDT", new byte[] { 0x02 }),
            ("QOBJ", new byte[] { 0x0A, 0x00 }),
            ("FNAM", new byte[] { 0, 0, 0, 0 }),
            ("NNAM", new byte[] { 0x07, 0, 0, 0 }));

        // The decoder's shape since QUEST-LOG-NESTED (the walk of a group's unsigned arrays, Fallout 4's among the
        // three games that take it): one "Stages" node holds both stages, each its INDX struct and its "Log Entries"
        // (QSDT, and CNAM in the first); QOBJ, FNAM and NNAM form one "Objectives" element. Before, each INDX opened
        // its own "Stages" node and QSDT and CNAM stayed top-level raw nodes (the old shape: "General|DNAM|False",
        // "Stages||False", "QSDT|QSDT|True", "CNAM|CNAM|True", "Stages||False", "QSDT|QSDT|True", "Objectives||False").
        Assert.Equal(
            ["General|DNAM|False", "Stages||False", "Objectives||False"],
            tree.Select(n => $"{n.Label}|{n.Signature}|{n.IsRaw}").ToList());
        var stage = tree[1].Children[0];
        Assert.Equal(2, tree[1].Children.Count);
        Assert.Equal(["Stage Index", "Log Entries"], stage.Children.Select(child => child.Label));
        var indx = stage.Children[0];
        Assert.Equal("Stage Index", indx.Label);
        Assert.Equal("INDX", indx.Signature);
        Assert.Null(indx.RawValue);
        Assert.Equal(10L, DecodedTreeReader.Int(DecodedTreeReader.ChildByLabel(indx, "Stage Index")));

        // The log entry's text is its CNAM lstring: decoded without the plugin's tables here, its placeholder.
        var model = Quest(tree, BethesdaGame.Fallout4);
        Assert.Equal(["[10]|Flags 0x01|", "[10] Log Entry|<lstring #5>|", "[20]|Flags 0x02|"],
            Items(model, "Stages"));
        Assert.Equal(["[10]|<lstring #7>|"], Items(model, "Objectives"));

        // Near miss: HEAD's reading of the same tree finds no stage index and no objective text.
        var head = Quest(tree, BethesdaGame.FalloutNewVegas);
        Assert.DoesNotContain(head.Sections, section => section.Title == "Stages");
        Assert.Equal(["[10]|(no text)|"], Items(head, "Objectives"));
    }

    [Fact]
    public void Weapon_Fallout4Dnam_ReadsTheEmulatedOffsets()
    {
        var model = Weapon(
            Decode(BethesdaGame.Fallout4, "WEAP", ("DNAM", WeaponDnam(0x0001F276, 9)), ("CRDT", Crdt()),
                ("DAMA", new byte[] { 0x81, 0x0A, 0x06, 0x00, 0x18, 0, 0, 0 })),
            BethesdaGame.Fallout4);

        Assert.Equal("Gun (9)", Row(model, "Type"));
        Assert.Equal("18", Row(model, "Damage"));
        Assert.Equal("1.25", Row(model, "Attack Speed"));
        Assert.Equal("300", Row(model, "Clip Size"));
        Assert.Equal("64.0", Row(model, "Min Range"));
        Assert.Equal("512.0", Row(model, "Max Range"));
        Assert.Equal("x2", Row(model, "Critical Damage Multiplier"));
        Assert.Equal("1.00", Row(model, "Critical Charge Bonus"));
        Assert.Equal("3.0", Row(model, "Weight"));
        Assert.Equal("45", Row(model, "Value"));
        Assert.Equal(0x0001F276u, Entry(model, "Ammo")?.LinkedFormId);
        Assert.Equal(["0x00060A81|24|00060A81"], Items(model, "Damage Types"));
        foreach (var absent in new[]
                 {
                     "Shots / Sec", "DPS", "Health", "Strength Requirement", "Skill Requirement",
                     "Critical Chance Multiplier", "Critical Damage", "Skill",
                     // With ammo, CalculateAttackDamage adds the ammo's damage and never reads fSecondaryDamage.
                     "Secondary Damage"
                 })
        {
            Assert.Null(Row(model, absent));
        }

        // Near misses: the u16 read one byte late (+68) is 256; a byte-wide clip of 300 is 44; DAMA's first value
        // as the damage is 24.
        Assert.DoesNotContain(Row(model, "Damage"), WeaponDamageNearMisses);
        Assert.NotEqual("44", Row(model, "Clip Size"));

        // HEAD's New Vegas reading of the same tree: no DATA (damage 0) and type 9 through New Vegas's enum.
        var head = Weapon(
            Decode(BethesdaGame.Fallout4, "WEAP", ("DNAM", WeaponDnam(0x0001F276, 9))), BethesdaGame.FalloutNewVegas);
        Assert.Equal("0", Row(head, "Damage"));
        Assert.Equal("Launcher", Row(head, "Type"));
    }

    [Theory]
    // CalculateAttackDamage returns fSecondaryDamage only with no ammo and eType 9.
    [InlineData(0u, 9, "6.0")]
    // With ammo (the type-only gate's near miss) and for any other type, the function never reads it.
    [InlineData(0x0001F276u, 9, null)]
    [InlineData(0u, 1, null)]
    public void Weapon_Fallout4SecondaryDamage_ShowsOnlyOnTheBranchThatReadsIt(uint ammo, int type, string? expected)
    {
        var model = Weapon(Decode(BethesdaGame.Fallout4, "WEAP", ("DNAM", WeaponDnam(ammo, (byte)type))),
            BethesdaGame.Fallout4);

        Assert.Equal(expected, Row(model, "Secondary Damage"));
        Assert.Equal("18", Row(model, "Damage"));
    }

    [Theory]
    // WEAPON_TYPE (PDB) in the schema's Animation Type order: 0 HAND_TO_HAND, 9 GUN, 11 MINE.
    [InlineData(0, "HandToHandMelee (0)")]
    [InlineData(9, "Gun (9)")]
    [InlineData(11, "Mine (11)")]
    // 12 is WEAPON_TYPE_COUNT, not a type: the number alone.
    [InlineData(12, "12")]
    public void Weapon_Fallout4Type_NamesThePdbWeaponTypes(int type, string expected)
    {
        var model = Weapon(Decode(BethesdaGame.Fallout4, "WEAP", ("DNAM", WeaponDnam(0x0001F276, (byte)type))),
            BethesdaGame.Fallout4);

        Assert.Equal(expected, Row(model, "Type"));
        // Near miss: New Vegas's WeaponType enum, which HEAD applied, names 9 "Launcher".
        Assert.DoesNotContain("Launcher", Row(model, "Type"), StringComparison.Ordinal);
    }

    [Fact]
    public void Weapon_Fallout76Dnam_IsShownAsStoredSchemaFields()
    {
        var dnam = new byte[170];
        BinaryPrimitives.WriteUInt16LittleEndian(dnam.AsSpan(81), 41);
        var model = Weapon(
            Decode(BethesdaGame.Fallout76, "WEAP", ("DNAM", dnam), ("CRDT", Crdt()),
                ("DAMA", new byte[] { 0x81, 0x0A, 0x06, 0x00, 0x18, 0, 0, 0, 0, 0, 0, 0 })),
            BethesdaGame.Fallout76);

        var stored = Row(model, "Data (stored)");
        Assert.NotNull(stored);
        Assert.StartsWith("DNAM, schema fields: Ammo = 0x00000000; Speed = 0; ", stored, StringComparison.Ordinal);
        Assert.Contains("; Base Damage = 41; Sound Data { Sound Level = 0; ", stored, StringComparison.Ordinal);
        // The struct stops at the non-uniform AccuracyBonus union at +119: the 51-byte tail of a 170-byte DNAM.
        Assert.EndsWith("; AccuracyBonus = " + new string('0', 102), stored, StringComparison.Ordinal);
        Assert.Equal("x2", Row(model, "Critical Damage Multiplier"));
        Assert.Equal("1.00", Row(model, "Critical Charge Bonus"));
        Assert.Equal("DAMA, 12 bytes: 810A06001800000000000000", Row(model, "Damage Types (stored)"));
        Assert.DoesNotContain(model.Sections, section => section.Title == "Damage Types");

        // Near miss: Fallout 4's offsets on these bytes (damage at +67) would print 0; nothing is decoded as an
        // engine row, and Fallout 4's labels never appear.
        foreach (var absent in new[] { "Damage", "Type", "Clip Size", "Weight", "Value", "Ammo", "Skill" })
        {
            Assert.Null(Row(model, absent));
        }

        Assert.DoesNotContain("Damage - Base", stored, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(15, "15")]
    // The x0.01 arm below form version 68 is not applied (no retail record is below it; SA-1).
    [InlineData(1500, "1500")]
    public void Armor_Fallout4_ReadsFnamRatingAndData(int rating, string expected)
    {
        var fnam = new byte[8];
        BinaryPrimitives.WriteUInt16LittleEndian(fnam, (ushort)rating);
        var model = Armor(
            Decode(BethesdaGame.Fallout4, "ARMO",
                ("DATA", new byte[] { 0x3C, 0, 0, 0, 0x00, 0x00, 0x00, 0x41, 0, 0, 0, 0 }),
                ("FNAM", fnam),
                ("DAMA", new byte[] { 0x81, 0x0A, 0x06, 0x00, 0x0F, 0, 0, 0 })),
            BethesdaGame.Fallout4);

        Assert.Equal(expected, Row(model, "Armor Rating"));
        Assert.Equal("8.0", Row(model, "Weight"));
        Assert.Equal("60", Row(model, "Value"));
        Assert.Equal("0", Row(model, "Health"));
        Assert.Equal(["0x00060A81|15|00060A81"], Items(model, "Damage Types"));
        foreach (var absent in new[] { "Damage Threshold", "Damage Resistance", "Biped Flags", "General Flags" })
        {
            Assert.Null(Row(model, absent));
        }

        // Near misses: the rating / 100 (0 or 15) and x0.01.
        Assert.NotEqual((rating / 100).ToString(System.Globalization.CultureInfo.InvariantCulture),
            Row(model, "Armor Rating"));

        // HEAD's New Vegas reading: no DNAM (DR 0) and no BMDT (flags 0).
        var head = Armor(Decode(BethesdaGame.Fallout4, "ARMO", ("FNAM", fnam)), BethesdaGame.FalloutNewVegas);
        Assert.Equal("0", Row(head, "Damage Resistance"));
        Assert.Equal("0x00000000", Row(head, "Biped Flags"));
        Assert.Null(Row(head, "Armor Rating"));
    }

    [Fact]
    public void Armor_Fallout76_TakesTheUnchangedFnam_AndStoresDama()
    {
        var fnam = new byte[12];
        BinaryPrimitives.WriteUInt16LittleEndian(fnam, 15);
        var model = Armor(
            Decode(BethesdaGame.Fallout76, "ARMO",
                ("DATA", new byte[] { 0x3C, 0, 0, 0, 0x00, 0x00, 0x00, 0x41, 0, 0, 0, 0 }),
                ("FNAM", fnam),
                ("DAMA", new byte[] { 0x81, 0x0A, 0x06, 0x00, 0x0F, 0, 0, 0, 0, 0, 0, 0 })),
            BethesdaGame.Fallout76);

        Assert.Equal("15", Row(model, "Armor Rating"));
        Assert.Equal("8.0", Row(model, "Weight"));
        Assert.Equal("DAMA, 12 bytes: 810A06000F00000000000000", Row(model, "Damage Types (stored)"));
        Assert.DoesNotContain(model.Sections, section => section.Title == "Damage Types");
    }

    [Theory]
    [InlineData(BethesdaGame.Fallout4)]
    [InlineData(BethesdaGame.Fallout76)]
    public void Armor_Fallout4And76_ReadsWorldModelsWithoutTreatingAddonAsFilename(BethesdaGame game)
    {
        var tree = Decode(game, "ARMO",
            ("MOD2", "armor\\male.nif\0"u8.ToArray()),
            ("MOD4", "armor\\female.nif\0"u8.ToArray()),
            ("INDX", new byte[2]),
            ("MODL", new byte[] { 0x45, 0x23, 0x01, 0x00 }));
        var addons = Assert.Single(tree, node => node.Label == "Models");
        var addon = Assert.Single(Assert.Single(addons.Children).Children, node => node.Signature == "MODL");
        Assert.Equal(0x00012345u, addon.FormId);

        var model = Armor(tree, game);

        Assert.Equal("armor\\male.nif", Row(model, "Male World Model"));
        Assert.Equal("armor\\female.nif", Row(model, "Female World Model"));
        Assert.Null(Row(model, "Model"));
    }

    [Fact]
    public void Armor_FalloutNewVegas_KeepsLegacyModelPath()
    {
        var model = Armor(
            Decode(BethesdaGame.FalloutNewVegas, "ARMO",
                ("MODL", "armor\\legacy.nif\0"u8.ToArray())),
            BethesdaGame.FalloutNewVegas);

        Assert.Equal("armor\\legacy.nif", Row(model, "Model"));
        Assert.Null(Row(model, "Male World Model"));
        Assert.Null(Row(model, "Female World Model"));
    }

    [Fact]
    public void DamageTypes_Fallout4_SkipsFormIdZero_IgnoresARemainder_AndTakesTheLastChunk()
    {
        byte[] first = [0, 0, 0, 0, 0x05, 0, 0, 0, 0x81, 0x0A, 0x06, 0x00, 0x18, 0, 0, 0, 0xAA, 0xBB, 0xCC];
        byte[] second = [0x85, 0x0A, 0x06, 0x00, 0x2C, 0x01, 0, 0];

        var one = Armor(Decode(BethesdaGame.Fallout4, "ARMO", ("DAMA", first)), BethesdaGame.Fallout4);
        // Near miss: listing FormID 0 would add "0x00000000|5".
        Assert.Equal(["0x00060A81|24|00060A81"], Items(one, "Damage Types"));

        // BGSTypedFormValuePair::Load clears the list before each chunk, so a second DAMA replaces the first.
        var two = Armor(Decode(BethesdaGame.Fallout4, "ARMO", ("DAMA", first), ("DAMA", second)),
            BethesdaGame.Fallout4);
        Assert.Equal(["0x00060A85|300|00060A85"], Items(two, "Damage Types"));
    }

    [Fact]
    public void Npc_Fallout4_ShowsThePcLevelMultiplierAtTheEngineScale()
    {
        var model = Npc(
            Decode(BethesdaGame.Fallout4, "NPC_", ("ACBS", Acbs(0xB3, 1000, 10, 0, 0x0003)),
                ("TPLT", new byte[] { 0x45, 0x23, 0x01, 0x00 })),
            BethesdaGame.Fallout4);

        Assert.Equal("Yes", Row(model, "Female"));
        Assert.Equal("1", Row(model, "Level Multiplier (stored)"));
        Assert.Equal("1000", Row(model, "Level (encoded)"));
        Assert.Equal("10", Row(model, "Minimum Level"));
        Assert.Equal("0", Row(model, "Maximum Level"));
        Assert.Equal("0x000000B3", Row(model, "Actor Flags"));
        Assert.Equal("0x0003 (Traits, Stats)", Row(model, "Template Flags"));
        Assert.Equal(
            "Female, Race, Voice Type (Traits); Level, Minimum Level, Maximum Level, PC level multiplier flag (Stats)",
            Row(model, "Template Overrides"));

        // Near misses: x0.01 gives a multiplier of 10; HEAD's single "Level" row shows the raw 1000.
        Assert.NotEqual("10", Row(model, "Level Multiplier (stored)"));
        Assert.Null(Row(model, "Level"));
    }

    [Theory]
    [InlineData(0xB3u, 750, "Level Multiplier (stored)", "0.75")]
    [InlineData(0x33u, 6, "Level", "6")]
    public void Npc_Fallout4_LevelVariants(uint flags, int level, string label, string expected)
    {
        var model = Npc(Decode(BethesdaGame.Fallout4, "NPC_", ("ACBS", Acbs(flags, (ushort)level, 10, 0, 0))),
            BethesdaGame.Fallout4);

        Assert.Equal(expected, Row(model, label));
        Assert.Null(Row(model, "Template Flags"));
        Assert.Null(Row(model, "Template Overrides"));
    }

    [Fact]
    public void Npc_Fallout4_TemplateOverrides_TakeTheTemplateActorEntryBeforeTplt()
    {
        var tpta = new byte[52];
        BinaryPrimitives.WriteUInt32LittleEndian(tpta.AsSpan(4), 0x0000365D);

        // TPLT absent, TPTA entry 1 set: GetTemplateForm gives Stats its template (Fallout4.esm 000C97C7's shape).
        var statsOnly = Npc(
            Decode(BethesdaGame.Fallout4, "NPC_", ("ACBS", Acbs(0x00, 5, 0, 0, 0x0003)), ("TPTA", tpta)),
            BethesdaGame.Fallout4);
        Assert.Equal("Level, Minimum Level, Maximum Level, PC level multiplier flag (Stats)",
            Row(statsOnly, "Template Overrides"));

        // Near miss: the TPLT-only gate names nothing here; with neither TPTA[n] nor TPLT a set flag names nothing.
        var neither = Npc(Decode(BethesdaGame.Fallout4, "NPC_", ("ACBS", Acbs(0x00, 5, 0, 0, 0x0003))),
            BethesdaGame.Fallout4);
        Assert.Null(Row(neither, "Template Overrides"));
        Assert.Equal("0x0003 (Traits, Stats)", Row(neither, "Template Flags"));

        // TPLT zero is no template either.
        var zeroTemplate = Npc(
            Decode(BethesdaGame.Fallout4, "NPC_", ("ACBS", Acbs(0x00, 5, 0, 0, 0x0003)), ("TPLT", new byte[] { 0, 0, 0, 0 })),
            BethesdaGame.Fallout4);
        Assert.Null(Row(zeroTemplate, "Template Overrides"));
    }

    [Fact]
    public void Npc_Fallout76_ShowsTheEncodedLevel_WithoutAScaleOrNames()
    {
        var model = Npc(
            Decode(BethesdaGame.Fallout76, "NPC_", ("ACBS", Acbs(0xB3, 100, 10, 0, 0x0003)),
                ("TPLT", new byte[] { 0x45, 0x23, 0x01, 0x00 })),
            BethesdaGame.Fallout76);

        Assert.Equal("100", Row(model, "Level (encoded)"));
        Assert.Equal("10", Row(model, "Minimum Level"));
        Assert.Equal("0", Row(model, "Maximum Level"));
        Assert.Null(Row(model, "Level Multiplier (stored)"));
        Assert.Equal("0x0003", Row(model, "Template Flags"));
        Assert.Null(Row(model, "Template Overrides"));
        Assert.Equal("0x000000B3", Row(model, "Actor Flags"));
    }

    [Theory]
    [InlineData(BethesdaGame.Skyrim)]
    [InlineData(BethesdaGame.Oblivion)]
    public void OtherGames_NeverReachTheFallout4Branch(BethesdaGame game)
    {
        // The Fallout 4 branch would print Delay Time 2.50 for this DNAM. Skyrim reads its own DNAM by the schema's
        // labels (SKYRIM-QUEST-DNAM): Priority 85 here too (both games store it at +2), but no delay row, since Skyrim
        // stores none; Oblivion's view prints Priority only from Oblivion's own 2-byte DATA, which this tree lacks.
        var quest = Quest(Decode(BethesdaGame.Fallout4, "QUST", ("DNAM", QuestDnam)), game);
        Assert.Null(Row(quest, "Delay Time"));
        Assert.Null(Row(quest, "Quest Delay"));
        Assert.Equal(game == BethesdaGame.Skyrim ? "85" : null, Row(quest, "Priority"));
        // The Fallout 4 branch would print Damage 18 (WeaponDnam's u16 at +67) and Armor Rating 15 (this FNAM).
        Assert.NotEqual("18", Row(Weapon(Decode(BethesdaGame.Fallout4, "WEAP",
            ("DNAM", WeaponDnam(0x0001F276, 9))), game), "Damage"));
        var fnam = new byte[8];
        BinaryPrimitives.WriteUInt16LittleEndian(fnam, 15);
        Assert.Null(Row(Armor(Decode(BethesdaGame.Fallout4, "ARMO", ("FNAM", fnam)), game), "Armor Rating"));
        var npc = Npc(Decode(BethesdaGame.Fallout4, "NPC_", ("ACBS", Acbs(0xB3, 1000, 10, 0, 0x0003))), game);
        // The Fallout 4 branch would print Level Multiplier (stored) 1 and Template Flags 0x0003 for this ACBS.
        // Skyrim shows the encoded level and its bounds, unscaled (SK-VIEWS-2, Fallout 76's rows); Oblivion's view has
        // no "Level" row for it.
        if (game == BethesdaGame.Skyrim)
        {
            Assert.Equal("1000", Row(npc, "Level (encoded)"));
            Assert.Equal("10", Row(npc, "Minimum Level"));
            Assert.Null(Row(npc, "Level"));
        }

        Assert.Null(Row(npc, "Level Multiplier (stored)"));
        Assert.Null(Row(npc, "Template Flags"));
    }

    [Theory]
    [InlineData(0x0500UL, "0x0500 (Run Once, Warn on alias fill failure)")]
    [InlineData(0x0000UL, "0x0000")]
    [InlineData(0x8200UL, "0x8200 (bit 9, Has Dialogue Data)")]
    public void FormatFlags_ListsSetBitsAscending(ulong value, string expected)
    {
        Assert.Equal(expected, Fallout4ProfileFields.FormatFlags(value, 4, Fallout4ProfileFields.QuestFlagNames));
        Assert.Equal(expected[..6], Fallout4ProfileFields.FormatFlags(value, 4, null));
    }

    // A 132-byte Fallout 4 DNAM: speed 1.25, ranges 64 and 512, capacity 300, the given type, secondary 6.0,
    // weight 3.0, value 45, base damage 18, and 0x01 in the byte after the damage (the +68 near miss).
    private static byte[] WeaponDnam(uint ammo, byte type)
    {
        var dnam = new byte[132];
        BinaryPrimitives.WriteUInt32LittleEndian(dnam, ammo);
        BinaryPrimitives.WriteSingleLittleEndian(dnam.AsSpan(4), 1.25f);
        BinaryPrimitives.WriteSingleLittleEndian(dnam.AsSpan(16), 64f);
        BinaryPrimitives.WriteSingleLittleEndian(dnam.AsSpan(20), 512f);
        BinaryPrimitives.WriteUInt16LittleEndian(dnam.AsSpan(52), 300);
        dnam[54] = type;
        BinaryPrimitives.WriteSingleLittleEndian(dnam.AsSpan(55), 6f);
        BinaryPrimitives.WriteSingleLittleEndian(dnam.AsSpan(59), 3f);
        BinaryPrimitives.WriteUInt32LittleEndian(dnam.AsSpan(63), 45);
        BinaryPrimitives.WriteUInt16LittleEndian(dnam.AsSpan(67), 18);
        dnam[69] = 0x01;
        return dnam;
    }

    private static byte[] Crdt()
    {
        var crdt = new byte[12];
        BinaryPrimitives.WriteSingleLittleEndian(crdt, 2f);
        BinaryPrimitives.WriteSingleLittleEndian(crdt.AsSpan(4), 1f);
        return crdt;
    }

    // A 20-byte ACBS: flags +0, XP offset 0, level +6, minimum +8, maximum +10, template flags +14.
    private static byte[] Acbs(uint flags, ushort level, ushort minimum, ushort maximum, ushort templateFlags)
    {
        var acbs = new byte[20];
        BinaryPrimitives.WriteUInt32LittleEndian(acbs, flags);
        BinaryPrimitives.WriteUInt16LittleEndian(acbs.AsSpan(6), level);
        BinaryPrimitives.WriteUInt16LittleEndian(acbs.AsSpan(8), minimum);
        BinaryPrimitives.WriteUInt16LittleEndian(acbs.AsSpan(10), maximum);
        BinaryPrimitives.WriteUInt16LittleEndian(acbs.AsSpan(14), templateFlags);
        return acbs;
    }

    private static IReadOnlyList<DecodedNode> Decode(
        BethesdaGame game, string recordType, params (string Signature, byte[] Data)[] subrecords)
    {
        return SchemaRecordDecoder.Decode(EsmSchemas.IndexForGame(game)![recordType],
            subrecords.Select(s => new RawSubrecord(s.Signature, s.Data)).ToList(), game: game,
            formVersion: game == BethesdaGame.Fallout4 ? (ushort)131 : null);
    }

    private static RecordDetailModel Quest(IReadOnlyList<DecodedNode> tree, BethesdaGame game)
    {
        return new QuestProfile().Build(FormId, "Quest", null, tree, game, FormIdResolver.Empty, null);
    }

    private static RecordDetailModel Weapon(IReadOnlyList<DecodedNode> tree, BethesdaGame game)
    {
        return new WeaponProfile().Build(FormId, "Weapon", null, tree, game, FormIdResolver.Empty, null);
    }

    private static RecordDetailModel Armor(IReadOnlyList<DecodedNode> tree, BethesdaGame game)
    {
        return new ArmorProfile().Build(FormId, "Armor", null, tree, game, FormIdResolver.Empty, null);
    }

    private static RecordDetailModel Npc(IReadOnlyList<DecodedNode> tree, BethesdaGame game)
    {
        return new NpcProfile().Build(FormId, "Npc", null, tree, game, FormIdResolver.Empty, null);
    }

    private static RecordDetailEntry? Entry(RecordDetailModel model, string label)
    {
        return model.Sections.SelectMany(section => section.Entries).SingleOrDefault(entry => entry.Label == label);
    }

    private static string? Row(RecordDetailModel model, string label)
    {
        return Entry(model, label)?.Value;
    }

    private static List<string> Items(RecordDetailModel model, string sectionTitle)
    {
        var section = Assert.Single(model.Sections, candidate => candidate.Title == sectionTitle);
        return section.Entries
            .SelectMany(entry => entry.Items ?? [])
            .Select(item => $"{item.Label}|{item.Value}|{item.LinkedFormId:X8}")
            .ToList();
    }
}
