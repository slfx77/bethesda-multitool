using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Script.Conditions;
using BethesdaMultitool.Core.Games;
using Xunit;
// This test namespace ends in `.Dialogue`, which shadows the models namespace of the same leaf name (as in
// DialogueRecordDetailBuilderTests).
using DialogueCondition = BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest.DialogueCondition;
using DialogueRecord = BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest.DialogueRecord;
using DialogueLocalAttribution = BethesdaMultitool.Core.Formats.Esm.Models.Dialogue.DialogueLocalAttribution;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue;

/// <summary>
///     QUEST-DIALOGUE-UI package 2: each game's new-game rules, three-valued. Synthetic facts only. Every condition's
///     function index is first checked against the game's own condition table by name, so a renumbered table fails
///     here and not as a wrong truth.
/// </summary>
public sealed class NewGameConditionRulesTests
{
    private const uint RunningQuest = 0x100;
    private const uint StoppedQuest = 0x101;
    private const uint MissingQuest = 0x999;
    private const uint Global3 = 0x200;
    private const uint Global5 = 0x201;
    private const uint Speaker = 0x300;
    private const uint TemplatedSpeaker = 0x301;
    private const uint LeveledSpeaker = 0x302;
    private const uint BareSpeaker = 0x303;
    private const uint UnknownSpeaker = 0x9999;
    private const uint Creature = 0x304;
    private const uint Faction = 0x400;
    private const uint Race = 0x500;
    private const uint Class = 0x600;
    private const uint Voice = 0x700;
    private const uint Item = 0x800;
    private const uint LeveledList = 0x900;

    private static readonly Dictionary<string, ushort> Indices = new(StringComparer.Ordinal)
    {
        ["GetStage"] = 0x3A,
        ["GetStageDone"] = 0x3B,
        ["GetQuestRunning"] = 0x38,
        ["GetQuestVariable"] = 0x4F,
        ["GetGlobalValue"] = 0x4A,
        ["GetIsID"] = 0x48,
        ["GetInFaction"] = 0x47,
        ["GetFactionRank"] = 0x49,
        ["GetIsRace"] = 0x45,
        ["GetIsClass"] = 0x44,
        ["GetIsSex"] = 0x46,
        ["GetIsCreature"] = 0x40,
        ["GetItemCount"] = 0x2F,
        ["GetDisposition"] = 0x4C,
        ["GetIsVoiceType"] = 0x1AB,
        ["GetQuestCompleted"] = 0x222,
        ["GetObjectiveDisplayed"] = 0x1A5
    };

    /// <summary>
    ///     For each game, a True, a False and an Unknown case per decided family: quest stage, quest running, quest
    ///     variable, global, identity, faction, race and class, sex, item count; and for Fallout 3 and New Vegas
    ///     voice type and quest completion. Near misses walked: GetStageDone read as GetStage (stage 0 is not stage
    ///     10 done, False); a missing quest read as stopped (Unknown, not False); a quest variable read as 0 at a new
    ///     game (Unknown, not True); a Target condition read on the speaker (Unknown, not True); a speaker missing from
    ///     the facts read as a member of nothing (Unknown, not False); a missing race read as no race (Unknown); an
    ///     unlisted item counted 0 beside a leveled list (Unknown, not False).
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Oblivion)]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    public void Every_family_has_a_true_a_false_and_an_unknown_case(BethesdaGame game)
    {
        var cases = new List<(string Name, DialogueCondition Condition, NewGameState State, uint? Speaker,
            ConditionTruth Expected)>();
        var state = State(game);
        var withVariable = state with
        {
            QuestVariables = state.QuestVariables.Add((RunningQuest, 2), 4)
        };
        cases.Add(("stage true", Make(game, "GetStage", "==", 0, RunningQuest), state, null, ConditionTruth.True));
        cases.Add(("stage done false", Make(game, "GetStageDone", "==", 1, RunningQuest, 10), state, null,
            ConditionTruth.False));
        cases.Add(("stage unknown operator", Make(game, "GetStage", "?", 0, RunningQuest), state, null,
            ConditionTruth.Unknown));
        cases.Add(("stage of a quest not in the load order", Make(game, "GetStage", "==", 0, MissingQuest), state,
            null, ConditionTruth.Unknown));
        cases.Add(("running true", Make(game, "GetQuestRunning", "==", 1, RunningQuest), state, null,
            ConditionTruth.True));
        cases.Add(("running false", Make(game, "GetQuestRunning", "==", 1, StoppedQuest), state, null,
            ConditionTruth.False));
        cases.Add(("running unknown", Make(game, "GetQuestRunning", "==", 1, MissingQuest), state, null,
            ConditionTruth.Unknown));
        cases.Add(("variable unknown", Make(game, "GetQuestVariable", "==", 0, RunningQuest, 2), state, null,
            ConditionTruth.Unknown));
        cases.Add(("variable true", Make(game, "GetQuestVariable", "==", 4, RunningQuest, 2), withVariable, null,
            ConditionTruth.True));
        cases.Add(("variable false", Make(game, "GetQuestVariable", "==", 5, RunningQuest, 2), withVariable, null,
            ConditionTruth.False));
        cases.Add(("global true", Make(game, "GetGlobalValue", "==", 3, Global3), state, null, ConditionTruth.True));
        cases.Add(("global false", Make(game, "GetGlobalValue", ">", 3, Global3), state, null,
            ConditionTruth.False));
        cases.Add(("global unknown", Make(game, "GetGlobalValue", "==", 0, MissingQuest), state, null,
            ConditionTruth.Unknown));
        cases.Add(("id true", Make(game, "GetIsID", "==", 1, Speaker), state, Speaker, ConditionTruth.True));
        cases.Add(("id false", Make(game, "GetIsID", "==", 1, BareSpeaker), state, Speaker, ConditionTruth.False));
        cases.Add(("id on target", Make(game, "GetIsID", "==", 1, Speaker, flags: 0x02), state, Speaker,
            ConditionTruth.Unknown));
        cases.Add(("faction true", Make(game, "GetInFaction", "==", 1, Faction), state, Speaker,
            ConditionTruth.True));
        cases.Add(("rank false", Make(game, "GetFactionRank", ">=", 3, Faction), state, Speaker,
            ConditionTruth.False));
        cases.Add(("faction no facts", Make(game, "GetInFaction", "==", 1, Faction), state, UnknownSpeaker,
            ConditionTruth.Unknown));
        cases.Add(("race true", Make(game, "GetIsRace", "==", 1, Race), state, Speaker, ConditionTruth.True));
        cases.Add(("class false", Make(game, "GetIsClass", "==", 1, Class + 1), state, Speaker,
            ConditionTruth.False));
        cases.Add(("race not stored", Make(game, "GetIsRace", "==", 1, Race), state, BareSpeaker,
            ConditionTruth.Unknown));
        cases.Add(("female true", Make(game, "GetIsSex", "==", 1, 1), state, Speaker, ConditionTruth.True));
        cases.Add(("male false", Make(game, "GetIsSex", "==", 1, 0), state, Speaker, ConditionTruth.False));
        cases.Add(("sex on target", Make(game, "GetIsSex", "==", 1, 1, flags: 0x02), state, Speaker,
            ConditionTruth.Unknown));
        cases.Add(("sex of a creature", Make(game, "GetIsSex", "==", 1, 0), state, Creature,
            ConditionTruth.Unknown));
        cases.Add(("item true", Make(game, "GetItemCount", "==", 3, Item), state, Speaker, ConditionTruth.True));
        cases.Add(("item false", Make(game, "GetItemCount", ">", 0, Item + 1), state, Speaker,
            ConditionTruth.False));
        cases.Add(("item beside leveled list", Make(game, "GetItemCount", "==", 0, Item + 1), state,
            LeveledSpeaker, ConditionTruth.Unknown));
        cases.Add(("listed item beside leveled list", Make(game, "GetItemCount", "==", 1, LeveledList), state,
            LeveledSpeaker, ConditionTruth.Unknown));
        if (game != BethesdaGame.Oblivion)
        {
            cases.Add(("voice true", Make(game, "GetIsVoiceType", "==", 1, Voice), state, Speaker,
                ConditionTruth.True));
            cases.Add(("voice false", Make(game, "GetIsVoiceType", "==", 1, Voice + 1), state, Speaker,
                ConditionTruth.False));
            cases.Add(("voice not stored", Make(game, "GetIsVoiceType", "==", 1, Voice), state, BareSpeaker,
                ConditionTruth.Unknown));
            cases.Add(("completed true", Make(game, "GetQuestCompleted", "==", 0, RunningQuest), state, null,
                ConditionTruth.True));
            cases.Add(("completed false", Make(game, "GetQuestCompleted", "==", 1, RunningQuest), state, null,
                ConditionTruth.False));
            cases.Add(("completed unknown operator", Make(game, "GetQuestCompleted", "?", 0, RunningQuest), state,
                null, ConditionTruth.Unknown));
        }

        var rules = NewGameConditionRules.For(game)!;
        var wrong = cases
            .Where(item => rules.Evaluate(item.Condition, item.State, item.Speaker).Truth != item.Expected)
            .Select(item => $"{item.Name}: {rules.Evaluate(item.Condition, item.State, item.Speaker).Truth}, " +
                            $"expected {item.Expected}")
            .ToList();
        Assert.True(wrong.Count == 0, string.Join("; ", wrong));
    }

    /// <summary>
    ///     Each operator with the value one step off flips the result (stage 0 at a new game). Near miss: any two
    ///     operators swapped, or a strict and a non-strict one confused.
    /// </summary>
    [Theory]
    [InlineData("==", 0f, true)]
    [InlineData("==", 1f, false)]
    [InlineData("!=", 1f, true)]
    [InlineData("!=", 0f, false)]
    [InlineData(">", -1f, true)]
    [InlineData(">", 0f, false)]
    [InlineData(">=", 0f, true)]
    [InlineData(">=", 1f, false)]
    [InlineData("<", 1f, true)]
    [InlineData("<", 0f, false)]
    [InlineData("<=", 0f, true)]
    [InlineData("<=", -1f, false)]
    public void Each_operator_flips_one_step_off(string comparisonOperator, float value, bool holds)
    {
        var condition = Make(BethesdaGame.Oblivion, "GetStage", comparisonOperator, value, RunningQuest);
        var outcome = OblivionNewGameConditionRules.Instance.Evaluate(condition, State(BethesdaGame.Oblivion),
            null);
        Assert.Equal(holds ? ConditionTruth.True : ConditionTruth.False, outcome.Truth);
        Assert.Equal(0f, outcome.Value);
    }

    /// <summary>
    ///     The comparison is in single precision, as the CTDA stores both sides: a global stored as 0.1f equals a
    ///     comparison value 0.1f. Near miss: widening one side to double and rounding the other (0.1f != 0.1d).
    /// </summary>
    [Fact]
    public void Float_comparison_is_single_precision()
    {
        var state = State(BethesdaGame.FalloutNewVegas) with
        {
            Facts = Facts(new Dictionary<uint, float> { [Global3] = 0.1f })
        };
        var condition = Make(BethesdaGame.FalloutNewVegas, "GetGlobalValue", "==", 0.1f, Global3);
        Assert.Equal(ConditionTruth.True,
            NewVegasNewGameConditionRules.Instance.Evaluate(condition, state, null).Truth);
    }

    /// <summary>
    ///     QUST DATA flags bit 0x01 is "Start game enabled": flags 0x15 (Hard Luck Blues) run, 0x14 do not, a quest
    ///     not in the facts is Unknown. Near miss: testing bit 0x04 (0x14 would run).
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Oblivion)]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    public void Start_enabled_quest_runs(BethesdaGame game)
    {
        var state = new NewGameState
        {
            Game = game,
            Facts = new LoadOrderStartFacts(
                new Dictionary<uint, byte> { [0x10] = 0x15, [0x11] = 0x14 },
                new Dictionary<uint, IReadOnlyList<DialogueCondition>>(),
                new Dictionary<uint, float>(),
                new Dictionary<uint, ActorStartFacts>(),
                new HashSet<uint>())
        };
        var rules = NewGameConditionRules.For(game)!;
        Assert.Equal(ConditionTruth.True,
            rules.Evaluate(Make(game, "GetQuestRunning", "==", 1, 0x10), state, null).Truth);
        Assert.Equal(ConditionTruth.False,
            rules.Evaluate(Make(game, "GetQuestRunning", "==", 1, 0x11), state, null).Truth);
        Assert.Equal(ConditionTruth.Unknown,
            rules.Evaluate(Make(game, "GetQuestRunning", "==", 1, 0x12), state, null).Truth);
    }

    /// <summary>
    ///     Type bit 0x04: the comparison value's bits are a GLOB FormID, compared with that global's stored value.
    ///     GetGlobalValue(3) &gt;= GLOB(5) is False; with GLOB 5 missing from the facts, Unknown. Near miss: comparing
    ///     with the float the FormID's bits spell (a tiny denormal, so 3 &gt;= it would be True).
    /// </summary>
    [Fact]
    public void Global_comparison_reads_the_stored_value()
    {
        var condition = new DialogueCondition
        {
            Type = 0x60 | 0x04,
            ComparisonValue = BitConverter.UInt32BitsToSingle(Global5),
            FunctionIndex = Index(BethesdaGame.Oblivion, "GetGlobalValue"),
            Parameter1 = Global3
        };
        var state = State(BethesdaGame.Oblivion);
        Assert.Equal(ConditionTruth.False,
            OblivionNewGameConditionRules.Instance.Evaluate(condition, state, null).Truth);
        var without = state with { Facts = Facts(new Dictionary<uint, float> { [Global3] = 3 }) };
        Assert.Equal(ConditionTruth.Unknown,
            OblivionNewGameConditionRules.Instance.Evaluate(condition, without, null).Truth);
    }

    /// <summary>
    ///     A Fallout 3 or New Vegas speaker whose Use Factions group comes from a template chain that ends in a leveled
    ///     list (no record answers it): Unknown. The same speaker answering from its own record: True. GetIsID still
    ///     decides. Near miss: reading the templated record's own SNAM list (True).
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    public void Template_npc_leaves_faction_unknown(BethesdaGame game)
    {
        var rules = NewGameConditionRules.For(game)!;
        var state = State(game);
        var inFaction = Make(game, "GetInFaction", "==", 1, Faction);
        Assert.Equal(ConditionTruth.Unknown, rules.Evaluate(inFaction, state, TemplatedSpeaker).Truth);
        Assert.Equal(ConditionTruth.True, rules.Evaluate(inFaction, state, Speaker).Truth);
        Assert.Equal(ConditionTruth.True,
            rules.Evaluate(Make(game, "GetIsID", "==", 1, TemplatedSpeaker), state, TemplatedSpeaker).Truth);
    }

    /// <summary>
    ///     GetItemCount on the speaker: an inventory that holds a leveled list makes every count Unknown, a listed
    ///     item's too; without one an unlisted item counts 0. Near misses: treating a missing item as 0 always (True
    ///     beside the leveled list), or deciding a listed item beside a leveled list (True for == 3).
    /// </summary>
    [Fact]
    public void Leveled_inventory_leaves_count_unknown()
    {
        var state = State(BethesdaGame.Oblivion);
        var none = Make(BethesdaGame.Oblivion, "GetItemCount", "==", 0, Item + 1);
        Assert.Equal(ConditionTruth.Unknown,
            OblivionNewGameConditionRules.Instance.Evaluate(none, state, LeveledSpeaker).Truth);
        Assert.Equal(ConditionTruth.True,
            OblivionNewGameConditionRules.Instance.Evaluate(none, state, Speaker).Truth);
        var listed = Make(BethesdaGame.Oblivion, "GetItemCount", "==", 1, LeveledList);
        Assert.Equal(ConditionTruth.Unknown,
            OblivionNewGameConditionRules.Instance.Evaluate(listed, state, LeveledSpeaker).Truth);
    }

    /// <summary>
    ///     The speaker a rule judges is the one the data establishes: a lone GetIsID group on the Subject, read
    ///     positively. A GetIsID on the Target, one inside an OR group, two lone groups naming different actors, or a
    ///     negative one establish nothing. Near misses: the parser's first positive GetIsID (the Target's 0x7, or A of
    ///     "A or B") would be judged.
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Oblivion)]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    public void Only_a_lone_subject_getisid_establishes_the_speaker(BethesdaGame game)
    {
        var rules = NewGameConditionRules.For(game)!;
        Assert.Equal(Speaker, rules.EstablishedSpeaker(Info([Make(game, "GetIsID", "==", 1, Speaker)])));
        Assert.Null(rules.EstablishedSpeaker(Info([Make(game, "GetIsID", "==", 1, 0x7, flags: 0x02)])));
        Assert.Null(rules.EstablishedSpeaker(Info(
            [Make(game, "GetIsID", "==", 1, Speaker, flags: 0x01), Make(game, "GetIsID", "==", 1, BareSpeaker)])));
        Assert.Null(rules.EstablishedSpeaker(Info(
            [Make(game, "GetIsID", "==", 1, Speaker), Make(game, "GetIsID", "==", 1, BareSpeaker)])));
        Assert.Null(rules.EstablishedSpeaker(Info([Make(game, "GetIsID", "==", 0, Speaker)])));
        Assert.Null(rules.EstablishedSpeaker(new DialogueRecord { SpeakerFormId = Speaker }));
    }

    /// <summary>
    ///     Fallout 3 and New Vegas: the record-local speaker is the ANAM when no GetIsID condition names it (the parser
    ///     fills it with ANAM, else with the first positive Subject GetIsID); a local speaker that a GetIsID inside an
    ///     OR group names establishes nothing. Oblivion stores no ANAM: its local attribution is never read. Near miss:
    ///     reading the local speaker whatever its source (Speaker would be judged in the OR case).
    /// </summary>
    [Fact]
    public void Fallout_anam_establishes_the_speaker()
    {
        foreach (var game in new[] { BethesdaGame.Fallout3, BethesdaGame.FalloutNewVegas })
        {
            var rules = NewGameConditionRules.For(game)!;
            var anam = new DialogueRecord
            {
                LocalAttribution = new DialogueLocalAttribution { SpeakerFormId = Speaker },
                Conditions = [Make(game, "GetInFaction", "==", 1, Faction)]
            };
            Assert.Equal(Speaker, rules.EstablishedSpeaker(anam));
            var fromOr = anam with
            {
                Conditions =
                [
                    Make(game, "GetIsID", "==", 1, Speaker, flags: 0x01),
                    Make(game, "GetIsID", "==", 1, BareSpeaker)
                ]
            };
            Assert.Null(rules.EstablishedSpeaker(fromOr));
        }

        Assert.Null(OblivionNewGameConditionRules.Instance.EstablishedSpeaker(new DialogueRecord
        {
            LocalAttribution = new DialogueLocalAttribution { SpeakerFormId = Speaker }
        }));
    }

    /// <summary>
    ///     The quest a rule gates on: Oblivion's QSTI as the extractor reads it; Fallout 3's and New Vegas's
    ///     record-local quest when the record carries a local attribution (the EditorID-convention quest the parser
    ///     adds later is never used). Near miss: Fallout's propagated QuestFormId (0x101 here).
    /// </summary>
    [Fact]
    public void Response_quest_is_the_stored_one()
    {
        var info = new DialogueRecord
        {
            QuestFormId = StoppedQuest,
            LocalAttribution = new DialogueLocalAttribution { QuestFormId = RunningQuest }
        };
        Assert.Equal(RunningQuest, NewVegasNewGameConditionRules.Instance.ResponseQuest(info));
        Assert.Equal(RunningQuest, Fallout3NewGameConditionRules.Instance.ResponseQuest(info));
        Assert.Equal(StoppedQuest, OblivionNewGameConditionRules.Instance.ResponseQuest(info));
        Assert.Equal(StoppedQuest,
            NewVegasNewGameConditionRules.Instance.ResponseQuest(new DialogueRecord { QuestFormId = StoppedQuest }));
        var state = State(BethesdaGame.FalloutNewVegas);
        Assert.True(NewVegasNewGameConditionRules.Instance.QuestRuns(RunningQuest, state));
        Assert.False(NewVegasNewGameConditionRules.Instance.QuestRuns(StoppedQuest, state));
        Assert.Null(NewVegasNewGameConditionRules.Instance.QuestRuns(MissingQuest, state));
    }

    private static DialogueRecord Info(DialogueCondition[] conditions) => new() { Conditions = [.. conditions] };

    /// <summary>
    ///     Only Oblivion, Fallout 3 and New Vegas have rules, each its own. Near miss: a family switch giving Skyrim
    ///     New Vegas's rules, or one class shared by Fallout 3 and New Vegas.
    /// </summary>
    [Fact]
    public void Only_three_games_have_rules()
    {
        Assert.Same(OblivionNewGameConditionRules.Instance, NewGameConditionRules.For(BethesdaGame.Oblivion));
        Assert.Same(Fallout3NewGameConditionRules.Instance, NewGameConditionRules.For(BethesdaGame.Fallout3));
        Assert.Same(NewVegasNewGameConditionRules.Instance,
            NewGameConditionRules.For(BethesdaGame.FalloutNewVegas));
        Assert.Equal(BethesdaGame.Fallout3, Fallout3NewGameConditionRules.Instance.Game);
        Assert.Equal(BethesdaGame.FalloutNewVegas, NewVegasNewGameConditionRules.Instance.Game);
        foreach (var game in new[]
                 {
                     BethesdaGame.Morrowind, BethesdaGame.Skyrim, BethesdaGame.Fallout4, BethesdaGame.Fallout76,
                     BethesdaGame.Starfield, BethesdaGame.Unknown
                 })
        {
            Assert.Null(NewGameConditionRules.For(game));
        }
    }

    /// <summary>
    ///     Each game names its functions through its own table: the index New Vegas's table names GetQuestCompleted
    ///     is not GetQuestCompleted in Oblivion's, so New Vegas decides it and Oblivion leaves it Unknown. Near miss:
    ///     one shared name table (Oblivion would decide it too).
    /// </summary>
    [Fact]
    public void Each_game_reads_its_own_table()
    {
        var index = Indices["GetQuestCompleted"];
        Assert.Equal("GetQuestCompleted", ConditionFunctionTable.For(BethesdaGame.FalloutNewVegas).GetName(index));
        Assert.NotEqual("GetQuestCompleted", ConditionFunctionTable.For(BethesdaGame.Oblivion).GetName(index));
        var condition = new DialogueCondition { Type = 0x00, FunctionIndex = index, Parameter1 = RunningQuest };
        Assert.Equal(ConditionTruth.True, NewVegasNewGameConditionRules.Instance
            .Evaluate(condition, State(BethesdaGame.FalloutNewVegas), null).Truth);
        Assert.Equal(ConditionTruth.Unknown, OblivionNewGameConditionRules.Instance
            .Evaluate(condition, State(BethesdaGame.Oblivion), null).Truth);
    }

    /// <summary>A CTDA with the operator in type bits 5 to 7 ("?" is 6, which no game defines).</summary>
    internal static DialogueCondition Make(BethesdaGame game, string function, string comparisonOperator,
        float value, uint parameter1 = 0, uint parameter2 = 0, byte flags = 0)
    {
        var operatorBits = comparisonOperator switch
        {
            "==" => 0,
            "!=" => 1,
            ">" => 2,
            ">=" => 3,
            "<" => 4,
            "<=" => 5,
            "?" => 6,
            _ => throw new ArgumentOutOfRangeException(nameof(comparisonOperator))
        };
        return new DialogueCondition
        {
            Type = (byte)((operatorBits << 5) | flags),
            ComparisonValue = value,
            FunctionIndex = Index(game, function),
            Parameter1 = parameter1,
            Parameter2 = parameter2
        };
    }

    /// <summary>The function's index, checked by name against the game's own condition table first.</summary>
    internal static ushort Index(BethesdaGame game, string function)
    {
        var index = Indices[function];
        Assert.Equal(function, ConditionFunctionTable.For(game).GetName(index));
        return index;
    }

    private static NewGameState State(BethesdaGame game) => new()
    {
        Game = game,
        Facts = Facts(new Dictionary<uint, float> { [Global3] = 3, [Global5] = 5 })
    };

    private static LoadOrderStartFacts Facts(Dictionary<uint, float> globals)
    {
        var none = new Dictionary<uint, sbyte>();

        // Use Factions from a template whose chain ends in a leveled list (ACTOR-TEMPLATE-FLAGS): no record answers.
        var templated = new ActorTemplateSources(0x0004, LeveledList, ActorGroupSource.Own,
            new ActorGroupSource("LeveledTemplate", null), ActorGroupSource.Own);
        var actors = new Dictionary<uint, ActorStartFacts>
        {
            [Speaker] = new(false, new Dictionary<uint, sbyte> { [Faction] = 2 }, Race, Class, Voice, true,
                new Dictionary<uint, int> { [Item] = 3 }, ActorTemplateSources.None),
            [TemplatedSpeaker] = new(false, new Dictionary<uint, sbyte> { [Faction] = 1 }, Race, Class, Voice, true,
                new Dictionary<uint, int>(), templated),
            [LeveledSpeaker] = new(false, none, Race, Class, Voice, false,
                new Dictionary<uint, int> { [LeveledList] = 1 }, ActorTemplateSources.None),
            [BareSpeaker] = new(false, none, null, null, null, false, new Dictionary<uint, int>(),
                ActorTemplateSources.None),
            [Creature] = new(true, none, null, null, null, false, new Dictionary<uint, int>(),
                ActorTemplateSources.None)
        };
        return new LoadOrderStartFacts(
            new Dictionary<uint, byte> { [RunningQuest] = 0x01, [StoppedQuest] = 0x00 },
            new Dictionary<uint, IReadOnlyList<DialogueCondition>>(),
            globals,
            actors,
            new HashSet<uint> { LeveledList });
    }
}
