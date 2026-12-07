using System.Buffers.Binary;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Xma;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

public sealed class Xbox360XmaInputTests
{
    [Fact]
    public void DataFirstMovesOnlyTheFormatChunkAndLeavesTheSourceUntouched()
    {
        byte[] format = new byte[44];
        format[0] = 4;
        format[1] = 1;
        byte[] samples = [1, 2, 3, 4, 5];
        var data = Chunk("data"u8, samples);
        var xma = Chunk("XMA2"u8, format);
        var junk = Chunk("JUNK"u8, "XMA2"u8);
        var seek = Chunk("seek"u8, [2, 0, 0, 0]);
        var source = Wave([.. data, .. junk, .. xma, .. seek]);
        var expected = Wave([.. xma, .. data, .. junk, .. seek]);

        var prepared = XmaWaveInput.ForPipe(source);

        Assert.Equal(expected, prepared);
        Assert.Equal(Wave([.. data, .. junk, .. xma, .. seek]), source);
        Assert.Same(prepared, XmaWaveInput.ForPipe(prepared));
    }

    [Theory]
    [InlineData(0x0165, true)]
    [InlineData(0x0166, true)]
    [InlineData(0x0161, false)]
    [InlineData(0x0001, false)]
    public void StandardFormatRecognizesOnlyXma(int tag, bool supported)
    {
        var format = new byte[52];
        BinaryPrimitives.WriteUInt16LittleEndian(format, (ushort)tag);
        var source = Wave([.. Chunk("fmt "u8, format), .. Chunk("data"u8, [1, 2])]);
        Assert.Equal(supported, XmaWaveInput.TryRead(source, out _));
        Assert.Same(source, XmaWaveInput.ForPipe(source));
    }

    [Fact]
    public void DamagedOrAmbiguousMembersAreUnavailable()
    {
        var format = new byte[44];
        format[0] = 4;
        format[1] = 1;
        var xma = Chunk("XMA2"u8, format);
        var data = Chunk("data"u8, [1, 2, 3]);
        var source = Wave([.. xma, .. data]);
        Assert.False(XmaWaveInput.TryRead(source.AsSpan(0, source.Length - 1), out _));
        Assert.False(XmaWaveInput.TryRead(Wave([.. data, .. xma, .. xma]), out _));
        Assert.False(XmaWaveInput.TryRead(Wave([.. xma, .. data, .. data]), out _));
        Assert.False(XmaWaveInput.TryRead(Wave([.. xma, .. Chunk("data"u8, [])]), out _));
        BinaryPrimitives.WriteUInt32LittleEndian(source.AsSpan(16), uint.MaxValue);
        Assert.False(XmaWaveInput.TryRead(source, out _));
    }

    [Fact]
    public async Task SelectedXmaUsesAudioSurfaceAndRefusesAnUnrelatedWave()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var token = TestContext.Current.CancellationToken;
            var path = Path.Combine(root.FullName, "VOICE.XMA");
            var pcm = Wave([.. Chunk("fmt "u8, new byte[16]), .. Chunk("data"u8, [1, 2])]);
            await File.WriteAllBytesAsync(path, pcm, token);
            using var session = AssetBrowseSession.OpenFolder(root.FullName, true, token);
            var node = Assert.Single(session.Root.Children);
            Assert.Equal(AssetPreviewSurface.Audio, AssetPreviewRouting.Select(null, node, false));
            Assert.Null(await AssetAudioSource.LoadAsync(session, node, token));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                AssetAudioSource.LoadAsync(session, node, new CancellationToken(canceled: true)));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    private static byte[] Chunk(ReadOnlySpan<byte> id, ReadOnlySpan<byte> body)
    {
        var chunk = new byte[8 + body.Length + (body.Length & 1)];
        id.CopyTo(chunk);
        BinaryPrimitives.WriteInt32LittleEndian(chunk.AsSpan(4), body.Length);
        body.CopyTo(chunk.AsSpan(8));
        return chunk;
    }

    private static byte[] Wave(byte[] chunks)
    {
        var wave = new byte[12 + chunks.Length];
        "RIFF"u8.CopyTo(wave);
        BinaryPrimitives.WriteInt32LittleEndian(wave.AsSpan(4), wave.Length - 8);
        "WAVE"u8.CopyTo(wave.AsSpan(8));
        chunks.CopyTo(wave, 12);
        return wave;
    }
}
