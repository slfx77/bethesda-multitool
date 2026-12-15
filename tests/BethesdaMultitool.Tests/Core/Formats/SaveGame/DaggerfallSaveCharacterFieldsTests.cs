using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.SaveGame;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Core.Formats.Daggerfall;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.SaveGame;

/// <summary>
///     The player's statistics, belongings, spells and conditions in a Daggerfall save's field list, over a
///     hand-built slot. The real saves are <see cref="DaggerfallSaveCharacterFieldsRetailTests" />.
/// </summary>
public sealed class DaggerfallSaveCharacterFieldsTests
{
    private const byte Item = 0x02;
    private const byte Character = 0x03;
    private const byte Spell = 0x09;
    private const byte Guild = 0x0A;
    private const byte Condition = 0x0B;
    private const byte Quest = 0x0E;
    private const byte QuestHolder = 0x10;
    private const byte Holder = 0x16;
    private const byte Treasure = 0x21;
    private const byte Container = 0x34;

    private const uint Player = 0x12714;

    /// <summary>The two ids the fixture's character has on: slots 17 and 24.</summary>
    private const uint Straps = 0x006429DD;

    private const uint Pants = 0x0064273D;

    [Fact]
    public void Player_HasItsStatisticsSkillsAndReputations()
    {
        var details = Read(Slot());

        Assert.Equal(["Male"], Values(details, "Character", "Sex"));
        Assert.Equal(["High"], Values(details, "Character", "Reflexes"));
        Assert.Equal(["117 / 121"], Values(details, "Character", "Fatigue"));
        Assert.Equal(["27 / 27"], Values(details, "Character", "Spell points"));
        Assert.Equal(["Northmoor (rank 2)"], Values(details, "Character", "Guilds"));
        Assert.Equal(["Strength=65 (base 60)", "Intelligence=55", "Willpower=55", "Agility=65", "Endurance=56",
            "Personality=50", "Speed=60", "Luck=50"], Rows(details, "Attributes"));

        // The fixture's class block names these twelve; the other 23 skills are miscellaneous.
        Assert.Equal(["Hand-to-Hand=33%", "Critical Strike=31%", "Dodging=30%"], Rows(details, "Primary skills"));
        Assert.Equal(["Swimming", "Medical", "Blunt Weapon"], Names(details, "Major skills"));
        Assert.Equal(["Axe", "Long Blade", "Archery", "Short Blade", "Jumping", "Climbing"],
            Names(details, "Minor skills"));
        Assert.Equal(23, Names(details, "Miscellaneous skills").Length);
        Assert.Equal(["Commoners=10", "Merchants=0", "Scholars=0", "Nobility=0", "Underworld=0"],
            Rows(details, "Reputation"));
    }

    [Fact]
    public void Belongings_AreThePlayersOwnByContainer()
    {
        var details = Read(Slot());

        Assert.Equal(["Upper body clothing=Challenger straps", "Lower body clothing=Casual pants"],
            Rows(details, "Equipment"));
        Assert.Equal(
        [
            "Daedric War axe=Used, 7.50 kg", "Arrow=quantity 12, 3 kg", "Chain Left pauldron=New, 2 kg",
            "Mithril Cuirass=Broken, 5.25 kg", "Helm=New, 1 kg"
        ], Rows(details, "Inventory: weapons and armor"));
        Assert.Equal(["Spellbook=New, 50 gold, 0.75 kg"], Rows(details, "Inventory: magic items"));
        Assert.Equal(
        [
            "Casual pants=New, 5 gold, 0.50 kg, equipped", "Challenger straps=New, 4 gold, 0.50 kg, equipped"
        ], Rows(details, "Inventory: clothing and miscellaneous"));
        Assert.DoesNotContain(details.Fields, field => field.Name == "Crown" ||
            field.Value.Contains("Crown", StringComparison.Ordinal));
    }

    [Fact]
    public void Spells_AreTheSpellbooksAndNotACorpses()
    {
        var details = Read(Slot());

        Assert.Equal(["Shock=Damage (Health); Shock based; By touch"], Rows(details, "Spells"));
        Assert.DoesNotContain(details.Fields, field => field.Name == "Decoy");
    }

    [Fact]
    public void Status_NamesEffectsDiseasesAndPoisons()
    {
        var details = Read(Slot(flags: 0x80000001));

        Assert.Equal(
        [
            "Magic effects=Paralyze, Elemental Resistance (Magicka)",
            "Diseases=Plague, Blood Rot (7 days left), Wizard Fever (5 days left)", "Poisons=Arsenic"
        ], Rows(details, "Status effects"));
        Assert.Equal(["1=_BRISIEN"], Rows(details, "Quests"));
    }

    [Fact]
    public void EmptyPlayer_SaysNoneAndListsNoContainer()
    {
        var details = Read([Record(Character, Player, 0, new byte[DaggerfallSaveCharacter.DataLength])], vars: null);

        Assert.Equal(["Equipped items=none"], Rows(details, "Equipment"));
        Assert.Equal(["Known spells=none"], Rows(details, "Spells"));
        Assert.Equal(["Magic effects=none", "Diseases=none", "Poisons=none"], Rows(details, "Status effects"));
        Assert.Equal(["none"], Values(details, "Character", "Guilds"));
        Assert.DoesNotContain(details.Fields, field => field.Section.StartsWith("Inventory", StringComparison.Ordinal));
        Assert.DoesNotContain(details.Fields, field => field.Section == "Quests");
    }

    [Fact]
    public void MissingItemOfAnEquippedSlot_ShowsItsIdAndTheGuildItsNumber()
    {
        // Without its containers the character still has two ids on; without SAVEVARS.DAT no faction has a name.
        var details = Read(
        [
            Record(Character, Player, 0, DaggerfallSaveRecordDataTests.CharacterBody()),
            Record(Guild, 0x300, Player, GuildBody(4, 41))
        ], vars: null);

        Assert.Equal(
        [
            "Upper body clothing=item 0x006429DD, not among the character's",
            "Lower body clothing=item 0x0064273D, not among the character's"
        ], Rows(details, "Equipment"));
        Assert.Equal(["faction 41 (rank 4)"], Values(details, "Character", "Guilds"));
    }

    [Fact]
    public void Region_IsNamedBesideItsIndex()
    {
        var details = Read(Slot());

        Assert.Equal(["Daggerfall"], Values(details, "Location", "Region"));
        Assert.Equal(["17"], Values(details, "Location", "Region index"));
    }

    [Fact]
    public void EveryLabel_HasItsEnglishResource()
    {
        // DisplayLabel falls back to the label itself, so a missing resource would pass a row check unseen. Every
        // equipment slot and container the builder names is filled here.
        var body = DaggerfallSaveRecordDataTests.CharacterBody();
        for (var slot = 0; slot < 27; slot++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(0x16F + slot * 4), slot is 22 or 25 ? 0 : Pants);
        }

        var records = new List<byte[]> { Record(Character, Player, 0, body) };
        for (ushort kind = 0; kind < 9; kind++)
        {
            records.Add(Record(Container, 0x400u + kind, Player, [0], kind));
            records.Add(Record(Item, kind == 0 ? Pants : 0x500u + kind, 0x400u + kind, ItemBody("Thing", 6, 1)));
        }

        var details = Read([.. records], DaggerfallSaveVarsTests.Vars());
        var empty = Read([Record(Character, Player, 0, new byte[DaggerfallSaveCharacter.DataLength])], vars: null);
        var labels = details.Fields.Concat(empty.Fields)
            .SelectMany(field => field.IsSourceName ? [field.Section] : new[] { field.Section, field.Name })
            .Distinct(StringComparer.Ordinal).ToArray();
        Assert.Contains("Gem 2", labels);
        Assert.Contains("Items left for repair", labels);
        Assert.Contains("Harpy", labels);
        Assert.Contains("Known spells", labels);

        var catalog = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));
        Assert.All(labels, label =>
        {
            var key = "ClassicSave_Field_" + string.Concat(label.Where(char.IsAsciiLetterOrDigit));
            Assert.Equal(label, catalog.GetString(key));
        });
    }

    [Theory]
    [InlineData(0, "Broken")]
    [InlineData(1, "Broken")]
    [InlineData(2, "Useless")]
    [InlineData(5, "Useless")]
    [InlineData(15, "Battered")]
    [InlineData(16, "Worn")]
    [InlineData(40, "Worn")]
    [InlineData(60, "Used")]
    [InlineData(75, "Slightly Used")]
    [InlineData(76, "Almost New")]
    [InlineData(91, "Almost New")]
    [InlineData(92, "New")]
    [InlineData(100, "New")]
    [InlineData(250, "New")]
    public void Condition_IsTheGamesWordForThePercentage(int current, string expected)
    {
        var body = ItemBody("Thing", 6, 1, condition: (ushort)current, most: 100);

        Assert.Equal(expected, DaggerfallItemText.Condition(DaggerfallSaveItem.Parse(body)));
    }

    [Fact]
    public void Condition_WithoutAMaximumIsBroken()
    {
        var body = ItemBody("Thing", 6, 1, condition: 5, most: 0);

        Assert.Equal("Broken", DaggerfallItemText.Condition(DaggerfallSaveItem.Parse(body)));
    }

    [Theory]
    [InlineData(3, 15, 0x000, 0, "Iron")]
    [InlineData(3, 15, 0x009, 0, "Daedric")]
    [InlineData(3, 15, 0x00A, 0, null)]
    [InlineData(3, 15, 0x000, 0x800, null)]
    [InlineData(3, 18, 0x000, 0, null)]
    [InlineData(2, 3, 0x000, 0, "Leather")]
    [InlineData(2, 3, 0x100, 0, "Chain")]
    [InlineData(2, 3, 0x200, 0, "Iron")]
    [InlineData(2, 3, 0x201, 0, "Steel")]
    [InlineData(2, 3, 0x300, 0, "Cloth")]
    [InlineData(2, 5, 0x201, 0, null)]
    [InlineData(2, 8, 0x201, 0, null)]
    [InlineData(6, 1, 0x001, 0, null)]
    public void Material_FollowsTheGamesRule(int group, int index, int material, int flags, string? expected)
    {
        var body = ItemBody("Thing", (ushort)group, (ushort)index, material: (ushort)material);
        BinaryPrimitives.WriteUInt16LittleEndian(body.AsSpan(42), (ushort)flags);

        Assert.Equal(expected, DaggerfallItemText.Material(DaggerfallSaveItem.Parse(body)));
    }

    [Theory]
    [InlineData(7, 0, "9 gold, 0.25 kg")]
    [InlineData(27, 2, "9 gold, 0.25 kg")]
    [InlineData(27, 1, "New, 9 gold, 0.25 kg")]
    [InlineData(15, 5, "New, 9 gold, 0.25 kg")]
    [InlineData(2, 0, "New, 0.25 kg")]
    public void Details_AreTheOnesTheGamesTextStates(int group, int index, string expected)
    {
        var body = ItemBody("Thing", (ushort)group, (ushort)index, value: 9, weight: 1);

        Assert.Equal(expected, DaggerfallItemText.Details(DaggerfallSaveItem.Parse(body)));
    }

    [Fact]
    public void StatusBits_AreInTheOrderTheGameSetsThem()
    {
        string[] expected =
        [
            "Paralyze", "Elemental Resistance (Fire)", "Invisibility", "Levitate", "Light", "Lock", "Open",
            "Regenerate", "Silence", "Spell Absorption", "Spell Reflection", "Spell Resistance", "Chameleon",
            "Shadow", "Slowfall", "Free Action", "Jumping", "Climbing", "Lycanthropy", "Water Breathing",
            "Water Walking", "effect 32", "Shield", "Detect", "effect 42", "Comprehend Languages", "effect 45",
            "effect 46", "Elemental Resistance (Frost)", "Elemental Resistance (Poison)",
            "Elemental Resistance (Shock)", "Elemental Resistance (Magicka)"
        ];
        for (var bit = 0; bit < 32; bit++)
        {
            var flags = new byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(flags, 1u << bit);
            Assert.Equal([expected[bit]], DaggerfallSpellText.ActiveEffects(flags));
        }

        Assert.Empty(DaggerfallSpellText.ActiveEffects(new byte[4]));
    }

    [Theory]
    [InlineData(3, 2, "Cure (Paralyzation)")]
    [InlineData(10, 9, "Heal (Fatigue)")]
    [InlineData(39, 1, "Detect (Enemy)")]
    [InlineData(14, -1, "Levitate")]
    [InlineData(14, 3, "Levitate")]
    [InlineData(32, -1, "effect 32")]
    [InlineData(50, -1, "effect 50")]
    public void Effects_TakeTheGamesNames(int type, int subType, string expected)
    {
        Assert.Equal(expected, DaggerfallSpellText.EffectName(type, subType));
    }

    [Theory]
    [InlineData(0, 10, 0xFFFF, "Witches' Pox")]
    [InlineData(15, 10, 0xFFFF, "Chrondiasis")]
    [InlineData(15, 4, 18, "Wizard Fever (18 days left)")]
    [InlineData(7, 10, 0xFF, "Caliron's Curse")]
    [InlineData(99, 10, 3, "condition 99 (3 days left)")]
    [InlineData(128, 0, 3, "Nux Vomica")]
    [InlineData(139, 0, 3, "Aegrotat")]
    [InlineData(140, 0, 3, "condition 140")]
    public void Conditions_TakeTheGamesNames(int id, int most, int days, string expected)
    {
        var body = ConditionBody((byte)id, (ushort)most, (ushort)days);

        Assert.Equal(expected, DaggerfallSaveCondition.Parse(body).Describe());
    }

    [Fact]
    public void ShortBodies_AreRefused()
    {
        Assert.Throws<InvalidDataException>(() =>
            DaggerfallSaveCondition.Parse(new byte[DaggerfallSaveCondition.DataLength - 1]));
        Assert.Throws<InvalidDataException>(() =>
            DaggerfallSaveGuild.Parse(new byte[DaggerfallSaveGuild.DataLength - 1]));
    }

    private static byte[][] Slot(uint flags = 0)
    {
        var body = DaggerfallSaveRecordDataTests.CharacterBody();
        BinaryPrimitives.WriteInt16LittleEndian(body.AsSpan(48), 60);
        BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(0x89), flags);
        var quest = new byte[40];
        quest[0] = 1;
        Encoding.ASCII.GetBytes("_BRISIEN").CopyTo(quest, 6);
        var spell = DaggerfallSaveRecordDataTests.SpellBody();
        new byte[] { 4, 0, 0xFF, 0xFF, 0xFF, 0xFF, 3, 1 }.CopyTo(spell, 0);
        Name(spell.AsSpan(47, DaggerfallSaveSpell.NameLength), "Shock");
        var decoy = (byte[])spell.Clone();
        Name(decoy.AsSpan(47, DaggerfallSaveSpell.NameLength), "Decoy");
        return
        [
            Record(Character, Player, 0, body),
            // Out of order on purpose: the list goes by kind.
            Record(Container, 0x103, Player, [0], 2), Record(Container, 0x101, Player, [0], 0),
            Record(Container, 0x102, Player, [0], 1), Record(Container, 0x104, Player, [0], 5),
            Record(Item, 0x201, 0x101, ItemBody("War axe", 3, 15, 60, 480, 800, 30, 9)),
            Record(Item, 0x202, 0x101, ItemBody("Arrow", 3, 18, 2, 0, 1, 1, count: 12)),
            Record(Item, 0x203, 0x101, ItemBody("Left pauldron", 2, 3, 120, 2048, 2048, 8, 0x100)),
            Record(Item, 0x204, 0x101, ItemBody("Cuirass", 2, 0, 900, 0, 4096, 21, 0x205)),
            Record(Item, 0x205, 0x101, ItemBody("Helm", 2, 5, 80, 2560, 2560, 4)),
            Record(Item, 0x206, 0x102, ItemBody("Spellbook", 27, 0, 50, 75, 75, 3)),
            Record(Spell, 0x207, 0x206, spell),
            Record(Item, Pants, 0x103, ItemBody("Casual pants", 6, 10, 5, 150, 150, 2)),
            Record(Item, Straps, 0x103, ItemBody("Challenger straps", 6, 36, 4, 200, 200, 2)),
            Record(Guild, 0x300, Player, GuildBody(2, 208)),
            Record(Condition, 0x301, Player, ConditionBody(1, 30, ushort.MaxValue)),
            Record(Condition, 0x302, Player, ConditionBody(12, 10, 7)),
            Record(Condition, 0x303, Player, ConditionBody(15, 4, 5)),
            Record(Condition, 0x304, Player, ConditionBody(129, 0, 9)),
            Record(QuestHolder, 0x305, Player, [0]), Record(Quest, 0x306, 0x305, quest),
            // A corpse's spells and a treasure pile's items are not the player's.
            Record(Holder, 0x400, 0, [0]), Record(Spell, 0x401, 0x400, decoy),
            Record(Treasure, 0x402, 0, [0]), Record(Item, 0x403, 0x402, ItemBody("Crown", 25, 1, 900, 1, 1, 4))
        ];
    }

    private static ClassicSaveDetails Read(byte[][] records) => Read(records, DaggerfallSaveVarsTests.Vars());

    private static ClassicSaveDetails Read(byte[][] records, byte[]? vars)
    {
        var slot = Directory.CreateTempSubdirectory("daggerfall-save-");
        try
        {
            File.WriteAllBytes(Path.Combine(slot.FullName, "SAVETREE.DAT"),
                DaggerfallSaveTreeTests.File([.. records], []));
            if (vars is not null)
            {
                File.WriteAllBytes(Path.Combine(slot.FullName, "SAVEVARS.DAT"), vars);
            }

            var details = ClassicSaveDetails.TryRead(slot.FullName);
            Assert.NotNull(details);
            Assert.Equal(BethesdaGame.Daggerfall, details.Game);
            return details;
        }
        finally
        {
            slot.Delete(recursive: true);
        }
    }

    private static string[] Rows(ClassicSaveDetails details, string section) =>
        [.. details.Fields.Where(field => field.Section == section).Select(field => $"{field.Name}={field.Value}")];

    private static string[] Names(ClassicSaveDetails details, string section) =>
        [.. details.Fields.Where(field => field.Section == section).Select(field => field.Name)];

    private static string[] Values(ClassicSaveDetails details, string section, string name) =>
        [.. details.Fields.Where(field => field.Section == section && field.Name == name).Select(field => field.Value)];

    private static byte[] Record(byte type, uint id, uint parent, byte[] body, ushort kind = 0) =>
        [.. DaggerfallSaveTreeTests.Root(type, id, parent, spriteIndex: kind), .. body];

    private static byte[] ItemBody(string name, ushort group, ushort index, uint value = 1, ushort condition = 100,
        ushort most = 100, uint weight = 4, ushort material = 0, byte count = 0)
    {
        var body = new byte[DaggerfallSaveItem.DataLength];
        Name(body.AsSpan(0, DaggerfallSaveItem.NameLength), name);
        BinaryPrimitives.WriteUInt16LittleEndian(body.AsSpan(32), group);
        BinaryPrimitives.WriteUInt16LittleEndian(body.AsSpan(34), index);
        BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(36), value);
        BinaryPrimitives.WriteUInt16LittleEndian(body.AsSpan(44), condition);
        BinaryPrimitives.WriteUInt16LittleEndian(body.AsSpan(46), most);
        body[49] = count;
        BinaryPrimitives.WriteUInt16LittleEndian(body.AsSpan(54), material);
        BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(57), weight);
        body.AsSpan(67).Fill(0xFF);
        return body;
    }

    private static byte[] ConditionBody(byte id, ushort most, ushort days)
    {
        var body = new byte[DaggerfallSaveCondition.DataLength];
        body[0] = id;
        BinaryPrimitives.WriteUInt16LittleEndian(body.AsSpan(25), most);
        BinaryPrimitives.WriteUInt16LittleEndian(body.AsSpan(27), days);
        return body;
    }

    private static byte[] GuildBody(byte rank, ushort faction)
    {
        var body = new byte[DaggerfallSaveGuild.DataLength];
        body[0] = rank;
        BinaryPrimitives.WriteUInt16LittleEndian(body.AsSpan(3), faction);
        return body;
    }

    private static void Name(Span<byte> field, string text)
    {
        field.Clear();
        Encoding.ASCII.GetBytes(text).CopyTo(field);
    }
}
