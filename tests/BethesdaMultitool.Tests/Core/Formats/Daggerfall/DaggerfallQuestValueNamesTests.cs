using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Daggerfall;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Daggerfall.DaggerfallQbnFixture;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

/// <summary>
///     The names FALL.EXE's tables, MAGIC.DEF and FACTION.TXT's types give a quest program's values, on synthetic
///     programs and files (docs/formats/daggerfall-qbn-20261013.md section 5a). Every expected name is the read's
///     (TestOutput/matrix-plan-20261116/DF-QUEST-VALUES, READ.md sections 2 to 6 as VERIFY.md corrects them), written
///     out here, and each test carries the near miss a plausible wrong reading would give.
/// </summary>
public class DaggerfallQuestValueNamesTests
{
    /// <summary>
    ///     A FACTION.TXT shaped as the game ships it: the header comment's sgroup line before its type lines (a reader
    ///     that took any "; NAME n" pair would call type 0 COMMONER), then declarations, one nested and indented.
    /// </summary>
    private static readonly string[] FactionText =
    [
        "; The field sgroup should be set to one of the following values:", "; COMMONER\t0",
        "; The faction type is one of the following:", "; facDAEDRA\t\t0", "; facTEMPLE\t\t9", "",
        "#21", "type: 9", "name: The Akatosh Chantry", "", "\t#22", "\ttype: 9", "\tname: The Order of Arkay", "",
        "#368", "type: 2", "name: The Knights of the Dragon", "", "#408", "type: 2", "name: The Order of the Candle",
        "", "#1", "type: 0", "name: Clavicus Vile"
    ];

    /// <summary>
    ///     A MAGIC.DEF: the u32 count, then one 62-byte record per entry, its name NUL-padded to 32 bytes and its
    ///     sorting byte at +0x20 (the base item's group and subgroup at +0x21 and +0x22 left 0xFF).
    /// </summary>
    internal static byte[] MagicDef(params (string Name, byte Selector)[] records)
    {
        var bytes = new byte[4 + records.Length * DaggerfallMagicDef.RecordLength];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, (uint)records.Length);
        for (var i = 0; i < records.Length; i++)
        {
            var record = bytes.AsSpan(4 + i * DaggerfallMagicDef.RecordLength, DaggerfallMagicDef.RecordLength);
            Encoding.Latin1.GetBytes(records[i].Name).CopyTo(record);
            record[DaggerfallMagicDef.SelectorOffset] = records[i].Selector;
            record[0x21] = 0xFF;
            record[0x22] = 0xFF;
        }

        return bytes;
    }

    private static DaggerfallQbnFile Decode(IReadOnlyList<byte[]>? items = null, IReadOnlyList<byte[]>? npcs = null,
        IReadOnlyList<byte[]>? places = null, IReadOnlyList<byte[]>? foes = null)
    {
        var sections = new Dictionary<DaggerfallQbnSection, IReadOnlyList<byte[]>>
        {
            [DaggerfallQbnSection.Item] = items ?? [],
            [DaggerfallQbnSection.Npc] = npcs ?? [],
            [DaggerfallQbnSection.Place] = places ?? [],
            [DaggerfallQbnSection.Foe] = foes ?? [],
            [DaggerfallQbnSection.State] = [State(0, false, 0, Hash("s0"))],
            [DaggerfallQbnSection.Action] = [ActionRecord(51, 1, -1, Reference(9, 0))]
        };
        return DaggerfallQbnFile.Parse(Build(sections), "TEST.QBN");
    }

    private static DaggerfallQuestReference At(IReadOnlyList<DaggerfallQuestReference> references,
        DaggerfallQbnSection section, int index)
    {
        return Assert.Single(references, r => r.Section == section && r.RecordIndex == index && r.Slot == -1);
    }

    /// <summary>
    ///     The tables carry the read's counts and its anchors (VERIFY section 2): templates 276, 0x115, 0x11C and 0x11F
    ///     are "Gold pieces", "Book", "Painting" and "Map"; group 9 lists Torch to Parchment; groups 4, 5 and 11 have
    ///     no list. Every name fits its 32-byte field with a NUL.
    /// </summary>
    [Fact]
    public void Tables_HoldTheReadsCountsAndAnchors()
    {
        var templates = DaggerfallQuestValueTables.ItemTemplateNames;

        Assert.Equal((43, 20, 288, 29), (DaggerfallQuestValueTables.CreatureNames.Count,
            DaggerfallQuestValueTables.ClassNames.Count, templates.Count, DaggerfallQuestValueTables.ItemGroups.Count));
        Assert.Null(DaggerfallQuestValueTables.ClassNames[19]);
        Assert.Equal([4, 5, 11],
            Enumerable.Range(0, 29).Where(group => DaggerfallQuestValueTables.ItemGroups[group] is null));
        Assert.Equal(("Gold pieces", "Book", "Painting", "Map"), (templates[276],
            templates[DaggerfallQuestValueTables.BookTemplate], templates[DaggerfallQuestValueTables.PaintingTemplate],
            templates[DaggerfallQuestValueTables.MapTemplate]));
        Assert.Equal(["Torch", "Lantern", "Bandage", "Oil", "Candle", "Parchment"],
            DaggerfallQuestValueTables.ItemGroups[9]!.Select(index => templates[index]));

        // The 26 lists hold 296 indices: with their 26 0xFFFF ends, the 644 bytes FALL.EXE stores between the lists'
        // start and the pointer table at 0x185F88 (measure/fall_exe_tables.out.txt).
        Assert.Equal(296, DaggerfallQuestValueTables.ItemGroups.Sum(list => list?.Count ?? 0));
        Assert.All(DaggerfallQuestValueTables.ItemGroups.OfType<IReadOnlyList<int>>().SelectMany(list => list),
            index => Assert.InRange(index, 0, 287));
        Assert.All(templates, name => Assert.InRange(name.Length, 1, 31));
        Assert.Equal(13, DaggerfallQuestValueTables.BuildingTalkNames.Count);
        Assert.Equal(10, DaggerfallQuestValueTables.KnightlyOrders.Count);
    }

    /// <summary>
    ///     A foe's monster id names a creature below 0x80 and a class from it, in FALL.EXE's spelling. Near misses:
    ///     MONSTER.BSA's "Sabertooth Tiger" and CLASS03.CFG's "Sorcerer"; 98 read as no creature (the game reads it as
    ///     0); the creature table read at 130; CLASS16.CFG for 147 (it loads ENEMY000.CFG, and its name pointer is
    ///     null); 43 named "Nux Vomica" from the pointer array's run-on.
    /// </summary>
    [Fact]
    public void Foes_AreNamedFromFallExesCreatureAndClassTables_InTheExesSpelling()
    {
        var program = Decode(foes:
        [
            Foe(0, 27, 1, Hash("f0")), Foe(1, 5, 1, Hash("f1")), Foe(2, 98, 1, Hash("f2")), Foe(3, 130, 1, Hash("f3")),
            Foe(4, 131, 1, Hash("f4")), Foe(5, 146, 1, Hash("f5")), Foe(6, 147, 1, Hash("f6")),
            Foe(7, 43, 1, Hash("f7")), Foe(8, 148, 1, Hash("f8"))
        ]);

        // No install file is needed: an index that read nothing names them all the same.
        var references = DaggerfallQuestReferenceIndex.Empty.Resolve(program);

        Assert.Equal(9, references.Count);
        Assert.All(references, r => Assert.Equal(DaggerfallQuestReferenceKind.Foe, r.Kind));
        Assert.All(references, r => Assert.Equal(DaggerfallQuestNameProvenance.ExecutableTable, r.Provenance));
        Assert.Equal("F0 foe 27 = Daedroth", references[0].Summary);
        Assert.Equal("Sabretooth tiger", references[1].Text);
        Assert.Equal("Rat (the game reads 98 as creature 0)", references[2].Text);
        Assert.Equal("Rat", Assert.Single(references[2].Targets).Name);
        Assert.Equal("F3 foe 130 = Battlemage (stats from CLASS02.CFG)", references[3].Summary);
        Assert.Equal("Sorceror", Assert.Single(references[4].Targets).Name);
        Assert.Equal("Custom (stats from CLASS18.CFG)", references[5].Text);
        Assert.All(references.Take(6), r => Assert.True(r.IsPrintedName));

        Assert.Equal(DaggerfallQuestReferenceStatus.Missing, references[6].Status);
        Assert.Contains("null pointer", references[6].Text, StringComparison.Ordinal);
        Assert.Contains("ENEMY000.CFG", references[6].Text, StringComparison.Ordinal);
        Assert.DoesNotContain("CLASS16", references[6].Text, StringComparison.Ordinal);
        Assert.Equal(
            "F7 foe 43 (not a creature: FALL.EXE names creatures 0 to 42, and its name table runs on into ingredient " +
            "names)", references[7].Summary);
        Assert.Equal("not a class: FALL.EXE names classes 128 to 146", references[8].Text);
        Assert.All(references.Skip(6), r => Assert.Empty(r.Targets));
    }

    /// <summary>
    ///     A non-gold item is the subgroup-th template of its group's list, group 13 always "Painting", group 7 "Book",
    ///     group 11 "Map". Near misses: a subgroup read as a template index (group 27 subgroup 3 would be "Diamond", it
    ///     is "Ruby"), group 13's subgroup 3 read past its one-entry list, a letter or a book taken as its record's
    ///     printed name, and gold named at all.
    /// </summary>
    [Fact]
    public void Items_AreNamedByGroupAndSubgroup_ThroughFallExesTemplateLists()
    {
        var program = Decode(items:
        [
            Item(0, 0, 14, 3, Hash("i0")), Item(1, 0, 13, 3, Hash("i1")), Item(2, 0, 9, 5, Hash("i2")),
            Item(3, 0, 7, 2, Hash("i3")), Item(4, 0, 11, 0, Hash("i4")), Item(5, 0, 3, -1, Hash("i5")),
            Item(6, 0, -1, -1, Hash("i6")), Item(7, 0x02, 500, 100, Hash("i7")), Item(8, 0, 0, 9, Hash("i8")),
            Item(9, 0, 29, 0, Hash("i9")), Item(10, 0, 27, 3, Hash("i10")), Item(11, 0, 28, 0, Hash("i11")),
            Item(12, 0, 6, -1, Hash("i12"))
        ]);

        var references = DaggerfallQuestReferenceIndex.Empty.Resolve(program);

        // Gold is no reference: the game prints its amount, and the record gives its bounds.
        Assert.Equal(12, references.Count);
        Assert.DoesNotContain(references, r => r.RecordIndex == 7);
        Assert.All(references, r => Assert.Equal(DaggerfallQuestNameProvenance.ExecutableTable, r.Provenance));

        var gem = At(references, DaggerfallQbnSection.Item, 0);
        Assert.Equal("I0 item group 14, subgroup 3 = Diamond", gem.Summary);
        Assert.True(gem.IsPrintedName);
        Assert.Equal("Ruby", At(references, DaggerfallQbnSection.Item, 10).Text);
        var painting = At(references, DaggerfallQbnSection.Item, 1);
        Assert.Equal(("Painting", true), (painting.Text, painting.IsPrintedName));
        var map = At(references, DaggerfallQbnSection.Item, 4);
        Assert.Equal(("Map", true), (map.Text, map.IsPrintedName));

        // Named, but not what the game prints for the record: a letter's reader sees its message, a book its title, and
        // group 28 subgroup 0 prints the amount.
        var letter = At(references, DaggerfallQbnSection.Item, 2);
        Assert.Equal(("Parchment", false), (letter.Text, letter.IsPrintedName));
        var book = At(references, DaggerfallQbnSection.Item, 3);
        Assert.Equal("Book (the game shows the title of the book it picks)", book.Text);
        Assert.Equal("Book", Assert.Single(book.Targets).Name);
        Assert.False(book.IsPrintedName);
        Assert.Equal(("Gold pieces", false), (At(references, DaggerfallQbnSection.Item, 11).Text,
            At(references, DaggerfallQbnSection.Item, 11).IsPrintedName));

        // A random subgroup lists its group's templates; a random group names no one template.
        var weapon = At(references, DaggerfallQbnSection.Item, 5);
        Assert.Equal(
            "one of group 3's 19 templates, as the game picks it: Dagger, Tanto, Staff, Shortsword, Wakazashi, " +
            "Broadsword, Saber, Longsword and 11 more", weapon.Text);
        Assert.Equal(19, weapon.Targets.Count);
        Assert.False(weapon.IsPrintedName);
        // A list that names some templates alike says how many names it lists: group 6's 41 templates carry 33 (counted
        // in the read's 14_value_names.json); the near miss calls the 33 names 41 templates.
        var clothing = At(references, DaggerfallQbnSection.Item, 12);
        Assert.Equal(
            "one of group 6's 41 templates (33 distinct names), as the game picks it: Straps, Armbands, Kimono, " +
            "Fancy Armbands, Sash, Eodoric, Shoes, Tall boots and 25 more", clothing.Text);
        Assert.Equal(33, clothing.Targets.Count);
        var random = At(references, DaggerfallQbnSection.Item, 6);
        Assert.Equal("I6 item group -1, subgroup -1 = a random group, any of groups 0 to 27 but 4, 5 and 11, then a " +
                     "template of it as the game picks it", random.Summary);
        Assert.Empty(random.Targets);

        Assert.Equal("subgroup 9 is past group 0's 4 templates (the game reads past the list)",
            At(references, DaggerfallQbnSection.Item, 8).Text);
        Assert.Equal(DaggerfallQuestReferenceStatus.Missing, At(references, DaggerfallQbnSection.Item, 9).Status);
    }

    /// <summary>
    ///     Groups 4 and 5 count MAGIC.DEF's records by +0x20: group 5 subgroup n is the n-th record whose +0x20 is not
    ///     0, group 4 the n-th whose +0x20 is 0. Near miss: the n-th record of the file (record 1, "The Masque of
    ///     Clavicus", for group 5 subgroup 1, and an artifact for group 4 subgroup 1). Neither kind is a printed name:
    ///     an enchanted item prints through sub_4A56A, which is not read. Without MAGIC.DEF they are unavailable, not
    ///     missing; a count the file cannot hold is refused.
    /// </summary>
    [Fact]
    public void MagicItems_TakeTheNthMagicDefRecordOfTheirGroupsKind()
    {
        var magic = DaggerfallMagicDef.Parse(MagicDef(("Silent %it", 0), ("The Masque of Clavicus", 1),
            ("%it of the Wise", 0), ("The Mehrunes Razor", 1), ("%it of Wildfire", 0)));
        Assert.Equal((5, 3, 2), (magic.Records.Count, magic.Regular.Count, magic.Artifacts.Count));
        var program = Decode(items:
        [
            Item(0, 0, 5, 1, Hash("i0")), Item(1, 0, 4, 1, Hash("i1")), Item(2, 0, 5, 2, Hash("i2")),
            Item(3, 0, 5, -1, Hash("i3")), Item(4, 0, 4, -1, Hash("i4"))
        ]);

        var references = DaggerfallQuestReferenceIndex.Create(magic: magic).Resolve(program);

        Assert.Equal("I0 item group 5, subgroup 1 = The Mehrunes Razor", references[0].Summary);
        Assert.False(references[0].IsPrintedName);
        Assert.Equal(DaggerfallQuestNameProvenance.GameData, references[0].Provenance);
        Assert.Equal("%it of the Wise (MAGIC.DEF, on a random base item)", references[1].Text);
        Assert.Equal("%it of the Wise", Assert.Single(references[1].Targets).Name);
        Assert.False(references[1].IsPrintedName);
        Assert.Equal(
            (DaggerfallQuestReferenceStatus.Missing, "MAGIC.DEF holds 2 artifacts, and subgroup 2 is past them"),
            (references[2].Status, references[2].Text));
        Assert.Equal(["The Masque of Clavicus", "The Mehrunes Razor"], references[3].Targets.Select(t => t.Name));
        Assert.False(references[3].IsPrintedName);
        Assert.Equal(["Silent %it", "%it of the Wise", "%it of Wildfire"], references[4].Targets.Select(t => t.Name));

        var bare = DaggerfallQuestReferenceIndex.Empty.Resolve(program);
        Assert.All(bare, r => Assert.Equal(DaggerfallQuestReferenceStatus.Unavailable, r.Status));
        Assert.Equal("I0 item group 5, subgroup 1 (no MAGIC.DEF)", bare[0].Summary);

        var error = Assert.Throws<InvalidDataException>(() =>
            DaggerfallMagicDef.Parse(MagicDef(("Silent %it", 0)).AsSpan(..^1)));
        Assert.Equal("it declares 1 records of 62 bytes, and the 61 bytes after the count hold 0", error.Message);
    }

    /// <summary>
    ///     A people group's kind, kind -6 and a building place's type are MAPS.BSA building types, named by the game's
    ///     talk menu; 16 and 17 to 20 have no talk name, and their palace and home say they are inferred. Near misses:
    ///     the NPC's value word (0 here, "Alchemists") read in place of its kind, kind 11 called a Mages Guild, the
    ///     questor (21) and a dungeon place named at all, and a "; " inside a text (the quest page joins a person's row
    ///     parts with it).
    /// </summary>
    [Fact]
    public void PeopleGroupsAndBuildingPlaces_NameTheirMapsBsaBuildingType()
    {
        var program = Decode(
            npcs:
            [
                Npc(0, 0x0001, 15, 0, Hash("p0")), Npc(1, 0x0001, 11, 0, Hash("p1")), Npc(2, 0x0001, 16, 0, Hash("p2")),
                Npc(3, 0x0001, 18, 0, Hash("p3")), Npc(4, 0x0001, 4, 0, Hash("p4")), Npc(5, 0x0001, 21, 0, Hash("p5")),
                Npc(6, 0x0001, -6, 0, Hash("p6"))
            ],
            places:
            [
                Place(0, 1, 0, 0, -1, Hash("l0")), Place(1, 2, 0, -1, -1, Hash("l1")),
                Place(2, 2, 1, 3, -1, Hash("l2")), Place(3, 2, 0, 2, 0, Hash("l3"))
            ]);

        var references = DaggerfallQuestReferenceIndex.Empty.Resolve(program);

        Assert.Equal<string>(
        [
            "L0 building 0 = Alchemists",
            "L3 building 2 = Armorers",
            "P0 building 15 = Taverns",
            "P1 building 11 = Guilds",
            "P2 building 16 = a palace (inferred from MAPS.BSA: building type 16 has no talk name, and its buildings " +
            "carry the rulers' factions)",
            "P3 building 18 = a home (inferred from MAPS.BSA: building types 17 to 20 have no talk name and mostly " +
            "no faction, though type 18 also hosts the Thieves Guild and the Dark Brotherhood), and the game matches " +
            "any of 17 to 20 with any other",
            "P4 building 4 (building type 4 has no name in FALL.EXE's talk menu)",
            "P6 building -6 = a person in any building that is not a home (a building type below 17)"
        ], references.Select(r => r.Summary));
        Assert.All(references, r => Assert.Equal(DaggerfallQuestReferenceKind.Building, r.Kind));
        Assert.DoesNotContain(references, r => r.Text.Contains("Mages", StringComparison.Ordinal));
        // The quest page joins a person's row parts with "; ", so no building text holds one.
        Assert.DoesNotContain(references, r => r.Text.Contains("; ", StringComparison.Ordinal));
        Assert.All(references, r => Assert.False(r.IsPrintedName));
    }

    /// <summary>
    ///     Kind -2 names its type from FACTION.TXT's header comment and lists the factions whose <c>type:</c> it is; 10
    ///     is FALL.EXE's list of ten knightly orders, named from FACTION.TXT where it declares them. Near misses: type
    ///     0 called COMMONER (a comment line that is not a type), the orders looked up as FACTION.TXT type 10 (none has
    ///     it), and a type no faction has named at all.
    /// </summary>
    [Fact]
    public void FactionTypes_ListTheFactionsOfTheirType_AndTenIsFallExesTenKnightlyOrders()
    {
        var bytes = Encoding.ASCII.GetBytes(string.Join("\r\n", FactionText));
        var types = DaggerfallFactionTypes.Parse(bytes);
        Assert.Equal(("facDAEDRA", "facTEMPLE"), (types.TypeNames[0], types.TypeNames[9]));
        Assert.Equal([21, 22], types.OfType(9).Select(declaration => declaration.Id));
        Assert.Equal("The Order of Arkay", types.OfType(9)[1].Name);
        Assert.Empty(types.OfType(10));
        var program = Decode(npcs:
        [
            Npc(0, 0x0001, -2, 9, Hash("p0")), Npc(1, 0x0001, -2, 10, Hash("p1")), Npc(2, 0x0001, -2, 5, Hash("p2")),
            Npc(3, 0x0001, -2, 0, Hash("p3"))
        ]);
        var index = DaggerfallQuestReferenceIndex.Create(factions: DaggerfallSaveVars.ParseFactionText(bytes),
            factionTypes: types);

        var references = index.Resolve(program);

        Assert.Equal(
            "P0 faction type 9 = facTEMPLE: one of 2 FACTION.TXT faction(s) at random: The Akatosh Chantry, The " +
            "Order of Arkay", references[0].Summary);
        Assert.Equal<int?>([21, 22], references[0].Targets.Select(target => target.FactionId));
        Assert.Equal(DaggerfallQuestNameProvenance.GameData, references[0].Provenance);

        var orders = references[1];
        Assert.Equal<int?>([368, 408, 409, 410, 411, 413, 414, 415, 416, 417],
            orders.Targets.Select(target => target.FactionId));
        Assert.StartsWith(
            "a knightly order, one of FALL.EXE's ten at random: The Knights of the Dragon (368), The Order of the " +
            "Candle (408), faction 409, faction 410, ", orders.Text, StringComparison.Ordinal);
        Assert.Equal(DaggerfallQuestNameProvenance.ExecutableTable, orders.Provenance);

        Assert.Equal("P2 faction type 5 (type 5: no FACTION.TXT faction has this type)", references[2].Summary);
        Assert.Equal("facDAEDRA: one of 1 FACTION.TXT faction(s) at random: Clavicus Vile", references[3].Text);
    }

    /// <summary>
    ///     Kinds -7, -5, -4 and -3 name another NPC of the program and what the game takes from it; -4 with 10000 is no
    ///     index. Near misses: the value read as a faction id ("Clavicus Vile" for 1), 10000 reported as a missing NPC,
    ///     and a kind below -8 decoded at all.
    /// </summary>
    [Fact]
    public void KindsMinus7ToMinus3_NameTheOtherNpcTheirValueIndexes()
    {
        var program = Decode(npcs:
        [
            Npc(0, 0x0201, -1, 40, Hash("p0")), Npc(1, 0x0001, -7, 0, Hash("p1")), Npc(2, 0x0001, -5, 0, Hash("p2")),
            Npc(3, 0x0001, -4, 0, Hash("p3")), Npc(4, 0x0001, -3, 0, Hash("p4")), Npc(5, 0x0001, -4, 10000, Hash("p5")),
            Npc(6, 0x0001, -5, 9, Hash("p6")), Npc(7, 0x0001, -9, 1, Hash("p7"))
        ]);

        var references = DaggerfallQuestReferenceIndex.Empty.Resolve(program);

        // P0 is a faction person (unavailable without FACTION.TXT); P7's kind -9 is not read.
        Assert.Equal([0, 1, 2, 3, 4, 5, 6], references.Select(r => r.RecordIndex));
        Assert.All(references.Skip(1), r => Assert.Equal(DaggerfallQuestReferenceKind.Person, r.Kind));
        Assert.Equal("P1 person 0 = of the opposite sex to P0, then anyone outside a home (as kind -6)",
            references[1].Summary);
        Assert.Equal("P2 person 0 = a member of P0's faction", references[2].Summary);
        Assert.Equal(
            "a member of an enemy of P0's faction: one of its enemy: factions at random, The Merchants (510) when it " +
            "lists none (kind -5 when P0's faction has no record)", references[3].Text);
        Assert.StartsWith("a member of an ally of P0's faction: one of its ally: factions at random",
            references[4].Text, StringComparison.Ordinal);
        Assert.Equal(DaggerfallQuestReferenceStatus.Named, references[5].Status);
        Assert.StartsWith("a member of a faction whose record's reputation (+0x1D, which FACTION.TXT's rep: sets) is " +
                          "below 0", references[5].Text, StringComparison.Ordinal);
        Assert.Equal("P6 person 9 (no P9 in this program)", references[6].Summary);
        Assert.All(references.Skip(1), r => Assert.Empty(r.Targets));
    }

    /// <summary>
    ///     A foe and an item take as their display name what the game prints for them (READ section 9: F0="Daedroth",
    ///     I2="Ruby"), after the symbol table and the QRC's macros; a letter, a book, an artifact, a random pick, a
    ///     people group and a faction type do not (an artifact, enchanted, prints through sub_4A56A, which is not read:
    ///     its value is named, its record keeps its label). Near misses: the macro losing to the table name (F1 is
    ///     "boss" to its text), and every Named item taking its name.
    /// </summary>
    [Fact]
    public void Names_AFoeOrAnItemTakesTheNameTheGamePrints_AValueNeverNamesItsPerson()
    {
        var qrc = DaggerfallTextFixture.TextRsc((1000, DaggerfallTextFixture.Bytes("Slay _boss_.")));
        var quest = DaggerfallQuestFile.Create("test0030", qrc, Build(
            new Dictionary<DaggerfallQbnSection, IReadOnlyList<byte[]>>
            {
                [DaggerfallQbnSection.Item] =
                [
                    Item(0, 0, 27, 3, Hash("gem")), Item(1, 0, 9, 5, Hash("letter")), Item(2, 0, 7, 0, Hash("book")),
                    Item(3, 0, 5, 0, Hash("relic")), Item(4, 0, 3, -1, Hash("weapon"))
                ],
                [DaggerfallQbnSection.Npc] =
                    [Npc(0, 0x0001, 15, 0, Hash("barkeep")), Npc(1, 0x0001, -2, 9, Hash("priest"))],
                [DaggerfallQbnSection.Foe] = [Foe(0, 27, 1, Hash("daedroth")), Foe(1, 131, 1, Hash("boss"))],
                [DaggerfallQbnSection.State] = [State(0, false, 0, Hash("s0"))],
                [DaggerfallQbnSection.Action] = [ActionRecord(51, 1, 1000, Reference(9, 0))]
            }));
        var index = DaggerfallQuestReferenceIndex.Create(
            magic: DaggerfallMagicDef.Parse(MagicDef(("The Masque of Clavicus", 1))));

        var references = index.Resolve(quest.Program!);
        var names = DaggerfallQbnNames.Resolve(quest, references);

        Assert.Equal("F0=\"Daedroth\"", names.Of(DaggerfallQbnSection.Foe, 0).Display);
        Assert.Equal("F1:boss", names.Of(DaggerfallQbnSection.Foe, 1).Display);
        Assert.Equal("I0=\"Ruby\"", names.Of(DaggerfallQbnSection.Item, 0).Display);
        // The artifact's value is named (the MAGIC.DEF record it selects), but not its record: I3, not
        // I3="The Masque of Clavicus".
        Assert.Equal("I3 item group 5, subgroup 0 = The Masque of Clavicus",
            At(references, DaggerfallQbnSection.Item, 3).Summary);
        Assert.Equal(("I1", "I2", "I3", "I4"), (names.Of(DaggerfallQbnSection.Item, 1).Display,
            names.Of(DaggerfallQbnSection.Item, 2).Display, names.Of(DaggerfallQbnSection.Item, 3).Display,
            names.Of(DaggerfallQbnSection.Item, 4).Display));
        Assert.Equal(("P0", "P1"),
            (names.Of(DaggerfallQbnSection.Npc, 0).Display, names.Of(DaggerfallQbnSection.Npc, 1).Display));
        Assert.Equal(
            (0, 1, 2, 7),
            (names.Count(DaggerfallQbnNameSource.SymbolTable), names.Count(DaggerfallQbnNameSource.QrcMacro),
                names.Count(DaggerfallQbnNameSource.GameData), names.Count(DaggerfallQbnNameSource.Synthetic)));

        // Without the index nothing is named from game data.
        Assert.Equal("F0", DaggerfallQbnNames.Resolve(quest).Of(DaggerfallQbnSection.Foe, 0).Display);
    }
}
