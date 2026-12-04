using System.Globalization;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

/// <summary>Opens the shipped install through the Dialogue reader used by the desktop tab.</summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class DaggerfallDialogueViewRetailTests
{
    private const string Prefix = @"Builds\The Elder Scrolls II - Daggerfall (";

    /// <summary>The courier offer's written alternatives and mutually exclusive results on four releases.</summary>
    [Theory]
    [InlineData("1996-9-6, PC - Final)", "DAGGER")]
    [InlineData("1996-10-21, PC - Demo)", @"Dag\DAGDEMO")]
    [InlineData("1997-6-26, PC - Final)", "DAGGER")]
    [InlineData("2026-8-31, Steam - Final)", @"DF\DAGGER")]
    public void A0C00Y00HasTwoOffersAndEachReachesTheSameTwoOutcomes(string build, string inner)
    {
        ArgumentNullException.ThrowIfNull(inner);
        BucketBTestGuard.SkipUnlessEnabled();
        var folder = RealAssetPaths.SampleDirectory(Prefix + build);
        Assert.SkipWhen(folder is null, RealAssetPaths.SkipMessage(Prefix + build));
        var view = Read(Path.Combine(folder!, inner));
        var quests = view.Tree.QuestTrees.Values;
        var row = Assert.Single(quests, q => view.Names.ResolveEditorId(q.QuestFormId) == "A0C00Y00");
        Assert.StartsWith("My name is _qgiver_.", row.QuestName);
        Assert.Equal(row.QuestName, view.Names.GetBestNameWithRefChain(row.QuestFormId));
        Assert.DoesNotContain(quests, q => view.Names.ResolveEditorId(q.QuestFormId) is
            "S0000999" or "$CUREVAM" or "_DEMO___");
        var offer = row.Topics[0];
        var accept = row.Topics[1];
        var decline = row.Topics[2];
        Assert.Equal(3, row.Topics.Count);
        Assert.Equal(2, offer.InfoChain.Count);
        Assert.StartsWith("My name is _qgiver_.", Assert.Single(offer.InfoChain[0].Info.Responses).Text);
        Assert.StartsWith("Hullo there, young %ra.", Assert.Single(offer.InfoChain[1].Info.Responses).Text);
        Assert.All(offer.InfoChain, n =>
        {
            Assert.Same(accept, n.ChoiceTopics[0]);
            Assert.Same(decline, n.ChoiceTopics[1]);
            Assert.Equal(2, n.ChoiceTopics.Count);
            Assert.Null(n.Info.SpeakerFormId);
        });
        Assert.StartsWith("Go to _inn_ in __inn_.", Assert.Single(Assert.Single(accept.InfoChain).Info.Responses).Text);
        Assert.Equal(2, decline.InfoChain.Count);
        Assert.StartsWith("I understand.", Assert.Single(decline.InfoChain[0].Info.Responses).Text);
        Assert.StartsWith("Very well, but lack of ambition", Assert.Single(decline.InfoChain[1].Info.Responses).Text);
        Assert.Equal("Accept", accept.TopicName);
        Assert.Equal("Decline", decline.TopicName);
        Assert.False(DialogueStepRules.PlayerSpeaks(accept, BethesdaGame.Daggerfall));
    }

    /// <summary>DAGLITE ships the later loader and zero loose quest pairs.</summary>
    [Fact]
    public void November1996ExplainsTheMissingQuestFiles()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var source = Prefix + "1996-11-27, PC - Demo)";
        var folder = RealAssetPaths.SampleDirectory(source);
        Assert.SkipWhen(folder is null, RealAssetPaths.SkipMessage(source));
        var view = Read(Path.Combine(folder!, "DAGLITE"));
        Assert.Empty(view.Tree.QuestTrees);
        Assert.Equal("Dialogue_Daggerfall_NoQuestFiles", view.EmptyStatusKey);
    }

    private static DaggerfallDialogueView Read(string root) =>
        DaggerfallDialogueView.Read(root, new RecordCollection { Game = BethesdaGame.Daggerfall },
            ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US")), TestContext.Current.CancellationToken);
}
