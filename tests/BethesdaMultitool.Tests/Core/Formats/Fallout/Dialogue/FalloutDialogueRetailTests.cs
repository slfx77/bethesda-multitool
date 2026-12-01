using System.Globalization;
using BethesdaMultitool.Core.Formats.Fallout.Dialogue;
using BethesdaMultitool.Core.Formats.Fallout.Scripts;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Localization;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Fallout.Dialogue;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>): the dialogue model over every script of the two original CDs (Sample/Builds),
///     pinned as integers with their populations (DESIGN-F12 R1 to R5 and R7), the speaker index pinned on HANDLERS,
///     and the text of the steps of the design's drawings 2 to 8 and of KILLIAN's Killian01. Every number was measured
///     with the package's Python model of this C# (F12-DIALOGUE-MODEL/tools/model.py, November 20, 2026), which
///     reproduces the design's and its review's counts; every pinned step was checked by hand against the script's
///     statements (F12-DIALOGUE-MODEL/measure/hand).
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class FalloutDialogueRetailTests
{
    private const string Fallout1Cd = @"Builds\Fallout (1997-9-30, PC - Final)";
    private const string Fallout2Cd = @"Builds\Fallout 2 (1998-10-22, PC - Final)";

    private static readonly IStringCatalog Strings = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));

    private static readonly string[] JunkKill = ["JUNKKILL"];

    // A map stem as its archive stores it: Fallout 2's master.dat names arvillag.map in lowercase (build 41b).
    private static readonly string[] ArroyoVillage = ["arvillag"];

    private static readonly string[] AcnagorStart =
    [
        "  Start talk_p_proc",
        "    1a  \"I'm busy, dumb one. Go play someplace else.\"   when Intelligence < 4   [Node012]",
        "          Option \"I go.\" -> Node999   Intelligence 3 or less",
        "    1b  \"Hi, cousin.\"   when Gender is male +2   [Node016]",
        "          Option \"You not sound like usual self.\" -> Node017   Intelligence 3 or less",
        "          Option \"You don't sound like your usual self.\" -> Node017   Intelligence 4+",
        "    1c  \"Hi, cousin.\"   when Gender is not male +2   [Node016]",
        "          Option \"You not sound like usual self.\" -> Node017   Intelligence 3 or less",
        "          Option \"You don't sound like your usual self.\" -> Node017   Intelligence 4+",
        "    1d  floats over the speaker: \"Hello again, cousin. I guess you've noticed that things are really" +
            " falling apart here. Please find the GECK. We are in desperate need!\"   when Gender is male +3  " +
            " [Node015]",
        "    1e  floats over the speaker: \"Hello again, cousin. I guess you've noticed that things are really" +
            " falling apart here. Please find the GECK. We are in desperate need!\"   when Gender is not male +3  " +
            " [Node015]",
        "    1f  \"Welcome home, cousin. Things are getting a little tight around here. Have you found the holy" +
            " Thirteen and the GECK?\"   when Gender is male +4   [Node014]",
        "          Option \"Me not find. Sorry.\" -> Node999   Intelligence 3 or less",
        "          Option \"I'm sorry, Nagor. I'm still looking.\" -> Node999   Intelligence 4+",
        "    1g  \"Welcome home, cousin. Things are getting a little tight around here. Have you found the holy" +
            " Thirteen and the GECK?\"   when Gender is not male +4   [Node014]",
        "          Option \"Me not find. Sorry.\" -> Node999   Intelligence 3 or less",
        "          Option \"I'm sorry, Nagor. I'm still looking.\" -> Node999   Intelligence 4+",
        "    1h  \"Hello cousin... uh, I mean Chosen One. I hope you've found the GECK. I've heard a lot of talk" +
            " about hard times to come.\"   when Gender is male +5   [Node013]",
        "          Option \"Me still look, Nagor.\" -> Node999   Intelligence 3 or less",
        "          Option \"I'm still looking, nephew.\" -> Node999   Intelligence 4+",
        "    1i  \"Hello cousin... uh, I mean Chosen One. I hope you've found the GECK. I've heard a lot of talk" +
            " about hard times to come.\"   when Gender is not male +5   [Node013]",
        "          Option \"Me still look, Nagor.\" -> Node999   Intelligence 3 or less",
        "          Option \"I'm still looking, nephew.\" -> Node999   Intelligence 4+",
        "    1j  floats over the speaker: \"I'm going after Smoke.\"   when GVAR_ARROYO_DOG is 3 +5",
        "    1k  \"Have you found Smoke yet?\"   when GVAR_ARROYO_DOG is 1 +6   [Node005]",
        "          Option \"No, not yet. Where did you say the hunting grounds were?\" -> Node004   Intelligence 4+",
        "          Option \"No, not yet.\" -> Node999   Intelligence 4+",
        "    1l  \"Have you found Smoke yet?\"   when GVAR_ARROYO_DOG is 4 +7   [Node006]",
        "          Option \"No, not yet. I'll be back soon, though.\" -> Node006a   Intelligence 4+",
        "          Option \"I am sorry, but he is dead.\" -> Node006b   Intelligence 4+",
        "    1m  \"You found Smoke! Thanks! Smoke, you're a bad dog!\"   when GVAR_ARROYO_DOG is 2 +8   [Node009]",
        "          Option \"You're welcome. Goodbye.\" -> Node999   Intelligence 4+",
        "    1n  floats over the speaker: \"Thanks again. I hope you have a really fun trip!\"   when" +
            " GVAR_ARROYO_DOG is 5 +9   [Node010]",
        "    1o  floats over the speaker: \"I miss Smoke. Why couldn't you save him? You're the Chosen One.\"  " +
            " when GVAR_ARROYO_DOG is 6 +10   [Node011]",
        "    1p  \"Cousin, am I glad to see you! I need your help.\"   when Gender is male +12   [Node001]",
        "          Option \"Sorry, but I don't have the time.\" -> Node002   Intelligence 4+",
        "          Option \"What do you need help with?\" -> Node003   Intelligence 4+",
        "    1q  \"Cousin, am I glad to see you! I need your help.\"   when Gender is not male +12   [Node001]",
        "          Option \"Sorry, but I don't have the time.\" -> Node002   Intelligence 4+",
        "          Option \"What do you need help with?\" -> Node003   Intelligence 4+"
    ];

    private static readonly string[] AcnagorNode003 =
    [
        "  Node Node003",
        "    1   \"Smoke ran off into the hunting grounds and hasn't come back and now Morlis won't let me go" +
            " find him. She says it's too dangerous and he's just a dog, but I was going to go anyway. But now" +
            " you're here and you could do it and I wouldn't get in trouble.\"",
        "          Option \"Sure. But where are the hunting grounds?\" -> Node003a   Intelligence 4+",
        "          Option \"Sure. I'll find him right now.\" -> Node003b   Intelligence 4+",
        "          Option \"Forget it, I don't have time for this.\" -> Node002   Intelligence 4+"
    ];

    private static readonly string[] AmberAmber6 =
    [
        "  Node Amber6",
        "    1   \"That is better now. We will begin your studies.\"",
        "    2   \"You are an apt learner. May your trials be light. Go in peace.\""
    ];

    private static readonly string[] AcjordanNode003 =
    [
        "  Node Node003",
        "    1   \"This will take a little while.\"",
        "    2   \"You're a swift student -- it looks like you've learned all I can teach you.\"",
        "          Option \"Thanks, Jordan, that's going to help a lot.\" -> Node999   Intelligence 4+"
    ];

    private static readonly string[] AllnoneMerchant01 =
    [
        "  Node Merchant01",
        "    1   \"Great. Here's what I have.\"",
        "    2   \"Thanks. Come again.\"   [Merchant05]"
    ];

    private static readonly string[] CalebDialogMain5 =
    [
        "  Node DialogMain5",
        "    1   \"Yah, I guess. You got the Blades up north, a pretty pathetic herd of people, and the Gun" +
            " Runners a little north and a ways to the east through the DeathClaw Playground.\"",
        "    2   message = script variable 2: #119 \"Also, a ways to the south of here you have the Children of" +
            " the Cathedral, who run a hospital an' a big church. Up a little bit to the north and to the east you" +
            " got the loony Followers of the Apocalypse, who are all peace-types.\" on this path   [DialogMain]",
        "          Option \"You have the look of someone important.\" -> DialogMain1   Intelligence 4+",
        "          Option \"Can you tell me a little about Adytum?\" -> DialogMain2   Intelligence 4+",
        "          Option \"Can you tell me what's going on here in the Boneyard?\" -> DialogMain5   Intelligence" +
            " 4+",
        "          Option \"What's the history behind the Regulators?\" -> DialogMain6   Intelligence 4+   when" +
            " local 5 is 1",
        "          Option \"Tell me more about the Children and the Followers.\" -> DialogMain7   Intelligence 4+ " +
            "  when local 6 is 1",
        "          Option \"Where can I find Zimmerman?\" -> DialogMain8   Intelligence 4+   when GANG_WAR is 0",
        "          Option \"Have a nice day. Thanks.\" -> DialogMainExit   Intelligence 4+",
        "          Option \"Guga gu.\" -> Dumb   Intelligence 3 or less"
    ];

    private static readonly string[] HbethBeth35 =
    [
        "  Node Beth35",
        "    1   No new line",
        "          Option \"Why don't you think it's the Water Merchants?\" -> Beth40   Intelligence 4+   when" +
            " Missing_Caravan_Quest_Status is 1",
        "          Option \"What exactly is a Deathclaw?\" -> Beth46   Intelligence 4+   when HUB_FILLER_29 >= 1",
        "          Option \"Why do you think it was the Brotherhood of Steel?\" -> Beth35a   Intelligence 4+  " +
            " when Missing_Caravan_Quest_Status is 1",
        "          Option \"Thanks, let's get back to the merchants.\" -> Beth24   Intelligence 4+",
        "          Option \"Okay, well I got to go.\" -> BethEnd   Intelligence 4+"
    ];

    private static readonly string[] NcjimmyjNode984 =
    [
        "  Choice Node984",
        "    1   Goes to a procedure chosen at run time: lookup_string_proc(script variable 34)",
        "          candidates, the procedures stored into it by name (41): Node003, Node004, Node005, Node006," +
            " Node007, Node008, Node009, Node010, Node011, Node012, Node013, Node014, Node015, Node016, Node017," +
            " Node018, Node019, Node020, Node021, Node022, Node023, Node024, Node025, Node026, Node027, Node028," +
            " Node029, Node030, Node031, Node032, Node033, Node036, Node037, Node038, Node039, Node040, Node041," +
            " Node042, Node043, Node044, Node045"
    ];

    private static readonly string[] NcjimmyjNode007 =
    [
        "  Node Node007",
        "    1   Message 290 or 291, by a condition: \"Knew you'd be back, knew it! Didn't Jagged Jimmy J say" +
            " that be the WAY? Keep 'em happy, and they'll never let you down. So my pilot friend\u2026what can Jagged" +
            " Jimmy J can do for you today?\" / \"Well, well, if it ain't my pilot \"friend\"\u2026you comin' back round" +
            " cause you NEED something from Jagged Jimmy?\"",
        "          Option \"Um...Me forgot what me goin' to say. Me go\" -> Node990   Intelligence 3 or less",
        "          Option \"Me forgot! Me finally had a thought and Me forgot!\" + [obj_name(dude_obj)] + \"KILL" +
            " YOU\" -> Node998   Intelligence 3 or less",
        "          Option \"We trad stuf? Me LIKE stuf\" -> Node989   Intelligence 3 or less",
        "          Option \"You got Jet? Well then, let's deal\u2026.friend.\" -> Node989   Intelligence 4+",
        "          Option \"How you get that scar, Jimmy?\" -> Node988   Intelligence 4+   when a computed" +
            " condition",
        "          Option \"Where do you get your Jet, Jimmy?\" -> Node987   Intelligence 4+",
        "          Option \"You know who gave that Wright kid the Jet that killed him?\" -> Node986   Intelligence" +
            " 4+   when GVAR_NEW_RENO_WRIGHT_MYSTERY is 1",
        "          Option \"You said before your Jet was the \"safest.\" There isn't any bad Jet floating around," +
            " is there?\" -> Node985   Intelligence 6+   when GVAR_NEW_RENO_WRIGHT_MYSTERY is 1",
        "          Option \"Nothing today, thanks, Jimmy.\" -> Node999   Intelligence 4+"
    ];

    private static readonly string[] BarracusBarracus03 =
    [
        "  Node Barracus03",
        "    1   list 397, message 117",
        "          Option list 397, message 104 -> BarracusEnd"
    ];

    private static readonly string[] KillianKillian01 =
    [
        "  Node Killian01",
        "    1a  \"Welcome to Junktown, stranger. What can I help you with?\"   when Gender is male +1",
        "          Option \"Who are you?\" -> Killian02   Intelligence 4+   when local 4 is 0",
        "          Option \"How about telling me a bit about this town?\" -> Killian11   Intelligence 5+",
        "          Option \"Do you own this store?\" -> Killian22   Intelligence 5+",
        "          Option \"I want to buy something.\" -> Killian21   Intelligence 4+",
        "          Option \"What's there to do around here?\" -> Killian13   Intelligence 5+",
        "          Option \"What do you know about this Gizmo character?\" -> Killian88   Intelligence 4+   when" +
            " HIRED_BY_GIZMO is 1 +2",
        "          Option \"What do I have to do to help you get rid of Gizmo?\" -> Killian23   Intelligence 5+  " +
            " when HIRED_BY_KILLIAN is 1 +2",
        "          Option \"I'd better go.\" -> Killianx   Intelligence 4+",
        "          Option \"Nu-uhh?\" -> Killian0a   Intelligence 3 or less",
        "    1b  \"Hello, darlin'. What can I get ya?\"   when Gender is not male +1",
        "          Option \"Who are you?\" -> Killian02   Intelligence 4+   when local 4 is 0",
        "          Option \"How about telling me a bit about this town?\" -> Killian11   Intelligence 5+",
        "          Option \"Do you own this store?\" -> Killian22   Intelligence 5+",
        "          Option \"I want to buy something.\" -> Killian21   Intelligence 4+",
        "          Option \"What's there to do around here?\" -> Killian13   Intelligence 5+",
        "          Option \"What do you know about this Gizmo character?\" -> Killian88   Intelligence 4+   when" +
            " HIRED_BY_GIZMO is 1 +2",
        "          Option \"What do I have to do to help you get rid of Gizmo?\" -> Killian23   Intelligence 5+  " +
            " when HIRED_BY_KILLIAN is 1 +2",
        "          Option \"I'd better go.\" -> Killianx   Intelligence 4+",
        "          Option \"Nu-uhh?\" -> Killian0a   Intelligence 3 or less",
        "    1c  \"What do you want?\"   when local 1 is 1 +1",
        "          Option \"Who are you?\" -> Killian02   Intelligence 4+   when local 4 is 0",
        "          Option \"How about telling me a bit about this town?\" -> Killian11   Intelligence 5+",
        "          Option \"Do you own this store?\" -> Killian22   Intelligence 5+",
        "          Option \"I want to buy something.\" -> Killian21   Intelligence 4+",
        "          Option \"What's there to do around here?\" -> Killian13   Intelligence 5+",
        "          Option \"What do you know about this Gizmo character?\" -> Killian88   Intelligence 4+   when" +
            " HIRED_BY_GIZMO is 1 +2",
        "          Option \"What do I have to do to help you get rid of Gizmo?\" -> Killian23   Intelligence 5+  " +
            " when HIRED_BY_KILLIAN is 1 +2",
        "          Option \"I'd better go.\" -> Killianx   Intelligence 4+",
        "          Option \"Nu-uhh?\" -> Killian0a   Intelligence 3 or less",
        "    1d  \"Can I help you?\"   when local 1 is not 1 +1",
        "          Option \"Who are you?\" -> Killian02   Intelligence 4+   when local 4 is 0",
        "          Option \"How about telling me a bit about this town?\" -> Killian11   Intelligence 5+",
        "          Option \"Do you own this store?\" -> Killian22   Intelligence 5+",
        "          Option \"I want to buy something.\" -> Killian21   Intelligence 4+",
        "          Option \"What's there to do around here?\" -> Killian13   Intelligence 5+",
        "          Option \"What do you know about this Gizmo character?\" -> Killian88   Intelligence 4+   when" +
            " HIRED_BY_GIZMO is 1 +2",
        "          Option \"What do I have to do to help you get rid of Gizmo?\" -> Killian23   Intelligence 5+  " +
            " when HIRED_BY_KILLIAN is 1 +2",
        "          Option \"I'd better go.\" -> Killianx   Intelligence 4+",
        "          Option \"Nu-uhh?\" -> Killian0a   Intelligence 3 or less"
    ];

    private static readonly string[] BosloriBoslori18 =
    [
        "  Node boslori18",
        "    1a  \"Okay, here goes nothing . . . Just kidding. We can start right away. (She gases you and you" +
            " slowly slip away.)\"   when a computed condition",
        "    2   \"So how are we feeling? (You can already tell the difference.) You're quite a talkative person" +
            " in your sleep. You're free to go! Good day.\"   when a computed condition",
        "    1b  One of messages 147 to 149: \"I'm sorry I can't help you if you don't have the money.\" / \"I'm" +
            " sorry, but you are an outsider. After you're in the Brotherhood for ten years or so I'll be able to do" +
            " the operation for free, but we have expenses and you're not a regular working member of the" +
            " Brotherhood, yet.\" / \"Let me know when you have the funds.\"   when a computed condition   [boslori16]"
    ];

    [Theory]
    [InlineData("fallout1-cd", 952, 283, 283, 273, 10, 5_811, 637)]
    [InlineData("fallout2-cd", 1_443, 601, 468, 381, 87, 9_544, 584)]
    public void ReachAndConversationsAreTheModels(
        string build, int scripts, int withCalls, int reached, int listed, int unlisted, int nodes, int notReached)
    {
        // R1 and R2: a conversation only where a reply or option is reached from start or a handler (M4). Near miss:
        // the review's "every script with a call" counts 601 on the 1998 CD, 133 of them with nothing reached.
        var statistics = Census(build);

        Assert.Equal(scripts, statistics.Scripts);
        Assert.Equal(0, statistics.Unread);
        Assert.Equal((withCalls, reached, listed, unlisted), (statistics.WithReplyOrOption,
            statistics.WithConversation, statistics.Listed, statistics.Unlisted));
        Assert.Equal((nodes, notReached), (statistics.ProceduresWithLine, statistics.NotReached));
    }

    [Theory]
    [InlineData("fallout1-cd", 6_209, 4_988, 926, 295, 120, 193)]
    [InlineData("fallout2-cd", 11_067, 8_593, 2_300, 174, 79, 97)]
    public void MomentsAreTheModels(
        string build, int withLine, int oneLine, int alternatives, int sequences, int ownLines, int calledLines)
    {
        // R3, over the steps and the option targets (the design's population). Near miss: every two lines of a step
        // taken for alternatives leaves no sequence (M1).
        var statistics = Census(build);

        Assert.Equal((withLine, oneLine, alternatives, sequences), (statistics.StepsWithLine, statistics.OneLine,
            statistics.Alternatives, statistics.Sequences));
        Assert.Equal((ownLines, calledLines), (statistics.SequencesOfOwnLines, statistics.SequencesWithCalledLine));
    }

    [Theory]
    [InlineData("fallout1-cd", 8_617, 6_967, 22, 0, 0, 6, 1_622)]
    [InlineData("fallout2-cd", 24_271, 16_687, 13, 76, 11, 60, 7_435)]
    public void OptionsLeadWhereTheModelSays(
        string build, int options, int toLine, int noNewLine, int runTime, int runTimeScripts, int floatOnly,
        int nothing)
    {
        // R4 (M3, M6): the options of reached procedures by what their target's step holds.
        var statistics = Census(build);

        Assert.Equal((options, toLine, noNewLine), (statistics.ReachedOptions, statistics.ToLine,
            statistics.ToNoNewLine));
        Assert.Equal((runTime, runTimeScripts, floatOnly, nothing), (statistics.ToRunTimeCall,
            statistics.RunTimeScripts, statistics.ToFloatOnly, statistics.ToNothing));
        Assert.Equal(0, statistics.WithoutTarget);
    }

    [Theory]
    [InlineData("fallout1-cd", 1_118, 1_075, 9, 34, 2_774, 161)]
    [InlineData("fallout2-cd", 3_774, 3_184, 166, 424, 17_015, 290)]
    public void FloatsAreSaidByTheObjectTheyNameAndMessageWindowLinesByNoOne(
        string build, int floats, int speaker, int player, int other, int window, int floatsOnly)
    {
        // R5 (M7). Near miss: every float labeled the speaker's (590 wrong on the 1998 CD).
        var statistics = Census(build);

        Assert.Equal((floats, speaker, player, other), (statistics.Floats, statistics.FloatsOverSpeaker,
            statistics.FloatsOverPlayer, statistics.FloatsOverOther));
        Assert.Equal((window, floatsOnly), (statistics.MessageWindowLines, statistics.FloatsWithoutConversation));
    }

    [Theory]
    [InlineData("fallout1-cd", 14_057, 13_948, 5_772, 5_901)]
    [InlineData("fallout2-cd", 28_098, 28_047, 9_728, 9_731)]
    public void TheListRuleFindsTheTextsUnderLineNMinusOne(
        string build, int pairs, int minusOne, int same, int minusTwo)
    {
        // R7: the constant (list, message) pairs of LISTED scripts; the text exists under line n - 1 for all but a
        // few. Near misses: line n and line n - 2.
        var (game, root) = Resolve(build);
        using var install = FalloutScriptInstall.Open(game, root);
        var list = install.List!;
        int count = 0, underMinusOne = 0, underSame = 0, underMinusTwo = 0;
        foreach (var source in install.ListScripts(TestContext.Current.CancellationToken))
        {
            if (!list.IsListed(source.Stem) || !install.TryReadScript(source, out var file, out _))
            {
                continue;
            }

            foreach (var pair in ConstantPairs(file))
            {
                count++;
                underMinusOne += HasText(install, list, pair.List - 1, pair.Number) ? 1 : 0;
                underSame += HasText(install, list, pair.List, pair.Number) ? 1 : 0;
                underMinusTwo += HasText(install, list, pair.List - 2, pair.Number) ? 1 : 0;
            }
        }

        Assert.Equal((pairs, minusOne, same, minusTwo), (count, underMinusOne, underSame, underMinusTwo));
    }

    [Theory]
    [InlineData("fallout1-cd", 72, 2_146, 1_033, 807, 535)]
    [InlineData("fallout2-cd", 155, 4_319, 2_324, 2_296, 1_628)]
    public void TheSpeakerIndexIsPinnedOnHandlers(
        string build, int maps, int records, int critterRecords, int zeroBased, int oneBased)
    {
        // S6: a critter's map script record names a script with talk_p_proc or critter_p_proc when its program word
        // is read as a 0-based SCRIPTS.LST line; the 1-based near miss names far fewer. Never pinned on "the script
        // speaks", which favors the wrong base.
        var (game, root) = Resolve(build);
        var index = FalloutCarrierIndex.Build(game, root, TestContext.Current.CancellationToken);
        using var install = FalloutScriptInstall.Open(game, root);
        var list = install.List!;
        var handlers = new Dictionary<int, bool>();
        var critters = index.Records.Where(r => r.Type == FalloutMapScriptRecord.CritterType).ToList();

        Assert.Equal((maps, 0, records), (index.MapCount, index.UnreadMaps, index.Records.Count));
        Assert.Equal(critterRecords, critters.Count);
        Assert.Equal(zeroBased, critters.Count(r => SpeaksOrActs(install, list, r.Line, handlers)));
        Assert.Equal(oneBased, critters.Count(r => SpeaksOrActs(install, list, r.Line - 1, handlers)));
        TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{build}: placed objects whose +68 word and script record differ: {index.Mismatches}"));
    }

    [Fact]
    public void KillianIsCarriedByKillianDarkwaterAndPlacedInJunkKill()
    {
        // The speaker's label is the first carrier's name, the prototype's own word first (drawing 10:
        // 00000079.PRO, Killian Darkwater). Map variables are named from the maps that place the script.
        var (game, root) = Resolve("fallout1-cd");
        var index = FalloutCarrierIndex.Build(game, root, TestContext.Current.CancellationToken);
        using var install = FalloutScriptInstall.Open(game, root);
        var lines = install.List!.LinesOf("KILLIAN").Select(entry => entry.Line).ToList();

        Assert.Equal("Killian Darkwater", index.LabelOf(lines));
        Assert.Equal(FalloutCarrierKind.Prototype, index.CarriersOf(lines)[0].Kind);
        Assert.Equal(JunkKill, index.MapsOf(lines));
    }

    [Fact]
    public void NagorIsPlacedInTheArroyoVillage()
    {
        var (game, root) = Resolve("fallout2-cd");
        var index = FalloutCarrierIndex.Build(game, root, TestContext.Current.CancellationToken);
        using var install = FalloutScriptInstall.Open(game, root);
        var lines = install.List!.LinesOf("ACNAGOR").Select(entry => entry.Line).ToList();

        Assert.Equal(ArroyoVillage, index.MapsOf(lines));
    }

    [Theory]
    [InlineData("fallout2-cd", "ACNAGOR", "talk_p_proc", nameof(AcnagorStart))]
    [InlineData("fallout2-cd", "ACNAGOR", "Node003", nameof(AcnagorNode003))]
    [InlineData("fallout1-cd", "AMBER", "Amber6", nameof(AmberAmber6))]
    [InlineData("fallout2-cd", "ACJORDAN", "Node003", nameof(AcjordanNode003))]
    [InlineData("fallout1-cd", "ALLNONE", "Merchant01", nameof(AllnoneMerchant01))]
    [InlineData("fallout1-cd", "CALEB", "DialogMain5", nameof(CalebDialogMain5))]
    [InlineData("fallout1-cd", "HBETH", "Beth35", nameof(HbethBeth35))]
    [InlineData("fallout2-cd", "NCJIMMYJ", "Node984", nameof(NcjimmyjNode984))]
    [InlineData("fallout2-cd", "NCJIMMYJ", "Node007", nameof(NcjimmyjNode007))]
    [InlineData("fallout2-cd", "BARRACUS", "Barracus03", nameof(BarracusBarracus03))]
    [InlineData("fallout1-cd", "KILLIAN", "Killian01", nameof(KillianKillian01))]
    [InlineData("fallout1-cd", "BOSLORI", "boslori18", nameof(BosloriBoslori18))]
    public void TheDrawingsStepsReadAsPinned(string build, string stem, string procedure, string pinned)
    {
        // Drawings 2 to 8 and drawing 1's Killian01 (1a to 1d, nine options each), as the model wrote them and as
        // each was checked against its script's statements. Near misses each step names: a sequence (AMBER, ACJORDAN),
        // a called node's line (ALLNONE), a stored message (CALEB), options with no line (HBETH), a run-time target
        // (NCJIMMYJ), an unlisted script's list and number (BARRACUS), target and reaction swapped (every option),
        // an else path's line numbered as following the then path's (BOSLORI.boslori18: 1a, 2, 1b, never 2b).
        var (game, root) = Resolve(build);
        var index = FalloutCarrierIndex.Build(game, root, TestContext.Current.CancellationToken);
        using var install = FalloutScriptInstall.Open(game, root);
        var source = install.ListScripts(TestContext.Current.CancellationToken)
            .Single(s => string.Equals(s.Stem, stem, StringComparison.OrdinalIgnoreCase));
        Assert.True(install.TryReadScript(source, out var file, out var error), error);

        var conversation = FalloutConversationReader.Read(file, source.Stem, ContextOf(install, index));
        var step = conversation.Steps.Concat(conversation.ChoiceSteps).Single(s => s.Name == procedure);

        Assert.Equal(Expected(pinned), FalloutDialogueText.WriteStep(step, false, Strings));
    }

    [Fact]
    public void RaulsTimedFloatsStandOutsideEverySteps()
    {
        // CCRAUL's timed_event_p_proc floats over quincy_ptr: a handler with no line is no step, so its floats
        // belong to the script's record (the model: 9 floats of CCRAUL outside its steps).
        var (game, root) = Resolve("fallout2-cd");
        using var install = FalloutScriptInstall.Open(game, root);
        var source = install.ListScripts(TestContext.Current.CancellationToken)
            .Single(s => string.Equals(s.Stem, "CCRAUL", StringComparison.OrdinalIgnoreCase));
        Assert.True(install.TryReadScript(source, out var file, out var error), error);

        var conversation = FalloutConversationReader.Read(file, source.Stem, ContextOf(install, null));

        Assert.Equal(9, conversation.FloatsOutsideSteps);
        Assert.DoesNotContain(conversation.Steps, step => step.Name == "timed_event_p_proc");
    }

    private static FalloutDialogueStatistics Census(string build)
    {
        var (game, root) = Resolve(build);
        using var install = FalloutScriptInstall.Open(game, root);
        var context = ContextOf(install, null);
        var statistics = new FalloutDialogueStatistics();
        foreach (var source in install.ListScripts(TestContext.Current.CancellationToken))
        {
            if (install.TryReadScript(source, out var file, out _))
            {
                statistics.Add(FalloutConversationReader.Read(file, source.Stem, context));
            }
            else
            {
                statistics.AddUnread();
            }
        }

        return statistics;
    }

    private static FalloutConversationContext ContextOf(FalloutScriptInstall install, FalloutCarrierIndex? index)
    {
        Func<IReadOnlyList<int>, IReadOnlyList<string>>? mapsOf = null;
        if (index is not null)
        {
            mapsOf = index.MapsOf;
        }

        return new FalloutConversationContext
        {
            List = install.List,
            Messages = install.MessagesFor,
            Names = FalloutScriptNames.Read(install.Read),
            MapsOf = mapsOf,
            Strings = Strings
        };
    }

    private static List<(int List, int Number)> ConstantPairs(FalloutScriptFile file)
    {
        var pairs = new List<(int List, int Number)>();
        for (var i = 1; i < file.Procedures.Count; i++)
        {
            if (!FalloutScriptEvents.OwnsBody(file, i))
            {
                continue;
            }

            foreach (var scriptEvent in FalloutScriptEvents.Of(file, file.Procedures[i]))
            {
                if (scriptEvent.Kind is not (FalloutScriptEventKind.Line or FalloutScriptEventKind.Option))
                {
                    continue;
                }

                var shift = scriptEvent.Value == FalloutScriptEvents.IntelligenceOptionValue ? 1 : 0;
                if (FalloutScriptEvents.ArgumentOf(scriptEvent, shift) is { } list && list.TryGetInteger(out var l)
                    && FalloutScriptEvents.ArgumentOf(scriptEvent, shift + 1) is { } number
                    && number.TryGetInteger(out var n))
                {
                    pairs.Add((l, n));
                }
            }
        }

        return pairs;
    }

    private static bool HasText(FalloutScriptInstall install, FalloutScriptList list, int line, int number)
    {
        return line >= 0 && line < list.Entries.Count && list.Entries[line].Stem.Length > 0
               && install.MessagesFor(line + 1)?.Find(number) is not null;
    }

    private static bool SpeaksOrActs(
        FalloutScriptInstall install, FalloutScriptList list, int line, Dictionary<int, bool> known)
    {
        if (line < 0 || line >= list.Entries.Count || list.Entries[line].Stem.Length == 0)
        {
            return false;
        }

        if (!known.TryGetValue(line, out var found))
        {
            var bytes = install.Read(@"SCRIPTS\" + list.Entries[line].Stem + ".INT");
            found = bytes is not null
                    && FalloutScriptFile.TryParse(bytes, list.Entries[line].Stem, install.Game, out var file, out _)
                    && file.Procedures.Any(p => IsTalkOrCritter(p.Name));
            known[line] = found;
        }

        return found;
    }

    private static bool IsTalkOrCritter(string? name)
    {
        return string.Equals(name, "talk_p_proc", StringComparison.OrdinalIgnoreCase)
               || string.Equals(name, "critter_p_proc", StringComparison.OrdinalIgnoreCase);
    }

    private static string[] Expected(string name)
    {
        return name switch
        {
            nameof(AcnagorStart) => AcnagorStart,
            nameof(AcnagorNode003) => AcnagorNode003,
            nameof(AmberAmber6) => AmberAmber6,
            nameof(AcjordanNode003) => AcjordanNode003,
            nameof(AllnoneMerchant01) => AllnoneMerchant01,
            nameof(CalebDialogMain5) => CalebDialogMain5,
            nameof(HbethBeth35) => HbethBeth35,
            nameof(NcjimmyjNode984) => NcjimmyjNode984,
            nameof(NcjimmyjNode007) => NcjimmyjNode007,
            nameof(BarracusBarracus03) => BarracusBarracus03,
            nameof(BosloriBoslori18) => BosloriBoslori18,
            _ => KillianKillian01
        };
    }

    private static (BethesdaGame Game, string Root) Resolve(string build)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.SampleDirectory(build == "fallout1-cd" ? Fallout1Cd : Fallout2Cd);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage(build));
        Assert.True(FalloutScriptInstall.TryLocate(root, out var game, out var located), root);
        return (game, located);
    }
}
