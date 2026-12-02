using System.Globalization;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class DaggerfallDemoConversationRetailTests
{
    private static readonly string[] GuildStems = ["N0000002", "N0000003"];

    [Theory]
    [InlineData(@"Builds\The Elder Scrolls II - Daggerfall (1995-10, PC - Demo)\ARENA2", true)]
    [InlineData(@"Builds\The Elder Scrolls II - Daggerfall (1995-11-9, PC - Demo)\Game\ARENA2", false)]
    public void EachDemoUsesItsOwnQuestionsAndRegisteredTopics(string arena2, bool hasStartup)
    {
        ArgumentNullException.ThrowIfNull(arena2);
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.SampleDirectory(arena2);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage(arena2));
        var found = DaggerfallDemoConversations.Read(root!, TestContext.Current.CancellationToken);
        var strings = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));
        var records = new RecordCollection { Game = BethesdaGame.Daggerfall };
        var view = DaggerfallDialogueView.Read(Directory.GetParent(root!)!.FullName, records, strings,
            TestContext.Current.CancellationToken);
        Assert.Equal(found.Count, view.Tree.QuestTrees.Count);
        foreach (var stem in GuildStems)
        {
            var guild = Assert.Single(found, quest => quest.Stem == stem);
            Assert.Equal([202, 203, 204, 201], guild.Steps.Select(step => step.MessageId));
            Assert.Equal("Requirements", guild.Steps[0].Label.Resolve(strings));
            var node = Assert.Single(view.Tree.QuestTrees.Values, quest => quest.QuestName == guild.Title);
            Assert.Contains(node.Topics, topic => topic.TopicName == "Requirements" && topic.InfoChain.Count == 0);
            Assert.All(guild.Steps, step => Assert.Empty(step.NextMessages));
            Assert.All(guild.Steps, step => Assert.Empty(step.Variants));
        }

        var startup = found.SingleOrDefault(quest => quest.Stem == "STARTUP");
        if (hasStartup)
        {
            Assert.NotNull(startup);
            Assert.Equal([2005, 2006], startup.Steps[0].NextMessages);
            Assert.Equal("Please answer the question?", Assert.Single(startup.Steps[0].Variants));
            Assert.Equal("You answered yes.", Assert.Single(startup.Steps[1].Variants));
            Assert.Equal("You answered no.", Assert.Single(startup.Steps[2].Variants));
        }
        else
        {
            Assert.Null(startup);
            Assert.Equal(2, found.Count);
        }
    }
}
