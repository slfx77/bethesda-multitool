using System.Buffers.Binary;
using System.Security.Cryptography;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) checks that the original Fallout Tactics CD set's sounds reach the player through
///     Explore &gt; Assets. The build folder is opened as Explore opens it: Disc 1's InstallShield cabinet mounted with
///     the companion discs' core folders and archives (<see cref="TacticsDiscFileSystem" />). Every <c>.wav</c> and
///     <c>.mp3</c> the mount lists is offered to the player and handed over as its stored bytes, which the player reads
///     itself (<see cref="AssetAudioSource.TryLoad" />).
/// </summary>
/// <remarks>
///     Measured December 14, 2026 outside the app (TestOutput/matrix-plan-20261116/TAC-CD-AUDIO-TEST: tac_census.py,
///     mount_oracle.py and ffmpeg_sweep.py): Python's zipfile read every archive (five of the nine in Disc 1's cabinet
///     from the copies the CLI extracted, each byte-identical to the Steam install's archive of that name; its tile and
///     three sprite archives, which hold no sound, from the Steam copies of the same sizes), and the mount's order was
///     modelled from <see cref="TacticsDiscFileSystem" />: Disc 3's core folders, then Disc 2's, then the archives by
///     name, the first copy of a name winning. The mount lists 2,805 sounds: 2,033 PCM WAV effects in sound_0.bos (Disc
///     1's cabinet), 232 MP3 and 11 PCM WAV ambient sounds in sound_amb.bos (Disc 2's Install folder), 479 MP3 speech
///     lines in the seven loc archives of Discs 2 and 3, and 50 MP3 music tracks loose in Disc 3's cd3\core\music,
///     which shadow Disc 2's 50 copies of the same names. Every WAV states PCM in the canonical 44-byte header. FFmpeg
///     9.1 decodes all 2,805 with no error. A sound is never converted on this route, so no decode is pinned here: the
///     stored bytes the player receives are. The samples are the first sound of each source and extension in the
///     sweep's path order (lower case, backslashes, ordinal).
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class TacticsCdAudioRetailTests
{
    private const string Build = "Fallout Tactics - Brotherhood of Steel (2001-3-7, PC - Final)";

    /// <summary>The first sound of each source and extension, in path order: its source, path, size and MD5.</summary>
    private static readonly (string Source, string Path, int Size, string Md5)[] FirstOfEachSource =
    [
        (@"Disc 1\data1.hdr|core/sound_0.bos", @"sound\game\airraidalarm.wav", 859_988,
            "2eb628097abd6aa06afe9a5bcac25313"),
        (@"Disc 2\cd2\core\loc-mis_A.bos", @"locale\missions\bunker01\b01_barnaky_z00_w.mp3", 115_652,
            "c6cbd5401cff943fac00fc37e6e4375b"),
        (@"Disc 2\cd2\core\loc-mis_B.bos", @"locale\missions\bunker02\b02_barnaky_z00_w.mp3", 101_528,
            "cf05aafe1b5a7a9a6360eb53a31367d5"),
        (@"Disc 2\cd2\core\loc-mis_C.bos", @"locale\missions\bunker03\b03_arugula_a00_w.mp3", 120_319,
            "dacd2cd28cab7d54d5bccc91bda4c024"),
        (@"Disc 2\cd2\core\loc-tutor_A.bos", @"locale\missions\tutorial1\tuto1_scribe_2.mp3", 80_274,
            "4d16aba671605e38db6ff7bc9cfc727c"),
        (@"Disc 2\Install\core\sound_amb.bos", @"sound\ambient\am_bat01.mp3", 100_430,
            "8d08b5379c1a55b56a88f978cb8e0d0f"),
        (@"Disc 2\Install\core\sound_amb.bos", @"sound\ambient\amb_barren_desert.wav", 2_881_700,
            "9981410e50a1e871cd148f3386d988d8"),
        (@"Disc 3\cd3\core", @"music\battle\mx_ba_cri.mp3", 3_754_437, "d630bc3390d440da92fa8d8871f99c51"),
        (@"Disc 3\cd3\core\loc-mis_ABCDE.bos", @"locale\missions\unique\z03\mz03_janet_a00_w.mp3", 306_974,
            "9cf076dc44ed98ce4e8df7b64cc7ed67"),
        (@"Disc 3\cd3\core\loc-mis_D.bos", @"locale\missions\bunker04\b04_blythe_a00_w.mp3", 50_099,
            "ea61a884a26d92b25512c1c2f1964c93"),
        (@"Disc 3\cd3\core\loc-mis_E.bos", @"locale\missions\bunker05\b05_folleto_a00_w.mp3", 330_387,
            "19425ae210ca2e5c0b205aaeaf4ebe4c")
    ];

    /// <summary>
    ///     Every sound the CD set's mount lists is listed as a sound the player is offered and is handed over as the
    ///     bytes its source stores, from the source the mount's order names: no other sound kind is listed.
    /// </summary>
    /// <returns>A task that completes when every sound was checked.</returns>
    [Fact]
    public async Task EverySoundIsOfferedAndHandedOverAsStoredFromItsSource()
    {
        var token = TestContext.Current.CancellationToken;
        var (cd, root) = OpenCdSet(token);
        await using var _ = cd;
        var session = cd.Session;

        var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var layouts = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var problems = new List<string>();
        foreach (var node in Files(session.Root))
        {
            token.ThrowIfCancellationRequested();
            var extension = Path.GetExtension(node.Name).ToLowerInvariant();
            if (extension is not (".wav" or ".mp3"))
            {
                if (node.Kind == AssetNodeKind.Audio)
                {
                    problems.Add($"{node.VirtualPath}: an unexpected sound kind");
                }

                continue;
            }

            if (node.Kind != AssetNodeKind.Audio || !AssetAudioSource.CanPlay(node))
            {
                problems.Add($"{node.VirtualPath}: {node.Kind}, not offered to the player");
                continue;
            }

            var stored = AssetSelectionExtraction.ReadSelected(session.FileSystem, node);
            if (AssetAudioSource.TryLoad(session, node, token) is not { SampleRate: 0 } sound ||
                !sound.Riff.AsSpan().SequenceEqual(stored))
            {
                problems.Add($"{node.VirtualPath}: not handed over as stored");
            }

            var key = $"{SourceName(root, node.Source)} {extension}";
            counts[key] = counts.GetValueOrDefault(key) + 1;
            if (extension == ".wav")
            {
                var layout = PcmLayout(stored);
                layouts[layout] = layouts.GetValueOrDefault(layout) + 1;
            }
        }

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems.Take(20)));
        Assert.Equal(new SortedDictionary<string, int>(StringComparer.Ordinal)
        {
            [@"Disc 1\data1.hdr|core/sound_0.bos .wav"] = 2_033,
            [@"Disc 2\cd2\core\loc-mis_A.bos .mp3"] = 64,
            [@"Disc 2\cd2\core\loc-mis_B.bos .mp3"] = 105,
            [@"Disc 2\cd2\core\loc-mis_C.bos .mp3"] = 80,
            [@"Disc 2\cd2\core\loc-tutor_A.bos .mp3"] = 40,
            [@"Disc 2\Install\core\sound_amb.bos .mp3"] = 232,
            [@"Disc 2\Install\core\sound_amb.bos .wav"] = 11,
            [@"Disc 3\cd3\core .mp3"] = 50,
            [@"Disc 3\cd3\core\loc-mis_ABCDE.bos .mp3"] = 6,
            [@"Disc 3\cd3\core\loc-mis_D.bos .mp3"] = 94,
            [@"Disc 3\cd3\core\loc-mis_E.bos .mp3"] = 90
        }, counts);
        Assert.Equal(new SortedDictionary<string, int>(StringComparer.Ordinal)
        {
            ["PCM 22050 Hz 1 ch 16 bit"] = 2_028,
            ["PCM 22050 Hz 2 ch 16 bit"] = 15,
            ["PCM 44100 Hz 2 ch 16 bit"] = 1
        }, layouts);
    }

    /// <summary>
    ///     The first sound of each source, the cabinet's nested archive included, reaches the player (through the
    ///     preparation the Assets pane awaits) as the bytes Python's zipfile and the file system read outside the app.
    /// </summary>
    /// <returns>A task that completes when every sample was checked.</returns>
    [Fact]
    public async Task TheFirstSoundOfEachSourceIsTheBytesReadOutsideTheApp()
    {
        var token = TestContext.Current.CancellationToken;
        var (cd, root) = OpenCdSet(token);
        await using var _ = cd;
        var session = cd.Session;

        foreach (var (source, path, size, md5) in FirstOfEachSource)
        {
            var node = Assert.Single(Files(session.Root),
                candidate => candidate.VirtualPath.Equals(path, StringComparison.OrdinalIgnoreCase));
            Assert.Equal(source, SourceName(root, node.Source));
            var audio = Assert.IsType<PlayableAudio>(await AssetAudioSource.LoadAsync(session, node, token));
            Assert.Equal((0, 0, 0), (audio.SampleRate, audio.Channels, audio.BitsPerSample));
            Assert.Equal((size, md5), (audio.Riff.Length, Md5(audio.Riff)));
        }
    }

    /// <summary>The CD set's build folder opened as Explore opens it, with the content sniff, and the folder.</summary>
    private static (BethesdaBrowseSource Source, string Root) OpenCdSet(CancellationToken token)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.SampleDirectory(Path.Combine("Builds", Build));
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage(Build));
        root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        var plan = ExploreSourcePlanner.Create(root, token);
        var cd = BethesdaBrowseSource.Open(plan, sniffContent: true, token);
        Assert.Equal(BethesdaGame.FalloutTactics, cd.Session.Profile?.Game);
        Assert.Equal(Path.Combine(root, "Disc 1"), cd.Session.SourcePath);
        Assert.IsType<LayeredGameFileSystem>(cd.Session.FileSystem);
        return (cd, root);
    }

    /// <summary>A node's source below the build folder: a disc's core folder, or an archive's path.</summary>
    private static string SourceName(string root, string source) =>
        source.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            ? source[(root.Length + 1)..]
            : source;

    /// <summary>A RIFF WAVE's first fmt chunk as "PCM rate Hz channels ch bits bit", or what it is instead.</summary>
    private static string PcmLayout(byte[] riff)
    {
        if (riff.Length < 12 || !riff.AsSpan(0, 4).SequenceEqual("RIFF"u8) ||
            !riff.AsSpan(8, 4).SequenceEqual("WAVE"u8))
        {
            return "not a RIFF WAVE";
        }

        for (var position = 12; position + 8 <= riff.Length;)
        {
            var size = BinaryPrimitives.ReadUInt32LittleEndian(riff.AsSpan(position + 4));
            if (riff.AsSpan(position, 4).SequenceEqual("fmt "u8) && size >= 16 && position + 24 <= riff.Length)
            {
                var tag = BinaryPrimitives.ReadUInt16LittleEndian(riff.AsSpan(position + 8));
                var channels = BinaryPrimitives.ReadUInt16LittleEndian(riff.AsSpan(position + 10));
                var rate = BinaryPrimitives.ReadUInt32LittleEndian(riff.AsSpan(position + 12));
                var bits = BinaryPrimitives.ReadUInt16LittleEndian(riff.AsSpan(position + 22));
                return tag == 1 ? $"PCM {rate} Hz {channels} ch {bits} bit" : $"format tag {tag}";
            }

            var next = position + 8L + size + (size & 1);
            if (next > riff.Length)
            {
                break;
            }

            position = (int)next;
        }

        return "no fmt chunk";
    }

    // MD5 here is a FILE IDENTITY check against a measured digest, not a security primitive.
#pragma warning disable CA5351
    private static string Md5(byte[] bytes) => Convert.ToHexStringLower(MD5.HashData(bytes));
#pragma warning restore CA5351

    private static IEnumerable<AssetNode> Files(AssetNode node) =>
        node.Children.Count == 0 ? [node] : node.Children.SelectMany(Files);
}
