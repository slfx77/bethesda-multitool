using System.Buffers.Binary;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Carving;
using BethesdaMultitool.Core.FileFormat;
using BethesdaMultitool.Core.Minidump;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) checks of the Xbox Media Audio held in the 50 New Vegas memory dumps under
///     Sample/MemoryDumps, as Explore &gt; Assets lists and plays it: a dump opens through
///     <see cref="ExploreSourcePlanner" /> and <see cref="BethesdaBrowseSource" />, its recovery scan writes every
///     carved stream under Recovered (<see cref="DumpAssetRecovery" />), and <see cref="AssetAudioSource.LoadAsync" />
///     prepares each <c>.xma</c> for the Windows player through FFmpeg, failing a stream on its first bad packet.
/// </summary>
/// <remarks>
///     The expectations come from Python readers written without the app's code, December 14 and 15, 2026
///     (TestOutput/matrix-plan-20261116/DUMP-XMA/oracle). xma_scan.py finds every RIFF/WAVE whose fmt tag is 0x0165
///     (XMA1) or 0x0166 (XMA2), 3,437 streams in all (1,013 XMA1, 2,424 XMA2). xma_decode_va.py reads each stream's
///     declared bytes by virtual address, with zeros where the dump holds no memory (116 streams run past the end of
///     theirs), and hands them to FFmpeg with -xerror: 1,853 decode, 1,521 stop at a bad packet, and 63 XMA2 streams
///     have no data chunk. The playable count is the 1,844 that decode and whose chunks also fill the declared RIFF
///     size (1,002 XMA1, 842 XMA2). The other nine decode but are damaged, and Explore refuses them: eight XMA1 streams
///     hold zeros where their seek chunk was, and one XMA2 data chunk declares 1.1 GB. Every dump holds 20 to 22 XMA1
///     streams; the XMA2 streams vary with what was playing. The streams are not copies of the final build's sounds:
///     apart from two one-packet streams, no 2,048-byte packet of theirs equals a packet of the Xbox 360 final's
///     Fallout - Sound.bsa, Fallout - Voices1.bsa or Music, even with the four packet header bytes left out, so the
///     shipped files cannot say which failures are damage.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class DumpXmaAudioRetailTests
{
    /// <summary>
    ///     Every XMA stream of one dump is listed in Explore &gt; Assets at its own offset, and the streams that decode
    ///     play, with the channel count and sample rate their format chunk states.
    /// </summary>
    /// <param name="dump">The dump's file name under Sample/MemoryDumps.</param>
    /// <param name="streams">The XMA streams the independent reader finds.</param>
    /// <param name="xma1">Those whose fmt tag is 0x0165.</param>
    /// <param name="xma2">Those whose fmt tag is 0x0166.</param>
    /// <param name="offsetSum">The sum of their file offsets, which pins every offset as a set.</param>
    /// <param name="playable">Those FFmpeg decodes with no error whose chunks fill the RIFF.</param>
    /// <returns>A task that completes when every stream of the dump was checked.</returns>
    [Theory]
    [InlineData("Fallout_Debug.xex.dmp", 32, 20, 12, 3365342166L, 24)]
    [InlineData("Fallout_Debug.xex1.dmp", 38, 20, 18, 3591492135L, 25)]
    [InlineData("Fallout_Debug.xex2.dmp", 123, 20, 103, 7073867486L, 38)]
    [InlineData("Fallout_Release_Beta.xex.dmp", 40, 20, 20, 4664631671L, 31)]
    [InlineData("Fallout_Release_Beta.xex1.dmp", 60, 20, 40, 7569560361L, 41)]
    [InlineData("Fallout_Release_Beta.xex10.dmp", 20, 20, 0, 2868155507L, 20)]
    [InlineData("Fallout_Release_Beta.xex11.dmp", 20, 20, 0, 2867990067L, 20)]
    [InlineData("Fallout_Release_Beta.xex12.dmp", 21, 21, 0, 2873360573L, 20)]
    [InlineData("Fallout_Release_Beta.xex13.dmp", 21, 21, 0, 2873289469L, 20)]
    [InlineData("Fallout_Release_Beta.xex14.dmp", 21, 21, 0, 2873531133L, 20)]
    [InlineData("Fallout_Release_Beta.xex15.dmp", 21, 21, 0, 2871253711L, 20)]
    [InlineData("Fallout_Release_Beta.xex16.dmp", 21, 21, 0, 2873452573L, 20)]
    [InlineData("Fallout_Release_Beta.xex17.dmp", 20, 20, 0, 2868074547L, 20)]
    [InlineData("Fallout_Release_Beta.xex18.dmp", 151, 20, 131, 15435400768L, 68)]
    [InlineData("Fallout_Release_Beta.xex19.dmp", 100, 20, 80, 10119298574L, 59)]
    [InlineData("Fallout_Release_Beta.xex2.dmp", 191, 20, 171, 15851005024L, 76)]
    [InlineData("Fallout_Release_Beta.xex20.dmp", 42, 21, 21, 4647192904L, 30)]
    [InlineData("Fallout_Release_Beta.xex21.dmp", 41, 20, 21, 7145568509L, 28)]
    [InlineData("Fallout_Release_Beta.xex22.dmp", 56, 20, 36, 7140289911L, 28)]
    [InlineData("Fallout_Release_Beta.xex23.dmp", 30, 20, 10, 2536804543L, 25)]
    [InlineData("Fallout_Release_Beta.xex24.dmp", 67, 20, 47, 8350248804L, 39)]
    [InlineData("Fallout_Release_Beta.xex25.dmp", 91, 20, 71, 7796981009L, 48)]
    [InlineData("Fallout_Release_Beta.xex26.dmp", 42, 20, 22, 7251889677L, 24)]
    [InlineData("Fallout_Release_Beta.xex27.dmp", 83, 20, 63, 8572616190L, 30)]
    [InlineData("Fallout_Release_Beta.xex28.dmp", 38, 20, 18, 4987802005L, 30)]
    [InlineData("Fallout_Release_Beta.xex29.dmp", 72, 20, 52, 5681391518L, 26)]
    [InlineData("Fallout_Release_Beta.xex3.dmp", 67, 20, 47, 7662399779L, 42)]
    [InlineData("Fallout_Release_Beta.xex30.dmp", 48, 20, 28, 5129905786L, 28)]
    [InlineData("Fallout_Release_Beta.xex31.dmp", 64, 20, 44, 6373872351L, 31)]
    [InlineData("Fallout_Release_Beta.xex32.dmp", 133, 20, 113, 10666872887L, 48)]
    [InlineData("Fallout_Release_Beta.xex33.dmp", 20, 20, 0, 2840246067L, 20)]
    [InlineData("Fallout_Release_Beta.xex34.dmp", 20, 20, 0, 2839338547L, 20)]
    [InlineData("Fallout_Release_Beta.xex35.dmp", 20, 20, 0, 2839340147L, 20)]
    [InlineData("Fallout_Release_Beta.xex36.dmp", 20, 20, 0, 2839257267L, 20)]
    [InlineData("Fallout_Release_Beta.xex37.dmp", 20, 20, 0, 2840245107L, 20)]
    [InlineData("Fallout_Release_Beta.xex38.dmp", 20, 20, 0, 2839259507L, 20)]
    [InlineData("Fallout_Release_Beta.xex39.dmp", 239, 20, 219, 18935289000L, 91)]
    [InlineData("Fallout_Release_Beta.xex4.dmp", 90, 20, 70, 8647877393L, 34)]
    [InlineData("Fallout_Release_Beta.xex40.dmp", 20, 20, 0, 2902520947L, 20)]
    [InlineData("Fallout_Release_Beta.xex41.dmp", 20, 20, 0, 2902602547L, 20)]
    [InlineData("Fallout_Release_Beta.xex42.dmp", 282, 21, 261, 27548137255L, 125)]
    [InlineData("Fallout_Release_Beta.xex43.dmp", 362, 20, 342, 34429388792L, 163)]
    [InlineData("Fallout_Release_Beta.xex44.dmp", 201, 20, 181, 21637629782L, 81)]
    [InlineData("Fallout_Release_Beta.xex5.dmp", 59, 21, 38, 6637772991L, 30)]
    [InlineData("Fallout_Release_Beta.xex6.dmp", 96, 20, 76, 9981892943L, 56)]
    [InlineData("Fallout_Release_Beta.xex7.dmp", 40, 22, 18, 5592561462L, 35)]
    [InlineData("Fallout_Release_Beta.xex8.dmp", 25, 22, 3, 2989579381L, 21)]
    [InlineData("Fallout_Release_Beta.xex9.dmp", 21, 21, 0, 2873539661L, 20)]
    [InlineData("Fallout_Release_MemDebug.xex.dmp", 56, 20, 36, 6701334559L, 26)]
    [InlineData("Jacobstown.dmp", 32, 20, 12, 4216936995L, 23)]
    public async Task EveryXmaStreamOfADump_IsListedInAssets_AndPlaysWhenItsBytesDecode(string dump, int streams,
        int xma1, int xma2, long offsetSum, int playable)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        var path = RealAssetPaths.SampleFile(Path.Combine("MemoryDumps", dump));
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage(dump));

        var analysis = await new MinidumpAnalyzer().AnalyzeAsync(path!, includeMetadata: false,
            cancellationToken: token);
        var plan = ExploreSourcePlanner.Create(path!, token);
        Assert.Equal(ExploreAssetSourceKind.MemoryDump, plan.AssetKind);
        await using var source = BethesdaBrowseSource.Open(plan, sniffContent: true, token, dumpAnalysis: analysis);
        var files = Assert.IsType<DumpAssetFileSystem>(source.Session.FileSystem);

        var offsets = new List<long>();
        var (first, second, played) = (0, 0, 0);
        var problems = new List<string>();
        foreach (var node in Descendants(source.Session.Root).Where(node => AssetAudioSource.IsXma(node.Name)))
        {
            token.ThrowIfCancellationRequested();
            Assert.Equal(AssetNodeKind.Audio, node.Kind);
            Assert.True(AssetAudioSource.CanPlay(node), $"{node.VirtualPath} is not offered to the player.");
            offsets.Add(files.SourceOffset(node.VirtualPath) ?? -1);
            var bytes = Assert.IsType<byte[]>(files.TryReadAllBytes(node.VirtualPath));
            if (ReadFormat(bytes) is not { } format)
            {
                problems.Add($"{node.VirtualPath}: no fmt chunk");
                continue;
            }

            var (tag, channels, rate) = format;

            if (tag == 0x0165) { first++; }
            else if (tag == 0x0166) { second++; }
            else { problems.Add($"{node.VirtualPath}: format tag 0x{tag:X4}"); }

            PlayableAudio? sound;
            try
            {
                sound = await AssetAudioSource.LoadAsync(source.Session, node, token);
            }
            catch (InvalidDataException)
            {
                sound = null;
            }

            if (sound is not { } pcm)
            {
                continue;
            }

            played++;
            if ((pcm.Channels, pcm.SampleRate, pcm.BitsPerSample) != (channels, rate, 16))
            {
                problems.Add($"{node.VirtualPath}: plays {pcm.Channels} ch at {pcm.SampleRate} Hz, "
                             + $"{pcm.BitsPerSample} bits; its format says {channels} ch at {rate} Hz");
            }
        }

        Assert.Equal((streams, xma1, xma2, offsetSum), (offsets.Count, first, second, offsets.Sum()));
        Assert.Equal(playable, played);
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems.Take(20)));
    }

    /// <summary>
    ///     Explore runs the full analysis when the record pane has no scan of the dump; the rows above use the
    ///     scan without record metadata to save time. Both must carve the same XMA streams.
    /// </summary>
    /// <returns>A task that completes when both scans were compared.</returns>
    [Fact]
    public async Task TheFullAnalysis_CarvesTheSameXmaStreamsAsTheScanWithoutRecords()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        const string dump = "Fallout_Release_Beta.xex2.dmp";
        var path = RealAssetPaths.SampleFile(Path.Combine("MemoryDumps", dump));
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage(dump));

        var light = await new MinidumpAnalyzer().AnalyzeAsync(path!, includeMetadata: false, cancellationToken: token);
        var full = await new MinidumpAnalyzer().AnalyzeAsync(path!, includeMetadata: true, cancellationToken: token);

        var lightXma = XmaOffsets(light.CarvedFiles);
        Assert.Equal(191, lightXma.Count);
        Assert.Equal(lightXma, XmaOffsets(full.CarvedFiles));
    }

    /// <summary>
    ///     A carve of a dump (the CLI's carve and the Batch tab) writes each XMA stream once: as .xma in audio, or,
    ///     when the carver converts it, as .wav in audio_wav, with no empty file left behind.
    /// </summary>
    /// <returns>A task that completes when the carve was checked.</returns>
    [Fact]
    public async Task ACarveOfADump_WritesEveryXmaStreamOnce_AndLeavesNoEmptyFile()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        const string dump = "Fallout_Release_Beta.xex2.dmp";
        var path = RealAssetPaths.SampleFile(Path.Combine("MemoryDumps", dump));
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage(dump));

        var output = Directory.CreateTempSubdirectory("bmt-dump-xma-carve-");
        try
        {
            using var carver = new MemoryCarver(output.FullName, fileTypes: ["xma"]);
            var entries = await carver.CarveDumpAsync(path!, cancellationToken: token);
            var folder = Path.Combine(output.FullName, Path.GetFileNameWithoutExtension(dump));
            var written = Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
                .Where(file => !Path.GetFileName(file).Equals("manifest.json", StringComparison.OrdinalIgnoreCase))
                .ToList();

            Assert.Equal(191, entries.Count(entry => entry.FileType == "xma"));
            Assert.DoesNotContain(written, file => new FileInfo(file).Length == 0);
            Assert.Equal(191, written.Count);
            Assert.All(entries, entry => Assert.True(
                File.Exists(Path.Combine(folder, entry.Filename.EndsWith(".wav", StringComparison.Ordinal)
                    ? "audio_wav"
                    : "audio", entry.Filename)), $"{entry.Filename} is not where the manifest says."));
        }
        finally
        {
            output.Delete(true);
        }
    }

    private static List<long> XmaOffsets(IEnumerable<CarvedFileInfo> carved) =>
        [.. carved.Where(file => file.SignatureId == "xma").Select(file => file.Offset).Order()];

    /// <summary>
    ///     The format tag, channel count and sample rate of the first fmt chunk, read by walking the RIFF chunks; null
    ///     when the bytes hold none. An XMA2 fmt (0x0166) starts as a WAVEFORMATEX (channels at +2, rate at +4). An
    ///     XMA1 fmt (0x0165) lists its streams from +12, 20 bytes each, with the rate at +4 and the channels at +17:
    ///     the channels are the streams' sum and the rate the first stream's.
    /// </summary>
    private static (int Tag, int Channels, int Rate)? ReadFormat(byte[] riff)
    {
        if (riff.Length < 12 || !riff.AsSpan(0, 4).SequenceEqual("RIFF"u8) ||
            !riff.AsSpan(8, 4).SequenceEqual("WAVE"u8))
        {
            return null;
        }

        for (var position = 12; position + 16 <= riff.Length;)
        {
            var size = BinaryPrimitives.ReadUInt32LittleEndian(riff.AsSpan(position + 4));
            if (riff.AsSpan(position, 4).SequenceEqual("fmt "u8))
            {
                var format = riff.AsSpan(position + 8, (int)Math.Min(size, (uint)(riff.Length - position - 8)));
                var tag = BinaryPrimitives.ReadUInt16LittleEndian(format);
                if (tag != 0x0165)
                {
                    return (tag, BinaryPrimitives.ReadUInt16LittleEndian(format[2..]),
                        BinaryPrimitives.ReadInt32LittleEndian(format[4..]));
                }

                var streams = BinaryPrimitives.ReadUInt16LittleEndian(format[8..]);
                if (streams == 0 || format.Length < 12 + 20 * streams)
                {
                    return null;
                }

                var channels = 0;
                for (var stream = 0; stream < streams; stream++)
                {
                    channels += format[12 + 20 * stream + 17];
                }

                return (tag, channels, BinaryPrimitives.ReadInt32LittleEndian(format[16..]));
            }

            var next = position + 8L + size + (size & 1);
            if (next > riff.Length)
            {
                break;
            }

            position = (int)next;
        }

        return null;
    }

    private static IEnumerable<AssetNode> Descendants(AssetNode node)
    {
        foreach (var child in node.Children)
        {
            yield return child;
            foreach (var descendant in Descendants(child))
            {
                yield return descendant;
            }
        }
    }
}
