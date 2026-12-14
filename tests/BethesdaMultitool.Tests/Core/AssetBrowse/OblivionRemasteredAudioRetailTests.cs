using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) check that every sound of Oblivion Remastered's game data reaches the Windows
///     player through Explore &gt; Assets. The remaster keeps the original game's data under
///     OblivionRemastered\Content\Dev\ObvData\Data; opened there as Explore opens a data folder
///     (<see cref="ExploreSourcePlanner" />, <see cref="BethesdaBrowseSource" />), every <c>.wav</c> and <c>.mp3</c> of
///     its archives and loose files is offered to the player and handed over as its stored bytes. The remaster's Unreal
///     Engine audio is not read.
/// </summary>
/// <remarks>
///     Measured December 14, 2026 from the 19 archives and the loose files read directly: 2,090 WAV files, every one
///     16-bit PCM (format tag 1), and 135,425 MP3 files. 135,377 MP3s carry an ID3v2.4 tag (not the 28 loose music
///     tracks and eight voice lines of Oblivion - Voices2.bsa); after it, 91,918 start with an MPEG-1 Layer III frame
///     header at 44,100 Hz and 43,495 at 48,000 Hz. Twelve voice files are empty in the shipped archives: seven
///     Knights.esp attack lines and five Oblivion.esm lines, three of them at paths Steam's voice archives also ship
///     empty. The audio source gives no sound for them. FFmpeg decoded every 100th sound in path order (1,375 files)
///     with no error. Three effects sit in both DLCFrostcrag.bsa and Knights.bsa with the same bytes; the counts are of
///     distinct paths. The test reads the frame header fields itself.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class OblivionRemasteredAudioRetailTests
{
    private const string GameData = @"OblivionRemastered\Content\Dev\ObvData\Data";

    private static readonly string[] EmptyVoices =
    [
        @"sound\voice\knights.esp\dark elf\m\nd02_attack_00002a28_1.mp3",
        @"sound\voice\knights.esp\high elf\m\nd02_attack_00002a28_1.mp3",
        @"sound\voice\knights.esp\imperial\m\nd02_attack_00002a28_1.mp3",
        @"sound\voice\knights.esp\nord\m\nd02_attack_00002a28_1.mp3",
        @"sound\voice\knights.esp\orc\m\nd02_attack_00002a28_1.mp3",
        @"sound\voice\knights.esp\redguard\m\nd02_attack_00002a28_1.mp3",
        @"sound\voice\knights.esp\wood elf\m\nd02_attack_00002a28_1.mp3",
        @"sound\voice\oblivion.esm\argonian\m\generic_goodbye_0002b7ae_1.mp3",
        @"sound\voice\oblivion.esm\breton\f\charactergen_lost_00053265_1.mp3",
        @"sound\voice\oblivion.esm\imperial\f\charactergen_lost_00053265_1.mp3",
        @"sound\voice\oblivion.esm\khajiit\m\generic_goodbye_0002b7ae_1.mp3",
        @"sound\voice\oblivion.esm\redguard\m\charactergen_unseen_00053268_1.mp3"
    ];

    /// <summary>
    ///     Every sound of the remaster's game data is offered to the player and handed over as stored, except the
    ///     twelve empty voice files, which give no sound.
    /// </summary>
    /// <returns>A task that completes when every sound was checked.</returns>
    [Fact]
    public async Task EverySoundOfTheGameDataReachesThePlayerAsStored()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var master = RealAssetPaths.SteamGameFile("Oblivion Remastered", Path.Combine(GameData, "Oblivion.esm"));
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("Oblivion Remastered"));
        var token = TestContext.Current.CancellationToken;
        var data = Path.GetDirectoryName(master)!;

        await using var source = BethesdaBrowseSource.Open(ExploreSourcePlanner.Create(data, token),
            sniffContent: true, token);
        var (waves, mp3s44, mp3s48, tagged) = (0, 0, 0, 0);
        var silent = new List<string>();
        var problems = new List<string>();
        foreach (var node in Descendants(source.Session.Root).Where(node => node.Kind == AssetNodeKind.Audio))
        {
            token.ThrowIfCancellationRequested();
            var wave = node.Name.EndsWith(".wav", StringComparison.OrdinalIgnoreCase);
            if (!wave && !node.Name.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase))
            {
                problems.Add($"{node.VirtualPath}: not a .wav or .mp3");
                continue;
            }

            if (!AssetAudioSource.CanPlay(node))
            {
                problems.Add($"{node.VirtualPath}: not offered to the player");
                continue;
            }

            var stored = Assert.IsType<byte[]>(source.Session.FileSystem.TryReadAllBytes(node.VirtualPath));
            if (AssetAudioSource.TryLoad(source.Session, node, token) is not { } sound)
            {
                silent.Add(node.VirtualPath);
                Assert.Empty(stored);
                continue;
            }

            if (!sound.Riff.AsSpan().SequenceEqual(stored))
            {
                problems.Add($"{node.VirtualPath}: not handed over as stored");
            }

            if (wave)
            {
                waves++;
                if (!IsPcm16(stored))
                {
                    problems.Add($"{node.VirtualPath}: not 16-bit PCM");
                }

                continue;
            }

            tagged += stored.AsSpan().StartsWith("ID3"u8) ? 1 : 0;
            switch (Mp3Rate(stored))
            {
                case 44_100:
                    mp3s44++;
                    break;
                case 48_000:
                    mp3s48++;
                    break;
                default:
                    problems.Add($"{node.VirtualPath}: no MPEG-1 Layer III frame at 44,100 or 48,000 Hz");
                    break;
            }
        }

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems.Take(20)));
        Assert.Equal((2_090, 91_918, 43_495, 135_377), (waves, mp3s44, mp3s48, tagged));
        var byPath = StringComparer.OrdinalIgnoreCase;
        Assert.Equal(EmptyVoices.Order(byPath), silent.Order(byPath), byPath);
    }

    /// <summary>Whether the first fmt chunk of a RIFF WAVE says 16-bit PCM (format tag 1).</summary>
    private static bool IsPcm16(byte[] riff)
    {
        if (riff.Length < 12 || !riff.AsSpan(0, 4).SequenceEqual("RIFF"u8) ||
            !riff.AsSpan(8, 4).SequenceEqual("WAVE"u8))
        {
            return false;
        }

        for (var position = 12; position + 8 <= riff.Length;)
        {
            var size = BitConverter.ToUInt32(riff, position + 4);
            if (riff.AsSpan(position, 4).SequenceEqual("fmt "u8) && size >= 16 && position + 24 <= riff.Length)
            {
                return BitConverter.ToUInt16(riff, position + 8) == 1 &&
                       BitConverter.ToUInt16(riff, position + 22) == 16;
            }

            var next = position + 8L + size + (size & 1);
            if (next > riff.Length)
            {
                break;
            }

            position = (int)next;
        }

        return false;
    }

    /// <summary>
    ///     The sample rate of the first frame header, after an ID3v2 tag if there is one, when it is MPEG-1 Layer III
    ///     (eleven sync bits, version bits 11, layer bits 01) at sample-rate index 0 or 1; 0 otherwise.
    /// </summary>
    private static int Mp3Rate(byte[] mp3)
    {
        var position = 0;
        if (mp3.Length >= 10 && mp3.AsSpan(0, 3).SequenceEqual("ID3"u8))
        {
            position = 10 + ((mp3[6] & 0x7F) << 21 | (mp3[7] & 0x7F) << 14 | (mp3[8] & 0x7F) << 7 | (mp3[9] & 0x7F));
        }

        if (position + 4 > mp3.Length || mp3[position] != 0xFF || (mp3[position + 1] & 0xE0) != 0xE0 ||
            ((mp3[position + 1] >> 3) & 3) != 3 || ((mp3[position + 1] >> 1) & 3) != 1)
        {
            return 0;
        }

        return ((mp3[position + 2] >> 2) & 3) switch
        {
            0 => 44_100,
            1 => 48_000,
            _ => 0
        };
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
