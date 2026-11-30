using System.Globalization;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using Slfx77.Multitool.Core.Localization;
using Xunit;
using F = BethesdaMultitool.Tests.Core.EsmView.Dialogue.StoryOrderFixtures;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue;

/// <summary>
///     DIAL-EMPTY-TOPIC-LINE (look 110, build 69, its triage's defect 1): the end line of a step that shows no
///     response. The New Vegas dump's reply "Goodbye." (DIAL 0x00147493, marked "No INFO"; the Steam master stores no
///     INFO under it either) was stepped to under the quest filter and read "No responses under this filter.", because
///     the App chose the filter sentence whenever a quest or speaker filter was set. The three facts pass their topic
///     through the real filter (DialogueViewerHelper.FilterInfoChain, strict as NavigateToDialogueStep calls it under
///     a quest filter) and check that the step shows nothing before they ask for the line; the theory asks only by
///     source. The cases discriminate in pairs: a rule that gives one key for every topic passes either the first
///     fact or the third, never both; a rule that gives one key for every source passes either the second fact or the
///     theory; the third's dump case fails a rule that asks for the dump before the topic. The topics are Heirloom's
///     (StoryOrderFixtures, Oblivion: three responses of Newheim's Flagon) and an empty topic of the same id.
/// </summary>
public sealed class DialogueEmptyStepLineTests
{
    /// <summary>A quest none of Heirloom's responses belongs to.</summary>
    private const uint OtherQuest = 0x00012345;

    private static readonly IStringCatalog English = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));

    /// <summary>
    ///     The look's step in a plugin: a topic with no response, stepped to under a quest filter AND a speaker filter
    ///     (the filters only set the step up: the line is read from the topic and the source), says the topic has
    ///     none. It fails a rule that always names the filter (the old App rule under a filter), which the third fact
    ///     passes.
    /// </summary>
    [Fact]
    public void A_topic_without_responses_under_a_filter_says_it_has_none()
    {
        var goodbye = Empty();
        Assert.Empty(Shown(goodbye, F.Flagon, F.Newheim));

        Assert.Equal(DialogueEmptyStepLine.NoneKey,
            DialogueEmptyStepLine.KeyFor(goodbye, ResponseOrderSource.StoredPlugin));
        Assert.Equal("This topic has no responses in the file.",
            DialogueEmptyStepLine.Text(goodbye, ResponseOrderSource.StoredPlugin, English));
    }

    /// <summary>
    ///     The look's step itself, a memory dump: the line says the DUMP holds none. It fails a rule that never names
    ///     the dump, which the theory passes; the exact English text fails until the resw key is merged (the catalog
    ///     returns a missing key's name).
    /// </summary>
    [Fact]
    public void A_dump_topic_without_responses_says_the_dump_holds_none()
    {
        var goodbye = Empty();
        Assert.Empty(Shown(goodbye, F.Flagon, null));

        Assert.Equal(DialogueEmptyStepLine.NoneInDumpKey,
            DialogueEmptyStepLine.KeyFor(goodbye, ResponseOrderSource.MemoryDump));
        Assert.Equal("This topic has no responses in the dump.",
            DialogueEmptyStepLine.Text(goodbye, ResponseOrderSource.MemoryDump, English));
    }

    /// <summary>
    ///     Where the filter sentence is right: Heirloom's three responses, all of Newheim's Flagon, under another
    ///     quest's strict filter show nothing, in a plugin and in a dump alike. It fails a rule that reads only the
    ///     shown (empty) chain, which the first two facts pass; its dump case fails a rule that asks for the dump
    ///     before the topic.
    /// </summary>
    [Fact]
    public void A_topic_the_quest_filter_empties_says_the_filter()
    {
        var heirloom = F.Topic(F.Heirloom());
        Assert.Empty(Shown(heirloom, OtherQuest, null));
        Assert.Equal(3, heirloom.InfoChain.Count);

        Assert.Equal(DialogueEmptyStepLine.FilteredKey,
            DialogueEmptyStepLine.KeyFor(heirloom, ResponseOrderSource.StoredPlugin));
        Assert.Equal(DialogueEmptyStepLine.FilteredKey,
            DialogueEmptyStepLine.KeyFor(heirloom, ResponseOrderSource.MemoryDump));
        Assert.Equal("No responses under this filter.",
            DialogueEmptyStepLine.Text(heirloom, ResponseOrderSource.StoredPlugin, English));
    }

    /// <summary>
    ///     Only a dump's line names the dump: every other source (one plugin, a merged Morrowind order, one Morrowind
    ///     plugin's chain, a Fallout install's script walk) keeps "in the file". It fails a rule that names the dump
    ///     for every source, which the second fact passes.
    /// </summary>
    [Theory]
    [InlineData(ResponseOrderSource.StoredPlugin)]
    [InlineData(ResponseOrderSource.MergedLoadOrder)]
    [InlineData(ResponseOrderSource.PluginChain)]
    [InlineData(ResponseOrderSource.ScriptWalk)]
    internal void Only_a_dump_names_the_dump(ResponseOrderSource order)
    {
        Assert.Equal(DialogueEmptyStepLine.NoneKey, DialogueEmptyStepLine.KeyFor(Empty(), order));
    }

    /// <summary>A topic with no response (Heirloom's id, as a reply topic marked "No INFO").</summary>
    private static TopicDialogueNode Empty() => F.Topic();

    /// <summary>What the step shows of <paramref name="topic" /> under the filters, as the App asks for it.</summary>
    private static List<InfoDialogueNode> Shown(TopicDialogueNode topic, uint? quest, uint? speaker) =>
        DialogueViewerHelper.FilterInfoChain(topic, quest, speaker, BethesdaGame.Oblivion,
            strictQuestFilter: quest is not null);
}
