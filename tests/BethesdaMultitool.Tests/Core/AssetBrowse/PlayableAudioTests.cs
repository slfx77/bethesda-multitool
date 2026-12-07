using System.Globalization;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Localization;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     The length the audio preview states for a sound shorter than one second, where the player's clock, which counts
///     whole seconds, stays at 0:00 (a sound carved from a memory dump with 0.31 s of decodable audio).
/// </summary>
public sealed class PlayableAudioTests
{
    /// <summary>13,671 frames of 16-bit stereo after the 44-byte header, at 44,100 Hz, are 0.31 s.</summary>
    [Fact]
    public void SecondsCountsTheFramesAfterTheHeaderAtTheStatedRate()
    {
        var sound = new PlayableAudio(new byte[PlayableAudio.WavHeaderBytes + 13_671 * 4], 44_100, 16, 2);

        Assert.Equal(13_671, sound.FrameCount);
        Assert.Equal(0.31, sound.Seconds, 3);
    }

    /// <summary>The same bytes read as mono run twice as long: the frame size, not the byte count, sets the length.</summary>
    [Fact]
    public void SecondsFollowsTheChannelCount()
    {
        var bytes = new byte[PlayableAudio.WavHeaderBytes + 22_050 * 2];

        Assert.Equal(1.0, new PlayableAudio(bytes, 22_050, 16, 1).Seconds, 6);
        Assert.Equal(0.5, new PlayableAudio(bytes, 22_050, 16, 2).Seconds, 6);
    }

    /// <summary>A sound whose rate or frame size is unknown states no length.</summary>
    [Fact]
    public void SecondsIsZeroWithoutARateOrAFrameSize()
    {
        Assert.Equal(0, new PlayableAudio(new byte[1_044], 0, 16, 1).Seconds);
        Assert.Equal(0, new PlayableAudio(new byte[1_044], 22_050, 0, 1).Seconds);
        Assert.Equal(0, new PlayableAudio(new byte[1_044], 22_050, 16, 0).Seconds);
    }

    /// <summary>The short sound's status keeps the order of the ordinary one and ends with its length.</summary>
    [Fact]
    public void TheShortStatusEndsWithTheLength()
    {
        var text = EnglishResources.All["AssetAudio_ShortFileFormat"];

        Assert.Equal("023E34C8.xma · 44,100 Hz · 16-bit · 0.31 s",
            string.Format(CultureInfo.GetCultureInfo("en-US"), text, "023E34C8.xma", 44_100, 16, 0.31));
    }
}
