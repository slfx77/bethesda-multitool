using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.OblivionPsp;

public sealed class OblivionPspWaveDictionaryTests
{
    [Fact]
    public void DecodeRetainsPredictorHistoryAcrossClippedSamples()
    {
        var frames = new byte[32];
        frames[0] = frames[16] = 0x10;
        frames[1] = frames[17] = 2;
        frames.AsSpan(2, 14).Fill(0x77);
        frames.AsSpan(18, 14).Fill(0x99);
        var sound = new OblivionPspWave("bank", "sample", 26000, 0, frames.Length);

        var pcm = sound.Decode(frames);

        Assert.Equal(56, pcm.Length);
        Assert.Equal(28672, pcm[0]);
        Assert.Equal(short.MaxValue, pcm[35]);
        Assert.Equal(12392, pcm[36]);
        Assert.Equal(-17055, pcm[37]);
        Assert.Equal(short.MinValue, pcm[38]);
    }
}
