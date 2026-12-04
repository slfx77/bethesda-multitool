using System.Globalization;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Tactics;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Localization;
using Xunit;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the Steam install's speaker box (TAC-SPEAKER-PICTURE,
///     TacticsDialogueSpeaker) against the counts measured before the code: the read's census
///     (TestOutput/matrix-plan-20261116/TAC-SPEAKER-PICTURE/read/out/p20_census.json, p22) and the design's d01 pins
///     (design/out/d01_pins.out.txt: the shown pictures and the voice). No master is loaded.
///     <para>
///         The census walked every <c>&lt;esh&gt;</c> bag with a Tag Name or a speech property by its own reader; the
///         code walks TacticsMissionWorld.Entities. Its totals already match TAC-SPEECH's view exactly; if a count here
///         differs on the first run, the difference is reported and checked against p20_census.json, never re-pinned
///         silently.
///     </para>
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class TacticsDialogueSpeakerRetailTests
{
    private static readonly IStringCatalog Strings = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));

    /// <summary>
    ///     Over every row of every topic, opened: 356 rows open the box (the Windowed rows with a line; near miss
    ///     3,959 with the Floating rows); 315 show a picture (near misses 1,433 with Floating's one-picture rows, 213
    ///     by a case-sensitive lookup); their paths are 108 distinct ignoring case and 109 ordinally (the keys
    ///     CORE_Mis23_merchantKerr and CORE_mis23_merchantKerr open one file); 33 missions; 251 rows have a voice,
    ///     220 of them a picture too.
    /// </summary>
    [Fact]
    public void Steam_TheBoxShowsWhatTheSpeechWindowShows()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var root = Root();
        var view = TacticsDialogueView.Read(root, Strings, cancellationToken);
        using var speaker = TacticsDialogueSpeaker.ForInstall(root);
        var shown = 0;
        var voiced = 0;
        var both = 0;
        var paths = new List<string>();
        var missions = new HashSet<string>(StringComparer.Ordinal);

        foreach (var quest in view.Tree.QuestTrees.Values)
        {
            foreach (var topic in quest.Topics)
            {
                foreach (var row in topic.InfoChain)
                {
                    if (TacticsDialogueSpeaker.LineToShow(row, topic.InfoChain) is not { } box)
                    {
                        continue;
                    }

                    shown++;
                    var line = speaker.Load(box.Line, cancellationToken);
                    var hasVoice = !line.Voice.IsEmpty;
                    voiced += hasVoice ? 1 : 0;
                    if (line.Picture is TacticsSpeakerPicture picture)
                    {
                        paths.Add(picture.Path);
                        missions.Add(box.Line.Mission.Speech.Path);
                        both += hasVoice ? 1 : 0;
                    }
                }
            }
        }

        Assert.Equal(356, shown);
        Assert.Equal(315, paths.Count);
        Assert.Equal(108, paths.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal(109, paths.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(33, missions.Count);
        Assert.Equal(251, voiced);
        Assert.Equal(220, both);
    }

    /// <summary>
    ///     bunker01's Octavius_A00_W, unopened (one row): its voice B01_Octavius_A00_W.mp3 (147,021 bytes, SHA-256
    ///     86b5b04a...99735b), Octavius's portrait gui/char/CORE_QMOctavius.zar at 225 x 300 hashing 7412983c...22374a,
    ///     pixels (0, 0) and (2, 2) B, G, R, A (35, 140, 60, 255): the file's gray 143 in the game's green (near miss
    ///     (143, 143, 143, 255); unenlarged, the 75 x 100 picture hashes a6a19a5a...362337, the read's p34). One frame:
    ///     the same object at 10 s.
    /// </summary>
    [Fact]
    public void Steam_OctaviusShowsInTheGamesGreen()
    {
        var line = LoadOneRow("bunker01", "Octavius_A00_W");

        Assert.Equal("B01_Octavius_A00_W.mp3", line.VoiceName);
        Assert.Equal(147_021, line.Voice.Length);
        Assert.Equal("86b5b04adfc61e402965b29bf3ec865060f336aae132a23f4e4c85cffd99735b",
            Convert.ToHexStringLower(SHA256.HashData(line.Voice.Span)));
        var picture = Assert.IsType<TacticsSpeakerPicture>(line.Picture);
        Assert.Equal("gui/char/CORE_QMOctavius.zar", picture.Path);
        Assert.Equal((225, 300), (picture.Rest.Width, picture.Rest.Height));
        Assert.Equal("7412983c62ba42c309954e1ee80648d7ffe8e424ae9596e0b4d2d8db1b22374a",
            Convert.ToHexStringLower(SHA256.HashData(picture.Rest.PremultipliedBgra)));
        Assert.Equal((35, 140, 60, 255), Pixel(picture.Rest, 0, 0));
        Assert.Equal((35, 140, 60, 255), Pixel(picture.Rest, 2, 2));
        Assert.Same(picture.Rest, picture.At(TimeSpan.FromSeconds(10)));
    }

    /// <summary>
    ///     bunker02's Dyson_A00_W (one row): the key CORE_dyson opens CORE_Dyson.zar ignoring case; the path is spelled
    ///     from the key; the shown picture hashes fb472e94...adacf7d3, pixel (0, 0) (36, 142, 61, 255).
    /// </summary>
    [Fact]
    public void Steam_DysonOpensIgnoringCase()
    {
        var line = LoadOneRow("bunker02", "Dyson_A00_W");

        var picture = Assert.IsType<TacticsSpeakerPicture>(line.Picture);
        Assert.Equal("gui/char/CORE_dyson.zar", picture.Path);
        Assert.Equal("fb472e94b04bc39238425b2d2afe56fb920e691e52ab72c8328fa7f4adacf7d3",
            Convert.ToHexStringLower(SHA256.HashData(picture.Rest.PremultipliedBgra)));
        Assert.Equal((36, 142, 61, 255), Pixel(picture.Rest, 0, 0));
    }

    /// <summary>
    ///     mission25's Terminal_B (one row; Force Speech on terminal_01, whose Display Name mis25_terminal opens no
    ///     picture): no picture, as the game's box is empty, and its voice, an .mp3.
    /// </summary>
    [Fact]
    public void Steam_ATerminalHasNoPicture()
    {
        var line = LoadOneRow("mission25", "Terminal_B");

        Assert.Null(line.Picture);
        Assert.False(line.Voice.IsEmpty);
        Assert.EndsWith(".mp3", line.VoiceName, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The install root (core's parent); skipped without the opt-in or the install.</summary>
    private static string Root()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var core = RealAssetPaths.Classics.FalloutTactics();
        Assert.SkipWhen(core is null, RealAssetPaths.SkipMessage("Fallout Tactics"));
        return Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(core))!;
    }

    /// <summary>The line of a one-row node of a mission, shown unopened, by a speaker of its own.</summary>
    private static DialoguePictureLine LoadOneRow(string mission, string node)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var root = Root();
        var view = TacticsDialogueView.Read(root, Strings, cancellationToken);
        var shownMission = view.Missions.Single(shown =>
            string.Equals(shown.Speech.Name, mission, StringComparison.OrdinalIgnoreCase));
        var topic = view.Tree.QuestTrees[shownMission.QuestFormId].Topics.Single(shown => shown.Topic?.EditorId == node);
        var box = TacticsDialogueSpeaker.LineToShow(null, topic.InfoChain) ??
                  throw new InvalidOperationException($"{mission} {node}'s row is not shown.");
        using var speaker = TacticsDialogueSpeaker.ForInstall(root);
        return speaker.Load(box.Line, cancellationToken);
    }

    /// <summary>A pixel of a frame as B, G, R, A.</summary>
    private static (int B, int G, int R, int A) Pixel(DialogueSpeakerFrame frame, int x, int y)
    {
        var at = (y * frame.Width + x) * 4;
        var bytes = frame.PremultipliedBgra;
        return (bytes[at], bytes[at + 1], bytes[at + 2], bytes[at + 3]);
    }
}
