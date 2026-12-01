using System.Globalization;
using BethesdaMultitool.CLI.Commands.Dialogue;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Localization;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Battlespire;

/// <summary>
///     The Steam install's conversations in the Dialogue tab (BS-TALK-VIEW-2, BattlespireDialogueView) against figures
///     measured before the code: the conversations, starts and steps BattlespireTalkRetailTests pins (BS-TALK-VIEW's
///     m4), and the defects the read names (docs/formats/battlespire-game-exe-talk-20261201.md 5, 6.3, 6.4): SK2A11's
///     replies lost to a line break, KA1A71's two, MA6B61's step that never finishes drawing, VM3B's 11-20 start whose
///     code no line holds. Each is checked as the tab shows it: a node, a row's note, a Details row.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class BattlespireDialogueViewRetailTests
{
    private static readonly IStringCatalog Strings = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));

    private const string HangNote =
        "The game never finishes drawing this step: the line above it is empty, so its walk for replies returns to " +
        "this line forever.";

    private static readonly string[] SkPartTwo = ["SK2A1A", "SK2A1B", "SK2A1C", "SK2A1D"];

    private static readonly string[] JournalReplies = ["CV1A2C", "CV1A2D"];

    /// <summary>
    ///     One quest node per conversation (75), 634 start rows, 795 step topics (m4); SK1's male conversation is
    ///     "Scamp Oathkin (SK1...)" with 14 start rows (BattlespireTalkRetailTests' Sk1Starts). Near misses: a node per
    ///     prefix (72), the status and missing starts left out of the start lists.
    /// </summary>
    [Fact]
    public async Task Steam_EachConversationIsANode()
    {
        var view = await ReadAsync();
        var sk1 = view.Talkers.Single(static talker => talker.Conversation.CheckName == "SK1M.TXT");

        Assert.Equal(75, view.Counts.Conversations);
        Assert.Equal(75, view.Tree.QuestTrees.Count);
        Assert.Equal(634, view.Counts.Starts);
        Assert.Equal(795, view.Counts.Steps);
        Assert.StartsWith("Scamp Oathkin (SK1", sk1.DisplayName, StringComparison.Ordinal);
        Assert.Equal(14, view.Tree.QuestTrees[sk1.QuestFormId].Topics[0].InfoChain.Count);
    }

    /// <summary>
    ///     The defects as the tab shows them: SK2A11 offers SK2A1A to SK2A1D and its Details name SK2A1E to SK2A1J as never
    ///     offered (SK2A1D's GoTo cell holds line breaks: read 6.3); KA1A71's Details name KA1A7A and KA1A7B; MA6B61's
    ///     row notes the drawing that never ends; VM3's start list holds the 11-20 row whose code no line holds. Near
    ///     misses: the spreadsheet's eleven replies for SK2A11, no note on MA6B61.
    /// </summary>
    [Fact]
    public async Task Steam_TheDefectsShowAsTheGameBehaves()
    {
        var view = await ReadAsync();

        var sk2 = Step(view, "SK2", "SK2A11");
        Assert.Equal(SkPartTwo, sk2.InfoChain[0].ChoiceTopics.Select(static topic => topic.Topic!.EditorId));
        var sk2Lost = Lost(sk2);
        Assert.StartsWith("SK2A1E, ", sk2Lost, StringComparison.Ordinal);
        Assert.Contains("SK2A1J", sk2Lost, StringComparison.Ordinal);
        Assert.StartsWith("KA1A7A, KA1A7B: ", Lost(Step(view, "KA1", "KA1A71")), StringComparison.Ordinal);
        Assert.Equal(HangNote, Step(view, "MA6", "MA6B61").InfoChain[0].Info.Classic!.Note(Strings));
        var vm3 = view.Talkers.Where(static talker => talker.Prefix == "VM3")
            .SelectMany(talker => view.Tree.QuestTrees[talker.QuestFormId].Topics[0].InfoChain);
        Assert.Contains(vm3, row => row.Info.Classic!.Note(Strings) ==
                                    "No line of the table holds VM3A22: the game's search runs past the end of the table.");
    }

    /// <summary>
    ///     The 11 flags nothing writes read 0 (read 7.3, "so they are always false"): CV1A2C and CV1A2D (&amp;Journal AND
    ///     PCFemale / PCMale, read 7.2: "stay hidden anyway") are never shown and say Journal is why; the DT3M and DT3F
    ///     talkcheck lines that test Talchelm... are never chosen and say so. Near misses: "When: Journal is set",
    ///     "TalchelmDone is set".
    /// </summary>
    [Fact]
    public async Task Steam_AFlagNothingSetsIsNeverTrue()
    {
        var view = await ReadAsync();

        foreach (var code in JournalReplies)
        {
            var (reply, row) = Offer(view, "CV1", code);
            var words = ClassicDialogueTopic.ChoiceWordsOf(reply, row, Strings);
            Assert.StartsWith("Never shown (nothing sets Journal)", words, StringComparison.Ordinal);
        }

        var dt3 = BattlespireDialogueRoute.Tree(view, null, "DT3", Strings, out var error);
        Assert.Null(error);
        Assert.Contains(view.Talkers, static talker => talker.Conversation.CheckName == "DT3M.TXT");
        Assert.Contains(view.Talkers, static talker => talker.Conversation.CheckName == "DT3F.TXT");
        var never = dt3.Count(static line => line.Contains("never (nothing sets Talchelm", StringComparison.Ordinal));
        Assert.True(never >= 2, $"{never} DT3 start rows say nothing sets a Talchelm flag");
        Assert.DoesNotContain(dt3, static line => line.Contains("Talchelm", StringComparison.Ordinal) &&
                                                  line.Contains(" is set", StringComparison.Ordinal));
    }

    private static (TopicDialogueNode Reply, InfoDialogueNode Row) Offer(BattlespireDialogueView view, string prefix,
        string code)
    {
        var row = view.Talkers.Where(talker => talker.Prefix == prefix)
            .SelectMany(talker => view.Tree.QuestTrees[talker.QuestFormId].Topics.Skip(1))
            .SelectMany(static topic => topic.InfoChain)
            .First(row => row.ChoiceTopics.Any(topic => topic.Topic!.EditorId == code));
        return (row.ChoiceTopics.First(topic => topic.Topic!.EditorId == code), row);
    }

    private static TopicDialogueNode Step(BattlespireDialogueView view, string prefix, string code)
    {
        return view.Talkers.Where(talker => talker.Prefix == prefix)
            .SelectMany(talker => view.Tree.QuestTrees[talker.QuestFormId].Topics)
            .First(topic => string.Equals(topic.Topic!.EditorId, code, StringComparison.OrdinalIgnoreCase));
    }

    private static string Lost(TopicDialogueNode step)
    {
        var rows = DialogueRecordDetailBuilder.BuildRecordDetailRows(step.InfoChain[0].Info, null, _ => "", _ => "");
        return Assert.Single(rows, static row => row.Label == "Never offered").Value ?? "";
    }

    private static async Task<BattlespireDialogueView> ReadAsync()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var gameData = RealAssetPaths.Classics.Battlespire();
        Assert.SkipWhen(gameData is null, RealAssetPaths.SkipMessage("Battlespire (GAMEDATA)"));
        var cancellationToken = TestContext.Current.CancellationToken;
        return await Task.Run(() =>
        {
            var (texts, levels) = BattlespireTalkInstall.ReadArchives(gameData!, cancellationToken);
            return BattlespireDialogueView.Build(texts, levels, Strings, cancellationToken);
        }, cancellationToken);
    }
}
