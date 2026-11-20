using System.Globalization;
using BethesdaMultitool.Core.EsmView.Dialogue.Rules;
using BethesdaMultitool.Tests.Helpers;
using Xunit;
using TopicDialogueNode = BethesdaMultitool.Core.Formats.Esm.Models.Dialogue.TopicDialogueNode;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue.Rules;

/// <summary>
///     NV-CHOOSE-CORE, retail (RUN_BUCKET_B=1): New Vegas's chooser on the installed FalloutNV.esm against what this
///     package's bounded helper measured on November 19 and 20, 2026 (NV-CHOOSE-CORE/tools/sim.py re-runs this
///     package's walk in Python: out/sim.txt, out/doc_extra.txt; the master 245,650,747 bytes, SHA-256 50991d36...).
///     Each number is a prediction until this runs: the helper read the file, this reads BMT's records.
///     <para>
///         Doc Mitchell's pins freeze a GAP OF BMT, not a fact of the game. In the game the design's results hold:
///         Doc's NPC_ 0x104C0C names a template (TPLT 0xA060F) but his ACBS template flags are 0x0000, so he takes
///         nothing from it; his own factions are 0x15EC58, 0x104C6E and 0x251D8, not vTopsBartenderFaction 0x1672B1,
///         so the entry 0x12954A "Get you a drink?" (VDialogueTops, walk index 106, GetInFaction 0x1672B1 on the
///         Subject) is False for him (NV-CHOOSE-CORE review, q1.py and out/sim_review.txt). BMT's existing condition
///         rules read any template as hiding the actor's facts (LoadOrderStartFactsReader: UsesTemplate =
///         Template is &gt; 0, the ACBS template flags ignored; 529 NPC_ of the master name a template without Use
///         Factions), so 0x12954A is Unknown and every Doc state is Undetermined with 0x12954A first. The correction is
///         its own package, ACTOR-TEMPLATE-FLAGS (it changes marks a person sees today); when it lands these pins flip
///         to the design's results (each test's comment names which).
///     </para>
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class NewVegasDialogueRulesRetailTests
{
    private const uint Greeting = 0x000000C8;
    private const uint DocMitchell = 0x00104C0C;
    private const uint Vcg01 = 0x00104C1C;
    private const uint VendorTopic = 0x001584C4;
    private const uint Vms18 = 0x0010D2C6;
    private const uint Bartender = 0x0011A10B;

    /// <summary>
    ///     Doc Mitchell's GREETING, kind Greeting, speaker Doc (NPC picker), at a new game with VCG01's variable 13
    ///     unstated, 0 and 1. The walk has 5,305 entries (5,300 own, 5 linked); Doc's seven walk at indices 143 to 146
    ///     (VCG01, priority 76) and 1,479 to 1,481 (VFreeformGoodsprings, 55). Near misses: the stored order's first
    ///     match at variable 13 = 1 is 0x107220 and the last match 0x1057E8 (neither is a candidate); at 0 the last
    ///     match is 0x1057E8 (not a candidate; the stored first match 0x107222 equals the read order's, the review's
    ///     note).
    ///     <para>
    ///         Pinned as BMT decides today. When ACTOR-TEMPLATE-FLAGS lands (0x12954A then False for Doc), these flip:
    ///         plain new game Undetermined 0x107222, 0x107223, 0x10558F (MayFallBack false); variable 13 = 0
    ///         Determined 0x107222 (row 143 Says this); variable 13 = 1 Determined 0x10558F (row 145 Says this); and
    ///         the verdict at index 106 Not said. The row strings of the other indices do not change.
    ///     </para>
    /// </summary>
    [Fact]
    public async Task Doc_Mitchells_greeting_at_a_new_game()
    {
        var path = RealAssetPaths.Masters.FalloutNv();
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipUnless(path is not null, RealAssetPaths.SkipMessage("FalloutNV.esm"));

        // Never disposed: RealAssetEsmCache owns the result and shares it across this collection.
        var result = await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken);
        var rules = Assert.IsType<NewVegasDialogueRules>(
            DialogueRuleSet.For(result.Records, DialogueSourceKind.Plugins, true));
        var state = Assert.IsType<NewVegasConversationState>(rules.NewGame(DocMitchell, SpeakerSource.NpcPicker));
        var greeting = new TopicDialogueNode { TopicFormId = Greeting };
        var order = rules.Order(greeting);
        Assert.NotNull(order);

        var plain = rules.Choose(greeting, state, NewVegasWalkKind.Greeting);
        var zero = rules.Choose(greeting, WithVariable13(state, 0), NewVegasWalkKind.Greeting);
        var one = rules.Choose(greeting, WithVariable13(state, 1), NewVegasWalkKind.Greeting);
        Assert.NotNull(plain);
        Assert.NotNull(zero);
        Assert.NotNull(one);
        var report = string.Join(" | ", Describe(plain), Describe(zero), Describe(one));
        TestContext.Current.TestOutputHelper?.WriteLine(report);

        Assert.True(order.Entries.Count == 5_305 && plain.Verdicts.Count == 5_305, report);
        Assert.Equal(5, order.Entries.Count(entry => entry.LinkedFromTopic is not null));
        Assert.True(Describe(plain) == "Undetermined 12954A,107222,107223,10558F fallback False", report);
        Assert.True(Describe(zero) == "Undetermined 12954A,107222 fallback False", report);
        Assert.True(Describe(one) == "Undetermined 12954A,10558F fallback False", report);
        Assert.Equal("143 DependsOnPlay,144 DependsOnPlay,145 DependsOnPlay,146 NotReached," +
                     "1479 NotSaid,1480 NotReached,1481 NotReached", Rows(order, plain));
        Assert.Equal("143 DependsOnPlay,144 NotReached,145 NotReached,146 NotReached," +
                     "1479 NotSaid,1480 NotReached,1481 NotReached", Rows(order, zero));
        Assert.Equal("143 NotSaid,144 NotSaid,145 DependsOnPlay,146 NotReached," +
                     "1479 NotSaid,1480 NotReached,1481 NotReached", Rows(order, one));
        Assert.Equal(0x0012954Au, order.Entries[106].Info.FormId);
        Assert.Equal(RowVerdict.DependsOnPlay, plain.Verdicts[106]);
        Assert.Equal(0x0012954Au, plain.Candidates[0].Info.FormId);
        Assert.DoesNotContain(one.Candidates, entry => entry.Info.FormId is 0x00107220 or 0x001057E8);
        Assert.DoesNotContain(zero.Candidates, entry => entry.Info.FormId == 0x001057E8);
    }

    /// <summary>
    ///     The VMS18 White Glove bartender (0x11A10B) asked "Let me see what you have for sale." (topic 0x1584C4, DIAL
    ///     type 0, reached by TCLT from his three GREETING responses), kind Menu with GREETING stated as the previous
    ///     topic: VMS18 (0x10D2C6) is start-enabled (flags 0x11, priority 51) with no quest conditions, so it runs at
    ///     the state; 0x1584C5 names another speaker (Not said); 0x1584C6 (Random) and 0x1584C7 (Random, Random End)
    ///     form a certain pool of two. Near miss: the stored first match says 0x1584C6 alone.
    /// </summary>
    [Fact]
    public async Task The_vms18_bartenders_random_pool()
    {
        var path = RealAssetPaths.Masters.FalloutNv();
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipUnless(path is not null, RealAssetPaths.SkipMessage("FalloutNV.esm"));

        // Never disposed: RealAssetEsmCache owns the result and shares it across this collection.
        var result = await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken);
        var rules = Assert.IsType<NewVegasDialogueRules>(
            DialogueRuleSet.For(result.Records, DialogueSourceKind.Plugins, true));
        var picked = Assert.IsType<NewVegasConversationState>(rules.NewGame(Bartender, SpeakerSource.ReplySource));
        var state = picked with { PreviousTopic = Greeting, PreviousTopicStated = true };
        Assert.True(state.Quests.IsRunning(Vms18));
        Assert.Empty(state.Quests.Facts.QuestConditions[Vms18]);

        var choice = rules.Choose(new TopicDialogueNode { TopicFormId = VendorTopic }, state,
            NewVegasWalkKind.MenuIn(state));

        Assert.NotNull(choice);
        Assert.True(Describe(choice) == "RandomPool 1584C6,1584C7 fallback False", Describe(choice));
        Assert.Equal("NotSaid,InPool,InPool", string.Join(",", choice.Verdicts));
    }

    /// <summary>
    ///     Rule 5's threshold as BMT's New Vegas load fills it: the typed parse reads every GMST with its EDID and its
    ///     int value (RecordParser and MiscRecordHandler.ParseGameSettings; New Vegas is not schema-primary), so the
    ///     master's iDialogueDummySpeakThisIntOrBelow (GMST 0x179A13) is 3 and the rule set uses it. Near miss: the
    ///     program's own 4 (the GMST not found). That a GMST replaces the program's value is inferred (VERIFY Q10-6).
    /// </summary>
    [Fact]
    public async Task The_intelligence_threshold_is_the_masters_gmst()
    {
        var path = RealAssetPaths.Masters.FalloutNv();
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipUnless(path is not null, RealAssetPaths.SkipMessage("FalloutNV.esm"));

        // Never disposed: RealAssetEsmCache owns the result and shares it across this collection.
        var result = await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken);
        var setting = result.Records.GameSettings.Find(gmst => gmst.EditorId == "iDialogueDummySpeakThisIntOrBelow");
        Assert.NotNull(setting);
        Assert.Equal(0x00179A13u, setting.FormId);
        Assert.Equal(3, setting.IntValue);
        var rules = Assert.IsType<NewVegasDialogueRules>(
            DialogueRuleSet.For(result.Records, DialogueSourceKind.Plugins, true));
        Assert.Equal(3, rules.IntelligenceThreshold);
        Assert.NotEqual(NewVegasDialogueRules.ProgramIntelligenceThreshold, rules.IntelligenceThreshold);
    }

    private static NewVegasConversationState WithVariable13(NewVegasConversationState state, float value)
    {
        var quests = state.Quests with { QuestVariables = state.Quests.QuestVariables.Add((Vcg01, 13), value) };
        return state with { Quests = quests };
    }

    private static string Describe(ResponseChoice choice)
    {
        var entries = choice.Kind is ChoiceKind.Undetermined ? choice.Candidates : choice.Said;
        return string.Format(CultureInfo.InvariantCulture, "{0} {1} fallback {2}", choice.Kind,
            string.Join(",", entries.Select(entry => entry.Info.FormId.ToString("X", CultureInfo.InvariantCulture))),
            choice.MayFallBack);
    }

    /// <summary>Doc's seven rows in walk order: each entry's walk index and its verdict.</summary>
    private static string Rows(WalkOrder order, ResponseChoice choice)
    {
        var doc = new HashSet<uint> { 0x107222, 0x107223, 0x10558F, 0x1057E8, 0x107221, 0x107220, 0x15E13D };
        return string.Join(",", order.Entries
            .Where(entry => doc.Contains(entry.Info.FormId))
            .Select(entry => string.Format(CultureInfo.InvariantCulture, "{0} {1}", entry.Index,
                choice.Verdicts[entry.Index])));
    }
}
