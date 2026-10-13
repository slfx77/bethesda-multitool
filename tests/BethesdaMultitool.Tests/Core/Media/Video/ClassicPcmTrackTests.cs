using BethesdaMultitool.Core.Media.Video;
using Slfx77.Multitool.Media.Audio;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Media.Video;

/// <summary>Pins the classic PCM conversion to Shared's own: unsigned 8-bit (b - 128) / 128 and signed 16-bit s / 32768.</summary>
public sealed class ClassicPcmTrackTests
{
    private static readonly byte[] Unsigned = [0, 64, 128, 192, 255];
    private static readonly float[] UnsignedExpected = [-1f, -0.5f, 0f, 0.5f, 127f / 128f];

    // Two stereo frames, little-endian: (-32768, 32767) then (16384, -1).
    private static readonly byte[] Signed = [0x00, 0x80, 0xFF, 0x7F, 0x00, 0x40, 0xFF, 0xFF];
    private static readonly float[] SignedExpected = [-1f, 32767f / 32768f, 0.5f, -1f / 32768f];

    /// <summary>Unsigned 8-bit maps 0, 64, 128, 192 and 255 to the exact floats -1, -0.5, 0, 0.5 and 127/128.</summary>
    [Fact]
    public void UnsignedEightBitConvertsExactly()
    {
        var track = new MaterializedPcmTrack(Unsigned, 11025, 1, PcmSampleEncoding.Unsigned8);
        var samples = new float[5];

        track.Read(0, samples, TestContext.Current.CancellationToken);

        Assert.Equal(UnsignedExpected, samples);
        Assert.Equal(5, track.FrameCount);
        Assert.Equal(TimeSpan.FromTicks(5 * TimeSpan.TicksPerSecond / 11025), track.End);
    }

    /// <summary>Signed little-endian 16-bit keeps channel order and both extremes.</summary>
    [Fact]
    public void SignedSixteenBitStereoConvertsExactlyInChannelOrder()
    {
        var track = new MaterializedPcmTrack(Signed, 22050, 2, PcmSampleEncoding.Signed16LittleEndian);
        var samples = new float[4];

        track.Read(0, samples, TestContext.Current.CancellationToken);

        Assert.Equal(SignedExpected, samples);
        Assert.Equal(2, track.FrameCount);
        Assert.Equal(4, track.FrameBytes);
    }

    /// <summary>A read starting mid-track returns the later frames; a read past the end is refused before converting.</summary>
    [Fact]
    public void ReadsAreAddressableAndBounded()
    {
        var track = new MaterializedPcmTrack(Unsigned, 11025, 1, PcmSampleEncoding.Unsigned8);
        var samples = new float[2];

        track.Read(3, samples, TestContext.Current.CancellationToken);

        Assert.Equal(0.5f, samples[0]);
        Assert.Equal(127f / 128f, samples[1]);
        Assert.Throws<ArgumentOutOfRangeException>(() => track.Read(4, new float[2], TestContext.Current.CancellationToken));
    }

    /// <summary>Partial trailing frames and unsupported containers are refused at construction.</summary>
    [Fact]
    public void PartialFramesAndOtherContainersAreRefused()
    {
        Assert.Throws<ArgumentException>(() => new MaterializedPcmTrack(Unsigned, 11025, 2, PcmSampleEncoding.Unsigned8));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new MaterializedPcmTrack(Signed, 11025, 1, PcmSampleEncoding.Signed24LittleEndian));
    }

    /// <summary>A canceled read converts nothing.</summary>
    [Fact]
    public void CanceledReadThrowsBeforeConverting()
    {
        var track = new MaterializedPcmTrack(Unsigned, 11025, 1, PcmSampleEncoding.Unsigned8);
        var samples = new float[] { 9f, 9f };
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();

        Assert.Throws<OperationCanceledException>(() => track.Read(0, samples, canceled.Token));
        Assert.Equal(9f, samples[0]);
    }
}
