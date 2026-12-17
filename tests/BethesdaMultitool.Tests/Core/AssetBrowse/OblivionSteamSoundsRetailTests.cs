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
///     Opt-in (<c>RUN_BUCKET_B=1</c>) checks that Oblivion's sound effects and music, in the Steam build, reach the
///     player through Explore &gt; Assets: each archived <c>.wav</c> and each loose <c>.mp3</c> music track is offered
///     and handed to the player as its stored bytes, which the player reads itself.
/// </summary>
/// <remarks>
///     Measured December 17, 2026 outside the app (TestOutput/matrix-plan-20261116/OB-STEAM-SOUNDS/oracle/sounds.py):
///     Python read the six archives that hold <c>.wav</c> files by the public BSA 103 layout and parsed each member's
///     RIFF chunks; all 2,093 are 16-bit PCM (format tag 1) at 8,000 to 44,100 Hz, mono or stereo, one data chunk of
///     whole frames each. FFmpeg 9.1 decoded the 28 <c>.mp3</c> tracks under Data\Music by file path, all at 44,100 Hz
///     in stereo, with no error. The hashes cover each member's lower-case path and its stored bytes, or its format
///     and PCM bytes, in path order.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class OblivionSteamSoundsRetailTests
{
    private const string Data = "Builds/The Elder Scrolls IV - Oblivion (2022-6-18, Steam - Final)/Data";

    /// <summary>The six archives that hold <c>.wav</c> files, in the order their file names sort.</summary>
    private static readonly string[] Archives =
    [
        "DLCFrostcrag.bsa", "DLCHorseArmor.bsa", "DLCOrrery.bsa", "DLCShiveringIsles - Sounds.bsa", "Knights.bsa",
        "Oblivion - Sounds.bsa"
    ];

    /// <summary>
    ///     Every <c>.wav</c> of the archive is offered to the player and handed over as a PCM RIFF WAVE whose data
    ///     chunk holds whole frames at its own rate and channels.
    /// </summary>
    /// <param name="archive">The archive in the Data folder.</param>
    /// <param name="waves">Its <c>.wav</c> files.</param>
    /// <param name="frames">Their PCM frames together.</param>
    [Theory]
    [InlineData("DLCFrostcrag.bsa", 10, 3_491_970L)]
    [InlineData("DLCHorseArmor.bsa", 6, 151_573L)]
    [InlineData("DLCOrrery.bsa", 6, 955_147L)]
    [InlineData("DLCShiveringIsles - Sounds.bsa", 499, 37_590_041L)]
    [InlineData("Knights.bsa", 39, 9_287_207L)]
    [InlineData("Oblivion - Sounds.bsa", 1_533, 136_621_156L)]
    public async Task EveryEffectReachesThePlayerAsItsStoredWave(string archive, int waves, long frames)
    {
        var token = TestContext.Current.CancellationToken;
        using var session = OpenArchive(archive, token);
        var (count, total) = (0, 0L);
        await foreach (var (_, _, wave) in EffectsAsync(session, token))
        {
            count++;
            total += wave.FrameCount;
        }

        Assert.Equal((waves, frames), (count, total));
    }

    /// <summary>
    ///     All 2,093 effects of the six archives are handed over as the bytes Python read from the archives, with the
    ///     format and PCM it read from their chunks.
    /// </summary>
    [Fact]
    public async Task TheEffectsEqualTheIndependentRead()
    {
        var token = TestContext.Current.CancellationToken;
        using var stored = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using var pcm = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var count = 0;
        var format = new byte[12];
        foreach (var archive in Archives)
        {
            using var session = OpenArchive(archive, token);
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

        Assert.Equal(2_093, count);
        Assert.Equal("7841fe3c788cbe9a9c41e2855ae7ec9589522beff11f1480e5c84e58b033ba66",
            Convert.ToHexStringLower(stored.GetHashAndReset()));
        Assert.Equal("3f386aaa3d3a9d18a8f31f3e199b72ba1572647461a55bf7454b6aa47b10df02",
            Convert.ToHexStringLower(pcm.GetHashAndReset()));
    }

    /// <summary>
    ///     The 28 music tracks are offered to the player and handed over as their stored bytes, the bytes FFmpeg
    ///     decodes outside the app.
    /// </summary>
    [Fact]
    public async Task EveryMusicTrackReachesThePlayerAsStored()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var relative = Data + "/Music";
        var folder = RealAssetPaths.SampleDirectory(relative);
        Assert.SkipWhen(folder is null, RealAssetPaths.SkipMessage(relative));
        var token = TestContext.Current.CancellationToken;
        using var session = AssetBrowseSession.OpenFolder(folder!);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var tracks = Files(session.Root)
            .Where(static node => Path.GetExtension(node.Name).Equals(".mp3", StringComparison.OrdinalIgnoreCase))
            .Select(static node =>
                (Path: "music/" + node.VirtualPath.Replace('\\', '/').ToLowerInvariant(), Node: node))
            .OrderBy(static track => track.Path, StringComparer.Ordinal)
            .ToArray();
        foreach (var (path, node) in tracks)
        {
            Assert.True(node.Kind == AssetNodeKind.Audio && AssetAudioSource.CanPlay(node), path);
            var stored = await File.ReadAllBytesAsync(Path.Combine(folder!, node.VirtualPath), token);
            var sound = Assert.IsType<PlayableAudio>(await AssetAudioSource.LoadAsync(session, node, token));
            Assert.Equal(stored, sound.Riff);
            hash.AppendData(Encoding.UTF8.GetBytes(path + "|"));
            hash.AppendData(stored);
        }

        Assert.Equal(28, tracks.Length);
        Assert.Equal("0c643d371e94fb8af853d37607ba47b5c054f0d04c59b17db68d8295e4c09db8",
            Convert.ToHexStringLower(hash.GetHashAndReset()));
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
            Assert.InRange(wave.SampleRate, 8_000, 44_100);
            Assert.Equal(wave.Channels * 2, wave.BlockAlign);
            Assert.Equal(wave.FrameCount * wave.BlockAlign, wave.DataLength);
            yield return (path, sound, wave);
        }
    }

    private static AssetBrowseSession OpenArchive(string archive, CancellationToken token)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var relative = Data + "/" + archive;
        var path = RealAssetPaths.SampleFile(relative);
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage(relative));
        return AssetBrowseSession.OpenArchive(path!, sniffContent: true, cancellationToken: token);
    }

    private static IEnumerable<AssetNode> Files(AssetNode node) =>
        node.Children.Count == 0 ? [node] : node.Children.SelectMany(Files);
}
