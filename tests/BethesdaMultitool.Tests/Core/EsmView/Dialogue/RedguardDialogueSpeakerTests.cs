using System.Globalization;
using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Tests.Core.AssetBrowse;
using BethesdaMultitool.Tests.Core.Formats.Redguard;
using Xunit;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue;

public sealed class RedguardDialogueSpeakerTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("bmt-rg-speaker-").FullName;
    private static readonly EnglishResourceCatalog Strings = new(CultureInfo.InvariantCulture);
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
        Assert.Null(speaker.RowToShow(Row(44, false, menu: true), [npc, player]));
        var selected = speaker.RowToShow(npc, [npc, player]);
        Assert.True(selected.HasValue);
        Assert.Equal(123u, selected.GetValueOrDefault().Row);
        var line = await selected.GetValueOrDefault().Load(token);
        Assert.Equal(WavWriter.BuildPcm(Voice, 11025, 8, 1), line.Voice.ToArray());
        Assert.Contains("ENGDEMO.RTX", line.VoiceName, StringComparison.Ordinal);
        Assert.NotNull(line.Picture);
        Assert.Same(line.Picture.Rest, line.Picture.At(TimeSpan.FromSeconds(1)));
        Assert.Equal(("ISLAND", "GUARD01"), Assert.Single(calls));

        var single = speaker.RowToShow(null, [npc]);
        Assert.True(single.HasValue);
        var same = await single.GetValueOrDefault().Load(token);
        Assert.Same(line.Picture, same.Picture);
        Assert.Single(calls);

        var playerRow = speaker.RowToShow(player, [npc, player]);
        Assert.True(playerRow.HasValue);
        var unvoiced = await playerRow.GetValueOrDefault().Load(token);
        Assert.True(unvoiced.Voice.IsEmpty); // The database has a sample, but this instruction is text only.
        Assert.Equal(("ISLAND", "CYRUS"), calls[1]);
        Assert.NotSame(line.Picture, unvoiced.Picture);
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
        Assert.Contains("#def", missing.VoiceName, StringComparison.Ordinal);
        Assert.Throws<OperationCanceledException>(() =>
            speaker.Load("ISLAND", "GUARD01", "#abc", false, true, new CancellationToken(canceled: true)));
    }

    private static InfoDialogueNode Row(uint id, bool player, bool voiced = true, bool menu = false)
    {
        var detail = new RedguardDialogueTopic
        {
            Menu = new RedguardTalkMenu("ISLAND", "GUARD01", 16, []),
            Strings = Strings
        };
        var line = menu ? null : new RedguardTalkLine("#abc", "Talk", 0x10000, voiced, player, 32);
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
