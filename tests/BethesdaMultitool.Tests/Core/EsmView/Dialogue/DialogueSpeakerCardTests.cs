using System.Globalization;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Tactics;
using BethesdaMultitool.Core.Localization;
using Slfx77.Multitool.Core.Documents;
using Slfx77.Multitool.Core.Localization;
using Xunit;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue;

public sealed class DialogueSpeakerCardTests
{
    private static readonly IStringCatalog Strings = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));

    [Theory]
    [InlineData(1000, true, "Quest giver")]
    [InlineData(1001, true, "Quest giver")]
    [InlineData(1002, true, "Quest giver")]
    [InlineData(1010, true, "Speaker not named")]
    [InlineData(1000, false, "Speaker not named")]
    public void QuestRolesRequireTheAdmittedEditionAndMessage(int id, bool onLoad, string expected)
    {
        var step = new DaggerfallConversationStep(id, DocumentText.Raw("Offer"), [], []);
        var quest = new DaggerfallQuestConversation("B0B71Y03", "Quest", [step]) { OffersOnLoadInGame = onLoad };
        var info = new DialogueRecord { FormId = 1, Classic = new DaggerfallDialogueLine
            { Topic = new DaggerfallDialogueTopic { Quest = quest, Step = step, Strings = Strings } } };
        var row = Row(info, string.Empty);
        var card = DialogueSpeakerCards.For(info, row, 0, Strings, _ => true);
        Assert.Equal(expected, card.Title.Resolve(Strings));
        Assert.Null(card.SpeakerRecordFormId);
        Assert.Empty(row.Speaker);
    }

    [Theory]
    [InlineData(false, "Merchant")]
    [InlineData(true, "Artifact informant")]
    public void ArenaTableRolesHaveNoIndividualRecord(bool informant, string title)
    {
        var info = new DialogueRecord { FormId = 2, Classic = new ArenaDialogueLine
            { Topic = new ArenaDialogueTopic { Artifact = informant ? 0 : null, Strings = Strings } } };
        var card = DialogueSpeakerCards.For(info, Row(info, ""), 0, Strings, _ => true);
        Assert.Equal(DialogueSpeakerTitleKind.Role, card.Kind);
        Assert.Equal(title, card.Title.Resolve(Strings));
        Assert.Null(card.SpeakerRecordFormId);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SelectedOccurrenceAndPartKeepTheResolvedSpeakerWhenMediaIsUnavailable(bool canOpen)
    {
        var info = new DialogueRecord { FormId = 42, SpeakerFormId = 12, SharedInfoFormId = 22 };
        var row = Row(info, "A speaker") with { SpeakerFormId = 12 };
        var card = DialogueSpeakerCards.For(info, row, 1, Strings, id => canOpen && id == 12);
        Assert.Equal(new DialogueLineKey(42, 1, null), card.Key);
        Assert.Equal(DialogueSpeakerTitleKind.Name, card.Kind);
        Assert.Equal("A speaker", card.Title.Resolve(Strings));
        Assert.Equal(canOpen ? 12u : (uint?)null, card.SpeakerRecordFormId);
    }

    [Fact]
    public void AFormIdWithoutAResolvedNameIsNotTheSpeakerName()
    {
        var info = new DialogueRecord { FormId = 2, SpeakerFormId = 72 };
        var card = DialogueSpeakerCards.For(info, Row(info, "0x00000048"), 0, Strings, _ => false);
        Assert.Equal(DialogueSpeakerTitleKind.Unknown, card.Kind);
        Assert.Equal("Speaker not named", card.Title.Resolve(Strings));
    }

    [Fact]
    public void ATacticsBriefingWindowIsNotAnIndividualSpeaker()
    {
        var info = new DialogueRecord { FormId = 17, Classic = new TacticsLineDetail { Kind = TacticsLineKind.Briefing } };
        var card = DialogueSpeakerCards.For(info, Row(info, "Briefing window"), 0, Strings, _ => true);
        Assert.Equal(DialogueSpeakerTitleKind.Unknown, card.Kind);
        Assert.Null(card.SpeakerRecordFormId);
    }

    private static ResponseRow Row(DialogueRecord info, string speaker) =>
        new(1, info.FormId, speaker, [], ResponseWhen.None, null, [], false, null);
}
