using System.Globalization;
using BethesdaMultitool.Core.Formats.Tactics;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Core.Ui;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Localization;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Tactics;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the Steam install's mission speech (TAC-SPEECH, TacticsSpeechInstall
///     and TacticsDialogueView) against the census measured before the code: the read's s07 to s09 and the independent
///     verifier's v09 (TestOutput/matrix-plan-20261116/TAC-SPEECH read and verify, every number in both), and the
///     design's m04 (tools/m04_bunker01.out.txt) for bunker01's Octavius_A00_W.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class TacticsDialogueViewRetailTests
{
    private static readonly IStringCatalog Strings = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));

    /// <summary>
    ///     116 missions mounted, 55 with speech; 1,248 nodes (941 Floating, 307 Windowed); 4,333 rows with a key but
    ///     the editor's None, 3,959 with a line and 374 without (never chosen); 408 Windowed rows, 251 with a voice
    ///     file (194 of them only ignoring case); 25 briefings. Near misses: 128 missions (each layer walked apart),
    ///     7,488 rows (the None slots kept), 57 voiced rows (a case-sensitive lookup).
    /// </summary>
    [Fact]
    public void Steam_TheCensusHolds()
    {
        var counts = Read().Counts;

        Assert.Equal(116, counts.MissionsMounted);
        Assert.Equal(55, counts.Missions);
        Assert.Equal(1_248, counts.Nodes);
        Assert.Equal(941, counts.Floating);
        Assert.Equal(307, counts.Windowed);
        Assert.Equal(4_333, counts.Rows);
        Assert.Equal(3_959, counts.RowsWithLine);
        Assert.Equal(374, counts.RowsWithoutLine);
        Assert.Equal(408, counts.WindowedRows);
        Assert.Equal(251, counts.WindowedRowsWithVoice);
        Assert.Equal(25, counts.Briefings);
    }

    /// <summary>
    ///     Per mission, as the census table lists them: mission07 246 rows, 116 with a line, 130 without; tut2a 33
    ///     rows, none with a line (its DEMO1_ keys are missing from its file); bunker01 58 nodes (40 Floating, 18
    ///     Windowed), 235 rows all with a line. Near misses: mission07 all lines, tut2a's rows dropped.
    /// </summary>
    [Fact]
    public void Steam_EachMissionHoldsItsRows()
    {
        var install = Read();

        Assert.Equal((246, 116), Rows(install, "mission07"));
        Assert.Equal((33, 0), Rows(install, "tut2a"));
        Assert.Equal((235, 235), Rows(install, "bunker01"));
        var bunker01 = Mission(install, "bunker01");
        Assert.Equal(40, bunker01.Nodes.Count(static play => play.Node.Mode == TacticsSpeechMode.Floating));
        Assert.Equal(18, bunker01.Nodes.Count(static play => play.Node.Mode == TacticsSpeechMode.Windowed));
    }

    /// <summary>
    ///     bunker01's Octavius_A00_W in the tab: a Windowed node of one row, B01_Octavius_A00_W, said by Octavius (the
    ///     unit whose Click Speech names it, by its Tag Name), its line Octavius's greeting, its voice the file the
    ///     game builds (the mount holds it as B01_OCTAVIUS_A00_W.MP3), its default event Octavius_A00_W answered by a
    ///     trigger. Near misses: the speaker CORE_QMOctavius (the Display Name key), no voice (a case-sensitive
    ///     lookup).
    /// </summary>
    [Fact]
    public void Steam_OctaviusGreetsAsTheGamePlaysIt()
    {
        var install = Read();
        var view = TacticsDialogueView.Build(install, Strings, TestContext.Current.CancellationToken);
        var mission = view.Missions.Single(static shown =>
            string.Equals(shown.Speech.Name, "bunker01", StringComparison.OrdinalIgnoreCase));
        var topic = view.Tree.QuestTrees[mission.QuestFormId].Topics.Single(static shown =>
            shown.Topic?.EditorId == "Octavius_A00_W");
        var row = Assert.Single(topic.InfoChain).Info;
        var line = (TacticsLineDetail)row.Classic!;

        Assert.Equal(55, view.Counts.Missions);
        Assert.StartsWith("At ease, warrior. I am Octavius.", topic.TopicName, StringComparison.Ordinal);
        Assert.Equal(topic.TopicName, topic.Topic!.FullName);
        Assert.Equal("Octavius_A00_W · Windowed", PickerTopicKind.For(topic.Topic, false).Detail);
        Assert.Equal("Windowed", PickerTopicKind.For(topic.Topic, false, showEditorIds: true).Detail);
        Assert.Equal("Octavius", view.Names.GetDisplayName(row.SpeakerFormId!.Value));
        Assert.StartsWith("At ease, warrior. I am Octavius.", Assert.Single(row.Responses).Text,
            StringComparison.Ordinal);
        Assert.Equal("locale/missions/bunker01/B01_Octavius_A00_W.mp3", line.Row!.Voice);
        Assert.StartsWith("When chosen, it posts the event Octavius_A00_W, which trigger ", line.EndLine(Strings),
            StringComparison.Ordinal);
    }

    /// <summary>Both Bunker 01 guards' identically worded greetings remain independently selectable.</summary>
    [Fact]
    public void Steam_IdenticalOpeningWordsKeepBothNodes()
    {
        var view = TacticsDialogueView.Build(Read(), Strings, TestContext.Current.CancellationToken);
        var bunker = view.Missions.Single(static mission =>
            string.Equals(mission.Speech.Name, "bunker01", StringComparison.OrdinalIgnoreCase));
        var guards = view.Tree.QuestTrees[bunker.QuestFormId].Topics
            .Where(static topic => topic.TopicName == "Hail, warrior.").ToArray();

        Assert.Collection(guards,
            first => Assert.Equal("Guard01_A00_F · Floating", PickerTopicKind.For(first.Topic, false).Detail),
            second => Assert.Equal("Guard01_D00_F · Floating", PickerTopicKind.For(second.Topic, false).Detail));
        Assert.NotEqual(guards[0].TopicFormId, guards[1].TopicFormId);
    }

    private static TacticsSpeechInstall Read()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var core = RealAssetPaths.Classics.FalloutTactics();
        Assert.SkipWhen(core is null, RealAssetPaths.SkipMessage("Fallout Tactics"));
        return TacticsSpeechInstall.Read(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(core))!,
            TestContext.Current.CancellationToken);
    }

    private static TacticsMissionSpeech Mission(TacticsSpeechInstall install, string name)
    {
        return install.Missions.Single(mission =>
            string.Equals(mission.Name, name, StringComparison.OrdinalIgnoreCase));
    }

    private static (int Rows, int WithLine) Rows(TacticsSpeechInstall install, string name)
    {
        var lines = Mission(install, name).Nodes.SelectMany(static play => play.Lines).ToList();
        return (lines.Count, lines.Count(static line => line.IsChosen));
    }
}
