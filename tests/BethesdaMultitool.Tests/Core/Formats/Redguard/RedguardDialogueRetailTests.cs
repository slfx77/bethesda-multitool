using System.Globalization;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Localization;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Redguard;

/// <summary>
/// Installed RGM menus through the Dialogue view and its selected-line speaker. The WAV hashes come from
/// independently wrapping the original RNAV entries' sample bytes, including the demo's three Kotaro lines.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class RedguardDialogueRetailTests
{
    private const string RetailFolder =
        @"Builds\The Elder Scrolls Adventures - Redguard (1998-7-24, PC - Final)\Disc 1 (Install)\extracted";
    private const string DemoFolder =
        @"Builds\The Elder Scrolls Adventures - Redguard (1998-11-25, PC - Demo)\Game\Common_Files";
    private static readonly IStringCatalog English = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));

    [Fact]
    public async Task RetailMenusLeadToPirateAndCoyleLinesFromEnglishRtx()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.SampleDirectory(RetailFolder) ?? RealAssetPaths.Classics.Redguard();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Redguard retail install"));
        var token = TestContext.Current.CancellationToken;
        var view = RedguardDialogueView.Read(root, English, token);
        CheckCounts(view, 45, 150, 915, 4885, 4884, 797, 118);
        using var speaker = new RedguardDialogueSpeaker(root, English, static (_, _, _) => null);

        var menu = Menu(view, "HIDEINT", "PIRATE1", 0x2DD);
        var basil = Answer(menu, "?bas", "BASIL", 0x333F75FB, 0);
        Assert.Equal(2, basil.InfoChain.Count);
        await CheckLine(view, speaker, basil, 0, "9nnc", "Cyrus", 0x3C1, 0x33A8F711, "ENGLISH.RTX",
            "fdd21f80ca0813b37b36c68b80b6aa6cfbccbdf9f54a71246fd4391166d90ee6", token);
        await CheckLine(view, speaker, basil, 1, "9nna", "PIRATE1", 0x3EC, 0x33A8E83B, "ENGLISH.RTX",
            "40fa7d123c2ab7ab54270e7837717d206537a64cf86a17a917358148da08219e", token);
        CheckMenuReturn(menu, basil);
        await CheckCoyle(view, speaker, true, token);
        await CheckKotaroBye(view, speaker, true, token);
    }

    [Fact]
    public async Task DemoMenusLeadToVoicedKotaroAndTextOnlyCoyleFromEngdemoRtx()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.SampleDirectory(DemoFolder);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Redguard demo"));
        var token = TestContext.Current.CancellationToken;
        var view = RedguardDialogueView.Read(root, English, token);
        CheckCounts(view, 13, 46, 334, 2550, 3, 293, 41);
        using var speaker = new RedguardDialogueSpeaker(root, English, static (_, _, _) => null);

        var menu = Menu(view, "ISLAND", "KOTARO", 0x8A0);
        var work = Assert.Single(menu.ChoiceTopics, topic => topic.Topic?.EditorId == "?wor");
        var workDetail = Assert.IsType<RedguardDialogueTopic>(work.Topic!.Classic);
        Assert.Equal("when after_catacombs = 0 and NecroJob = 0 and HaveItem(11, AMULET) = 0 and AmuletJob = 0",
            workDetail.ChoiceWords(work, menu, English));
        var iszara = Answer(menu, "?isz", "ISZARA", 0x33A8BCC0, 0);
        Assert.Equal(3, iszara.InfoChain.Count);
        await CheckLine(view, speaker, iszara, 0, "5isc", "Cyrus", 0xC0E, 0x33A6EEE7, "ENGDEMO.RTX",
            "5d137007be57f994af18e3f536b1e0a31939b03e235c5d782d9e4e6ad8abb44b", token);
        await CheckLine(view, speaker, iszara, 1, "5isa", "KOTARO", 0xC39, 0x33A693BD, "ENGDEMO.RTX",
            "dc08871b7c49ca57e32574cc0f07ebaea0c775fac17b9b8155ac10d6ca1c92fe", token);
        await CheckLine(view, speaker, iszara, 2, "5isb", "KOTARO", 0xC64, 0x33A69108, "ENGDEMO.RTX",
            "29f1bfa85dfe02ca5daa68f6d1aa0c8c7aa816fad876f2f0afa34a15f6a9d55c", token);
        CheckMenuReturn(menu, iszara);
        await CheckCoyle(view, speaker, false, token);
        await CheckKotaroBye(view, speaker, false, token);
    }

    private static void CheckCounts(RedguardDialogueView view, int groups, int menus, int choices,
        int lines, int voiced, int returns, int ended)
    {
        var topics = view.Tree.QuestTrees.Values.SelectMany(group => group.Topics).ToList();
        var answers = topics.SelectMany(topic => Assert.Single(topic.InfoChain).ChoiceTopics).ToList();
        var spoken = answers.SelectMany(answer => answer.InfoChain)
            .Select(row => Assert.IsType<RedguardDialogueLine>(row.Info.Classic).Line)
            .OfType<RedguardTalkLine>().ToList();
        Assert.Equal(groups, view.Tree.QuestTrees.Count);
        Assert.Equal(menus, topics.Count);
        Assert.Equal(choices, answers.Count);
        Assert.Equal(lines, spoken.Count);
        Assert.Equal(voiced, spoken.Count(line => line.Voiced));
        Assert.Equal(returns, answers.Count(answer => answer.InfoChain.Any(row => row.ChoiceTopics.Count > 0)));
        var choicesRead = answers.Select(answer => Assert.IsType<RedguardDialogueTopic>(answer.Topic!.Classic).Choice!)
            .ToList();
        Assert.Equal(ended, choicesRead.Count(choice => choice.Ends.All(end => end.MenuOffset is null)));
        Assert.All(choicesRead, choice => Assert.True(choice.ReplyComplete));
    }

    private static InfoDialogueNode Menu(RedguardDialogueView view, string map, string actor, int offset)
    {
        var group = Assert.Single(view.Tree.QuestTrees.Values, quest => quest.QuestName == $"{actor} ({map})");
        var menu = Assert.Single(group.Topics, topic => topic.Topic?.Classic is RedguardDialogueTopic detail &&
                                                       detail.Menu.Offset == offset);
        return Assert.Single(menu.InfoChain);
    }

    private static TopicDialogueNode Answer(InfoDialogueNode menu, string tag, string text, uint record, int selection)
    {
        var answer = Assert.Single(menu.ChoiceTopics, topic => topic.Topic?.EditorId == tag);
        Assert.Equal(text, answer.TopicName);
        var detail = Assert.IsType<RedguardDialogueTopic>(answer.Topic!.Classic);
        Assert.Equal(selection, detail.Choice!.Answer);
        Assert.Contains(detail.ChoiceDetails(menu.Info.Classic),
            field => field.Value == tag && field.LinkFormId == record);
        return answer;
    }

    private static void CheckMenuReturn(InfoDialogueNode menu, TopicDialogueNode answer)
    {
        Assert.All(answer.InfoChain.SkipLast(1), row => Assert.Empty(row.ChoiceTopics));
        var final = answer.InfoChain[^1];
        Assert.Equal(menu.ChoiceTopics.Select(topic => topic.TopicFormId),
            final.ChoiceTopics.Select(topic => topic.TopicFormId));
        Assert.Same(answer, Assert.Single(final.ChoiceTopics, topic => topic.TopicFormId == answer.TopicFormId));
        Assert.Null(final.Info.Classic!.EndLine(English));
    }

    private static async Task CheckCoyle(RedguardDialogueView view, RedguardDialogueSpeaker speaker, bool voiced,
        CancellationToken token)
    {
        var menu = Menu(view, "ISLAND", "COYLE", 0x77E);
        var answer = Answer(menu, "?isz", "ISZARA", 0x33A8BCC0, 0);
        var detail = Assert.IsType<RedguardDialogueTopic>(answer.Topic!.Classic);
        Assert.Equal("when after_iszara = 0 and CyrusFriend = 0", detail.ChoiceWords(answer, menu, English));
        Assert.Equal(2, answer.InfoChain.Count);
        Assert.Equal("I WONDER IF YOU KNOW MY SISTER --", Assert.Single(answer.InfoChain[0].Info.Responses).Text);
        await CheckLine(view, speaker, answer, 0, "oisc", "Cyrus", 0xDB1, 0x33FDFDDE,
            voiced ? "ENGLISH.RTX" : "ENGDEMO.RTX",
            voiced ? "3226318b8e85371876b6e7a3f5ab6b10065feca012824c003efb48142130763b" : null, token);
        await CheckLine(view, speaker, answer, 1, "oisa", "COYLE", 0xDF8, 0x33FDF6B4,
            voiced ? "ENGLISH.RTX" : "ENGDEMO.RTX",
            voiced ? "e47e16b7143b14833544c02e9bb642cfff414196b2036b961b2e22ee28c3d3ed" : null, token);
        CheckMenuReturn(menu, answer);

        var bye = Answer(menu, "?bye", "BYE", 0x337A83DC, 22);
        Assert.All(bye.InfoChain, row => Assert.Empty(row.ChoiceTopics));
        var rows = bye.InfoChain.Select(row => Assert.IsType<RedguardDialogueLine>(row.Info.Classic)).ToList();
        Assert.Equal(["obyc", "obya", "obyb", null], rows.Select(row => row.Line?.Tag));
        Assert.Equal(["", "CyrusFriend = 0", "CyrusFriend <> 0", ""],
            rows.Select(row => string.Join(" / ", row.Conditions().Lines.Select(line => line.Text))));
        Assert.Equal("The script ends the conversation here.", rows[3].Note(English));
    }

    private static async Task CheckKotaroBye(RedguardDialogueView view, RedguardDialogueSpeaker speaker, bool voiced,
        CancellationToken token)
    {
        var menu = Menu(view, "ISLAND", "KOTARO", 0x8A0);
        var bye = Answer(menu, "?bye", "BYE", 0x337A83DC, 11);
        var last = Assert.Single(bye.InfoChain);
        Assert.Equal("WE'LL TALK LATER.", Assert.Single(last.Info.Responses).Text);
        Assert.Empty(last.ChoiceTopics);
        Assert.Equal("The script ends the conversation here.", last.Info.Classic!.EndLine(English));
        await CheckLine(view, speaker, bye, 0, "5b1c", "Cyrus", 0x1CC4, 0x334FE65D,
            voiced ? "ENGLISH.RTX" : "ENGDEMO.RTX",
            voiced ? "30cd8d1db18d71809977b08f552b65fb963f5ff6c2c501c1a7cc8302523eeafe" : null, token);
    }

    private static async Task CheckLine(RedguardDialogueView view, RedguardDialogueSpeaker speaker,
        TopicDialogueNode answer, int index, string tag, string actor, int offset, uint record, string database,
        string? wavHash, CancellationToken token)
    {
        var row = answer.InfoChain[index];
        var detail = Assert.IsType<RedguardDialogueLine>(row.Info.Classic);
        var line = Assert.IsType<RedguardTalkLine>(detail.Line);
        Assert.Equal((tag, offset, wavHash is not null), (line.Tag, line.Offset, line.Voiced));
        Assert.Equal(actor, view.Names.ResolveDisplayName(row.Info.SpeakerFormId!.Value));
        Assert.Contains(detail.Details(), field => field.Value == tag && field.LinkFormId == record);
        Assert.False(string.IsNullOrWhiteSpace(Assert.Single(row.Info.Responses).Text));
        var selected = speaker.RowToShow(row, answer.InfoChain);
        Assert.True(selected.HasValue);
        var media = await selected.GetValueOrDefault().PrepareAsync(token);
        if (wavHash is null)
        {
            Assert.True(media.Voice.IsEmpty);
            Assert.Null(media.VoiceName);
            Assert.Equal(DialogueMediaAvailability.GameHasNone, media.Recording.State.Availability);
            Assert.Equal(tag, media.Recording.State.Detail);
            return;
        }
        Assert.Equal(tag, media.VoiceName);
        Assert.Equal(database, media.Recording.State.File);
        Assert.Equal(wavHash, Convert.ToHexStringLower(SHA256.HashData(media.Voice.Span)));
    }
}
