using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Travels.OblivionPspFixtures;

namespace BethesdaMultitool.Tests.Core.Worlds.OblivionPsp;

/// <summary>
///     The placed-spawner and template reader on synthetic packs written by <c>OblivionPspFixtures</c>. The index
///     tables of the fixtures are typed here from the layout study (<c>TestOutput/mobile-20261111/PSP-ACTORS/design/DESIGN.md</c>
///     sections 2.4 to 2.6), never read from <see cref="OblivionPspSpawnerLayouts" />: SPAWN_G23 conversation 1, start 2,
///     fixed messages 3 to 10, behavior 13, anchors 3 and 22; SPAWN_G36 conversation 15, start 16, listeners 17 to 24,
///     fixed messages 1 to 8, behavior 25, effect 30, anchors 1, 13 and 35; SPAWN_G40 despawn 1, conversation 7, start 8,
///     listeners 9 to 16, effect 21, behavior 22, anchors 5 and 33; <c>CBaseSpawner</c> trigger 2, other 11, death 12;
///     <c>CLootableSpawner</c> tag 0, shown-name key 1, pairs from 13; <c>CEnemyBehaviourLoot</c> key 1, pairs from 12.
/// </summary>
public sealed class OblivionPspActorSetTests : IDisposable
{
    private const string Lootable = "CLootableSpawner";
    private const string GenericSection = "CGenericSpawner";
    private const string BaseSection = "CBaseSpawner";
    private const string LootSection = "CEnemyBehaviourLoot";
    private const string DisableMovement = "MSG_DISABLE_MOVEMENT";
    private const string RatMember = "CEnemyBehaviourLoot.Rat";

    private static readonly Guid ZoneGuid = new("a1a1a1a1-0000-0000-0000-000000000001");
    private static readonly Guid TemplateGuid = new("a1a1a1a1-0000-0000-0000-000000000002");
    private static readonly Guid RwsGuid = new("a1a1a1a1-0000-0000-0000-000000000011");
    private static readonly Guid DictionaryGuid = new("a1a1a1a1-0000-0000-0000-000000000012");
    private static readonly Guid ClumpAGuid = new("a1a1a1a1-0000-0000-0000-000000000013");
    private static readonly Guid ClumpBGuid = new("a1a1a1a1-0000-0000-0000-000000000014");

    private static readonly byte[] Payload = [1, 2, 3, 4];
    private static readonly byte[] ZeroWord = [0, 0, 0, 0];
    private static readonly byte[] ThreeLetters = [0x41, 0x42, 0x43, 0];
    private static readonly byte[] SixBytes = [1, 2, 3, 4, 5, 6];
    private static readonly byte[] FortyBytes = [.. Enumerable.Range(1, 40).Select(static value => (byte)value)];
    private static readonly uint[] HoleIndices = [.. Enumerable.Range(0, 35).Select(static value => (uint)value), 40];

    private static readonly string[] FixedA =
        [DisableMovement, "Fix2", "Fix3", "Fix4", "Fix5", "Fix6", "Fix7", "Fix8"];

    private static readonly string[] FixedB =
    [
        DisableMovement, "Fix4", string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty
    ];

    private static readonly byte[][] NoResources = [];
    private static readonly Guid[] NoAttachments = [];

    private static readonly OblivionPspActorListener[] ListenA = [new(17, "Listen_A 6", "Listen_A", "6")];

    private static readonly OblivionPspActorListener[] ListenC =
    [
        new(9, "Listen_C 2", "Listen_C", "2"),
        new(16, "Listen_D", "Listen_D", null)
    ];

    private static readonly OblivionPspActorListener[] SplitListeners =
    [
        new(17, "A 6", "A", "6"),
        new(18, "A  6", "A", " 6"),
        new(19, "A", "A", null),
        new(21, "B 1", "B", "1"),
        new(24, "Z 9", "Z", "9")
    ];

    private static readonly OblivionPspActorPair[] GoldPair = [new(13, "GOLDCOIN", 250)];

    private static readonly OblivionPspActorPair[] SpawnerPairs = [new(13, "GOLDCOIN", 250), new(139, "LAST", 7)];

    private static readonly OblivionPspActorPair[] TemplatePairs = [new(12, "SWORD", 3), new(138, "TLAST", 9)];

    private static readonly OblivionPspActorPair[] WordPairs = [new(13, "A1", 1), new(15, "A2", 300), new(17, "A3", 65)];

    private static readonly (string, int)[] RatTypes =
        [("rwID_RWS", 1), ("rwID_TEXDICTIONARY", 1), ("rwID_CLUMP", 2)];

    private static readonly string[] PlayerClasses = ["SlideySelector", "CPlayerBehaviour", "CHud"];

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"bmt-psp-actors-{Guid.NewGuid():N}");

    public OblivionPspActorSetTests()
    {
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, true);
        }
        catch (IOException)
        {
            // Temp cleanup only.
        }
    }

    /// <summary>
    ///     SPAWN_G36: every named value at its index of the study's table, the template member resolved, the matrix kept
    ///     out of the commands, the 5.0 anchor shown as a float and the 0x80 anchor as a word. Catches an index or a section
    ///     shifted by one (the template would read MSG_DISABLE_MOVEMENT, the conversation the start message).
    /// </summary>
    [Fact]
    public void G36_ReadsEveryNamedCommand()
    {
        var spawner = new Spawner
        {
            Guid = SpawnerGuid(1),
            Name = "1"
        };
        spawner.GenericValues[0] = Padded(RatMember);
        spawner.GenericValues[15] = Padded("Conv_A");
        spawner.GenericValues[16] = Padded("Start_A");
        spawner.GenericValues[17] = Padded("Listen_A 6");
        spawner.GenericValues[25] = Padded("Beh_A");
        spawner.GenericValues[30] = Padded("Eff_A");
        for (uint index = 2; index <= 8; index++)
        {
            spawner.GenericValues[index] = Padded("Fix" + index.ToString(CultureInfo.InvariantCulture));
        }

        spawner.BaseValues[2] = Padded("Trig_A");
        spawner.BaseValues[11] = Padded("Other_A");
        spawner.BaseValues[12] = Padded("Dead_A");
        spawner.LootValues[0] = Padded("Tag_A");
        spawner.LootValues[1] = Padded("char_name_a");
        spawner.LootValues[13] = Padded("GOLDCOIN");
        spawner.LootValues[14] = U32(250);

        var set = Read(("Hub_1", Zone(Of(spawner))), (RatMember, LootTemplate(new())));

        var actor = Assert.Single(set.Actors);
        Assert.Equal(("Hub_1", 0, 1), (actor.ZoneMember, actor.ZoneMemberIndex, actor.EntityOrdinal));
        Assert.Equal(SpawnerGuid(1), actor.EntityGuid);
        Assert.Equal(Lootable, actor.EntityClass);
        Assert.Equal("1", actor.Name);
        Assert.True(actor.Matrix.HasValue);
        Assert.Equal(new Vector3(1, 2, 3), actor.Matrix.Value.Position);
        Assert.Equal("SPAWN_G36", actor.Layout?.Family);
        Assert.Equal(RatMember, actor.TemplateText);
        Assert.Equal(RatMember, actor.TemplateMember);
        Assert.Equal("Conv_A", actor.ConversationName);
        Assert.Equal("Start_A", actor.StartMessage);
        Assert.Equal(ListenA, actor.Listeners);
        Assert.Equal(FixedA, actor.FixedMessages);
        Assert.Null(actor.DespawnMessage);
        Assert.Equal("Beh_A", actor.BehaviourName);
        Assert.Equal("Eff_A", actor.EffectName);
        Assert.Equal("Trig_A", actor.TriggerMessage);
        Assert.Equal("Other_A", actor.OtherMessage);
        Assert.Equal("Dead_A", actor.DeathMessage);
        Assert.Equal("Tag_A", actor.LootTag);
        Assert.Equal("char_name_a", actor.ShownNameKeyText);
        Assert.Equal(GoldPair, actor.Pairs);
        Assert.Empty(actor.Notes);

        // 141 + 36 + 13 + 2 + 4 stored commands, less the matrix.
        Assert.Equal(195, actor.Commands.Count);
        Assert.DoesNotContain(actor.Commands, static command => command.Section == "CSystemCommands" && command.Index == 1);
        Assert.Equal("float 5", Command(actor, GenericSection, 13).Render());
        var anchor = Command(actor, GenericSection, 35);
        Assert.Equal((OblivionPspCommandKind.Word, (uint?)0x80), (anchor.Kind, anchor.Word));
        Assert.Equal("word 128 (0x00000080)", anchor.Render());
        Assert.Equal(1, set.SpawnersNaming(RatMember));
        Assert.Equal(LootSection, Assert.Single(set.Templates).Family);
    }

    /// <summary>
    ///     SPAWN_G23 and SPAWN_G40 read their own indices: a decoy at index 15 (the SPAWN_G36 conversation index) is never
    ///     the conversation; SPAWN_G23 has no listener slots and its fixed messages are 3 to 10; SPAWN_G40 has listener
    ///     slots 9 to 16 (the last one read too), a despawn message at 1 and no fixed messages. Catches one table for all.
    /// </summary>
    [Fact]
    public void G23_And_G40_UseTheirOwnIndices()
    {
        var g23 = new Spawner
        {
            Guid = SpawnerGuid(1),
            GenericCount = 23
        };
        g23.GenericValues[0] = Padded(RatMember);
        g23.GenericValues[1] = Padded("Conv_B");
        g23.GenericValues[2] = Padded("Start_B");
        g23.GenericValues[4] = Padded("Fix4");
        g23.GenericValues[13] = Padded("Beh_B");
        g23.GenericValues[15] = Padded("Decoy");
        var g40 = new Spawner
        {
            Guid = SpawnerGuid(2),
            GenericCount = 40
        };
        g40.GenericValues[0] = Padded(RatMember);
        g40.GenericValues[1] = Padded("Despawn_C");
        g40.GenericValues[7] = Padded("Conv_C");
        g40.GenericValues[8] = Padded("Start_C");
        g40.GenericValues[9] = Padded("Listen_C 2");
        g40.GenericValues[16] = Padded("Listen_D");
        g40.GenericValues[21] = Padded("Eff_C");
        g40.GenericValues[22] = Padded("Beh_C");

        var set = Read(("Hub_1", Zone(Of(g23), Of(g40))), (RatMember, LootTemplate(new())));

        Assert.Equal(2, set.Actors.Count);
        var first = set.Actors[0];
        Assert.Equal("SPAWN_G23", first.Layout?.Family);
        Assert.Equal(("Conv_B", "Start_B", "Beh_B"), (first.ConversationName, first.StartMessage, first.BehaviourName));
        Assert.Empty(first.Listeners);
        Assert.Equal(FixedB, first.FixedMessages);
        Assert.Null(first.EffectName);
        Assert.Null(first.DespawnMessage);
        var second = set.Actors[1];
        Assert.Equal("SPAWN_G40", second.Layout?.Family);
        Assert.Equal(("Conv_C", "Start_C", "Beh_C", "Eff_C", "Despawn_C"),
            (second.ConversationName, second.StartMessage, second.BehaviourName, second.EffectName,
                second.DespawnMessage));
        Assert.Equal(ListenC, second.Listeners);
        Assert.Empty(second.FixedMessages);
        Assert.Equal(2, set.SpawnersNaming(RatMember));
    }

    /// <summary>
    ///     The 2006-6-9 form: class <c>CGenericSpawner</c>, one <c>CGenericSpawner</c> command, no <c>CLootableSpawner</c>
    ///     section, a template of the <c>CEnemyBehaviour.</c> prefix. Catches a reader that requires a
    ///     <c>CLootableSpawner</c> section or class.
    /// </summary>
    [Fact]
    public void G1_JuneSpawner_HasOnlyATemplate()
    {
        const string member = "CEnemyBehaviour.PrisonGuard";
        var spawner = new Spawner
        {
            Guid = SpawnerGuid(1),
            ClassName = GenericSection,
            GenericCount = 1,
            WithLootable = false
        };
        spawner.GenericValues[0] = Padded(member);

        var set = Read(("Hub_1", Zone(Of(spawner))), (member, Template("CEnemyBehaviour", NoResources)));

        var actor = Assert.Single(set.Actors);
        Assert.Equal(GenericSection, actor.EntityClass);
        Assert.Equal("SPAWN_G1", actor.Layout?.Family);
        Assert.Equal(member, actor.TemplateMember);
        Assert.Null(actor.ConversationName);
        Assert.Null(actor.StartMessage);
        Assert.Empty(actor.Listeners);
        Assert.Empty(actor.FixedMessages);
        Assert.Null(actor.LootTag);
        Assert.Null(actor.ShownNameKeyText);
        Assert.Empty(actor.Pairs);
        Assert.Empty(actor.Notes);
        var template = Assert.Single(set.Templates);
        Assert.Equal(("CEnemyBehaviour", "CEnemyBehaviour"), (template.Family, template.EntityClass));
    }

    /// <summary>
    ///     A conversation-like text at the start index (16) with index 15 empty: no conversation name, the start message
    ///     is that text. Catches a reader that searches for a name instead of taking the index.
    /// </summary>
    [Fact]
    public void Conversation_IsTakenByIndex()
    {
        var spawner = new Spawner { Guid = SpawnerGuid(1) };
        spawner.GenericValues[16] = Padded("Conv_A");

        var actor = Assert.Single(Read(("Hub_1", Zone(Of(spawner)))).Actors);

        Assert.Null(actor.ConversationName);
        Assert.Equal("Conv_A", actor.StartMessage);
    }

    /// <summary>
    ///     36 <c>CGenericSpawner</c> commands with the indices 0 to 34 and 40: no layout, the note names the indices, the
    ///     template is not read, every command is kept. Catches a family key on the count alone.
    /// </summary>
    [Fact]
    public void FamilyKey_HoleInIndexSet_IsNull()
    {
        var spawner = new Spawner
        {
            Guid = SpawnerGuid(1),
            GenericIndices = HoleIndices
        };
        spawner.GenericValues[0] = Padded(RatMember);

        var set = Read(("Hub_1", Zone(Of(spawner))), (RatMember, LootTemplate(new())));

        var actor = Assert.Single(set.Actors);
        Assert.Null(actor.Layout);
        Assert.Equal("CGenericSpawner holds indices 0-34, 40, not 0 to 35 each once", Assert.Single(actor.Notes));
        Assert.Null(actor.TemplateText);
        Assert.Null(actor.TemplateMember);
        Assert.Equal(36, actor.Commands.Count(static command => command.Section == GenericSection));
        Assert.Equal(0, set.SpawnersNaming(RatMember));
    }

    /// <summary>
    ///     36 commands with the exact index set and one anchor changed: the 0x80 anchor holding 0x81, or the first fixed
    ///     message holding another text. No layout, and the note names the anchor and both values. Catches a key of the
    ///     count and the index set without the anchors.
    /// </summary>
    [Fact]
    public void FamilyKey_FailedAnchor_IsNullAndNamesIt()
    {
        var word = new Spawner { Guid = SpawnerGuid(1) };
        word.GenericValues[35] = U32(0x81);
        var text = new Spawner { Guid = SpawnerGuid(2) };
        text.GenericValues[1] = Padded("MSG_ENABLE_MOVEMENT");

        var set = Read(("Hub_1", Zone(Of(word), Of(text))));

        Assert.Null(set.Actors[0].Layout);
        Assert.Equal("the anchor CGenericSpawner 35 of SPAWN_G36 holds word 0x81, not 0x80",
            Assert.Single(set.Actors[0].Notes));
        Assert.Null(set.Actors[1].Layout);
        Assert.Equal(
            "the anchor CGenericSpawner 1 of SPAWN_G36 holds the text \"MSG_ENABLE_MOVEMENT\", not \"MSG_DISABLE_MOVEMENT\"",
            Assert.Single(set.Actors[1].Notes));
    }

    /// <summary>37 commands, a count no layout has: no layout, the note, all 37 commands in <c>Commands</c>.</summary>
    [Fact]
    public void FamilyKey_UnknownCount_KeepsCommands()
    {
        var spawner = new Spawner
        {
            Guid = SpawnerGuid(1),
            GenericCount = 37
        };
        spawner.GenericValues[15] = Padded("Conv_A");

        var actor = Assert.Single(Read(("Hub_1", Zone(Of(spawner)))).Actors);

        Assert.Null(actor.Layout);
        Assert.Equal("CGenericSpawner holds 37 commands, a layout this reader does not know", Assert.Single(actor.Notes));
        Assert.Null(actor.ConversationName);
        Assert.Equal(37, actor.Commands.Count(static command => command.Section == GenericSection));
    }

    /// <summary>
    ///     Indices 0 to 17 in one <c>CGenericSpawner</c> section and 18 to 35 in a second: SPAWN_G36, with the behavior
    ///     name read from the second section. Catches a count of the first section only.
    /// </summary>
    [Fact]
    public void FamilyKey_CountsEveryCGenericSpawnerSection()
    {
        var spawner = new Spawner
        {
            Guid = SpawnerGuid(1),
            GenericSplit = 18
        };
        spawner.GenericValues[0] = Padded(RatMember);
        spawner.GenericValues[25] = Padded("Beh_Two");

        var set = Read(("Hub_1", Zone(Of(spawner))), (RatMember, LootTemplate(new())));

        var actor = Assert.Single(set.Actors);
        Assert.Equal("SPAWN_G36", actor.Layout?.Family);
        Assert.Equal("Beh_Two", actor.BehaviourName);
        Assert.Equal(RatMember, actor.TemplateMember);
    }

    /// <summary>
    ///     Pair words 1, 300 (<c>2C 01 00 00</c>) and 65 (<c>41 00 00 00</c>) at 14, 16 and 18 and the 0x80 anchor: each a
    ///     word, and the layout matched. Every one of them also parses as a padded string; catches a reader that lets
    ///     <c>TryRead</c> decide (it would give the texts "\x01", ",\x01" and "A").
    /// </summary>
    [Fact]
    public void Words_AtWordIndices_AreWords()
    {
        var spawner = new Spawner { Guid = SpawnerGuid(1) };
        spawner.LootValues[13] = Padded("A1");
        spawner.LootValues[14] = U32(1);
        spawner.LootValues[15] = Padded("A2");
        spawner.LootValues[16] = U32(300);
        spawner.LootValues[17] = Padded("A3");
        spawner.LootValues[18] = U32(65);

        var actor = Assert.Single(Read(("Hub_1", Zone(Of(spawner)))).Actors);

        Assert.Equal("SPAWN_G36", actor.Layout?.Family);
        Assert.Equal(WordPairs, actor.Pairs);
        var pairWord = Command(actor, Lootable, 16);
        Assert.Equal((OblivionPspCommandKind.Word, (uint?)300, (string?)null), (pairWord.Kind, pairWord.Word, pairWord.Text));
        var anchor = Command(actor, GenericSection, 35);
        Assert.Equal((OblivionPspCommandKind.Word, (uint?)0x80), (anchor.Kind, anchor.Word));
        Assert.Empty(actor.Notes);
    }

    /// <summary>
    ///     An unnamed four-byte command shows both forms when its bytes parse with zero pad (<c>CLootableSpawner</c> 10 =
    ///     65, <c>CGenericSpawner</c> 28 = 13, escaped as a stored text is), and one form when they do not
    ///     (<c>CLootableSpawner</c> 3 = 0xFFFFFFFF). Catches a single form for every four-byte command.
    /// </summary>
    [Fact]
    public void UnnamedFourByteCommand_ShowsBothForms()
    {
        var spawner = new Spawner { Guid = SpawnerGuid(1) };
        spawner.LootValues[10] = U32(65);
        spawner.LootValues[3] = U32(uint.MaxValue);
        spawner.GenericValues[28] = U32(13);

        var actor = Assert.Single(Read(("Hub_1", Zone(Of(spawner)))).Actors);

        var both = Command(actor, Lootable, 10);
        Assert.Equal(OblivionPspCommandKind.Ambiguous, both.Kind);
        Assert.Equal("word 65 (0x00000041) or text \"A\"", both.Render());
        Assert.Equal("word 13 (0x0000000D) or text \"\\r\"", Command(actor, GenericSection, 28).Render());
        var word = Command(actor, Lootable, 3);
        Assert.Equal(OblivionPspCommandKind.Word, word.Kind);
        Assert.Equal("word 4294967295 (0xFFFFFFFF)", word.Render());
    }

    /// <summary>
    ///     The conversation index holding <c>FF FF FF FF</c>: no conversation name, a note, the bytes kept, the layout
    ///     still matched. Catches a silent read and a reader that drops the command.
    /// </summary>
    [Fact]
    public void TextIndexHoldingBytes_IsNoted()
    {
        var spawner = new Spawner { Guid = SpawnerGuid(1) };
        spawner.GenericValues[15] = U32(uint.MaxValue);

        var actor = Assert.Single(Read(("Hub_1", Zone(Of(spawner)))).Actors);

        Assert.Equal("SPAWN_G36", actor.Layout?.Family);
        Assert.Null(actor.ConversationName);
        Assert.Equal("CGenericSpawner 15 is a text index of this layout but holds bytes that are not a padded string",
            Assert.Single(actor.Notes));
        var value = Command(actor, GenericSection, 15);
        Assert.Equal(OblivionPspCommandKind.Bytes, value.Kind);
        Assert.Equal("bytes 4: FF FF FF FF", value.Render());
    }

    /// <summary>
    ///     Four spawners: the member's name exactly, in other case (matched with a note), a name no member has (null and a
    ///     note), and an empty text (null without a note). Catches a case-sensitive only match, a silent case match, and
    ///     an empty text looked up.
    /// </summary>
    [Fact]
    public void TemplateText_ExactCase_OtherCase_Missing_Empty()
    {
        var exact = new Spawner { Guid = SpawnerGuid(1) };
        exact.GenericValues[0] = Padded(RatMember);
        var other = new Spawner { Guid = SpawnerGuid(2) };
        other.GenericValues[0] = Padded("cenemybehaviourloot.rat");
        var missing = new Spawner { Guid = SpawnerGuid(3) };
        missing.GenericValues[0] = Padded("CEnemyBehaviourLoot.Ghost");
        var empty = new Spawner { Guid = SpawnerGuid(4) };

        var set = Read(("Hub_1", Zone(Of(exact), Of(other), Of(missing), Of(empty))),
            (RatMember, LootTemplate(new())));

        Assert.Equal(4, set.Actors.Count);
        Assert.Equal(RatMember, set.Actors[0].TemplateMember);
        Assert.Empty(set.Actors[0].Notes);
        Assert.Equal(RatMember, set.Actors[1].TemplateMember);
        Assert.Equal("CGenericSpawner 0 \"cenemybehaviourloot.rat\" matched the member CEnemyBehaviourLoot.Rat ignoring case",
            Assert.Single(set.Actors[1].Notes));
        Assert.Null(set.Actors[2].TemplateMember);
        Assert.Equal("no member of this pack is named \"CEnemyBehaviourLoot.Ghost\"", Assert.Single(set.Actors[2].Notes));
        Assert.Equal(string.Empty, set.Actors[3].TemplateText);
        Assert.Null(set.Actors[3].TemplateMember);
        Assert.Empty(set.Actors[3].Notes);
        Assert.Equal(2, set.SpawnersNaming(RatMember));
    }

    /// <summary>
    ///     Spawner pairs from <c>CLootableSpawner</c> 13 to the last at 139 and 140, a text at 12 that is no pair; template
    ///     pairs from <c>CEnemyBehaviourLoot</c> 12 to the last at 138 and 139, and the template's shown-name key. Catches a
    ///     start index shared by the two sections and a last pair left out.
    /// </summary>
    [Fact]
    public void Pairs_SpawnerFrom13_TemplateFrom12()
    {
        var spawner = new Spawner { Guid = SpawnerGuid(1) };
        spawner.GenericValues[0] = Padded(RatMember);
        spawner.LootValues[12] = Padded("NOTAPAIR");
        spawner.LootValues[13] = Padded("GOLDCOIN");
        spawner.LootValues[14] = U32(250);
        spawner.LootValues[139] = Padded("LAST");
        spawner.LootValues[140] = U32(7);
        var loot = new Dictionary<uint, byte[]>
        {
            [1] = Padded("char_name_rat"),
            [11] = Padded("NOTAPAIR"),
            [12] = Padded("SWORD"),
            [13] = U32(3),
            [138] = Padded("TLAST"),
            [139] = U32(9)
        };

        var set = Read(("Hub_1", Zone(Of(spawner))), (RatMember, LootTemplate(loot)));

        Assert.Equal(SpawnerPairs, Assert.Single(set.Actors).Pairs);
        var template = Assert.Single(set.Templates);
        Assert.Equal(TemplatePairs, template.Pairs);
        Assert.Equal("char_name_rat", template.ShownNameKeyText);
        Assert.Empty(template.Notes);
    }

    /// <summary>
    ///     Listener slots: BMT's split at the first space (a second space kept in the number, a text without a space has
    ///     no number), an empty slot skipped, the last slot (24) read. Catches a split on every space, a trimmed number and
    ///     empty slots listed.
    /// </summary>
    [Fact]
    public void ListenerSlots_SplitAndEmptySlots()
    {
        var spawner = new Spawner { Guid = SpawnerGuid(1) };
        spawner.GenericValues[17] = Padded("A 6");
        spawner.GenericValues[18] = Padded("A  6");
        spawner.GenericValues[19] = Padded("A");
        spawner.GenericValues[21] = Padded("B 1");
        spawner.GenericValues[24] = Padded("Z 9");

        var actor = Assert.Single(Read(("Hub_1", Zone(Of(spawner)))).Actors);

        Assert.Equal(SplitListeners, actor.Listeners);
    }

    /// <summary>
    ///     A template attaching an RWS, then two CLUMPs, among four resources (RWS, a dictionary, CLUMP A, CLUMP B): the
    ///     first CLUMP attached, at <c>member/0002.clump</c>; a template attaching a dictionary and an RWS: the RWS at
    ///     <c>member/0001.rws</c>; a template attaching nothing: no model. Catches any CLUMP (B, 0003), the attachment's
    ///     position as the ordinal (0001), a count that includes the registry chunk (0003) and an RWS before a CLUMP.
    /// </summary>
    [Fact]
    public void Template_ModelAndAddress()
    {
        const string mage = "CEnemyBehaviourLoot.Mage";
        const string box = "CContainerBehaviour.Box";
        var rat = LootTemplate(new(),
            [
                Resource(string.Empty, RwsGuid, "rwID_RWS", "a.rws", Payload),
                Resource(string.Empty, DictionaryGuid, "rwID_TEXDICTIONARY", "t.txd", Payload),
                Resource("A", ClumpAGuid, "rwID_CLUMP", "a.dff", Payload),
                Resource("B", ClumpBGuid, "rwID_CLUMP", "b.dff", Payload)
            ],
            RwsGuid, ClumpAGuid, ClumpBGuid);
        var mageMember = LootTemplate(new(),
            [
                Resource(string.Empty, DictionaryGuid, "rwID_TEXDICTIONARY", "t.txd", Payload),
                Resource(string.Empty, RwsGuid, "rwID_RWS", "m.rws", Payload)
            ],
            DictionaryGuid, RwsGuid);

        var set = Read((RatMember, rat), (mage, mageMember), (box, Template("CContainerBehaviour", NoResources)));

        Assert.Equal(3, set.Templates.Count);
        var first = set.Templates[0];
        Assert.Equal(OblivionPspPlacedModelKind.Clump, first.Model?.Kind);
        Assert.Equal("A", first.Model?.Resource.Name);
        Assert.Equal(RatMember + "/0002.clump", first.ModelAddress);
        Assert.Equal(RatTypes, first.ResourcesByType);
        Assert.Equal(OblivionPspPlacedModelKind.Rws, set.Templates[1].Model?.Kind);
        Assert.Equal(mage + "/0001.rws", set.Templates[1].ModelAddress);
        Assert.Null(set.Templates[2].Model);
        Assert.Null(set.Templates[2].ModelAddress);
        Assert.Equal("CContainerBehaviour", set.Templates[2].Family);
    }

    /// <summary>
    ///     A <c>CLootableSpawner</c> in a member whose registry declares no <c>CZone</c>: no actor, a note. Catches a
    ///     reader that lists by class alone.
    /// </summary>
    [Fact]
    public void SpawnerOutsideAZone_IsNoActor()
    {
        var spawner = new Spawner { Guid = SpawnerGuid(1) };

        var set = Read(("Props", Plain(Of(spawner))));

        Assert.Empty(set.Actors);
        Assert.Equal(new OblivionPspActorNote("Props", 0, 0, "a spawner outside a zone member is not listed"),
            Assert.Single(set.Notes));
    }

    /// <summary>A <c>CPlayerSpawner</c> with the spawner sections in a zone: no actor and no note.</summary>
    [Fact]
    public void CPlayerSpawner_IsNotAnActor()
    {
        var spawner = new Spawner
        {
            Guid = SpawnerGuid(1),
            ClassName = "CPlayerSpawner"
        };

        var set = Read(("Hub_1", Zone(Of(spawner))));

        Assert.Empty(set.Actors);
        Assert.Empty(set.Notes);
        Assert.Equal(1, set.MembersRead);
    }

    /// <summary>
    ///     A template member <c>CEnemyBehaviourLoot.Doll</c> whose only entity is a <c>CPaperDollBehaviour</c>, named by no
    ///     spawner, beside the Rat template that one spawner names: the class is the entity's, not the prefix's, and the
    ///     counts are 0 and 1. Catches a class taken from the member name.
    /// </summary>
    [Fact]
    public void Template_EntityClass_And_SpawnersNaming()
    {
        const string doll = "CEnemyBehaviourLoot.Doll";
        var spawner = new Spawner { Guid = SpawnerGuid(1) };
        spawner.GenericValues[0] = Padded(RatMember);
        var dollMember = Concat(Registry(("CPaperDollBehaviour", 1)),
            Entity("CPaperDollBehaviour", TemplateGuid, 0, Named(string.Empty)));

        var set = Read(("Hub_1", Zone(Of(spawner))), (RatMember, LootTemplate(new())), (doll, dollMember));

        var template = Assert.Single(set.Templates, static candidate => candidate.MemberName == doll);
        Assert.Equal(("CEnemyBehaviourLoot", "CPaperDollBehaviour", 1), (template.Family, template.EntityClass,
            template.EntityCount));
        Assert.Equal(0, set.SpawnersNaming(doll));
        Assert.Equal(1, set.SpawnersNaming(RatMember));
        Assert.Empty(template.Notes);
    }

    /// <summary>
    ///     A member the strict entry reader refuses (its registry declares two CZone entities, it holds one) is a note
    ///     with the reader's reason; the next zone is read. Catches a walk that stops or throws at the first refusal.
    /// </summary>
    [Fact]
    public void RefusedZone_IsANote_OthersRead()
    {
        var broken = Concat(Registry(("CZone", 2)), Entity("CZone", ZoneGuid));
        var spawner = new Spawner { Guid = SpawnerGuid(1) };

        var set = Read(("Broken", broken), ("Hub_1", Zone(Of(spawner))));

        Assert.Equal(new OblivionPspActorNote("Broken", 0, null,
                "the member does not read strictly: The registry declares 2 CZone entities; the entry holds 1."),
            Assert.Single(set.Notes));
        Assert.Equal(("Hub_1", 1), (Assert.Single(set.Actors).ZoneMember, set.Actors[0].ZoneMemberIndex));
        Assert.Equal(1, set.MembersRead);
    }

    /// <summary>
    ///     The actor bound 2 with three spawners in one zone and one in the next: two actors and ONE note at the first
    ///     spawner not listed, and the template still read; the template bound 0: no template, one note, every actor read.
    ///     Catches a bound that throws, a note per spawner or per member, and a bound that stops the other kind too.
    /// </summary>
    [Fact]
    public void MaximumActors_StopsWithANote()
    {
        var members = new (string Name, byte[] Data)[]
        {
            ("Hub_1", Zone(Of(new Spawner { Guid = SpawnerGuid(1) }), Of(new Spawner { Guid = SpawnerGuid(2) }),
                Of(new Spawner { Guid = SpawnerGuid(3) }))),
            (RatMember, LootTemplate(new())),
            ("Hub_2", Zone(Of(new Spawner { Guid = SpawnerGuid(4) })))
        };

        var actorBound = ReadBounded(OblivionPspMemberCatalog.MaximumEntryBytes, 2, 10, members);
        var templateBound = ReadBounded(OblivionPspMemberCatalog.MaximumEntryBytes, 10, 0, members);

        Assert.Equal(2, actorBound.Actors.Count);
        Assert.Equal(2, actorBound.Actors[1].EntityOrdinal);
        Assert.Equal(new OblivionPspActorNote("Hub_1", 0, 3, "the actor bound 2 is reached"),
            Assert.Single(actorBound.Notes));
        Assert.Single(actorBound.Templates);
        Assert.Empty(templateBound.Templates);
        Assert.Equal(new OblivionPspActorNote(RatMember, 1, null, "the template bound 0 is reached"),
            Assert.Single(templateBound.Notes));
        Assert.Equal(4, templateBound.Actors.Count);
    }

    /// <summary>
    ///     A spawner of 4,096 commands in all is read; one of 4,097 is a note and not listed. Catches a missing bound and
    ///     a bound off by one.
    /// </summary>
    [Fact]
    public void EntityPastCommandBound_IsRefused()
    {
        // 141 + 36 + 13 + 2 + 4 commands, plus the padding section.
        var edge = new Spawner
        {
            Guid = SpawnerGuid(1),
            ExtraCommands = 4096 - 196
        };
        var over = new Spawner
        {
            Guid = SpawnerGuid(2),
            ExtraCommands = 4097 - 196
        };

        var set = Read(("Hub_1", Zone(Of(edge), Of(over))));

        Assert.Equal(1, Assert.Single(set.Actors).EntityOrdinal);
        Assert.Equal(new OblivionPspActorNote("Hub_1", 0, 2,
                "the entity holds 4097 commands, more than the reader's 4096; it is not read"),
            Assert.Single(set.Notes));
    }

    /// <summary>
    ///     Ruling 7 of the session (2026-11-17): a template member of several entities is read through the FIRST entity
    ///     whose class is the text before the first dot of its name, here the second of three (as in the 2007-4-27
    ///     <c>CPlayerBehaviour.Oblivion</c>), whose CLUMP is the member's second resource; with no such entity, nothing is
    ///     read and the note says so. Catches the first entity (a SlideySelector, at 0000) and null fields for any member
    ///     of several entities.
    /// </summary>
    [Fact]
    public void Template_SeveralEntities_ReadsTheEntityOfItsNamePrefix()
    {
        const string player = "CPlayerBehaviour.Oblivion";
        const string pair = "CContainerBehaviour.Pair";
        var playerMember = Concat(Registry(("SlideySelector", 1), ("CPlayerBehaviour", 1), ("CHud", 1)),
            Resource("S", ClumpAGuid, "rwID_CLUMP", "s.dff", Payload),
            Resource("P", ClumpBGuid, "rwID_CLUMP", "p.dff", Payload),
            Entity("SlideySelector", SpawnerGuid(1), 0, Attach(ClumpAGuid)),
            Entity("CPlayerBehaviour", SpawnerGuid(2), 0, Attach(ClumpBGuid)),
            Entity("CHud", SpawnerGuid(3)));
        var pairMember = Concat(Registry(("Rectangle", 2)), Entity("Rectangle", SpawnerGuid(4)),
            Entity("Rectangle", SpawnerGuid(5)));

        var set = Read((player, playerMember), (pair, pairMember));

        var first = set.Templates[0];
        Assert.Equal((3, 1, "CPlayerBehaviour"), (first.EntityCount, first.TemplateEntityOrdinal, first.EntityClass));
        Assert.Equal(PlayerClasses, first.EntityClasses);
        Assert.Equal(player + "/0001.clump", first.ModelAddress);
        Assert.Equal(
            "this template member holds 3 entities; entity 1, the first of class CPlayerBehaviour, the text before the first dot of its name, is read as the template",
            Assert.Single(first.Notes));
        var second = set.Templates[1];
        Assert.Equal(2, second.EntityCount);
        Assert.Null(second.EntityClass);
        Assert.Null(second.TemplateEntityOrdinal);
        Assert.Null(second.Model);
        Assert.Equal(
            "this template member holds 2 entities and none of class CContainerBehaviour, the text before the first dot of its name; no entity is read as the template",
            Assert.Single(second.Notes));
    }

    /// <summary>
    ///     The entry bound set to the smaller zone's length: that zone is read (the edge), the larger one is a note with
    ///     both lengths. Catches a bound tested with the wrong comparison and a silent skip.
    /// </summary>
    [Fact]
    public void MemberOverTheEntryBound_IsANote()
    {
        var small = Zone(Of(new Spawner { Guid = SpawnerGuid(1) }));
        var large = Zone(Of(new Spawner { Guid = SpawnerGuid(2) }), Of(new Spawner { Guid = SpawnerGuid(3) }));

        var set = ReadBounded(small.Length, 10, 10, ("Hub_1", small), ("Hub_2", large));

        Assert.Equal("Hub_1", Assert.Single(set.Actors).ZoneMember);
        Assert.Equal(new OblivionPspActorNote("Hub_2", 1, null, string.Create(CultureInfo.InvariantCulture,
                $"the member is {large.Length} bytes, more than the reader's {small.Length}-byte bound")),
            Assert.Single(set.Notes));
        Assert.Equal(1, set.MembersRead);
    }

    /// <summary>
    ///     <see cref="OblivionPspCommandValue.Classify" /> and the named readers on the storage classes: four zero bytes and
    ///     a three-letter text show both forms; an empty or one-letter text with the 0xBF pad is a text; four bytes that do
    ///     not parse are a word; a longer padded string is a text; other bytes are bytes, at most 32 shown; a word index
    ///     holding eight bytes is bytes with a note. Catches the pad byte ignored (an empty text shown as word 0) and a
    ///     word read from the first four bytes of a longer command.
    /// </summary>
    [Fact]
    public void Classify_FollowsTheStorageClasses()
    {
        var zero = OblivionPspCommandValue.Classify("S", 9, ZeroWord);
        Assert.Equal((OblivionPspCommandKind.Ambiguous, true), (zero.Kind, zero.IsDefault));
        Assert.Equal("word 0 (0x00000000) or text \"\"", zero.Render());
        var empty = OblivionPspCommandValue.Classify("S", 9, Padded(string.Empty));
        Assert.Equal((OblivionPspCommandKind.Text, true, "\"\""), (empty.Kind, empty.IsDefault, empty.Render()));
        var one = OblivionPspCommandValue.Classify("S", 9, Padded("1"));
        Assert.Equal((OblivionPspCommandKind.Text, "1"), (one.Kind, one.Text));
        var letters = OblivionPspCommandValue.Classify("S", 9, ThreeLetters);
        Assert.Equal((OblivionPspCommandKind.Ambiguous, "ABC", (uint?)0x00434241), (letters.Kind, letters.Text, letters.Word));
        var word = OblivionPspCommandValue.Classify("S", 9, U32(uint.MaxValue));
        Assert.Equal((OblivionPspCommandKind.Word, false), (word.Kind, word.IsDefault));
        Assert.Equal(OblivionPspCommandKind.Text, OblivionPspCommandValue.Classify("S", 9, Padded("ABCDEF")).Kind);
        Assert.Equal("bytes 6: 01 02 03 04 05 06", OblivionPspCommandValue.Classify("S", 9, SixBytes).Render());
        Assert.Equal(
            "bytes 40: 01 02 03 04 05 06 07 08 09 0A 0B 0C 0D 0E 0F 10 11 12 13 14 15 16 17 18 19 1A 1B 1C 1D 1E 1F 20 +8",
            OblivionPspCommandValue.Classify("S", 9, FortyBytes).Render());
        var longWord = OblivionPspCommandValue.AsWord("S", 9, Padded("ABCDEF"), out var note);
        Assert.Equal(OblivionPspCommandKind.Bytes, longWord.Kind);
        Assert.Equal("S 9 is a word index of this layout but holds 8 bytes, not 4", note);
    }

    /// <summary>A cancelled token stops the walk before its first member.</summary>
    [Fact]
    public void Load_ChecksTheTokenBeforeEachMember()
    {
        var path = Path.Combine(_root, "GR.ARC");
        File.WriteAllBytes(path, Pack(("Hub_1", Zone(Of(new Spawner { Guid = SpawnerGuid(1) })))));
        using var pack = OblivionPspPackSource.OpenFile(path);

        Assert.Throws<OperationCanceledException>(() => OblivionPspActorSet.Load(pack, new CancellationToken(true)));
    }

    private static Guid SpawnerGuid(int number)
    {
        return new Guid(number, 0x5150, 0x0001, 0, 0, 0, 0, 0, 0, 0, 0);
    }

    private static OblivionPspCommandValue Command(OblivionPspPlacedActor actor, string section, uint index)
    {
        return Assert.Single(actor.Commands, command => command.Section == section && command.Index == index);
    }

    private static (string ClassName, byte[] Chunk) Of(Spawner spawner)
    {
        return (spawner.ClassName, spawner.Build());
    }

    /// <summary>A zone member: a registry declaring one CZone and the entities' classes, the CZone, then the entities.</summary>
    private static byte[] Zone(params (string ClassName, byte[] Chunk)[] entities)
    {
        List<(string Name, int Count)> classes = [("CZone", 1)];
        classes.AddRange(entities.GroupBy(static entity => entity.ClassName, StringComparer.Ordinal)
            .Select(static group => (group.Key, group.Count())));
        List<byte[]> parts = [Registry([.. classes]), Entity("CZone", ZoneGuid)];
        parts.AddRange(entities.Select(static entity => entity.Chunk));
        return Concat([.. parts]);
    }

    /// <summary>A member whose registry declares only the entities' classes (no CZone).</summary>
    private static byte[] Plain(params (string ClassName, byte[] Chunk)[] entities)
    {
        var classes = entities.GroupBy(static entity => entity.ClassName, StringComparer.Ordinal)
            .Select(static group => (group.Key, group.Count())).ToArray();
        List<byte[]> parts = [Registry(classes)];
        parts.AddRange(entities.Select(static entity => entity.Chunk));
        return Concat([.. parts]);
    }

    /// <summary>A template member of one CEnemyBehaviourLoot entity with its 140-command section.</summary>
    private static byte[] LootTemplate(Dictionary<uint, byte[]> loot, byte[][]? resources = null,
        params Guid[] attachments)
    {
        var section = Section(LootSection, Commands(Range(140), loot, TemplateLootDefault));
        return TemplateMember(LootSection, resources ?? NoResources, attachments, section);
    }

    /// <summary>A template member of one entity of a class, without a CEnemyBehaviourLoot section.</summary>
    private static byte[] Template(string className, byte[][] resources)
    {
        return TemplateMember(className, resources, NoAttachments);
    }

    private static byte[] TemplateMember(string className, byte[][] resources, Guid[] attachments,
        params byte[][] sections)
    {
        List<byte[]> entitySections = [];
        if (attachments.Length > 0)
        {
            entitySections.Add(Attach(attachments));
        }

        entitySections.AddRange(sections);
        entitySections.Add(Named(string.Empty));
        entitySections.Add(Place(Placement(Vector3.Zero)));
        List<byte[]> parts = [Registry((className, 1))];
        parts.AddRange(resources);
        parts.Add(Entity(className, TemplateGuid, 0, [.. entitySections]));
        return Concat([.. parts]);
    }

    private OblivionPspActorSet Read(params (string Name, byte[] Data)[] members)
    {
        return ReadBounded(OblivionPspMemberCatalog.MaximumEntryBytes, OblivionPspActorSet.DefaultMaximumActors,
            OblivionPspActorSet.DefaultMaximumTemplates, members);
    }

    private OblivionPspActorSet ReadBounded(long maximumEntryBytes, int maximumActors, int maximumTemplates,
        params (string Name, byte[] Data)[] members)
    {
        var path = Path.Combine(_root, Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture) + ".ARC");
        File.WriteAllBytes(path, Pack(members));
        using var pack = OblivionPspPackSource.OpenFile(path);
        return OblivionPspActorSet.Load(pack, maximumEntryBytes, maximumActors, maximumTemplates,
            TestContext.Current.CancellationToken);
    }

    private static uint[] Range(int count)
    {
        return [.. Enumerable.Range(0, count).Select(static value => (uint)value)];
    }

    private static (uint Index, byte[] Data)[] Commands(uint[] indices, Dictionary<uint, byte[]> values,
        Func<uint, byte[]> fallback)
    {
        return indices.Select(index => (index, values.TryGetValue(index, out var value) ? value : fallback(index)))
            .ToArray();
    }

    /// <summary>The default of a CGenericSpawner index: the anchors of the study's table, else an empty text.</summary>
    private static byte[] GenericDefault(int count, uint index)
    {
        return (count, index) switch
        {
            (23, 3) or (36, 1) => Padded(DisableMovement),
            (23, 22) or (36, 35) or (40, 33) => U32(0x80),
            (36, 13) or (40, 5) => F32(5),
            _ => Padded(string.Empty)
        };
    }

    /// <summary>The default of a CLootableSpawner index: an empty text at 0, 1 and the pair texts, else a zero word.</summary>
    private static byte[] LootDefault(uint index)
    {
        return index is 0 or 1 || (index >= 13 && index % 2 == 1) ? Padded(string.Empty) : U32(0);
    }

    /// <summary>The default of a CBaseSpawner index: an empty text at 0 to 3, 11 and 12, else a zero word.</summary>
    private static byte[] BaseDefault(uint index)
    {
        return index is <= 3 or 11 or 12 ? Padded(string.Empty) : U32(0);
    }

    /// <summary>The default of a CEnemyBehaviourLoot index: an empty text at 1 and the pair texts, else a zero word.</summary>
    private static byte[] TemplateLootDefault(uint index)
    {
        return index == 1 || (index >= 12 && index % 2 == 0) ? Padded(string.Empty) : U32(0);
    }

    /// <summary>A placed spawner entity: its sections in the stored order of the retail spawners.</summary>
    private sealed class Spawner
    {
        public required Guid Guid { get; init; }

        public string ClassName { get; init; } = Lootable;

        public string Name { get; init; } = string.Empty;

        public int GenericCount { get; init; } = 36;

        public uint[]? GenericIndices { get; init; }

        public int GenericSplit { get; init; }

        public bool WithLootable { get; init; } = true;

        public int ExtraCommands { get; init; }

        public Dictionary<uint, byte[]> GenericValues { get; } = new();

        public Dictionary<uint, byte[]> BaseValues { get; } = new();

        public Dictionary<uint, byte[]> LootValues { get; } = new();

        public byte[] Build()
        {
            List<byte[]> sections = [];
            if (WithLootable)
            {
                sections.Add(Section(Lootable, Commands(Range(141), LootValues, LootDefault)));
            }

            var generic = GenericIndices ?? Range(GenericCount);
            var count = generic.Length;
            if (GenericSplit > 0)
            {
                sections.Add(Section(GenericSection, Commands(generic.Where(index => index < GenericSplit).ToArray(),
                    GenericValues, index => GenericDefault(count, index))));
                sections.Add(Section(GenericSection, Commands(generic.Where(index => index >= GenericSplit).ToArray(),
                    GenericValues, index => GenericDefault(count, index))));
            }
            else
            {
                sections.Add(Section(GenericSection, Commands(generic, GenericValues, index => GenericDefault(count, index))));
            }

            sections.Add(Section(BaseSection, Commands(Range(13), BaseValues, BaseDefault)));
            sections.Add(Named(Name));
            sections.Add(Place(Placement(new Vector3(1, 2, 3))));
            if (ExtraCommands > 0)
            {
                sections.Add(Section("CPadding", Commands(Range(ExtraCommands), new Dictionary<uint, byte[]>(),
                    static _ => U32(0))));
            }

            return Entity(ClassName, Guid, 0, [.. sections]);
        }
    }
}
