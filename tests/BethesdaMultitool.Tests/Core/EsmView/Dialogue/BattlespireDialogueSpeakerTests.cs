using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using Xunit;
using B = BethesdaMultitool.Tests.Core.Formats.Battlespire.BattlespireDialogueFixtures;
using F = BethesdaMultitool.Tests.Core.Formats.Battlespire.BattlespireTalkScreenFixture;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue;

/// <summary>
///     A Battlespire row in the speaker box (BS-DIALOGUE-SPRITE, BattlespireDialogueSpeaker): the dialogue fixtures'
///     talker (the flat "scamp" naming sk1, so SK by its prefix) over a synthetic install, GAMEDATA\FLC.BSA holding the
///     fixture's SK set and WAVES.BSA beside GAMEDATA holding SK1A11.WAV (1 s). A voiced step gives its file, its bytes
///     and a 320 x 288 picture; a row with no voice says "none" (with the reason for narration) and shows the first
///     clip's frame 1; a voice the archive lacks, or an install with none, says so; a talker with no complete clip set
///     has no picture and keeps its voice. The row shown is the opened row, else a one-row list's row, also through the
///     classic seam the tab calls (RowToShow, TAC-SPEAKER-PICTURE).
/// </summary>
public sealed class BattlespireDialogueSpeakerTests : IDisposable
{
    private readonly string _install = Directory.CreateTempSubdirectory("bmt-battlespire-speaker-").FullName;
    private readonly byte[] _voice = F.Wave(F.VoiceRate);

    public BattlespireDialogueSpeakerTests()
    {
        var gameData = Directory.CreateDirectory(Path.Combine(_install, "GAMEDATA")).FullName;
        File.WriteAllBytes(Path.Combine(gameData, BattlespireTalkScreen.ArchiveName), F.Bsa(F.SkSet()));
        File.WriteAllBytes(Path.Combine(_install, BattlespireVoiceArchive.ArchiveName),
            F.Bsa(("SK1A11.WAV", _voice)));
    }

    private string GameData => Path.Combine(_install, "GAMEDATA");

    /// <inheritdoc />
    public void Dispose()
    {
        Directory.Delete(_install, true);
    }

    /// <summary>
    ///     SK1A11's row: the voice SK1A11.WAV with the archive's bytes, the talker's SK clips on a 1 s schedule
    ///     (SKTALK00 at 0, SKTALK01 at 400 ms ...), Rest 320 x 288 and the object At(0) returns. The talker's Details
    ///     name the code. Near miss: no picture for a flat talker (the prefix rule gives SK).
    /// </summary>
    [Fact]
    public async Task AVoicedStepGivesItsVoiceAndItsTalker()
    {
        var view = B.View();
        var row = B.Step(view, "SK1A11").InfoChain[0];
        using var speaker = new BattlespireDialogueSpeaker(GameData);

        var line = await speaker.LoadAsync(Line(row), TestContext.Current.CancellationToken);

        Assert.Equal("SK1A11.WAV", line.VoiceName);
        Assert.Equal(_voice, line.Voice.ToArray());
        Assert.Equal(DialoguePreviewKind.TimedPicture, line.PreviewKind);
        var picture = Assert.IsType<BattlespireSpeakerPicture>(line.Picture);
        Assert.Equal((320, 288), (picture.Rest.Width, picture.Rest.Height));
        Assert.Same(picture.Rest, picture.At(TimeSpan.Zero));
        Assert.Equal("SK", Assert.Single(view.Talkers).Animation.Shown);
    }

    /// <summary>
    ///     Rows with no voice: a narration step ("none: narration", no bytes), an end (a bare "none"), and SK1A12,
    ///     whose SK1A12.WAV the archive lacks ("SK1A12.WAV: not in WAVES.BSA"); each shows the first clip's frame 1.
    /// </summary>
    [Fact]
    public void ARowWithNoVoiceShowsTheFirstFrame()
    {
        var view = B.View();
        var talker = Assert.Single(view.Talkers);
        var narration = new BattlespireLineDetail
        {
            Kind = BattlespireLineKind.Step,
            Talker = talker,
            Step = new BattlespireTalkStep
            {
                Key = "SK1A41|65|52",
                Code = "SK1A41",
                End = BattlespireTalkStepEnd.Normal,
                NpcLine = "[[It hisses.]]",
                Narration = true
            }
        };
        var end = Line(B.Reply(view, "SK1A1A").InfoChain[0]);
        var missing = Line(B.Step(view, "SK1A12").InfoChain[0]);
        using var speaker = new BattlespireDialogueSpeaker(GameData);
        var cancellationToken = TestContext.Current.CancellationToken;

        var told = speaker.Load(narration, cancellationToken);
        var ended = speaker.Load(end, cancellationToken);
        var lacked = speaker.Load(missing, cancellationToken);

        Assert.Equal(DialogueMediaAvailability.GameHasNone, told.Recording.State.Availability);
        Assert.Equal(DialogueMediaAvailability.GameHasNone, ended.Recording.State.Availability);
        Assert.Equal(DialogueMediaAvailability.MissingFromSource, lacked.Recording.State.Availability);
        Assert.Equal("SK1A12.WAV", lacked.Recording.State.File);
        foreach (var line in new[] { told, ended, lacked })
        {
            Assert.Null(line.VoiceName);
            Assert.True(line.Voice.IsEmpty);
            Assert.Equal(DialoguePreviewKind.StillPicture, line.PreviewKind);
            var picture = Assert.IsType<BattlespireSpeakerPicture>(line.Picture);
            Assert.Same(picture.Rest, picture.At(TimeSpan.FromSeconds(1)));
        }
    }

    /// <summary>An install with no WAVES.BSA says so in the voice's name ("SK1A11.WAV: WAVES.BSA not found").</summary>
    [Fact]
    public void AnInstallWithNoArchiveSaysSo()
    {
        File.Delete(Path.Combine(_install, BattlespireVoiceArchive.ArchiveName));
        var view = B.View();
        using var speaker = new BattlespireDialogueSpeaker(GameData);

        var line = speaker.Load(Line(B.Step(view, "SK1A11").InfoChain[0]), TestContext.Current.CancellationToken);

        Assert.Null(line.VoiceName);
        Assert.Equal(new DialogueMediaState(DialogueMediaArea.Voice, DialogueMediaAvailability.MissingFromSource,
            "WAVES.BSA", "SK1A11.WAV"), line.Recording.State);
        Assert.Equal(DialoguePreviewKind.StillPicture, line.PreviewKind);
        Assert.True(line.Voice.IsEmpty);
    }

    /// <summary>
    ///     A talker with no complete clip set has no picture, never one guessed, and its voice still comes: an
    ///     FLC.BSA holding SKTALK00 and no wait clip (the set is refused), then no FLC.BSA at all; both give
    ///     SK1A11.WAV and its bytes. Near miss: a picture of the talk clip alone.
    /// </summary>
    [Fact]
    public void ATalkerWithNoCompleteClipSetHasNoPicture()
    {
        var clips = Path.Combine(GameData, BattlespireTalkScreen.ArchiveName);
        var row = Line(B.Step(B.View(), "SK1A11").InfoChain[0]);
        File.WriteAllBytes(clips, F.Bsa(("SKTALK00.FLC", F.Flc(1, 71))));

        var noWait = LoadOnce(row);
        File.Delete(clips);
        var noArchive = LoadOnce(row);

        foreach (var line in new[] { noWait, noArchive })
        {
            Assert.Null(line.Picture);
            Assert.Equal(DialogueMediaAvailability.MissingFromSource, line.Visual.State.Availability);
            Assert.Equal("SK1A11.WAV", line.VoiceName);
            Assert.Equal(_voice, line.Voice.ToArray());
        }
    }

    /// <summary>
    ///     The row shown: the opened row; else the only row of a one-row list (a step topic's row opens unselected);
    ///     nothing for an unselected list of several rows. Near miss: the first row of the start list.
    /// </summary>
    [Fact]
    public void TheRowShownIsTheOpenedOrTheOnlyOne()
    {
        var view = B.View();
        var step = B.Step(view, "SK1A11").InfoChain;
        var starts = B.Node(view).Topics[0].InfoChain;

        Assert.Equal(step[0].Info.FormId, BattlespireDialogueSpeaker.LineToShow(null, step)?.Row);
        Assert.Equal(starts[2].Info.FormId, BattlespireDialogueSpeaker.LineToShow(starts[2], starts)?.Row);
        Assert.Null(BattlespireDialogueSpeaker.LineToShow(null, starts));
    }

    /// <summary>
    ///     The speaker box's row through the classic seam (IClassicDialogueSpeaker.RowToShow, TAC-SPEAKER-PICTURE): a
    ///     step's one row unopened, its view id, and its line loaded with the box's token (SK1A11.WAV); nothing for an
    ///     unselected start list of several rows.
    /// </summary>
    [Fact]
    public async Task TheBoxRowIsTheShownRowWithItsLine()
    {
        var view = B.View();
        var step = B.Step(view, "SK1A11").InfoChain;
        var starts = B.Node(view).Topics[0].InfoChain;
        using var speaker = new BattlespireDialogueSpeaker(GameData);

        var shown = speaker.RowToShow(null, step) ??
                    throw new InvalidOperationException("SK1A11's row is not shown.");
        var line = await shown.PrepareAsync(TestContext.Current.CancellationToken);

        Assert.Equal(step[0].Info.FormId, shown.Row);
        Assert.Equal("SK1A11.WAV", line.VoiceName);
        Assert.Null(speaker.RowToShow(null, starts));
    }

    private static BattlespireLineDetail Line(InfoDialogueNode row)
    {
        return Assert.IsType<BattlespireLineDetail>(row.Info.Classic);
    }

    /// <summary>One load by a speaker of its own, closed after it (its archives released).</summary>
    private DialoguePictureLine LoadOnce(BattlespireLineDetail row)
    {
        using var speaker = new BattlespireDialogueSpeaker(GameData);
        return speaker.Load(row, TestContext.Current.CancellationToken);
    }
}
