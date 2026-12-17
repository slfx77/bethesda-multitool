using System.Globalization;
using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Localization;
using Slfx77.Multitool.Core.Localization;
using BethesdaMultitool.Tests.Core.Formats.Redguard;
using Xunit;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue;

public sealed class RedguardDialogueSpeakerTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("bmt-rg-speaker-").FullName;
    private static readonly IStringCatalog Strings = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));
    private static readonly byte[] RestPixel = [5, 11, 20, 255];
    private static readonly byte[] Voice = [0x80, 0x70, 0x82];

    public void Dispose() => Directory.Delete(_root, true);

    [Fact]
    public async Task TheSelectedRtxtVoiceAndTheSelectedMapActorShareOneSpeakerRow()
    {
        var token = TestContext.Current.CancellationToken;
        await File.WriteAllTextAsync(Path.Combine(_root, "SYSTEM.INI"), "[system]\nrtx_filename=ENGDEMO.RTX\n", token);
        await File.WriteAllBytesAsync(Path.Combine(_root, "ENGDEMO.RTX"), RedguardRtxFileTests.Build(
            ("#abc", RedguardRtxFileTests.Payload("Talk", Voice, 11025, false))), token);
        await File.WriteAllBytesAsync(Path.Combine(_root, "ENGLISH.RTX"), RedguardRtxFileTests.Build(
            ("#abc", RedguardRtxFileTests.Payload("Decoy"))), token);
        var calls = new List<(string Map, string Actor)>();
        using var speaker = new RedguardDialogueSpeaker(_root, Strings, (map, actor, readToken) =>
        {
            readToken.ThrowIfCancellationRequested();
            calls.Add((map, actor));
            return new DialogueSpeakerFrame(1, 1, RestPixel);
        });
        var npc = Row(123, false);
        var player = Row(456, true, voiced: false);
        Assert.Null(speaker.RowToShow(null, [npc, player]));
        var menu = speaker.RowToShow(Row(44, false, menu: true), [npc, player])!.Value;
        Assert.Equal(44u, menu.Row);
        Assert.Null(menu.Load);
        Assert.Equal(DialogueMediaAvailability.GameHasNone, menu.Completed!.Visual.State.Availability);
        Assert.Equal(DialogueMediaAvailability.GameHasNone, menu.Completed.Recording.State.Availability);
        var selected = speaker.RowToShow(npc, [npc, player]);
        Assert.True(selected.HasValue);
        Assert.Equal(123u, selected.GetValueOrDefault().Row);
        var line = await selected.GetValueOrDefault().PrepareAsync(token);
        Assert.Equal(WavWriter.BuildPcm(Voice, 11025, 8, 1), line.Voice.ToArray());
        Assert.Equal("#abc", line.VoiceName);
        Assert.Equal("ENGDEMO.RTX", line.Recording.State.File);
        Assert.NotNull(line.Picture);
        Assert.Same(line.Picture.Rest, line.Picture.At(TimeSpan.FromSeconds(1)));
        Assert.Equal(("ISLAND", "GUARD01"), Assert.Single(calls));

        var single = speaker.RowToShow(null, [npc]);
        Assert.True(single.HasValue);
        var same = await single.GetValueOrDefault().PrepareAsync(token);
        Assert.Same(line.Picture, same.Picture);
        Assert.Single(calls);

        var playerRow = speaker.RowToShow(player, [npc, player]);
        Assert.True(playerRow.HasValue);
        var unvoiced = await playerRow.GetValueOrDefault().PrepareAsync(token);
        Assert.True(unvoiced.Voice.IsEmpty); // The database has a sample, but this instruction is text only.
        Assert.Equal(("ISLAND", "CYRUS"), calls[1]);
        Assert.NotSame(line.Picture, unvoiced.Picture);
        File.Delete(Path.Combine(_root, "ENGDEMO.RTX"));
        var absent = await selected.GetValueOrDefault().PrepareAsync(token);
        Assert.Equal("ENGDEMO.RTX", absent.Recording.State.File);
        Assert.Equal("VoiceRecord_NoDatabase", absent.Recording.State.DetailKey);
        Assert.Contains("no loose ENGDEMO.RTX", absent.Recording.State.Describe(Strings), StringComparison.Ordinal);
        Assert.Equal(DialogueMediaAvailability.MissingFromSource, absent.Recording.State.Availability);
        Assert.Null(absent.VoiceName);
        Assert.Equal(DialoguePreviewKind.StillPicture, absent.PreviewKind);
    }

    /// <summary>A line another object of the map speaks shows that object, not the one whose menu it is.</summary>
    [Fact]
    public async Task ALineOfAnotherObjectShowsThatObject()
    {
        var calls = new List<(string Map, string Actor)>();
        using var speaker = new RedguardDialogueSpeaker(_root, Strings, (map, actor, _) =>
        {
            calls.Add((map, actor));
            return new DialogueSpeakerFrame(1, 1, RestPixel);
        });

        var row = speaker.RowToShow(Row(789, false, voiced: false, speaker: "COYLE"), []);
        Assert.True(row.HasValue);
        await row.GetValueOrDefault().PrepareAsync(TestContext.Current.CancellationToken);

        Assert.Equal(("ISLAND", "COYLE"), Assert.Single(calls));
    }

    [Fact]
    public async Task MissingPortraitKeepsTheVoiceAndMissingAudioKeepsTheTextRow()
    {
        var token = TestContext.Current.CancellationToken;
        await File.WriteAllBytesAsync(Path.Combine(_root, "ENGLISH.RTX"), RedguardRtxFileTests.Build(
            ("#abc", RedguardRtxFileTests.Payload("Talk", Voice, 11025, false))), token);
        using var speaker = new RedguardDialogueSpeaker(_root, Strings);
        var voice = speaker.Load("ISLAND", "GUARD01", "#abc", false, true, token);
        Assert.False(voice.Voice.IsEmpty);
        Assert.Null(voice.Picture);

        var missing = speaker.Load("ISLAND", "GUARD01", "#def", false, true, token);
        Assert.True(missing.Voice.IsEmpty);
        Assert.Null(missing.VoiceName);
        Assert.Equal(new DialogueMediaState(DialogueMediaArea.Voice, DialogueMediaAvailability.MissingFromSource,
            "ENGLISH.RTX", "#def", "VoiceRecord_NoLine"), missing.Recording.State);
        Assert.Equal("ENGLISH.RTX holds no voiced line tagged #def.", missing.Recording.State.Describe(Strings));
        Assert.Throws<OperationCanceledException>(() =>
            speaker.Load("ISLAND", "GUARD01", "#abc", false, true, new CancellationToken(canceled: true)));
    }

    private static InfoDialogueNode Row(uint id, bool player, bool voiced = true, bool menu = false,
        string? speaker = null)
    {
        var detail = new RedguardDialogueTopic
        {
            Menu = new RedguardTalkMenu("ISLAND", "GUARD01", 16, []),
            Strings = Strings
        };
        var line = menu
            ? null
            : new RedguardTalkLine("#abc", "Talk", 0x10000, voiced, player, 32) { Speaker = speaker };
        return new InfoDialogueNode
        {
            Info = new DialogueRecord
            {
                FormId = id,
                Classic = new RedguardDialogueLine
                {
                    Topic = detail,
                    Line = line,
                    Ordinal = 1
                }
            }
        };
    }
}
