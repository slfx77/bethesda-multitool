using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) check that Explore &gt; Assets plays every spoken line of Arena's SPEECH folder
///     on the 1994 CD and the Steam install: each loose VOC is offered as a sound and decodes to 8-bit mono PCM at the
///     rate its time constant gives.
/// </summary>
/// <remarks>
///     Measured December 17, 2026 outside the app (<c>TestOutput/matrix-plan-20261116/AR-CD-SPEECH/oracle</c>):
///     <c>speech.py</c>, a reader of the published VOC layout, finds 173 files in each folder, each one sound block
///     and a terminator, at 9,009 Hz (120), 9,345 (1), 9,433 (2), 9,708 (1) and 11,111 Hz (49), and the same digest
///     for both folders (they are byte for byte the same files). The digest is SHA-256 over the files in ordinal name
///     order: rate, depth and sample count as little-endian u32, then the samples, so a line played at another rate
///     or under another line's name fails.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class ArenaSpeechRetailTests
{
    private const string Digest = "e868a349fe19792f1550aba2a2ecf5720f208623561ac7f5a8386d35cd406f48";

    /// <summary>Every SPEECH line plays, on the CD and on Steam, with the oracle's rates and samples.</summary>
    /// <param name="cd">True for the 1994 CD build, false for the Steam install.</param>
    /// <returns>A task that completes when every line was decoded.</returns>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task EverySpokenLinePlaysAsTheOracleReadsIt(bool cd)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = cd
            ? RealAssetPaths.SampleDirectory(@"Builds\The Elder Scrolls - Arena (1994-10-18, PC - Final)")
            : RealAssetPaths.Classics.Arena();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage(cd ? "the Arena CD build" : "the Steam Arena"));
        var token = TestContext.Current.CancellationToken;

        await using var opened = BethesdaBrowseSource.Open(ExploreSourcePlanner.Create(root!, token),
            cancellationToken: token);
        var lines = Files(opened.Session.Root)
            .Where(static node => node.VirtualPath.Replace('/', '\\')
                .StartsWith(@"SPEECH\", StringComparison.OrdinalIgnoreCase))
            .Where(static node => node.Name.EndsWith(".VOC", StringComparison.OrdinalIgnoreCase))
            .OrderBy(static node => node.Name.ToUpperInvariant(), StringComparer.Ordinal).ToList();

        Assert.Equal(173, lines.Count);
        using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var rates = new SortedDictionary<int, int>();
        var head = new byte[12];
        foreach (var node in lines)
        {
            Assert.True(AssetAudioSource.CanPlay(node), node.Name);
            var audio = AssetAudioSource.TryLoad(opened.Session, node, token);
            Assert.NotNull(audio);
            var (rate, bits, channels) = (audio.Value.SampleRate, audio.Value.BitsPerSample, audio.Value.Channels);
            Assert.Equal((8, 1), (bits, channels));
            var samples = audio.Value.Riff.AsSpan(PlayableAudio.WavHeaderBytes);
            BinaryPrimitives.WriteUInt32LittleEndian(head, (uint)rate);
            BinaryPrimitives.WriteUInt32LittleEndian(head.AsSpan(4), 8);
            BinaryPrimitives.WriteUInt32LittleEndian(head.AsSpan(8), (uint)samples.Length);
            digest.AppendData(head);
            digest.AppendData(samples);
            rates[rate] = rates.GetValueOrDefault(rate) + 1;
        }

        Assert.Equal("9009 120, 9345 1, 9433 2, 9708 1, 11111 49",
            string.Join(", ", rates.Select(static pair =>
                string.Create(CultureInfo.InvariantCulture, $"{pair.Key} {pair.Value}"))));
        Assert.Equal(Digest, Convert.ToHexStringLower(digest.GetHashAndReset()));
    }

    private static IEnumerable<AssetNode> Files(AssetNode node) =>
        node.Children.Count == 0 ? [node] : node.Children.SelectMany(Files);
}
