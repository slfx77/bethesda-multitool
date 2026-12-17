using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) checks that Skyrim's sound effects, in the original release's Steam build and in
///     Special Edition's, reach the player through Explore &gt; Assets: each archived <c>.wav</c> is offered and handed
///     to the player as its stored bytes, which the player reads itself.
/// </summary>
/// <remarks>
///     Measured December 17, 2026 outside the app
///     (TestOutput/matrix-plan-20261116/SKSE-AUDIO-TEST/oracle/se_effects.py): Python read each release's four
///     archives that hold <c>.wav</c> files by their own BSA 104 and 105 headers and parsed each member's RIFF chunks;
///     all 5,915 of the original and 5,978 of Special Edition are 16-bit PCM (format tag 1) at 8,000 to 48,000 Hz, mono
///     or stereo, one data chunk of whole frames each. The hashes cover each member's lower-case path and its stored
///     bytes, or its format and PCM bytes, in path order within the archives in the order below.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class SkyrimSoundEffectsRetailTests
{
    private const string Original = "Builds/The Elder Scrolls V - Skyrim (2026-6-16, Steam - Final)/Data";

    private const string SpecialEdition =
        "Builds/The Elder Scrolls V - Skyrim Special Edition (2026-8-31, Steam - Final)/Data";

    /// <summary>Each release's archives that hold <c>.wav</c> files, in the order the outside read hashed.</summary>
    private static readonly Dictionary<string, string[]> Archives = new(StringComparer.Ordinal)
    {
        [Original] = ["Skyrim - Sounds.bsa", "Dawnguard.bsa", "Dragonborn.bsa", "HearthFires.bsa"],
        [SpecialEdition] =
            ["Skyrim - Sounds.bsa", "ccBGSSSE001-Fish.bsa", "ccBGSSSE025-AdvDSGS.bsa", "ccQDRSSE001-SurvivalMode.bsa"]
    };

    /// <summary>
    ///     Every <c>.wav</c> of the archive is offered to the player and handed over as a PCM RIFF WAVE whose data
    ///     chunk holds whole frames at its own rate and channels.
    /// </summary>
    /// <param name="data">The release's Data folder under Sample.</param>
    /// <param name="archive">The archive in the Data folder.</param>
    /// <param name="waves">Its <c>.wav</c> files.</param>
    /// <param name="frames">Their PCM frames together.</param>
    [Theory]
    [InlineData(Original, "Skyrim - Sounds.bsa", 4_681, 332_058_374L)]
    [InlineData(Original, "Dawnguard.bsa", 471, 65_472_274L)]
    [InlineData(Original, "Dragonborn.bsa", 742, 120_185_764L)]
    [InlineData(Original, "HearthFires.bsa", 21, 841_392L)]
    [InlineData(SpecialEdition, "Skyrim - Sounds.bsa", 5_929, 519_875_669L)]
    [InlineData(SpecialEdition, "ccBGSSSE001-Fish.bsa", 25, 6_958_696L)]
    [InlineData(SpecialEdition, "ccBGSSSE025-AdvDSGS.bsa", 7, 366_888L)]
    [InlineData(SpecialEdition, "ccQDRSSE001-SurvivalMode.bsa", 17, 3_076_608L)]
    public async Task EveryEffectReachesThePlayerAsItsStoredWave(string data, string archive, int waves, long frames)
    {
        var token = TestContext.Current.CancellationToken;
        using var session = OpenArchive(data, archive, token);
        var (count, total) = (0, 0L);
        await foreach (var (_, _, wave) in EffectsAsync(session, token))
        {
            count++;
            total += wave.FrameCount;
        }

        Assert.Equal((waves, frames), (count, total));
    }

    /// <summary>
    ///     All the release's effects are handed over as the bytes Python read from the archives, with the format and
    ///     PCM it read from their chunks.
    /// </summary>
    /// <param name="data">The release's Data folder under Sample.</param>
    /// <param name="effects">Its <c>.wav</c> files.</param>
    /// <param name="storedSha256">The hash over each path and its stored bytes.</param>
    /// <param name="pcmSha256">The hash over each path, its format and its PCM bytes.</param>
    [Theory]
    [InlineData(Original, 5_915, "0b520cf18c043864838358acc19b0a7469ded785f77685c49aad3bbe9443c84c",
        "7fb72fc2b7702db141d188c5addd78d32326bb9cc7c4adc965297d589ad43de1")]
    [InlineData(SpecialEdition, 5_978, "332702991f9a3df834a50ea40b18a851660221a19db8f09a40294a31a17136db",
        "6c7e404072852924c582a089b08567daf19a46b5627776ec5dc65fde9b592cbc")]
    public async Task TheEffectsEqualTheIndependentRead(string data, int effects, string storedSha256,
        string pcmSha256)
    {
        var token = TestContext.Current.CancellationToken;
        using var stored = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using var pcm = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var count = 0;
        var format = new byte[12];
        foreach (var archive in Archives[data])
        {
            using var session = OpenArchive(data, archive, token);
            await foreach (var (path, sound, wave) in EffectsAsync(session, token))
            {
                count++;
                var name = Encoding.UTF8.GetBytes(path + "|");
                stored.AppendData(name);
                stored.AppendData(sound.Riff);
                BinaryPrimitives.WriteUInt16LittleEndian(format, 1);
                BinaryPrimitives.WriteUInt16LittleEndian(format.AsSpan(2), (ushort)wave.Channels);
                BinaryPrimitives.WriteInt32LittleEndian(format.AsSpan(4), wave.SampleRate);
                BinaryPrimitives.WriteUInt16LittleEndian(format.AsSpan(8), (ushort)wave.BlockAlign);
                BinaryPrimitives.WriteUInt16LittleEndian(format.AsSpan(10), (ushort)wave.BitsPerSample);
                pcm.AppendData(name);
                pcm.AppendData(format);
                pcm.AppendData(sound.Riff.AsSpan(wave.DataOffset, wave.DataLength));
            }
        }

        Assert.Equal(effects, count);
        Assert.Equal(storedSha256, Convert.ToHexStringLower(stored.GetHashAndReset()));
        Assert.Equal(pcmSha256, Convert.ToHexStringLower(pcm.GetHashAndReset()));
    }

    /// <summary>
    ///     The archive's <c>.wav</c> members in path order: what the player is handed, which is the stored file (the
    ///     player reads its rate and channels itself), and that file read as a PCM RIFF WAVE.
    /// </summary>
    private static async IAsyncEnumerable<(string Path, PlayableAudio Sound, RiffWaveFile Wave)> EffectsAsync(
        AssetBrowseSession session, [EnumeratorCancellation] CancellationToken token)
    {
        var nodes = Files(session.Root)
            .Where(static node => Path.GetExtension(node.Name).Equals(".wav", StringComparison.OrdinalIgnoreCase))
            .Select(static node => (Path: node.VirtualPath.Replace('/', '\\').ToLowerInvariant(), Node: node))
            .OrderBy(static wave => wave.Path, StringComparer.Ordinal)
            .ToArray();
        foreach (var (path, node) in nodes)
        {
            token.ThrowIfCancellationRequested();
            Assert.True(node.Kind == AssetNodeKind.Audio && AssetAudioSource.CanPlay(node), path);
            var sound = Assert.IsType<PlayableAudio>(await AssetAudioSource.LoadAsync(session, node, token));
            Assert.Equal(0, sound.SampleRate);
            var wave = RiffWaveFile.Parse(sound.Riff, node.Name);
            Assert.Equal(16, wave.BitsPerSample);
            Assert.InRange(wave.Channels, 1, 2);
            Assert.InRange(wave.SampleRate, 8_000, 48_000);
            Assert.Equal(wave.Channels * 2, wave.BlockAlign);
            Assert.Equal(wave.FrameCount * wave.BlockAlign, wave.DataLength);
            yield return (path, sound, wave);
        }
    }

    private static AssetBrowseSession OpenArchive(string data, string archive, CancellationToken token)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var relative = data + "/" + archive;
        var path = RealAssetPaths.SampleFile(relative);
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage(relative));
        return AssetBrowseSession.OpenArchive(path!, sniffContent: true, cancellationToken: token);
    }

    private static IEnumerable<AssetNode> Files(AssetNode node) =>
        node.Children.Count == 0 ? [node] : node.Children.SelectMany(Files);
}
