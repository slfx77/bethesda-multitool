using System.Buffers.Binary;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Audio;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>Skyrim's XWMA music and FUZ voice lines in Explore &gt; Assets: listed as sound, unwrapped, and bounded.</summary>
public sealed class AssetXwmaAudioTests
{
    /// <summary>Both extensions are sounds the browser hands to its player; neither was listed as sound before.</summary>
    [Theory]
    [InlineData("mus_palette_snowy_day_a_01.xwm")]
    [InlineData("MQ101__000BD157_1.FUZ")]
    public void XwmaMusicAndFuzVoiceLinesArePlayableSounds(string name)
    {
        Assert.Equal(AssetNodeKind.Audio, AssetTreeBuilder.ClassifyExtension(name));
        Assert.True(AssetAudioSource.CanPlay(new AssetNode(name, name, AssetNodeKind.Audio, 1)));
    }

    /// <summary>
    ///     The stream starts at 12 plus the declared LIP length: the LIP bytes come back apart, for the export to write
    ///     beside the sound, and never reach the decoder. A FUZ with no LIP bytes and a music file give none.
    /// </summary>
    [Fact]
    public void AFuzVoiceLineYieldsItsXwmaStreamAndItsLipBytesApart()
    {
        var xwma = Xwma();
        byte[] lip = [(byte)'R', (byte)'I', (byte)'F', (byte)'F', 5];
        var token = TestContext.Current.CancellationToken;

        Assert.Equal(xwma, AssetAudioSource.TryReadXwmaStream(Fuz(lip, xwma), token, out var voiceLip));
        Assert.Equal(lip, voiceLip);
        Assert.Equal(xwma, AssetAudioSource.TryReadXwmaStream(Fuz([], xwma), token, out var emptyLip));
        Assert.Null(emptyLip);
        Assert.Equal(xwma, AssetAudioSource.TryReadXwmaStream(xwma, token, out var musicLip));
        Assert.Null(musicLip);
    }

    /// <summary>A FUZ holding PCM, a cut container and bytes of no XWMA at all give no stream and no LIP bytes.</summary>
    [Fact]
    public void AnythingButACompleteXwmaStreamGivesNone()
    {
        var token = TestContext.Current.CancellationToken;
        var cut = Fuz([7], Xwma());

        Assert.Null(AssetAudioSource.TryReadXwmaStream(Fuz([7], Pcm()), token, out var pcmLip));
        Assert.Null(pcmLip);
        Assert.Null(AssetAudioSource.TryReadXwmaStream(cut[..^1], token, out var cutLip));
        Assert.Null(cutLip);
        Assert.Null(AssetAudioSource.TryReadXwmaStream("FUZE and nothing more"u8.ToArray(), token, out _));
        Assert.Null(AssetAudioSource.TryReadXwmaStream(Pcm(), token, out _));
    }

    /// <summary>The packet positions declare 4,096 PCM bytes; a 4,095-byte bound refuses before FFmpeg is looked for.</summary>
    [Fact]
    public async Task ADecodeOverItsBoundIsRefusedBeforeFfmpegStarts()
    {
        var token = TestContext.Current.CancellationToken;
        var xwma = Xwma(4_096);

        await Assert.ThrowsAsync<NotSupportedException>(() => XwmaFile.DecodeAsync(xwma, token, 4_095));
    }

    /// <summary>
    ///     Selected in the browser, a voice line and a music file take the audio surface. The voice line whose stream is
    ///     PCM gives no sound; the music file, whose packet positions declare 4 bytes over the 256 MiB preview bound, is
    ///     refused before FFmpeg is looked for; a canceled load stops.
    /// </summary>
    [Fact]
    public async Task SelectedXwmaMembersUseTheAudioSurfaceAndKeepThePreviewBound()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var token = TestContext.Current.CancellationToken;
            await File.WriteAllBytesAsync(Path.Combine(root.FullName, "LINE.FUZ"), Fuz([7], Pcm()), token);
            await File.WriteAllBytesAsync(Path.Combine(root.FullName, "MUSIC.XWM"), Xwma(268_435_460), token);
            using var session = AssetBrowseSession.OpenFolder(root.FullName, true, token);
            var line = Assert.Single(session.Root.Children,
                node => node.Name.Equals("LINE.FUZ", StringComparison.OrdinalIgnoreCase));
            var music = Assert.Single(session.Root.Children,
                node => node.Name.Equals("MUSIC.XWM", StringComparison.OrdinalIgnoreCase));

            Assert.Equal(AssetPreviewSurface.Audio, AssetPreviewRouting.Select(null, line, false));
            Assert.Equal(AssetPreviewSurface.Audio, AssetPreviewRouting.Select(null, music, false));
            Assert.Null(await AssetAudioSource.LoadAsync(session, line, token));
            await Assert.ThrowsAsync<NotSupportedException>(() => AssetAudioSource.LoadAsync(session, music, token));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                AssetAudioSource.LoadAsync(session, music, new CancellationToken(canceled: true)));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    /// <summary>A voice line whose stream is not XWMA fails its export with the reason and writes nothing.</summary>
    [Fact]
    public async Task AVoiceLineWithoutAnXwmaStreamFailsItsExportAndWritesNothing()
    {
        var token = TestContext.Current.CancellationToken;
        var temp = Directory.CreateTempSubdirectory();
        try
        {
            var source = temp.CreateSubdirectory("source").FullName;
            var output = temp.CreateSubdirectory("output").FullName;
            await File.WriteAllBytesAsync(Path.Combine(source, "LINE.FUZ"), Fuz([7], Pcm()), token);
            using var session = AssetBrowseSession.OpenFolder(source);
            var node = Assert.Single(session.Root.Children);
            var results = new Results();

            await AssetSelectionExtraction.RunAsync(session, [node], Options with { Audio = "wav" }, output, false,
                results, _ => { }, token);

            var result = Assert.Single(results);
            Assert.False(result.Success);
            Assert.Contains("holds no complete XWMA audio stream", result.Error, StringComparison.Ordinal);
            Assert.Empty(Directory.EnumerateFileSystemEntries(output));
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }

    private static readonly AssetExtractionOptions Options = new(null, false, false, null, false, false,
        null, false, false, false, null, false, null, 0, null);

    private static byte[] Pcm() => Riff("WAVE"u8, [(byte)'d', (byte)'a', (byte)'t', (byte)'a', 2, 0, 0, 0, 0, 0]);

    private static byte[] Xwma(int position = 256)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write("fmt "u8);
        writer.Write(18);
        writer.Write((ushort)0x0161);
        writer.Write((ushort)2);
        writer.Write(32_000);
        writer.Write(6_000);
        writer.Write((ushort)4);
        writer.Write((ushort)16);
        writer.Write((ushort)0);
        writer.Write("dpds"u8);
        writer.Write(4);
        writer.Write(position);
        writer.Write("data"u8);
        writer.Write(4);
        writer.Write(0);
        writer.Flush();
        return Riff("XWMA"u8, stream.ToArray());
    }

    private static byte[] Riff(ReadOnlySpan<byte> form, byte[] chunks)
    {
        var bytes = new byte[12 + chunks.Length];
        "RIFF"u8.CopyTo(bytes);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4), bytes.Length - 8);
        form.CopyTo(bytes.AsSpan(8));
        chunks.CopyTo(bytes.AsSpan(12));
        return bytes;
    }

    private static byte[] Fuz(byte[] lip, byte[] audio)
    {
        var bytes = new byte[12 + lip.Length + audio.Length];
        "FUZE"u8.CopyTo(bytes);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), 1);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(8), lip.Length);
        lip.CopyTo(bytes.AsSpan(12));
        audio.CopyTo(bytes.AsSpan(12 + lip.Length));
        return bytes;
    }

    private sealed class Results : List<AssetExportResult>, IProgress<AssetExportResult>
    {
        public void Report(AssetExportResult value) => Add(value);
    }
}
