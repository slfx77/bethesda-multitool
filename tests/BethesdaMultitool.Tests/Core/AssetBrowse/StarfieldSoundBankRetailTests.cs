using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Archives;
using BethesdaMultitool.Core.Formats.Audio.Wwise;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) checks of the 38 Wwise sound banks in the installed Starfield's archives. The
///     expected hashes come from Python readers written apart from the app (SF-BANKS oracle/banks.py and bankpins.py,
///     December 17, 2026, Starfield.exe 1.16.244.0; bankpins.py rebuilds a sound with SF-WWISE-AUDIO's wem.py, and
///     FFmpeg decodes it to exactly its frames). A game update can change them.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class StarfieldSoundBankRetailTests : IDisposable
{
    private const string Patch = "Starfield - WwiseSoundsPatch.ba2";
    private const string VoiceBank = "sound/soundbanks/2858723854.bnk";

    /// <summary>The five banks that embed media, by archive and path.</summary>
    private static readonly string[] Containers =
    [
        "ShatteredSpace - Main01.ba2|sound/soundbanks/3545111303.bnk",
        "Starfield - WwiseSounds02.ba2|sound/soundbanks/2286754810.bnk",
        "Starfield - WwiseSounds02.ba2|sound/soundbanks/2858723854.bnk",
        "Starfield - WwiseSoundsPatch.ba2|sound/soundbanks/2286754810.bnk",
        "Starfield - WwiseSoundsPatch.ba2|sound/soundbanks/2858723854.bnk"
    ];

    private readonly string _staging = Directory.CreateTempSubdirectory("bmt-starfield-banks-").FullName;

    /// <inheritdoc />
    public void Dispose()
    {
        Directory.Delete(_staging, true);
    }

    /// <summary>
    ///     Every bank, copied out of its archive as Explore copies one and opened by the archive probe, lists what the
    ///     independent reader listed: per bank its length, version and number of media; per medium its id, length and
    ///     SHA-256 and, for a sound, its format, channels and rate (banks.py's APPVIEW lines). 38 banks, 5 with media,
    ///     372 media, 194 of them sounds.
    /// </summary>
    [Fact]
    public void EveryBankListsWhatTheIndependentReaderListed()
    {
        var data = RequireData();
        var lines = new List<string>();
        var counts = (Banks: 0, WithMedia: 0, Media: 0, Sounds: 0);
        foreach (var archive in Archives(data))
        {
            using var reader = ArchiveReader.Open(archive);
            foreach (var entry in Banks(reader))
            {
                var bytes = reader.Extract(entry);
                var bank = WwiseBank.Parse(bytes, entry.Name);
                using var probed = ArchiveProbe.Open(Stage(bytes));
                var backend = Assert.IsType<WwiseBankBackend>(probed);
                var listed = backend.ListFiles();
                Assert.Equal(bank.Media.Select(static medium => medium.FileName),
                    listed.Select(static e => e.FullPath));
                var archiveName = Path.GetFileName(archive);
                lines.Add(Text(
                    $"BANK {archiveName}|{Slashed(entry.FullPath)}|{bytes.Length}|{bank.Version}|{bank.Media.Count}"));
                counts = (counts.Banks + 1, counts.WithMedia + (bank.Media.Count > 0 ? 1 : 0),
                    counts.Media + bank.Media.Count, counts.Sounds);
                for (var i = 0; i < listed.Count; i++)
                {
                    var medium = backend.Extract(listed[i]);
                    var form = "other|0000|0|0";
                    if (WwiseSound.IsWwise(medium))
                    {
                        var sound = WwiseSound.Read(medium, listed[i].Name);
                        var tag = sound.IsVorbis ? WwiseSound.VorbisFormatTag : WwiseSound.PcmFormatTag;
                        form = Text($"RIFF|{tag:x4}|{sound.Channels}|{sound.SampleRate}");
                        counts.Sounds++;
                    }

                    lines.Add(Text($"{i}|{bank.Media[i].Id}|{medium.Length}|{Sha256(medium)}|{form}"));
                }
            }
        }

        Assert.Equal((38, 5, 372, 194), counts);
        Assert.Equal("bc6e305e5f883df07cde1991129499ca2ea0ca71057dc5aeab70b26a2f4a4011", Sha256(Lines(lines)));
    }

    /// <summary>
    ///     The tree of each archive offers the five banks that embed media as containers, by their first bytes, and
    ///     leaves the other 33 plain files.
    /// </summary>
    [Fact]
    public void TheBanksWithMediaAreContainersInTheirArchives()
    {
        var data = RequireData();
        var token = TestContext.Current.CancellationToken;
        var containers = new List<string>();
        var plain = 0;
        foreach (var archive in Archives(data))
        {
            using (var reader = ArchiveReader.Open(archive))
            {
                if (!Banks(reader).Any())
                {
                    continue;
                }
            }

            using var session = AssetBrowseSession.OpenArchive(archive, sniffContent: true, cancellationToken: token);
            foreach (var node in Leaves(session.Root).Where(static node =>
                         node.Name.EndsWith(".bnk", StringComparison.OrdinalIgnoreCase)))
            {
                if (node.Kind == AssetNodeKind.Archive)
                {
                    containers.Add($"{Path.GetFileName(archive)}|{Slashed(node.VirtualPath).ToLowerInvariant()}");
                }
                else
                {
                    Assert.Equal(AssetNodeKind.Raw, node.Kind);
                    plain++;
                }
            }
        }

        Assert.Equal(Containers, containers.Order(StringComparer.Ordinal));
        Assert.Equal(33, plain);
    }

    /// <summary>
    ///     The 97 sounds of the voice bank as the patch archive holds it are rebuilt to the byte as the independent
    ///     reader rebuilt them (bankpins.py), with the codebooks found from the archive's path.
    /// </summary>
    [Fact]
    public void TheVoiceBankIsRebuiltToTheByte()
    {
        var data = RequireData();
        var token = TestContext.Current.CancellationToken;
        var archive = Path.Combine(data, Patch);
        var codebooks = Assert.IsType<WwiseCodebookLibrary>(WwiseCodebookLibrary.FindFor(archive, token));
        using var reader = ArchiveReader.Open(archive);
        var bank = WwiseBank.Parse(reader.Extract(Assert.Single(Banks(reader), IsVoiceBank)), VoiceBank);
        var lines = bank.Media.Select(medium =>
        {
            var sound = WwiseSound.Read(medium.Bytes.ToArray(), medium.FileName);
            var ogg = WwiseVorbisStream.ToOgg(sound, codebooks, token);
            return Text($"{medium.Index}|{medium.Id}|{sound.Channels}|{sound.SampleRate}|{sound.FrameCount}|") +
                   Sha256(ogg);
        }).ToList();

        Assert.Equal(97, lines.Count);
        Assert.Equal("465aa3e681b545b4698a325da7eca41fb52ffe871335d9e3b0906088d6aceb67", Sha256(Lines(lines)));
    }

    /// <summary>
    ///     Copied out of the patch archive as Explore copies it, the voice bank's 97 sounds play: each decodes to the
    ///     frames, channels and rate it states and is not silent, the program found above the archive it came from.
    ///     Without that origin the copy finds no program.
    /// </summary>
    /// <returns>A task that completes when every sound was decoded.</returns>
    [Fact]
    public async Task TheVoiceBankPlaysFromACopy()
    {
        var data = RequireData();
        Assert.SkipUnless(FfmpegLocator.IsAvailable, "FFmpeg is required to decode Vorbis.");
        var token = TestContext.Current.CancellationToken;
        var archive = Path.Combine(data, Patch);
        byte[] bytes;
        using (var reader = ArchiveReader.Open(archive))
        {
            bytes = reader.Extract(Assert.Single(Banks(reader), IsVoiceBank));
        }

        var copy = Stage(bytes);
        var plan = new ExploreSourcePlan(copy, copy, ExploreAssetSourceKind.Archive, null, AnalysisFileType.Unknown,
            []);
        await using (var bare = BethesdaBrowseSource.Open(plan, sniffContent: true, cancellationToken: token))
        {
            await Assert.ThrowsAsync<InvalidDataException>(() =>
                AssetAudioSource.LoadAsync(bare.Session, bare.Session.Root.Children[0], token));
        }

        await using var source = BethesdaBrowseSource.Open(
            plan with { Origin = NestedArchiveLabel.Format(archive, VoiceBank) }, sniffContent: true,
            cancellationToken: token);
        var problems = new List<string>();
        foreach (var node in source.Session.Root.Children)
        {
            var stated = WwiseSound.Read(source.Session.FileSystem.TryReadAllBytes(node.VirtualPath)!, node.Name);
            var audio = Assert.NotNull(await AssetAudioSource.LoadAsync(source.Session, node, token));
            var silent = audio.Riff.AsSpan(PlayableAudio.WavHeaderBytes).IndexOfAnyExcept((byte)0) < 0;
            if (silent || (audio.Channels, audio.SampleRate, (long)audio.FrameCount) !=
                (stated.Channels, stated.SampleRate, stated.FrameCount))
            {
                problems.Add($"{node.Name}: {audio.Channels} channels, {audio.SampleRate} Hz, {audio.FrameCount} " +
                             $"frames, silent: {silent}");
            }
        }

        Assert.Equal(97, source.Session.Root.Children.Count);
        Assert.Empty(problems);
    }

    private static string RequireData()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var master = RealAssetPaths.Masters.Starfield();
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("Starfield"));
        return Path.GetDirectoryName(master!)!;
    }

    /// <summary>The archives in the order banks.py takes them: by file name, lowercased, ordinal.</summary>
    private static IEnumerable<string> Archives(string data)
    {
        return Directory.EnumerateFiles(data, "*.ba2")
            .OrderBy(static path => Path.GetFileName(path).ToLowerInvariant(), StringComparer.Ordinal);
    }

    private static IEnumerable<ArchiveEntry> Banks(ArchiveHandle reader)
    {
        return reader.ListFiles()
            .Where(static entry => entry.FullPath.EndsWith(".bnk", StringComparison.OrdinalIgnoreCase))
            .OrderBy(static entry => entry.FullPath.ToLowerInvariant(), StringComparer.Ordinal);
    }

    private static bool IsVoiceBank(ArchiveEntry entry)
    {
        return Slashed(entry.FullPath).Equals(VoiceBank, StringComparison.OrdinalIgnoreCase);
    }

    private static IEnumerable<AssetNode> Leaves(AssetNode node)
    {
        return node.Children.Count > 0 ? node.Children.SelectMany(Leaves) : [node];
    }

    private string Stage(byte[] bytes)
    {
        var path = Path.Combine(_staging, Guid.NewGuid().ToString("N") + ".bnk");
        File.WriteAllBytes(path, bytes);
        return path;
    }

    private static string Slashed(string path)
    {
        return path.Replace('\\', '/');
    }

    private static byte[] Lines(IEnumerable<string> lines)
    {
        return Encoding.UTF8.GetBytes(string.Concat(lines.Select(static line => line + "\n")));
    }

    private static string Sha256(byte[] bytes)
    {
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    private static string Text(FormattableString text)
    {
        return text.ToString(CultureInfo.InvariantCulture);
    }
}
