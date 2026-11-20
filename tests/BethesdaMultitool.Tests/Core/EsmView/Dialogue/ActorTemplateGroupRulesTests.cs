using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Character;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Item;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Formats.Esm.Subrecords;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue;

/// <summary>
///     ACTOR-TEMPLATE-FLAGS: a Fallout 3 or New Vegas speaker that names a template (TPLT) answers each actor function
///     from the record that supplies the function's ACBS template group (Use Traits 0x001: race, class, sex, voice
///     type; Use Factions 0x004; Use Inventory 0x100), as the facts reader walks the chain through
///     Core/Actors/ActorTemplateResolver. Synthetic typed records only, read by LoadOrderStartFactsReader.FromTyped
///     and judged by each game's own rules class. The near miss every test names is today's rule (any TPLT: every
///     function Unknown) or a rule that keys every function off any flag.
/// </summary>
public sealed class ActorTemplateGroupRulesTests
{
    private const uint OwnFaction = 0x400;
    private const uint TemplateFaction = 0x401;
    private const uint SecondHopFaction = 0x402;
    private const uint OwnRace = 0x500;
    private const uint TemplateRace = 0x501;
    private const uint OwnClass = 0x600;
    private const uint TemplateClass = 0x601;
    private const uint OwnVoice = 0x700;
    private const uint TemplateVoice = 0x701;
    private const uint OwnItem = 0x800;
    private const uint TemplateItem = 0x801;
    private const uint LeveledItems = 0x900;
    private const uint LeveledActors = 0x901;
    private const uint LeveledCreatures = 0x902;
    private const uint MissingTemplate = 0x999;

    private const uint FlagsClear = 0x10;
    private const uint UsesFactions = 0x11;
    private const uint TwoHops = 0x12;
    private const uint FirstHop = 0x13;
    private const uint LeveledTemplate = 0x14;
    private const uint CycleA = 0x15;
    private const uint CycleB = 0x16;
    private const uint FactionsOnly = 0x17;
    private const uint TraitsAndInventory = 0x18;
    private const uint LeveledInventory = 0x19;
    private const uint MissingWithFlag = 0x1A;
    private const uint MissingWithoutFlag = 0x1B;
    private const uint FlagsWithoutTemplate = 0x1C;
    private const uint TraitsOnlyLeveled = 0x1D;
    private const uint WrongTypeTemplate = 0x1E;
    private const uint Template = 0x20;
    private const uint SecondHop = 0x21;
    private const uint LeveledHolder = 0x22;
    private const uint Creature = 0x30;
    private const uint TemplateCreature = 0x31;
    private const uint LeveledCreature = 0x32;

    /// <summary>
    ///     Flags 0x0000 with a template: the record's own factions decide (GetInFaction own True, the template's
    ///     False). Near miss: today's rule (Unknown for both), or reading the template whatever the flag (False, True).
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    public void Flags_clear_with_a_template_read_the_own_factions(BethesdaGame game)
    {
        var state = State(game);
        Assert.Equal(ConditionTruth.True, Truth(game, state, "GetInFaction", OwnFaction, FlagsClear));
        Assert.Equal(ConditionTruth.False, Truth(game, state, "GetInFaction", TemplateFaction, FlagsClear));
        Assert.Equal(2f, Value(game, state, "GetFactionRank", OwnFaction, FlagsClear));
        Assert.True(state.Facts.Actors[FlagsClear].Template.Factions.IsOwn);
    }

    /// <summary>
    ///     Use Factions set and a one-record template: the template's factions decide and the record's own are ignored
    ///     (the game replaces the list). Near misses: today's rule (Unknown), the own list (True for OwnFaction).
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    public void Use_factions_reads_the_templates_factions(BethesdaGame game)
    {
        var state = State(game);
        Assert.Equal(ConditionTruth.True, Truth(game, state, "GetInFaction", TemplateFaction, UsesFactions));
        Assert.Equal(ConditionTruth.False, Truth(game, state, "GetInFaction", OwnFaction, UsesFactions));
        Assert.Equal(5f, Value(game, state, "GetFactionRank", TemplateFaction, UsesFactions));
        Assert.Equal(-1f, Value(game, state, "GetFactionRank", OwnFaction, UsesFactions));
        Assert.Equal(new ActorGroupSource("Inherited", Template), state.Facts.Actors[UsesFactions].Template.Factions);
    }

    /// <summary>
    ///     A two-hop chain where only the second hop clears the flag: the second hop's factions decide. Near miss:
    ///     stopping at the first hop (its own list holds OwnFaction: True).
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    public void Only_the_second_hop_clears_the_flag(BethesdaGame game)
    {
        var state = State(game);
        Assert.Equal(ConditionTruth.True, Truth(game, state, "GetInFaction", SecondHopFaction, TwoHops));
        Assert.Equal(ConditionTruth.False, Truth(game, state, "GetInFaction", OwnFaction, TwoHops));
        Assert.Equal(new ActorGroupSource("Inherited", SecondHop), state.Facts.Actors[TwoHops].Template.Factions);
    }

    /// <summary>
    ///     A template chain that ends in a leveled list (LVLN), a cycle, or a missing record with the flag set: the
    ///     group stays Unknown, with the resolver's reason in the facts. A missing template with the flag clear, and
    ///     template flags without a TPLT, read the own data. Near misses: the own list read through a leveled or
    ///     missing template (True), a cycle walked forever, flags without a template taken as Unknown.
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    public void Leveled_cycle_and_missing_chains_stay_unknown(BethesdaGame game)
    {
        var state = State(game);
        Assert.Equal(ConditionTruth.Unknown, Truth(game, state, "GetInFaction", OwnFaction, LeveledTemplate));
        Assert.Equal(ConditionTruth.Unknown, Truth(game, state, "GetInFaction", OwnFaction, CycleA));
        Assert.Equal(ConditionTruth.Unknown, Truth(game, state, "GetInFaction", OwnFaction, MissingWithFlag));
        Assert.Equal(ConditionTruth.True, Truth(game, state, "GetInFaction", OwnFaction, MissingWithoutFlag));
        Assert.Equal(ConditionTruth.True, Truth(game, state, "GetInFaction", OwnFaction, FlagsWithoutTemplate));
        Assert.Equal("LeveledTemplate", state.Facts.Actors[LeveledTemplate].Template.Factions.Status);
        Assert.Equal("TemplateCycle", state.Facts.Actors[CycleA].Template.Factions.Status);
        Assert.Equal("TemplateMissing", state.Facts.Actors[MissingWithFlag].Template.Factions.Status);
        Assert.Same(ActorGroupSource.Own, state.Facts.Actors[FlagsWithoutTemplate].Template.Factions);
        Assert.Null(state.Facts.Actors[FlagsWithoutTemplate].Template.Template);
    }

    /// <summary>
    ///     Each function against its OWN group and not a neighbor's flag. Use Factions alone: race, class, voice type,
    ///     sex and the item count are the record's own, the faction the template's. Use Traits and Use Inventory: race,
    ///     class, voice type, sex and the item count are the template's, the faction the record's own. Near miss: a
    ///     rule that keys every function off any flag (every function the template's, or every one Unknown).
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    public void Each_function_follows_its_own_group(BethesdaGame game)
    {
        var state = State(game);
        Assert.Equal(ConditionTruth.True, Truth(game, state, "GetIsRace", OwnRace, FactionsOnly));
        Assert.Equal(ConditionTruth.True, Truth(game, state, "GetIsClass", OwnClass, FactionsOnly));
        Assert.Equal(ConditionTruth.True, Truth(game, state, "GetIsVoiceType", OwnVoice, FactionsOnly));
        Assert.Equal(ConditionTruth.True, Truth(game, state, "GetIsSex", 0, FactionsOnly));
        Assert.Equal(3f, Value(game, state, "GetItemCount", OwnItem, FactionsOnly));
        Assert.Equal(ConditionTruth.True, Truth(game, state, "GetInFaction", TemplateFaction, FactionsOnly));

        Assert.Equal(ConditionTruth.True, Truth(game, state, "GetIsRace", TemplateRace, TraitsAndInventory));
        Assert.Equal(ConditionTruth.True, Truth(game, state, "GetIsClass", TemplateClass, TraitsAndInventory));
        Assert.Equal(ConditionTruth.True, Truth(game, state, "GetIsVoiceType", TemplateVoice, TraitsAndInventory));
        Assert.Equal(ConditionTruth.True, Truth(game, state, "GetIsSex", 1, TraitsAndInventory));
        Assert.Equal(5f, Value(game, state, "GetItemCount", TemplateItem, TraitsAndInventory));
        Assert.Equal(0f, Value(game, state, "GetItemCount", OwnItem, TraitsAndInventory));
        Assert.Equal(ConditionTruth.True, Truth(game, state, "GetInFaction", OwnFaction, TraitsAndInventory));
    }

    /// <summary>
    ///     Use Traits ALONE, with a template chain that ends in an LVLN: the record's race, sex and voice type are
    ///     Unknown, while its factions and inventory (flags clear) are its own and GetIsID and GetIsCreature decide.
    ///     Near misses the other facts cannot see (review S1): a rule that reads race, class, sex and voice off Use
    ///     Inventory (the only other Use Traits actor also sets 0x100) answers True here; GetIsID or GetIsCreature
    ///     moved under the supplier gate answers Unknown here.
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    public void Use_traits_alone_through_a_leveled_template(BethesdaGame game)
    {
        var state = State(game);
        Assert.Equal(ConditionTruth.Unknown, Truth(game, state, "GetIsRace", OwnRace, TraitsOnlyLeveled));
        Assert.Equal(ConditionTruth.Unknown, Truth(game, state, "GetIsSex", 0, TraitsOnlyLeveled));
        Assert.Equal(ConditionTruth.Unknown, Truth(game, state, "GetIsVoiceType", OwnVoice, TraitsOnlyLeveled));
        Assert.Equal(ConditionTruth.True, Truth(game, state, "GetInFaction", OwnFaction, TraitsOnlyLeveled));
        Assert.Equal(3f, Value(game, state, "GetItemCount", OwnItem, TraitsOnlyLeveled));
        Assert.Equal(ConditionTruth.True, Truth(game, state, "GetIsID", TraitsOnlyLeveled, TraitsOnlyLeveled));
        Assert.Equal(ConditionTruth.False, Truth(game, state, "GetIsCreature", 0, TraitsOnlyLeveled));
        Assert.Equal("LeveledTemplate", state.Facts.Actors[TraitsOnlyLeveled].Template.Traits.Status);
    }

    /// <summary>
    ///     A status none of the other facts name ends Unknown through the reader's default arm (review N2): an NPC_
    ///     whose TPLT names a CREA is "TemplateWrongType" in ActorTemplateResolver, and its Use Factions group answers
    ///     Unknown. Near miss: a default arm that falls back to the record's own list (True).
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    public void A_template_of_the_wrong_type_stays_unknown(BethesdaGame game)
    {
        var state = State(game);
        Assert.Equal(ConditionTruth.Unknown, Truth(game, state, "GetInFaction", OwnFaction, WrongTypeTemplate));
        Assert.Equal(new ActorGroupSource("TemplateWrongType", null),
            state.Facts.Actors[WrongTypeTemplate].Template.Factions);
        Assert.True(state.Facts.Actors[WrongTypeTemplate].Template.Traits.IsOwn);
    }

    /// <summary>
    ///     GetItemCount keeps its leveled-item rule on the SUPPLYING record's inventory: Use Inventory from a template
    ///     whose inventory holds a leveled list is Unknown, though the record's own inventory holds none. Near miss:
    ///     the rule applied to the own inventory (3).
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    public void Item_count_keeps_the_leveled_rule_on_the_supplier(BethesdaGame game)
    {
        var state = State(game);
        Assert.Equal(ConditionTruth.Unknown, Truth(game, state, "GetItemCount", OwnItem, LeveledInventory, ">=", 1));
        Assert.Equal(ConditionTruth.True, Truth(game, state, "GetInFaction", OwnFaction, LeveledInventory));
    }

    /// <summary>
    ///     A creature's chain runs through CREA and LVLC: Use Factions from a creature template decides, an LVLC
    ///     template stays Unknown, and GetIsRace is 0 for a creature whose traits resolve. Near misses: today's rule
    ///     (Unknown), an NPC_-only walk (the creature's template not found).
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    public void A_creature_follows_its_own_chain(BethesdaGame game)
    {
        var state = State(game);
        Assert.Equal(ConditionTruth.True, Truth(game, state, "GetInFaction", TemplateFaction, Creature));
        Assert.Equal(ConditionTruth.False, Truth(game, state, "GetIsRace", OwnRace, Creature));
        Assert.Equal(ConditionTruth.Unknown, Truth(game, state, "GetInFaction", TemplateFaction, LeveledCreature));
        Assert.Equal("LeveledTemplate", state.Facts.Actors[LeveledCreature].Template.Factions.Status);
    }

    /// <summary>
    ///     Oblivion's facts carry no template (<see cref="ActorTemplateSources.None" />), so its rules are untouched;
    ///     GetIsID and GetIsCreature never depended on a template. Near miss: a Fallout reading leaking into Oblivion.
    /// </summary>
    [Fact]
    public void Identity_does_not_depend_on_a_template()
    {
        var game = BethesdaGame.FalloutNewVegas;
        var state = State(game);
        Assert.Equal(ConditionTruth.True, Truth(game, state, "GetIsID", LeveledTemplate, LeveledTemplate));
        Assert.Equal(ConditionTruth.False, Truth(game, state, "GetIsCreature", 0, CycleA, "==", 1));
        var oblivion = LoadOrderStartFactsReader.FromOblivionSubrecords(
            [("NPC_", 0x50, Array.Empty<RawSubrecord>())]);
        Assert.Same(ActorTemplateSources.None, oblivion.Actors[0x50].Template);
    }

    private static ConditionTruth Truth(BethesdaGame game, NewGameState state, string function, uint parameter,
        uint speaker, string comparison = "==", float value = 1)
    {
        var condition = NewGameConditionRulesTests.Make(game, function, comparison, value, parameter);
        return NewGameConditionRules.For(game)!.Evaluate(condition, state, speaker).Truth;
    }

    private static float? Value(BethesdaGame game, NewGameState state, string function, uint parameter, uint speaker)
    {
        var condition = NewGameConditionRulesTests.Make(game, function, "==", 0, parameter);
        return NewGameConditionRules.For(game)!.Evaluate(condition, state, speaker).Value;
    }

    private static NewGameState State(BethesdaGame game)
    {
        var records = new RecordCollection
        {
            Game = game,
            Npcs =
            [
                Npc(FlagsClear, Template, 0x0000),
                Npc(UsesFactions, Template, 0x0004),
                Npc(TwoHops, FirstHop, 0x0004),
                Npc(FirstHop, SecondHop, 0x0004),
                Npc(LeveledTemplate, LeveledActors, 0x0004),
                Npc(CycleA, CycleB, 0x0004),
                Npc(CycleB, CycleA, 0x0004),
                Npc(FactionsOnly, Template, 0x0004),
                Npc(TraitsAndInventory, Template, 0x0101),
                Npc(LeveledInventory, LeveledHolder, 0x0100),
                Npc(MissingWithFlag, MissingTemplate, 0x0004),
                Npc(MissingWithoutFlag, MissingTemplate, 0x0000),
                Npc(FlagsWithoutTemplate, null, 0x0104),
                Npc(TraitsOnlyLeveled, LeveledActors, 0x0001),
                Npc(WrongTypeTemplate, Creature, 0x0004),
                TemplateNpc(Template, [new FactionMembership(TemplateFaction, 5)],
                    [new InventoryItem(TemplateItem, 5)]),
                TemplateNpc(SecondHop, [new FactionMembership(SecondHopFaction, 0)], []),
                TemplateNpc(LeveledHolder, [], [new InventoryItem(LeveledItems, 1)])
            ],
            Creatures =
            [
                Crea(Creature, TemplateCreature, 0x0005, []),
                Crea(TemplateCreature, null, 0x0000, [new FactionMembership(TemplateFaction, 0)]),
                Crea(LeveledCreature, LeveledCreatures, 0x0004, [new FactionMembership(OwnFaction, 0)])
            ],
            LeveledLists =
            [
                new LeveledListRecord { FormId = LeveledItems, ListType = "LVLI" },
                new LeveledListRecord { FormId = LeveledActors, ListType = "LVLN" },
                new LeveledListRecord { FormId = LeveledCreatures, ListType = "LVLC" }
            ]
        };
        return new NewGameState { Game = game, Facts = LoadOrderStartFactsReader.FromTyped(records) };
    }

    /// <summary>A male NPC_ with its own race, class, voice, faction (rank 2) and item (3) and a template.</summary>
    private static NpcRecord Npc(uint formId, uint? template, ushort flags) => new()
    {
        FormId = formId,
        Template = template,
        Stats = Acbs(0x00, flags),
        Race = OwnRace,
        Class = OwnClass,
        VoiceType = OwnVoice,
        Factions = [new FactionMembership(OwnFaction, 2)],
        Inventory = [new InventoryItem(OwnItem, 3)]
    };

    /// <summary>A female template NPC_ with no template of its own and the template's race, class and voice.</summary>
    private static NpcRecord TemplateNpc(uint formId, List<FactionMembership> factions, List<InventoryItem> items) =>
        new()
        {
            FormId = formId,
            Stats = Acbs(0x01, 0x0000),
            Race = TemplateRace,
            Class = TemplateClass,
            VoiceType = TemplateVoice,
            Factions = factions,
            Inventory = items
        };

    private static CreatureRecord Crea(uint formId, uint? template, ushort flags, List<FactionMembership> factions) =>
        new()
        {
            FormId = formId,
            Template = template,
            Stats = Acbs(0x00, flags),
            Factions = factions
        };

    private static ActorBaseSubrecord Acbs(uint flags, ushort templateFlags) =>
        new(flags, 0, 0, 1, 0, 0, 100, 0, 0, templateFlags, 0, false);
}
