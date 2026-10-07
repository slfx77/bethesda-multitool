using System.Buffers.Binary;
using BethesdaMultitool.Core.Media.Audio;
using Slfx77.Multitool.Core.Media;
using Slfx77.Multitool.Core.Playback;
using Slfx77.Multitool.Media.Audio;
using Slfx77.Multitool.Media.Playback;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Media.Audio;

/// <summary>Uses literal PCM frames and distinct cursors to reject shared-position, timing, identity and ownership defects.</summary>
public sealed class ConvertedPcmAudioInputTests
{
    /// <summary>The samples the one-frame read returns after the 500 ms seek: frame 2, left then right.</summary>
    private static readonly float[] SecondFrameSamples = [0f, 0.25f];

    /// <summary>The fixture is independently encoded stereo signed-16 PCM at four complete frames per second.</summary>
    private static byte[] StereoRiff() => Convert.FromHexString(
        "524946463400000057415645666D742010000000010002000400000010000000040010006461746110000000" +
        "0080FF7F004000C000000020FF7F0080");

    /// <summary>Waveform scanning cannot advance playback, and channel peaks must preserve signed sample values.</summary>
    [Fact]
    public async Task IndependentEnvelopePreservesChannelsAndPlaybackPosition()
    {
        var token = TestContext.Current.CancellationToken;
        await using var file = await PreparedMediaFile.CreateAsync(StereoRiff(), ".wav", token);
        await using var owner = new MediaInputOwner(file.AcquireLease());
        await using var playback = await ConvertedPcmAudioInput.OpenAsync(file.FilePath, owner.AcquireLease(), token);
        await using (var first = await playback.ReadAudioAsync(1, token))
        {
            Assert.NotNull(first);
            Assert.Equal(new[] { -1f, 32767f / 32768 }, first.Samples.ToArray());
            Assert.Equal(TimeSpan.Zero, first.Timestamp);
        }
        AudioWaveformEnvelope? final = null;
        await foreach (var envelope in AudioWaveformGenerator.GenerateAsync(
            cancellation => DecodedMediaAudioSource.OpenAsync(
                open => ConvertedPcmAudioInput.OpenAsync(file.FilePath, owner.AcquireLease(), open),
                playback.Description, ConvertedPcmAudioInput.TrackId, cancellation),
            new AudioWaveformOptions(maximumBins: 2, readBufferFrames: 1), token))
        {
            final = envelope;
        }
        Assert.NotNull(final);
        Assert.True(final.IsFinal);
        Assert.Equal(4, final.ProcessedFrames);
        Assert.Equal(2, final.Channels);
        Assert.Equal(new AudioWaveformPeak(-1, 0.5f), final.GetPeak(0, 0));
        Assert.Equal(new AudioWaveformPeak(-0.5f, 32767f / 32768), final.GetPeak(0, 1));
        Assert.Equal(new AudioWaveformPeak(0, 32767f / 32768), final.GetPeak(1, 0));
        Assert.Equal(new AudioWaveformPeak(-1, 0.25f), final.GetPeak(1, 1));
        await using var next = await playback.ReadAudioAsync(1, token);
        Assert.NotNull(next);
        Assert.Equal(1, next.StartFrame);
        Assert.Equal(TimeSpan.FromMilliseconds(250), next.Timestamp);
        Assert.Equal(new[] { 0.5f, -0.5f }, next.Samples.ToArray());
    }

    /// <summary>Seeking uses complete source frames and reopening a waveform cursor always begins at frame zero.</summary>
    [Fact]
    public async Task SeekAndIndependentReopenRetainSourceClock()
    {
        var token = TestContext.Current.CancellationToken;
        await using var file = await PreparedMediaFile.CreateAsync(StereoRiff(), ".wav", token);
        await using var playback = await ConvertedPcmAudioInput.OpenAsync(file.FilePath, file.AcquireLease(), token);
        Assert.Equal(TimeSpan.FromSeconds(1), playback.Description.Duration);
        var seek = await playback.SeekAsync(new DecodedMediaSeekRequest(TimeSpan.FromMilliseconds(500), playback.Selection), token);
        Assert.Equal(TimeSpan.FromMilliseconds(500), seek.Position);
        await using var selected = await playback.ReadAudioAsync(1, token);
        Assert.NotNull(selected);
        Assert.Equal(2, selected.StartFrame);
        Assert.Equal(SecondFrameSamples, selected.Samples.ToArray());
        await using var independent = await ConvertedPcmAudioInput.OpenAsync(file.FilePath, file.AcquireLease(), token);
        await using var first = await independent.ReadAudioAsync(1, token);
        Assert.NotNull(first);
        Assert.Equal(0, first.StartFrame);
        Assert.Equal(TimeSpan.Zero, first.Timestamp);
        Assert.Equal(new[] { -1f, 32767f / 32768 }, first.Samples.ToArray());
    }

    /// <summary>A retired playback root cannot delete bytes still leased by an in-flight independent waveform.</summary>
    [Fact]
    public async Task IndependentCursorRetainsFileAfterPlaybackRetirement()
    {
        var token = TestContext.Current.CancellationToken;
        var file = await PreparedMediaFile.CreateAsync(StereoRiff(), ".wav", token);
        await using var owner = new MediaInputOwner(file);
        await using var playback = await ConvertedPcmAudioInput.OpenAsync(file.FilePath, owner, token);
        await using var independent = await ConvertedPcmAudioInput.OpenAsync(file.FilePath, owner.AcquireLease(), token);
        await playback.DisposeAsync();
        Assert.True(File.Exists(file.FilePath));
        Assert.Throws<ObjectDisposedException>(() => owner.AcquireLease());
        await using (var frame = await independent.ReadAudioAsync(1, token))
        {
            Assert.NotNull(frame);
            Assert.Equal(-1, frame.Samples.Span[0]);
        }
        await independent.DisposeAsync();
        Assert.False(File.Exists(file.FilePath));
    }

    /// <summary>Cancellation transfers and retires its owner before opening, instead of leaking a prepared source.</summary>
    [Fact]
    public async Task CanceledOpeningRetiresTransferredFile()
    {
        var file = await PreparedMediaFile.CreateAsync(StereoRiff(), ".wav", TestContext.Current.CancellationToken);
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();
        var failure = await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            ConvertedPcmAudioInput.OpenAsync(file.FilePath, file, canceled.Token).AsTask());
        Assert.Equal(canceled.Token, failure.CancellationToken);
        Assert.False(File.Exists(file.FilePath));
    }

    /// <summary>Unsafe cleanup preserves cancellation plus a retryable owner in the contract consumed by Shared hosts.</summary>
    [Fact]
    public async Task FailedRetirementPreservesHostVisibleOwnerAndOriginalFailure()
    {
        var file = await PreparedMediaFile.CreateAsync(StereoRiff(), ".wav", TestContext.Current.CancellationToken);
        var owner = new FailOnceRetirementOwner(file);
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();
        var failure = await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            ConvertedPcmAudioInput.OpenAsync(file.FilePath, owner, canceled.Token).AsTask());
        Assert.Equal(canceled.Token, failure.CancellationToken);
        Assert.Same(owner, failure.Data[DecodedMediaProviderChain.RetirementDataKey]);
        Assert.IsType<IOException>(failure.Data[DecodedMediaProviderChain.CleanupFailureDataKey]);
        Assert.True(File.Exists(file.FilePath));
        await owner.DisposeAsync();
        Assert.False(File.Exists(file.FilePath));
    }

    /// <summary>Same-length malformed headers must not be interpreted as the canonical RIFF used by the player.</summary>
    [Theory]
    [InlineData(20, 3)]
    [InlineData(22, 0)]
    [InlineData(24, 0)]
    [InlineData(28, 15)]
    [InlineData(32, 2)]
    [InlineData(34, 12)]
    [InlineData(36, 0)]
    [InlineData(40, 15)]
    [InlineData(4, 51)]
    public async Task MalformedCanonicalHeaderFailsAndRetiresInput(int offset, byte replacement)
    {
        var bytes = StereoRiff();
        bytes[offset] = replacement;
        var file = await PreparedMediaFile.CreateAsync(bytes, ".wav", TestContext.Current.CancellationToken);
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            ConvertedPcmAudioInput.OpenAsync(file.FilePath, file, TestContext.Current.CancellationToken).AsTask());
        Assert.False(File.Exists(file.FilePath));
    }

    /// <summary>Unsigned eight-bit PCM has its own midpoint; signed conversion would produce the wrong envelope.</summary>
    [Fact]
    public async Task UnsignedEightBitSamplesRetainMidpointAndExtrema()
    {
        var bytes = Convert.FromHexString(
            "524946462800000057415645666D7420100000000100010004000000040000000100080064617461040000000080FFC0");
        await using var file = await PreparedMediaFile.CreateAsync(bytes, ".wav", TestContext.Current.CancellationToken);
        await using var source = await ConvertedPcmAudioInput.OpenAsync(file.FilePath, file.AcquireLease(), TestContext.Current.CancellationToken);
        await using var sample = await source.ReadAudioAsync(4, TestContext.Current.CancellationToken);
        Assert.NotNull(sample);
        Assert.Equal(new[] { -1f, 0, 127f / 128, 0.5f }, sample.Samples.ToArray());
    }

    /// <summary>Wide integer sample widths preserve their signed range instead of selecting the 16-bit decoder.</summary>
    [Theory]
    [InlineData(24, "000080000040")]
    [InlineData(32, "0000008000000040")]
    public async Task WideIntegerSamplesUseTheirActualContainerWidth(int bits, string payloadHex)
    {
        var payload = Convert.FromHexString(payloadHex);
        var bytes = new byte[44 + payload.Length];
        StereoRiff().AsSpan(0, 44).CopyTo(bytes);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), (uint)(bytes.Length - 8));
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(22), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(28), (uint)(4 * bits / 8));
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(32), (ushort)(bits / 8));
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(34), (ushort)bits);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(40), (uint)payload.Length);
        payload.CopyTo(bytes, 44);
        await using var file = await PreparedMediaFile.CreateAsync(bytes, ".wav", TestContext.Current.CancellationToken);
        await using var source = await ConvertedPcmAudioInput.OpenAsync(file.FilePath, file.AcquireLease(), TestContext.Current.CancellationToken);
        await using var sample = await source.ReadAudioAsync(2, TestContext.Current.CancellationToken);
        Assert.NotNull(sample);
        Assert.Equal(new[] { -1f, 0.5f }, sample.Samples.ToArray());
    }

    /// <summary>Identical bytes at a new prepared path reuse a completed envelope; same-sized changed bytes must miss.</summary>
    [Fact]
    public async Task CacheIdentityUsesContentInsteadOfTemporaryPath()
    {
        var token = TestContext.Current.CancellationToken;
        await using var first = await PreparedMediaFile.CreateAsync(StereoRiff(), ".wav", token);
        await using var same = await PreparedMediaFile.CreateAsync(StereoRiff(), ".wav", token);
        var changedBytes = StereoRiff();
        changedBytes[44] = 1;
        await using var changed = await PreparedMediaFile.CreateAsync(changedBytes, ".wav", token);
        await using var source = await ConvertedPcmAudioInput.OpenAsync(first.FilePath, first.AcquireLease(), token);
        var directory = Path.Combine(Path.GetTempPath(), "BMT-ConvertedPcm-Tests", Guid.NewGuid().ToString("N"));
        try
        {
            var track = Assert.Single(source.Description.Tracks);
            var entry = await ConvertedPcmAudioInput.CreateCache(directory, first.FilePath, source.Description, track).OpenAsync(token);
            Assert.NotNull(entry);
            var envelope = new AudioWaveformEnvelope(4, 2, 4, 4, 2, true, 0, 0,
                [new(-1, 0.5f), new(-0.5f, 32767f / 32768), new(0, 32767f / 32768), new(-1, 0.25f)]);
            Assert.True(entry.TryStore(envelope, token));
            var reopened = await ConvertedPcmAudioInput.CreateCache(directory, same.FilePath, source.Description, track).OpenAsync(token);
            Assert.NotNull(reopened);
            Assert.NotNull(reopened.TryRead(token));
            var different = await ConvertedPcmAudioInput.CreateCache(directory, changed.FilePath, source.Description, track).OpenAsync(token);
            Assert.NotNull(different);
            Assert.Null(different.TryRead(token));
            Assert.NotEqual(first.FilePath, same.FilePath);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, true);
            }
        }
    }
}
